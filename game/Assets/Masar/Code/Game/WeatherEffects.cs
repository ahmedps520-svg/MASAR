using System.Collections.Generic;
using Masar.Vehicles;
using Masar.World.Traffic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Masar.Game
{
    /// <summary>Weather setting (Settings > World). The lighting part is in <see cref="TimeOfDay"/>.</summary>
    public enum Weather { Clear = 0, Haze = 1, Dust = 2, Rain = 3 }

    /// <summary>
    /// What a weather does besides the lighting (M4-1):
    /// - Rain: streaks falling around the camera (a particle system that follows it, stopped under a
    ///   roof such as a tunnel or flyover deck and killed inside the player's car), wet ground
    ///   (runtime copies of the road, kerb, paving and ground materials: darker, and glossy with a
    ///   patchy wetness map), less tyre grip (<see cref="VehicleController.RoadWetness"/>) and the
    ///   rain sound (<see cref="WeatherSound"/>).
    /// - Rain and dust: AI drivers go slower and keep longer gaps.
    /// The project's material assets are never changed: the scene's renderers are pointed at copies.
    /// </summary>
    public sealed class WeatherEffects : MonoBehaviour
    {
        public Weather Current { get; private set; } = Weather.Clear;
        public int WetMaterials => _wet.Count;
        public int RainDrops => _rain != null ? _rain.main.maxParticles : 0;
        /// <summary>The rain sound (null until it first rains).</summary>
        public WeatherSound Sound { get; private set; }
        /// <summary>Set by the drive session: sound volume, and whether a cockpit camera is on.</summary>
        public float SoundVolume = 0.8f;
        public bool Interior;

        const float Area = 44f, Height = 11f, FallSpeed = 11f, Life = 1.35f;

        ParticleSystem _rain;
        Material _rainMat;
        readonly Dictionary<Material, Material> _wet = new Dictionary<Material, Material>();   // original -> wet copy
        readonly Dictionary<Material, Material> _dry = new Dictionary<Material, Material>();   // wet copy -> original
        Texture2D _wetMask;
        bool _isWet, _covered;
        int _quality = -1;
        float _nextCoverCheck, _rate;
        VehicleController _car;
        Vector3 _lastCam;
        bool _haveLast;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int GlossMapId = Shader.PropertyToID("_MetallicGlossMap");

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnDestroy()
        {
            VehicleController.RoadWetness = 0f;
            TrafficSystem.WeatherSpeed = 1f;
            TrafficSystem.WeatherHeadway = 1f;
        }

        void OnSceneLoaded(Scene s, LoadSceneMode m)
        {
            // City blocks stream in: wet their forecourts too
            if (m == LoadSceneMode.Additive && _isWet) Swap(s, true);
        }

        public static int DropsForQuality()
        {
            string q = QualitySettings.names[QualitySettings.GetQualityLevel()];
            switch (q) { case "Low": return 1200; case "Medium": return 2500; case "High": return 4500; case "Ultra": return 6500; default: return 8000; }
        }

        public void Apply(Weather w, TimeOfDay.Mode mode, VehicleController car)
        {
            Current = w;
            _car = car;
            bool rain = w == Weather.Rain;
            VehicleController.RoadWetness = rain ? 1f : 0f;
            // Drivers slow down and leave more room when they see less or grip less
            TrafficSystem.WeatherSpeed = rain ? 0.85f : w == Weather.Dust ? 0.8f : 1f;
            TrafficSystem.WeatherHeadway = rain ? 1.4f : w == Weather.Dust ? 1.5f : 1f;
            if (rain != _isWet)
            {
                _isWet = rain;
                for (int i = 0; i < SceneManager.sceneCount; i++) Swap(SceneManager.GetSceneAt(i), rain);
            }
            SetRain(rain, mode);
            if (rain && Sound == null)
            {
                var go = new GameObject("RainSound");
                go.transform.SetParent(transform, false);
                Sound = go.AddComponent<WeatherSound>();
            }
            if (Sound != null) Sound.Raining = rain;
            Debug.Log($"[MASAR] Weather: {w} ({_wet.Count} wet materials, {RainDrops} rain drops, grip x{VehicleController.WetGrip(1f, VehicleController.RoadWetness):F2})");
        }

        // ------------------------------------------------------------------ wet ground

        /// <summary>How a material changes when wet: albedo scale and smoothness (0 = keep).</summary>
        static bool WetLook(string n, out float dark, out float smooth)
        {
            dark = 1f; smooth = 0f;
            if (n.StartsWith("City_Asphalt")) { dark = 0.66f; smooth = 0.88f; }
            else if (n.StartsWith("City_RoadPaint")) { dark = 0.78f; smooth = 0.8f; }
            else if (n.StartsWith("City_Kerb") || n.StartsWith("City_Manhole")) { dark = 0.8f; smooth = 0.72f; }
            else if (n.StartsWith("City_RoadWear")) { dark = 1f; smooth = 0.6f; }
            else if (n.StartsWith("City_Pavers") || n.StartsWith("Land_ParkPavers")) { dark = 0.7f; smooth = 0.62f; }
            else if (n.StartsWith("City_Concrete")) { dark = 0.72f; smooth = 0.55f; }
            else if (n.StartsWith("City_Ground") || n.StartsWith("Land_Gravel")) { dark = 0.72f; }
            else if (n.StartsWith("Land_Grass") || n.StartsWith("Land_Turf")) { dark = 0.88f; }
            else return false;
            return true;
        }

        Material WetCopy(Material m)
        {
            if (_wet.TryGetValue(m, out var w)) return w;
            if (_dry.ContainsKey(m)) return m;
            if (!WetLook(m.name, out float dark, out float smooth)) return null;
            w = new Material(m) { name = m.name + " (wet)" };
            if (w.HasProperty(BaseColorId))
            {
                var c = w.GetColor(BaseColorId);
                w.SetColor(BaseColorId, new Color(c.r * dark, c.g * dark, c.b * dark, c.a));
            }
            if (smooth > 0f && w.HasProperty(SmoothnessId))
            {
                if (w.IsKeywordEnabled("_METALLICSPECGLOSSMAP"))
                {
                    // Smoothness comes from the map's alpha: swap in a patchy wetness map (metallic 0)
                    w.SetTexture(GlossMapId, WetMask());
                    w.SetFloat(SmoothnessId, smooth);
                }
                else w.SetFloat(SmoothnessId, Mathf.Max(w.GetFloat(SmoothnessId), smooth));
            }
            _wet[m] = w;
            _dry[w] = m;
            return w;
        }

        /// <summary>
        /// Wetness map: metallic 0 (red), smoothness in alpha from 0.62 to 1, in patches (where water
        /// stands in the texture's hollows) over a fine grain. Self-made noise, tiled like the albedo.
        /// </summary>
        Texture2D WetMask()
        {
            if (_wetMask != null) return _wetMask;
            const int N = 128;
            _wetMask = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "MASAR wet mask", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[N * N];
            float Tile(float x, float y, int cells)
            {
                // tileable value noise
                float fx = x * cells, fy = y * cells;
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                float tx = fx - x0, ty = fy - y0;
                tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
                float H(int a, int b) { a = ((a % cells) + cells) % cells; b = ((b % cells) + cells) % cells; uint h = (uint)(a * 73856093 ^ b * 19349663 ^ cells * 83492791); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xFFFF) / 65535f; }
                return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), tx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), tx), ty);
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N;
                    float patches = Tile(u, v, 3) * 0.6f + Tile(u, v, 6) * 0.4f;
                    float grain = Tile(u, v, 32) * 0.5f + Tile(u, v, 64) * 0.5f;
                    float s = Mathf.Lerp(0.62f, 0.86f, grain) + 0.25f * Mathf.SmoothStep(0.55f, 0.75f, patches);
                    px[y * N + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(s) * 255f));
                }
            _wetMask.SetPixels32(px);
            _wetMask.Apply(true, true);
            return _wetMask;
        }

        void Swap(Scene s, bool wet)
        {
            if (!s.isLoaded) return;
            foreach (var root in s.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        Material to;
                        if (wet) to = WetCopy(m);
                        else to = _dry.TryGetValue(m, out var orig) ? orig : null;
                        if (to != null && to != m) { mats[i] = to; changed = true; }
                    }
                    if (changed) r.sharedMaterials = mats;
                }
        }

        // ------------------------------------------------------------------ rain

        void SetRain(bool on, TimeOfDay.Mode mode)
        {
            if (!on)
            {
                if (_rain != null) _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (_rain == null) BuildRain();
            int drops = DropsForQuality();
            _quality = QualitySettings.GetQualityLevel();
            var main = _rain.main;
            main.maxParticles = drops;
            _rate = drops / Life;
            var em = _rain.emission;
            em.rateOverTime = _covered ? 0f : _rate;
            // Unlit streaks: as bright as the light they would catch
            Color tint = mode == TimeOfDay.Mode.Day ? new Color(0.70f, 0.74f, 0.80f, 0.32f)
                       : mode == TimeOfDay.Mode.Sunset ? new Color(0.62f, 0.54f, 0.48f, 0.26f)
                       : new Color(0.30f, 0.31f, 0.34f, 0.22f);
            _rainMat.SetColor("_Color", tint);
            KillInsideCar();
            if (!_rain.isPlaying) _rain.Play();
        }

        void BuildRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            _rain = go.AddComponent<ParticleSystem>();
            _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _rain.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = Life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(FallSpeed * 0.9f, FallSpeed * 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
            main.gravityModifier = 0f;
            main.startColor = Color.white;
            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(Area, Area, 0.5f);
            shape.rotation = new Vector3(90f, 0f, 0f);   // the box emits along its +Z: turned to point down
            var vel = _rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);   // a light wind from the sea (west)
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1f;
            r.cameraVelocityScale = 0f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.None;
            var sh = Resources.Load<Shader>("Shaders/MasarRain");
            if (sh == null) Debug.LogWarning("[MASAR] Masar/Rain shader missing: rain will not show");
            _rainMat = new Material(sh != null ? sh : Shader.Find("Hidden/InternalErrorShader")) { name = "MASAR rain" };
            r.sharedMaterial = _rainMat;
        }

        /// <summary>Drops die inside the player's car, so none fall through the roof into the cockpit view.</summary>
        void KillInsideCar()
        {
            if (_rain == null) return;
            var trig = _rain.trigger;
            var cols = _car != null ? _car.GetComponentsInChildren<Collider>() : new Collider[0];
            trig.enabled = cols.Length > 0;
            for (int i = trig.colliderCount - 1; i >= 0; i--) trig.RemoveCollider(i);
            foreach (var c in cols) if (!c.isTrigger) trig.AddCollider(c);
            trig.inside = ParticleSystemOverlapAction.Kill;
            trig.enter = ParticleSystemOverlapAction.Kill;
            trig.outside = ParticleSystemOverlapAction.Ignore;
            trig.exit = ParticleSystemOverlapAction.Ignore;
        }

        void LateUpdate()
        {
            if (Sound != null) { Sound.Volume = SoundVolume; Sound.Interior = Interior; }
            if (_rain == null || !_isWet) return;
            if (QualitySettings.GetQualityLevel() != _quality)
            {
                // graphics tier changed: as many drops as the new tier allows
                _quality = QualitySettings.GetQualityLevel();
                var main = _rain.main;
                main.maxParticles = DropsForQuality();
                _rate = main.maxParticles / Life;
                var em = _rain.emission;
                em.rateOverTime = _covered ? 0f : _rate;
            }
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            Vector3 vel = _haveLast ? (c - _lastCam) / dt : Vector3.zero;
            if (vel.sqrMagnitude > 80f * 80f) vel = Vector3.zero;   // a teleport or camera cut
            _lastCam = c; _haveLast = true;
            vel.y = 0f;
            // Emit ahead of a moving camera, so it drives into falling rain, not out of it
            _rain.transform.position = c + Vector3.up * Height + vel * (Life * 0.55f);
            if (Time.time >= _nextCoverCheck)
            {
                _nextCoverCheck = Time.time + 0.2f;
                // Under a roof (tunnel, flyover deck, arcade): stop new drops. Start above the car's own roof.
                bool covered = Physics.Raycast(c + Vector3.up * 2.5f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore);
                if (covered != _covered)
                {
                    _covered = covered;
                    var em = _rain.emission;
                    em.rateOverTime = covered ? 0f : _rate;
                }
            }
            if (Sound != null) Sound.Covered = _covered;
        }
    }
}
