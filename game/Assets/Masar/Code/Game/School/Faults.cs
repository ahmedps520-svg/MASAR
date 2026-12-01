using System.Collections.Generic;
using System.Text;
using Masar.Game.Rules;
using UnityEngine;

namespace Masar.Game.School
{
    public enum FaultSeverity { Minor, Serious }

    /// <summary>Everything the yard and road examiners mark (M5-3, M5-4).</summary>
    public enum FaultKind
    {
        // From the Month 4 violation monitor (always serious in a test)
        Speeding, RedLight, WrongWay, NoHeadlights, Collision, PedestrianHit,
        // Road test
        PedestrianNotWaited, NoSignalTurn, NoSignalLaneChange, WrongLaneTurn, LaneDiscipline,
        StopLineOverrun, FollowingTooClose, SlightSpeeding, Stall,
        // Yard
        ConeTouched, LineTouched, KerbTouched, KerbMounted, TooManyCorrections, Rollback, PoorPosition, ExerciseNotCompleted,
    }

    public readonly struct FaultInfo
    {
        public readonly string Title, Explanation, Source;
        public readonly FaultSeverity Severity;
        public FaultInfo(FaultSeverity severity, string title, string explanation, string source)
        { Severity = severity; Title = title; Explanation = explanation; Source = source; }
    }

    public sealed class Fault
    {
        public FaultKind Kind;
        public FaultSeverity Severity;
        public float Time;          // seconds since the test started
        public Vector3 Position;
        public string Detail;
        public string Exercise;     // yard: the exercise's name
        public FaultInfo Info => Faults.Info(Kind);
    }

    /// <summary>
    /// How the MASAR examiner marks a test. The official marking sheet is not published (the General
    /// Directorate of Traffic sets the test), so the categories, limits and severities are MASAR's.
    /// Where a fault is also an offence, its source is the Traffic Law; otherwise it says "MASAR test
    /// rule". See docs/research/DRIVING_TEST.md.
    /// </summary>
    public static class Faults
    {
        public const string MasarRule = "MASAR test rule";
        /// <summary>A road test is failed by any serious fault or more than this many minor ones.</summary>
        public const int RoadMaxMinor = 10;
        /// <summary>A yard test (all five manoeuvres) is failed by any serious fault or more than this many minor ones.</summary>
        public const int YardMaxMinor = 5;

        public static FaultInfo Info(FaultKind k)
        {
            switch (k)
            {
                case FaultKind.Speeding: return new FaultInfo(FaultSeverity.Serious, Loc.T("Speeding"),
                    Loc.T("More than the fined margin over the speed limit (Table 8)."), Loc.T("Traffic Law, Table 8"));
                case FaultKind.RedLight: return new FaultInfo(FaultSeverity.Serious, Loc.T("Ran a red light"),
                    Loc.T("Crossed the stop line while the light was red."), Loc.T("Traffic Law, Table 6"));
                case FaultKind.WrongWay: return new FaultInfo(FaultSeverity.Serious, Loc.T("Drove against the traffic"),
                    Loc.T("Drove against the direction of the lane."), Loc.T("Traffic Law, Table 1"));
                case FaultKind.NoHeadlights: return new FaultInfo(FaultSeverity.Serious, Loc.T("No headlights"),
                    Loc.T("Drove without headlights at night, in poor visibility or in a tunnel."), Loc.T("Traffic Law, Table 1"));
                case FaultKind.Collision: return new FaultInfo(FaultSeverity.Serious, Loc.T("Collision"),
                    Loc.T("Hit another vehicle, a building or a roadside object."), Loc.T("Traffic Law, Article 63"));
                case FaultKind.PedestrianHit: return new FaultInfo(FaultSeverity.Serious, Loc.T("Hit a pedestrian"),
                    Loc.T("Any contact with a pedestrian fails the test."), Loc.T("Traffic Law, Article 62"));
                case FaultKind.PedestrianNotWaited: return new FaultInfo(FaultSeverity.Serious, Loc.T("Did not wait for a pedestrian"),
                    Loc.T("Drove past a pedestrian who was crossing, close in front of the car. The road is for everyone (Article 50): wait until they have crossed."), Loc.T("MASAR test rule (Traffic Law, Article 50)"));
                case FaultKind.NoSignalTurn: return new FaultInfo(FaultSeverity.Minor, Loc.T("No signal before turning"),
                    Loc.T("Use the indicator for the direction you will turn, before you reach the junction."), Loc.T("MASAR test rule"));
                case FaultKind.NoSignalLaneChange: return new FaultInfo(FaultSeverity.Minor, Loc.T("Changed lanes without signalling"),
                    Loc.T("Indicate before moving into another lane, so the drivers around you know."), Loc.T("MASAR test rule"));
                case FaultKind.WrongLaneTurn: return new FaultInfo(FaultSeverity.Minor, Loc.T("Turned from the wrong lane"),
                    Loc.T("Turn right from the right lane and left from the left lane, as the junction is arranged."), Loc.T("Traffic Law, Table 2 (junction arrangements)"));
                case FaultKind.LaneDiscipline: return new FaultInfo(FaultSeverity.Minor, Loc.T("Did not keep within the lane"),
                    Loc.T("Drove across a lane line for a long time without changing lanes."), Loc.T("Traffic Law, Table 2"));
                case FaultKind.StopLineOverrun: return new FaultInfo(FaultSeverity.Minor, Loc.T("Stopped over the stop line"),
                    Loc.T("At a red light, stop with the front of the car before the stop line."), Loc.T("MASAR test rule"));
                case FaultKind.FollowingTooClose: return new FaultInfo(FaultSeverity.Minor, Loc.T("Followed too closely"),
                    Loc.T("Kept less than one second behind the car ahead. Leave at least two seconds, more in rain and dust."), Loc.T("MASAR test rule"));
                case FaultKind.SlightSpeeding: return new FaultInfo(FaultSeverity.Minor, Loc.T("Over the speed limit"),
                    Loc.T("Drove over the limit, though by less than the margin Table 8 fines. The limit is a maximum, not a target."), Loc.T("MASAR test rule (Traffic Law, Table 8)"));
                case FaultKind.Stall: return new FaultInfo(FaultSeverity.Minor, Loc.T("Stalled the engine"),
                    Loc.T("With the manual gearbox, balance the clutch and throttle when moving off."), Loc.T("MASAR test rule"));
                case FaultKind.ConeTouched: return new FaultInfo(FaultSeverity.Minor, Loc.T("Touched a cone or pole"),
                    Loc.T("The car touched a cone or marker pole."), Loc.T("MASAR test rule"));
                case FaultKind.LineTouched: return new FaultInfo(FaultSeverity.Minor, Loc.T("Wheel on a line"),
                    Loc.T("A wheel ran over a boundary line of the exercise."), Loc.T("MASAR test rule"));
                case FaultKind.KerbTouched: return new FaultInfo(FaultSeverity.Minor, Loc.T("Touched the kerb"),
                    Loc.T("A tyre touched the kerb."), Loc.T("MASAR test rule"));
                case FaultKind.KerbMounted: return new FaultInfo(FaultSeverity.Serious, Loc.T("Mounted the kerb"),
                    Loc.T("A wheel went up onto the kerb."), Loc.T("MASAR test rule"));
                case FaultKind.TooManyCorrections: return new FaultInfo(FaultSeverity.Minor, Loc.T("Too many corrections"),
                    Loc.T("Changed between forward and reverse more often than the exercise allows."), Loc.T("MASAR test rule"));
                case FaultKind.Rollback: return new FaultInfo(FaultSeverity.Minor, Loc.T("Rolled back"),
                    Loc.T("The car rolled backwards when moving off on the hill. Hold it with the brake or parking brake until the drive takes up."), Loc.T("MASAR test rule"));
                case FaultKind.PoorPosition: return new FaultInfo(FaultSeverity.Minor, Loc.T("Not parked accurately"),
                    Loc.T("Finished slightly over a line, a little crooked, or too far from the kerb or the stop line."), Loc.T("MASAR test rule"));
                case FaultKind.ExerciseNotCompleted: return new FaultInfo(FaultSeverity.Serious, Loc.T("Exercise not completed"),
                    Loc.T("The exercise was not finished as required."), Loc.T("MASAR test rule"));
                default: return new FaultInfo(FaultSeverity.Minor, k.ToString(), "", Loc.T("MASAR test rule"));
            }
        }

        /// <summary>The fault a Month 4 violation becomes in a test.</summary>
        public static FaultKind FromViolation(Violation v)
        {
            switch (v)
            {
                case Violation.Speeding: return FaultKind.Speeding;
                case Violation.RedLight: return FaultKind.RedLight;
                case Violation.WrongWay: return FaultKind.WrongWay;
                case Violation.NoHeadlights: return FaultKind.NoHeadlights;
                case Violation.PedestrianHit: return FaultKind.PedestrianHit;
                default: return FaultKind.Collision;
            }
        }
    }

    /// <summary>The examiner's marking sheet for one test.</summary>
    public sealed class FaultSheet
    {
        public readonly List<Fault> Items = new List<Fault>();
        public readonly int MaxMinor;

        public FaultSheet(int maxMinor) { MaxMinor = maxMinor; }

        public int Minor { get { int n = 0; foreach (var f in Items) if (f.Severity == FaultSeverity.Minor) n++; return n; } }
        public int Serious { get { int n = 0; foreach (var f in Items) if (f.Severity == FaultSeverity.Serious) n++; return n; } }
        public bool Passed => Serious == 0 && Minor <= MaxMinor;

        public Fault Add(FaultKind kind, float time, Vector3 pos, string detail, string exercise = null, FaultSeverity? severity = null)
        {
            var f = new Fault { Kind = kind, Severity = severity ?? Faults.Info(kind).Severity, Time = time, Position = pos, Detail = detail, Exercise = exercise };
            Items.Add(f);
            return f;
        }

        public int Count(FaultKind k) { int n = 0; foreach (var f in Items) if (f.Kind == k) n++; return n; }

        /// <summary>"Passed: 3 minor faults" / "Not passed: 1 serious fault, 4 minor", in the UI language.</summary>
        public string Verdict()
        {
            if (Passed) return Minor == 1 ? Loc.F("Passed: {0} minor fault", Minor) : Loc.F("Passed: {0} minor faults", Minor);
            var why = new List<string>();
            if (Serious > 0) why.Add(Serious == 1 ? Loc.F("{0} serious fault", Serious) : Loc.F("{0} serious faults", Serious));
            if (Minor > MaxMinor) why.Add(Loc.F("{0} minor faults (more than {1})", Minor, MaxMinor));
            else why.Add(Loc.F("{0} minor", Minor));
            return Loc.F("Not passed: {0}", string.Join(Loc.ListSeparator, why));
        }

        public string Report(string title)
        {
            var sb = new StringBuilder();
            sb.Append(title).Append('\n').Append(Verdict()).Append('\n');
            foreach (var f in Items)
            {
                int t = Mathf.FloorToInt(f.Time);
                sb.Append($"{t / 60}:{t % 60:00}\t{(f.Severity == FaultSeverity.Serious ? Loc.T("SERIOUS") : Loc.T("minor"))}\t{f.Info.Title}");
                if (!string.IsNullOrEmpty(f.Exercise)) sb.Append($"\t[{f.Exercise}]");
                if (!string.IsNullOrEmpty(f.Detail)) sb.Append($"\t{f.Detail}");
                sb.Append($"\t{f.Info.Source}\t{f.Position.x:F0},{f.Position.z:F0}\n");
            }
            return sb.ToString();
        }
    }
}
