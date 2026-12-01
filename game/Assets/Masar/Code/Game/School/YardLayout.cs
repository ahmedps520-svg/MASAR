using UnityEngine;

namespace Masar.Game.School
{
    public enum YardExercise { Slalom = 0, Reverse = 1, Bay = 2, Parallel = 3, Hill = 4 }

    /// <summary>
    /// The training yard (M5-3): one definition of every exercise's geometry, used by the scene
    /// builder (Editor: SchoolYardBuilder) to paint and place it and by the examiner (YardExam) to
    /// judge it, so the two can never disagree. Meters, +X east, +Z north, the pad at y = 0.
    /// Sizes are MASAR's: the official yard specification is not published. Bays are 2.7 x 5.5 m
    /// and the parallel box 7.0 x 2.5 m, roomy for the sedan and tight for the widest supercar.
    /// </summary>
    public static class YardLayout
    {
        public const string SceneName = "DrivingSchool";
        public const int ExerciseCount = 5;

        // The asphalt pad and the compound around it
        public const float PadMinX = -70f, PadMaxX = 70f, PadMinZ = -50f, PadMaxZ = 50f;

        // ---- 1. Slalom: cones along z = SlalomZ, driven eastward, weaving
        public const float SlalomZ = -38f, SlalomX0 = -45f, SlalomGap = 9f;
        public const int SlalomCones = 7;
        public static float SlalomConeX(int i) => SlalomX0 + i * SlalomGap;
        public static float SlalomFinishX => SlalomConeX(SlalomCones - 1) + 12f;

        // ---- 2. Reversing in a straight line: a corridor along z = ReverseZ, reversed westward
        public const float ReverseZ = -15f, ReverseHalfWidth = 1.5f, ReverseFarX = -50f, ReverseEntryX = -20f;

        // ---- 3. Reverse bay parking: a row of bays north of the aisle, entrances on z = BayEntryZ
        public const float BayEntryZ = 22f, BayDepth = 5.5f, BayWidth = 2.7f, BayRowX0 = 0f;
        public const int BayCount = 6, TargetBay = 2;
        public static float BayX0(int i) => BayRowX0 + i * BayWidth;
        public static Rect TargetBayRect => new Rect(BayX0(TargetBay), BayEntryZ, BayWidth, BayDepth);   // x, z, w, d

        // ---- 4. Parallel parking: a box against a kerb on the right (east) side, driven northward
        public const float KerbX = 62f, KerbWidth = 0.3f, KerbHeight = 0.15f, KerbZ0 = -26f, KerbZ1 = 32f;
        public const float ParallelDepth = 2.5f, ParallelZ0 = 0f, ParallelLength = 7.0f;
        public static Rect ParallelRect => new Rect(KerbX - ParallelDepth, ParallelZ0, ParallelDepth, ParallelLength);

        // ---- 5. Hill start: a 10 % ramp driven northward, a stop line on the climb
        public const float RampX0 = -64f, RampX1 = -58f, RampUpZ0 = -20f, RampTopZ0 = 5f, RampTopZ1 = 15f, RampDownZ1 = 40f, RampHeight = 2.5f;
        public const float HillStopZ = -2f;
        public static float Grade => RampHeight / (RampTopZ0 - RampUpZ0);
        public static float RampCenterX => (RampX0 + RampX1) * 0.5f;
        /// <summary>Height of the ramp surface at z (0 off the ramp).</summary>
        public static float RampY(float z)
        {
            if (z <= RampUpZ0 || z >= RampDownZ1) return 0f;
            if (z < RampTopZ0) return (z - RampUpZ0) / (RampTopZ0 - RampUpZ0) * RampHeight;
            if (z <= RampTopZ1) return RampHeight;
            return (RampDownZ1 - z) / (RampDownZ1 - RampTopZ1) * RampHeight;
        }

        /// <summary>Where each exercise starts (on the pad), facing along <see cref="StartYaw"/>.</summary>
        public static Vector3 StartPosition(YardExercise e)
        {
            switch (e)
            {
                case YardExercise.Slalom: return new Vector3(SlalomX0 - 16f, 0f, SlalomZ);
                case YardExercise.Reverse: return new Vector3(ReverseEntryX + 5f, 0f, ReverseZ);
                case YardExercise.Bay: return new Vector3(BayRowX0 - 12f, 0f, BayEntryZ - 6.5f);
                case YardExercise.Parallel: return new Vector3(KerbX - 4.4f, 0f, ParallelZ0 - 16f);
                default: return new Vector3(RampCenterX, 0f, RampUpZ0 - 13f);
            }
        }

        /// <summary>Compass yaw of the start (0 = north, 90 = east).</summary>
        public static float StartYaw(YardExercise e) =>
            e == YardExercise.Slalom || e == YardExercise.Reverse || e == YardExercise.Bay ? 90f : 0f;

        public static string Title(YardExercise e)
        {
            switch (e)
            {
                case YardExercise.Slalom: return Loc.T("Slalom");
                case YardExercise.Reverse: return Loc.T("Reversing in a straight line");
                case YardExercise.Bay: return Loc.T("Reversing into a bay");
                case YardExercise.Parallel: return Loc.T("Parallel parking");
                default: return Loc.T("Hill start");
            }
        }

        public static string Instructions(YardExercise e)
        {
            switch (e)
            {
                case YardExercise.Slalom:
                    return Loc.T("Weave through the cones: pass the first cone with it on your right, the next on your left, and so on. Drive over the finish line. Touching a cone is a fault; missing one fails the exercise.");
                case YardExercise.Reverse:
                    return Loc.T("Reverse along the marked lane until the whole car is past the far line. Keep the wheels off the lines and away from the posts. Two corrections allowed.");
                case YardExercise.Bay:
                    return Loc.T("Drive past the bay marked with posts, then reverse into it. Finish fully inside the lines, straight, facing out. Then select P or pull the parking brake.");
                case YardExercise.Parallel:
                    return Loc.T("Drive past the box by the kerb, then reverse into it. Finish inside the box, straight, within 35 cm of the kerb, without touching it. Then select P or pull the parking brake.");
                default:
                    return Loc.T("Drive up the ramp and stop with the front of the car at the white line. Wait, then move off up the hill without rolling back. Drive over the top and down to the end.");
            }
        }

        /// <summary>Time allowed (seconds); over it, the exercise is not completed.</summary>
        public static float TimeLimit(YardExercise e) =>
            e == YardExercise.Slalom ? 90f : e == YardExercise.Reverse ? 90f : e == YardExercise.Bay ? 150f : e == YardExercise.Parallel ? 180f : 120f;

        /// <summary>Changes between forward and reverse allowed before each further one is a fault.</summary>
        public static int CorrectionsAllowed(YardExercise e) =>
            e == YardExercise.Reverse ? 2 : e == YardExercise.Bay ? 3 : e == YardExercise.Parallel ? 4 : 1000;
    }

}
