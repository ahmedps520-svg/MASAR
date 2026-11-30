using System.Collections.Generic;
using System.Text;
using Masar.Core;
using Masar.Game.UI;
using Masar.Vehicles;
using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>
    /// The yard examiner (M5-3). Runs the five manoeuvres of <see cref="YardLayout"/> one after the
    /// other (test) or one at a time (practice): puts the car at the exercise's start in Park, briefs,
    /// then watches the car every physics step and marks faults on a <see cref="FaultSheet"/>:
    /// cones and posts touched, wheels on the reversing-lane lines, the kerb touched or mounted,
    /// forward/reverse changes beyond the allowance, stalling, rolling back on the hill, collisions,
    /// running out of time; and judges where the car finishes (<see cref="YardJudge"/>).
    /// </summary>
    public sealed class YardExam : MonoBehaviour
    {
        public SchoolRequest Request { get; private set; }
        public FaultSheet Sheet { get; private set; }
        public bool Finished { get; private set; }
        public bool CardOpen => _card != null;
        public YardExercise Current => _ex;
        /// <summary>QA: a finished exercise moves on without a card.</summary>
        public bool AutoContinue;
        public System.Action<YardExam> Completed;

        enum Phase { Brief, Run, Result }
        Phase _phase;
        DriveSession _session;
        VehicleController _car;
        Transform _canvas;
        ExamHud _hud;
        GameObject _card;
        CarFootprint _fp;
        readonly List<YardMarker> _markers = new List<YardMarker>();
        YardExercise _ex;
        int _done;                       // exercises finished in this test
        float _t0, _testT0, _still;
        readonly DirectionCounter _dirs = new DirectionCounter();
        readonly RollbackMeter _roll = new RollbackMeter();
        SlalomGates _gates;
        float _prevX;
        readonly HashSet<string> _once = new HashSet<string>();
        int _faultsAtStart;
        bool _engineWasRunning, _hillStopped;
        float _hillHold;
        readonly Vector2[] _corners = new Vector2[4];
        readonly List<string> _summaries = new List<string>();
        Camera _viewCam;
        RenderTexture _viewRt;

        public static YardExam Begin(DriveSession session, VehicleController car, Transform canvas, SchoolRequest request)
        {
            var e = session.gameObject.AddComponent<YardExam>();
            e._session = session; e._car = car; e._canvas = canvas; e.Request = request;
            e.Sheet = new FaultSheet(Faults.YardMaxMinor);
            e._hud = ExamHud.Create(canvas);
            e._fp = CarFootprint.FromColliders(car.transform);
            e._markers.AddRange(FindObjectsByType<YardMarker>(FindObjectsSortMode.None));
            var relay = car.GetComponent<YardContactRelay>() ?? car.gameObject.AddComponent<YardContactRelay>();
            relay.Exam = e;
            e._testT0 = Time.time;
            e._ex = request.Mode == SchoolMode.YardTest ? YardExercise.Slalom : request.Exercise;
            Debug.Log($"[MASAR school] yard {(request.IsTest ? "test" : "practice")} with {car.name}: footprint front {e._fp.Front:F2} rear {e._fp.Rear:F2} half width {e._fp.HalfWidth:F2} m, {e._markers.Count} markers");
            return e;
        }

        /// <summary>Briefs the first exercise (after QA switches are set).</summary>
        public void Open() => Brief();

        /// <summary>The car changed (pause menu, practice only).</summary>
        public void SetCar(VehicleController car)
        {
            _car = car;
            _fp = CarFootprint.FromColliders(car.transform);
            var relay = car.GetComponent<YardContactRelay>() ?? car.gameObject.AddComponent<YardContactRelay>();
            relay.Exam = this;
        }

        bool IsTest => Request.Mode == SchoolMode.YardTest;
        string Header => IsTest ? $"YARD TEST · {(int)_ex + 1} of {YardLayout.ExerciseCount}" : "YARD PRACTICE";

        // ------------------------------------------------------------------ flow

        void Brief()
        {
            _phase = Phase.Brief;
            PlaceCar();
            _hud.SetHeader(Header, YardLayout.Title(_ex));
            _hud.SetInstruction(null, null);
            _hud.SetGuidance("");
            string body = YardLayout.Instructions(_ex) +
                          $"\n\n<color=#A8AFB8>Time allowed: {ExamHud.Clock(YardLayout.TimeLimit(_ex))}." +
                          (YardLayout.CorrectionsAllowed(_ex) < 100 ? $" Changes between forward and reverse allowed: {YardLayout.CorrectionsAllowed(_ex)}." : "") +
                          " The car is in Park: select Drive or Reverse to begin.</color>";
            if (IsTest && _ex == YardExercise.Slalom)
                body = $"Five manoeuvres in the school yard, in the school car. Any serious fault, or more than {Faults.YardMaxMinor} minor faults in all, and the test is not passed.\n\n" + body;
            if (AutoContinue) { StartRun(); return; }
            ShowCard($"{(IsTest ? $"Exercise {(int)_ex + 1} of {YardLayout.ExerciseCount}: " : "")}{YardLayout.Title(_ex)}", body,
                ("Start", StartRun), ("Leave", Leave));
        }

        void PlaceCar()
        {
            foreach (var m in _markers) if (m != null) m.PutBack();
            var p = YardLayout.StartPosition(_ex);
            _car.Teleport(new Vector3(p.x, YardLayout.RampY(p.z) + 0.15f, p.z), Quaternion.Euler(0f, YardLayout.StartYaw(_ex), 0f));
            if (_session.cameraRig != null) _session.cameraRig.Snap();
            var dt = _car.Simulation.Drivetrain;
            if (!dt.EngineRunning) dt.StartEngine();
            dt.SetSelector(GearSelector.Park, 0f);
            TurnSignals.Ensure(_car).Set(0);
            TurnSignals.Ensure(_car).SetHazards(false);
        }

        internal void StartRun()
        {
            CloseCard();
            _phase = Phase.Run;
            _t0 = Time.time;
            _still = 0f;
            _dirs.Reset();
            _once.Clear();
            _faultsAtStart = Sheet.Items.Count;
            _engineWasRunning = true;
            _hillStopped = false; _hillHold = 0f;
            _roll.Reset();   // started at the hill stop
            if (_ex == YardExercise.Slalom)
            {
                var xs = new float[YardLayout.SlalomCones];
                for (int i = 0; i < xs.Length; i++) xs[i] = YardLayout.SlalomConeX(i);
                _gates = new SlalomGates(xs, YardLayout.SlalomZ);
            }
            _prevX = _car.Body.position.x;
            _hud.SetInstruction(Arrow(_ex), Short(_ex));
        }

        static string Arrow(YardExercise e) => e == YardExercise.Reverse || e == YardExercise.Bay || e == YardExercise.Parallel ? "↓" : "↑";

        static string Short(YardExercise e)
        {
            switch (e)
            {
                case YardExercise.Slalom: return "Weave through the cones: first one on your right";
                case YardExercise.Reverse: return "Reverse along the lane past the far line";
                case YardExercise.Bay: return "Reverse into the bay with the posts, then P";
                case YardExercise.Parallel: return "Reverse into the box by the kerb, then P";
                default: return "Stop with the front at the white line";
            }
        }

        void EndExercise(bool completed, string why)
        {
            if (_phase != Phase.Run) return;
            _phase = Phase.Result;
            if (!completed) Fault(FaultKind.ExerciseNotCompleted, why);
            int minor = 0, serious = 0;
            var lines = new StringBuilder();
            for (int i = _faultsAtStart; i < Sheet.Items.Count; i++)
            {
                var f = Sheet.Items[i];
                if (f.Severity == FaultSeverity.Serious) serious++; else minor++;
                lines.Append($"{(f.Severity == FaultSeverity.Serious ? "<color=#FF6B6B>SERIOUS</color>" : "<color=#FFC24D>minor</color>")}  {f.Info.Title}{(string.IsNullOrEmpty(f.Detail) ? "" : " · " + f.Detail)}\n");
            }
            string verdict = !completed ? $"Not completed: {why}" : serious > 0 ? "Completed, with a serious fault" : minor == 0 ? "Completed without faults" : $"Completed: {minor} minor fault{(minor == 1 ? "" : "s")}";
            _summaries.Add($"{YardLayout.Title(_ex)}: {verdict}");
            Debug.Log($"[MASAR school] yard {_ex}: {verdict} in {Time.time - _t0:F1}s, {_dirs.Changes} direction changes, rollback {_roll.Max:F2} m");
            _hud.SetInstruction(null, null);
            _hud.SetGuidance("");
            _hud.SetView(null);
            _car.Simulation.Drivetrain.SetSelector(GearSelector.Park, 0f);
            _done++;
            bool last = IsTest && (int)_ex == YardLayout.ExerciseCount - 1;
            string body = verdict + (lines.Length > 0 ? "\n\n" + lines : "");
            if (IsTest)
            {
                if (AutoContinue) { if (last) FinishTest(); else Next(); return; }
                ShowCard(YardLayout.Title(_ex), body + $"\n\n<color=#A8AFB8>So far: {Sheet.Minor} minor, {Sheet.Serious} serious.</color>",
                    last ? ("See the result", (System.Action)FinishTest) : ("Next exercise", (System.Action)Next), ("Leave the test", Leave));
            }
            else
            {
                if (AutoContinue) { Finished = true; Completed?.Invoke(this); return; }
                ShowCard(YardLayout.Title(_ex), body,
                    ("Try again", () => { CloseCard(); Brief(); }),
                    ("Next exercise", () => { CloseCard(); _ex = (YardExercise)(((int)_ex + 1) % YardLayout.ExerciseCount); Brief(); }),
                    ("Leave", Leave));
            }
        }

        void Next()
        {
            CloseCard();
            _ex = (YardExercise)((int)_ex + 1);
            Brief();
        }

        void FinishTest()
        {
            CloseCard();
            Finished = true;
            bool passed = Sheet.Passed && Sheet.Count(FaultKind.ExerciseNotCompleted) == 0;
            string report = Sheet.Report($"MASAR yard test ({System.DateTime.Now:yyyy-MM-dd HH:mm}), car {_car.name}") + "\n" + string.Join("\n", _summaries);
            string path = SchoolProgress.SaveReport(SchoolStage.Yard, report);
            bool licence = false;
            if (!AutoContinue)   // QA runs do not touch the progress
                licence = SchoolProgress.Record(new SchoolAttempt { stage = SchoolStage.Yard, passed = passed, score = Sheet.Minor, serious = Sheet.Serious, summary = Sheet.Verdict() });
            Debug.Log("[MASAR school] yard test result\n" + report);
            Completed?.Invoke(this);
            if (AutoContinue) return;
            string body = (passed ? "<color=#5BE38A>PASSED</color>" : "<color=#FF6B6B>NOT PASSED</color>") + $"   {Sheet.Verdict()}\n\n" +
                          string.Join("\n", _summaries) +
                          (passed ? "\n\nNext: the road test in Tahlia, from the driving school menu." : "\n\nPractise the exercises that went wrong, then take the test again.") +
                          (licence ? "\n\n<color=#FEBC5A>All three tests passed: your MASAR licence is ready in the driving school menu.</color>" : "") +
                          (path != null ? $"\n\n<color=#A8AFB8>Full report: Files > MASAR > school > {System.IO.Path.GetFileName(path)}</color>" : "");
            ShowCard("Yard test result", body, ("Back to the driving school", Leave), ("Take it again", () => { CloseCard(); Restart(); }));
        }

        void Restart()
        {
            Sheet = new FaultSheet(Faults.YardMaxMinor);
            _summaries.Clear();
            _done = 0;
            Finished = false;
            _ex = YardExercise.Slalom;
            Brief();
        }

        void Leave()
        {
            CloseCard();
            Finished = true;
            _session.LeaveSchoolDrive();
        }

        void ShowCard(string title, string body, params (string, System.Action)[] buttons)
        {
            CloseCard();
            _card = ExamHud.Card(_canvas, title, body, buttons);
            _session.HoldTime(true);
        }

        void CloseCard()
        {
            if (_card != null) Destroy(_card);
            _card = null;
            _session.HoldTime(false);
        }

        /// <summary>Practice: back to the start of the current exercise (pause menu).</summary>
        public void RestartExercise()
        {
            if (Finished) return;
            _phase = Phase.Result;
            CloseCard();
            Sheet.Items.RemoveRange(_faultsAtStart, Sheet.Items.Count - _faultsAtStart);
            Brief();
        }

        void OnDestroy()
        {
            if (_hud != null) Destroy(_hud.gameObject);
            if (_card != null) Destroy(_card);
            if (_viewRt != null) _viewRt.Release();
            if (_viewCam != null) Destroy(_viewCam.gameObject);
        }

        // ------------------------------------------------------------------ marking

        void Fault(FaultKind k, string detail, FaultSeverity? severity = null)
        {
            var f = Sheet.Add(k, Time.time - _testT0, _car.Body.position, detail, YardLayout.Title(_ex), severity);
            var info = f.Info;
            _hud.Notice($"{(f.Severity == FaultSeverity.Serious ? "Serious fault" : "Fault")}: {info.Title}{(string.IsNullOrEmpty(detail) ? "" : " · " + detail)}",
                f.Severity == FaultSeverity.Serious ? ExamHud.SeriousColor : ExamHud.MinorColor);
            Debug.Log($"[MASAR school] yard fault ({_ex}): {f.Severity} {info.Title} {detail}");
        }

        bool Once(string key) => _once.Add(key);

        internal void OnContact(Collision c)
        {
            if (_phase != Phase.Run || c.contactCount == 0) return;
            var marker = c.collider.GetComponentInParent<YardMarker>();
            if (marker != null)
            {
                if (Once($"m{marker.exercise}{marker.index}")) Fault(FaultKind.ConeTouched, marker.isCone ? $"cone {marker.index + 1}" : "marker post");
                return;
            }
            var n = c.GetContact(0).normal;
            if (c.collider.name == "YardKerb")
            {
                if (Mathf.Abs(n.y) < 0.6f && Once("kerb")) Fault(FaultKind.KerbTouched, "");
                return;
            }
            if (Mathf.Abs(n.y) > 0.6f) return;   // ground, ramp
            if (c.relativeVelocity.magnitude > 0.5f && Once("hit" + c.collider.GetInstanceID()))
                Fault(FaultKind.Collision, $"hit {c.collider.name} at {c.relativeVelocity.magnitude * 3.6f:F0} km/h");
        }

        void FixedUpdate()
        {
            if (_phase != Phase.Run || _car == null || _car.Body == null) return;
            float dt = Time.fixedDeltaTime;
            var tr = _car.transform;
            Vector3 p3 = _car.Body.position;
            var pos = new Vector2(p3.x, p3.z);
            var fwd3 = tr.forward; var fwd = new Vector2(fwd3.x, fwd3.z).normalized;
            float vFwd = Vector3.Dot(_car.Body.linearVelocity, tr.forward);
            float speed = _car.Body.linearVelocity.magnitude;
            _fp.Corners(pos, fwd, _corners);
            float elapsed = Time.time - _t0;

            // --- general faults
            _dirs.Step(vFwd, dt);
            int allowed = YardLayout.CorrectionsAllowed(_ex);
            if (_dirs.Changes > allowed && Once("dir" + _dirs.Changes)) Fault(FaultKind.TooManyCorrections, $"{_dirs.Changes} changes of direction (allowed {allowed})");
            bool running = _car.Telemetry.EngineRunning;
            if (_engineWasRunning && !running && Once("stall")) Fault(FaultKind.Stall, "");
            _engineWasRunning = running;
            CheckKerbMount();
            if (elapsed > YardLayout.TimeLimit(_ex)) { EndExercise(false, "out of time"); return; }

            // --- the exercise
            string guide = "";
            switch (_ex)
            {
                case YardExercise.Slalom:
                {
                    var r = _gates.Step(_prevX, pos);
                    if (r == SlalomGates.Result.Missed) { EndExercise(false, $"cone {_gates.Next} passed on the wrong side"); return; }
                    if (Mathf.Abs(pos.y - YardLayout.SlalomZ) > 7f) { EndExercise(false, "left the slalom course"); return; }
                    if (_gates.Done && pos.x > YardLayout.SlalomFinishX) { EndExercise(true, ""); return; }
                    guide = _gates.Done ? "Drive over the finish line" : $"Cone {_gates.Next + 1} of {_gates.Count}: keep it on your {(SlalomGates.RequiredSide(_gates.Next) > 0 ? "RIGHT" : "LEFT")}";
                    break;
                }
                case YardExercise.Reverse:
                {
                    float off = pos.y - YardLayout.ReverseZ;
                    if (Mathf.Abs(off) > 3.2f) { EndExercise(false, "left the reversing lane"); return; }
                    // Wheels on or over the side lines while inside the lane's length
                    var sim = _car.Simulation;
                    for (int i = 0; i < 4; i++)
                    {
                        if (!sim.Wheels[i].Grounded) continue;
                        var cp = _car.ContactPoints[i];
                        if (cp.x < YardLayout.ReverseFarX || cp.x > YardLayout.ReverseEntryX) continue;
                        float edge = YardLayout.ReverseHalfWidth - 0.06f - 0.10f;   // line half width, tyre half width
                        float lat = cp.z - YardLayout.ReverseZ;
                        if (Mathf.Abs(lat) > edge && Once(lat > 0 ? "lineN" : "lineS")) Fault(FaultKind.LineTouched, lat > 0 ? "left-hand line" : "right-hand line");
                    }
                    float maxX = float.MinValue;
                    foreach (var c in _corners) maxX = Mathf.Max(maxX, c.x);
                    if (maxX < YardLayout.ReverseFarX) { EndExercise(true, ""); return; }
                    guide = $"Off centre {Mathf.Abs(off):F2} m {(off > 0 ? "(toward your left)" : "(toward your right)")} · {Mathf.Max(0f, maxX - YardLayout.ReverseFarX):F1} m to go";
                    break;
                }
                case YardExercise.Bay:
                case YardExercise.Parallel:
                {
                    bool bay = _ex == YardExercise.Bay;
                    var box = bay ? YardLayout.TargetBayRect : YardLayout.ParallelRect;
                    guide = ParkingGuide(box, bay, fwd);
                    var c0 = _car.LastControls;
                    bool parked = _car.Simulation.Drivetrain.Selector == GearSelector.Park || c0.Handbrake > 0.5f;
                    _still = speed < 0.15f ? _still + dt : 0f;
                    if (parked && _still > 0.8f && _dirs.Movements > 0) { JudgeParking(box, bay, fwd); return; }
                    break;
                }
                case YardExercise.Hill:
                {
                    if (!HillStep(pos, fwd, speed, dt, ref guide)) return;
                    break;
                }
            }
            _prevX = pos.x;
            if (!IsTest) _hud.SetGuidance(guide);
            _hud.SetStatus($"{ExamHud.Clock(elapsed)} of {ExamHud.Clock(YardLayout.TimeLimit(_ex))}   ·   minor {Sheet.Minor}   ·   serious {(Sheet.Serious > 0 ? $"<color=#FF6B6B>{Sheet.Serious}</color>" : "0")}");
            UpdateView(speed);
        }

        void CheckKerbMount()
        {
            if (_ex != YardExercise.Parallel) return;
            var sim = _car.Simulation;
            for (int i = 0; i < 4; i++)
            {
                if (!sim.Wheels[i].Grounded) continue;
                var cp = _car.ContactPoints[i];
                if (cp.x > YardLayout.KerbX - 0.02f && cp.y > YardLayout.KerbHeight * 0.5f && cp.z > YardLayout.KerbZ0 && cp.z < YardLayout.KerbZ1 && Once("mount"))
                    Fault(FaultKind.KerbMounted, "");
            }
        }

        string ParkingGuide(Rect box, bool bay, Vector2 fwd)
        {
            // Far from the box the gaps mean nothing yet
            var p2 = new Vector2(_car.Body.position.x, _car.Body.position.z);
            if (YardJudge.Outside(box, p2) > 6f)
                return bay ? "Drive past the bay with the posts, then reverse into it" : "Drive past the box, stop level with its front posts, then reverse in";
            float left = float.MaxValue, right = float.MaxValue, front = float.MaxValue, back = float.MaxValue;
            foreach (var c in _corners)
            {
                left = Mathf.Min(left, c.x - box.xMin); right = Mathf.Min(right, box.xMax - c.x);
                back = Mathf.Min(back, box.yMax - c.y); front = Mathf.Min(front, c.y - box.yMin);
            }
            float angle = YardJudge.AxisAngle(fwd, Vector2.up);
            // Sides as the driver sees them: facing south (reversed into the bay) the driver's left is east
            bool south = fwd.y < 0f;
            float dl = south ? right : left, dr = south ? left : right;
            if (bay) return $"Left {Fmt(dl)} · right {Fmt(dr)} · to the back line {Fmt(back)} · angle {angle:F0}°";
            return $"Kerb gap {Fmt(YardJudge.KerbGap(_corners, YardLayout.KerbX))} · front {Fmt(back)} · rear {Fmt(front)} · angle {angle:F0}°";
        }

        static string Fmt(float m) => m < 0f ? $"<color=#FF6B6B>{m:F2} m</color>" : $"{m:F2} m";

        void JudgeParking(Rect box, bool bay, Vector2 fwd)
        {
            // Bay: reversed in, so the car faces out (south). Parallel: facing the way of the traffic (north).
            if (bay ? fwd.y > -0.7f : fwd.y < 0.7f) { EndExercise(false, bay ? "parked nose-in: reverse into the bay" : "parked facing the wrong way"); return; }
            float angle = YardJudge.AxisAngle(fwd, Vector2.up);
            var r = YardJudge.JudgeParking(box, _corners, angle, out string why);
            if (r == YardJudge.Parking.Failed) { EndExercise(false, why); return; }
            if (r == YardJudge.Parking.Untidy) Fault(FaultKind.PoorPosition, why);
            if (!bay)
            {
                float gap = YardJudge.KerbGap(_corners, YardLayout.KerbX);
                if (gap > 0.35f) Fault(FaultKind.PoorPosition, $"{gap:F2} m from the kerb (35 cm at most)");
            }
            EndExercise(true, "");
        }

        /// <summary>Hill start phases. Returns false when the exercise ended this step.</summary>
        bool HillStep(Vector2 pos, Vector2 fwd, float speed, float dt, ref string guide)
        {
            float frontZ = pos.y + fwd.y * _fp.Front;
            float toLine = YardLayout.HillStopZ - frontZ;
            if (!_hillStopped)
            {
                if (toLine < -1.0f) { EndExercise(false, "drove past the stop line without stopping"); return false; }
                _still = speed < 0.1f ? _still + dt : 0f;
                bool onSlope = pos.y > YardLayout.RampUpZ0 + 1f;
                if (_still > 1.5f && onSlope && toLine < 1.5f)
                {
                    _hillStopped = true;
                    if (toLine < -0.3f) Fault(FaultKind.PoorPosition, $"stopped {-toLine:F1} m past the line");
                    _roll.Begin(pos.y);
                    _hillHold = 0f;
                    _hud.SetInstruction("↑", "Hold it... now move off up the hill");
                }
                guide = $"Front of the car to the line: {toLine:F1} m";
                return true;
            }
            _hillHold += dt;
            _roll.Step(pos.y);
            if (_roll.Finished && Once("rollback"))
            {
                if (_roll.Max > RollbackMeter.Serious) Fault(FaultKind.Rollback, $"{_roll.Max:F2} m back", FaultSeverity.Serious);
                else if (_roll.Max > RollbackMeter.Minor) Fault(FaultKind.Rollback, $"{_roll.Max:F2} m back");
                _hud.SetInstruction("↑", "Drive over the top and down to the end");
            }
            if (pos.y > YardLayout.RampDownZ1 + 1f) { EndExercise(true, ""); return false; }
            guide = _roll.Finished ? $"Rolled back {_roll.Max:F2} m" : $"Rolling back: {Mathf.Max(0f, _roll.Max):F2} m";
            return true;
        }

        // ------------------------------------------------------------------ top view

        void UpdateView(float speed)
        {
            bool want = (_ex == YardExercise.Reverse || _ex == YardExercise.Bay || _ex == YardExercise.Parallel) && speed < 4.2f;
            if (want && _viewCam == null)
            {
                _viewRt = new RenderTexture(384, 384, 16) { name = "MASAR parking view" };
                var go = new GameObject("ParkingViewCamera");
                _viewCam = go.AddComponent<Camera>();
                _viewCam.orthographic = true;
                _viewCam.orthographicSize = 5.2f;
                _viewCam.nearClipPlane = 0.3f; _viewCam.farClipPlane = 40f;
                _viewCam.targetTexture = _viewRt;
                _viewCam.depth = -10;
            }
            if (_viewCam != null)
            {
                _viewCam.enabled = want;
                if (want)
                {
                    var t = _car.transform;
                    var f = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                    _viewCam.transform.SetPositionAndRotation(t.position + Vector3.up * 14f, Quaternion.LookRotation(Vector3.down, f));
                }
            }
            _hud.SetView(want ? _viewRt : null);
        }
    }

    /// <summary>Forwards the car's collisions to the yard examiner.</summary>
    public sealed class YardContactRelay : MonoBehaviour
    {
        public YardExam Exam;
        void OnCollisionEnter(Collision c) { if (Exam != null && Exam.isActiveAndEnabled) Exam.OnContact(c); }
    }
}
