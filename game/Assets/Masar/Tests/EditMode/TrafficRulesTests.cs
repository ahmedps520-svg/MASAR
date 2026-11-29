using Masar.Game.Rules;
using NUnit.Framework;

namespace Masar.Tests
{
    /// <summary>
    /// The traffic-rule detectors (M4-2), fed with made-up samples. Each violation must be reported
    /// once when it starts, not every frame, and only past the thresholds the law and the game set.
    /// </summary>
    public class TrafficRulesTests
    {
        const float Dt = 1f / 50f;

        [TestCase(60f, 65f, false)]     // within 10 km/h: not fined on roads up to 120 km/h
        [TestCase(60f, 70f, false)]
        [TestCase(60f, 71f, true)]
        [TestCase(140f, 145f, false)]   // 140 km/h roads: fined from more than 5 km/h over
        [TestCase(140f, 146f, true)]
        public void Speeding_FinedOnlyPastTheTolerance(float limit, float speed, bool fined)
        {
            Assert.That(TrafficRules.SpeedingFine(limit, speed - limit, out _, out _), Is.EqualTo(fined));
        }

        [TestCase(60f, 75f, 150, 300)]    // Table 8, roads up to 120 km/h
        [TestCase(60f, 85f, 300, 500)]
        [TestCase(60f, 95f, 800, 1000)]
        [TestCase(60f, 105f, 1200, 1500)]
        [TestCase(60f, 125f, 1500, 2000)]
        [TestCase(140f, 152f, 800, 1000)] // Table 8, 140 km/h roads
        public void Speeding_FineBandsMatchTable8(float limit, float speed, int min, int max)
        {
            Assert.That(TrafficRules.SpeedingFine(limit, speed - limit, out int a, out int b), Is.True);
            Assert.That(a, Is.EqualTo(min));
            Assert.That(b, Is.EqualTo(max));
        }

        [Test]
        public void Speeding_ReportedOncePerEpisode()
        {
            var d = new SpeedingDetector();
            int reports = 0;
            // 1 s over: too short
            for (int i = 0; i < 50; i++) if (d.Step(Dt, 80f, 60f)) reports++;
            Assert.That(reports, Is.EqualTo(0));
            for (int i = 0; i < 50; i++) d.Step(Dt, 55f, 60f);
            // 10 s over: one report, and the peak is kept
            for (int i = 0; i < 500; i++) if (d.Step(Dt, i < 250 ? 80f : 92f, 60f)) reports++;
            Assert.That(reports, Is.EqualTo(1));
            Assert.That(d.PeakOverKmh, Is.EqualTo(32f).Within(0.01f));
            // a short dip under the limit does not start a new episode
            for (int i = 0; i < 50; i++) d.Step(Dt, 60f, 60f);
            for (int i = 0; i < 200; i++) if (d.Step(Dt, 80f, 60f)) reports++;
            Assert.That(reports, Is.EqualTo(1));
            // 3 s within the limit ends it; speeding again is a new report
            for (int i = 0; i < 160; i++) d.Step(Dt, 60f, 60f);
            for (int i = 0; i < 200; i++) if (d.Step(Dt, 80f, 60f)) reports++;
            Assert.That(reports, Is.EqualTo(2));
        }

        [Test]
        public void RedLight_OnlyWhenCrossingTheLineOnRed()
        {
            var d = new RedLightDetector();
            // approach on green, cross: nothing
            Assert.That(Run(d, 4, red: false), Is.EqualTo(0));
            // approach and cross on red: one report
            Assert.That(Run(d, 5, red: true), Is.EqualTo(1));
            // stop before the line on red, never cross: nothing
            int n = 0;
            for (float x = 30f; x > 1.5f; x -= 0.3f) if (d.Step(6, x, true)) n++;
            for (int i = 0; i < 100; i++) if (d.Step(6, 1.5f, true)) n++;
            Assert.That(n, Is.EqualTo(0));
            // a car that appears past the line (lane change, teleport) is not counted
            Assert.That(d.Step(7, -2f, true), Is.False);
        }

        static int Run(RedLightDetector d, int lane, bool red)
        {
            int n = 0;
            for (float x = 30f; x > -6f; x -= 0.4f) if (d.Step(lane, x, red)) n++;
            d.Step(-1, float.MaxValue, false);
            return n;
        }

        [Test]
        public void WrongWay_NeedsTwoSecondsAtSpeed()
        {
            var d = new SustainedDetector(2f, 3f, 2f);
            int n = 0;
            for (int i = 0; i < 90; i++) if (d.Step(Dt, true, 8f)) n++;      // 1.8 s
            Assert.That(n, Is.EqualTo(0));
            for (int i = 0; i < 20; i++) if (d.Step(Dt, true, 8f)) n++;      // past 2 s
            Assert.That(n, Is.EqualTo(1));
            for (int i = 0; i < 500; i++) if (d.Step(Dt, true, 8f)) n++;     // still going: no repeat
            Assert.That(n, Is.EqualTo(1));
            var slow = new SustainedDetector(2f, 3f, 2f);
            for (int i = 0; i < 500; i++) if (slow.Step(Dt, true, 1f)) n++;  // manoeuvring at walking pace
            Assert.That(n, Is.EqualTo(1));
        }

        [Test]
        public void Impacts_ThresholdsAndCooldown()
        {
            var c = new ImpactClassifier();
            Assert.That(c.Classify(ImpactClassifier.Kind.Property, 1, 1.5f, 0f, out _), Is.False, "a scrape on a wall");
            Assert.That(c.Classify(ImpactClassifier.Kind.Property, 1, 3f, 1f, out var v1), Is.True);
            Assert.That(v1, Is.EqualTo(Violation.Collision));
            Assert.That(c.Classify(ImpactClassifier.Kind.Property, 1, 3f, 2f, out _), Is.False, "same wall, same impact");
            Assert.That(c.Classify(ImpactClassifier.Kind.Vehicle, 2, 1.2f, 2f, out _), Is.True);
            Assert.That(c.Classify(ImpactClassifier.Kind.Pedestrian, 3, 0.8f, 2f, out var v2), Is.True);
            Assert.That(v2, Is.EqualTo(Violation.PedestrianHit));
            Assert.That(c.Classify(ImpactClassifier.Kind.Property, 1, 3f, 10f, out _), Is.True, "a new impact later");
        }

        [Test]
        public void EveryRule_HasASource()
        {
            foreach (Violation v in System.Enum.GetValues(typeof(Violation)))
            {
                var r = TrafficRules.Get(v);
                Assert.That(r.Source, Does.StartWith("Traffic Law"), v.ToString());
                Assert.That(r.Arabic, Is.Not.Empty, v.ToString());
            }
        }
    }
}
