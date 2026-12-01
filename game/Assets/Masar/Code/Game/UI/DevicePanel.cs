using System.Text;
using Masar.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// Live list of every input device the engine sees, with raw axis and button values.
    /// This is the Phase 0 wheel test: it shows what the OS actually exposes, so the
    /// G923 pedal and button mapping can be confirmed with the hardware connected.
    /// </summary>
    public sealed class DevicePanel : MonoBehaviour
    {
        private Text _text;
        private readonly StringBuilder _sb = new StringBuilder(2048);
        private float _next;

        public static DevicePanel Create(Transform parent, System.Action onClose)
        {
            var (root, bg) = UIKit.Modal(parent, "DevicePanel", new Vector2(0.08f, 0.06f), new Vector2(0.92f, 0.94f));
            var panel = root.gameObject.AddComponent<DevicePanel>();

            var title = UIKit.Label(bg.transform, Loc.T("Input devices & wheel test"), 38, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -80), new Vector2(-36, -24));

            panel._text = UIKit.Label(bg.transform, "", 22, UIKit.Text, TextAnchor.UpperLeft);
            panel._text.supportRichText = true;
            UIKit.Anchor(panel._text.rectTransform, Vector2.zero, Vector2.one, new Vector2(36, 110), new Vector2(-36, -96));

            var close = UIKit.Button(bg.transform, Loc.T("Close"), onClose, 28, UIKit.Accent);
            UIKit.Place((RectTransform)close.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-36, 28), new Vector2(240, 70));
            return panel;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.1f;
            var router = GameServices.Instance != null ? GameServices.Instance.Input : null;

            _sb.Clear();
            _sb.Append(Loc.F("Active driving input: {0}", router != null ? DriveHud.InputName(router.ActiveKind) : "?")).Append("\n\n");

            // ---- wheel bridge (how the G923 reaches the iPad: wheel -> Windows PC -> Wi-Fi -> iPad)
            _sb.Append(Loc.T("<b>Wheel bridge</b>  (G923 plugged into a Windows PC on the same Wi-Fi, running MasarWheelBridge.exe)")).Append('\n');
            if (!NetworkWheel.Running)
                _sb.Append("  ").Append(Loc.T("Receiver not running")).Append(NetworkWheel.Error != null ? ": " + NetworkWheel.Error : "").Append('\n');
            else
            {
                _sb.Append("  ").Append(Loc.F("Type this address into the bridge:  <b>{0}</b>   (port {1})",
                    string.IsNullOrEmpty(NetworkWheel.LocalAddress) ? Loc.T("(no Wi-Fi address)") : NetworkWheel.LocalAddress, NetworkWheel.Port)).Append('\n');
                if (NetworkWheel.TryGetState(out var w, out float age) && age < 0.5f)
                {
                    _sb.Append("  ").Append(Loc.F("<color=#3DDC97>Connected</color> to {0}{1}   {2} Hz,  round trip {3},  lost {4}",
                        NetworkWheel.BridgeAddress, w.Simulated ? "  " + Loc.T("(SIMULATED wheel)") : "", NetworkWheel.PacketRate.ToString("F0"),
                        float.IsNaN(NetworkWheel.RoundTripMs) ? "-" : NetworkWheel.RoundTripMs.ToString("F0") + " ms", NetworkWheel.LostPackets)).Append('\n');
                    _sb.Append("  ").Append(Loc.F("rim {0}° of ±{1}°   throttle {2}   brake {3}   clutch {4}   buttons {5}   force feedback {6}",
                        w.WheelDeg.ToString("+0.0;-0.0"), (w.WheelRangeDeg * 0.5f).ToString("F0"), w.Throttle.ToString("F2"), w.Brake.ToString("F2"),
                        w.HasClutch ? w.Clutch.ToString("F2") : "-", w.Buttons.ToString("X8"), w.HasFfb ? Loc.T("yes") : Loc.T("no"))).Append('\n');
                }
                else if (!float.IsInfinity(age))
                    _sb.Append("  ").Append(Loc.F("<color=#FFB833>Lost</color>: last packet {0} s ago", age.ToString("F1"))).Append('\n');
                else
                    _sb.Append("  ").Append(Loc.T("Waiting for the bridge... If it is running and nothing arrives, check Settings > Privacy > Local Network > MASAR.")).Append('\n');
            }
            _sb.Append("  ").Append(Loc.T("G923 buttons: paddles = gears, Cross = camera, Square = handbrake, Circle = lights, Options = pause, D-pad up = overlay, down = auto/manual")).Append("\n\n");

            var devices = InputSystem.devices;
            if (devices.Count == 0) _sb.Append(Loc.T("No input devices reported by the engine.")).Append('\n');
            foreach (var d in devices)
            {
                _sb.Append("- ").Append(d.displayName).Append("  [").Append(d.layout).Append("]  ")
                   .Append(d.description.interfaceName).Append(' ').Append(d.description.manufacturer).Append('\n');
                if (d is Joystick)
                {
                    int shown = 0;
                    foreach (var c in d.allControls)
                    {
                        if (c.synthetic) continue;
                        string rel = c.path.Length > d.path.Length ? c.path.Substring(d.path.Length + 1) : c.path;
                        // ButtonControl derives from AxisControl, so check buttons first.
                        if (c is ButtonControl b)
                        {
                            if (b.isPressed) _sb.Append("    ").Append(rel).Append(' ').Append(Loc.T("PRESSED")).Append('\n');
                        }
                        else if (c is AxisControl a)
                        {
                            _sb.Append("    ").Append(rel).Append(" = ").Append(a.ReadValue().ToString("+0.000;-0.000")).Append('\n');
                            shown++;
                        }
                        if (shown > 24) break;
                    }
                }
            }

            _sb.Append('\n').Append(Loc.T("Force feedback: through the wheel bridge only (aligning torque, parking-speed scrub, soft lock at the car's steering lock). Strength: bridge --gain.")).Append('\n');
#if UNITY_IOS && !UNITY_EDITOR
            _sb.Append(Loc.T("iPadOS: a wheel plugged straight into the iPad is not visible to apps (no public racing-wheel API on iPadOS). Use the wheel bridge above.")).Append('\n');
#else
            _sb.Append(Loc.T("Desktop: wheels appear as Joystick devices. Turn the wheel and press each pedal to see which axis moves, then record it in WheelMapping.")).Append('\n');
#endif
            _text.text = _sb.ToString();
        }
    }
}
