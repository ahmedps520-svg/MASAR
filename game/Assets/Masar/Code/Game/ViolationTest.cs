using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Masar.Core;
using Masar.Game.Rules;
using Masar.Vehicles;
using Masar.World.Traffic;
using UnityEngine;

namespace Masar.Game
{
    /// <summary>
    /// QA run for the traffic rules (M4-2), started by the smoke test with "-masarViolationTest" on a
    /// city map. It commits each violation on purpose, once, and checks that it is reported exactly once:
    /// 1. speeding: the autopilot drives at 1.5 x the limits until a report, then back at the limits;
    /// 2. red light: the autopilot ignores the signals until a report, then obeys them;
    /// 3. no headlights: poor visibility with the lights off;
    /// 4. wrong way: the car is put on a straight lane facing against it and drives on;
    /// 5. collisions: into a building, a parked AI car and a pedestrian;
    /// 6. pedestrian crossings (M4-4): two minutes watching a signalized junction from above.
    /// Each phase waits a few seconds after its report, so a duplicate would be seen. The result is
    /// written to masar_violation_test.txt (persistentDataPath).
    /// </summary>
    public sealed class ViolationTest : MonoBehaviour
    {
        sealed class Driver : IDriverInputSource
        {
            public DriverControls Controls { get; set; }
            public DriverActions Actions { get; set; }
            public Vector2 Look => Vector2.zero;
            public Vector3 Move => Vector3.zero;
        }

        readonly StringBuilder _log = new StringBuilder();
        int _pass, _fail;

        void Line(string s) { _log.Append(s).Append('\n'); Debug.Log("[MASAR violation test] " + s); }

        public IEnumerator Run(VehicleController car, string dir)
        {
            var session = FindFirstObjectByType<DriveSession>();
            var vm = session != null ? session.Violations : null;
            var graph = LaneAutopilot.FindGraph();
            if (vm == null || graph == null) { Line("FAIL: no violation monitor or lane graph (city map needed)"); Save(dir); yield break; }
            var start = car.transform.position; var startRot = car.transform.rotation;
            var vis = car.GetComponent<VehicleVisuals>();
            if (vis != null) vis.SetHeadlights(false);
            vm.PoorVisibility = false;

            // ---- 1 + 2: autopilot over the limits and through red lights
            var ap = car.gameObject.AddComponent<LaneAutopilot>();
            ap.MaxSpeed = 130f / 3.6f;
            ap.LimitFactor = 1.5f;
            ap.IgnoreSignals = true;
            if (!ap.Begin(car, graph)) { Line("FAIL: autopilot could not start: " + ap.State); Save(dir); yield break; }
            car.Input = ap;
            int sp0 = vm.Count(Violation.Speeding), rl0 = vm.Count(Violation.RedLight);
            float t0 = Time.time, spAt = -1f, rlAt = -1f;
            while (Time.time - t0 < 240f)
            {
                if (spAt < 0f && vm.Count(Violation.Speeding) > sp0) { spAt = Time.time; ap.LimitFactor = 1f; ap.MaxSpeed = 80f / 3.6f; }
                if (rlAt < 0f && vm.Count(Violation.RedLight) > rl0) { rlAt = Time.time; ap.IgnoreSignals = false; }
                if (spAt >= 0f && rlAt >= 0f && Time.time - Mathf.Max(spAt, rlAt) > 8f) break;
                yield return null;
            }
            Expect("speeding", vm.Count(Violation.Speeding) - sp0, spAt >= 0f ? $"after {spAt - t0:F0} s" : "never reported");
            Expect("red light", vm.Count(Violation.RedLight) - rl0, rlAt >= 0f ? $"after {rlAt - t0:F0} s (signals ignored until then)" : "never reported in 240 s");

            // ---- 3: headlights off in poor visibility (the autopilot keeps driving)
            int hl0 = vm.Count(Violation.NoHeadlights);
            vm.PoorVisibility = true;
            if (vis != null) vis.SetHeadlights(false);
            yield return Wait(10f);
            vm.PoorVisibility = false;
            Expect("headlights off at night", vm.Count(Violation.NoHeadlights) - hl0, "10 s with poor visibility");
            Destroy(ap);
            yield return null;

            // ---- 4: wrong way on a straight lane
            var driver = new Driver();
            car.Input = driver;
            int ww0 = vm.Count(Violation.WrongWay);
            int lane = StraightLane(graph, car.transform.position, 70f);
            if (lane < 0) Line("FAIL: no straight lane of 70 m found for the wrong-way test");
            else
            {
                var l = graph.lanes[lane];
                graph.Sample(lane, l.length - 8f, out var p, out var tan);
                car.Teleport(p + Vector3.up * 0.3f, Quaternion.LookRotation(-Flat(tan), Vector3.up));
                yield return Drive(driver, car, 0.35f, 4.5f, 30f);
                yield return Stop(driver, 3f);
                Expect("wrong way", vm.Count(Violation.WrongWay) - ww0, $"lane {lane}, {l.length:F0} m");
            }

            // ---- 5a: into a building
            int c0 = vm.Count(Violation.Collision);
            if (Approach(car, FindWall(car.transform.position), 12f))
            {
                yield return Drive(driver, car, 0.5f, 5f, 35f);
                yield return Stop(driver, 3f);
                Expect("collision (building)", vm.Count(Violation.Collision) - c0, "");
            }
            else Line("FAIL: no building found for the collision test");

            // ---- 5b: into a parked AI car
            c0 = vm.Count(Violation.Collision);
            var ts = TrafficSystem.Instance;
            if (ts != null && ts.carPrefabs != null && ts.carPrefabs.Length > 0 && (lane = StraightLane(graph, start, 60f)) >= 0)
            {
                graph.Sample(lane, graph.lanes[lane].length * 0.5f + 10f, out var cp, out var ct);
                var parked = Instantiate(ts.carPrefabs[0]);
                parked.Place(cp, ct);
                graph.Sample(lane, graph.lanes[lane].length * 0.5f - 6f, out var sp, out var st);
                car.Teleport(sp + Vector3.up * 0.3f, Quaternion.LookRotation(Flat(st), Vector3.up));
                yield return Drive(driver, car, 0.45f, 5f, 30f);
                yield return Stop(driver, 3f);
                Expect("collision (AI car)", vm.Count(Violation.Collision) - c0, "");
                Destroy(parked.gameObject);
            }
            else Line("FAIL: no AI car prefab or lane for the vehicle collision test");

            // ---- 5c: a pedestrian standing in the road (a copy of a pedestrian prefab, so nothing else is in the way)
            int ph0 = vm.Count(Violation.PedestrianHit);
            var ps = FindFirstObjectByType<PedestrianSystem>();
            if (ps != null && ps.prefabs != null && ps.prefabs.Length > 0 && (lane = StraightLane(graph, start + Vector3.right * 150f, 60f)) >= 0)
            {
                graph.Sample(lane, graph.lanes[lane].length * 0.5f + 5f, out var pp, out var pt);
                var ped = Instantiate(ps.prefabs[0]);
                ped.gameObject.SetActive(true);
                ped.transform.SetPositionAndRotation(pp, Quaternion.LookRotation(new Vector3(pt.z, 0f, -pt.x), Vector3.up));
                graph.Sample(lane, graph.lanes[lane].length * 0.5f - 5f, out var sp, out var st);
                car.Teleport(sp + Vector3.up * 0.3f, Quaternion.LookRotation(Flat(st), Vector3.up));
                yield return Drive(driver, car, 0.45f, 6f, 20f);
                yield return Stop(driver, 3f);
                Expect("pedestrian hit", vm.Count(Violation.PedestrianHit) - ph0, $"lane {lane}");
                Destroy(ped.gameObject);
            }
            else Line("FAIL: no pedestrian prefab or lane for the pedestrian test");

            // ---- 6 (M4-4): watch a signalized junction for 2 minutes from above: people cross on red, AI cars wait for them
            var peds = FindFirstObjectByType<PedestrianSystem>();
            var traffic = TrafficSystem.Instance;
            if (peds != null && peds.CrossingCount > 0)
            {
                Vector3 jp = peds.NearestCrossingJunction(start);
                car.Body.isKinematic = true;   // an observer 15 m up: out of the traffic's and the pedestrians' way
                car.Body.position = jp + Vector3.up * 15f;
                car.transform.position = jp + Vector3.up * 15f;
                int st0 = peds.CrossingsStarted, dn0 = peds.CrossingsDone, cut0 = peds.CrossingsCut, ov0 = traffic != null ? traffic.PedestrianOverlaps : 0;
                yield return Wait(120f);
                int started = peds.CrossingsStarted - st0, done = peds.CrossingsDone - dn0, cut = peds.CrossingsCut - cut0;
                int ov = traffic != null ? traffic.PedestrianOverlaps - ov0 : 0;
                bool ok = done >= 3 && ov == 0;
                if (ok) _pass++; else _fail++;
                Line($"{(ok ? "PASS" : "FAIL")}: pedestrian crossings at ({jp.x:F0}, {jp.z:F0}) in 120 s: {started} started, {done} done, {cut} cut short; AI car over a crossing pedestrian: {ov}");
                car.Body.isKinematic = false;
            }
            else Line("FAIL: no pedestrian crossings on the map");

            Line($"all events:\n{vm.Summary()}");
            Line($"RESULT: {_pass} passed, {_fail} failed");
            car.Teleport(start, startRot);
            Save(dir);
        }

        void Expect(string what, int count, string note)
        {
            bool ok = count == 1;
            if (ok) _pass++; else _fail++;
            Line($"{(ok ? "PASS" : "FAIL")}: {what}: reported {count} time(s){(note.Length > 0 ? " · " + note : "")}");
        }

        void Save(string dir) => File.WriteAllText(Path.Combine(dir, "masar_violation_test.txt"), _log.ToString());

        static IEnumerator Wait(float s) { float t = Time.time; while (Time.time - t < s) yield return null; }

        static IEnumerator Drive(Driver d, VehicleController car, float throttle, float seconds, float maxKmh)
        {
            var dt = car.Simulation.Drivetrain;
            dt.Mode = TransmissionKind.Automatic;
            if (!dt.EngineRunning) dt.StartEngine();
            dt.SetSelector(GearSelector.Drive, 0f);
            float t = Time.time;
            while (Time.time - t < seconds)
            {
                bool fast = car.Telemetry.SpeedMs * 3.6f > maxKmh;
                d.Controls = new DriverControls { Throttle = fast ? 0f : throttle, Steer = 0f, SteerIsAbsolute = true };
                yield return null;
            }
        }

        static IEnumerator Stop(Driver d, float seconds)
        {
            d.Controls = new DriverControls { Brake = 1f };
            yield return Wait(seconds);
        }

        /// <summary>Puts the car `distance` m from a target point, facing it.</summary>
        static bool Approach(VehicleController car, Vector3 target, float distance)
        {
            if (float.IsInfinity(target.x)) return false;
            Vector3 from = target - Flat(target - car.transform.position) * distance;
            // stand on the ground there
            if (Physics.Raycast(new Vector3(from.x, target.y + 20f, from.z), Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore)) from.y = hit.point.y;
            car.Teleport(from + Vector3.up * 0.4f, Quaternion.LookRotation(Flat(target - from), Vector3.up));
            return true;
        }

        /// <summary>A building collider (a box over 6 m wide) near p: the point of its wall nearest p, at bumper height.</summary>
        static Vector3 FindWall(Vector3 p)
        {
            var root = GameObject.Find("BuildingColliders");
            if (root == null) return Vector3.positiveInfinity;
            BoxCollider best = null; float bd = float.MaxValue;
            foreach (var b in root.GetComponentsInChildren<BoxCollider>())
            {
                if (b.size.x < 6f || b.size.z < 6f || b.size.y < 4f) continue;
                float d = (b.transform.position - p).sqrMagnitude;
                if (d < bd && d > 30f * 30f) { bd = d; best = b; }
            }
            if (best == null) return Vector3.positiveInfinity;
            Vector3 face = best.ClosestPoint(new Vector3(p.x, best.bounds.center.y, p.z));
            return new Vector3(face.x, best.bounds.min.y + 0.6f, face.z);
        }

        /// <summary>The road lane nearest p that is at least `min` m long and nearly straight.</summary>
        static int StraightLane(CityGraph g, Vector3 p, float min)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < g.lanes.Length; i++)
            {
                var l = g.lanes[i];
                if (l.junction >= 0 || l.length < min) continue;
                Vector3 a = g.points[l.pointStart], b = g.points[l.pointStart + l.pointCount - 1];
                if (Vector3.Distance(a, b) < l.length * 0.98f || Mathf.Abs(a.y - b.y) > 0.5f) continue;
                float d = (a - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    }
}
