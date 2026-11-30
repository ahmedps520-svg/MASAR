using System.Collections.Generic;
using System.Linq;
using Masar.Game.School;
using Masar.Vehicles;
using Masar.World.Traffic;
using NUnit.Framework;
using UnityEngine;

namespace Masar.Tests
{
    /// <summary>Driving school (Month 5): the theory bank and test, the examiners' pure logic, the indicator self-cancel, route planning.</summary>
    public class SchoolTests
    {
        // ------------------------------------------------------------------ theory

        [Test]
        public void TheoryBank_EveryQuestionIsWellFormedAndSourced()
        {
            var ids = new HashSet<string>();
            foreach (var q in TheoryBank.All)
            {
                Assert.IsTrue(ids.Add(q.Id), $"duplicate id {q.Id}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(q.Text), q.Id);
                Assert.That(q.Options.Length, Is.InRange(3, 4), q.Id);
                Assert.AreEqual(q.Options.Length, q.Options.Distinct().Count(), $"{q.Id}: options repeat");
                foreach (var o in q.Options) Assert.IsFalse(string.IsNullOrWhiteSpace(o), q.Id);
                Assert.IsFalse(string.IsNullOrWhiteSpace(q.Explanation), q.Id);
                StringAssert.StartsWith("Traffic Law", q.Source, $"{q.Id}: every question cites the Traffic Law");
                Assert.IsFalse(string.IsNullOrWhiteSpace(q.LawText), $"{q.Id}: the law's wording");
            }
            Assert.GreaterOrEqual(TheoryBank.All.Length, 50);
            foreach (TheoryTopic t in System.Enum.GetValues(typeof(TheoryTopic)))
                Assert.GreaterOrEqual(TheoryBank.OfTopic(t).Count, 3, $"topic {t}");
            Debug.Log($"[MASAR test] theory bank: {TheoryBank.All.Length} questions in {System.Enum.GetValues(typeof(TheoryTopic)).Length} topics");
        }

        [Test]
        public void TheoryTest_DrawsDistinctQuestionsFromEveryTopic_AndShufflesAnswers()
        {
            for (int seed = 1; seed <= 25; seed++)
            {
                var test = TheoryBank.Draw(seed);
                Assert.AreEqual(TheoryBank.TestLength, test.Items.Count);
                Assert.AreEqual(test.Items.Count, test.Items.Select(i => i.Question.Id).Distinct().Count(), "distinct");
                foreach (TheoryTopic t in System.Enum.GetValues(typeof(TheoryTopic)))
                    Assert.IsTrue(test.Items.Any(i => i.Question.Topic == t), $"seed {seed}: topic {t} missing");
                foreach (var it in test.Items)
                {
                    CollectionAssert.AreEquivalent(Enumerable.Range(0, it.Question.Options.Length), it.Order);
                    Assert.AreEqual(it.Question.Options[0], it.Shown(it.CorrectShown));
                }
            }
            // The right answer is not always in the same place
            var positions = TheoryBank.Draw(3).Items.Select(i => i.CorrectShown).Distinct().Count();
            Assert.Greater(positions, 1);
        }

        [Test]
        public void TheoryTest_PassMarkIs16Of20()
        {
            var test = TheoryBank.Draw(7);
            for (int i = 0; i < test.Items.Count; i++)
            {
                var it = test.Items[i];
                it.Chosen = i < 16 ? it.CorrectShown : (it.CorrectShown + 1) % it.Order.Length;
            }
            Assert.AreEqual(16, test.Score);
            Assert.IsTrue(test.Passed);
            var it15 = test.Items[15];
            it15.Chosen = (it15.CorrectShown + 1) % it15.Order.Length;
            Assert.AreEqual(15, test.Score);
            Assert.IsFalse(test.Passed);
        }

        // ------------------------------------------------------------------ marking

        [Test]
        public void FaultSheet_PassesOnlyWithoutSeriousFaultsAndWithinTheMinorLimit()
        {
            var road = new FaultSheet(Faults.RoadMaxMinor);
            for (int i = 0; i < Faults.RoadMaxMinor; i++) road.Add(FaultKind.NoSignalTurn, i, Vector3.zero, "");
            Assert.IsTrue(road.Passed, "10 minor faults pass the road test");
            road.Add(FaultKind.FollowingTooClose, 20, Vector3.zero, "");
            Assert.IsFalse(road.Passed, "11 do not");
            var one = new FaultSheet(Faults.RoadMaxMinor);
            one.Add(FaultKind.RedLight, 1, Vector3.zero, "");
            Assert.IsFalse(one.Passed, "a serious fault fails");
            Assert.AreEqual(FaultSeverity.Serious, Faults.Info(Faults.FromViolation(Masar.Game.Rules.Violation.Speeding)).Severity);
            Assert.AreEqual(FaultSeverity.Serious, Faults.Info(FaultKind.PedestrianNotWaited).Severity);
            Assert.AreEqual(FaultSeverity.Minor, Faults.Info(FaultKind.LaneDiscipline).Severity);
            var rb = new FaultSheet(Faults.YardMaxMinor);
            rb.Add(FaultKind.Rollback, 1, Vector3.zero, "1.2 m", null, FaultSeverity.Serious);
            Assert.IsFalse(rb.Passed, "a rollback marked serious fails");
        }

        // ------------------------------------------------------------------ indicators

        [Test]
        public void Indicator_CancelsAfterATurn_NotAfterALaneChange()
        {
            var c = new IndicatorCancel();
            // Lane change: 30° and back: stays on
            foreach (float a in new[] { 0f, 15f, 30f, 20f, 5f, 0f }) Assert.IsFalse(c.Step(1, a));
            // Right turn: 200° into the turn, then the wheel unwinds
            bool cancelled = false;
            foreach (float a in new[] { 40f, 120f, 200f, 150f, 60f, 25f, 10f }) cancelled |= c.Step(1, a);
            Assert.IsTrue(cancelled);
            // Turning the other way does not arm a right indicator
            c.Reset();
            foreach (float a in new[] { -150f, -200f, -40f, 0f }) Assert.IsFalse(c.Step(1, a));
            // A left indicator cancels after a left turn (negative angles)
            c.Reset();
            cancelled = false;
            foreach (float a in new[] { -100f, -180f, -60f, -10f }) cancelled |= c.Step(-1, a);
            Assert.IsTrue(cancelled);
        }

        // ------------------------------------------------------------------ yard

        [Test]
        public void DirectionCounter_CountsRealChangesNotRocking()
        {
            var d = new DirectionCounter();
            const float dt = 0.02f;
            for (int i = 0; i < 50; i++) d.Step(1f, dt);      // 1 m forward
            for (int i = 0; i < 50; i++) d.Step(-1f, dt);     // 1 m back
            for (int i = 0; i < 50; i++) d.Step(1f, dt);      // 1 m forward
            Assert.AreEqual(2, d.Changes);
            Assert.AreEqual(3, d.Movements);
            d.Reset();
            for (int k = 0; k < 10; k++) { for (int i = 0; i < 5; i++) d.Step(1f, dt); for (int i = 0; i < 5; i++) d.Step(-1f, dt); }   // 10 cm each way
            Assert.AreEqual(0, d.Changes, "rocking on the brakes is not a correction");
        }

        [Test]
        public void RollbackMeter_MeasuresTheWorstRollBeforeTheCarClimbsAway()
        {
            var r = new RollbackMeter();
            r.Begin(10f);
            foreach (float z in new[] { 10f, 9.9f, 9.62f, 9.7f, 10.5f, 11.0f }) r.Step(z);
            Assert.IsFalse(r.Finished);
            r.Step(11.6f);
            Assert.IsTrue(r.Finished);
            Assert.AreEqual(0.38f, r.Max, 1e-4f);
            Assert.Greater(r.Max, RollbackMeter.Minor);
            Assert.Less(r.Max, RollbackMeter.Serious);
        }

        [Test]
        public void SlalomGates_AlternateSides_StartingWithTheConeOnTheRight()
        {
            var xs = new[] { 0f, 9f, 18f };
            var g = new SlalomGates(xs, 0f);
            float prev = -10f;
            // Weave: north (+1.5) at cone 0, south at cone 1, north at cone 2
            foreach (var (x, z) in new[] { (-1f, 1.5f), (0.5f, 1.5f), (8f, -1.5f), (9.5f, -1.5f), (17f, 1.5f), (18.5f, 1.5f) })
            {
                var res = g.Step(prev, new Vector2(x, z));
                if (x > 0f && prev < 0f || x > 9f && prev < 9f || x > 18f && prev < 18f) Assert.AreEqual(SlalomGates.Result.Passed, res, $"at x {x}");
                prev = x;
            }
            Assert.IsTrue(g.Done);
            var straight = new SlalomGates(xs, 0f);
            Assert.AreEqual(SlalomGates.Result.Missed, straight.Step(-1f, new Vector2(0.5f, 0.1f)), "over the cone");
            var wrong = new SlalomGates(xs, 0f);
            Assert.AreEqual(SlalomGates.Result.Missed, wrong.Step(-1f, new Vector2(0.5f, -1.5f)), "first cone on the left");
        }

        [Test]
        public void Parking_JudgesInsideUntidyAndFailed()
        {
            var fp = new CarFootprint { Front = 2.4f, Rear = 2.3f, HalfWidth = 0.9f };
            var bay = new Rect(0f, 0f, 2.7f, 5.5f);
            var corners = new Vector2[4];
            Vector2 centre = new Vector2(1.35f, 2.75f + 0.05f);   // footprint centre in the bay (origin 5 cm behind)
            fp.Corners(centre, Vector2.down, corners);
            Assert.AreEqual(YardJudge.Parking.Good, YardJudge.JudgeParking(bay, corners, 0f, out _));
            fp.Corners(centre + new Vector2(0.62f, 0f), Vector2.down, corners);   // 0.17 m over the side line
            Assert.AreEqual(YardJudge.Parking.Untidy, YardJudge.JudgeParking(bay, corners, 0f, out _));
            fp.Corners(centre + new Vector2(0.95f, 0f), Vector2.down, corners);   // 0.5 m over
            Assert.AreEqual(YardJudge.Parking.Failed, YardJudge.JudgeParking(bay, corners, 0f, out _));
            fp.Corners(centre, Vector2.down, corners);
            Assert.AreEqual(YardJudge.Parking.Untidy, YardJudge.JudgeParking(bay, corners, 9f, out _));
            Assert.AreEqual(YardJudge.Parking.Failed, YardJudge.JudgeParking(bay, corners, 20f, out _));
            // Kerb gap: a car facing north with its right side 0.25 m from a kerb at x = 3
            fp.Corners(new Vector2(3f - 0.25f - 0.9f, 0f), Vector2.up, corners);
            Assert.AreEqual(0.25f, YardJudge.KerbGap(corners, 3f), 1e-4f);
            Assert.AreEqual(9f, YardJudge.AxisAngle(new Vector2(Mathf.Sin(9f * Mathf.Deg2Rad), -Mathf.Cos(9f * Mathf.Deg2Rad)), Vector2.up), 1e-3f);
        }

        [Test]
        public void YardLayout_ExercisesFitOnThePadAndTheRampIsTenPercent()
        {
            Assert.AreEqual(0.10f, YardLayout.Grade, 1e-4f);
            Assert.AreEqual(YardLayout.RampHeight, YardLayout.RampY((YardLayout.RampTopZ0 + YardLayout.RampTopZ1) * 0.5f), 1e-4f);
            for (int i = 0; i < YardLayout.ExerciseCount; i++)
            {
                var p = YardLayout.StartPosition((YardExercise)i);
                Assert.That(p.x, Is.InRange(YardLayout.PadMinX + 3f, YardLayout.PadMaxX - 3f), ((YardExercise)i).ToString());
                Assert.That(p.z, Is.InRange(YardLayout.PadMinZ + 3f, YardLayout.PadMaxZ - 3f), ((YardExercise)i).ToString());
            }
            var bay = YardLayout.TargetBayRect;
            Assert.AreEqual(2.7f, bay.width, 1e-4f);
            Assert.AreEqual(7.0f, YardLayout.ParallelRect.height, 1e-4f);
        }

        // ------------------------------------------------------------------ road

        /// <summary>
        /// A small graph: two parallel northbound lanes (right 0, left 1) into a signalized junction at
        /// (0, 100), with a straight connector from each, a right turn from the right lane and a left turn
        /// from the left lane, onto long exit roads.
        /// </summary>
        static CityGraph CrossJunction()
        {
            var g = ScriptableObject.CreateInstance<CityGraph>();
            var pts = new List<Vector3>();
            var lanes = new List<CityGraph.Lane>();
            var next = new List<int>();
            int AddLane(Vector3 a, Vector3 b, int junction, byte turn)
            {
                var l = new CityGraph.Lane { pointStart = pts.Count, pointCount = 2, length = Vector3.Distance(a, b), speed = 16f, junction = junction, turn = turn };
                pts.Add(a); pts.Add(b);
                lanes.Add(l);
                return lanes.Count - 1;
            }
            int inR = AddLane(new Vector3(1.75f, 0, 0), new Vector3(1.75f, 0, 95), -1, 0);
            int inL = AddLane(new Vector3(5.25f, 0, 0), new Vector3(5.25f, 0, 95), -1, 0);   // the left lane of a road heading north is... see below
            // Exit roads (600 m, no further lanes)
            int northR = AddLane(new Vector3(1.75f, 0, 105), new Vector3(1.75f, 0, 705), -1, 0);
            int northL = AddLane(new Vector3(5.25f, 0, 105), new Vector3(5.25f, 0, 705), -1, 0);
            int east = AddLane(new Vector3(10f, 0, 98), new Vector3(610f, 0, 98), -1, 0);
            int west = AddLane(new Vector3(-6f, 0, 102), new Vector3(-606f, 0, 102), -1, 0);
            int cStraightR = AddLane(new Vector3(1.75f, 0, 95), new Vector3(1.75f, 0, 105), 0, 0);
            int cStraightL = AddLane(new Vector3(5.25f, 0, 95), new Vector3(5.25f, 0, 105), 0, 0);
            int cRight = AddLane(new Vector3(5.25f, 0, 95), new Vector3(10f, 0, 98), 0, 1);
            int cLeft = AddLane(new Vector3(1.75f, 0, 95), new Vector3(-6f, 0, 102), 0, 2);
            var arr = lanes.ToArray();
            void Next(int lane, params int[] ns) { arr[lane].nextStart = next.Count; arr[lane].nextCount = ns.Length; next.AddRange(ns); }
            // Heading north, +X is to the right: inL (x 5.25) is the right-hand lane, inR (x 1.75) the left-hand one
            Next(inL, cStraightL, cRight);
            Next(inR, cStraightR, cLeft);
            Next(cStraightR, northR); Next(cStraightL, northL); Next(cRight, east); Next(cLeft, west);
            g.points = pts.ToArray();
            g.lanes = arr;
            g.next = next.ToArray();
            g.junctions = new[] { new CityGraph.Junction { position = new Vector3(3f, 0, 100), signal = true, greenTime = 20f } };
            return g;
        }

        [Test]
        public void RoutePlanner_GroupsLanesAndPlansAnInstructedJunction()
        {
            var g = CrossJunction();
            var planner = new RoutePlanner(g);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, planner.Group(0), "the two approach lanes are one road");
            CollectionAssert.AreEquivalent(new[] { 2, 3 }, planner.Group(2), "so are the two exit lanes north");
            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 40; seed++)
            {
                var steps = planner.Plan(0, 10f, seed, 1, switchLanes: true, minLength: 0f);
                Assert.AreEqual(1, steps.Count, $"seed {seed}");
                var st = steps[0];
                Assert.IsFalse(st.Silent);
                Assert.IsTrue(st.Signalized);
                Assert.Contains(st.ExitLane, st.ExitGroup.ToList());
                Assert.IsTrue(st.ApproachGroup.Contains(0) && st.ApproachGroup.Contains(1));
                // A right turn is planned from the right-hand lane, a left turn from the left-hand one
                if (st.Turn == 1) Assert.AreEqual(1, st.ApproachLane);
                if (st.Turn == 2) Assert.AreEqual(0, st.ApproachLane);
                seen.Add(st.Turn);
            }
            CollectionAssert.IsSupersetOf(seen, new[] { 0, 1, 2 }, "straight, right and left all occur");
            // Kept to its lane (the QA autopilot), the left lane never plans a right turn
            for (int seed = 1; seed <= 20; seed++)
                Assert.AreNotEqual(1, planner.Plan(0, 10f, seed, 1, switchLanes: false, minLength: 0f)[0].Turn);
        }

        [Test]
        public void RouteStep_InstructionText()
        {
            var st = new RouteStep { Turn = 2, Signalized = true };
            Assert.AreEqual("In 80 m, turn left at the lights", st.Instruction(83f));
            Assert.AreEqual("Turn left at the lights", st.Instruction(20f));
            st.Turn = 0; st.Signalized = false;
            Assert.AreEqual("Go straight on at the junction", st.Instruction(10f));
        }
    }
}
