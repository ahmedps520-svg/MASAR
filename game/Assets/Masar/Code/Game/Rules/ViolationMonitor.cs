using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Masar.Vehicles;
using Masar.World.Traffic;
using UnityEngine;

namespace Masar.Game.Rules
{
    /// <summary>One detected violation.</summary>
    public sealed class ViolationEvent
    {
        public Violation Id;
        public float Time;          // seconds since the drive started
        public Vector3 Position;
        public string Detail;       // e.g. "84 km/h in a 60 km/h zone"
        public int FineMin, FineMax;
        public Rule Rule => TrafficRules.Get(Id);

        public string FineText => TrafficRules.FineText(FineMin, FineMax);
    }

    /// <summary>
    /// Watches the player's car on a city map and reports traffic violations (M4-2): speeding against
    /// the limit of the lane the car is in, crossing a stop line on red, driving against the traffic,
    /// no headlights at night, in dust, rain or a tunnel, and accidents (vehicles, property,
    /// pedestrians). The rules and their sources are in <see cref="TrafficRules"/>.
    /// The car's own lane is found from the lane graph: lanes within 2.2 m of the car whose direction
    /// matches its heading. Speed limits are the map's lane limits (OSM maxspeed where tagged, else a
    /// default per road class; KNOWN_ISSUES C16).
    /// </summary>
    public sealed class ViolationMonitor : MonoBehaviour
    {
        public VehicleController Car;
        public CityGraph Graph;
        /// <summary>Set by the drive session from the time of day and weather.</summary>
        public bool PoorVisibility;

        public readonly List<ViolationEvent> Events = new List<ViolationEvent>();
        public event Action<ViolationEvent> Reported;
        /// <summary>The limit of the road the car is on (km/h, 0 = unknown).</summary>
        public int LimitKmh { get; private set; }
        public bool InTunnel { get; private set; }
        public string LogPath { get; private set; }
        /// <summary>The road lane the car is in (aligned with it, within 2.2 m), -1 in a junction or off the lanes. Read by the road examiner (M5-4).</summary>
        public int CurrentLane { get; private set; } = -1;
        /// <summary>Distance from the car's centre to the middle of <see cref="CurrentLane"/> (m).</summary>
        public float LaneOffset { get; private set; }
        /// <summary>Signed distance from the car's centre to the stop line of the signalized approach it is on (negative past it), or float.MaxValue.</summary>
        public float StopLineDistance { get; private set; } = float.MaxValue;
        /// <summary>True while that approach's light is red.</summary>
        public bool ApproachRed { get; private set; }
        /// <summary>The approach lane being watched for red lights, -1 if none.</summary>
        public int ApproachLane => _approach;

        readonly SpeedingDetector _speeding = new SpeedingDetector();
        readonly RedLightDetector _red = new RedLightDetector();
        readonly SustainedDetector _wrongWay = new SustainedDetector(2f, 3f, 2f);
        readonly SustainedDetector _lights = new SustainedDetector(5f, 5f, 2f);
        readonly ImpactClassifier _impacts = new ImpactClassifier();
        ViolationEvent _speedEvent;

        // lane segments in a 10 m grid
        readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        int[] _segLane;
        int _approach = -1;
        float _start, _nextTunnelCheck;

        const float Cell = 10f, LaneReach = 2.2f;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public static ViolationMonitor Attach(GameObject host, VehicleController car, CityGraph graph)
        {
            var m = host.GetComponent<ViolationMonitor>() ?? host.AddComponent<ViolationMonitor>();
            m.Graph = graph;
            m.SetCar(car);
            return m;
        }

        public void SetCar(VehicleController car)
        {
            Car = car;
            if (car == null) return;
            var relay = car.GetComponent<ImpactRelay>() ?? car.gameObject.AddComponent<ImpactRelay>();
            relay.Monitor = this;
        }

        void Start()
        {
            _start = Time.time;
            BuildGrid();
        }

        void BuildGrid()
        {
            _grid.Clear();
            if (Graph == null) return;
            var pts = Graph.points;
            _segLane = new int[pts.Length];
            for (int i = 0; i < _segLane.Length; i++) _segLane[i] = -1;
            for (int li = 0; li < Graph.lanes.Length; li++)
            {
                var l = Graph.lanes[li];
                int end = l.pointStart + l.pointCount - 1;
                for (int k = l.pointStart; k < end; k++)
                {
                    Vector3 a = pts[k], b = pts[k + 1];
                    _segLane[k] = li;   // segment k = points k..k+1
                    int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - LaneReach) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + LaneReach) / Cell);
                    int z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - LaneReach) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + LaneReach) / Cell);
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            long key = Key(x, z);
                            if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<int>(4);
                            list.Add(k);
                        }
                }
            }
        }

        struct Near { public int lane; public float lat, dot; }
        readonly List<Near> _near = new List<Near>(16);

        /// <summary>Lane segments within reach of p (lateral distance, heading match).</summary>
        void Query(Vector3 p, Vector3 heading)
        {
            _near.Clear();
            if (!_grid.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) return;
            var pts = Graph.points;
            foreach (int k in list)
            {
                Vector3 a = pts[k], b = pts[k + 1];
                Vector3 ab = b - a; ab.y = 0f;
                float len = ab.magnitude;
                if (len < 1e-3f) continue;
                Vector3 ap = p - a; ap.y = 0f;
                float t = Vector3.Dot(ap, ab) / (len * len);
                if (t < -0.02f || t > 1.02f) continue;
                Vector3 q = Vector3.Lerp(a, b, Mathf.Clamp01(t));
                if (Mathf.Abs(p.y - q.y) > 2.5f) continue;   // a flyover above or a road below
                Vector3 d = p - q; d.y = 0f;
                float lat = d.magnitude;
                if (lat > LaneReach) continue;
                int lane = _segLane[k];
                _near.Add(new Near { lane = lane, lat = lat, dot = Vector3.Dot(ab / len, heading) });
            }
        }

        void FixedUpdate()
        {
            if (Car == null || Graph == null || Car.Body == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 p = Car.Body.position;
            Vector3 v = Car.Body.linearVelocity; v.y = 0f;
            float speed = v.magnitude;
            Vector3 fwd = Car.transform.forward; fwd.y = 0f; fwd.Normalize();
            // Heading of travel (reversing counts as the way the car moves)
            Vector3 heading = speed > 1f ? v / speed : fwd;
            Query(p, heading);

            int lane = -1; float bestLat = float.MaxValue;
            bool aligned = false, opposed = false, nearJunction = false;
            foreach (var n in _near)
            {
                var l = Graph.lanes[n.lane];
                if (l.junction >= 0) { nearJunction = true; continue; }
                if (n.dot > 0.5f) { aligned = true; if (n.lat < bestLat) { bestLat = n.lat; lane = n.lane; } }
                else if (n.dot < -0.5f && n.lat < 1.6f) opposed = true;
            }
            if (lane >= 0) LimitKmh = Mathf.RoundToInt(Graph.lanes[lane].speed * 3.6f);
            CurrentLane = lane;
            LaneOffset = lane >= 0 ? bestLat : 0f;

            // ---- speeding
            if (_speeding.Step(dt, speed * 3.6f, LimitKmh))
            {
                TrafficRules.SpeedingFine(LimitKmh, _speeding.PeakOverKmh, out int mn, out int mx);
                _speedEvent = Report(Violation.Speeding, Loc.F("{0:F0} km/h in a {1} km/h zone", speed * 3.6f, LimitKmh), mn, mx);
            }
            if (_speedEvent != null)
            {
                // Keep the log entry at the worst moment of the episode
                TrafficRules.SpeedingFine(_speeding.LimitKmh, _speeding.PeakOverKmh, out int mn, out int mx);
                _speedEvent.Detail = Loc.F("{0:F0} km/h in a {1} km/h zone", _speeding.LimitKmh + _speeding.PeakOverKmh, Mathf.RoundToInt(_speeding.LimitKmh));
                _speedEvent.FineMin = mn; _speedEvent.FineMax = mx;
                if (!_speeding.Active) _speedEvent = null;
            }

            // ---- red light: the approach lane is the car's lane while it leads into a signalized junction
            if (lane >= 0 && SignalAhead(lane, out _, out _)) _approach = lane;
            float dist = float.MaxValue; bool red = false;
            if (_approach >= 0)
            {
                var al = Graph.lanes[_approach];
                Vector3 end = Graph.points[al.pointStart + al.pointCount - 1];
                Vector3 endTan = end - Graph.points[al.pointStart + al.pointCount - 2]; endTan.y = 0f; endTan.Normalize();
                Vector3 toEnd = end - p; toEnd.y = 0f;
                dist = Vector3.Dot(toEnd, endTan);
                float lateral = (toEnd - endTan * dist).magnitude;
                if (dist < -8f || dist > 80f || lateral > 12f || (lane >= 0 && lane != _approach && !SignalAhead(lane, out _, out _))) { _approach = -1; dist = float.MaxValue; }
                else if (SignalAhead(_approach, out var j, out int group))
                    red = SignalClock.Get(j.greenTime, j.cycleOffset, group, Time.time) == SignalClock.State.Red;
            }
            StopLineDistance = dist; ApproachRed = red;
            if (_red.Step(_approach, dist, red)) Report(Violation.RedLight, Loc.T("Crossed the stop line on red"));

            // ---- wrong way: only lanes against the car under it, outside junctions
            if (_wrongWay.Step(dt, opposed && !aligned && !nearJunction, speed))
                Report(Violation.WrongWay, Loc.F("{0:F0} km/h against the direction of the lane", speed * 3.6f));

            // ---- headlights
            if (Time.time >= _nextTunnelCheck)
            {
                _nextTunnelCheck = Time.time + 0.5f;
                InTunnel = p.y < -2f && Physics.Raycast(p + Vector3.up * 2.5f, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore);
            }
            var vis = Car.GetComponent<VehicleVisuals>();
            bool need = PoorVisibility || InTunnel;
            if (vis != null && _lights.Step(dt, need && !vis.HeadlightsOn, speed))
                Report(Violation.NoHeadlights, InTunnel ? Loc.T("Headlights off in a tunnel") : Loc.T("Headlights off in poor visibility"));
        }

        /// <summary>True if the lane leads into a signalized junction (its first connector's junction and phase).</summary>
        bool SignalAhead(int lane, out CityGraph.Junction j, out int group)
        {
            j = default; group = 0;
            var l = Graph.lanes[lane];
            if (l.nextCount == 0) return false;
            var c = Graph.lanes[Graph.next[l.nextStart]];
            if (c.junction < 0 || !Graph.junctions[c.junction].signal) return false;
            j = Graph.junctions[c.junction];
            group = c.signalGroup;
            return true;
        }

        internal void OnImpact(Collision c)
        {
            if (c.contactCount == 0) return;
            var ped = c.collider.GetComponentInParent<Pedestrian>();
            var tc = ped == null ? c.collider.GetComponentInParent<TrafficCar>() : null;
            if (ped == null && tc == null && Mathf.Abs(c.GetContact(0).normal.y) > 0.6f) return;   // road, kerb tops
            var kind = ped != null ? ImpactClassifier.Kind.Pedestrian : tc != null ? ImpactClassifier.Kind.Vehicle : ImpactClassifier.Kind.Property;
            int id = ped != null ? ped.GetInstanceID() : tc != null ? tc.GetInstanceID() : c.collider.GetInstanceID();
            float rel = c.relativeVelocity.magnitude;
            if (!_impacts.Classify(kind, id, rel, Time.time, out var vio)) return;
            Debug.Log($"[MASAR] Impact: {c.collider.name}{(c.collider.transform.parent ? " in " + c.collider.transform.parent.name : "")} ({kind}) at {rel:F1} m/s");
            float kmh = Mathf.Round(rel * 3.6f);
            Report(vio, kind == ImpactClassifier.Kind.Pedestrian ? Loc.F("Hit a pedestrian at {0} km/h", kmh)
                      : kind == ImpactClassifier.Kind.Vehicle ? Loc.F("Hit another car at {0} km/h", kmh)
                      : Loc.F("Hit a building or roadside object at {0} km/h", kmh));
        }

        /// <summary>Records a violation; the fine is the rule's unless given (speeding goes by the excess).</summary>
        ViolationEvent Report(Violation id, string detail, int min = -1, int max = -1)
        {
            var rule = TrafficRules.Get(id);
            if (min < 0) { min = rule.FineMin; max = rule.FineMax; }
            var e = new ViolationEvent { Id = id, Time = Time.time - _start, Position = Car != null ? Car.Body.position : Vector3.zero, Detail = detail, FineMin = min, FineMax = max };
            Events.Add(e);
            Debug.Log($"[MASAR] Violation: {TrafficRules.Get(id).Title} — {detail} {e.FineText} at t={e.Time:F1}s ({e.Position.x:F0}, {e.Position.z:F0})");
            Reported?.Invoke(e);
            return e;
        }

        public int Count(Violation id) { int n = 0; foreach (var e in Events) if (e.Id == id) n++; return n; }

        /// <summary>One line per violation, for the pause menu and the saved drive log.</summary>
        public string Summary()
        {
            if (Events.Count == 0) return Loc.T("No traffic violations this drive.");
            var sb = new StringBuilder();
            foreach (var e in Events)
            {
                int t = Mathf.FloorToInt(e.Time);
                sb.Append($"{t / 60}:{t % 60:00}  {e.Rule.Title}: {e.Detail}");
                if (e.FineMax > 0) sb.Append($" ({e.FineText})");
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Writes the drive's violations to Files > MASAR > drives (only if there were any).</summary>
        public string SaveLog(string label)
        {
            if (Events.Count == 0) return null;
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "drives");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, $"drive_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                var inv = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                sb.Append($"MASAR drive log ({label})\ndate={DateTime.Now:yyyy-MM-dd HH:mm}\nviolations={Events.Count}\n");
                foreach (var e in Events)
                    sb.Append($"{e.Time.ToString("F1", inv)}s\t{e.Id}\t{e.Detail}\t{e.FineText}\t{e.Rule.Source}\t{e.Position.x.ToString("F0", inv)},{e.Position.z.ToString("F0", inv)}\n");
                File.WriteAllText(path, sb.ToString());
                LogPath = path;
                return path;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MASAR] Drive log could not be saved: {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>Forwards the car's collisions to the monitor (Unity calls this on the rigidbody's object).</summary>
    public sealed class ImpactRelay : MonoBehaviour
    {
        public ViolationMonitor Monitor;
        void OnCollisionEnter(Collision c) { if (Monitor != null && Monitor.isActiveAndEnabled) Monitor.OnImpact(c); }
    }
}
