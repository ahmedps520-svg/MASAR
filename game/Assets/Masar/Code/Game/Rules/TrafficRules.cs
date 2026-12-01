using System.Collections.Generic;
using UnityEngine;

namespace Masar.Game.Rules
{
    /// <summary>Violations the game detects (M4-2). The base for the driving school's scoring (Month 5).</summary>
    public enum Violation { Speeding, RedLight, WrongWay, NoHeadlights, Collision, PedestrianHit }

    /// <summary>One rule: what the driver did wrong and where the Saudi Traffic Law says so.</summary>
    public readonly struct Rule
    {
        public readonly Violation Id;
        private readonly string _title, _source;   // English; shown through Loc
        public readonly string Arabic;     // the law's own wording
        /// <summary>Shown on screen, in the UI language.</summary>
        public string Title => Loc.T(_title);
        /// <summary>Article / table of the Traffic Law, in the UI language.</summary>
        public string Source => Loc.T(_source);
        public readonly int FineMin, FineMax;   // SAR, 0 = no fixed fine in the law

        public Rule(Violation id, string title, string arabic, string source, int min, int max)
        { Id = id; _title = title; Arabic = arabic; _source = source; FineMin = min; FineMax = max; }

        public string FineText => TrafficRules.FineText(FineMin, FineMax);
    }

    /// <summary>
    /// Rule data from the Saudi Traffic Law (نظام المرور, Royal Decree M/85 of 26/10/1428H) as published
    /// by the Bureau of Experts at the Council of Ministers (laws.boe.gov.sa, read 2026-11-29). Every
    /// figure is cited in docs/research/TRAFFIC_RULES.md. Fines are what Article 68 sets for each
    /// violations table: tables 1–4 from the original 1428H text, tables 5–7 as added by M/70 (1437H);
    /// speeding is fined by how far over the limit (Table 8, added by M/115, 1439H). M/115 also amended
    /// Article 68 in a scanned decree that was not read, and the Ministry of Interior may publish newer
    /// amounts: recheck before release.
    /// </summary>
    public static class TrafficRules
    {
        static readonly Dictionary<Violation, Rule> Rules = new Dictionary<Violation, Rule>
        {
            [Violation.Speeding] = new Rule(Violation.Speeding, Loc.Key("Speeding"),
                "تجاوز السرعة المحددة", Loc.Key("Traffic Law, Table 8 (M/115, 1439H)"), 150, 2000),
            [Violation.RedLight] = new Rule(Violation.RedLight, Loc.Key("Ran a red light"),
                "تجاوز إشارة المرور الضوئية أثناء الضوء الأحمر", Loc.Key("Traffic Law, Table 6; Article 68 (6)"), 3000, 6000),
            [Violation.WrongWay] = new Rule(Violation.WrongWay, Loc.Key("Driving against the traffic"),
                "قيادة المركبة بالاتجاه المعاكس لحركة السير", Loc.Key("Traffic Law, Table 1; Article 68 (1)"), 500, 900),
            [Violation.NoHeadlights] = new Rule(Violation.NoHeadlights, Loc.Key("No headlights in poor visibility"),
                "عدم استخدام الأنوار اللازمة عند السير أو في الأحوال الجوية التي تكون فيها الرؤية غير واضحة",
                Loc.Key("Traffic Law, Table 1; Article 68 (1)"), 500, 900),
            [Violation.Collision] = new Rule(Violation.Collision, Loc.Key("Traffic accident"),
                "حادث مروري", Loc.Key("Traffic Law, Article 2 (40), Article 63"), 0, 0),
            [Violation.PedestrianHit] = new Rule(Violation.PedestrianHit, Loc.Key("Hit a pedestrian (serious accident)"),
                "حادث مروري جسيم", Loc.Key("Traffic Law, Article 2 (40 b), Article 62"), 0, 10000),
        };

        public static Rule Get(Violation v) => Rules[v];

        /// <summary>"SAR 3,000–6,000", "up to SAR 10,000", or "" when the law sets no fixed fine (in the UI language).</summary>
        public static string FineText(int min, int max) =>
            max <= 0 ? "" : min <= 0 ? Loc.F("up to SAR {0:N0}", max) : min == max ? Loc.F("SAR {0:N0}", min) : Loc.F("SAR {0:N0}–{1:N0}", min, max);

        /// <summary>
        /// Speeding fine band from Table 8. Roads with a limit of 120 km/h or less: fined from more than
        /// 10 km/h over. Roads with a 140 km/h limit: from more than 5 km/h over. Returns false if the
        /// excess is not fined.
        /// </summary>
        public static bool SpeedingFine(float limitKmh, float overKmh, out int min, out int max)
        {
            min = max = 0;
            if (limitKmh > 120.5f)
            {
                if (overKmh <= 5f) return false;
                if (overKmh <= 10f) { min = 300; max = 500; }
                else if (overKmh <= 20f) { min = 800; max = 1000; }
                else if (overKmh <= 30f) { min = 1200; max = 1500; }
                else { min = 1500; max = 2000; }
                return true;
            }
            if (overKmh <= 10f) return false;
            if (overKmh <= 20f) { min = 150; max = 300; }
            else if (overKmh <= 30f) { min = 300; max = 500; }
            else if (overKmh <= 40f) { min = 800; max = 1000; }
            else if (overKmh <= 50f) { min = 1200; max = 1500; }
            else { min = 1500; max = 2000; }
            return true;
        }

        /// <summary>The smallest excess that is fined on a road with this limit.</summary>
        public static float SpeedingTolerance(float limitKmh) => limitKmh > 120.5f ? 5f : 10f;
    }

    // ---------------------------------------------------------------------------------------------
    // Detectors: plain state machines fed once per physics step by ViolationMonitor, so each rule can
    // be tested without a scene. Each reports a violation once when it starts, and is ready again only
    // after the driver has stopped doing it for a while (one report per episode, not per frame).
    // ---------------------------------------------------------------------------------------------

    /// <summary>Over the limit by more than the fined tolerance for 2 s. The episode ends after 3 s back within it.</summary>
    public sealed class SpeedingDetector
    {
        public const float Hold = 2f, Release = 3f;
        float _over, _under;
        public bool Active { get; private set; }
        /// <summary>Largest excess (km/h) and the limit during the current or last episode.</summary>
        public float PeakOverKmh { get; private set; }
        public float LimitKmh { get; private set; }

        public bool Step(float dt, float speedKmh, float limitKmh)
        {
            if (limitKmh <= 0f) { _over = 0f; return false; }
            float over = speedKmh - limitKmh;
            bool fined = over > TrafficRules.SpeedingTolerance(limitKmh);
            if (Active)
            {
                if (over > PeakOverKmh) { PeakOverKmh = over; LimitKmh = limitKmh; }
                _under = fined ? 0f : _under + dt;
                if (_under >= Release) Active = false;
                return false;
            }
            _over = fined ? _over + dt : 0f;
            if (_over < Hold) return false;
            Active = true; _under = 0f; PeakOverKmh = over; LimitKmh = limitKmh;
            return true;
        }
    }

    /// <summary>Crossing the stop line of a signalized approach while its light is red (amber is not fined).</summary>
    public sealed class RedLightDetector
    {
        float _lastDist = float.MaxValue;
        int _approach = -1;

        /// <param name="approach">The lane the car is on before the junction (-1 = none).</param>
        /// <param name="distToStopLine">Signed distance to that lane's stop line (negative = past it).</param>
        public bool Step(int approach, float distToStopLine, bool red)
        {
            bool crossed = approach >= 0 && approach == _approach && _lastDist > 0f && distToStopLine <= 0f && _lastDist < 8f;
            _approach = approach;
            _lastDist = approach >= 0 ? distToStopLine : float.MaxValue;
            return crossed && red;
        }
    }

    /// <summary>Moving against the direction of every lane under the car for 2 s at over 7 km/h.</summary>
    public sealed class SustainedDetector
    {
        readonly float _hold, _release, _minSpeed;
        float _on, _off;
        public bool Active { get; private set; }

        public SustainedDetector(float hold, float release, float minSpeedMs) { _hold = hold; _release = release; _minSpeed = minSpeedMs; }

        public bool Step(float dt, bool condition, float speedMs)
        {
            bool on = condition && speedMs > _minSpeed;
            if (Active)
            {
                _off = on ? 0f : _off + dt;
                if (_off >= _release) Active = false;
                return false;
            }
            _on = on ? _on + dt : 0f;
            if (_on < _hold) return false;
            Active = true; _off = 0f;
            return true;
        }
    }

    /// <summary>
    /// Impacts: a pedestrian at any speed over 0.5 m/s, another vehicle over 1 m/s, anything else
    /// (buildings, poles, barriers) over 2 m/s. The same object counts once per 4 s.
    /// </summary>
    public sealed class ImpactClassifier
    {
        public const float Cooldown = 4f;
        readonly Dictionary<int, float> _last = new Dictionary<int, float>();

        public enum Kind { Pedestrian, Vehicle, Property }

        public bool Classify(Kind kind, int objectId, float relativeSpeed, float time, out Violation v)
        {
            v = kind == Kind.Pedestrian ? Violation.PedestrianHit : Violation.Collision;
            float min = kind == Kind.Pedestrian ? 0.5f : kind == Kind.Vehicle ? 1f : 2f;
            if (relativeSpeed < min) return false;
            if (_last.TryGetValue(objectId, out float t) && time - t < Cooldown) { _last[objectId] = time; return false; }
            _last[objectId] = time;
            return true;
        }
    }
}
