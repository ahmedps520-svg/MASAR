using System.Collections.Generic;
using Masar.Cameras;
using Masar.Game.UI;
using Masar.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Masar.Game
{
    /// <summary>
    /// Free-drive session in a driving scene. It wires the vehicle, camera rig, HUD,
    /// touch controls and pause menu to the persistent services.
    /// </summary>
    public sealed class DriveSession : MonoBehaviour
    {
        public VehicleController vehicle;
        public CameraRig cameraRig;
        public Transform spawnPoint;
        public string menuScene = "MainMenu";
        /// <summary>Data credit shown on screen while driving (generated maps: OpenStreetMap, ODbL).</summary>
        public string mapAttribution = "";

        private Canvas _canvas;
        private DriveHud _hud;
        private TouchControls _touch;
        private GameObject _pause;
        private GameObject _subPanel;
        private bool _paused;
        private DriveBenchmark _bench;
        private Text _benchStatus;
        private GameObject _benchResult;
        private TimeOfDay _timeOfDay;
        private Masar.Game.Rules.ViolationMonitor _violations;
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private Masar.Game.School.SchoolRequest _school;
        private Masar.Game.School.YardExam _yard;
        private Masar.Game.School.RoadExam _road;
        private bool _holdTime;

        /// <summary>The driving-school request of this drive (null in free drive).</summary>
        public Masar.Game.School.SchoolRequest School => _school;
        public Masar.Game.School.YardExam Yard => _yard;
        public Masar.Game.School.RoadExam Road => _road;

        /// <summary>Traffic violations of this drive (city maps only, else null).</summary>
        public Masar.Game.Rules.ViolationMonitor Violations => _violations;

        /// <summary>
        /// Swaps the scene's placeholder car for the selected one before anything else starts.
        /// The command line (-masarCar id) overrides the saved choice, for perf runs.
        /// </summary>
        private void Awake()
        {
            if (vehicle == null) vehicle = FindFirstObjectByType<VehicleController>();
            // A driving-school drive (M5-5), handed over by the school menu
            var req = Masar.Game.School.SchoolSession.Pending;
            Masar.Game.School.SchoolSession.Pending = null;
            if (req != null && req.Scene == SceneManager.GetActiveScene().name) _school = req;
            var catalog = CarCatalog.Instance;
            if (catalog == null || vehicle == null) return;
            string id = SettingsStore.Current.selectedCar;
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-masarCar");
            if (ai >= 0 && ai + 1 < args.Length) id = args[ai + 1];
            else if (System.Array.IndexOf(args, "-masarSmokeTest") >= 0) id = "test_sedan";   // deterministic perf baselines
            // Tests are taken in the school car; other drives in an unlocked car (the supercars need the licence)
            if (_school != null && _school.IsTest) id = Masar.Game.School.CarAccess.SchoolCarId;
            var entry = Masar.Game.School.CarAccess.Resolve(catalog, id);
            if (entry == null || (entry.prefab != null && entry.prefab.name == vehicle.gameObject.name)) return;
            var v = Replace(vehicle, entry, vehicle.transform.position, vehicle.transform.rotation);
            if (v == null) return;
            vehicle = v;
            if (cameraRig != null) cameraRig.target = vehicle;
            Debug.Log($"[MASAR] Car: {entry.displayName} ({entry.id})");
        }

        private static VehicleController Replace(VehicleController old, CarCatalog.Entry entry, Vector3 pos, Quaternion rot)
        {
            var prefab = entry.LoadPrefab();
            if (prefab == null) { Debug.LogError($"[MASAR] Car {entry.id} could not be loaded"); return null; }
            var go = Instantiate(prefab, pos, rot);
            go.name = prefab.name;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            // Free the previous car's meshes and textures (only the chosen car stays in memory)
            Resources.UnloadUnusedAssets();
            return go.GetComponent<VehicleController>();
        }

        /// <summary>Pause-menu car change: the new car appears where the old one is, at rest.</summary>
        public void SwitchCar(CarCatalog.Entry entry)
        {
            if (entry == null || !entry.IsAvailable) return;
            var t = vehicle.transform;
            var fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            var rot = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-4f ? fwd : Vector3.forward, Vector3.up);
            var v = Replace(vehicle, entry, t.position + Vector3.up * 0.15f, rot);
            if (v == null) return;
            vehicle = v;
            var router = GameServices.Instance.Input;
            v.Input = router;
            if (v.Simulation != null) v.Simulation.Drivetrain.Mode = SettingsStore.Current.transmission;
            router.VehicleSteeringLockDeg = v.Definition.steering.steeringWheelLockDegrees;
            Masar.World.Traffic.TrafficSystem.Player = v.GetComponent<Rigidbody>();
            cameraRig.SetTarget(v);
            ApplyAudio(SettingsStore.Current);
            if (_timeOfDay) _timeOfDay.Apply(_timeOfDay.Current, _timeOfDay.CurrentWeather, v);
            if (_hud) _hud.vehicle = v;
            if (_violations) _violations.SetCar(v);
            if (_yard) _yard.SetCar(v);
            if (_road) _road.SetCar(v);
            Masar.Vehicles.TurnSignals.Ensure(v);
            GetComponentsInScene(_renderers);
            Debug.Log($"[MASAR] Switched car: {entry.displayName} ({entry.id})");
        }

        private void Start()
        {
            var services = GameServices.Instance;
            var router = services.Input;
            var s = SettingsStore.Current;

            if (vehicle == null) vehicle = FindFirstObjectByType<VehicleController>();
            if (cameraRig == null) cameraRig = FindFirstObjectByType<CameraRig>();
            if (spawnPoint != null) vehicle.Teleport(spawnPoint.position, spawnPoint.rotation);

            vehicle.Input = router;
            vehicle.Simulation.Drivetrain.Mode = s.transmission;
            router.VehicleSteeringLockDeg = vehicle.Definition.steering.steeringWheelLockDegrees;
            Masar.World.Traffic.TrafficSystem.Player = vehicle.GetComponent<Rigidbody>();
            ApplyPopulation(s);
            _timeOfDay = gameObject.AddComponent<TimeOfDay>();
            ApplyTimeOfDay(s, true);
            ApplyAudio(s);
            var ffb = gameObject.AddComponent<WheelForceFeedback>();
            ffb.Vehicle = () => vehicle;
            ffb.Paused = () => _paused;

            cameraRig.Input = router;
            cameraRig.settings = s.cameras;
            cameraRig.EnsureSettings();
            cameraRig.SetTarget(vehicle);
            cameraRig.SetMode(s.cameraMode);
            cameraRig.FreeCameraChanged += free => router.FreeCameraCapture = free;
            router.FreeCameraCapture = cameraRig.mode == CameraMode.Free;
            cameraRig.ModeChanged += m =>
            {
                s.cameraMode = m;
                SettingsStore.Save();
                ApplyAudio(s);
                if (_hud) _hud.ShowCameraName(CameraName(m));
            };

            _canvas = UIKit.CreateCanvas("DriveUI", 50);
            _hud = DriveHud.Create(_canvas.transform, vehicle);
            // Traffic rules (M4-2): on maps with a lane graph
            var graph = LaneAutopilot.FindGraph();
            if (graph != null)
            {
                _violations = Masar.Game.Rules.ViolationMonitor.Attach(gameObject, vehicle, graph);
                _violations.Reported += e => { if (_hud) _hud.ShowViolation(e); };
                _hud.violations = _violations;
                ApplyTimeOfDay(s, false);   // sets the visibility the headlight rule needs
            }
            Masar.Vehicles.TurnSignals.Ensure(vehicle);
            RefreshTouchControls();
            SettingsStore.Changed += OnSettingsChanged;
            if (_school != null) StartSchool(_school);

            // Count visible renderers for the perf overlay (real Renderer.isVisible, sampled twice a second)
            GetComponentsInScene(_renderers);
            services.Perf.VisibleRendererCounter = CountVisible;

            _hud.ShowCameraName(CameraName(cameraRig.mode));

            if (!string.IsNullOrEmpty(mapAttribution))
            {
                var credit = UIKit.Label(_canvas.transform, mapAttribution, 18, new Color(1f, 1f, 1f, 0.55f), TextAnchor.LowerRight);
                UIKit.Anchor(credit.rectTransform, new Vector2(0.55f, 0f), new Vector2(0.995f, 0.03f), Vector2.zero, Vector2.zero);
                credit.raycastTarget = false;
            }
        }

        private void ApplyPopulation(MasarSettings s)
        {
            var args = System.Environment.GetCommandLineArgs();
            int ti = System.Array.IndexOf(args, "-masarTraffic");
            Masar.World.Traffic.TrafficSystem.Density = ti >= 0 && ti + 1 < args.Length && int.TryParse(args[ti + 1], out var td) ? td : s.trafficDensity;
            // The road test is driven in traffic, at least light
            if (_school != null && _school.Mode == Masar.Game.School.SchoolMode.RoadTest)
                Masar.World.Traffic.TrafficSystem.Density = Mathf.Max(1, Masar.World.Traffic.TrafficSystem.Density);
            int pi = System.Array.IndexOf(args, "-masarPedestrians");
            Masar.World.Traffic.PedestrianSystem.Density = pi >= 0 && pi + 1 < args.Length && int.TryParse(args[pi + 1], out var pd) ? pd : s.pedestrianDensity;
        }

        private void OnDestroy()
        {
            SettingsStore.Changed -= OnSettingsChanged;
            if (_violations) _violations.SaveLog(SceneManager.GetActiveScene().name);
            Masar.World.Traffic.TrafficSystem.Player = null;
            if (GameServices.Instance)
            {
                GameServices.Instance.Perf.VisibleRendererCounter = null;
                GameServices.Instance.Input.MenuOpen = false;
                GameServices.Instance.Input.FreeCameraCapture = false;
            }
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        private void OnSettingsChanged(MasarSettings s) { RefreshTouchControls(); ApplyPopulation(s); ApplyAudio(s); ApplyTimeOfDay(s, false); }

        /// <summary>
        /// Time of day and weather from the settings ("-masarTimeOfDay 0|1|2" and
        /// "-masarWeather 0|1|2|3" override them, for QA).
        /// </summary>
        private void ApplyTimeOfDay(MasarSettings s, bool force)
        {
            if (_timeOfDay == null) return;
            var want = (TimeOfDay.Mode)Mathf.Clamp(IntArg("-masarTimeOfDay", s.timeOfDay), 0, 2);
            var weather = (Weather)Mathf.Clamp(IntArg("-masarWeather", s.weather), 0, 3);
            if (_school != null && _school.IsTest) { want = TimeOfDay.Mode.Day; weather = Weather.Clear; }   // tests: by day, clear weather
            if (force || want != _timeOfDay.Current || weather != _timeOfDay.CurrentWeather) _timeOfDay.Apply(want, weather, vehicle);
            if (_violations) _violations.PoorVisibility = want == TimeOfDay.Mode.Night || weather == Weather.Dust || weather == Weather.Rain;
        }

        private static int IntArg(string name, int fallback)
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, name);
            return ai >= 0 && ai + 1 < args.Length && int.TryParse(args[ai + 1], out var v) ? v : fallback;
        }

        /// <summary>The car's synthesised sound and the rain: volume from the settings, muffled in the cockpit cameras.</summary>
        private void ApplyAudio(MasarSettings s)
        {
            if (vehicle == null) return;
            var a = VehicleAudio.Ensure(vehicle);
            a.Volume = s.soundVolume;
            var mode = cameraRig != null ? cameraRig.mode : s.cameraMode;
            a.Interior = mode == CameraMode.Cockpit || mode == CameraMode.Passenger;
            var fx = _timeOfDay != null ? _timeOfDay.Effects : null;
            if (fx != null) { fx.SoundVolume = s.soundVolume; fx.Interior = a.Interior; }
        }

        /// <summary>QA only: show the touch controls even without a touchscreen (UI capture on desktop).</summary>
        public void ForceTouchControls(bool on)
        {
            _forceTouch = on;
            RefreshTouchControls();
        }

        private bool _forceTouch;

        private void RefreshTouchControls()
        {
            bool want = (_forceTouch || (SettingsStore.Current.showTouchControls && Touchscreen.current != null)) && !_paused;
            if (want && _touch == null) _touch = TouchControls.Create(_canvas.transform);
            else if (!want && _touch != null) { Destroy(_touch.gameObject); _touch = null; }
            if (_hud) _hud.SetTouchLayout(_touch != null);
        }

        private void Update()
        {
            var router = GameServices.Instance.Input;
            if (router.Actions.Pause) SetPaused(!_paused);
            if (_holdTime && !_paused && Time.timeScale != 0f) { Time.timeScale = 0f; router.MenuOpen = true; }
            if (_bench != null && _bench.Running && _benchStatus != null)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(_bench.Seconds - _bench.Elapsed));
                _benchStatus.text = Loc.F("Benchmark drive · {0}:{1:00} left · {2} · pause to stop", left / 60, left % 60, _bench.Autopilot.State);
            }
        }

        // ------------------------------------------------------------------ driving school (M5-3 to M5-5)

        /// <summary>
        /// Starts a yard or road examiner for this drive. <paramref name="open"/> false leaves the
        /// briefing to the caller (QA runs set their switches first). Returns the examiner, or null if
        /// this map cannot host the request.
        /// </summary>
        public MonoBehaviour StartSchool(Masar.Game.School.SchoolRequest r, bool open = true)
        {
            _school = r;
            ApplyTimeOfDay(SettingsStore.Current, false);
            if (_hud) _hud.muteViolationBanner = true;
            ApplyPopulation(SettingsStore.Current);
            if (r.IsYard)
            {
                if (SceneManager.GetActiveScene().name != Masar.Game.School.YardLayout.SceneName) return null;
                _yard = Masar.Game.School.YardExam.Begin(this, vehicle, _canvas.transform, r);
                if (open) _yard.Open();
                return _yard;
            }
            var graph = LaneAutopilot.FindGraph();
            if (graph == null || _violations == null) return null;
            if (spawnPoint) vehicle.Teleport(spawnPoint.position, spawnPoint.rotation);
            if (cameraRig != null) cameraRig.Snap();
            _road = Masar.Game.School.RoadExam.Begin(this, vehicle, _canvas.transform, r, _violations, graph);
            if (open) _road.Open();
            return _road;
        }

        /// <summary>Freezes the drive while an examiner's card is up (the pause menu still works over it).</summary>
        public void HoldTime(bool on)
        {
            _holdTime = on;
            if (_paused) return;
            Time.timeScale = on ? 0f : 1f;
            GameServices.Instance.Input.MenuOpen = on;
        }

        /// <summary>Back to the main menu, which opens the driving-school hub again.</summary>
        public void LeaveSchoolDrive()
        {
            _holdTime = false;
            Masar.Game.School.SchoolSession.ReturnToSchool = true;
            SceneManager.LoadScene(menuScene);
        }

        // ------------------------------------------------------------------ benchmark drive

        /// <summary>Drives a fixed time from the map's start on the lane autopilot and measures it (M3-1).</summary>
        private void StartBenchmark()
        {
            SetPaused(false);
            if (spawnPoint) vehicle.Teleport(spawnPoint.position, spawnPoint.rotation);
            cameraRig.Snap();
            if (_bench == null) _bench = gameObject.AddComponent<DriveBenchmark>();
            _bench.Seconds = 180f;
            _bench.Finished -= OnBenchmarkFinished;
            _bench.Finished += OnBenchmarkFinished;
            if (!_bench.Begin(vehicle, SceneManager.GetActiveScene().name)) { ShowBenchmarkResult(); return; }
            if (_benchStatus == null)
            {
                _benchStatus = UIKit.Label(_canvas.transform, "", 24, UIKit.Warn, TextAnchor.UpperCenter, FontStyle.Bold);
                UIKit.Anchor(_benchStatus.rectTransform, new Vector2(0.2f, 0.9f), new Vector2(0.8f, 0.97f), Vector2.zero, Vector2.zero);
                _benchStatus.raycastTarget = false;
            }
            _benchStatus.gameObject.SetActive(true);
        }

        private void OnBenchmarkFinished(DriveBenchmark b)
        {
            if (_benchStatus) _benchStatus.gameObject.SetActive(false);
            ShowBenchmarkResult();
        }

        private void ShowBenchmarkResult()
        {
            if (_benchResult) Destroy(_benchResult);
            var (root, box) = UIKit.Modal(_canvas.transform, "BenchmarkResult", new Vector2(0.28f, 0.14f), new Vector2(0.72f, 0.86f));
            _benchResult = root.gameObject;
            var col = UIKit.Rect(box.transform, "Column");
            UIKit.Anchor(col, Vector2.zero, Vector2.one, new Vector2(36, 30), new Vector2(-36, -30));
            UIKit.VStack(col, 10, new RectOffset(0, 0, 0, 0), false);
            UIKit.Size(UIKit.Label(col, Loc.T("Benchmark drive"), 40, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 60);
            var d = DriveBenchmark.Parse(_bench != null ? _bench.Report : null);
            string V(string k) => d.TryGetValue(k, out var v) ? v : "–";
            string body = d.Count == 0
                ? (_bench != null ? _bench.Report : Loc.T("No result"))
                : Loc.F("Average {0} fps · median frame {1} ms\n1 % worst {2} ms · 0.1 % worst {3} ms · worst {4} ms\nFrames over 50 ms: {5} · over 33 ms: {6}\nMemory peak {7} MB · thermal peak {8}\n{9} km at {10} km/h average · collisions {11}\nGraphics {12} · {13} · completed: {14}",
                    V("avgFps"), V("frameMsMedian"), V("frameMs99"), V("frameMs999"), V("frameMsWorst"), V("framesOver50ms"), V("framesOver33ms"),
                    V("peakFootprintMB"), V("peakThermal"), V("distanceKm"), V("avgSpeedKmh"), V("collisions"), V("quality"), V("resolution"), V("completed").StartsWith("yes") ? Loc.T("yes") : Loc.T("no"));
            UIKit.Size(UIKit.Label(col, body, 26, UIKit.Text, TextAnchor.UpperLeft), 330);
            string where = _bench != null && !string.IsNullOrEmpty(_bench.ReportPath)
                ? Loc.F("Saved: Files app > MASAR > benchmarks > {0}", System.IO.Path.GetFileName(_bench.ReportPath))
                : "";
            UIKit.Size(UIKit.Label(col, where, 20, UIKit.TextDim, TextAnchor.UpperLeft), 60);
            UIKit.Size(UIKit.Button(col, Loc.T("OK"), () => { Destroy(_benchResult); _benchResult = null; }, 30, UIKit.Accent), 80);
        }

        /// <summary>The drive's violations, newest last, with what the Traffic Law sets for each.</summary>
        private void ShowViolations()
        {
            if (_benchResult) Destroy(_benchResult);
            var (root, box) = UIKit.Modal(_canvas.transform, "Violations", new Vector2(0.2f, 0.12f), new Vector2(0.8f, 0.88f));
            _benchResult = root.gameObject;
            var col = UIKit.Rect(box.transform, "Column");
            UIKit.Anchor(col, Vector2.zero, Vector2.one, new Vector2(36, 30), new Vector2(-36, -30));
            UIKit.VStack(col, 10, new RectOffset(0, 0, 0, 0), false);
            UIKit.Size(UIKit.Label(col, Loc.T("Traffic violations this drive"), 40, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 60);
            var ev = _violations.Events;
            string body = ev.Count == 0 ? Loc.T("None so far.") : "";
            for (int i = Mathf.Max(0, ev.Count - 9); i < ev.Count; i++)
            {
                var e = ev[i];
                int t = Mathf.FloorToInt(e.Time);
                body += $"{t / 60}:{t % 60:00}  {e.Rule.Title}: {e.Detail}{(e.FineMax > 0 ? " · " + e.FineText : "")}\n";
            }
            if (ev.Count > 9) body = Loc.F("(last 9 of {0})", ev.Count) + "\n" + body;
            UIKit.Size(UIKit.Label(col, body.TrimEnd(), 24, UIKit.Text, TextAnchor.UpperLeft), 380);
            UIKit.Size(UIKit.Label(col, Loc.T("Fines as set by the Saudi Traffic Law (Article 68 and its tables). The drive log is saved to Files > MASAR > drives when you leave the map."), 20, UIKit.TextDim, TextAnchor.UpperLeft), 60);
            UIKit.Size(UIKit.Button(col, Loc.T("OK"), () => { Destroy(_benchResult); _benchResult = null; }, 30, UIKit.Accent), 80);
        }

        // ------------------------------------------------------------------ pause menu

        public void SetPaused(bool paused)
        {
            bool stopBench = paused && _bench != null && _bench.Running;
            _paused = paused;
            Time.timeScale = paused || _holdTime ? 0f : 1f;
            AudioListener.pause = paused;
            GameServices.Instance.Input.MenuOpen = paused || _holdTime;
            if (_subPanel) { Destroy(_subPanel); _subPanel = null; }
            if (paused) BuildPauseMenu();
            else if (_pause) { Destroy(_pause); _pause = null; }
            RefreshTouchControls();
            if (stopBench) _bench.Stop(false);   // the result shows over the pause menu
        }

        private void BuildPauseMenu()
        {
            var bg = UIKit.Panel(_canvas.transform, "Pause", new Color(0, 0, 0, 0.62f));
            UIKit.Anchor(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            bg.gameObject.AddComponent<UIKit.ModalToken>();
            UIKit.FollowReadingDirection(bg.transform);
            _pause = bg.gameObject;

            var col = UIKit.Rect(bg.transform, "Column");
            UIKit.Anchor(col, new Vector2(0.36f, 0.16f), new Vector2(0.64f, 0.84f), Vector2.zero, Vector2.zero);
            UIKit.VStack(col, 16, new RectOffset(0, 0, 0, 0), false);
            var title = UIKit.Label(col, Loc.T("Paused"), 54, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Size(title, 90);
            UIKit.Size(UIKit.Button(col, Loc.T("Resume"), () => SetPaused(false), 30, UIKit.Accent), 84);
            bool test = _school != null && _school.IsTest;
            var current = CarCatalog.Instance != null ? CarCatalog.Instance.FindOrDefault(SettingsStore.Current.selectedCar) : null;
            if (!test)   // tests are taken in the school car
                UIKit.Size(UIKit.Button(col, Loc.T("Change car") + (current != null ? $" ({current.displayName})" : ""), OpenCars, 28), 76);
            UIKit.Size(UIKit.Button(col, Loc.F("Settings (camera: {0})", CameraName(cameraRig.mode)), OpenSettings, 28), 76);
            UIKit.Size(UIKit.Button(col, Loc.T("Input devices & wheel test"), OpenDevices, 28), 76);
            DiagnosticsButton.Create(col, "pause-menu", 76f);
            if (_school == null && Masar.Game.LaneAutopilot.FindGraph() != null)
                UIKit.Size(UIKit.Button(col, Loc.T("Benchmark drive (3 min, drives itself)"), StartBenchmark, 28), 76);
            if (_violations)
                UIKit.Size(UIKit.Button(col, Loc.F("Traffic violations this drive: {0}", _violations.Events.Count), ShowViolations, 28), 76);
            if (_yard != null && !test)
                UIKit.Size(UIKit.Button(col, Loc.T("Restart this exercise"), () => { SetPaused(false); _yard.RestartExercise(); }, 28), 76);
            else if (!test)
                UIKit.Size(UIKit.Button(col, Loc.T("Reset vehicle to start"), () =>
                {
                    if (spawnPoint) vehicle.Teleport(spawnPoint.position, spawnPoint.rotation); else vehicle.ResetUpright();
                    cameraRig.Snap();
                    SetPaused(false);
                }, 28), 76);
            if (_school != null)
                UIKit.Size(UIKit.Button(col, test ? Loc.T("Leave the test (not recorded)") : Loc.T("End practice"), LeaveSchoolDrive, 28), 76);
            else
                UIKit.Size(UIKit.Button(col, Loc.T("Main menu"), () => SceneManager.LoadScene(menuScene), 28), 76);

            var help = UIKit.Label(bg.transform,
                Loc.T("Keyboard: W/S throttle-brake · A/D steer · Space handbrake · E/Q gear lever (auto) or shift (manual) · M auto/manual · C/V camera · L lights · Z/X indicators · H hazards · Backspace reset · I ignition · F3 overlay · Esc pause · Free camera: WASD/arrows + PgUp/PgDn, hold right mouse to look\nGamepad: RT/LT throttle-brake · left stick steer · A handbrake · RB/LB gear · Y camera · X lights · D-pad left/right indicators · B hazards · View reset · Menu pause · right stick look"),
                20, UIKit.TextDim, TextAnchor.LowerCenter);
            UIKit.Anchor(help.rectTransform, new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.14f), Vector2.zero, Vector2.zero);
        }

        public void OpenSettings()
        {
            if (_subPanel) Destroy(_subPanel);
            if (_pause) _pause.SetActive(false);   // one menu on screen at a time
            _subPanel = SettingsPanel.Create(_canvas.transform, cameraRig, CloseSubPanel,
                t => vehicle.Simulation.Drivetrain.Mode = t).gameObject;
        }

        private void OpenCars()
        {
            if (_subPanel) Destroy(_subPanel);
            if (_pause) _pause.SetActive(false);
            _subPanel = CarSelectPanel.Create(_canvas.transform, e =>
            {
                SwitchCar(e);
                SetPaused(false);
            }, CloseSubPanel).gameObject;
        }

        private void OpenDevices()
        {
            if (_subPanel) Destroy(_subPanel);
            if (_pause) _pause.SetActive(false);
            _subPanel = DevicePanel.Create(_canvas.transform, CloseSubPanel).gameObject;
        }

        private void CloseSubPanel()
        {
            if (_subPanel) Destroy(_subPanel);
            _subPanel = null;
            if (_pause) _pause.SetActive(true);
        }

        // ------------------------------------------------------------------ helpers

        public static string CameraName(CameraMode m)
        {
            switch (m)
            {
                case CameraMode.Cockpit: return Loc.T("Cockpit");
                case CameraMode.Hood: return Loc.T("Hood");
                case CameraMode.Chase: return Loc.T("Chase");
                case CameraMode.Cinematic: return Loc.T("Cinematic");
                case CameraMode.Free: return Loc.T("Free camera");
                case CameraMode.Passenger: return Loc.T("Passenger seat");
                default: return m.ToString();
            }
        }

        private static void GetComponentsInScene(List<Renderer> list)
        {
            list.Clear();
            list.AddRange(FindObjectsByType<Renderer>(FindObjectsSortMode.None));
        }

        private int CountVisible()
        {
            int n = 0;
            for (int i = 0; i < _renderers.Count; i++)
                if (_renderers[i] != null && _renderers[i].isVisible) n++;
            return n;
        }
    }
}
