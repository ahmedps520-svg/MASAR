using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Masar.Core;
using Masar.Vehicles;
using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>
    /// QA for the driving school (M5-3, M5-4), run by the smoke test with "-masarSchoolTest yard|road|roadbad".
    /// Yard: the car is driven (real physics, scripted pedals) into known end positions and the
    /// examiner's verdict is checked for each: a good bay, a crooked one, one outside the lines, a
    /// nose-in park, parallel parking near and far from the kerb, a cone hit, the reversing lane
    /// straight and on a line, and a real hill start with the rollback measured.
    /// Road: the lane autopilot drives a test route with indicators ("road": expect it completed with
    /// no serious fault) or speeding through red lights ("roadbad": expect serious faults, not passed).
    /// Writes masar_school_test_&lt;mode&gt;.txt with one PASS/FAIL line per check.
    /// </summary>
    public sealed class SchoolQa : MonoBehaviour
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
        DriveSession _session;
        VehicleController _car;
        readonly Driver _d = new Driver();

        string _dir;
        int _shot;

        /// <summary>A review screenshot (masar_school_NN_name.png).</summary>
        IEnumerator Shot(string name)
        {
            if (_dir == null) yield break;
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"masar_school_{_shot++:00}_{name}.png"));
            // The capture happens at the end of this frame: nothing may move the car before it
            yield return new WaitForEndOfFrame();
            yield return null;
        }

        void Check(string name, bool ok, string detail)
        {
            if (ok) _pass++; else _fail++;
            string line = $"{(ok ? "PASS" : "FAIL")}  {name}: {detail}";
            _log.Append(line).Append('\n');
            Debug.Log("[MASAR school qa] " + line);
        }

        public IEnumerator Run(DriveSession session, string mode, string dir)
        {
            _session = session;
            _car = session.vehicle;
            _dir = dir;
            _log.Append($"MASAR driving-school QA ({mode}), {System.DateTime.Now:yyyy-MM-dd HH:mm}, car {_car.name}\n");
            if (mode == "yard") yield return Yard();
            else yield return Road(mode == "roadbad");
            _log.Append($"\n{_pass} passed, {_fail} failed\n");
            File.WriteAllText(Path.Combine(dir, $"masar_school_test_{mode}.txt"), _log.ToString());
            Debug.Log("[MASAR school qa] done\n" + _log);
        }

        // ------------------------------------------------------------------ yard

        YardExam StartExercise(YardExercise ex)
        {
            if (_session.Yard != null) Destroy(_session.Yard);
            var exam = (YardExam)_session.StartSchool(new SchoolRequest { Mode = SchoolMode.YardPractice, Exercise = ex }, open: false);
            exam.AutoContinue = true;
            exam.Open();
            _car.Input = _d;
            _d.Controls = new DriverControls { Brake = 1f };
            return exam;
        }

        /// <summary>Puts the car at (x, z) facing yaw, offset so that the centre of its footprint is there.</summary>
        void Place(float x, float z, float yaw)
        {
            var fp = CarFootprint.FromColliders(_car.transform);
            var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var origin = new Vector3(x, 0f, z) - fwd * ((fp.Front - fp.Rear) * 0.5f);
            origin.y = YardLayout.RampY(origin.z) + 0.15f;
            _car.Teleport(origin, Quaternion.Euler(0f, yaw, 0f));
            if (_session.cameraRig != null) _session.cameraRig.Snap();
        }

        IEnumerator Settle(float seconds = 0.8f)
        {
            _d.Controls = new DriverControls { Brake = 1f };
            yield return new WaitForSeconds(seconds);
        }

        IEnumerator Select(GearSelector s)
        {
            _d.Actions = new DriverActions { SelectDrive = s == GearSelector.Drive, SelectReverse = s == GearSelector.Reverse, SelectPark = s == GearSelector.Park, SelectNeutral = s == GearSelector.Neutral };
            yield return null;
            yield return new WaitForFixedUpdate();
            _d.Actions = default;
        }

        /// <summary>Drives a distance forward or in reverse at walking pace, steering fixed, then stops.</summary>
        IEnumerator Drive(bool reverse, float meters, float steer = 0f)
        {
            yield return Select(reverse ? GearSelector.Reverse : GearSelector.Drive);
            Vector3 start = _car.Body.position;
            float t = 0f;
            while (t < 25f)
            {
                Vector3 d = _car.Body.position - start; d.y = 0f;
                float left = meters - d.magnitude;
                if (left <= 0.04f) break;
                float v = _car.Body.linearVelocity.magnitude;
                float want = Mathf.Clamp(left * 0.9f, 0.35f, 2.2f);
                _d.Controls = new DriverControls { Throttle = v < want ? 0.28f : 0f, Brake = v > want + 0.25f ? 0.35f : 0f, Steer = steer, SteerIsAbsolute = true };
                t += Time.deltaTime;
                yield return null;
            }
            _d.Controls = new DriverControls { Brake = 1f, Steer = steer, SteerIsAbsolute = true };
            for (float w = 0f; w < 3f && _car.Body.linearVelocity.magnitude > 0.05f; w += Time.deltaTime) yield return null;
        }

        /// <summary>Selects P with the brake held, then waits for the examiner's verdict.</summary>
        IEnumerator ParkAndWait(YardExam exam)
        {
            yield return Select(GearSelector.Park);
            _d.Controls = new DriverControls { Brake = 1f };
            for (float w = 0f; w < 5f && !exam.Finished; w += Time.deltaTime) yield return null;
        }

        static string Faults(YardExam e)
        {
            var parts = new List<string>();
            foreach (var f in e.Sheet.Items) parts.Add($"{f.Kind}{(string.IsNullOrEmpty(f.Detail) ? "" : " (" + f.Detail + ")")}");
            return parts.Count == 0 ? "no faults" : string.Join(", ", parts);
        }

        IEnumerator Bay(string name, float dx, float angle, bool noseIn, System.Func<YardExam, bool> expect, string expectText)
        {
            var exam = StartExercise(YardExercise.Bay);
            yield return Settle(0.3f);
            var r = YardLayout.TargetBayRect;
            float yaw = (noseIn ? 0f : 180f) + angle;
            // 1.5 m out of the bay toward the aisle, then into it: reversing (facing out) or driving in (nose-in)
            Place(r.center.x + dx, r.center.y - 1.5f, yaw);
            yield return Settle();
            yield return Drive(!noseIn, 1.5f);
            yield return ParkAndWait(exam);
            Check(name, exam.Finished && expect(exam), $"{Faults(exam)} (expected {expectText})");
            if (name.Contains("middle") || name.Contains("crooked")) yield return Shot(noseIn ? "bay_nosein" : angle != 0f ? "bay_crooked" : "bay");
        }

        IEnumerator Yard()
        {
            yield return new WaitForSeconds(1f);
            var fp = CarFootprint.FromColliders(_car.transform);
            _log.Append($"footprint: front {fp.Front:F2} m, rear {fp.Rear:F2} m, width {fp.HalfWidth * 2f:F2} m\n");
            bool NoFault(YardExam e) => e.Sheet.Items.Count == 0;
            bool Untidy(YardExam e) => e.Sheet.Count(FaultKind.PoorPosition) >= 1 && e.Sheet.Count(FaultKind.ExerciseNotCompleted) == 0;
            bool Failed(YardExam e) => e.Sheet.Count(FaultKind.ExerciseNotCompleted) == 1;

            yield return Bay("bay: straight in the middle", 0f, 0f, false, NoFault, "no faults");
            yield return Bay("bay: 10° crooked", 0f, 10f, false, Untidy, "not parked accurately");
            yield return Bay("bay: 0.9 m to the side", 0.9f, 0f, false, Failed, "not completed");
            yield return Bay("bay: driven in nose first", 0f, 0f, true, Failed, "not completed");

            // Parallel: reverse 1.5 m north into the box, facing north, right side near the kerb
            foreach (var (name, gap, expect, text) in new (string, float, System.Func<YardExam, bool>, string)[]
                     {
                         ("parallel: 0.20 m from the kerb", 0.20f, NoFault, "no faults"),
                         ("parallel: 0.50 m from the kerb", 0.50f, Untidy, "not parked accurately"),
                     })
            {
                var exam = StartExercise(YardExercise.Parallel);
                yield return Settle(0.3f);
                var r = YardLayout.ParallelRect;
                Place(YardLayout.KerbX - gap - fp.HalfWidth, r.center.y + 1.5f, 0f);
                yield return Settle();
                yield return Drive(true, 1.5f);
                yield return ParkAndWait(exam);
                Check(name, exam.Finished && expect(exam), $"{Faults(exam)} (expected {text})");
                yield return Shot(gap < 0.3f ? "parallel" : "parallel_far");
            }

            // Slalom: straight down the cone line hits the first cone and passes it on no side
            {
                var exam = StartExercise(YardExercise.Slalom);
                yield return Settle(0.3f);
                yield return Drive(false, YardLayout.SlalomConeX(0) - YardLayout.StartPosition(YardExercise.Slalom).x + 3f);
                yield return Shot("slalom_cone");
                for (float w = 0f; w < 2f && !exam.Finished; w += Time.deltaTime) yield return null;
                Check("slalom: straight into the first cone", exam.Sheet.Count(FaultKind.ConeTouched) >= 1 && Failed(exam), $"{Faults(exam)} (expected a cone touched and not completed)");
            }

            // Reversing lane: straight down the middle, then 1.1 m off centre (wheels on the line)
            foreach (var (name, off, expectLine) in new[] { ("reversing lane: down the middle", 0f, false), ("reversing lane: 0.8 m to one side", 0.8f, true) })
            {
                var exam = StartExercise(YardExercise.Reverse);
                yield return Settle(0.3f);
                Place(YardLayout.ReverseEntryX + 3f, YardLayout.ReverseZ + off, 90f);
                yield return Settle();
                float dist = YardLayout.ReverseEntryX + 3f - YardLayout.ReverseFarX + fp.Length * 0.5f + 1.5f;
                yield return Drive(true, dist);
                for (float w = 0f; w < 2f && !exam.Finished; w += Time.deltaTime) yield return null;
                bool line = exam.Sheet.Count(FaultKind.LineTouched) > 0;
                Check(name, exam.Finished && line == expectLine && exam.Sheet.Count(FaultKind.ExerciseNotCompleted) == 0,
                      $"{Faults(exam)} (expected {(expectLine ? "a wheel on the line" : "no line fault")}, completed)");
            }

            // Hill start with the real physics: climb, stop at the line, hold 3 s, move off
            // Third: released in neutral for a second, which must roll back and be marked
            foreach (int variant in new[] { 0, 1, 2 })
            {
                bool handbrake = variant == 1, neutral = variant == 2;
                var exam = StartExercise(YardExercise.Hill);
                yield return Settle(0.3f);
                yield return Select(GearSelector.Drive);
                float t = 0f;
                while (t < 40f)
                {
                    float front = _car.Body.position.z + _car.transform.forward.z * fp.Front;
                    float toLine = YardLayout.HillStopZ - front;
                    if (toLine < 0.7f) break;
                    float v = _car.Body.linearVelocity.magnitude;
                    float want = Mathf.Clamp(toLine * 0.5f, 1.0f, 4f);
                    _d.Controls = new DriverControls { Throttle = v < want ? 0.45f : 0f, Brake = v > want + 0.5f ? 0.3f : 0f };
                    t += Time.deltaTime;
                    yield return null;
                }
                _d.Controls = new DriverControls { Brake = 1f, Handbrake = handbrake ? 1f : 0f };
                yield return new WaitForSeconds(3.5f);
                if (variant == 0) yield return Shot("hill_stop");
                if (neutral)
                {
                    // A bad start: brake off in neutral for one second, then drive
                    yield return Select(GearSelector.Neutral);
                    _d.Controls = new DriverControls();
                    yield return new WaitForSeconds(1f);
                    _d.Controls = new DriverControls { Brake = 1f };
                    yield return new WaitForSeconds(0.3f);
                    yield return Select(GearSelector.Drive);
                }
                // Move off: release the brake (the handbrake case keeps the handbrake until the throttle is in)
                _d.Controls = new DriverControls { Handbrake = handbrake ? 1f : 0f };
                yield return new WaitForSeconds(handbrake ? 0.2f : neutral ? 0.05f : 0.8f);   // the foot moves from brake to throttle
                _d.Controls = new DriverControls { Throttle = 0.5f, Handbrake = handbrake ? 1f : 0f };
                yield return new WaitForSeconds(0.4f);
                _d.Controls = new DriverControls { Throttle = 0.5f };
                for (float w = 0f; w < 30f && !exam.Finished; w += Time.deltaTime)
                {
                    float v = _car.Body.linearVelocity.magnitude;
                    _d.Controls = new DriverControls { Throttle = v < 4f ? 0.4f : 0f, Brake = v > 6f ? 0.3f : 0f };
                    yield return null;
                }
                var rb = exam.Sheet.Items.Find(f => f.Kind == FaultKind.Rollback);
                if (neutral)
                    Check("hill start (brake off in neutral for 1 s)", exam.Finished && rb != null,
                          $"{Faults(exam)} (expected a rollback marked)");
                else
                    Check($"hill start ({(handbrake ? "parking brake" : "foot brake, 0.8 s to the throttle")}, automatic)",
                          exam.Finished && exam.Sheet.Count(FaultKind.ExerciseNotCompleted) == 0,
                          $"{Faults(exam)}; rollback marked: {(rb != null ? rb.Detail : "none")} (expected completed; the rollback is a measurement)");
            }
        }

        // ------------------------------------------------------------------ road

        IEnumerator Road(bool bad)
        {
            var graph = LaneAutopilot.FindGraph();
            if (graph == null) { Check("road: lane graph", false, "no lane graph on this map"); yield break; }
            var exam = (RoadExam)_session.StartSchool(new SchoolRequest { Mode = SchoolMode.RoadTest, Seed = 20261130 }, open: false);
            if (exam == null) { Check("road: examiner", false, "could not start"); yield break; }
            yield return new WaitForSeconds(1.5f);
            var ap = _car.gameObject.GetComponent<LaneAutopilot>() ?? _car.gameObject.AddComponent<LaneAutopilot>();
            if (bad) { ap.LimitFactor = 1.5f; ap.IgnoreSignals = true; ap.MaxSpeed = 120f / 3.6f; }
            if (!ap.Begin(_car, graph)) { Check("road: autopilot", false, ap.State); yield break; }
            _car.Input = ap;
            exam.QaDriver = ap;
            exam.Open();
            int instructed = exam.Steps.FindAll(s => !s.Silent).Count;
            _log.Append($"route: {exam.Steps.Count} junctions ({instructed} instructed)\n");
            float t0 = Time.time, nextLog = 0f, nextShot = 20f;
            while (!exam.Finished && Time.time - t0 < 15f * 60f)
            {
                if (Time.time - t0 > nextShot) { yield return Shot(bad ? "roadbad" : "road"); nextShot += 60f; }
                if (Time.time - t0 > nextLog)
                {
                    Debug.Log($"[MASAR school qa] road t={Time.time - t0:F0}s step {exam.StepIndex}/{exam.Steps.Count} {ap.State} faults minor {exam.Sheet.Minor} serious {exam.Sheet.Serious}");
                    nextLog += 15f;
                }
                yield return null;
            }
            float dur = Time.time - t0;
            _log.Append(exam.Sheet.Report($"road test driven by the autopilot{(bad ? " (speeding, ignoring signals)" : "")}"));
            _log.Append($"duration={dur:F0}s reroutes={exam.Reroutes} stepsDone={exam.StepIndex}/{exam.Steps.Count}\n");
            if (!bad)
            {
                Check("road: route completed", exam.Finished && exam.StepIndex >= exam.Steps.Count, $"{exam.StepIndex} of {exam.Steps.Count} junctions in {dur:F0} s, {exam.Reroutes} reroutes");
                Check("road: no serious fault", exam.Sheet.Serious == 0, exam.Sheet.Verdict());
                Check("road: passed", exam.Passed, exam.Sheet.Verdict());
                Check("road: no unsignalled turns", exam.Sheet.Count(FaultKind.NoSignalTurn) == 0, $"{exam.Sheet.Count(FaultKind.NoSignalTurn)} turn faults");
            }
            else
            {
                Check("road (speeding, through reds): serious faults marked", exam.Sheet.Serious > 0, exam.Sheet.Verdict());
                Check("road (speeding, through reds): not passed", !exam.Passed, exam.Finished ? "finished" : "stopped by the QA time limit");
            }
        }
    }
}
