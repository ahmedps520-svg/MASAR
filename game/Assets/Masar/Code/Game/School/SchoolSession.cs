namespace Masar.Game.School
{
    public enum SchoolMode { YardTest, YardPractice, RoadTest, RoadPractice }

    public sealed class SchoolRequest
    {
        public SchoolMode Mode;
        /// <summary>Yard practice: the exercise to start with.</summary>
        public YardExercise Exercise;
        /// <summary>Road: route seed (0 = a new route each time).</summary>
        public int Seed;

        public bool IsTest => Mode == SchoolMode.YardTest || Mode == SchoolMode.RoadTest;
        public bool IsYard => Mode == SchoolMode.YardTest || Mode == SchoolMode.YardPractice;
        public string Scene => IsYard ? YardLayout.SceneName : "Tahlia";
    }

    /// <summary>
    /// Hands a driving-school request from the menus to the drive scene (M5-5): the school hub sets
    /// <see cref="Pending"/> and loads the scene, the scene's DriveSession takes it and starts the
    /// examiner. QA: "-masarSchool yardtest | yard:N | roadtest | road" does the same from the command line.
    /// </summary>
    public static class SchoolSession
    {
        public static SchoolRequest Pending;
        /// <summary>Set when a school drive ends, so the main menu opens the school hub again.</summary>
        public static bool ReturnToSchool;

        public static SchoolRequest FromCommandLine()
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, "-masarSchool");
            if (i < 0 || i + 1 >= a.Length) return null;
            string v = a[i + 1].ToLowerInvariant();
            int seedIdx = System.Array.IndexOf(a, "-masarRouteSeed");
            int seed = seedIdx >= 0 && seedIdx + 1 < a.Length && int.TryParse(a[seedIdx + 1], out var s) ? s : 0;
            if (v == "yardtest") return new SchoolRequest { Mode = SchoolMode.YardTest };
            if (v == "roadtest") return new SchoolRequest { Mode = SchoolMode.RoadTest, Seed = seed };
            if (v == "road") return new SchoolRequest { Mode = SchoolMode.RoadPractice, Seed = seed };
            if (v.StartsWith("yard:") && int.TryParse(v.Substring(5), out int ex))
                return new SchoolRequest { Mode = SchoolMode.YardPractice, Exercise = (YardExercise)UnityEngine.Mathf.Clamp(ex, 0, YardLayout.ExerciseCount - 1) };
            return null;
        }
    }
}
