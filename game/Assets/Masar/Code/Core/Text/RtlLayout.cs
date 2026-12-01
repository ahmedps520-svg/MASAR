using System;
using System.Collections.Generic;
using System.Text;

namespace Masar.Core
{
    /// <summary>
    /// Turns text with Arabic in it into what a strictly left-to-right renderer must draw: each paragraph is
    /// shaped (<see cref="ArabicShaper"/>), broken into lines in reading order when it is wider than the box,
    /// and each line is put into display order (<see cref="Bidi"/>).
    /// The renderer cannot wrap the text itself: it would break the reversed line from its left end, which is
    /// the end of the sentence, so the last words would come first. Rich-text tags still work: a tag that is
    /// open at a line break is closed at the end of the line and opened again at the start of the next.
    /// </summary>
    public static class RtlLayout
    {
        /// <param name="source">The text in reading order, as written.</param>
        /// <param name="richText">Whether b, i, size and color tags are markup.</param>
        /// <param name="maxWidth">The box width; <see cref="float.PositiveInfinity"/> for no wrapping.</param>
        /// <param name="measure">The drawn width of one line (shaped, tags balanced).</param>
        public static string Build(string source, bool richText, float maxWidth, Func<string, float> measure)
        {
            if (string.IsNullOrEmpty(source)) return source;
            var sb = new StringBuilder(source.Length + 16);
            var paragraphs = source.Split('\n');
            var open = new List<string>();     // tags open at the start of the next line (from earlier paragraphs too)
            for (int p = 0; p < paragraphs.Length; p++)
            {
                if (p > 0) sb.Append('\n');
                string shaped = ArabicShaper.Shape(paragraphs[p].TrimEnd('\r'));
                bool rtl = Bidi.FirstStrong(shaped, richText) ?? true;
                bool wrap = measure != null && !float.IsInfinity(maxWidth) && maxWidth > 0f &&
                            measure(Balanced(shaped, open, richText, out _)) > maxWidth;
                var lines = wrap ? Wrap(shaped, open, richText, maxWidth, measure) : new List<string> { shaped };
                for (int l = 0; l < lines.Count; l++)
                {
                    if (l > 0) sb.Append('\n');
                    string line = Balanced(lines[l], open, richText, out var after);
                    sb.Append(Bidi.Visual(line, rtl, richText));
                    open = after;
                }
            }
            return sb.ToString();
        }

        /// <summary>The line with the tags still open before it reopened at its start, and every tag it leaves open closed at its end.</summary>
        internal static string Balanced(string line, List<string> openBefore, bool richText, out List<string> openAfter)
        {
            openAfter = new List<string>(openBefore);
            if (!richText) return line;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] != '<' || !Bidi.TryTag(line, i, out int end, out string name, out bool closing)) continue;
                if (!closing) openAfter.Add(line.Substring(i, end - i + 1));
                else
                {
                    for (int k = openAfter.Count - 1; k >= 0; k--)
                    {
                        Bidi.TryTag(openAfter[k], 0, out _, out string n, out _);
                        if (n == name) { openAfter.RemoveAt(k); break; }
                    }
                }
                i = end;
            }
            if (openBefore.Count == 0 && openAfter.Count == 0) return line;
            var sb = new StringBuilder();
            foreach (var t in openBefore) sb.Append(t);
            sb.Append(line);
            for (int k = openAfter.Count - 1; k >= 0; k--)
            {
                Bidi.TryTag(openAfter[k], 0, out _, out string n, out _);
                sb.Append("</").Append(n).Append('>');
            }
            return sb.ToString();
        }

        /// <summary>Greedy line breaking at spaces, in reading order. A word wider than the box is cut where it overflows.</summary>
        private static List<string> Wrap(string text, List<string> openBefore, bool richText, float maxWidth, Func<string, float> measure)
        {
            var lines = new List<string>();
            var words = text.Split(' ');
            var open = openBefore;
            string line = null;
            foreach (var w in words)
            {
                string candidate = line == null ? w : line + " " + w;
                if (measure(Balanced(candidate, open, richText, out _)) <= maxWidth) { line = candidate; continue; }
                if (line != null)
                {
                    lines.Add(line);
                    Balanced(line, open, richText, out open);
                }
                line = w;
                // A single word too wide for the box: cut it into pieces that fit
                while (line.Length > 1 && measure(Balanced(line, open, richText, out _)) > maxWidth)
                {
                    int cut = line.Length - 1;
                    while (cut > 1 && measure(Balanced(line.Substring(0, cut), open, richText, out _)) > maxWidth) cut--;
                    lines.Add(line.Substring(0, cut));
                    Balanced(line.Substring(0, cut), open, richText, out open);
                    line = line.Substring(cut);
                }
            }
            if (line != null) lines.Add(line);
            return lines;
        }
    }
}
