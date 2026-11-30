using System.Collections.Generic;
using UnityEngine;

namespace Masar.World.Traffic
{
    /// <summary>
    /// AI traffic on a <see cref="CityGraph"/> (Month 2 v1).
    /// - Longitudinal control: Intelligent Driver Model (Treiber et al.) per car, with a per-driver
    ///   desired-speed factor. Leaders: the next car on the lane or the lanes ahead, the player's car
    ///   when it is in the path, and virtual stops at junction stop lines.
    /// - Junctions: signal state from <see cref="SignalClock"/> (the same state the signal heads show);
    ///   a car enters a connector only when no crossing connector is occupied, the exit lane has room,
    ///   and, at unsignalized junctions, no higher-class car is about to cross.
    /// - Lane changes (Month 3, M3-5): MOBIL (Kesting, Treiber and Helbing 2007). A car moves to the
    ///   lane beside it when its own gain in acceleration, plus a politeness share of what the cars
    ///   behind gain or lose, beats a threshold, and the new follower would not have to brake harder
    ///   than 3.5 m/s2. A small keep-right bias. The indicator blinks for a second first, the move
    ///   takes 2.5 to 4 s, and the car occupies both lanes until it is across.
    /// - Drivers (Month 4, M4-3): calm, normal or hurried, which sets how fast they want to go, the
    ///   time gap they keep, how hard they accelerate, how readily they change lanes and whether they
    ///   brake for an amber light. The kind of vehicle (sedan, SUV, pickup, minibus) sets its length
    ///   and scales its acceleration.
    /// - Cars pick a random turn at each junction.
    /// - Cars spawn out of view in a ring around the player and are removed far away.
    /// Kinematic rigidbodies: the player can hit them; they never push the player on their own.
    /// </summary>
    public sealed class TrafficSystem : MonoBehaviour
    {
        public CityGraph graph;
        public TrafficCar[] carPrefabs;

        /// <summary>
        /// A kind of driver. These are game-design values (no Jeddah survey of driver behaviour was
        /// available): a spread around the IDM and MOBIL parameters used for city traffic.
        /// </summary>
        public struct Profile
        {
            public string Name;
            public float Share;                 // of all drivers
            public float DesireMin, DesireMax;  // desired speed / speed limit
            public float Headway, Accel;        // scales of the IDM time gap and acceleration
            public float Politeness, Threshold, KeepRight;   // MOBIL
            public float AmberDecel;            // brakes for amber when it can stop at this deceleration (m/s2)
        }

        public static readonly Profile[] Profiles =
        {
            new Profile { Name = "calm",    Share = 0.25f, DesireMin = 0.82f, DesireMax = 0.95f, Headway = 1.25f, Accel = 0.85f, Politeness = 0.5f,  Threshold = 0.35f, KeepRight = 0.18f, AmberDecel = 4.0f },
            new Profile { Name = "normal",  Share = 0.55f, DesireMin = 0.92f, DesireMax = 1.06f, Headway = 1.0f,  Accel = 1.0f,  Politeness = 0.3f,  Threshold = 0.25f, KeepRight = 0.12f, AmberDecel = 3.5f },
            new Profile { Name = "hurried", Share = 0.20f, DesireMin = 1.04f, DesireMax = 1.16f, Headway = 0.75f, Accel = 1.25f, Politeness = 0.1f,  Threshold = 0.12f, KeepRight = 0.05f, AmberDecel = 2.6f },
        };
        /// <summary>Drivers spawned so far, per profile.</summary>
        public readonly int[] ProfileCounts = new int[3];

        /// <summary>0 off, 1 light, 2 normal, 3 heavy. Set from the settings.</summary>
        public static int Density = 2;
        /// <summary>The player's car (set by the drive session).</summary>
        public static Rigidbody Player;
        public static TrafficSystem Instance { get; private set; }
        /// <summary>Weather (M4-1): scale of every driver's desired speed, and of the time gap they keep.</summary>
        public static float WeatherSpeed = 1f, WeatherHeadway = 1f;
        static readonly int[] Targets = { 0, 16, 34, 60 };

        public float spawnMin = 90f, spawnMax = 340f, despawnDistance = 430f;

        // IDM parameters (urban): max acceleration, comfortable deceleration, jam gap, time headway; the player's half length
        const float AMax = 1.5f, BComf = 2.4f, S0 = 2.2f, Headway = 1.35f, PlayerHalf = 2.4f;

        sealed class Car
        {
            public TrafficCar view;
            public int prefab, profile;
            public int lane, next = -1;
            public float s, v, desire, stuck;
            public float half = 2.4f, aMax = AMax, headway = Headway;   // half the body length; this driver's IDM values
            public bool braking;
            // lane change: signalling (pending >= 0), then moving (from >= 0, t 0..1)
            public int lcPending = -1, lcFrom = -1, lcDir;
            public float lcSignal, lcT, lcDur, nextDecision;
        }

        readonly List<Car> _cars = new List<Car>();
        List<Car>[] _onLane;
        List<int>[] _pred;
        readonly List<int> _roadLanes = new List<int>();
        Stack<TrafficCar>[] _pool;
        float _nextSpawn;
        bool _initialFill = true;
        System.Random _rnd = new System.Random(7);

        public int CarCount => _cars.Count;
        /// <summary>Lane changes completed since the map loaded.</summary>
        public int LaneChanges { get; private set; }
        /// <summary>Times two AI cars' bodies overlapped (should stay 0).</summary>
        public int Overlaps { get; private set; }
        /// <summary>Checks (twice a second) that found an AI car over a pedestrian on a crossing (should stay 0).</summary>
        public int PedestrianOverlaps { get; private set; }
        /// <summary>Road lanes with a same-direction lane beside them (left, right).</summary>
        public int AdjacentLanes { get; private set; }

        // MOBIL parameters
        const float SafeDecel = 3.5f;   // the new follower must not have to brake harder (politeness, threshold and keep-right bias: per driver)
        int[] _left, _right;
        readonly HashSet<long> _overlapping = new HashSet<long>();
        float _nextOverlapCheck;

        void Awake()
        {
            Instance = this;
            if (graph == null || graph.lanes.Length == 0) { enabled = false; return; }
            int n = graph.lanes.Length;
            _onLane = new List<Car>[n];
            _pred = new List<int>[n];
            for (int i = 0; i < n; i++) { _onLane[i] = new List<Car>(4); _pred[i] = new List<int>(2); }
            for (int i = 0; i < n; i++)
            {
                var l = graph.lanes[i];
                for (int k = 0; k < l.nextCount; k++) _pred[graph.next[l.nextStart + k]].Add(i);
                if (l.junction < 0 && l.length > 25f) _roadLanes.Add(i);
            }
            BuildAdjacency();
            _pool = new Stack<TrafficCar>[carPrefabs.Length];
            for (int i = 0; i < _pool.Length; i++) _pool[i] = new Stack<TrafficCar>();
            // One of each vehicle made now, while the map loads, rather than the first time it spawns (a hitch while driving)
            for (int i = 0; i < carPrefabs.Length; i++)
            {
                if (carPrefabs[i] == null) continue;
                var warm = Instantiate(carPrefabs[i], transform);
                warm.gameObject.SetActive(false);
                _pool[i].Push(warm);
            }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------------ simulation

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 pp = Player != null ? Player.position : Vector3.zero;
            Vector3 pv = Player != null ? Player.linearVelocity : Vector3.zero;
            bool havePlayer = Player != null;

            foreach (var list in _onLane) if (list.Count > 1) list.Sort((a, b) => a.s.CompareTo(b.s));

            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                var c = _cars[i];
                var lane = graph.lanes[c.lane];
                if (c.next < 0 && lane.nextCount > 0) c.next = ChooseNext(c.lane);

                float gap = float.MaxValue, leaderV = 0f;
                Leader(c, ref gap, ref leaderV);
                if (lane.junction < 0 && c.next >= 0) JunctionStop(c, ref gap, ref leaderV, havePlayer, pp, pv);
                if (havePlayer) PlayerObstacle(c, pp, pv, ref gap, ref leaderV);
                CrosserObstacle(c, ref gap, ref leaderV);

                float v0 = Mathf.Max(1f, lane.speed * c.desire * WeatherSpeed);
                // Slow early for a sharp connector ahead
                if (c.next >= 0)
                {
                    float vNext = graph.lanes[c.next].speed * c.desire * WeatherSpeed;
                    float remain = lane.length - c.s;
                    float allowed = Mathf.Sqrt(vNext * vNext + 2f * BComf * Mathf.Max(0f, remain - 2f));
                    v0 = Mathf.Min(v0, allowed);
                }
                float acc = Idm(c.v, v0, gap, leaderV, c.aMax, c.headway);
                LaneChangeStep(c, dt, pp, pv, havePlayer);
                c.v = Mathf.Max(0f, c.v + acc * dt);
                c.braking = acc < -0.8f || (c.v < 0.3f && gap < 8f);
                c.s += c.v * dt;
                c.stuck = c.v < 0.2f ? c.stuck + dt : 0f;

                // Lane transitions
                while (c.s >= graph.lanes[c.lane].length)
                {
                    float over = c.s - graph.lanes[c.lane].length;
                    if (c.next < 0) { Remove(i); goto nextCar; }
                    FinishChange(c);
                    _onLane[c.lane].Remove(c);
                    c.lane = c.next; c.s = over; c.next = -1;
                    _onLane[c.lane].Add(c);
                    if (graph.lanes[c.lane].nextCount > 0) c.next = ChooseNext(c.lane);
                }

                graph.Sample(c.lane, c.s, out var pos, out var tan);
                if (c.lcFrom >= 0)
                {
                    // Blend from the old lane to the new one along a smooth S
                    float sFrom = c.s * graph.lanes[c.lcFrom].length / Mathf.Max(1f, graph.lanes[c.lane].length);
                    graph.Sample(c.lcFrom, sFrom, out var p0, out var t0);
                    float u = c.lcT * c.lcT * (3f - 2f * c.lcT);
                    float du = 6f * c.lcT * (1f - c.lcT) / Mathf.Max(0.5f, c.lcDur * Mathf.Max(1f, c.v));   // per metre travelled
                    Vector3 lateral = pos - p0;
                    pos = Vector3.Lerp(p0, pos, u);
                    tan = (Vector3.Lerp(t0, tan, u) + lateral * du).normalized;
                }
                c.view.Pose(pos, tan, c.v, dt, c.braking);
                nextCar:;
            }

            if (Time.time >= _nextOverlapCheck) { _nextOverlapCheck = Time.time + 0.5f; CountOverlaps(); }
            if (Time.time >= _nextSpawn)
            {
                _nextSpawn = Time.time + (_initialFill ? 0f : 0.25f);
                ManagePopulation(pp, havePlayer);
            }
        }

        int ChooseNext(int lane)
        {
            var l = graph.lanes[lane];
            if (l.nextCount == 0) return -1;
            if (l.nextCount == 1) return graph.next[l.nextStart];
            // Prefer going straight, then right, then left
            float total = 0f;
            for (int k = 0; k < l.nextCount; k++) total += Weight(graph.next[l.nextStart + k]);
            float r = (float)_rnd.NextDouble() * total;
            for (int k = 0; k < l.nextCount; k++)
            {
                int cand = graph.next[l.nextStart + k];
                r -= Weight(cand);
                if (r <= 0f) return cand;
            }
            return graph.next[l.nextStart + l.nextCount - 1];
        }

        float Weight(int lane) { int t = graph.lanes[lane].turn; return t == 0 ? 3f : t == 1 ? 1.5f : t == 2 ? 1f : 0.35f; }

        void Leader(Car c, ref float gap, ref float leaderV)
        {
            var list = _onLane[c.lane];
            int idx = list.IndexOf(c);
            if (idx >= 0 && idx + 1 < list.Count)
            {
                var o = list[idx + 1];
                gap = o.s - c.s - c.half - o.half; leaderV = o.v;
                return;
            }
            // Look ahead into the next two lanes
            float dist = graph.lanes[c.lane].length - c.s;
            int ln = c.next;
            for (int depth = 0; depth < 2 && ln >= 0 && dist < 120f; depth++)
            {
                var l2 = _onLane[ln];
                if (l2.Count > 0)
                {
                    var o = l2[0];
                    gap = dist + o.s - c.half - o.half; leaderV = o.v;
                    return;
                }
                dist += graph.lanes[ln].length;
                var L = graph.lanes[ln];
                ln = L.nextCount == 1 ? graph.next[L.nextStart] : -1;
            }
        }

        void JunctionStop(Car c, ref float gap, ref float leaderV, bool havePlayer, Vector3 pp, Vector3 pv)
        {
            var lane = graph.lanes[c.lane];
            var conn = graph.lanes[c.next];
            if (conn.junction < 0) return;
            float remain = lane.length - c.s;
            if (remain > 70f) return;
            bool signalStop = false, conflictStop = false;
            var j = graph.junctions[conn.junction];
            // Where to wait: at a signal, behind the painted stop line (StopLineSetback before the lane end);
            // elsewhere at the lane end. As a bumper gap for IDM (S0 then leaves about a metre).
            float toLine = j.signal ? remain - CityGraph.StopLineSetback - c.half : remain - c.half;
            if (j.signal)
            {
                var st = SignalClock.Get(j.greenTime, j.cycleOffset, conn.signalGroup, Time.time);
                if (st == SignalClock.State.Red) signalStop = true;
                else if (st == SignalClock.State.Amber && toLine > c.v * c.v / (2f * Profiles[c.profile].AmberDecel) + 1f) signalStop = true;
            }
            if (!signalStop)
            {
                float tSelf = remain / Mathf.Max(0.5f, c.v);
                for (int k = 0; k < conn.conflictCount && !conflictStop; k++)
                {
                    int other = graph.conflicts[conn.conflictStart + k];
                    // A crossing connector in use
                    if (_onLane[other].Count > 0) { conflictStop = true; break; }
                    // Someone about to enter a crossing connector: who goes first
                    if (!AboutToEnter(other, out float tOther)) continue;
                    var ol = graph.lanes[other];
                    bool theirs;
                    if (!j.signal) theirs = ol.roadClass > conn.roadClass || (ol.roadClass == conn.roadClass && tOther < tSelf);
                    else if (conn.turn == 2 && ol.turn != 2) theirs = true;       // a permissive left yields to oncoming traffic
                    else if (ol.turn == 2 && conn.turn != 2) theirs = false;
                    else theirs = tOther < tSelf;                                  // otherwise the first to arrive goes
                    if (theirs) conflictStop = true;
                }
                // The player's car: AI cars that must give way (turning left across oncoming traffic, a U-turn,
                // or any move at an unsignalized junction) also give way to the player heading into the junction
                if (!conflictStop && havePlayer && (!j.signal || conn.turn >= 2) && PlayerHeadingInto(c, j, conn.turn == 0, pp, pv)) conflictStop = true;
                if (!conflictStop && conn.nextCount == 1)
                {
                    int exitLane = graph.next[conn.nextStart];
                    // Merging: another connector into the same exit lane is in use
                    foreach (int p in _pred[exitLane])
                        if (p != c.next && graph.lanes[p].junction >= 0 && _onLane[p].Count > 0) { conflictStop = true; break; }
                    // The exit lane must have room, so the junction never blocks
                    var exit = _onLane[exitLane];
                    if (exit.Count > 0 && exit[0].s < exit[0].half + c.half + 3f && exit[0].v < 2f) conflictStop = true;
                }
            }
            // Already over the line when the light changed: carry on. A conflict always makes it wait.
            if (signalStop && toLine < 0f) signalStop = false;
            float stopGap = toLine + (S0 - 1f);
            if ((signalStop || conflictStop) && stopGap < gap) { gap = Mathf.Max(0.1f, stopGap); leaderV = 0f; }
        }

        /// <summary>True if a moving car is about to enter the connector (on its approach, heading for it, within reach), with its time to the line.</summary>
        bool AboutToEnter(int connector, out float time)
        {
            time = float.MaxValue;
            foreach (int p in _pred[connector])
                foreach (var o in _onLane[p])
                {
                    if (o.next != connector || o.v < 0.5f) continue;   // turning elsewhere, or waiting
                    float rem = graph.lanes[p].length - o.s;
                    if (rem > 22f + o.v * 2f) continue;
                    time = Mathf.Min(time, rem / o.v);
                }
            return time < float.MaxValue;
        }

        /// <summary>
        /// True if the player's car is heading into this junction, due within 6 s (or standing in it), and is
        /// not travelling this car's way. The traffic does not know which lane the player is in, so it
        /// treats any such approach as a path it must give way to.
        /// </summary>
        static bool PlayerHeadingInto(Car c, CityGraph.Junction j, bool straight, Vector3 pp, Vector3 pv)
        {
            Vector3 toJ = j.position - pp;
            if (Mathf.Abs(toJ.y) > 3f) return false;   // a flyover or a tunnel
            toJ.y = 0f;
            float dist = toJ.magnitude;
            if (dist > 50f) return false;
            Vector3 v = pv; v.y = 0f;
            float sp = v.magnitude;
            if (sp < 1.5f) return dist < 9f;   // standing in the junction
            if (Vector3.Dot(v, toJ) < 0.3f * sp * dist) return false;   // not heading into it
            if (dist / sp > 6f) return false;
            Vector3 cf = c.view.transform.forward; cf.y = 0f;
            float along = Vector3.Dot(v / sp, cf.normalized);
            if (along > 0.7f) return false;              // the same way as this car: behind or beside it, not crossing
            if (straight && along < -0.7f) return false; // oncoming while this car goes straight on: the paths do not cross
            return true;
        }

        void PlayerObstacle(Car c, Vector3 pp, Vector3 pv, ref float gap, ref float leaderV)
        {
            var t = c.view.transform;
            Vector3 d = pp - t.position;
            if (d.sqrMagnitude > 70f * 70f) return;
            if (Mathf.Abs(d.y) > 3f) return;   // on a flyover above or a road below
            Vector3 f = t.forward;
            float ahead = Vector3.Dot(d, f);
            if (ahead < 0f) return;
            float lateral = Mathf.Abs(Vector3.Dot(d, t.right));
            if (lateral > 2.3f) return;
            float g = ahead - c.half - PlayerHalf;
            if (g < gap) { gap = g; leaderV = Mathf.Max(0f, Vector3.Dot(pv, f)); }
        }

        /// <summary>Pedestrians on a road crossing ahead (M4-4): stop about a metre short of them.</summary>
        void CrosserObstacle(Car c, ref float gap, ref float leaderV)
        {
            var crossers = PedestrianSystem.Crossers;
            if (crossers.Count == 0) return;
            var t = c.view.transform;
            Vector3 f = t.forward, r = t.right, p0 = t.position;
            foreach (var q in crossers)
            {
                Vector3 d = q - p0;
                if (d.sqrMagnitude > 45f * 45f || Mathf.Abs(d.y) > 3f) continue;
                float ahead = Vector3.Dot(d, f);
                if (ahead < 0f) continue;
                // a wider band than the car, so someone about to step in front is seen too
                if (Mathf.Abs(Vector3.Dot(d, r)) > 2.6f) continue;
                float g = ahead - c.half - 1.2f;
                if (g < gap) { gap = g; leaderV = 0f; }
            }
        }

        // ------------------------------------------------------------------ lane changes (MOBIL)

        /// <summary>
        /// Finds, for each road lane, the same-direction lane beside it: parallel (tangents within
        /// 14 degrees), 2.4 to 4.6 m to the side at the middle and still 2 to 5 m apart at a quarter
        /// and three quarters of the way, and of similar length. The graph has no lane-group data,
        /// so this is measured from the lane geometry.
        /// </summary>
        void BuildAdjacency()
        {
            int n = graph.lanes.Length;
            _left = new int[n]; _right = new int[n];
            var mid = new Vector3[n]; var tan = new Vector3[n];
            var grid = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                _left[i] = _right[i] = -1;
                var l = graph.lanes[i];
                if (l.junction >= 0 || l.length < 30f) continue;
                graph.Sample(i, l.length * 0.5f, out mid[i], out tan[i]);
                var k = new Vector2Int(Mathf.FloorToInt(mid[i].x / 20f), Mathf.FloorToInt(mid[i].z / 20f));
                if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>(4);
                list.Add(i);
            }
            int found = 0;
            for (int i = 0; i < n; i++)
            {
                var li = graph.lanes[i];
                if (li.junction >= 0 || li.length < 30f) continue;
                Vector3 right = new Vector3(tan[i].z, 0f, -tan[i].x).normalized;
                var k = new Vector2Int(Mathf.FloorToInt(mid[i].x / 20f), Mathf.FloorToInt(mid[i].z / 20f));
                float bestL = 9f, bestR = 9f;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!grid.TryGetValue(new Vector2Int(k.x + dx, k.y + dz), out var list)) continue;
                        foreach (int j in list)
                        {
                            if (j == i) continue;
                            var lj = graph.lanes[j];
                            float ratio = lj.length / li.length;
                            if (ratio < 0.8f || ratio > 1.25f) continue;
                            if (Vector3.Dot(tan[i], tan[j]) < 0.97f) continue;
                            Vector3 d = mid[j] - mid[i];
                            if (Mathf.Abs(d.y) > 1f || Mathf.Abs(Vector3.Dot(d, tan[i])) > li.length * 0.15f) continue;
                            float lat = Vector3.Dot(d, right);
                            if (Mathf.Abs(lat) < 2.4f || Mathf.Abs(lat) > 4.6f) continue;
                            if (!StaysBeside(i, j, 0.25f) || !StaysBeside(i, j, 0.75f)) continue;
                            if (lat > 0f && lat < bestR) { bestR = lat; _right[i] = j; }
                            if (lat < 0f && -lat < bestL) { bestL = -lat; _left[i] = j; }
                        }
                    }
                if (_left[i] >= 0 || _right[i] >= 0) found++;
            }
            AdjacentLanes = found;
            Debug.Log($"[MASAR] Traffic: {found} road lanes have a lane beside them for lane changes");
        }

        bool StaysBeside(int i, int j, float f)
        {
            graph.Sample(i, graph.lanes[i].length * f, out var a, out _);
            graph.Sample(j, graph.lanes[j].length * f, out var b, out _);
            float d = Vector3.Distance(a, b);
            return d > 2f && d < 5f;
        }

        /// <summary>IDM acceleration for one driver (their maximum acceleration and time gap; the weather lengthens the gap).</summary>
        static float Idm(float v, float v0, float gap, float leaderV, float aMax, float headway)
        {
            float acc = aMax * (1f - Mathf.Pow(v / Mathf.Max(1f, v0), 4f));
            if (gap < 1e5f)
            {
                float sStar = S0 + Mathf.Max(0f, v * headway * WeatherHeadway + v * (v - leaderV) / (2f * Mathf.Sqrt(aMax * BComf)));
                float g = Mathf.Max(0.1f, gap);
                acc -= aMax * (sStar / g) * (sStar / g);
            }
            return Mathf.Clamp(acc, -9f, aMax);
        }

        /// <summary>Car ahead of and behind arc length s on a lane (excluding one car).</summary>
        void Neighbours(int lane, float s, Car self, out Car lead, out Car follow)
        {
            lead = follow = null;
            foreach (var o in _onLane[lane])
            {
                if (o == self) continue;
                if (o.s > s) { if (lead == null || o.s < lead.s) lead = o; }
                else if (follow == null || o.s > follow.s) follow = o;
            }
        }

        /// <summary>The player as a leader for a slot on a lane: the gap ahead, MaxValue if not in the way, or -1 if beside or just behind (unsafe).</summary>
        float PlayerGap(int lane, float s, float half, Vector3 pp, Vector3 pv, bool havePlayer, out float leaderV)
        {
            leaderV = 0f;
            if (!havePlayer) return float.MaxValue;
            graph.Sample(lane, s, out var p, out var t);
            Vector3 d = pp - p;
            if (d.sqrMagnitude > 80f * 80f || Mathf.Abs(d.y) > 3f) return float.MaxValue;
            float along = Vector3.Dot(d, t);
            float lat = Mathf.Abs(Vector3.Dot(d, new Vector3(t.z, 0f, -t.x)));
            if (lat > 2.3f) return float.MaxValue;
            if (along < half + PlayerHalf + 3f && along > -(half + PlayerHalf + 10f)) return -1f;
            if (along < 0f) return float.MaxValue;
            leaderV = Mathf.Max(0f, Vector3.Dot(pv, t));
            return along - half - PlayerHalf;
        }

        /// <summary>MOBIL incentive for moving c to lane t, minus the threshold (NaN if unsafe).</summary>
        float Incentive(Car c, int t, int dir, Vector3 pp, Vector3 pv, bool havePlayer)
        {
            var cur = graph.lanes[c.lane];
            var tl = graph.lanes[t];
            float sT = c.s * tl.length / Mathf.Max(1f, cur.length);
            if (tl.length - sT < 35f) return float.NaN;
            // own acceleration now (cars and the player only: junction stops are the same in both lanes)
            Neighbours(c.lane, c.s, c, out var curLead, out var oldFollow);
            float gapCur = curLead != null ? curLead.s - c.s - c.half - curLead.half : float.MaxValue, vCur = curLead != null ? curLead.v : 0f;
            float pg = PlayerGap(c.lane, c.s, c.half, pp, pv, havePlayer, out float pvCur);
            if (pg >= 0f && pg < gapCur) { gapCur = pg; vCur = pvCur; }
            float v0c = Mathf.Max(1f, cur.speed * c.desire * WeatherSpeed);
            float aCur = Idm(c.v, v0c, gapCur, vCur, c.aMax, c.headway);
            // in the target lane
            Neighbours(t, sT, c, out var lead, out var follow);
            float gapF = lead != null ? lead.s - sT - c.half - lead.half : float.MaxValue, vF = lead != null ? lead.v : 0f;
            float gapB = follow != null ? sT - follow.s - c.half - follow.half : float.MaxValue;
            if (gapF < 3f || gapB < 3f) return float.NaN;
            float pgT = PlayerGap(t, sT, c.half, pp, pv, havePlayer, out float pvT);
            if (pgT < 0f) return float.NaN;
            if (pgT < gapF) { gapF = pgT; vF = pvT; }
            float aNew = Idm(c.v, Mathf.Max(1f, tl.speed * c.desire * WeatherSpeed), gapF, vF, c.aMax, c.headway);
            float folGain = 0f;
            if (follow != null)
            {
                float v0f = Mathf.Max(1f, tl.speed * follow.desire * WeatherSpeed);
                float aFolNew = Idm(follow.v, v0f, gapB, c.v, follow.aMax, follow.headway);
                if (aFolNew < -SafeDecel) return float.NaN;
                float gapOld = lead != null ? lead.s - follow.s - lead.half - follow.half : float.MaxValue;
                folGain += aFolNew - Idm(follow.v, v0f, gapOld, lead != null ? lead.v : 0f, follow.aMax, follow.headway);
            }
            if (oldFollow != null)
            {
                float v0o = Mathf.Max(1f, cur.speed * oldFollow.desire * WeatherSpeed);
                float gapNow = c.s - oldFollow.s - c.half - oldFollow.half;
                float gapAfter = curLead != null ? curLead.s - oldFollow.s - curLead.half - oldFollow.half : float.MaxValue;
                folGain += Idm(oldFollow.v, v0o, gapAfter, curLead != null ? curLead.v : 0f, oldFollow.aMax, oldFollow.headway) - Idm(oldFollow.v, v0o, gapNow, c.v, oldFollow.aMax, oldFollow.headway);
            }
            var pr = Profiles[c.profile];
            float bias = dir > 0 ? pr.KeepRight : -pr.KeepRight;
            return aNew - aCur + pr.Politeness * folGain + bias - pr.Threshold;
        }

        void LaneChangeStep(Car c, float dt, Vector3 pp, Vector3 pv, bool havePlayer)
        {
            if (c.lcFrom >= 0)
            {
                c.lcT += dt / c.lcDur;
                if (c.lcT >= 1f) FinishChange(c);
                return;
            }
            if (c.lcPending >= 0)
            {
                c.lcSignal -= dt;
                if (c.lcSignal > 0f) return;
                int t = c.lcPending;
                c.lcPending = -1;
                if (graph.lanes[c.lane].junction >= 0 || float.IsNaN(Incentive(c, t, c.lcDir, pp, pv, havePlayer))) { c.view.SetIndicator(0); return; }
                // go: the car occupies both lanes until it is across
                float sT = c.s * graph.lanes[t].length / Mathf.Max(1f, graph.lanes[c.lane].length);
                c.lcFrom = c.lane;
                c.lane = t; c.s = sT; c.lcT = 0f;
                c.lcDur = Mathf.Clamp(4f - c.v * 0.08f, 2.5f, 4f);
                _onLane[t].Add(c);
                c.next = graph.lanes[t].nextCount > 0 ? ChooseNext(t) : -1;
                return;
            }
            if (Time.time < c.nextDecision) return;
            c.nextDecision = Time.time + 0.8f + (float)_rnd.NextDouble() * 0.7f;
            var lane = graph.lanes[c.lane];
            if (lane.junction >= 0 || c.s < 8f || lane.length - c.s < 45f) return;
            float best = 0f; int bestLane = -1, bestDir = 0;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int t = dir < 0 ? _left[c.lane] : _right[c.lane];
                if (t < 0) continue;
                float inc = Incentive(c, t, dir, pp, pv, havePlayer);
                if (!float.IsNaN(inc) && inc > best) { best = inc; bestLane = t; bestDir = dir; }
            }
            if (bestLane < 0) return;
            c.lcPending = bestLane; c.lcDir = bestDir; c.lcSignal = 1.1f;
            c.view.SetIndicator(bestDir);
        }

        void FinishChange(Car c)
        {
            if (c.lcPending >= 0) { c.lcPending = -1; c.view.SetIndicator(0); }
            if (c.lcFrom < 0) return;
            _onLane[c.lcFrom].Remove(c);
            c.lcFrom = -1;
            c.view.SetIndicator(0);
            LaneChanges++;
        }

        void CountOverlaps()
        {
            for (int a = 0; a < _cars.Count; a++)
            {
                var ta = _cars[a].view.transform;
                Vector3 pa = ta.position, fa = ta.forward, ra = ta.right;
                // AI car body over a pedestrian on a crossing (should stay 0)
                foreach (var q in PedestrianSystem.Crossers)
                {
                    Vector3 d = q - pa;
                    if (Mathf.Abs(d.y) < 2f && Mathf.Abs(Vector3.Dot(d, fa)) < _cars[a].half && Mathf.Abs(Vector3.Dot(d, ra)) < 1.0f)
                    {
                        PedestrianOverlaps++;
                        Debug.Log($"[MASAR] Traffic: AI car over a crossing pedestrian at ({q.x:F0}, {q.z:F0}): {Describe(_cars[a])}");
                    }
                }
                for (int b = a + 1; b < _cars.Count; b++)
                {
                    Vector3 d = _cars[b].view.transform.position - pa;
                    long key = ((long)_cars[a].view.GetInstanceID() << 32) ^ (uint)_cars[b].view.GetInstanceID();
                    // bodies overlap by more than about a metre along, or 0.3 m across
                    float along = _cars[a].half + _cars[b].half - 1f;
                    bool hit = d.sqrMagnitude < 49f && Mathf.Abs(d.y) < 2f && Mathf.Abs(Vector3.Dot(d, fa)) < along && Mathf.Abs(Vector3.Dot(d, ra)) < 1.5f;
                    if (hit)
                    {
                        if (_overlapping.Add(key))
                        {
                            Overlaps++;
                            Debug.Log($"[MASAR] Traffic overlap #{Overlaps} at ({pa.x:F0}, {pa.z:F0}): {Describe(_cars[a])} | {Describe(_cars[b])}");
                        }
                    }
                    else _overlapping.Remove(key);
                }
            }
        }

        /// <summary>A car's state for the overlap log: lane (and junction), position on it, speed, lane change, next lane.</summary>
        string Describe(Car c)
        {
            var l = graph.lanes[c.lane];
            return $"{c.view.name} lane {c.lane}{(l.junction >= 0 ? $" (junction {l.junction}, turn {l.turn})" : "")} s {c.s:F1}/{l.length:F1} v {c.v:F1}" +
                   $"{(c.lcFrom >= 0 ? $" changing from {c.lcFrom} t {c.lcT:F2}" : "")}{(c.lcPending >= 0 ? $" signalling to {c.lcPending}" : "")} next {c.next} {Profiles[c.profile].Name}";
        }

        // ------------------------------------------------------------------ population

        void ManagePopulation(Vector3 pp, bool havePlayer)
        {
            int target = Targets[Mathf.Clamp(Density, 0, 3)];
            if (!havePlayer) target = 0;
            var cam = Camera.main;
            // Remove far cars, long-stuck cars that nobody sees, and the excess
            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                var c = _cars[i];
                float d = (c.view.transform.position - pp).magnitude;
                bool visible = cam != null && Visible(cam, c.view.transform.position);
                if (d > despawnDistance || (c.stuck > 45f && !visible) || (_cars.Count > target && !visible && d > 120f))
                    Remove(i);
            }
            int budget = _initialFill ? target : 2;
            for (int tries = 0; tries < budget * 6 && budget > 0 && _cars.Count < target; tries++)
            {
                int lane = _roadLanes[_rnd.Next(_roadLanes.Count)];
                var l = graph.lanes[lane];
                float s = (float)_rnd.NextDouble() * l.length;
                graph.Sample(lane, s, out var pos, out var tan);
                float d = (pos - pp).magnitude;
                float min = _initialFill ? 35f : spawnMin;
                if (d < min || d > spawnMax) continue;
                if (cam != null && Visible(cam, pos) && d < 240f) continue;
                bool free = true;
                foreach (var o in _onLane[lane]) if (Mathf.Abs(o.s - s) < 14f) { free = false; break; }
                if (!free) continue;
                Spawn(lane, s, Mathf.Min(l.speed * 0.6f, 9f));
                budget--;
            }
            _initialFill = false;
        }

        static bool Visible(Camera cam, Vector3 p)
        {
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        void Spawn(int lane, float s, float v)
        {
            if (carPrefabs == null || carPrefabs.Length == 0) return;
            int p = _rnd.Next(carPrefabs.Length);
            TrafficCar view = _pool[p].Count > 0 ? _pool[p].Pop() : Instantiate(carPrefabs[p], transform);
            view.gameObject.SetActive(true);
            // a driver profile by its share
            float r = (float)_rnd.NextDouble();
            int prof = 0;
            while (prof < Profiles.Length - 1 && r > Profiles[prof].Share) { r -= Profiles[prof].Share; prof++; }
            var pr = Profiles[prof];
            ProfileCounts[prof]++;
            var c = new Car { view = view, prefab = p, profile = prof, lane = lane, s = s, v = v,
                              desire = Mathf.Lerp(pr.DesireMin, pr.DesireMax, (float)_rnd.NextDouble()),
                              half = view.length * 0.5f, aMax = AMax * pr.Accel * view.accel, headway = Headway * pr.Headway,
                              nextDecision = Time.time + 2f + (float)_rnd.NextDouble() * 2f };
            view.SetIndicator(0);
            graph.Sample(lane, s, out var pos, out var tan);
            view.Place(pos, tan);
            _cars.Add(c);
            _onLane[lane].Add(c);
        }

        void Remove(int i)
        {
            var c = _cars[i];
            _onLane[c.lane].Remove(c);
            if (c.lcFrom >= 0) _onLane[c.lcFrom].Remove(c);
            c.view.SetIndicator(0);
            c.view.gameObject.SetActive(false);
            _pool[c.prefab].Push(c.view);
            _cars.RemoveAt(i);
        }
    }
}
