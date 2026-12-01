using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Masar.Game
{
    public enum Language { English, Arabic }

    /// <summary>
    /// The UI language. Every text the player reads goes through <see cref="T"/> (fixed text) or
    /// <see cref="F"/> (text with values in it). The English text is the key: in English it is shown as
    /// written; in Arabic it is looked up in <see cref="ArabicText"/>. A text with no Arabic yet is shown in
    /// English and listed in <see cref="Missing"/> (the UI capture run writes the list out, and an EditMode
    /// test checks every key in the code has an entry).
    /// The setting is Settings > Language; until it is set, the game follows the device language.
    /// QA runs can force one with -masarLang ar|en.
    /// </summary>
    public static class Loc
    {
        private static Language? s_CommandLine;
        private static bool s_ReadCommandLine;

        /// <summary>Raised after the language changes, so open screens can rebuild.</summary>
        public static event Action Changed;

        /// <summary>English keys asked for in Arabic that have no Arabic entry yet.</summary>
        public static readonly HashSet<string> Missing = new HashSet<string>();

        public static Language Current
        {
            get
            {
                if (!s_ReadCommandLine)
                {
                    s_ReadCommandLine = true;
                    var a = Environment.GetCommandLineArgs();
                    int i = Array.IndexOf(a, "-masarLang");
                    if (i >= 0 && i + 1 < a.Length) s_CommandLine = a[i + 1] == "ar" ? Language.Arabic : Language.English;
                }
                if (s_CommandLine.HasValue) return s_CommandLine.Value;
                string code = SettingsStore.Current.language;
                if (code == "ar") return Language.Arabic;
                if (code == "en") return Language.English;
                return Application.systemLanguage == SystemLanguage.Arabic ? Language.Arabic : Language.English;
            }
        }

        public static bool Arabic => Current == Language.Arabic;

        /// <summary>Right to left: the Arabic UI. Rows of buttons and options run from the right.</summary>
        public static bool Rtl => Arabic;

        public static void Set(Language language)
        {
            s_CommandLine = null;
            SettingsStore.Current.language = language == Language.Arabic ? "ar" : "en";
            SettingsStore.Save();
            Changed?.Invoke();
        }

        /// <summary>A fixed text in the UI language.</summary>
        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english) || !Arabic) return english;
            if (ArabicText.Table.TryGetValue(english, out var ar)) return ar;
            if (Missing.Add(english)) Debug.LogWarning($"[MASAR] No Arabic yet for: {english}");
            return english;
        }

        /// <summary>
        /// Marks an English text kept in data and translated later, where it is shown (Loc.T on the stored
        /// value). Returns it unchanged; it is there so the localization check finds the key.
        /// </summary>
        public static string Key(string english) => english;

        /// <summary>A text with values in it: the pattern ({0}, {1}...) is looked up like <see cref="T"/>. Numbers keep Western digits.</summary>
        public static string F(string englishFormat, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, T(englishFormat), args);

        /// <summary>Between the items of a list: ", " or the Arabic comma.</summary>
        public static string ListSeparator => Arabic ? "، " : ", ";

        /// <summary>Picks the text written for each language, for content that keeps both side by side (the theory questions).</summary>
        public static string Pick(string english, string arabic) => Arabic && !string.IsNullOrEmpty(arabic) ? arabic : english;
    }
}
