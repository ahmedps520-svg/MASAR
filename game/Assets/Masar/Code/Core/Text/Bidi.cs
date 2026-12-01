using System.Collections.Generic;
using System.Text;

namespace Masar.Core
{
    /// <summary>
    /// Puts one line of text into display order for a renderer that draws strictly left to right (Unity's legacy
    /// uGUI text). It follows the Unicode Bidirectional Algorithm (UAX #9) for a single paragraph without
    /// explicit embeddings: weak types W1–W7, neutrals N1–N2, implicit levels I1–I2, then L1–L4 (trailing
    /// whitespace, reversal, marks after their base, mirrored brackets). So Arabic runs right to left, while
    /// numbers ("80", "1.5", "12:30") and Latin words keep their own order inside it.
    /// Optionally keeps uGUI rich-text tags (b, i, size, color) working: each tag is held as a neutral
    /// placeholder, and a tag pair whose order the reversal swapped is swapped back.
    /// </summary>
    public static class Bidi
    {
        private enum T : byte { L, R, AL, EN, ES, ET, AN, CS, NSM, B, S, WS, ON }

        private const char TagBase = '\uE000';      // placeholders for rich-text tags (Private Use Area)
        private const int TagLimit = 0x1000;

        private static T Classify(char c)
        {
            if (c < 0x80)
            {
                if (c >= '0' && c <= '9') return T.EN;
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return T.L;
                switch (c)
                {
                    case ' ': return T.WS;
                    case '\t': return T.S;
                    case '\n': case '\r': return T.B;
                    case '+': case '-': return T.ES;
                    case '#': case '$': case '%': return T.ET;
                    case ',': case '.': case '/': case ':': return T.CS;
                    default: return T.ON;
                }
            }
            if (c >= TagBase && c < TagBase + TagLimit) return T.ON;
            if (ArabicShaper.IsTransparent(c)) return T.NSM;
            if (c >= '\u0660' && c <= '\u0669') return T.AN;     // Arabic-Indic digits
            if (c == '\u066B' || c == '\u066C') return T.AN;     // Arabic decimal and thousands separators
            if (c >= '\u06F0' && c <= '\u06F9') return T.EN;     // extended Arabic-Indic digits
            if (c == '\u060C') return T.CS;                       // Arabic comma
            if (c == '\u066A') return T.ET;                       // Arabic percent sign
            if (c >= '\u0600' && c <= '\u0605') return T.AN;
            if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\u0750' && c <= '\u077F') || (c >= '\u08A0' && c <= '\u08FF') ||
                (c >= '\uFB50' && c <= '\uFDFF' && c != '\uFD3E' && c != '\uFD3F') || (c >= '\uFE70' && c <= '\uFEFE'))
                return T.AL;
            if (c >= '\u0590' && c <= '\u05FF') return T.R;      // Hebrew
            switch (c)
            {
                case '\u00A0': return T.CS;
                case '\u00B0': case '\u00B1': case '\u2030': case '\u2031': case '\u2032': case '\u2033': return T.ET;
                case '\u00B2': case '\u00B3': case '\u00B9': return T.EN;
                case '\u200E': return T.L;      // left-to-right mark
                case '\u200F': return T.R;      // right-to-left mark
                case '\u2028': return T.WS;
            }
            if (c >= '\u00A2' && c <= '\u00A5') return T.ET;
            if (c >= '\u20A0' && c <= '\u20CF') return T.ET;     // currency signs
            if (c >= '\u2000' && c <= '\u200A') return T.WS;
            if (c >= '\u200B' && c <= '\u200D') return T.ON;     // zero-width space and joiners: neutral here
            return char.IsLetter(c) ? T.L : T.ON;
        }

        private static char Mirror(char c)
        {
            switch (c)
            {
                case '(': return ')'; case ')': return '(';
                case '[': return ']'; case ']': return '[';
                case '{': return '}'; case '}': return '{';
                case '<': return '>'; case '>': return '<';
                case '\u00AB': return '\u00BB'; case '\u00BB': return '\u00AB';
                case '\u2039': return '\u203A'; case '\u203A': return '\u2039';
                default: return c;
            }
        }

        private static bool IsNeutral(T t) => t == T.WS || t == T.ON || t == T.S || t == T.B;

        /// <summary>The direction of the first strong letter: true for right to left, false for left to right, null when there is none. Rich-text tags are skipped.</summary>
        public static bool? FirstStrong(string s, bool richText = false)
        {
            if (string.IsNullOrEmpty(s)) return null;
            for (int i = 0; i < s.Length; i++)
            {
                if (richText && s[i] == '<' && TryTag(s, i, out int end, out _, out _)) { i = end; continue; }
                T t = Classify(s[i]);
                if (t == T.L) return false;
                if (t == T.R || t == T.AL) return true;
            }
            return null;
        }

        private static readonly string[] TagNames = { "b", "i", "size", "color", "material" };

        /// <summary>A uGUI rich-text tag starting at i: its last index, its name and whether it closes.</summary>
        internal static bool TryTag(string s, int i, out int end, out string name, out bool closing)
        {
            end = -1; name = null; closing = false;
            if (s[i] != '<') return false;
            int j = s.IndexOf('>', i + 1);
            if (j < 0) return false;
            int a = i + 1;
            if (a < j && s[a] == '/') { closing = true; a++; }
            int eq = s.IndexOf('=', a, j - a);
            int nameEnd = closing ? j : (eq >= 0 ? eq : j);
            if (nameEnd <= a) return false;
            string n = s.Substring(a, nameEnd - a);
            foreach (var known in TagNames)
            {
                if (n != known) continue;
                if (closing && eq >= 0) return false;
                if (!closing && (known == "size" || known == "color" || known == "material") && eq < 0) return false;
                end = j; name = n;
                return true;
            }
            return false;
        }

        /// <summary>
        /// One line (no line breaks) in display order. <paramref name="rtl"/> is the paragraph direction:
        /// true for an Arabic paragraph, which then reads from the right.
        /// </summary>
        public static string Visual(string line, bool rtl, bool richText = false)
        {
            if (string.IsNullOrEmpty(line)) return line;
            List<string> tags = null;
            string text = line;
            if (richText && line.IndexOf('<') >= 0) text = HoldTags(line, out tags);
            int n = text.Length;
            var orig = new T[n];
            var t = new T[n];
            for (int i = 0; i < n; i++) t[i] = orig[i] = Classify(text[i]);
            T sos = rtl ? T.R : T.L;

            // W1: a mark takes the type of the character before it
            T prev = sos;
            for (int i = 0; i < n; i++) { if (t[i] == T.NSM) t[i] = prev; else prev = t[i]; }
            // W2: European digits after Arabic letters are Arabic numbers. W3: Arabic letters are R
            T strong = sos;
            for (int i = 0; i < n; i++)
            {
                if (t[i] == T.L || t[i] == T.R || t[i] == T.AL) strong = t[i];
                else if (t[i] == T.EN && strong == T.AL) t[i] = T.AN;
            }
            for (int i = 0; i < n; i++) if (t[i] == T.AL) t[i] = T.R;
            // W4: one separator between two numbers of the same kind joins them
            for (int i = 1; i < n - 1; i++)
            {
                if (t[i] == T.ES && t[i - 1] == T.EN && t[i + 1] == T.EN) t[i] = T.EN;
                else if (t[i] == T.CS && t[i - 1] == T.EN && t[i + 1] == T.EN) t[i] = T.EN;
                else if (t[i] == T.CS && t[i - 1] == T.AN && t[i + 1] == T.AN) t[i] = T.AN;
            }
            // W5: terminators (%, $, °) next to a European number belong to it
            for (int i = 0; i < n; i++)
            {
                if (t[i] != T.ET) continue;
                int j = i;
                while (j < n && t[j] == T.ET) j++;
                bool nextToNumber = (i > 0 && t[i - 1] == T.EN) || (j < n && t[j] == T.EN);
                if (nextToNumber) for (int k = i; k < j; k++) t[k] = T.EN;
                i = j - 1;
            }
            // W6: other separators and terminators are neutral
            for (int i = 0; i < n; i++) if (t[i] == T.ES || t[i] == T.ET || t[i] == T.CS) t[i] = T.ON;
            // W7: European numbers after Latin text are Latin
            strong = sos;
            for (int i = 0; i < n; i++)
            {
                if (t[i] == T.L || t[i] == T.R) strong = t[i];
                else if (t[i] == T.EN && strong == T.L) t[i] = T.L;
            }
            // N0: a bracket pair takes the direction of what it holds, so "(ODbL)" after a Latin word stays with it
            ResolveBracketPairs(text, t, rtl ? T.R : T.L, sos);
            // N1, N2: neutrals between two runs of the same direction take it (numbers count as R); others take the paragraph's
            for (int i = 0; i < n; i++)
            {
                if (!IsNeutral(t[i])) continue;
                int j = i;
                while (j < n && IsNeutral(t[j])) j++;
                T before = i == 0 ? sos : Strong(t[i - 1]);
                T after = j == n ? sos : Strong(t[j]);
                T set = before == after ? before : (rtl ? T.R : T.L);
                for (int k = i; k < j; k++) t[k] = set;
                i = j - 1;
            }
            // I1, I2: implicit levels
            int para = rtl ? 1 : 0;
            var lev = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (para == 0) lev[i] = t[i] == T.R ? 1 : (t[i] == T.EN || t[i] == T.AN) ? 2 : 0;
                else lev[i] = t[i] == T.R ? 1 : 2;
            }
            // L1: whitespace at the end of the line goes to the paragraph level
            for (int i = n - 1; i >= 0 && (orig[i] == T.WS || orig[i] == T.S || IsTag(text[i])); i--) lev[i] = para;

            // L2: reverse every run at each level, from the highest down to the lowest odd level
            var ord = new int[n];
            int max = 0, minOdd = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                ord[i] = i;
                if (lev[i] > max) max = lev[i];
                if ((lev[i] & 1) == 1 && lev[i] < minOdd) minOdd = lev[i];
            }
            for (int level = max; level >= minOdd && level > 0; level--)
            {
                for (int p = 0; p < n; p++)
                {
                    if (lev[ord[p]] < level) continue;
                    int q = p;
                    while (q < n && lev[ord[q]] >= level) q++;
                    System.Array.Reverse(ord, p, q - p);
                    p = q - 1;
                }
            }
            // L3: in right-to-left runs, marks now come before their letter; put them back after it
            for (int p = 0; p < n; p++)
            {
                if (orig[ord[p]] != T.NSM || (lev[ord[p]] & 1) == 0) continue;
                int q = p;
                while (q < n && orig[ord[q]] == T.NSM) q++;
                if (q < n)
                {
                    int baseIdx = ord[q];
                    for (int k = q; k > p; k--) ord[k] = ord[k - 1];
                    ord[p] = baseIdx;
                }
                p = q;
            }
            // L4: mirrored brackets in right-to-left runs
            var sb = new StringBuilder(n);
            for (int p = 0; p < n; p++)
            {
                char c = text[ord[p]];
                sb.Append((lev[ord[p]] & 1) == 1 ? Mirror(c) : c);
            }
            return tags == null ? sb.ToString() : RestoreTags(sb.ToString(), tags);
        }

        private static T Strong(T t) => t == T.L ? T.L : T.R;     // after W7: anything not L (R, EN, AN) counts as R

        private static bool IsStrongOrNumber(T t) => t == T.L || t == T.R || t == T.EN || t == T.AN;

        /// <summary>
        /// UAX #9 BD16 and N0. Pairs ( ), [ ], { } (an unmatched bracket is not paired; at most 63 open at once). For
        /// each pair, in order of its opening bracket: if it holds a strong type of the paragraph's direction, both
        /// brackets take it; if it holds only the other direction, they take that one when the text before the pair
        /// has it too, and the paragraph's otherwise; with nothing strong inside, N1 decides.
        /// </summary>
        private static void ResolveBracketPairs(string text, T[] t, T e, T sos)
        {
            var open = new List<int>();
            var pairs = new List<(int o, int c)>();
            for (int i = 0; i < text.Length; i++)
            {
                if (t[i] != T.ON) continue;
                char c = text[i];
                if (c == '(' || c == '[' || c == '{')
                {
                    if (open.Count == 63) break;
                    open.Add(i);
                }
                else if (c == ')' || c == ']' || c == '}')
                {
                    char want = c == ')' ? '(' : c == ']' ? '[' : '{';
                    for (int k = open.Count - 1; k >= 0; k--)
                    {
                        if (text[open[k]] != want) continue;
                        pairs.Add((open[k], i));
                        open.RemoveRange(k, open.Count - k);
                        break;
                    }
                }
            }
            pairs.Sort((a, b) => a.o.CompareTo(b.o));
            T opposite = e == T.L ? T.R : T.L;
            foreach (var (o, c) in pairs)
            {
                bool hasE = false, hasOpposite = false;
                for (int k = o + 1; k < c; k++)
                {
                    if (!IsStrongOrNumber(t[k])) continue;
                    if (Strong(t[k]) == e) { hasE = true; break; }
                    hasOpposite = true;
                }
                T set;
                if (hasE) set = e;
                else if (hasOpposite)
                {
                    T before = sos;
                    for (int k = o - 1; k >= 0; k--) if (IsStrongOrNumber(t[k])) { before = Strong(t[k]); break; }
                    set = before == opposite ? opposite : e;
                }
                else continue;
                t[o] = set; t[c] = set;
            }
        }

        private static bool IsTag(char c) => c >= TagBase && c < TagBase + TagLimit;

        /// <summary>Replaces each rich-text tag with a placeholder character and returns the tags in order.</summary>
        private static string HoldTags(string s, out List<string> tags)
        {
            tags = new List<string>();
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '<' && tags.Count < TagLimit && TryTag(s, i, out int end, out _, out _))
                {
                    sb.Append((char)(TagBase + tags.Count));
                    tags.Add(s.Substring(i, end - i + 1));
                    i = end;
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>Puts the tags back. A pair the reversal turned around (closing tag first) is turned back, so the markup stays nested.</summary>
        private static string RestoreTags(string visual, List<string> tags)
        {
            int count = tags.Count;
            var partner = new int[count];
            var stack = new List<int>();
            for (int k = 0; k < count; k++)
            {
                partner[k] = -1;
                string tag = tags[k];
                TryTag(tag, 0, out _, out string name, out bool closing);
                if (!closing) { stack.Add(k); continue; }
                for (int s = stack.Count - 1; s >= 0; s--)
                {
                    TryTag(tags[stack[s]], 0, out _, out string openName, out _);
                    if (openName != name) continue;
                    partner[k] = stack[s]; partner[stack[s]] = k;
                    stack.RemoveRange(s, stack.Count - s);
                    break;
                }
            }
            var pos = new int[count];
            for (int p = 0; p < visual.Length; p++) if (IsTag(visual[p])) pos[visual[p] - TagBase] = p;
            var sb = new StringBuilder(visual.Length + count * 8);
            foreach (char c in visual)
            {
                if (!IsTag(c)) { sb.Append(c); continue; }
                int k = c - TagBase, other = partner[k];
                if (other < 0) { sb.Append(tags[k]); continue; }
                int open = k < other ? k : other;            // the opening tag comes first in logical order
                bool firstShown = pos[k] < pos[other];
                if (firstShown) sb.Append(tags[open]);
                else
                {
                    TryTag(tags[open], 0, out _, out string name, out _);
                    sb.Append("</").Append(name).Append('>');
                }
            }
            return sb.ToString();
        }
    }
}
