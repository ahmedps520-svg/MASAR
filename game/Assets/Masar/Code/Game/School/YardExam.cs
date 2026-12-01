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
        string Header => IsTest ? Loc.F("YARD TEST · {0} of {1}", (int)_ex + 1, YardLayout.ExerciseCount) : Loc.T("YARD PRACTICE");

        // ------------------------------------------------------------------ flow

        void Brief()
        {
            _phase = Phase.Brief;
            PlaceCar();
            _hud.SetHeader(Header, YardLayout.Title(_ex));
            _hud.SetInstruction(null, null);
            _hud.SetGuidance("");
            string body = YardLayout.Instructions(_ex) +
                          "\n\n<color=#A8AFB8>" + Loc.F("Time allowed: {0}.", ExamHud.Clock(YardLayout.TimeLimit(_ex))) +
                          (YardLayout.CorrectionsAllowed(_ex) < 100 ? " " + Loc.F("Changes between forward and reverse allowed: {0}.", YardLayout.CorrectionsAllowed(_ex)) : "") +
                          " " + Loc.T("The car is in Park: select Drive or Reverse to begin.") + "</color>";
            if (IsTest && _ex == YardExercise.Slalom)
                body = Loc.F("Five manoeuvres in the school yard, in the school car. Any serious fault, or more than {0} minor faults in all, and the test is not passed.", Faults.YardMaxMinor) + "\n\n" + body;
            if (AutoContinue) { StartRun(); return; }
            ShowCard(IsTest ? Loc.F("Exercise {0} of {1}: {2}", (int)_ex + 1, YardLayout.ExerciseCount, YardLayout.Title(_ex)) : YardLayout.Title(_ex), body,
                (Loc.T("Start"), StartRun), (Loc.T("Leave"), Leave));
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
                case YardExercise.Slalom: return Loc.T("Weave through the cones: first one on your right");
                case YardExercise.Reverse: return Loc.T("Reverse along the lane past the far line");
                case YardExercise.Bay: return Loc.T("Reverse into the bay with the posts, then P");
                case YardExercise.Parallel: return Loc.T("Reverse into the box by the kerb, then P");
                default: return Loc.T("Stop with the front at the white line");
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
                lines.Append($"{(f.Severity == FaultSeverity.Serious ? "<color=#FF6B6B>" + Loc.T("SERIOUS") + "</color>" : "<color=#FFC24D>" + Loc.T("minor") + "</color>")}  {f.Info.Title}{(string.IsNullOrEmpty(f.Detail) ? "" : " · " + f.Detail)}\n");
            }
            string verdict = !completed ? Loc.F("Not completed: {0}", why) : serious > 0 ? Loc.T("Completed, with a serious fault") : minor == 0 ? Loc.T("Completed without faults")
                           : minor == 1 ? Loc.F("Completed: {0} minor fault", minor) : Loc.F("Completed: {0} minor faults", minor);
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
                ShowCard(YardLayout.Title(_ex), body + "\n\n<color=#A8AFB8>" + Loc.F("So far: {0} minor, {1} serious.", Sheet.Minor, Sheet.Serious) + "</color>",
                    last ? (Loc.T("See the result"), (System.Action)FinishTest) : (Loc.T("Next exercise"), (System.Action)Next), (Loc.T("Leave the test"), Leave));
            }
            else
            {
                if (AutoContinue) { Finished = true; Completed?.Invoke(this); return; }
                ShowCard(YardLayout.Title(_ex), body,
                    (Loc.T("Try again"), () => { CloseCard(); Brief(); }),
                    (Loc.T("Next exercise"), () => { CloseCard(); _ex = (YardExercise)(((int)_ex + 1) % YardLayout.ExerciseCount); Brief(); }),
                    (Loc.T("Leave"), Leave));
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
            string body = (passed ? "<color=#5BE38A>" + Loc.T("PASSED") + "</color>" : "<color=#FF6B6B>" + Loc.T("NOT PASSED") + "</color>") + $"   {Sheet.Verdict()}\n\n" +
                          string.Join("\n", _summaries) +
                          "\n\n" + (passed ? Loc.T("Next: the road test in Tahlia, from the driving school menu.") : Loc.T("Practise the exercises that went wrong, then take the test again.")) +
                          (licence ? "\n\n<color=#FEBC5A>" + Loc.T("All three tests passed: your MASAR licence is ready in the driving school menu.") + "</color>" : "") +
                          (path != null ? "\n\n<color=#A8AFB8>" + Loc.F("Full report: Files > MASAR > school > {0}", System.IO.Path.GetFileName(path)) + "</color>" : "");
            ShowCard(Loc.T("Yard test result"), body, (Loc.T("Back to the driving school"), Leave), (Loc.T("Take it again"), () => { CloseCard(); Restart(); }));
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
            _hud.Notice((f.Severity == FaultSeverity.Serious ? Loc.F("Serious fault: {0}", info.Title) : Loc.F("Fault: {0}", info.Title)) + (string.IsNullOrEmpty(detail) ? "" : " · " + detail),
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
                if (Once($"m{marker.exercise}{marker.index}")) Fault(FaultKind.ConeTouched, marker.isCone ? Loc.F("cone {0}", marker.index + 1) : Loc.T("marker post"));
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
                Fault(FaultKind.Collision, Loc.F("hit {0} at {1:F0} km/h", c.collider.name, c.relativeVelocity.magnitude * 3.6f));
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
            if (_dirs.Changes > allowed && Once("dir" + _dirs.Changes)) Fault(FaultKind.TooManyCorrections, Loc.F("{0} changes of direction (allowed {1})", _dirs.Changes, allowed));
            bool running = _car.Telemetry.EngineRunning;
            if (_engineWasRunning && !running && Once("stall")) Fault(FaultKind.Stall, "");
            _engineWasRunning = running;
            CheckKerbMount();
            if (elapsed > YardLayout.TimeLimit(_ex)) { EndExercise(false, Loc.T("out of time")); return; }

            // --- the exercise
            string guide = "";
            switch (_ex)
            {
                case YardExercise.Slalom:
                {
                    var r = _gates.Step(_prevX, pos);
                    if (r == SlalomGates.Result.Missed) { EndExercise(false, Loc.F("cone {0} passed on the wrong side", _gates.Next)); return; }
                    if (Mathf.Abs(pos.y - YardLayout.SlalomZ) > 7f) { EndExercise(false, Loc.T("left the slalom course")); return; }
                    if (_gates.Done && pos.x > YardLayout.SlalomFinishX) { EndExercise(true, ""); return; }
                    guide = _gates.Done ? Loc.T("Drive over the finish line")
                        : SlalomGates.RequiredSide(_gates.Next) > 0 ? Loc.F("Cone {0} of {1}: keep it on your RIGHT", _gates.Next + 1, _gates.Count) : Loc.F("Cone {0} of {1}: keep it on your LEFT", _gates.Next + 1, _gates.Count);
                    break;
                }
                case YardExercise.Reverse:
                {
                    float off = pos.y - YardLayout.ReverseZ;
                    if (Mathf.Abs(off) > 3.2f) { EndExercise(false, Loc.T("left the reversing lane")); return; }
                    // Wheels on or over the side lines while inside the lane's length
                    var sim = _car.Simulation;
                    for (int i = 0; i < 4; i++)
                    {
                        if (!sim.Wheels[i].Grounded) continue;
                        var cp = _car.ContactPoints[i];
                        if (cp.x < YardLayout.ReverseFarX || cp.x > YardLayout.ReverseEntryX) continue;
                        float edge = YardLayout.ReverseHalfWidth - 0.06f - 0.10f;   // line half width, tyre half width
                        float lat = cp.z - YardLayout.ReverseZ;
                        if (Mathf.Abs(lat) > edge && Once(lat > 0 ? "lineN" : "lineS")) Fault(FaultKind.LineTouched, lat > 0 ? Loc.T("left-hand line") : Loc.T("right-hand line"));
                    }
                    float maxX = float.MinValue;
                    foreach (var c in _corners) maxX = Mathf.Max(maxX, c.x);
                    if (maxX < YardLayout.ReverseFarX) { EndExercise(true, ""); return; }
                    guide = (off > 0 ? Loc.F("Off centre {0:F2} m (toward your left)", Mathf.Abs(off)) : Loc.F("Off centre {0:F2} m (toward your right)", Mathf.Abs(off))) + " · " + Loc.F("{0:F1} m to go", Mathf.Max(0f, maxX - YardLayout.ReverseFarX));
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
            _hud.SetStatus(Loc.F("{0} of {1}   ·   minor {2}   ·   serious {3}", ExamHud.Clock(elapsed), ExamHud.Clock(YardLayout.TimeLimit(_ex)), Sheet.Minor, Sheet.Serious > 0 ? $"<color=#FF6B6B>{Sheet.Serious}</color>" : "0"));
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
                return bay ? Loc.T("Drive past the bay with the posts, then reverse into it") : Loc.T("Drive past the box, stop level with its front posts, then reverse in");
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
            if (bay) return Loc.F("Left {0} · right {1} · to the back line {2} · angle {3:F0}°", Fmt(dl), Fmt(dr), Fmt(back), angle);
            return Loc.F("Kerb gap {0} · front {1} · rear {2} · angle {3:F0}°", Fmt(YardJudge.KerbGap(_corners, YardLayout.KerbX)), Fmt(back), Fmt(front), angle);
        }

        static string Fmt(float m) => m < 0f ? "<color=#FF6B6B>" + Loc.F("{0} m", m.ToString("F2")) + "</color>" : Loc.F("{0} m", m.ToString("F2"));

        void JudgeParking(Rect box, bool bay, Vector2 fwd)
        {
            // Bay: reversed in, so the car faces out (south). Parallel: facing the way of the traffic (north).
            if (bay ? fwd.y > -0.7f : fwd.y < 0.7f) { EndExercise(false, bay ? Loc.T("parked nose-in: reverse into the bay") : Loc.T("parked facing the wrong way")); return; }
            float angle = YardJudge.AxisAngle(fwd, Vector2.up);
            var r = YardJudge.JudgeParking(box, _corners, angle, out string why);
            if (r == YardJudge.Parking.Failed) { EndExercise(false, why); return; }
            if (r == YardJudge.Parking.Untidy) Fault(FaultKind.PoorPosition, why);
            if (!bay)
            {
                float gap = YardJudge.KerbGap(_corners, YardLayout.KerbX);
                if (gap > 0.35f) Fault(FaultKind.PoorPosition, Loc.F("{0:F2} m from the kerb (35 cm at most)", gap));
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
                if (toLine < -1.0f) { EndExercise(false, Loc.T("drove past the stop line without stopping")); return false; }
                _still = speed < 0.1f ? _still + dt : 0f;
                bool onSlope = pos.y > YardLayout.RampUpZ0 + 1f;
                if (_still > 1.5f && onSlope && toLine < 1.5f)
                {
                    _hillStopped = true;
                    if (toLine < -0.3f) Fault(FaultKind.PoorPosition, Loc.F("stopped {0:F1} m past the line", -toLine));
                    _roll.Begin(pos.y);
                    _hillHold = 0f;
                    _hud.SetInstruction("↑", Loc.T("Hold it... now move off up the hill"));
                }
                guide = Loc.F("Front of the car to the line: {0:F1} m", toLine);
                return true;
            }
            _hillHold += dt;
            _roll.Step(pos.y);
            if (_roll.Finished && Once("rollback"))
            {
                if (_roll.Max > RollbackMeter.Serious) Fault(FaultKind.Rollback, Loc.F("{0:F2} m back", _roll.Max), FaultSeverity.Serious);
                else if (_roll.Max > RollbackMeter.Minor) Fault(FaultKind.Rollback, Loc.F("{0:F2} m back", _roll.Max));
                _hud.SetInstruction("↑", Loc.T("Drive over the top and down to the end"));
            }
            if (pos.y > YardLayout.RampDownZ1 + 1f) { EndExercise(true, ""); return false; }
            guide = _roll.Finished ? Loc.F("Rolled back {0:F2} m", _roll.Max) : Loc.F("Rolling back: {0:F2} m", Mathf.Max(0f, _roll.Max));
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
