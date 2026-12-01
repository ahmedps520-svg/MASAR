using System.Collections.Generic;
using Masar.World.Traffic;
using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>One junction the road-test route passes through.</summary>
    public sealed class RouteStep
    {
        public int Junction;
        /// <summary>0 straight on, 1 right, 2 left, 3 U-turn (as CityGraph connectors).</summary>
        public int Turn;
        /// <summary>No other way to go at this junction: no instruction is given.</summary>
        public bool Silent;
        public bool Signalized;
        public int ApproachLane, Connector, ExitLane;
        /// <summary>The lanes of the approach road and of the exit road (all lanes of that road and direction).</summary>
        public HashSet<int> ApproachGroup = new HashSet<int>(), ExitGroup = new HashSet<int>();
        /// <summary>Road lanes between the previous junction and this one (and their neighbours).</summary>
        public HashSet<int> Corridor = new HashSet<int>();
        /// <summary>The approach's stop line (end of the approach lane).</summary>
        public Vector3 StopLine;
        /// <summary>Route length from the start to this step's stop line (m).</summary>
        public float At;

        /// <summary>The examiner's direction for this step, in the UI language: "In 80 m, turn left at the lights".</summary>
        public string Instruction(float distance)
        {
            if (distance > 25f)
            {
                int d = Mathf.RoundToInt(distance / 10f) * 10;
                switch (Turn)
                {
                    case 1: return Signalized ? Loc.F("In {0} m, turn right at the lights", d) : Loc.F("In {0} m, turn right at the junction", d);
                    case 2: return Signalized ? Loc.F("In {0} m, turn left at the lights", d) : Loc.F("In {0} m, turn left at the junction", d);
                    case 3: return Signalized ? Loc.F("In {0} m, make a U-turn at the lights", d) : Loc.F("In {0} m, make a U-turn at the junction", d);
                    default: return Signalized ? Loc.F("In {0} m, go straight on at the lights", d) : Loc.F("In {0} m, go straight on at the junction", d);
                }
            }
            switch (Turn)
            {
                case 1: return Signalized ? Loc.T("Turn right at the lights") : Loc.T("Turn right at the junction");
                case 2: return Signalized ? Loc.T("Turn left at the lights") : Loc.T("Turn left at the junction");
                case 3: return Signalized ? Loc.T("Make a U-turn at the lights") : Loc.T("Make a U-turn at the junction");
                default: return Signalized ? Loc.T("Go straight on at the lights") : Loc.T("Go straight on at the junction");
            }
        }

        public string Arrow => Turn == 1 ? "→" : Turn == 2 ? "←" : Turn == 3 ? "↶" : "↑";
    }

    /// <summary>
    /// Plans road-test routes on a city lane graph (M5-4). It walks the graph from the car's lane:
    /// through junctions it picks the exit (straight on, right, left, now and then a U-turn) at
    /// random with weights, never into a road that dead-ends within 400 m, until enough instructed
    /// junctions are behind it. Lanes of the same road and direction form a group, so any lane of the
    /// right road counts as following the route; whether the turn was made from the right lane is
    /// marked separately. Pure logic on the graph, tested with a small graph in EditMode.
    /// </summary>
    public sealed class RoutePlanner
    {
        readonly CityGraph _g;
        readonly Dictionary<long, List<int>> _startGrid = new Dictionary<long, List<int>>();
        readonly Dictionary<int, HashSet<int>> _groups = new Dictionary<int, HashSet<int>>();
        readonly Dictionary<int, bool> _deadEnd = new Dictionary<int, bool>();
        const float GroupReach = 14f, Cell = 20f;

        public RoutePlanner(CityGraph g)
        {
            _g = g;
            for (int i = 0; i < g.lanes.Length; i++)
            {
                if (g.lanes[i].junction >= 0) continue;
                var p = g.points[g.lanes[i].pointStart];
                long k = Key(p);
                if (!_startGrid.TryGetValue(k, out var list)) _startGrid[k] = list = new List<int>(4);
                list.Add(i);
            }
        }

        static long Key(Vector3 p) => ((long)Mathf.FloorToInt(p.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(p.z / Cell);

        Vector3 Start(int lane) => _g.points[_g.lanes[lane].pointStart];
        Vector3 End(int lane) { var l = _g.lanes[lane]; return _g.points[l.pointStart + l.pointCount - 1]; }
        Vector3 Dir(int lane) { var d = End(lane) - Start(lane); d.y = 0f; return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward; }

        /// <summary>The road lanes of the same road and direction as this one (itself included).</summary>
        public HashSet<int> Group(int lane)
        {
            if (_groups.TryGetValue(lane, out var g)) return g;
            g = new HashSet<int> { lane };
            if (_g.lanes[lane].junction < 0)
            {
                Vector3 s = Start(lane), e = End(lane), d = Dir(lane);
                int cx = Mathf.FloorToInt(s.x / Cell), cz = Mathf.FloorToInt(s.z / Cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!_startGrid.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out var list)) continue;
                        foreach (int o in list)
                        {
                            if (o == lane) continue;
                            if (Vector3.Distance(Start(o), s) > GroupReach || Vector3.Distance(End(o), e) > GroupReach) continue;
                            if (Vector3.Dot(Dir(o), d) < 0.9f || Mathf.Abs(Start(o).y - s.y) > 2f) continue;
                            g.Add(o);
                        }
                    }
            }
            _groups[lane] = g;
            return g;
        }

        /// <summary>True if every path from this lane ends within the distance.</summary>
        public bool DeadEnd(int lane, float within, int depth = 0)
        {
            if (depth == 0 && _deadEnd.TryGetValue(lane, out bool cached)) return cached;
            var l = _g.lanes[lane];
            bool dead;
            if (l.length >= within) dead = false;
            else if (l.nextCount == 0) dead = true;
            else if (depth > 14) dead = false;
            else
            {
                dead = true;
                for (int k = 0; k < l.nextCount && dead; k++)
                    if (!DeadEnd(_g.next[l.nextStart + k], within - l.length, depth + 1)) dead = false;
            }
            if (depth == 0) _deadEnd[lane] = dead;
            return dead;
        }

        struct Option { public int From, Connector, Exit, Turn; }

        /// <summary>
        /// Plans a route from a road lane. <paramref name="instructed"/>: junctions with a choice to
        /// pass through; <paramref name="switchLanes"/>: the route may use any lane of the approach road
        /// for a turn (players); false keeps to the lane it walks (the autopilot in QA runs, which does
        /// not change lanes).
        /// </summary>
        public List<RouteStep> Plan(int startLane, float startS, int seed, int instructed, bool switchLanes, float minLength = 1500f)
        {
            var rnd = new System.Random(seed);
            var steps = new List<RouteStep>();
            if (startLane < 0 || startLane >= _g.lanes.Length) return steps;
            int lane = startLane;
            float walked = _g.lanes[lane].length - startS;
            var corridor = new HashSet<int>(Group(lane));
            int told = 0, uTurns = 0, straightRun = 0;
            var options = new List<Option>();
            for (int guard = 0; guard < 600; guard++)
            {
                var l = _g.lanes[lane];
                if (l.nextCount == 0) break;
                // Options at the end of this lane (and of its neighbours, for turns)
                options.Clear();
                var froms = switchLanes ? Group(lane) : new HashSet<int> { lane };
                foreach (int a in froms)
                {
                    var la = _g.lanes[a];
                    for (int k = 0; k < la.nextCount; k++)
                    {
                        int c = _g.next[la.nextStart + k];
                        var lc = _g.lanes[c];
                        if (lc.junction < 0) continue;
                        if (lc.nextCount == 0) continue;
                        options.Add(new Option { From = a, Connector = c, Exit = _g.next[lc.nextStart], Turn = lc.turn });
                    }
                }
                if (options.Count == 0)
                {
                    // Not a junction: the road goes on (a direct continuation or a short connector between two ways)
                    int nxt = -1;
                    for (int k = 0; k < l.nextCount && nxt < 0; k++)
                    {
                        int c = _g.next[l.nextStart + k];
                        if (!DeadEnd(c, 400f)) nxt = c;
                    }
                    if (nxt < 0) nxt = _g.next[l.nextStart];
                    if (_g.lanes[nxt].junction >= 0) break;   // a junction connector with no exit: stop here
                    lane = nxt;
                    walked += _g.lanes[lane].length;
                    foreach (int x in Group(lane)) corridor.Add(x);
                    continue;
                }
                // Distinct exits (by exit road), each with the options that reach it
                var exits = new List<List<Option>>();
                foreach (var o in options)
                {
                    if (DeadEnd(o.Exit, 400f)) continue;
                    bool placed = false;
                    foreach (var grp in exits)
                        if (Group(grp[0].Exit).Contains(o.Exit)) { grp.Add(o); placed = true; break; }
                    if (!placed) exits.Add(new List<Option> { o });
                }
                if (exits.Count == 0) break;
                // Weights: straight on is common; turns make the test; two straights in a row make a turn likelier
                float total = 0f;
                var w = new float[exits.Count];
                for (int i = 0; i < exits.Count; i++)
                {
                    int t = exits[i][0].Turn;
                    float wt = t == 0 ? (straightRun >= 2 ? 0.35f : 1f) : t == 3 ? (uTurns == 0 && told > 1 ? 0.25f : 0f) : 0.85f;
                    // Keep to the walked lane when it can make the move (fewer lane changes asked of the driver)
                    w[i] = wt; total += wt;
                }
                if (total <= 0f) { for (int i = 0; i < w.Length; i++) w[i] = 1f; total = w.Length; }
                float r = (float)rnd.NextDouble() * total;
                int pick = exits.Count - 1;
                for (int i = 0; i < exits.Count; i++) { r -= w[i]; if (r <= 0f) { pick = i; break; } }
                var chosen = exits[pick][0];
                foreach (var o in exits[pick]) if (o.From == lane) { chosen = o; break; }
                var jl = _g.lanes[chosen.Connector];
                var step = new RouteStep
                {
                    Junction = jl.junction,
                    Turn = chosen.Turn,
                    Silent = exits.Count == 1,
                    Signalized = _g.junctions[jl.junction].signal,
                    ApproachLane = chosen.From,
                    Connector = chosen.Connector,
                    ExitLane = chosen.Exit,
                    StopLine = End(chosen.From),
                    At = walked,
                };
                foreach (int x in Group(chosen.From)) step.ApproachGroup.Add(x);
                foreach (int x in Group(chosen.Exit)) step.ExitGroup.Add(x);
                foreach (int x in corridor) step.Corridor.Add(x);
                steps.Add(step);
                if (!step.Silent) { told++; straightRun = step.Turn == 0 ? straightRun + 1 : 0; if (step.Turn == 3) uTurns++; }
                lane = chosen.Exit;
                walked += jl.length + _g.lanes[lane].length;
                corridor.Clear();
                foreach (int x in Group(lane)) corridor.Add(x);
                if (told >= instructed && walked >= minLength) break;
            }
            return steps;
        }

        /// <summary>Route length up to the last step's exit (m).</summary>
        public float Length(List<RouteStep> steps) => steps.Count == 0 ? 0f : steps[steps.Count - 1].At + _g.lanes[steps[steps.Count - 1].Connector].length;

        /// <summary>The road lane nearest a point and aligned with a heading (within 6 m), and the arc length there.</summary>
        public int NearestLane(Vector3 p, Vector3 heading, out float s)
        {
            s = 0f;
            int best = -1; float bestD = 6f;
            heading.y = 0f; heading.Normalize();
            for (int i = 0; i < _g.lanes.Length; i++)
            {
                var l = _g.lanes[i];
                if (l.junction >= 0) continue;
                float acc = 0f;
                int end = l.pointStart + l.pointCount - 1;
                for (int k = l.pointStart; k < end; k++)
                {
                    Vector3 a = _g.points[k], b = _g.points[k + 1], ab = b - a;
                    float len = ab.magnitude;
                    if (len < 1e-3f) continue;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / (len * len));
                    Vector3 q = a + ab * t, d = p - q;
                    if (Mathf.Abs(d.y) < 2.5f)
                    {
                        d.y = 0f;
                        float dist = d.magnitude;
                        if (dist < bestD && Vector3.Dot(new Vector3(ab.x, 0f, ab.z).normalized, heading) > 0.6f) { bestD = dist; best = i; s = acc + t * len; }
                    }
                    acc += len;
                }
            }
            return best;
        }
    }
}
