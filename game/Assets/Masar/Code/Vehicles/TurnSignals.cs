using System;
using System.Collections.Generic;
using UnityEngine;

namespace Masar.Vehicles
{
    /// <summary>
    /// When a turn indicator switches itself off, as the cancelling cam of a real steering column
    /// does: once the steering wheel has been turned well into the indicated direction (past
    /// <see cref="ArmDeg"/>) and comes back near the centre (under <see cref="ReleaseDeg"/>).
    /// A small steer for a lane change does not arm it, so the driver cancels that by hand.
    /// Pure logic, tested in EditMode.
    /// </summary>
    public sealed class IndicatorCancel
    {
        public const float ArmDeg = 90f, ReleaseDeg = 20f;
        bool _armed;

        public void Reset() => _armed = false;

        /// <param name="direction">-1 left, +1 right, 0 off.</param>
        /// <param name="wheelDeg">Steering-wheel angle, positive to the right.</param>
        /// <returns>True when the indicator should switch off now.</returns>
        public bool Step(int direction, float wheelDeg)
        {
            if (direction == 0) { _armed = false; return false; }
            float into = wheelDeg * direction;
            if (into > ArmDeg) _armed = true;
            if (_armed && into < ReleaseDeg) { _armed = false; return true; }
            return false;
        }
    }

    /// <summary>
    /// Turn indicators and hazard lights of the player's car (M5-1). The amber lamps are made at
    /// runtime from the car's own lamp meshes: the front and rear lamp triangles on each side are
    /// copied into an amber emissive overlay that is only drawn while the lamp is lit, so every car
    /// (the generated sedan and the imported ones) blinks in the shape of its own lamps. 90 flashes
    /// a minute, as the AI cars. The relay clicks through the car's synthesised sound.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class TurnSignals : MonoBehaviour
    {
        /// <summary>Flashes per second (90 a minute).</summary>
        public const float Rate = 1.5f;
        [ColorUsage(false, true)] public Color amber = new Color(6f, 2.6f, 0.15f);

        /// <summary>-1 left, 0 off, +1 right (the lever; hazards are separate).</summary>
        public int Direction { get; private set; }
        public bool Hazards { get; private set; }
        /// <summary>True during the lit half of a flash.</summary>
        public bool LampLit { get; private set; }
        /// <summary>Time.time of the last frame the left (index 0) or right (1) indicator was on, by lever or hazards.</summary>
        readonly float[] _lastOn = { -1000f, -1000f };
        /// <summary>Time.time of the last frame the lever was on in this direction (hazards excluded).</summary>
        readonly float[] _lastLever = { -1000f, -1000f };

        public event Action<bool> Flashed;

        VehicleController _car;
        readonly IndicatorCancel _cancel = new IndicatorCancel();
        float _phase;
        Renderer[] _left = Array.Empty<Renderer>(), _right = Array.Empty<Renderer>();
        Material _mat;
        bool _built;

        public static TurnSignals Ensure(VehicleController car)
        {
            var t = car.GetComponent<TurnSignals>();
            return t != null ? t : car.gameObject.AddComponent<TurnSignals>();
        }

        void Awake() => _car = GetComponent<VehicleController>();

        /// <summary>The time the indicator for this direction was last on (lever only, or lever and hazards).</summary>
        public float LastOn(int direction, bool leverOnly = true)
        {
            if (direction == 0) return -1000f;
            int i = direction < 0 ? 0 : 1;
            return leverOnly ? _lastLever[i] : _lastOn[i];
        }

        /// <summary>Sets the lever (the autopilot and the tests use this; players use the controls).</summary>
        public void Set(int direction)
        {
            direction = Math.Sign(direction);
            if (direction == Direction) return;
            Direction = direction;
            _cancel.Reset();
            if (direction != 0 && !Hazards) _phase = 0f;
        }

        public void Toggle(int direction) => Set(Direction == Math.Sign(direction) ? 0 : direction);

        public void SetHazards(bool on)
        {
            if (on == Hazards) return;
            Hazards = on;
            _phase = 0f;
        }

        void Update()
        {
            var input = _car != null ? _car.Input : null;
            if (input != null)
            {
                var a = input.Actions;
                if (a.IndicatorLeft) Toggle(-1);
                if (a.IndicatorRight) Toggle(+1);
                if (a.Hazards) SetHazards(!Hazards);
            }
            // Self-cancel after a turn
            if (Direction != 0 && _car != null && _car.Simulation != null &&
                _cancel.Step(Direction, _car.Telemetry.SteeringWheelAngleDeg))
                Direction = 0;

            bool active = Direction != 0 || Hazards;
            bool lit = false;
            if (active)
            {
                _phase += Time.deltaTime;
                lit = Mathf.Repeat(_phase * Rate, 1f) < 0.5f;
                if (Direction < 0) _lastLever[0] = Time.time;
                if (Direction > 0) _lastLever[1] = Time.time;
                if (Direction < 0 || Hazards) _lastOn[0] = Time.time;
                if (Direction > 0 || Hazards) _lastOn[1] = Time.time;
            }
            else _phase = 0f;
            if (lit != LampLit)
            {
                LampLit = lit;
                Flashed?.Invoke(lit);
                var audio = GetComponent<VehicleAudio>();
                if (audio != null) audio.RelayClick();
            }
            if (!_built) Build();
            bool l = lit && (Direction < 0 || Hazards), r = lit && (Direction > 0 || Hazards);
            foreach (var x in _left) if (x != null && x.enabled != l) x.enabled = l;
            foreach (var x in _right) if (x != null && x.enabled != r) x.enabled = r;
        }

        // ------------------------------------------------------------------ lamps

        /// <summary>Splits the head and tail lamp meshes by side into amber overlays.</summary>
        void Build()
        {
            _built = true;
            var vis = GetComponent<VehicleVisuals>();
            if (vis == null) return;
            var sources = new List<Renderer>();
            if (vis.headlightRenderers != null) sources.AddRange(vis.headlightRenderers);
            if (vis.brakeLightRenderers != null) sources.AddRange(vis.brakeLightRenderers);
            var left = new List<Renderer>();
            var right = new List<Renderer>();
            foreach (var r in sources)
            {
                if (r == null) continue;
                if (_mat == null)
                {
                    _mat = new Material(r.sharedMaterial) { name = "TurnSignalAmber" };
                    _mat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.05f, 1f));
                    _mat.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                    _mat.SetColor("_EmissionColor", amber);
                    _mat.EnableKeyword("_EMISSION");
                }
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh != null && mesh.isReadable)
                {
                    var lm = Half(r.transform, mesh, -1);
                    var rm = Half(r.transform, mesh, +1);
                    if (lm != null) left.Add(Overlay("TurnSignal_L", lm));
                    if (rm != null) right.Add(Overlay("TurnSignal_R", rm));
                }
                else
                {
                    // Not readable: a small lamp at each outer corner of the lamp's bounds
                    var b = LocalBounds(r);
                    left.Add(Marker("TurnSignal_L", new Vector3(b.min.x + 0.06f, b.center.y, b.center.z)));
                    right.Add(Marker("TurnSignal_R", new Vector3(b.max.x - 0.06f, b.center.y, b.center.z)));
                }
            }
            _left = left.ToArray();
            _right = right.ToArray();
            foreach (var x in _left) x.enabled = false;
            foreach (var x in _right) x.enabled = false;
        }

        /// <summary>The triangles of a lamp mesh on one side of the car (side -1 left, +1 right), in the car's space, pushed 2 mm out.</summary>
        Mesh Half(Transform src, Mesh mesh, int side)
        {
            var v = mesh.vertices;
            var n = mesh.normals;
            var toCar = transform.worldToLocalMatrix * src.localToWorldMatrix;
            var outV = new List<Vector3>();
            var outT = new List<int>();
            var map = new Dictionary<int, int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int k = 0; k + 2 < tris.Length; k += 3)
                {
                    Vector3 c = toCar.MultiplyPoint3x4((v[tris[k]] + v[tris[k + 1]] + v[tris[k + 2]]) / 3f);
                    if (c.x * side < 0.12f) continue;   // the middle of a lamp bar (or the other side)
                    for (int j = 0; j < 3; j++)
                    {
                        int vi = tris[k + j];
                        if (!map.TryGetValue(vi, out int o))
                        {
                            Vector3 p = toCar.MultiplyPoint3x4(v[vi]);
                            if (n != null && n.Length == v.Length) p += toCar.MultiplyVector(n[vi]).normalized * 0.002f;
                            o = outV.Count; outV.Add(p); map[vi] = o;
                        }
                        outT.Add(o);
                    }
                }
            }
            if (outT.Count == 0) return null;
            var m = new Mesh { name = src.name + (side < 0 ? "_TurnL" : "_TurnR") };
            if (outV.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(outV);
            m.SetTriangles(outT, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        Renderer Overlay(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        Renderer Marker(string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            go.transform.localScale = new Vector3(0.10f, 0.06f, 0.06f);
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        Bounds LocalBounds(Renderer r)
        {
            var wb = r.bounds;
            var b = new Bounds(transform.InverseTransformPoint(wb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                b.Encapsulate(transform.InverseTransformPoint(c));
            }
            return b;
        }
    }
}
