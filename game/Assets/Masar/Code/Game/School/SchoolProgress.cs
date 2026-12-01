using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Masar.Game.School
{
    public enum SchoolStage { Theory = 0, Yard = 1, Road = 2 }

    /// <summary>One attempt at a test, kept in the history.</summary>
    [Serializable]
    public class SchoolAttempt
    {
        public SchoolStage stage;
        public string date;          // local time, yyyy-MM-dd HH:mm
        public bool passed;
        public int score;            // theory: correct answers; yard and road: minor faults
        public int serious;          // yard and road: serious faults
        public string summary;       // one line, for the history list
    }

    /// <summary>The learner's progress through the driving school (M5-5). Saved to persistentDataPath/school/progress.json.</summary>
    [Serializable]
    public class SchoolProgressData
    {
        public int version = 1;
        public bool theoryPassed, yardPassed, roadPassed;
        public int theoryBest = -1;              // most correct answers
        public int yardBestMinor = -1, roadBestMinor = -1;   // fewest minor faults in a passed test
        public int theoryAttempts, yardAttempts, roadAttempts;
        public string licenceDate = "";          // set when the last stage is passed
        public List<SchoolAttempt> history = new List<SchoolAttempt>();
    }

    public static class SchoolProgress
    {
        public const int HistoryKept = 40;
        static SchoolProgressData s_Data;
        public static event Action Changed;

        public static string Folder => Path.Combine(Application.persistentDataPath, "school");
        public static string FilePath => Path.Combine(Folder, "progress.json");

        public static SchoolProgressData Data
        {
            get { if (s_Data == null) Load(); return s_Data; }
        }

        public static bool HasLicence => Data.theoryPassed && Data.yardPassed && Data.roadPassed;

        /// <summary>A stage can be taken once the one before it is passed (practice is always open).</summary>
        public static bool Unlocked(SchoolStage s) =>
            s == SchoolStage.Theory || (s == SchoolStage.Yard ? Data.theoryPassed : Data.theoryPassed && Data.yardPassed);

        public static bool Passed(SchoolStage s) =>
            s == SchoolStage.Theory ? Data.theoryPassed : s == SchoolStage.Yard ? Data.yardPassed : Data.roadPassed;

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath)) s_Data = JsonUtility.FromJson<SchoolProgressData>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MASAR] School progress could not be read, starting fresh: {e.Message}");
                s_Data = null;
            }
            if (s_Data == null) s_Data = new SchoolProgressData();
            if (s_Data.history == null) s_Data.history = new List<SchoolAttempt>();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MASAR] School progress could not be saved: {e.Message}");
            }
            Changed?.Invoke();
        }

        /// <summary>Records a finished test and saves. Returns true if this attempt completed the licence.</summary>
        public static bool Record(SchoolAttempt a)
        {
            var d = Data;
            bool hadLicence = HasLicence;
            a.date = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            switch (a.stage)
            {
                case SchoolStage.Theory:
                    d.theoryAttempts++;
                    d.theoryBest = Mathf.Max(d.theoryBest, a.score);
                    if (a.passed) d.theoryPassed = true;
                    break;
                case SchoolStage.Yard:
                    d.yardAttempts++;
                    if (a.passed) { d.yardPassed = true; d.yardBestMinor = d.yardBestMinor < 0 ? a.score : Mathf.Min(d.yardBestMinor, a.score); }
                    break;
                case SchoolStage.Road:
                    d.roadAttempts++;
                    if (a.passed) { d.roadPassed = true; d.roadBestMinor = d.roadBestMinor < 0 ? a.score : Mathf.Min(d.roadBestMinor, a.score); }
                    break;
            }
            d.history.Add(a);
            while (d.history.Count > HistoryKept) d.history.RemoveAt(0);
            bool licence = !hadLicence && HasLicence;
            if (licence) d.licenceDate = DateTime.Now.ToString("yyyy-MM-dd");
            Save();
            Debug.Log($"[MASAR school] {a.stage} {(a.passed ? "passed" : "not passed")}: {a.summary}{(licence ? " — licence issued" : "")}");
            return licence;
        }

        public static string StageName(SchoolStage s) =>
            s == SchoolStage.Theory ? Loc.T("Theory") : s == SchoolStage.Yard ? Loc.T("Yard") : Loc.T("Road");

        /// <summary>
        /// An attempt's result for the history list, in the UI language. It is made from the stored numbers, so
        /// attempts saved in one language read right in the other (the stored summary is the English, for the log).
        /// </summary>
        public static string Describe(SchoolAttempt a)
        {
            if (a.stage == SchoolStage.Theory) return Loc.F("{0} of {1} right", a.score, TheoryBank.TestLength);
            return Loc.F("{0} minor · {1} serious", a.score, a.serious);
        }

        /// <summary>Starts over (Settings > Driving school > Reset progress).</summary>
        public static void Reset()
        {
            s_Data = new SchoolProgressData();
            Save();
        }

        /// <summary>Writes a finished test's full report (faults, times, places) next to the progress file.</summary>
        public static string SaveReport(SchoolStage stage, string text)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, $"{stage.ToString().ToLowerInvariant()}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                File.WriteAllText(path, text);
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MASAR] Test report could not be saved: {e.Message}");
                return null;
            }
        }
    }
}
