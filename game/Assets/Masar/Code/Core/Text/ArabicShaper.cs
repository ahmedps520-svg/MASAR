using System.Text;

namespace Masar.Core
{
    /// <summary>
    /// Arabic contextual shaping for a text renderer that has no OpenType shaping: Unity's legacy uGUI text
    /// draws one glyph per character, so the letters would all show in their isolated forms. This picks each
    /// letter's isolated, final, initial or medial form from the Unicode Arabic Presentation Forms
    /// (FB50–FDFF, FE70–FEFF) by its joining context, and forms the lam-alef ligatures.
    /// Joining types follow Unicode's ArabicShaping.txt. The order of the text is not changed:
    /// <see cref="Bidi"/> puts it in display order afterwards.
    /// </summary>
    public static class ArabicShaper
    {
        private enum Join : byte { None, Right, Dual, Causing, Transparent }

        // Isolated, final, initial, medial forms for U+0621..U+064A (0: the form does not exist)
        private static readonly ushort[] Basic =
        {
            0xFE80, 0, 0, 0,                    // 0621 hamza
            0xFE81, 0xFE82, 0, 0,               // 0622 alef with madda
            0xFE83, 0xFE84, 0, 0,               // 0623 alef with hamza above
            0xFE85, 0xFE86, 0, 0,               // 0624 waw with hamza
            0xFE87, 0xFE88, 0, 0,               // 0625 alef with hamza below
            0xFE89, 0xFE8A, 0xFE8B, 0xFE8C,     // 0626 yeh with hamza
            0xFE8D, 0xFE8E, 0, 0,               // 0627 alef
            0xFE8F, 0xFE90, 0xFE91, 0xFE92,     // 0628 beh
            0xFE93, 0xFE94, 0, 0,               // 0629 teh marbuta
            0xFE95, 0xFE96, 0xFE97, 0xFE98,     // 062A teh
            0xFE99, 0xFE9A, 0xFE9B, 0xFE9C,     // 062B theh
            0xFE9D, 0xFE9E, 0xFE9F, 0xFEA0,     // 062C jeem
            0xFEA1, 0xFEA2, 0xFEA3, 0xFEA4,     // 062D hah
            0xFEA5, 0xFEA6, 0xFEA7, 0xFEA8,     // 062E khah
            0xFEA9, 0xFEAA, 0, 0,               // 062F dal
            0xFEAB, 0xFEAC, 0, 0,               // 0630 thal
            0xFEAD, 0xFEAE, 0, 0,               // 0631 reh
            0xFEAF, 0xFEB0, 0, 0,               // 0632 zain
            0xFEB1, 0xFEB2, 0xFEB3, 0xFEB4,     // 0633 seen
            0xFEB5, 0xFEB6, 0xFEB7, 0xFEB8,     // 0634 sheen
            0xFEB9, 0xFEBA, 0xFEBB, 0xFEBC,     // 0635 sad
            0xFEBD, 0xFEBE, 0xFEBF, 0xFEC0,     // 0636 dad
            0xFEC1, 0xFEC2, 0xFEC3, 0xFEC4,     // 0637 tah
            0xFEC5, 0xFEC6, 0xFEC7, 0xFEC8,     // 0638 zah
            0xFEC9, 0xFECA, 0xFECB, 0xFECC,     // 0639 ain
            0xFECD, 0xFECE, 0xFECF, 0xFED0,     // 063A ghain
            0, 0, 0, 0,                         // 063B (not used in Arabic)
            0, 0, 0, 0,                         // 063C
            0, 0, 0, 0,                         // 063D
            0, 0, 0, 0,                         // 063E
            0, 0, 0, 0,                         // 063F
            0, 0, 0, 0,                         // 0640 tatweel (join-causing, one form)
            0xFED1, 0xFED2, 0xFED3, 0xFED4,     // 0641 feh
            0xFED5, 0xFED6, 0xFED7, 0xFED8,     // 0642 qaf
            0xFED9, 0xFEDA, 0xFEDB, 0xFEDC,     // 0643 kaf
            0xFEDD, 0xFEDE, 0xFEDF, 0xFEE0,     // 0644 lam
            0xFEE1, 0xFEE2, 0xFEE3, 0xFEE4,     // 0645 meem
            0xFEE5, 0xFEE6, 0xFEE7, 0xFEE8,     // 0646 noon
            0xFEE9, 0xFEEA, 0xFEEB, 0xFEEC,     // 0647 heh
            0xFEED, 0xFEEE, 0, 0,               // 0648 waw
            0xFEEF, 0xFEF0, 0xFBE8, 0xFBE9,     // 0649 alef maksura (dual-joining; initial and medial from Forms-A)
            0xFEF1, 0xFEF2, 0xFEF3, 0xFEF4,     // 064A yeh
        };

        /// <summary>Isolated, final, initial, medial forms of the letters outside U+0621..U+064A that the text may use.</summary>
        private static bool Extended(char c, out ushort iso, out ushort fin, out ushort ini, out ushort med)
        {
            ini = med = 0;
            switch (c)
            {
                case '\u0671': iso = 0xFB50; fin = 0xFB51; return true;                           // alef wasla
                case '\u067E': iso = 0xFB56; fin = 0xFB57; ini = 0xFB58; med = 0xFB59; return true; // peh
                case '\u0686': iso = 0xFB7A; fin = 0xFB7B; ini = 0xFB7C; med = 0xFB7D; return true; // tcheh
                case '\u0698': iso = 0xFB8A; fin = 0xFB8B; return true;                           // jeh
                case '\u06A9': iso = 0xFB8E; fin = 0xFB8F; ini = 0xFB90; med = 0xFB91; return true; // keheh
                case '\u06AF': iso = 0xFB92; fin = 0xFB93; ini = 0xFB94; med = 0xFB95; return true; // gaf
                case '\u06CC': iso = 0xFBFC; fin = 0xFBFD; ini = 0xFBFE; med = 0xFBFF; return true; // farsi yeh
                default: iso = fin = 0; return false;
            }
        }

        private static bool Forms(char c, out ushort iso, out ushort fin, out ushort ini, out ushort med)
        {
            if (c >= '\u0621' && c <= '\u064A')
            {
                int k = (c - 0x0621) * 4;
                iso = Basic[k]; fin = Basic[k + 1]; ini = Basic[k + 2]; med = Basic[k + 3];
                return iso != 0;
            }
            return Extended(c, out iso, out fin, out ini, out med);
        }

        private static Join JoiningType(char c)
        {
            if (IsTransparent(c)) return Join.Transparent;
            if (c == '\u0640' || c == '\u200D') return Join.Causing;     // tatweel, zero-width joiner
            if (!Forms(c, out ushort iso, out ushort fin, out ushort ini, out _)) return Join.None;
            if (ini != 0) return Join.Dual;
            return fin != 0 ? Join.Right : Join.None;                    // hamza joins nothing
        }

        /// <summary>Harakat and other combining marks: they do not break or take part in joining.</summary>
        public static bool IsTransparent(char c) =>
            (c >= '\u064B' && c <= '\u065F') || c == '\u0670' ||
            (c >= '\u06D6' && c <= '\u06DC') || (c >= '\u06DF' && c <= '\u06E4') ||
            c == '\u06E7' || c == '\u06E8' || (c >= '\u06EA' && c <= '\u06ED');

        /// <summary>True when the text has a character from the Arabic blocks (letters, marks or presentation forms).</summary>
        public static bool HasArabic(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
                if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\u0750' && c <= '\u077F') ||
                    (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF' && c != '\uFEFF'))
                    return true;
            return false;
        }

        private static bool JoinsOnLeft(Join j) => j == Join.Dual || j == Join.Causing;      // can connect to the next letter
        private static bool JoinsOnRight(Join j) => j == Join.Dual || j == Join.Right || j == Join.Causing;

        private static int Prev(string s, int i)
        {
            for (int k = i - 1; k >= 0; k--) if (!IsTransparent(s[k])) return k;
            return -1;
        }

        private static int Next(string s, int i)
        {
            for (int k = i + 1; k < s.Length; k++) if (!IsTransparent(s[k])) return k;
            return -1;
        }

        /// <summary>The lam-alef ligature for lam followed by this alef: isolated when the lam does not join the letter before it, final when it does.</summary>
        private static char LamAlef(char alef, bool final)
        {
            switch (alef)
            {
                case '\u0622': return final ? '\uFEF6' : '\uFEF5';
                case '\u0623': return final ? '\uFEF8' : '\uFEF7';
                case '\u0625': return final ? '\uFEFA' : '\uFEF9';
                case '\u0627': return final ? '\uFEFC' : '\uFEFB';
                default: return '\0';
            }
        }

        /// <summary>The text with every Arabic letter replaced by its contextual presentation form. Other characters are kept.</summary>
        public static string Shape(string s)
        {
            if (!HasArabic(s)) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                Join j = JoiningType(c);
                if (j != Join.Dual && j != Join.Right && !(j == Join.None && Forms(c, out _, out _, out _, out _)))
                {
                    sb.Append(c);
                    continue;
                }
                int p = Prev(s, i), n = Next(s, i);
                bool joinPrev = p >= 0 && JoinsOnLeft(JoiningType(s[p])) && JoinsOnRight(j);
                if (c == '\u0644' && n >= 0)
                {
                    char lig = LamAlef(s[n], joinPrev);
                    if (lig != '\0')
                    {
                        sb.Append(lig);
                        for (int k = i + 1; k < n; k++) sb.Append(s[k]);    // marks on the lam stay with the ligature
                        i = n;
                        continue;
                    }
                }
                bool joinNext = n >= 0 && JoinsOnLeft(j) && JoinsOnRight(JoiningType(s[n]));
                Forms(c, out ushort iso, out ushort fin, out ushort ini, out ushort med);
                ushort f = joinPrev ? (joinNext ? med : fin) : (joinNext ? ini : iso);
                if (f == 0) f = joinPrev ? fin : iso;        // a form the letter lacks: fall back to the nearest one
                sb.Append(f != 0 ? (char)f : c);
            }
            return sb.ToString();
        }
    }
}
