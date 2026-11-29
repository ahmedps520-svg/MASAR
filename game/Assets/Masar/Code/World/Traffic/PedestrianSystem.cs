using System.Collections.Generic;
using UnityEngine;

namespace Masar.World.Traffic
{
    /// <summary>
    /// Pedestrians on the sidewalk walkways of a <see cref="CityGraph"/> (Month 2 v1). They walk on the
    /// right of the walkway, stop for the player's car when it comes at them, and spawn out of view
    /// around the player. At a walkway's end they turn back, or (Month 4, M4-4) cross the road there:
    /// at a signalized junction, across an arm whose traffic has red, starting only when enough red
    /// time is left to get across. AI cars stop for anyone on a crossing (<see cref="Crossers"/>).
    /// The crossings are found when the map loads: pairs of walkway ends near a signalized junction,
    /// 6 to 38 m apart, whose straight line crosses that junction's approach lanes at close to a right
    /// angle. There are no painted zebra crossings on the map; these follow the signals only.
    /// The bodies are placeholders (<see cref="Pedestrian"/>) until real characters are imported.
    /// </summary>
    public sealed class PedestrianSystem : MonoBehaviour
    {
        public CityGraph graph;
        public Pedestrian[] prefabs;
        public static int Density = 2;
        static readonly int[] Targets = { 0, 18, 40, 70 };
        public float spawnMin = 30f, spawnMax = 150f, despawnDistance = 190f;

        /// <summary>Positions of the pedestrians on a crossing now (read by the traffic).</summary>
        public static readonly List<Vector3> Crossers = new List<Vector3>(16);

        sealed class Ped
        {
            public Pedestrian view; public int prefab, walk, dir; public float s, speed, pause;
            public int cross = -1; public bool fromA, waiting; public float crossT, wait;
        }

        sealed class Crossing
        {
            public Vector3 a, b;            // walkway ends
            public int walkA, endA, walkB, endB, junction, group;
            public float length, roadY = float.NaN;
        }

        readonly List<Ped> _peds = new List<Ped>();
        Stack<Pedestrian>[] _pool;
        System.Random _rnd = new System.Random(11);
        float _next;
        bool _initial = true;
        readonly List<Crossing> _crossings = new List<Crossing>();
        readonly Dictionary<int, List<int>> _crossAt = new Dictionary<int, List<int>>();   // walk * 2 + end -> crossings
        readonly List<int> _nearCross = new List<int>();

        public int Count => _peds.Count;
        public int CrossingCount => _crossings.Count;
        /// <summary>Road crossings started and finished since the map loaded.</summary>
        public int CrossingsStarted { get; private set; }
        public int CrossingsDone { get; private set; }
        /// <summary>Crossings cut short because the pedestrian was removed (far from the player) on the way.</summary>
        public int CrossingsCut { get; private set; }

        /// <summary>The signalized junction of the crossing nearest p (QA), or p if there are none.</summary>
        public Vector3 NearestCrossingJunction(Vector3 p)
        {
            float best = float.MaxValue; Vector3 at = p;
            foreach (var c in _crossings)
            {
                float d = (c.a - p).sqrMagnitude;
                if (d < best) { best = d; at = graph.junctions[c.junction].position; }
            }
            return at;
        }

        const float CrossSpeed = 1.3f;

        void Awake()
        {
            Crossers.Clear();
            if (graph == null || graph.walks.Length == 0 || prefabs == null || prefabs.Length == 0) { enabled = false; return; }
            _pool = new Stack<Pedestrian>[prefabs.Length];
            for (int i = 0; i < _pool.Length; i++) _pool[i] = new Stack<Pedestrian>();
            FindCrossings();
        }

        void OnDestroy() => Crossers.Clear();

        void FindCrossings()
        {
            // approach lanes of each signalized junction (lanes whose connectors enter it), with their phase
            var approaches = new Dictionary<int, List<(int lane, int group)>>();
            for (int i = 0; i < graph.lanes.Length; i++)
            {
                var l = graph.lanes[i];
                if (l.junction >= 0 || l.nextCount == 0) continue;
                var c = graph.lanes[graph.next[l.nextStart]];
                if (c.junction < 0 || !graph.junctions[c.junction].signal) continue;
                if (!approaches.TryGetValue(c.junction, out var list)) approaches[c.junction] = list = new List<(int, int)>();
                list.Add((i, c.signalGroup));
            }
            var ends = new List<(Vector3 p, int walk, int end)>();
            for (int w = 0; w < graph.walks.Length; w++)
            {
                var wk = graph.walks[w];
                ends.Add((graph.walkPoints[wk.pointStart], w, 0));
                ends.Add((graph.walkPoints[wk.pointStart + wk.pointCount - 1], w, 1));
            }
            foreach (var kv in approaches)
            {
                Vector3 jp = graph.junctions[kv.Key].position;
                var near = new List<int>();
                for (int e = 0; e < ends.Count; e++) if ((ends[e].p - jp).sqrMagnitude < 45f * 45f) near.Add(e);
                for (int x = 0; x < near.Count; x++)
                    for (int y = x + 1; y < near.Count; y++)
                    {
                        var ea = ends[near[x]]; var eb = ends[near[y]];
                        if (ea.walk == eb.walk) continue;
                        Vector3 d = eb.p - ea.p; d.y = 0f;
                        float len = d.magnitude;
                        if (len < 6f || len > 38f) continue;
                        Vector3 dir = d / len;
                        int group = -1; bool skew = false;
                        foreach (var (lane, g) in kv.Value)
                        {
                            if (!CrossesLane(ea.p, eb.p, lane, out Vector3 tan)) continue;
                            if (Mathf.Abs(Vector3.Dot(dir, tan)) > 0.42f) { skew = true; break; }
                            if (group >= 0 && group != g) { skew = true; break; }   // across two phases: not one arm
                            group = g;
                        }
                        if (skew || group < 0) continue;
                        int ci = _crossings.Count;
                        _crossings.Add(new Crossing { a = ea.p, b = eb.p, walkA = ea.walk, endA = ea.end, walkB = eb.walk, endB = eb.end, junction = kv.Key, group = group, length = len });
                        Add(ea.walk * 2 + ea.end, ci);
                        Add(eb.walk * 2 + eb.end, ci);
                    }
            }
            Debug.Log($"[MASAR] Pedestrians: {_crossings.Count} road crossings at {approaches.Count} signalized junctions");
        }

        void Add(int key, int ci)
        {
            if (!_crossAt.TryGetValue(key, out var list)) _crossAt[key] = list = new List<int>(2);
            list.Add(ci);
        }

        /// <summary>True if segment a-b crosses the lane's last 30 m (in plan), with the lane direction there.</summary>
        bool CrossesLane(Vector3 a, Vector3 b, int lane, out Vector3 tan)
        {
            tan = Vector3.forward;
            var l = graph.lanes[lane];
            int end = l.pointStart + l.pointCount - 1;
            float acc = 0f;
            for (int k = end; k > l.pointStart && acc < 30f; k--)
            {
                Vector3 p = graph.points[k - 1], q = graph.points[k];
                acc += Vector3.Distance(p, q);
                if (Intersect(new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(p.x, p.z), new Vector2(q.x, q.z)))
                {
                    tan = q - p; tan.y = 0f; tan.Normalize();
                    return true;
                }
            }
            return false;
        }

        static bool Intersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
            Vector2 r = b - a, s = d - c;
            float den = Cross(r, s);
            if (Mathf.Abs(den) < 1e-6f) return false;
            float t = Cross(c - a, s) / den, u = Cross(c - a, r) / den;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            var player = TrafficSystem.Player;
            Vector3 pp = player != null ? player.position : Vector3.zero;
            Vector3 pv = player != null ? player.linearVelocity : Vector3.zero;
            Crossers.Clear();
            for (int i = _peds.Count - 1; i >= 0; i--)
            {
                var p = _peds[i];
                if (p.cross >= 0) { StepCrossing(p, dt, pp, pv, player != null); continue; }
                var w = graph.walks[p.walk];
                float speed = p.speed;
                if (p.pause > 0f) { p.pause -= dt; speed = 0f; }
                // Stop when the player's car is coming at them
                if (player != null)
                {
                    Vector3 d = p.view.transform.position - pp;
                    if (d.sqrMagnitude < 36f && Vector3.Dot(pv, d) > 0.5f) speed = 0f;
                }
                p.s += p.dir * speed * dt;
                if (p.s <= 0f || p.s >= w.length)
                {
                    p.s = Mathf.Clamp(p.s, 0f, w.length);
                    int key = p.walk * 2 + (p.s <= 0f ? 0 : 1);
                    if (_crossAt.TryGetValue(key, out var options) && _rnd.NextDouble() < 0.7)
                    {
                        // wait at the kerb for the walk phase, then cross
                        int ci = options[_rnd.Next(options.Count)];
                        var cr = _crossings[ci];
                        p.cross = ci;
                        p.fromA = cr.walkA == p.walk && cr.endA == (key & 1);
                        p.waiting = true; p.crossT = 0f; p.wait = 0f;
                    }
                    else
                    {
                        p.dir = -p.dir;
                        p.pause = 0.6f + (float)_rnd.NextDouble() * 1.5f;
                    }
                }
                graph.SampleWalk(p.walk, p.s, out var pos, out var tan);
                Vector3 fwd = tan * p.dir;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                p.view.Pose(pos + right * 0.55f, fwd, speed, dt);
            }
            if (Time.time >= _next)
            {
                _next = Time.time + 0.3f;
                Manage(pp, player != null);
            }
        }

        void StepCrossing(Ped p, float dt, Vector3 pp, Vector3 pv, bool havePlayer)
        {
            var cr = _crossings[p.cross];
            Vector3 from = p.fromA ? cr.a : cr.b, to = p.fromA ? cr.b : cr.a;
            Vector3 dir = to - from; dir.y = 0f; dir.Normalize();
            float speed = 0f;
            if (p.waiting)
            {
                p.wait += dt;
                var j = graph.junctions[cr.junction];
                float red = SignalClock.RedRemaining(j.greenTime, j.cycleOffset, cr.group, Time.time);
                if (red > cr.length / CrossSpeed + 3f) { p.waiting = false; CrossingsStarted++; }
                else if (p.wait > 75f) { p.cross = -1; p.dir = -p.dir; return; }   // gave up: walk back along the sidewalk
            }
            else
            {
                speed = CrossSpeed;
                if (havePlayer)
                {
                    // the player's car coming at them: stop where they are
                    Vector3 d = p.view.transform.position - pp;
                    if (d.sqrMagnitude < 36f && Vector3.Dot(pv, d) > 0.5f) speed = 0f;
                }
                p.crossT += speed * dt / Mathf.Max(1f, cr.length);
                if (p.crossT >= 1f)
                {
                    // continue on the walkway at the far side, away from its end
                    int walk = p.fromA ? cr.walkB : cr.walkA, end = p.fromA ? cr.endB : cr.endA;
                    p.walk = walk; p.dir = end == 0 ? 1 : -1; p.s = end == 0 ? 0f : graph.walks[walk].length;
                    p.cross = -1;
                    CrossingsDone++;
                    return;
                }
            }
            Vector3 pos = Vector3.Lerp(from, to, p.crossT);
            // down off the kerb onto the road and up again
            if (float.IsNaN(cr.roadY))
            {
                Vector3 mid = (cr.a + cr.b) * 0.5f;
                cr.roadY = Physics.Raycast(mid + Vector3.up * 3f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : mid.y;
            }
            float edge = Mathf.Clamp01(Mathf.Min(p.crossT, 1f - p.crossT) * cr.length / 1.5f);
            pos.y = Mathf.Lerp(pos.y, cr.roadY, edge);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            p.view.Pose(pos + right * 0.55f, dir, speed, dt);
            if (!p.waiting) Crossers.Add(p.view.transform.position);
        }

        void Manage(Vector3 pp, bool havePlayer)
        {
            int target = havePlayer ? Targets[Mathf.Clamp(Density, 0, 3)] : 0;
            var cam = Camera.main;
            for (int i = _peds.Count - 1; i >= 0; i--)
            {
                var p = _peds[i];
                float d = (p.view.transform.position - pp).magnitude;
                bool vis = cam != null && Visible(cam, p.view.transform.position);
                if (d > despawnDistance || (_peds.Count > target && !vis)) Remove(i);
            }
            int budget = _initial ? target : 2;
            _nearCross.Clear();
            for (int i = 0; i < _crossings.Count; i++)
            {
                float dc = (_crossings[i].a - pp).sqrMagnitude;
                if (dc < spawnMax * spawnMax) _nearCross.Add(i);
            }
            for (int tries = 0; tries < budget * 8 && budget > 0 && _peds.Count < target; tries++)
            {
                int wk, dir; float s;
                if (_nearCross.Count > 0 && _rnd.NextDouble() < 0.35)
                {
                    // a third of the people are on their way to cross at a junction: near a crossing, walking to it
                    var cr = _crossings[_nearCross[_rnd.Next(_nearCross.Count)]];
                    bool a = _rnd.Next(2) == 0;
                    wk = a ? cr.walkA : cr.walkB;
                    int end = a ? cr.endA : cr.endB;
                    float len = graph.walks[wk].length, back = Mathf.Min(len, 3f + (float)_rnd.NextDouble() * 22f);
                    s = end == 0 ? back : len - back;
                    dir = end == 0 ? -1 : 1;
                }
                else
                {
                    wk = _rnd.Next(graph.walks.Length);
                    s = (float)_rnd.NextDouble() * graph.walks[wk].length;
                    dir = _rnd.Next(2) == 0 ? 1 : -1;
                }
                graph.SampleWalk(wk, s, out var pos, out _);
                float d = (pos - pp).magnitude;
                if (d < (_initial ? 12f : spawnMin) || d > spawnMax) continue;
                if (!_initial && cam != null && Visible(cam, pos) && d < 110f) continue;
                int pf = _rnd.Next(prefabs.Length);
                var view = _pool[pf].Count > 0 ? _pool[pf].Pop() : Instantiate(prefabs[pf], transform);
                view.gameObject.SetActive(true);
                _peds.Add(new Ped { view = view, prefab = pf, walk = wk, s = s, dir = dir, speed = 1.05f + (float)_rnd.NextDouble() * 0.45f });
                budget--;
            }
            _initial = false;
        }

        static bool Visible(Camera cam, Vector3 p)
        {
            var v = cam.WorldToViewportPoint(p + Vector3.up);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        void Remove(int i)
        {
            var p = _peds[i];
            if (p.cross >= 0 && !p.waiting) CrossingsCut++;
            p.view.gameObject.SetActive(false);
            _pool[p.prefab].Push(p.view);
            _peds.RemoveAt(i);
        }
    }
}
