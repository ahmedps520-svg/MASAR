using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Masar.Core;
using Masar.Game;
using Masar.Game.School;
using NUnit.Framework;
using UnityEngine;

namespace Masar.Tests
{
    /// <summary>
    /// The Arabic UI: contextual shaping, display order (bidi), line wrapping, the font's coverage, and that every
    /// text in the code has its Arabic. Expected glyphs are written as Unicode code points.
    /// </summary>
    public class ArabicTests
    {
        static string S(params int[] codePoints) => new string(codePoints.Select(c => (char)c).ToArray());

        // ------------------------------------------------------------------ shaping

        [Test]
        public void Shaper_PicksJoiningForms()
        {
            // م initial, د final (dal does not join forward), ر isolated, س initial, ة final
            Assert.AreEqual(S(0xFEE3, 0xFEAA, 0xFEAD, 0xFEB3, 0xFE94), ArabicShaper.Shape("مدرسة"));
            // ب initial, ي medial, ت final
            Assert.AreEqual(S(0xFE91, 0xFEF4, 0xFE96), ArabicShaper.Shape("بيت"));
            // A lone letter is isolated; hamza never joins
            Assert.AreEqual(S(0xFEE1), ArabicShaper.Shape("م"));
            Assert.AreEqual(S(0xFE80), ArabicShaper.Shape("ء"));
        }

        [Test]
        public void Shaper_FormsLamAlefLigatures()
        {
            Assert.AreEqual(S(0xFEFB), ArabicShaper.Shape("لا"), "isolated lam-alef");
            // س initial, lam-alef final (the lam joins the seen), م isolated (alef does not join forward)
            Assert.AreEqual(S(0xFEB3, 0xFEFC, 0xFEE1), ArabicShaper.Shape("سلام"));
            Assert.AreEqual(S(0xFEF9), ArabicShaper.Shape("لإ"), "lam with alef-hamza-below");
        }

        [Test]
        public void Shaper_MarksAreTransparent_AndOtherTextIsKept()
        {
            // A fatha on the meem does not break its joining to the dal
            Assert.AreEqual(S(0xFEE3, 0x064E, 0xFEAA), ArabicShaper.Shape("مَد"));
            Assert.AreEqual("Speed 80 km/h", ArabicShaper.Shape("Speed 80 km/h"));
            // Words are shaped apart: a space breaks the joining
            Assert.AreEqual(S(0xFEE1, 0x20, 0xFEE1), ArabicShaper.Shape("م م"));
        }

        // ------------------------------------------------------------------ display order

        [Test]
        public void Bidi_ReversesArabic_KeepsNumbersAndLatin()
        {
            Assert.AreEqual("80 س", Bidi.Visual("س 80", true), "a number stays in its own order");
            Assert.AreEqual("ص abc س", Bidi.Visual("س abc ص", true), "a Latin word stays left to right");
            Assert.AreEqual("12.5 س", Bidi.Visual("س 12.5", true), "a decimal number stays together");
            Assert.AreEqual("Law: ص س", Bidi.Visual("Law: س ص", false), "Arabic inside an English line");
            Assert.AreEqual("plain", Bidi.Visual("plain", false));
        }

        [Test]
        public void Bidi_MirrorsBrackets_AndKeepsMarksAfterTheirLetter()
        {
            Assert.AreEqual("(س)", Bidi.Visual("(س)", true), "brackets turn round with the text");
            Assert.AreEqual("ص (80) س", Bidi.Visual("س (80) ص", true));
            Assert.AreEqual(S(0x0645, 0x064E), Bidi.Visual(S(0x0645, 0x064E), true), "the fatha stays after its letter");
        }

        [Test]
        public void Bidi_BracketPairsFollowTheirContents()
        {
            // N0: "(ODbL)" after a Latin word stays with it (found on the main menu's footer)
            Assert.AreEqual("OpenStreetMap (ODbL) ومهاسم", Bidi.Visual("مساهمو OpenStreetMap (ODbL)", true));
            // Latin in brackets right after Arabic: the brackets stay with the Arabic, both turned round
            Assert.AreEqual("(MASAR) ةرايسلا", Bidi.Visual("السيارة (MASAR)", true));
            Assert.AreEqual("Hit (قف) now", Bidi.Visual("Hit (فق) now", false), "Arabic in brackets inside English");
        }

        [Test]
        public void Bidi_KeepsRichTextNested()
        {
            Assert.AreEqual("ص <b>س</b>", Bidi.Visual("<b>س</b> ص", true, true));
            // Display order: the word's letters are reversed too ("من" is drawn n-m from the left)
            Assert.AreEqual("<color=#5BE38A><b>20 نم 16</b></color>", Bidi.Visual("<color=#5BE38A><b>16 من 20</b></color>", true, true));
        }

        [Test]
        public void Bidi_FirstStrongSkipsTags()
        {
            Assert.AreEqual(true, Bidi.FirstStrong("<color=#FFFFFF>س</color>", true));
            Assert.AreEqual(false, Bidi.FirstStrong("80 km", true));
            Assert.IsNull(Bidi.FirstStrong("80 %", true));
        }

        // ------------------------------------------------------------------ wrapping

        [Test]
        public void Layout_WrapsInReadingOrder_ThenReordersEachLine()
        {
            // One unit per character: "س ص" (3) fits in 3.5, adding " ع" does not
            string built = RtlLayout.Build("س ص ع ط", false, 3.5f, s => s.Length);
            string expected = Bidi.Visual(ArabicShaper.Shape("س ص"), true) + "\n" + Bidi.Visual(ArabicShaper.Shape("ع ط"), true);
            Assert.AreEqual(expected, built, "the first words read stay on the first line");
            Assert.AreEqual(Bidi.Visual(ArabicShaper.Shape("س ص ع ط"), true), RtlLayout.Build("س ص ع ط", false, float.PositiveInfinity, null));
        }

        [Test]
        public void Layout_ClosesAndReopensTagsAtLineBreaks()
        {
            System.Func<string, float> visibleLength = s => Regex.Replace(s, "<[^>]+>", "").Length;
            string built = RtlLayout.Build("<b>س ص ع</b>", true, 3.5f, visibleLength);
            var lines = built.Split('\n');
            Assert.AreEqual(2, lines.Length, built);
            foreach (var l in lines)
                Assert.AreEqual(Regex.Matches(l, "<b>").Count, Regex.Matches(l, "</b>").Count, $"tags balanced on each line: {l}");
        }

        [Test]
        public void Layout_CostPerLabel_IsSmall()
        {
            // A HUD line that changes every frame, and a long theory explanation that wraps (one unit per character, 60 per line)
            string hud = "أوتوماتيكي  750 دورة/د  ·  لوحة المفاتيح";
            string para = TheoryBank.All[0].ExplanationAr + " " + TheoryBank.All[1].ExplanationAr;
            for (int i = 0; i < 50; i++) { RtlLayout.Build(hud, true, float.PositiveInfinity, null); RtlLayout.Build(para, true, 60f, s => s.Length); }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            const int n = 2000;
            for (int i = 0; i < n; i++) RtlLayout.Build(hud, true, float.PositiveInfinity, null);
            double hudUs = sw.Elapsed.TotalMilliseconds * 1000.0 / n;
            sw.Restart();
            for (int i = 0; i < n / 10; i++) RtlLayout.Build(para, true, 60f, s => s.Length);
            double paraUs = sw.Elapsed.TotalMilliseconds * 1000.0 / (n / 10);
            Debug.Log($"[MASAR test] Arabic layout (shaping + bidi, without the engine's text measuring): HUD line {hudUs:F1} µs, {para.Length}-character wrapped paragraph {paraUs:F1} µs");
            Assert.Less(hudUs, 200.0, "a HUD line must stay far below a frame (16.7 ms)");
        }

        // ------------------------------------------------------------------ font

        [Test]
        public void Font_HasEveryGlyphTheArabicTextNeeds()
        {
            var font = Resources.Load<Font>("MasarFonts/NotoSansArabic-Regular-Masar");
            Assert.IsNotNull(font, "Art/Fonts/Resources/MasarFonts/NotoSansArabic-Regular-Masar.ttf");
            var importer = (UnityEditor.TrueTypeFontImporter)UnityEditor.AssetImporter.GetAtPath("Assets/Masar/Art/Fonts/Resources/MasarFonts/NotoSansArabic-Regular-Masar.ttf");
            Assert.AreEqual(1, importer.fontReferences.Length, "the Latin fallback (built-in font) is set by MasarFontImport");
            Assert.IsNotNull(importer.fontReferences[0], "the fallback font reference resolves");
            var all = new StringBuilder();
            foreach (var v in ArabicText.Entries.Values) all.Append(v).Append(' ');
            foreach (var q in TheoryBank.All) all.Append(q.TextAr).Append(q.ExplanationAr).Append(string.Join(" ", q.OptionsAr ?? new string[0])).Append(q.LawText);
            var missing = new SortedSet<string>();
            foreach (char c in ArabicShaper.Shape(all.ToString()))
                if (ArabicShaper.HasArabic(c.ToString()) && !font.HasCharacter(c)) missing.Add(((int)c).ToString("X4"));
            Assert.IsEmpty(missing, "glyphs missing from the Arabic font: " + string.Join(" ", missing));
        }

        // ------------------------------------------------------------------ text coverage

        static readonly Regex KeyCall = new Regex("Loc\\.(?:T|F|Key)\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        static readonly Regex Placeholder = new Regex("\\{\\d+(?::[^}]*)?\\}");

        static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");

        static Dictionary<string, string> KeysInCode()
        {
            var keys = new Dictionary<string, string>();
            string root = Path.Combine(Application.dataPath, "Masar", "Code");
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.EndsWith("ArabicText.cs") || file.EndsWith("Loc.cs")) continue;
                foreach (Match m in KeyCall.Matches(File.ReadAllText(file)))
                    keys[Unescape(m.Groups[1].Value)] = Path.GetFileName(file);
            }
            return keys;
        }

        [Test]
        public void Localization_EveryKeyInTheCodeHasArabic_WithTheSameValues()
        {
            var keys = KeysInCode();
            Assert.Greater(keys.Count, 300, "the scan found the Loc calls");
            var missing = keys.Where(k => !ArabicText.Entries.ContainsKey(k.Key)).Select(k => $"[{k.Value}] {k.Key}").ToList();
            Assert.IsEmpty(missing, "no Arabic for:\n" + string.Join("\n", missing));
            foreach (var e in ArabicText.Entries)
            {
                var a = Placeholder.Matches(e.Key).Cast<Match>().Select(m => m.Value).OrderBy(x => x);
                var b = Placeholder.Matches(e.Value).Cast<Match>().Select(m => m.Value).OrderBy(x => x);
                CollectionAssert.AreEqual(a.ToList(), b.ToList(), $"values in: {e.Key}");
                Assert.IsTrue(ArabicShaper.HasArabic(e.Value), $"not Arabic: {e.Key}");
            }
            var unused = ArabicText.Entries.Keys.Where(k => !keys.ContainsKey(k)).ToList();
            Assert.IsEmpty(unused, "entries no code uses:\n" + string.Join("\n", unused));
            Debug.Log($"[MASAR test] Arabic UI: {keys.Count} texts, all translated");
        }

        [Test]
        public void TheoryBank_EveryQuestionHasItsArabic()
        {
            foreach (var q in TheoryBank.All)
            {
                Assert.IsTrue(ArabicShaper.HasArabic(q.TextAr), $"{q.Id}: question");
                Assert.IsTrue(ArabicShaper.HasArabic(q.ExplanationAr), $"{q.Id}: explanation");
                Assert.IsNotNull(q.OptionsAr, q.Id);
                Assert.AreEqual(q.Options.Length, q.OptionsAr.Length, $"{q.Id}: same options, same order");
                Assert.AreEqual(q.OptionsAr.Length, q.OptionsAr.Distinct().Count(), $"{q.Id}: options repeat");
            }
            Assert.AreEqual(TheoryBank.All.Length, TheoryBankArabic.ById.Count, "no Arabic entry without its question");
        }
    }
}
