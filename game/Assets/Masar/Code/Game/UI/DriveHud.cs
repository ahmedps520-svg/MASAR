using Masar.Core;
using Masar.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>Minimal driving HUD (bottom right). It stays out of the driver's view.</summary>
    public sealed class DriveHud : MonoBehaviour
    {
        public VehicleController vehicle;
        private RectTransform _card;
        private Text _speed, _gear, _info;
        private Image _rpmFill;
        private Text _camera;
        /// <summary>Traffic violations on city maps (M4-2): the speed-limit sign and the violation banner.</summary>
        public Masar.Game.Rules.ViolationMonitor violations;
        /// <summary>A driving-school examiner is marking this drive: its own notices replace the violation banner.</summary>
        public bool muteViolationBanner;
        private RectTransform _limitSign;
        private Text _limit;
        private Image _banner;
        private Text _bannerText;
        private float _bannerUntil;
        private float _cameraMsgUntil;
        private Text _indL, _indR;
        private TurnSignals _signals;
        private VehicleController _signalsFor;
        private static readonly Color IndicatorGreen = new Color(0.2f, 0.95f, 0.35f, 1f);
        private static readonly Color IndicatorDim = new Color(1f, 1f, 1f, 0.12f);

        public static DriveHud Create(Transform parent, VehicleController v)
        {
            var root = UIKit.Rect(parent, "HUD");
            UIKit.Anchor(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var hud = root.gameObject.AddComponent<DriveHud>();
            hud.vehicle = v;

            var card = UIKit.Panel(root, "Cluster", new Color(0, 0, 0, 0.42f));
            hud._card = card.rectTransform;
            hud.SetTouchLayout(false);

            hud._speed = UIKit.Label(card.transform, "0", 92, UIKit.Text, TextAnchor.MiddleRight, FontStyle.Bold);
            UIKit.Anchor(hud._speed.rectTransform, new Vector2(0, 0.35f), new Vector2(0.72f, 1f), Vector2.zero, new Vector2(0, -6));
            var unit = UIKit.Label(card.transform, Loc.T("km/h"), 24, UIKit.TextDim, TextAnchor.UpperLeft);
            UIKit.Anchor(unit.rectTransform, new Vector2(0.74f, 0.55f), new Vector2(1f, 0.8f), Vector2.zero, Vector2.zero);
            hud._gear = UIKit.Label(card.transform, "P", 64, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Anchor(hud._gear.rectTransform, new Vector2(0.74f, 0.32f), new Vector2(1f, 0.62f), Vector2.zero, Vector2.zero);

            var rpmBg = UIKit.Panel(card.transform, "RpmBg", new Color(1, 1, 1, 0.12f));
            UIKit.Anchor(rpmBg.rectTransform, new Vector2(0.06f, 0.24f), new Vector2(0.94f, 0.30f), Vector2.zero, Vector2.zero);
            hud._rpmFill = UIKit.Panel(rpmBg.transform, "RpmFill", UIKit.Accent);
            UIKit.Anchor(hud._rpmFill.rectTransform, Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero);

            // Turn indicator arrows (M5-1), top corners of the cluster
            hud._indL = UIKit.Label(card.transform, "←", 40, IndicatorDim, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(hud._indL.rectTransform, new Vector2(0.03f, 0.74f), new Vector2(0.25f, 0.99f), Vector2.zero, Vector2.zero);
            hud._indR = UIKit.Label(card.transform, "→", 40, IndicatorDim, TextAnchor.UpperRight, FontStyle.Bold);
            UIKit.Anchor(hud._indR.rectTransform, new Vector2(0.75f, 0.74f), new Vector2(0.97f, 0.99f), Vector2.zero, Vector2.zero);

            hud._info = UIKit.Label(card.transform, "", 20, UIKit.TextDim, TextAnchor.MiddleLeft);
            UIKit.Anchor(hud._info.rectTransform, new Vector2(0.06f, 0.02f), new Vector2(0.98f, 0.22f), Vector2.zero, Vector2.zero);

            hud._camera = UIKit.Label(root, "", 30, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold);
            UIKit.Anchor(hud._camera.rectTransform, new Vector2(0.3f, 0.86f), new Vector2(0.7f, 0.95f), Vector2.zero, Vector2.zero);

            // Speed-limit sign (red ring, white face), left of the cluster
            var ring = UIKit.Panel(card.transform, "LimitSign", UIKit.BrandRed);
            hud._limitSign = ring.rectTransform;
            UIKit.Place(hud._limitSign, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-12, 0), new Vector2(92, 92));
            var face = UIKit.Panel(ring.transform, "Face", Color.white);
            UIKit.Anchor(face.rectTransform, Vector2.zero, Vector2.one, new Vector2(9, 9), new Vector2(-9, -9));
            hud._limit = UIKit.Label(face.transform, "", 40, UIKit.TextOnLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Anchor(hud._limit.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hud._limitSign.gameObject.SetActive(false);

            // Violation banner, top centre
            hud._banner = UIKit.Panel(root, "ViolationBanner", new Color(0.55f, 0.06f, 0.06f, 0.88f));
            UIKit.Anchor(hud._banner.rectTransform, new Vector2(0.22f, 0.74f), new Vector2(0.78f, 0.84f), Vector2.zero, Vector2.zero);
            hud._bannerText = UIKit.Label(hud._banner.transform, "", 26, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Anchor(hud._bannerText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16, 6), new Vector2(-16, -6));
            hud._banner.raycastTarget = false; hud._bannerText.raycastTarget = false;
            hud._banner.gameObject.SetActive(false);
            return hud;
        }

        /// <summary>Shows a violation for a few seconds (when Settings > World > Traffic violations is on).</summary>
        public void ShowViolation(Masar.Game.Rules.ViolationEvent e)
        {
            if (!SettingsStore.Current.showViolations || _banner == null || muteViolationBanner) return;
            string fine = e.FineText;
            _bannerText.text = $"{e.Rule.Title}\n<size=20>{e.Detail}{(fine.Length > 0 ? " · " + fine : "")} · {e.Rule.Source}</size>";
            _banner.gameObject.SetActive(true);
            _bannerUntil = Time.unscaledTime + 5f;
        }

        /// <summary>Bottom-right normally. Top-center when the touch controls own the bottom of the screen.</summary>
        public void SetTouchLayout(bool touch)
        {
            if (_card == null) return;
            if (touch) UIKit.Place(_card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(360, 190));
            else UIKit.Place(_card, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-28, 28), new Vector2(360, 190));
        }

        /// <summary>The input device's name in the UI language (HUD, controllers screen).</summary>
        internal static string InputName(Masar.Core.InputDeviceKind k)
        {
            switch (k)
            {
                case Masar.Core.InputDeviceKind.Keyboard: return Loc.T("Keyboard");
                case Masar.Core.InputDeviceKind.Gamepad: return Loc.T("Gamepad");
                case Masar.Core.InputDeviceKind.Wheel: return Loc.T("Wheel");
                case Masar.Core.InputDeviceKind.Touch: return Loc.T("Touch");
                case Masar.Core.InputDeviceKind.Bridge: return Loc.T("Wheel bridge");
                default: return k.ToString();
            }
        }

        public void ShowCameraName(string name)
        {
            _camera.text = name;
            _cameraMsgUntil = Time.unscaledTime + 1.6f;
        }

        private void Update()
        {
            bool show = UIKit.ModalCount == 0;
            if (_card != null && _card.gameObject.activeSelf != show) _card.gameObject.SetActive(show);
            if (_banner != null && _banner.gameObject.activeSelf && (Time.unscaledTime > _bannerUntil || !show)) _banner.gameObject.SetActive(false);
            if (_limitSign != null)
            {
                int lim = violations != null ? violations.LimitKmh : 0;
                bool on = lim > 0 && SettingsStore.Current.showViolations;
                if (_limitSign.gameObject.activeSelf != on) _limitSign.gameObject.SetActive(on);
                if (on) _limit.text = lim.ToString();
            }
            if (vehicle == null || vehicle.Simulation == null || !show) return;
            if (_signalsFor != vehicle) { _signalsFor = vehicle; _signals = TurnSignals.Ensure(vehicle); }
            bool lit = _signals != null && _signals.LampLit;
            _indL.color = lit && (_signals.Direction < 0 || _signals.Hazards) ? IndicatorGreen : IndicatorDim;
            _indR.color = lit && (_signals.Direction > 0 || _signals.Hazards) ? IndicatorGreen : IndicatorDim;
            var t = vehicle.Telemetry;
            _speed.text = Mathf.RoundToInt(Mathf.Abs(t.ForwardSpeedMs) * 3.6f).ToString();

            string gear;
            if (t.TransmissionMode == TransmissionKind.Automatic)
            {
                switch (t.Selector)
                {
                    case GearSelector.Park: gear = "P"; break;
                    case GearSelector.Reverse: gear = "R"; break;
                    case GearSelector.Neutral: gear = "N"; break;
                    default: gear = "D" + Mathf.Max(1, t.Gear); break;
                }
            }
            else gear = t.Gear < 0 ? "R" : t.Gear == 0 ? "N" : t.Gear.ToString();
            _gear.text = gear;

            var def = vehicle.Definition;
            float frac = def != null ? Mathf.Clamp01(t.EngineRpm / def.engine.revLimiterRpm) : 0f;
            _rpmFill.rectTransform.anchorMax = new Vector2(frac, 1f);
            _rpmFill.color = def != null && t.EngineRpm > def.engine.redlineRpm ? new Color(0.9f, 0.2f, 0.15f) : UIKit.Accent;

            var router = GameServices.Instance ? GameServices.Instance.Input : null;
            string src = router != null ? InputName(router.ActiveKind) : "-";
            _info.text = (t.TransmissionMode == TransmissionKind.Automatic ? Loc.T("AUTO") : Loc.T("MANUAL")) + "  " + Loc.F("{0} rpm", t.EngineRpm.ToString("F0")) +
                         (t.AbsActive ? "  ABS" : "") + (t.EngineRunning ? "" : "  " + Loc.T("STALLED (I)")) + "  ·  " + src;

            if (_camera.text.Length > 0 && Time.unscaledTime > _cameraMsgUntil) _camera.text = "";
        }
    }
}
