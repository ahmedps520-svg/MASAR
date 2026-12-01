using System;
using Masar.Cameras;
using Masar.Diagnostics;
using Masar.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// Settings, used both from the main menu and from the pause menu. Each control
    /// changes a real engine parameter. Camera settings appear only when a camera rig is passed.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        /// <param name="onLanguage">Given in the main menu only: the language row is shown, and this rebuilds the menus after a change.</param>
        public static SettingsPanel Create(Transform parent, CameraRig rig, Action onClose, Action<TransmissionKind> onTransmission = null, Action onLanguage = null)
        {
            var (root, bg) = UIKit.Modal(parent, "SettingsPanel", new Vector2(0.24f, 0.05f), new Vector2(0.76f, 0.95f));
            var panel = root.gameObject.AddComponent<SettingsPanel>();

            var title = UIKit.Label(bg.transform, Loc.T("Settings"), 40, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -84), new Vector2(-36, -20));

            UIKit.ScrollColumn(bg.transform, "Scroll", out var content);
            var scrollRt = (RectTransform)content.parent.parent;
            UIKit.Anchor(scrollRt, Vector2.zero, Vector2.one, new Vector2(36, 110), new Vector2(-36, -96));
            UIKit.VStack(content, 18, new RectOffset(0, 12, 0, 24));

            var s = SettingsStore.Current;

            // ---- language (main menu only: the menus are rebuilt in the new language)
            if (onLanguage != null)
            {
                Section(content, Loc.T("Language"));
                UIKit.Segmented(content, Loc.T("Menus, driving HUD, examiner and theory course"), new[] { "English", "العربية" },
                    () => Loc.Arabic ? 1 : 0,
                    i =>
                    {
                        var want = i == 1 ? Language.Arabic : Language.English;
                        if (want == Loc.Current) return;
                        Loc.Set(want);
                        onLanguage();
                    });
            }

            // ---- graphics
            Section(content, Loc.T("Graphics"));
            UIKit.Segmented(content, Loc.T("Quality tier (changes render scale, shadows, SSAO, HDR, anti-aliasing)"),
                Array.ConvertAll(GraphicsQuality.Names, QualityName),
                () => QualitySettings.GetQualityLevel(),
                i => { s.qualityLevel = i; GraphicsQuality.Apply(s); SettingsStore.Save(); });
            int[] caps = { 30, 60, 120 };
            UIKit.Segmented(content, Loc.T("Frame-rate cap"), new[] { "30", "60", "120" },
                () => Array.IndexOf(caps, s.targetFrameRate),
                i => { s.targetFrameRate = caps[i]; GraphicsQuality.Apply(s); SettingsStore.Save(); });

            // ---- driving
            Section(content, Loc.T("Driving"));
            UIKit.Segmented(content, Loc.T("Transmission"), new[] { Loc.T("Automatic"), Loc.T("Manual (sequential)") },
                () => (int)s.transmission,
                i => { s.transmission = (TransmissionKind)i; SettingsStore.Save(); onTransmission?.Invoke(s.transmission); });
            UIKit.Segmented(content, Loc.T("On-screen touch controls"), new[] { Loc.T("Show"), Loc.T("Hide") },
                () => s.showTouchControls ? 0 : 1,
                i => { s.showTouchControls = i == 0; SettingsStore.Save(); });

            // ---- driving school (M5-5)
            Section(content, Loc.T("Driving school"));
            UIKit.Segmented(content, Loc.T("Cars that need the licence (the supercars)"), new[] { Loc.T("Locked until licensed"), Loc.T("All unlocked (testing)") },
                () => s.unlockAllCars ? 1 : 0,
                i => { s.unlockAllCars = i == 1; SettingsStore.Save(); });
            Text resetLabel = null;
            bool armed = false;
            var reset = UIKit.Button(content, Loc.T("Reset driving-school progress"), () =>
            {
                if (!armed) { armed = true; if (resetLabel) resetLabel.text = Loc.T("Tap again to erase all tests passed and the licence"); return; }
                Masar.Game.School.SchoolProgress.Reset();
                armed = false;
                if (resetLabel) resetLabel.text = Loc.T("Progress reset");
            }, 24);
            resetLabel = UIKit.ButtonLabel(reset);
            UIKit.Size(reset, 64);

            // ---- sound
            Section(content, Loc.T("Sound"));
            UIKit.SliderRow(content, Loc.T("Sound volume (engine, tyres, wind, rain)"), 0f, 1f, s.soundVolume, v => (v * 100f).ToString("F0") + "%",
                v => { s.soundVolume = v; SettingsStore.Save(); });

            // ---- world
            Section(content, Loc.T("World"));
            UIKit.Segmented(content, Loc.T("Time of day"), new[] { Loc.T("Day"), Loc.T("Sunset"), Loc.T("Night") },
                () => s.timeOfDay,
                i => { s.timeOfDay = i; SettingsStore.Save(); });
            UIKit.Segmented(content, Loc.T("Weather"), new[] { Loc.T("Clear"), Loc.T("Haze"), Loc.T("Dust"), Loc.T("Rain") },
                () => s.weather,
                i => { s.weather = i; SettingsStore.Save(); });

            // ---- city (generated maps)
            Section(content, Loc.T("City"));
            UIKit.Segmented(content, Loc.T("AI traffic"), new[] { Loc.T("Off"), Loc.T("Light"), Loc.T("Normal"), Loc.T("Heavy") },
                () => s.trafficDensity,
                i => { s.trafficDensity = i; SettingsStore.Save(); });
            UIKit.Segmented(content, Loc.T("Pedestrians"), new[] { Loc.T("Off"), Loc.T("Few"), Loc.T("Normal"), Loc.T("Busy") },
                () => s.pedestrianDensity,
                i => { s.pedestrianDensity = i; SettingsStore.Save(); });
            UIKit.Segmented(content, Loc.T("Speed limits and traffic violations"), new[] { Loc.T("Show"), Loc.T("Hide") },
                () => s.showViolations ? 0 : 1,
                i => { s.showViolations = i == 0; SettingsStore.Save(); });

            // ---- camera (in-game only)
            if (rig != null)
            {
                Section(content, Loc.F("Camera: {0}", DriveSession.CameraName(rig.mode)));
                var cs = rig.Current;
                UIKit.SliderRow(content, Loc.T("Field of view"), 35f, 95f, cs.fieldOfView, v => v.ToString("F0") + "°", v => { cs.fieldOfView = v; SaveCameras(rig); });
                if (rig.mode == CameraMode.Chase)
                {
                    UIKit.SliderRow(content, Loc.T("Follow distance"), 3f, 12f, cs.followDistance, v => Loc.F("{0} m", v.ToString("F1")), v => { cs.followDistance = v; SaveCameras(rig); });
                    UIKit.SliderRow(content, Loc.T("Height"), 0.8f, 4f, cs.height, v => Loc.F("{0} m", v.ToString("F2")), v => { cs.height = v; SaveCameras(rig); });
                }
                if (rig.mode == CameraMode.Cockpit || rig.mode == CameraMode.Passenger || rig.mode == CameraMode.Hood)
                {
                    UIKit.SliderRow(content, Loc.T("Seat position: forward/back"), -0.25f, 0.25f, cs.offset.z, v => Loc.F("{0} m", v.ToString("+0.00;-0.00")), v => { cs.offset.z = v; SaveCameras(rig); });
                    UIKit.SliderRow(content, Loc.T("Seat position: height"), -0.15f, 0.15f, cs.offset.y, v => Loc.F("{0} m", v.ToString("+0.00;-0.00")), v => { cs.offset.y = v; SaveCameras(rig); });
                    UIKit.SliderRow(content, Loc.T("View tilt"), -15f, 15f, cs.pitch, v => v.ToString("+0;-0") + "°", v => { cs.pitch = v; SaveCameras(rig); });
                }
                if (rig.mode == CameraMode.Cockpit || rig.mode == CameraMode.Passenger)
                    UIKit.SliderRow(content, Loc.T("Head motion (G-forces)"), 0f, 1f, cs.headMotion, v => (v * 100f).ToString("F0") + "%", v => { cs.headMotion = v; SaveCameras(rig); });
                UIKit.SliderRow(content, Loc.T("Smoothing"), 0f, 1f, cs.smoothing, v => (v * 100f).ToString("F0") + "%", v => { cs.smoothing = v; SaveCameras(rig); });
                UIKit.SliderRow(content, Loc.T("Camera shake"), 0f, 1f, cs.shake, v => (v * 100f).ToString("F0") + "%", v => { cs.shake = v; SaveCameras(rig); });
                UIKit.SliderRow(content, Loc.T("Look sensitivity"), 0.2f, 3f, cs.lookSensitivity, v => v.ToString("F1") + "×", v => { cs.lookSensitivity = v; SaveCameras(rig); });
                UIKit.Size(UIKit.Button(content, Loc.T("Reset all cameras to defaults"), () =>
                {
                    SettingsStore.ResetCameras();
                    rig.settings = SettingsStore.Current.cameras;
                    onClose?.Invoke();
                }, 24), 64);
            }

            // ---- diagnostics
            Section(content, Loc.T("Diagnostics"));
            UIKit.Segmented(content, Loc.T("Performance overlay (F3)"), new[] { Loc.T("On"), Loc.T("Off") },
                () => s.showPerfOverlay ? 0 : 1,
                i =>
                {
                    s.showPerfOverlay = i == 0;
                    if (GameServices.Instance) GameServices.Instance.Overlay.Visible = s.showPerfOverlay;
                    SettingsStore.Save();
                });
            var perf = PerformanceMonitor.Instance;
            Text recLabel = null;
            var rec = UIKit.Button(content, perf != null && perf.Recording ? Loc.T("Stop CSV recording") : Loc.T("Start CSV performance recording"), () =>
            {
                if (perf == null) return;
                if (perf.Recording) perf.StopRecording(); else perf.StartRecording();
                if (recLabel) recLabel.text = perf.Recording ? Loc.T("Stop CSV recording") : Loc.T("Start CSV performance recording");
            }, 24);
            recLabel = UIKit.ButtonLabel(rec);
            UIKit.Size(rec, 64);
            var hint = UIKit.Label(content, Loc.T("CSV files are written to the app's Documents folder (visible in the Files app on iPad)."), 20, UIKit.TextDim);
            UIKit.Size(hint, 54);

            var close = UIKit.Button(bg.transform, Loc.T("Close"), onClose, 28, UIKit.Accent);
            UIKit.Place((RectTransform)close.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-36, 24), new Vector2(240, 70));
            return panel;
        }

        private static void Section(Transform parent, string text)
        {
            var t = UIKit.Label(parent, text.ToUpperInvariant(), 26, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold);
            UIKit.Size(t, 52);
        }

        private static string QualityName(string n)
        {
            switch (n)
            {
                case "Low": return Loc.T("Low");
                case "Medium": return Loc.T("Medium");
                case "High": return Loc.T("High");
                case "Ultra": return Loc.T("Ultra");
                case "Max": return Loc.T("Max");
                default: return n;
            }
        }

        private static void SaveCameras(CameraRig rig)
        {
            SettingsStore.Current.cameras = rig.settings;
            SettingsStore.Save();
        }
    }
}
