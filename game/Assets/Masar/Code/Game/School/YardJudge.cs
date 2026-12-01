using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>
    /// The car's footprint on the ground (from its colliders): how far its body reaches ahead of and
    /// behind its origin, and its half width. Corners are on the XZ plane (x, z).
    /// </summary>
    public struct CarFootprint
    {
        public float Front, Rear, HalfWidth;

        public float Length => Front + Rear;

        public static CarFootprint FromColliders(Transform car)
        {
            var fp = new CarFootprint { Front = 2.3f, Rear = 2.3f, HalfWidth = 0.9f };
            bool any = false;
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;
            foreach (var c in car.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                // The collider's own box in its own space (exact at any yaw), else its world bounds
                Bounds lb; Transform space = c.transform;
                if (c is BoxCollider bc) lb = new Bounds(bc.center, bc.size);
                else if (c is MeshCollider mc && mc.sharedMesh != null) lb = mc.sharedMesh.bounds;
                else { lb = c.bounds; space = null; }
                for (int i = 0; i < 8; i++)
                {
                    var local = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = car.InverseTransformPoint(space != null ? space.TransformPoint(local) : local);
                    if (!any) { minX = maxX = p.x; minZ = maxZ = p.z; any = true; }
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
            }
            if (!any) return fp;
            fp.Front = maxZ; fp.Rear = -minZ; fp.HalfWidth = Mathf.Max(-minX, maxX);
            return fp;
        }

        /// <summary>Corners front-left, front-right, rear-right, rear-left, for a car at pos heading along fwd (XZ, normalised).</summary>
        public void Corners(Vector2 pos, Vector2 fwd, Vector2[] into)
        {
            fwd.Normalize();
            var right = new Vector2(fwd.y, -fwd.x);
            into[0] = pos + fwd * Front - right * HalfWidth;
            into[1] = pos + fwd * Front + right * HalfWidth;
            into[2] = pos - fwd * Rear + right * HalfWidth;
            into[3] = pos - fwd * Rear - right * HalfWidth;
        }
    }

    /// <summary>Geometry checks of the yard examiner. Pure functions, tested in EditMode.</summary>
    public static class YardJudge
    {
        /// <summary>How far a point is outside a rectangle (0 inside). Rect: x/width on X, y/height on Z.</summary>
        public static float Outside(Rect r, Vector2 p)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax);
            float dz = Mathf.Max(r.yMin - p.y, 0f, p.y - r.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The largest distance any corner is outside the box.</summary>
        public static float MaxOutside(Rect box, Vector2[] corners)
        {
            float m = 0f;
            foreach (var c in corners) m = Mathf.Max(m, Outside(box, c));
            return m;
        }

        /// <summary>Angle between a heading and an axis (degrees, 0..90), ignoring which way along the axis.</summary>
        public static float AxisAngle(Vector2 heading, Vector2 axis)
        {
            float d = Mathf.Abs(Vector2.Dot(heading.normalized, axis.normalized));
            return Mathf.Acos(Mathf.Clamp01(d)) * Mathf.Rad2Deg;
        }

        public enum Parking { Good, Untidy, Failed }

        /// <summary>
        /// Judges a parked position (bay or parallel box). Good: every corner inside the box (up to
        /// <see cref="LineTolerance"/> over a line, a car standing on its own wheels inside the paint) and
        /// within <see cref="TidyAngle"/>. Untidy (a minor fault): a corner up to <see cref="UntidyOver"/>
        /// over, or up to <see cref="FailAngle"/> crooked. Failed: further out, or more crooked.
        /// </summary>
        public const float LineTolerance = 0.06f, UntidyOver = 0.35f, TidyAngle = 6f, FailAngle = 14f;

        public static Parking JudgeParking(Rect box, Vector2[] corners, float angleDeg, out string why)
        {
            float over = MaxOutside(box, corners);
            if (over > UntidyOver) { why = Loc.F("{0:F2} m outside the box", over); return Parking.Failed; }
            if (angleDeg > FailAngle) { why = Loc.F("{0:F0}° crooked", angleDeg); return Parking.Failed; }
            if (over > LineTolerance) { why = Loc.F("{0:F2} m over the line", over); return Parking.Untidy; }
            if (angleDeg > TidyAngle) { why = Loc.F("{0:F0}° crooked", angleDeg); return Parking.Untidy; }
            why = Loc.F("inside, {0:F0}° off straight", angleDeg);
            return Parking.Good;
        }

        /// <summary>Gap between the car's right side and the kerb face at x = kerbX (car parallel to Z).</summary>
        public static float KerbGap(Vector2[] corners, float kerbX)
        {
            float maxX = float.MinValue;
            foreach (var c in corners) maxX = Mathf.Max(maxX, c.x);
            return kerbX - maxX;
        }
    }

    /// <summary>
    /// Counts the changes between moving forward and moving backward (a "correction" each). A
    /// movement counts once the car has travelled 0.4 m in that direction, so creeping and rocking
    /// on the brakes do not count.
    /// </summary>
    public sealed class DirectionCounter
    {
        public const float MinTravel = 0.4f;
        int _dir;          // direction of the last counted movement
        int _pending;      // direction being travelled now
        float _travel;
        public int Changes { get; private set; }
        public int Movements { get; private set; }

        public void Reset() { _dir = 0; _pending = 0; _travel = 0f; Changes = 0; Movements = 0; }

        /// <param name="forwardSpeed">Signed speed along the car (m/s).</param>
        public void Step(float forwardSpeed, float dt)
        {
            if (Mathf.Abs(forwardSpeed) < 0.05f) return;
            int d = forwardSpeed > 0f ? 1 : -1;
            if (d != _pending) { _pending = d; _travel = 0f; }
            _travel += Mathf.Abs(forwardSpeed) * dt;
            if (_travel >= MinTravel && d != _dir)
            {
                if (_dir != 0) Changes++;
                _dir = d;
                Movements++;
            }
        }
    }

    /// <summary>Hill start: how far the car rolls back after the stop, until it has climbed 1.5 m past where it stopped.</summary>
    public sealed class RollbackMeter
    {
        public const float Minor = 0.3f, Serious = 1.0f, Done = 1.5f;
        float _stopAt;
        public float Max { get; private set; }
        public bool Started { get; private set; }
        public bool Finished { get; private set; }

        public void Begin(float position) { _stopAt = position; Max = 0f; Started = true; Finished = false; }
        public void Reset() { Max = 0f; Started = false; Finished = false; }

        /// <param name="position">Distance along the climb (m).</param>
        public void Step(float position)
        {
            if (!Started || Finished) return;
            Max = Mathf.Max(Max, _stopAt - position);
            if (position > _stopAt + Done) Finished = true;
        }
    }

    /// <summary>
    /// Slalom: the car must pass each cone on alternate sides, the first with the cone on its right.
    /// Driving eastward (+X) with the cones on z = line, "cone on the right" means the car is north
    /// (+Z) of it. Fed the car's centre each step; reports each cone as passed or missed.
    /// </summary>
    public sealed class SlalomGates
    {
        public enum Result { None, Passed, Missed }
        readonly float[] _x;
        readonly float _line;
        public int Next { get; private set; }
        public int Count => _x.Length;
        public bool Done => Next >= _x.Length;

        /// <summary>The car's centre must be at least this far on the required side of the cone line.</summary>
        public const float ClearSide = 0.3f;

        public SlalomGates(float[] coneX, float lineZ) { _x = coneX; _line = lineZ; }

        /// <summary>Which side the car must pass cone i: +1 north (+Z), -1 south.</summary>
        public static int RequiredSide(int i) => i % 2 == 0 ? 1 : -1;

        public Result Step(float prevX, Vector2 pos)
        {
            if (Done) return Result.None;
            float cx = _x[Next];
            if (prevX < cx && pos.x >= cx)
            {
                float side = pos.y - _line;
                int need = RequiredSide(Next);
                Next++;
                // Touching the cone is marked separately; here only the side counts
                return side * need > ClearSide ? Result.Passed : Result.Missed;
            }
            return Result.None;
        }
    }
}
