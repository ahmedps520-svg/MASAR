using System.Collections.Generic;
using Masar.World;
using UnityEditor;
using UnityEngine;

namespace Masar.EditorTools.City
{
    /// <summary>
    /// Bodies for AI traffic besides the sedan (M4-3): a large SUV, a double-cab pickup with a bed
    /// cover, and a minibus. Self-made and unbranded, generic shapes of the kinds that are common on
    /// Jeddah roads, not models of real vehicles. Visual only (no interior): a lofted lower body with
    /// wheel arches, a greenhouse with glass, roof panel and pillars, lamps, bumpers, grille, mirrors
    /// and plates. The wheels are copies of the test sedan's, scaled to each vehicle's tyre size.
    /// </summary>
    public static class AiVehicleKit
    {
        const string MeshDir = "Assets/Masar/Generated/Meshes";

        public sealed class Shape
        {
            public string Name;
            public float ZRear, ZFront, AxleF, AxleR, WheelR, TrackHalf, HalfW;
            public float Sill;          // underside height between the arches
            public float Belt;          // top of the lower body along the cabin
            public float NoseY, TailY;  // top height at the very front and back
            public float HoodEnd;       // z where the hood meets the windscreen
            public float CabRear, CabFront;
            public float Roof;
            public float WindscreenRun, RearRun;   // horizontal length of the windscreen and rear slopes
            public float BedFrom = float.NaN;      // pickups: bed from ZRear to here
            public float Exponent = 7f;            // cross-section superellipse (higher = boxier)
            public float Accel = 1f;               // AI acceleration factor (heavier vehicles pull away slower)
            public string[] Colors;                // traffic paint names
        }

        public static readonly Shape Suv = new Shape
        {
            Name = "SUV", ZRear = -2.47f, ZFront = 2.50f, AxleF = 1.45f, AxleR = -1.42f, WheelR = 0.385f, TrackHalf = 0.84f, HalfW = 0.99f,
            Sill = 0.44f, Belt = 1.19f, NoseY = 1.00f, TailY = 1.13f, HoodEnd = 1.38f, CabRear = -2.36f, CabFront = 1.38f, Roof = 1.90f,
            WindscreenRun = 0.78f, RearRun = 0.16f, Exponent = 7f, Accel = 0.95f,
            Colors = new[] { "White", "PearlWhite", "Black", "Silver", "Gray", "Beige" },
        };

        public static readonly Shape Pickup = new Shape
        {
            Name = "Pickup", ZRear = -2.66f, ZFront = 2.64f, AxleF = 1.56f, AxleR = -1.52f, WheelR = 0.37f, TrackHalf = 0.80f, HalfW = 0.93f,
            Sill = 0.47f, Belt = 1.12f, NoseY = 0.95f, TailY = 1.12f, HoodEnd = 1.48f, CabRear = -0.62f, CabFront = 1.48f, Roof = 1.81f,
            WindscreenRun = 0.72f, RearRun = 0.04f, BedFrom = -0.66f, Exponent = 8f, Accel = 0.85f,
            Colors = new[] { "White", "Silver", "Gray", "Beige" },
        };

        public static readonly Shape Van = new Shape
        {
            Name = "Van", ZRear = -2.60f, ZFront = 2.62f, AxleF = 1.88f, AxleR = -1.24f, WheelR = 0.34f, TrackHalf = 0.82f, HalfW = 0.95f,
            Sill = 0.40f, Belt = 1.10f, NoseY = 0.98f, TailY = 1.08f, HoodEnd = 2.18f, CabRear = -2.56f, CabFront = 2.18f, Roof = 2.26f,
            WindscreenRun = 0.48f, RearRun = 0.03f, Exponent = 9f, Accel = 0.75f,
            Colors = new[] { "White", "Silver" },
        };

        public static readonly Shape[] All = { Suv, Pickup, Van };

        // ------------------------------------------------------------------ shape functions

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static float TopY(Shape s, float z)
        {
            float y = s.Belt;
            y = Mathf.Lerp(y, s.Belt - 0.05f, Smooth(s.HoodEnd - 0.1f, s.HoodEnd + 0.2f, z));     // hood a little lower than the belt
            y = Mathf.Lerp(y, s.NoseY, Smooth(s.HoodEnd + 0.15f, s.ZFront, z) * Smooth(s.HoodEnd + 0.15f, s.ZFront, z));
            y = Mathf.Lerp(y, s.TailY, Smooth(s.ZRear + 0.25f, s.ZRear, z));
            return y;
        }

        static float BottomY(Shape s, float z)
        {
            float y = s.Sill;
            y = Mathf.Lerp(y, s.Sill + 0.08f, Smooth(s.ZFront - 0.45f, s.ZFront, z));
            y = Mathf.Lerp(y, s.Sill + 0.10f, Smooth(s.ZRear + 0.4f, s.ZRear, z));
            foreach (float ax in new[] { s.AxleF, s.AxleR })
            {
                float dz = z - ax, r = s.WheelR + 0.1f;
                if (Mathf.Abs(dz) < r) y = Mathf.Max(y, s.WheelR + Mathf.Sqrt(r * r - dz * dz) * 0.97f);
            }
            return y;
        }

        static float HalfWidth(Shape s, float z)
        {
            float w = s.HalfW;
            float f = Mathf.InverseLerp(s.ZFront - 0.55f, s.ZFront, z), r = Mathf.InverseLerp(s.ZRear + 0.35f, s.ZRear, z);
            return w - 0.07f * f * f - 0.04f * r * r;
        }

        static Vector3 Super(float n, float hw, float bottom, float top, float z, float thetaDeg)
        {
            float th = thetaDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(th), si = Mathf.Sin(th);
            float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / n);
            float y = Mathf.Sign(si) * Mathf.Pow(Mathf.Abs(si), 2f / n);
            float mid = 0.5f * (top + bottom), hh = 0.5f * (top - bottom);
            return new Vector3(x * hw, mid + y * hh, z);
        }

        static float RoofY(Shape s, float z)
        {
            float y = s.Roof;
            float wsStart = s.CabFront - s.WindscreenRun;
            if (z > wsStart) y = Mathf.Lerp(s.Roof, TopY(s, s.CabFront), (z - wsStart) / s.WindscreenRun);
            float rStart = s.CabRear + s.RearRun;
            if (z < rStart && s.RearRun > 0.001f) y = Mathf.Min(y, Mathf.Lerp(s.Roof, s.Roof - (s.RearRun > 0.1f ? 0.25f : 0.03f), (rStart - z) / s.RearRun));
            return y;
        }

        static Vector3[] CabinRing(Shape s, float z, int pts, float inflate)
        {
            float belt = TopY(s, z) - 0.005f;
            float roof = Mathf.Max(belt + 0.002f, RoofY(s, z));
            float hwBelt = HalfWidth(s, z) - 0.035f;
            float hwTop = hwBelt - 0.13f;
            var ring = new Vector3[pts];
            for (int i = 0; i < pts; i++)
            {
                float t = i / (float)(pts - 1);
                float a = Mathf.Lerp(Mathf.PI, 0f, t);
                float x = Mathf.Cos(a), si = Mathf.Sin(a);
                float sideT = Mathf.Pow(si, 0.3f);
                float hw = Mathf.Lerp(hwBelt, hwTop, sideT);
                ring[i] = new Vector3(Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), 0.5f) * hw + Mathf.Sign(x) * inflate,
                                      belt + (roof - belt) * sideT + inflate, z);
            }
            return ring;
        }

        // ------------------------------------------------------------------ meshes

        static void LowerBody(Shape s, MeshBuilder mb)
        {
            int start = mb.Count;
            const int rows = 60, pts = 40;
            var rings = new List<Vector3[]>();
            for (int r = 0; r < rows; r++)
            {
                float z = Mathf.Lerp(s.ZRear, s.ZFront, r / (float)(rows - 1));
                float hw = HalfWidth(s, z), top = TopY(s, z), bot = BottomY(s, z);
                var ring = new Vector3[pts];
                for (int i = 0; i < pts; i++) ring[i] = Super(s.Exponent, hw, bot, top, z, i * 360f / pts);
                rings.Add(ring);
            }
            mb.Loft(rings, true);
            mb.OrientOutward(start, p => new Vector3(0f, 0.5f * (TopY(s, p.z) + BottomY(s, p.z)), p.z));
            mb.FixWinding();
            foreach (var z in new[] { s.ZRear, s.ZFront })
            {
                float hw = HalfWidth(s, z), top = TopY(s, z), bot = BottomY(s, z);
                var ring = new Vector3[36];
                for (int i = 0; i < 36; i++) ring[i] = Super(s.Exponent, hw, bot, top, z, i * 10f);
                mb.Fan(ring, z < 0 ? Vector3.back : Vector3.forward);
            }
        }

        static void Cabin(Shape s, MeshBuilder glass, MeshBuilder paint)
        {
            const int pts = 15;
            var rings = new List<Vector3[]>();
            for (int r = 0; r < 28; r++) rings.Add(CabinRing(s, Mathf.Lerp(s.CabRear, s.CabFront, r / 27f), pts, 0f));
            int gs = glass.Count;
            glass.Loft(rings, false);
            // rear window (or the back of a pickup's cab) where the cabin ends with a near-vertical face
            if (RoofY(s, s.CabRear) - TopY(s, s.CabRear) > 0.1f)
            {
                var back = CabinRing(s, s.CabRear, pts, 0f);
                glass.Fan(back, Vector3.back);
            }
            glass.OrientOutward(gs, p => new Vector3(0f, s.Belt + 0.2f, p.z));
            glass.FixWinding();

            // Roof panel: the top of the ring, between the slopes
            int ps = paint.Count;
            float z0 = s.CabRear + Mathf.Max(0.02f, s.RearRun) + 0.04f, z1 = s.CabFront - s.WindscreenRun - 0.03f;
            var roof = new List<Vector3[]>();
            for (int r = 0; r < 16; r++)
            {
                var full = CabinRing(s, Mathf.Lerp(z0, z1, r / 15f), pts, 0.01f);
                var arc = new Vector3[pts - 4];
                for (int i = 0; i < arc.Length; i++) arc[i] = full[2 + i];
                roof.Add(arc);
            }
            paint.Loft(roof, false);
            // Pillars: A (windscreen edges), B and C (strips across the side glass), D (rear corners)
            Pillar(s, paint, z1, s.CabFront, 12, pts, 2);
            float cabLen = s.CabFront - s.CabRear;
            Pillar(s, paint, s.CabFront - s.WindscreenRun - cabLen * 0.32f, s.CabFront - s.WindscreenRun - cabLen * 0.32f + 0.10f, 2, pts, 5);
            if (cabLen > 2.6f) Pillar(s, paint, s.CabRear + cabLen * 0.28f, s.CabRear + cabLen * 0.28f + 0.12f, 2, pts, 5);
            Pillar(s, paint, s.CabRear, s.CabRear + 0.10f, 2, pts, 5);
            paint.OrientOutward(ps, p => new Vector3(0f, s.Belt + 0.2f, p.z));
            paint.FixWinding();
        }

        static void Pillar(Shape s, MeshBuilder mb, float z0, float z1, int rows, int pts, int width)
        {
            foreach (int side in new[] { 0, 1 })
            {
                var rings = new List<Vector3[]>();
                for (int r = 0; r < rows; r++)
                {
                    var ring = CabinRing(s, Mathf.Lerp(z0, z1, r / (float)(rows - 1)), pts, 0.012f);
                    var strip = new Vector3[width];
                    for (int i = 0; i < width; i++) strip[i] = side == 0 ? ring[i] : ring[pts - 1 - i];
                    rings.Add(strip);
                }
                mb.Loft(rings, false);
            }
        }

        static void Trim(Shape s, MeshBuilder mb)
        {
            float hw = s.HalfW;
            // bumpers, grille, side rubbing strips
            mb.BoxC(new Vector3(0f, s.Sill + 0.14f, s.ZFront - 0.03f), new Vector3(hw * 2f - 0.10f, 0.20f, 0.10f));
            mb.BoxC(new Vector3(0f, s.Sill + 0.16f, s.ZRear + 0.03f), new Vector3(hw * 2f - 0.10f, 0.20f, 0.10f));
            mb.BoxC(new Vector3(0f, (s.NoseY + s.Sill) * 0.5f + 0.12f, s.ZFront - 0.01f), new Vector3(hw * 0.95f, (s.NoseY - s.Sill) * 0.42f, 0.04f));
            foreach (float x in new[] { -hw + 0.005f, hw - 0.005f })
                mb.BoxC(new Vector3(x, s.Sill + 0.06f, (s.AxleF + s.AxleR) * 0.5f), new Vector3(0.03f, 0.08f, s.AxleF - s.AxleR - 2f * s.WheelR - 0.25f));
            // mirrors at the foot of the A-pillars
            foreach (float x in new[] { -1f, 1f })
                mb.BoxC(new Vector3(x * (hw + 0.07f), s.Belt + 0.12f, s.CabFront - s.WindscreenRun * 0.85f), new Vector3(0.12f, 0.15f, 0.08f));
            // pickup bed cover
            if (!float.IsNaN(s.BedFrom))
                mb.BoxC(new Vector3(0f, TopY(s, s.ZRear + 0.6f) + 0.006f, (s.ZRear + s.BedFrom) * 0.5f), new Vector3(hw * 2f - 0.14f, 0.012f, s.BedFrom - s.ZRear - 0.16f), 1f, false);
        }

        // ------------------------------------------------------------------ review

        /// <summary>
        /// Renders the traffic vehicle kinds side by side (one prefab of each) to build/review/ai_vehicles.png
        /// (-executeMethod Masar.EditorTools.City.AiVehicleKit.RenderLineup). Opens a new empty scene.
        /// </summary>
        public static void RenderLineup()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var names = new[] { "TrafficCar_White", "TrafficCar_SUV_White", "TrafficCar_Pickup_Silver", "TrafficCar_Van_White", "TrafficCar_SUV_Black" };
            float x = -6.5f;
            foreach (var n in names)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Masar/Prefabs/Traffic/{n}.prefab");
                if (prefab == null) { Debug.LogWarning("[MASAR] lineup: missing " + n); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = new Vector3(x, 0f, 0f);
                go.transform.rotation = Quaternion.Euler(0f, 145f, 0f);
                x += 3.2f;
            }
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 6f;
            ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialLibrary.MatRoot}/City_Asphalt.mat");
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2.2f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, 210f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.18f, 0.16f);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 3.4f, -11.5f);
            cam.transform.LookAt(new Vector3(0f, 0.9f, 0f));
            cam.fieldOfView = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.70f, 0.80f);
            var rt = new RenderTexture(1800, 900, 24) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../build/review"));
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "ai_vehicles.png"), tex.EncodeToPNG());
            Debug.Log("[MASAR] lineup written to " + dir);
        }

        // ------------------------------------------------------------------ prefabs

        /// <summary>One visual body per shape; colour variants are made from it in <see cref="TrafficKit"/>.</summary>
        public static GameObject BuildBody(Shape s, GameObject sedan, Material paint)
        {
            var mats = Materials();
            var root = new GameObject("TrafficCar_" + s.Name);
            var body = new GameObject("Body"); body.transform.SetParent(root.transform, false);
            var mb = new MeshBuilder();
            LowerBody(s, mb);
            Save(mb, body, $"Ai{s.Name}_Body", paint);
            var glass = new MeshBuilder(); var pillars = new MeshBuilder();
            Cabin(s, glass, pillars);
            Save(glass, body, $"Ai{s.Name}_Glass", mats.glass);
            Save(pillars, body, $"Ai{s.Name}_Pillars", paint);
            mb.Clear(); Trim(s, mb);
            Save(mb, body, $"Ai{s.Name}_Trim", mats.trim);
            mb.Clear();
            mb.BoxC(new Vector3(0f, s.Sill + 0.15f, s.ZFront + 0.025f), new Vector3(0.52f, 0.12f, 0.02f));
            mb.BoxC(new Vector3(0f, (s.Sill + s.TailY) * 0.5f, s.ZRear - 0.005f), new Vector3(0.52f, 0.12f, 0.02f));
            Save(mb, body, $"Ai{s.Name}_Plates", mats.plate);
            // lamps: separate renderers named as the traffic car expects
            float hy = s.NoseY - 0.12f, ty = s.TailY - 0.22f;
            Lamp(body.transform, $"Ai{s.Name}_Headlight", "Headlight_L", mats.head, new Vector3(-(s.HalfW - 0.24f), hy, s.ZFront - 0.06f), new Vector3(0.36f, 0.12f, 0.14f));
            Lamp(body.transform, $"Ai{s.Name}_Headlight", "Headlight_R", mats.head, new Vector3(s.HalfW - 0.24f, hy, s.ZFront - 0.06f), new Vector3(0.36f, 0.12f, 0.14f));
            Lamp(body.transform, $"Ai{s.Name}_Taillight", "Taillight_L", mats.tail, new Vector3(-(s.HalfW - 0.11f), ty, s.ZRear + 0.04f), new Vector3(0.18f, 0.30f, 0.10f));
            Lamp(body.transform, $"Ai{s.Name}_Taillight", "Taillight_R", mats.tail, new Vector3(s.HalfW - 0.11f, ty, s.ZRear + 0.04f), new Vector3(0.18f, 0.30f, 0.10f));
            // wheels: the sedan's, scaled
            float scale = s.WheelR / 0.33f;
            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            for (int i = 0; i < 4; i++)
            {
                var src = FindDeep(sedan.transform, names[i]);
                if (src == null) continue;
                var w = Object.Instantiate(src.gameObject, root.transform);
                w.name = names[i];
                w.transform.localPosition = new Vector3(i % 2 == 0 ? -s.TrackHalf : s.TrackHalf, s.WheelR, i < 2 ? s.AxleF : s.AxleR);
                w.transform.localScale = Vector3.one * scale;
            }
            return root;
        }

        static void Lamp(Transform parent, string mesh, string name, Material mat, Vector3 pos, Vector3 size)
        {
            var mb = new MeshBuilder();
            mb.BoxC(Vector3.zero, size);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mb, mesh);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static (Material glass, Material trim, Material plate, Material head, Material tail) Materials()
        {
            string root = MaterialLibrary.MatRoot;
            return (AssetDatabase.LoadAssetAtPath<Material>($"{root}/Car_Glass_Rear.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>($"{root}/Car_Trim_Black.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>($"{root}/Car_Plate.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>($"{root}/Car_Headlight.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>($"{root}/Car_Taillight.mat"));
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }

        static Mesh SaveMesh(MeshBuilder mb, string name)
        {
            var mesh = mb.ToMesh(name);
            string path = $"{MeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing; }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Save(MeshBuilder mb, GameObject parent, string name, Material mat)
        {
            if (mb.Count == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mb, name);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
