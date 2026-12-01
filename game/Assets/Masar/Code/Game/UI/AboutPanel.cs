using System;
using UnityEngine;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>"About this alpha": an honest list of what works and what isn't real yet, plus diagnostics.</summary>
    public sealed class AboutPanel : MonoBehaviour
    {
        public static AboutPanel Create(Transform parent, Action onClose)
        {
            var (root, box) = UIKit.Modal(parent, "AboutPanel", new Vector2(0.2f, 0.07f), new Vector2(0.8f, 0.93f));
            var panel = root.gameObject.AddComponent<AboutPanel>();

            var title = UIKit.Label(box.transform, Loc.T("About this alpha"), 40, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -88), new Vector2(-40, -24));

            UIKit.ScrollColumn(box.transform, "Scroll", out var content);
            var scrollRt = (RectTransform)content.parent.parent;
            UIKit.Anchor(scrollRt, Vector2.zero, Vector2.one, new Vector2(40, 116), new Vector2(-40, -100));
            UIKit.VStack(content, 14, new RectOffset(0, 12, 0, 16));

            Section(content, Loc.T("What this build is"));
            Body(content, Loc.T("A Month 5 alpha. Tahlia Street and Al Rawdah (4.4 × 2.6 km) built from real OpenStreetMap roads at real scale, with flyovers, ramps and tunnels where the map has them. AI traffic obeys the signals, gives way, makes U-turns and changes lanes; pedestrians walk the sidewalks and cross at the lights. Day, sunset or night; clear, haze, dust or rain. Traffic violations from the Saudi Traffic Law. A driving school: theory course and test, training yard, road test and a MASAR training licence. Synthesised engine, tyre, wind and rain sound. English and Arabic. Selectable cars, six cameras, live performance metrics and a self-driving benchmark (pause menu)."));
            Section(content, Loc.T("Not real yet"));
            Body(content, Loc.T("Only some buildings are surveyed in OpenStreetMap; the rest are generated to fill the plots. Bridge heights and ramp slopes use standard engineering values, not survey data. The car sounds are synthesised, not recordings of the real cars. No damage yet. The driving-test formats are MASAR's own, as the official ones are not published. The performance overlay and the saved logs stay in English. Imported cars are for private testing only."));
            Section(content, "Logitech G923");
            Body(content, Loc.T("On the iPad through the wheel bridge (Windows PC on the same Wi-Fi), with force feedback."));
            Section(content, Loc.T("Credits"));
            Body(content, Loc.T("Map data © OpenStreetMap contributors (ODbL). Textures and sky: Poly Haven and ambientCG (CC0). Characters: Mixamo. Arabic font: Noto Sans Arabic, © The Noto Project Authors, SIL Open Font License 1.1 (the licence text is included in the app)."));
            var ofl = Resources.Load<TextAsset>("MasarFonts/NotoSansArabic-OFL");
            if (ofl != null)
            {
                UIKit.Size(UIKit.Button(content, Loc.T("Arabic font licence (SIL OFL 1.1)"), () =>
                {
                    GameObject card = null;
                    card = ExamHud.Card(parent, "Noto Sans Arabic", ofl.text, (Loc.T("Close"), () => Destroy(card)));
                }, 24), 64);
            }
            Section(content, Loc.T("Diagnostics"));
            DiagnosticsButton.Create(content, "about", 72f);

            var close = UIKit.Button(box.transform, Loc.T("Close"), onClose, 28, UIKit.Accent);
            UIKit.Place((RectTransform)close.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 26), new Vector2(240, 70));
            return panel;
        }

        private static void Section(Transform parent, string text)
        {
            var t = UIKit.Label(parent, text.ToUpperInvariant(), 24, UIKit.Accent, TextAnchor.LowerLeft, FontStyle.Bold);
            UIKit.Size(t, 44);
        }

        private static void Body(Transform parent, string text)
        {
            var t = UIKit.Label(parent, text, 24, UIKit.TextDim, TextAnchor.UpperLeft);
            t.lineSpacing = 1.1f;
        }
    }
}
