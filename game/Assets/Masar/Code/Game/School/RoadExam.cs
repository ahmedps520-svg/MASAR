using System.Collections.Generic;
using System.Text;
using Masar.Core;
using Masar.Game.Rules;
using Masar.Game.UI;
using Masar.Vehicles;
using Masar.World.Traffic;
using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>
    /// The road-test examiner in the city (M5-4). Plans a route (<see cref="RoutePlanner"/>), gives
    /// the directions ("In 80 m, turn left at the lights"), follows the car along it from the lane it
    /// is in (<see cref="ViolationMonitor.CurrentLane"/>), reroutes after a wrong turn without
    /// marking it, and marks the driving:
    /// - serious: every Month 4 violation (speeding, red light, wrong way, no headlights, collisions,
    ///   hitting a pedestrian), and driving close past a pedestrian who is crossing;
    /// - minor: no signal before a turn, a lane change or pulling up; a turn from the wrong lane;
    ///   straddling lanes; stopping over the stop line at red; following closer than one second;
    ///   going over the limit by less than the fined margin; stalling.
    /// The test ends when the car pulls up on the right after the last instruction.
    /// </summary>
    public sealed class RoadExam : MonoBehaviour
    {
        public const int Junctions = 7;
        public const float MaxMinutes = 25f;

        public SchoolRequest Request { get; private set; }
        public FaultSheet Sheet { get; private set; }
        public bool Finished { get; private set; }
        public bool Passed { get; private set; }
        public List<RouteStep> Steps => _steps;
        public int StepIndex => _k;
        public int Reroutes { get; private set; }
        /// <summary>QA: the lane autopilot drives the route (no cards; the result is logged, not recorded).</summary>
        public LaneAutopilot QaDriver;
        public System.Action<RoadExam> Completed;

        DriveSession _session;
        VehicleController _car;
        Transform _canvas;
        ExamHud _hud;
        GameObject _card;
        ViolationMonitor _vm;
        CityGraph _g;
        RoutePlanner _planner;
        TurnSignals _signals;
        CarFootprint _fp;
        List<RouteStep> _steps = new List<RouteStep>();
        int _k, _toldDone, _seed;
        bool _running, _pullUp;
        float _t0, _offRoute, _still, _lastLaneTime;
        int _lastRoad = -1, _approachUsed = -1;
        float _junctionEntry = -1f;
        Vector3 _lastExitPos;
        // detectors
        float _straddle, _close, _slight, _nextStraddle, _nextClose, _nextSlight, _nextPed, _slightCool;
        int _stopLineApproach = -1;
        bool _engineWasRunning = true;
        readonly RaycastHit[] _hits = new RaycastHit[16];
        LineRenderer _line;
        readonly List<Vector3> _linePts = new List<Vector3>(256);

        bool IsTest => Request.Mode == SchoolMode.RoadTest;

        public static RoadExam Begin(DriveSession session, VehicleController car, Transform canvas, SchoolRequest request, ViolationMonitor vm, CityGraph graph)
        {
            var e = session.gameObject.AddComponent<RoadExam>();
            e._session = session; e._car = car; e._canvas = canvas; e.Request = request; e._vm = vm; e._g = graph;
            e.Sheet = new FaultSheet(Faults.RoadMaxMinor);
            e._hud = ExamHud.Create(canvas);
            e._planner = new RoutePlanner(graph);
            e._signals = TurnSignals.Ensure(car);
            e._fp = CarFootprint.FromColliders(car.transform);
            e._seed = request.Seed != 0 ? request.Seed : System.Environment.TickCount;
            vm.Reported += e.OnViolation;
            e._hud.SetHeader(e.IsTest ? Loc.T("ROAD TEST") : Loc.T("ROAD PRACTICE"), Loc.T("Tahlia · Al Rawdah"));
            return e;
        }

        /// <summary>The car changed (pause menu, practice only).</summary>
        public void SetCar(VehicleController car)
        {
            _car = car;
            _signals = TurnSignals.Ensure(car);
            _fp = CarFootprint.FromColliders(car.transform);
        }

        /// <summary>Plans the route and briefs (the QA driver starts at once).</summary>
        public void Open()
        {
            if (!Plan(Junctions)) { ShowCard(Loc.T("Road test"), Loc.T("No route could be planned from here. Start from the map's start point."), (Loc.T("Leave"), Leave)); return; }
            if (QaDriver != null) { StartRun(); return; }
            string body = IsTest
                ? Loc.T("Follow my directions. I will tell you where to turn, in good time. If you take a wrong turn, carry on safely: I will find another way, and that is not a fault.") + "\n\n" +
                  Loc.F("Any serious fault (a traffic violation, a collision, not waiting for a pedestrian) fails the test, as do more than {0} minor faults. Signal before every turn and lane change, keep in your lane, and keep at least two seconds behind the car ahead.", Faults.RoadMaxMinor) + "\n\n" +
                  "<color=#A8AFB8>" + Loc.F("About {0:F1} km, {1} junctions. Day, clear weather, the school car. The car is in Park.", Mathf.Round(_planner.Length(_steps) / 100f) / 10f, _steps.FindAll(s => !s.Silent).Count) + "</color>"
                : Loc.T("A practice route with the same directions and marking as the test. The route is drawn on the road, and each fault is explained as it happens.");
            ShowCard(IsTest ? Loc.T("Road test") : Loc.T("Road practice"), body, (Loc.T("Start"), StartRun), (Loc.T("Leave"), Leave));
        }

        bool Plan(int junctions)
        {
            var p = _car.Body.position;
            int lane = QaDriver != null && QaDriver.CurrentLane >= 0 && _g.lanes[QaDriver.CurrentLane].junction < 0 ? QaDriver.CurrentLane
                : _vm.CurrentLane >= 0 ? _vm.CurrentLane : _planner.NearestLane(p, _car.transform.forward, out _);
            if (lane < 0) return false;
            Closest(lane, p, out float s);
            _steps = _planner.Plan(lane, s, _seed + Reroutes * 7919, Mathf.Max(2, junctions), switchLanes: QaDriver == null, minLength: QaDriver != null ? 900f : 1500f);
            _k = 0;
            if (_steps.Count == 0) return false;
            Debug.Log($"[MASAR school] route from lane {lane}: {_steps.Count} junctions ({_steps.FindAll(x => !x.Silent).Count} instructed), {_planner.Length(_steps):F0} m: " +
                      string.Join(", ", _steps.ConvertAll(x => x.Silent ? "(" + TurnName(x.Turn) + ")" : TurnName(x.Turn))));
            if (QaDriver != null)
            {
                // The autopilot follows exactly the planned connectors
                var plannedNext = new Dictionary<int, int>();
                foreach (var st in _steps) plannedNext[st.ApproachLane] = st.Connector;
                QaDriver.NextLaneChooser = l => plannedNext.TryGetValue(l, out int c) ? c : -1;
                QaDriver.Replan();
            }
            return true;
        }

        static string TurnName(int t) => t == 1 ? "right" : t == 2 ? "left" : t == 3 ? "U-turn" : "straight";

        /// <summary>The move at a junction, in the UI language, for fault details.</summary>
        static string TurnLabel(int t) => t == 1 ? Loc.T("right turn") : t == 2 ? Loc.T("left turn") : t == 3 ? Loc.T("U-turn") : Loc.T("straight on");

        internal void StartRun()
        {
            CloseCard();
            _running = true;
            _t0 = Time.time;
            _lastExitPos = _car.Body.position;
            _lastLaneTime = Time.time;
            if (!IsTest) BuildLine();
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

        void OnDestroy()
        {
            if (_vm != null) _vm.Reported -= OnViolation;
            if (_hud != null) Destroy(_hud.gameObject);
            if (_card != null) Destroy(_card);
            if (_line != null) Destroy(_line.gameObject);
        }

        // ------------------------------------------------------------------ marking

        float Now => Time.time - _t0;

        void Fault(FaultKind k, string detail, FaultSeverity? severity = null)
        {
            if (!_running) return;
            var f = Sheet.Add(k, Now, _car.Body.position, detail, null, severity);
            var info = f.Info;
            string text = (f.Severity == FaultSeverity.Serious ? Loc.F("Serious fault: {0}", info.Title) : Loc.F("Fault: {0}", info.Title)) + (string.IsNullOrEmpty(detail) ? "" : " · " + detail);
            if (!IsTest) text += $"\n<size=19>{info.Explanation}</size>";
            _hud.Notice(text, f.Severity == FaultSeverity.Serious ? ExamHud.SeriousColor : ExamHud.MinorColor, IsTest ? 4f : 7f);
            Debug.Log($"[MASAR school] road fault at {Now:F1}s: {f.Severity} {info.Title} {detail}");
        }

        void OnViolation(ViolationEvent e)
        {
            if (!_running || Finished) return;
            var k = Faults.FromViolation(e.Id);
            Fault(k, e.Detail);
        }

        // ------------------------------------------------------------------ the drive

        void FixedUpdate()
        {
            if (!_running || Finished || _car == null || _car.Body == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 p = _car.Body.position;
            Vector3 v = _car.Body.linearVelocity; v.y = 0f;
            float speed = v.magnitude;
            int lane = _vm.CurrentLane;

            if (QaDriver != null) QaSignals(p);
            Follow(lane, p, dt);
            if (Finished) return;
            CheckLaneChange(lane);
            CheckStraddle(lane, dt);
            CheckStopLine(speed);
            CheckFollowing(speed, dt);
            CheckSlightSpeeding(speed, dt);
            CheckPedestrians(p, speed);
            bool running = _car.Telemetry.EngineRunning;
            if (_engineWasRunning && !running) Fault(FaultKind.Stall, "");
            _engineWasRunning = running;
            if (Now > MaxMinutes * 60f) End(Loc.T("The test took too long and was stopped."));

            UpdateInstruction(p, speed);
            _hud.SetStatus(Loc.F("{0}   ·   minor {1}   ·   serious {2}", ExamHud.Clock(Now), Sheet.Minor, Sheet.Serious > 0 ? $"<color=#FF6B6B>{Sheet.Serious}</color>" : "0"));
            if (_line != null) UpdateLine();
        }

        /// <summary>Route progress: completes steps as the car reaches their exit road, and reroutes if it leaves the route.</summary>
        void Follow(int lane, Vector3 p, float dt)
        {
            if (lane < 0)
            {
                // In a junction (or between lanes): remember when the car left its approach
                if (_lastRoad >= 0 && _junctionEntry < 0f) _junctionEntry = Time.time;
                return;
            }
            if (lane != _lastRoad) { _lastRoad = lane; }
            if (_pullUp) { PullUp(lane, p, dt); return; }
            if (_k >= _steps.Count) { BeginPullUp(); return; }

            // Reached the exit of this step, or of a later one (short silent steps can be passed in one go)?
            for (int j = _k; j < _steps.Count && j < _k + 3; j++)
            {
                if (!_steps[j].ExitGroup.Contains(lane)) continue;
                for (int i = _k; i <= j; i++) CompleteStep(_steps[i], i == j ? _approachUsed : -1);
                _k = j + 1;
                _offRoute = 0f; _junctionEntry = -1f; _approachUsed = -1;
                _lastExitPos = p;
                if (_k >= _steps.Count) BeginPullUp();
                return;
            }
            var st = _steps[_k];
            if (st.ApproachGroup.Contains(lane)) { _approachUsed = lane; _junctionEntry = -1f; _offRoute = 0f; return; }
            if (st.Corridor.Contains(lane)) { _offRoute = 0f; _junctionEntry = -1f; return; }
            // Somewhere else: give it two seconds (lane edges, merges), then plan a new way from here
            _offRoute += dt;
            if (_offRoute > 2f)
            {
                Reroutes++;
                int left = Mathf.Max(2, Junctions - _toldDone);
                Debug.Log($"[MASAR school] off the route on lane {lane} (expected step {_k}): rerouting ({left} junctions left)");
                _seed += 13;
                if (Plan(left))
                {
                    _hud.Notice(Loc.T("No problem. We will take another way."), ExamHud.GoodColor, 3f);
                    if (_line != null) BuildLine();
                }
                _offRoute = 0f;
            }
        }

        void CompleteStep(RouteStep st, int approach)
        {
            if (!st.Silent) _toldDone++;
            if (st.Turn == 0) return;
            // Signal for the turn: the lever in the turn's direction some time in the 6 s before entering the junction
            int dir = st.Turn == 1 ? 1 : -1;
            float entered = _junctionEntry > 0f ? _junctionEntry : Time.time;
            float last = _signals.LastOn(dir);
            if (last < entered - 6f)
            {
                bool wrong = _signals.LastOn(-dir) >= entered - 6f;
                Fault(FaultKind.NoSignalTurn, wrong ? Loc.F("signalled the wrong way for the turn ({0})", TurnLabel(st.Turn)) : TurnLabel(st.Turn));
            }
            // Lane discipline: the approach lane the car used must have a connector for this move
            if (approach >= 0 && !HasMove(approach, st)) Fault(FaultKind.WrongLaneTurn, Loc.F("{0} from lane {1}", TurnLabel(st.Turn), approach));
        }

        bool HasMove(int approach, RouteStep st)
        {
            var l = _g.lanes[approach];
            for (int k = 0; k < l.nextCount; k++)
            {
                int c = _g.next[l.nextStart + k];
                var lc = _g.lanes[c];
                if (lc.junction < 0 || lc.nextCount == 0) continue;
                if (lc.turn == st.Turn && st.ExitGroup.Contains(_g.next[lc.nextStart])) return true;
            }
            return false;
        }

        void BeginPullUp()
        {
            if (_pullUp) return;
            _pullUp = true;
            _still = 0f;
            Debug.Log($"[MASAR school] last junction done at {Now:F0}s: pull up on the right");
        }

        /// <summary>The end: stop on the right-hand lane, not at a stop line, after signalling right.</summary>
        void PullUp(int lane, Vector3 p, float dt)
        {
            float past = Vector3.Distance(p, _lastExitPos);
            if (past < 40f) return;
            float speed = _car.Body.linearVelocity.magnitude;
            bool rightmost = RightmostLane(lane, p) || QaDriver != null;   // the autopilot does not change lanes
            bool atStopLine = _vm.StopLineDistance < 15f;   // not at a junction's stop line
            _still = speed < 0.3f && rightmost && !atStopLine ? _still + dt : 0f;
            if (_still < 2f) return;
            if (_signals.LastOn(1) < Time.time - 12f && !_signals.Hazards && QaDriver == null) Fault(FaultKind.NoSignalTurn, Loc.T("pulling up on the right"));
            End(null);
        }

        /// <summary>True if no lane of the same road and direction lies to the right of this one.</summary>
        bool RightmostLane(int lane, Vector3 p)
        {
            var grp = _planner.Group(lane);
            if (grp.Count <= 1) return true;
            _g.Sample(lane, _g.lanes[lane].length * 0.5f, out var mid, out var tan);
            var right = new Vector3(tan.z, 0f, -tan.x).normalized;
            foreach (int o in grp)
            {
                if (o == lane) continue;
                _g.Sample(o, _g.lanes[o].length * 0.5f, out var m2, out _);
                if (Vector3.Dot(m2 - mid, right) > 1.5f) return false;
            }
            return true;
        }

        /// <summary>QA: the autopilot signals 55 m before each turn and stops to pull up at the end.</summary>
        void QaSignals(Vector3 p)
        {
            int turn = QaDriver.UpcomingTurn(55f, out _);
            if (turn != 0) _signals.Set(turn);
            else if (_vm.CurrentLane >= 0 && !_pullUp) _signals.Set(0);
            if (_pullUp && Vector3.Distance(p, _lastExitPos) >= 40f && (_vm.StopLineDistance > 60f || QaDriver.MaxSpeed == 0f)) { QaDriver.MaxSpeed = 0f; _signals.Set(1); }
        }

        // ------------------------------------------------------------------ detectors

        void CheckLaneChange(int lane)
        {
            if (lane < 0) return;
            if (_prevLane >= 0 && lane != _prevLane && _planner.Group(_prevLane).Contains(lane) && Time.time - _prevLaneSeen < 1.5f)
            {
                _g.Sample(_prevLane, _g.lanes[_prevLane].length * 0.5f, out var a, out var tan);
                _g.Sample(lane, _g.lanes[lane].length * 0.5f, out var b, out _);
                var right = new Vector3(tan.z, 0f, -tan.x);
                int dir = Vector3.Dot(b - a, right) > 0f ? 1 : -1;
                if (_signals.LastOn(dir) < Time.time - 5f && !(QaDriver != null))
                    Fault(FaultKind.NoSignalLaneChange, dir > 0 ? Loc.T("moved right") : Loc.T("moved left"));
            }
            _prevLane = lane;
            _prevLaneSeen = Time.time;
        }
        int _prevLane = -1;
        float _prevLaneSeen;

        void CheckStraddle(int lane, float dt)
        {
            bool over = lane >= 0 && _vm.LaneOffset > 1.3f && _car.Body.linearVelocity.magnitude > 3f;
            _straddle = over ? _straddle + dt : 0f;
            if (_straddle > 4f && Time.time > _nextStraddle)
            {
                Fault(FaultKind.LaneDiscipline, Loc.F("{0:F1} m off the middle of the lane for {1:F0} s", _vm.LaneOffset, _straddle));
                _nextStraddle = Time.time + 20f;
                _straddle = 0f;
            }
        }

        void CheckStopLine(float speed)
        {
            int ap = _vm.ApproachLane;
            if (ap < 0 || !_vm.ApproachRed || speed > 0.3f) return;
            // The painted stop line is StopLineSetback before the lane end (where the red-light offence counts)
            float frontPast = _fp.Front - (_vm.StopLineDistance - CityGraph.StopLineSetback);
            if (frontPast > 0.5f && _vm.StopLineDistance > 0f && ap != _stopLineApproach)
            {
                _stopLineApproach = ap;
                Fault(FaultKind.StopLineOverrun, Loc.F("the front {0:F1} m over the line", frontPast));
            }
        }

        void CheckFollowing(float speed, float dt)
        {
            if (speed < 30f / 3.6f) { _close = 0f; return; }
            var tr = _car.transform;
            Vector3 fwd = tr.forward; fwd.y = 0f; fwd.Normalize();
            float range = speed * 1.2f + _fp.Front + 2f;
            int n = Physics.SphereCastNonAlloc(tr.position + Vector3.up * 0.9f, 0.8f, fwd, _hits, range, ~0, QueryTriggerInteraction.Ignore);
            float gap = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var rb = _hits[i].collider.attachedRigidbody;
                if (rb == null || rb == _car.Body || rb.GetComponent<TrafficCar>() == null) continue;
                gap = Mathf.Min(gap, _hits[i].distance - _fp.Front + 0.8f);
            }
            float headway = gap / speed;
            _close = headway < 1f ? _close + dt : 0f;
            if (_close > 3f && Time.time > _nextClose)
            {
                Fault(FaultKind.FollowingTooClose, Loc.F("{0:F1} s behind the car ahead at {1:F0} km/h", headway, speed * 3.6f));
                _nextClose = Time.time + 30f;
                _close = 0f;
            }
        }

        void CheckSlightSpeeding(float speed, float dt)
        {
            int lim = _vm.LimitKmh;
            float kmh = speed * 3.6f;
            bool over = lim > 0 && kmh > lim + 1f && kmh - lim <= TrafficRules.SpeedingTolerance(lim);
            _slight = over ? _slight + dt : 0f;
            if (kmh <= lim) _slightCool += dt; else _slightCool = 0f;
            if (_slight > 3f && Time.time > _nextSlight)
            {
                Fault(FaultKind.SlightSpeeding, Loc.F("{0:F0} km/h in a {1} km/h zone", kmh, lim));
                _nextSlight = Time.time + 1e6f;   // once per episode: re-armed after 10 s within the limit
                _slight = 0f;
            }
            if (_slightCool > 10f && _nextSlight > Time.time + 1e5f) _nextSlight = 0f;
        }

        void CheckPedestrians(Vector3 p, float speed)
        {
            if (speed < 2.5f || Time.time < _nextPed) return;
            var tr = _car.transform;
            Vector3 fwd = tr.forward; fwd.y = 0f; fwd.Normalize();
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            foreach (var c in PedestrianSystem.Crossers)
            {
                Vector3 d = c - p; d.y = 0f;
                float ahead = Vector3.Dot(d, fwd) - _fp.Front, side = Mathf.Abs(Vector3.Dot(d, right));
                if (ahead > -0.5f && ahead < 6f && side < _fp.HalfWidth + 1.2f)
                {
                    Fault(FaultKind.PedestrianNotWaited, Loc.F("{0:F1} m from a pedestrian on the crossing at {1:F0} km/h", Mathf.Max(0f, ahead), speed * 3.6f));
                    _nextPed = Time.time + 8f;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ instructions

        void UpdateInstruction(Vector3 p, float speed)
        {
            if (_pullUp)
            {
                float past = Vector3.Distance(p, _lastExitPos);
                if (past >= 40f) _hud.SetInstruction("↘", Loc.T("Pull up on the right when it is safe"));
                else _hud.SetInstruction("↑", Loc.T("Follow the road ahead"));
                return;
            }
            // The next junction with a choice
            for (int j = _k; j < _steps.Count; j++)
            {
                var st = _steps[j];
                if (st.Silent) continue;
                float d = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(st.StopLine.x, 0f, st.StopLine.z));
                if (d < Mathf.Max(90f, speed * 7f)) { _hud.SetInstruction(st.Arrow, st.Instruction(d)); return; }
                break;
            }
            _hud.SetInstruction("↑", Loc.T("Follow the road ahead"));
        }

        // ------------------------------------------------------------------ the end

        void End(string stopped)
        {
            if (Finished) return;
            Finished = true;
            _running = false;
            Passed = stopped == null && Sheet.Passed;
            _hud.SetInstruction(null, null);
            var sb = new StringBuilder();
            sb.Append(Sheet.Report($"MASAR road test ({System.DateTime.Now:yyyy-MM-dd HH:mm}), car {_car.name}, route seed {_seed}"));
            sb.Append($"duration={Now:F0}s\nreroutes={Reroutes}\njunctions={_toldDone}\n");
            if (stopped != null) sb.Append("stopped=").Append(stopped).Append('\n');
            string report = sb.ToString();
            Debug.Log("[MASAR school] road test result\n" + report);
            Completed?.Invoke(this);
            if (QaDriver != null) return;
            string path = IsTest ? SchoolProgress.SaveReport(SchoolStage.Road, report) : null;
            bool licence = false;
            if (IsTest) licence = SchoolProgress.Record(new SchoolAttempt { stage = SchoolStage.Road, passed = Passed, score = Sheet.Minor, serious = Sheet.Serious, summary = Sheet.Verdict() });
            _car.Simulation.Drivetrain.SetSelector(GearSelector.Park, 0f);
            var body = new StringBuilder();
            body.Append(Passed ? "<color=#5BE38A>" + Loc.T("PASSED") + "</color>" : "<color=#FF6B6B>" + Loc.T("NOT PASSED") + "</color>").Append("   ").Append(stopped ?? Sheet.Verdict()).Append("\n\n");
            if (Sheet.Items.Count == 0) body.Append(Loc.T("No faults. Well driven.")).Append('\n');
            foreach (var f in Sheet.Items)
                body.Append($"{ExamHud.Clock(f.Time)}  {(f.Severity == FaultSeverity.Serious ? "<color=#FF6B6B>" + Loc.T("SERIOUS") + "</color>" : "<color=#FFC24D>" + Loc.T("minor") + "</color>")}  {f.Info.Title}{(string.IsNullOrEmpty(f.Detail) ? "" : " · " + f.Detail)}\n<color=#A8AFB8>{f.Info.Explanation} ({f.Info.Source})</color>\n");
            body.Append("\n<color=#A8AFB8>").Append(Reroutes == 1 ? Loc.F("{0} junctions, {1}, {2} reroute.", _toldDone, ExamHud.Clock(Now), Reroutes) : Loc.F("{0} junctions, {1}, {2} reroutes.", _toldDone, ExamHud.Clock(Now), Reroutes)).Append("</color>");
            if (licence) body.Append("\n\n<color=#FEBC5A>").Append(Loc.T("All three tests passed: your MASAR licence is ready in the driving school menu.")).Append("</color>");
            if (path != null) body.Append("\n<color=#A8AFB8>").Append(Loc.F("Full report: Files > MASAR > school > {0}", System.IO.Path.GetFileName(path))).Append("</color>");
            ShowCard(IsTest ? Loc.T("Road test result") : Loc.T("Practice route finished"), body.ToString(), (Loc.T("Back to the driving school"), Leave));
        }

        // ------------------------------------------------------------------ practice route line

        void BuildLine()
        {
            if (_line == null)
            {
                var go = new GameObject("PracticeRouteLine");
                _line = go.AddComponent<LineRenderer>();
                _line.widthMultiplier = 0.55f;
                _line.numCornerVertices = 2;
                _line.alignment = LineAlignment.TransformZ;
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                var mat = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
                mat.color = new Color(1f, 0.74f, 0.35f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.74f, 0.35f, 1f));
                _line.sharedMaterial = mat;
                _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _line.receiveShadows = false;
            }
            UpdateLine();
        }

        /// <summary>The next ~350 m of the route as a line on the road (practice only).</summary>
        void UpdateLine()
        {
            _linePts.Clear();
            float budget = 350f;
            var p = _car.Body.position;
            int cur = _vm.CurrentLane;
            if (cur >= 0)
            {
                Closest(cur, p, out float s);
                AppendLane(cur, s, ref budget);
            }
            for (int j = _k; j < _steps.Count && budget > 0f; j++)
            {
                var st = _steps[j];
                if (cur < 0 || !_planner.Group(cur).Contains(st.ApproachLane) || j > _k) AppendLane(st.ApproachLane, 0f, ref budget);
                AppendLane(st.Connector, 0f, ref budget);
                AppendLane(st.ExitLane, 0f, ref budget);
                cur = -1;
            }
            _line.positionCount = _linePts.Count;
            for (int i = 0; i < _linePts.Count; i++) _line.SetPosition(i, _linePts[i]);
        }

        void AppendLane(int lane, float from, ref float budget)
        {
            if (budget <= 0f) return;
            float len = _g.lanes[lane].length;
            for (float s = from; s <= len && budget > 0f; s += 4f, budget -= 4f)
            {
                _g.Sample(lane, s, out var pos, out _);
                _linePts.Add(pos + Vector3.up * 0.12f);
            }
        }

        void Closest(int lane, Vector3 p, out float s)
        {
            var l = _g.lanes[lane];
            float acc = 0f, best = float.MaxValue; s = 0f;
            int end = l.pointStart + l.pointCount - 1;
            for (int k = l.pointStart; k < end; k++)
            {
                Vector3 a = _g.points[k], b = _g.points[k + 1], ab = b - a;
                float len = ab.magnitude;
                if (len < 1e-4f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / (len * len));
                float d = (p - (a + ab * t)).sqrMagnitude;
                if (d < best) { best = d; s = acc + t * len; }
                acc += len;
            }
        }
    }
}
