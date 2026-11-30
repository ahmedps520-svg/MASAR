using System.Collections.Generic;
using Masar.Cameras;
using Masar.Game;
using Masar.Game.School;
using Masar.Vehicles;
using Masar.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Masar.EditorTools
{
    /// <summary>
    /// Builds the driving-school training yard (M5-3): a walled compound with an asphalt pad, the
    /// school building, and the five exercises laid out from <see cref="YardLayout"/>: a slalom of
    /// loose cones, a reversing lane with marker posts, a row of parking bays, a parallel-parking box
    /// against a painted kerb, and a 10 % ramp for the hill start. Everything is generated from code.
    ///   Unity.exe -batchmode -quit -projectPath game -executeMethod Masar.EditorTools.SchoolYardBuilder.Build
    /// </summary>
    public static class SchoolYardBuilder
    {
        public const string ScenePath = "Assets/Masar/Scenes/" + YardLayout.SceneName + ".unity";
        const string MeshDir = "Assets/Masar/Generated/Meshes";
        const float Paint = 0.006f, LineW = 0.12f;
        // Compound wall (inside faces) and the strip between pad and wall
        const float WallMinX = -78f, WallMaxX = 78f, WallMinZ = -60f, WallMaxZ = 74f, WallH = 2.6f, WallT = 0.35f;

        [MenuItem("MASAR/Build/Driving School Yard")]
        public static void Build()
        {
            MaterialLibrary.EnsureFolders();
            var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TestCarBuilder.PrefabPath) ?? TestCarBuilder.BuildPrefab();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var m = CityMaterials.Create();
            var yard = new YardMaterials();
            var world = new GameObject("World").transform;

            var ground = new MeshBatch();
            ground[m.Ground].FloorRect(-2000f, -2000f, 2000f, 2000f, -0.02f, 6f);
            foreach (var g in ground.Flush(world, "YardGround", MeshDir, collider: true))
                GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.ReflectionProbeStatic);

            var pad = new MeshBatch();
            BuildPad(pad, m);
            BuildMarkings(pad, m, yard);
            foreach (var g in pad.Flush(world, "YardPad", MeshDir, collider: true)) TestBlockBuilder.MarkStatic(g, occluder: false);

            var raised = new MeshBatch();
            BuildSurrounds(raised, m);
            BuildParallelKerb(raised, m, world);
            foreach (var g in raised.Flush(world, "YardRaised", MeshDir, collider: true)) TestBlockBuilder.MarkStatic(g, occluder: false);

            var ramp = new MeshBatch();
            BuildRamp(ramp, m);
            foreach (var g in ramp.Flush(world, "YardRamp", MeshDir, collider: true)) TestBlockBuilder.MarkStatic(g, occluder: false);

            BuildWalls(world, m);
            BuildBuilding(world, m);
            BuildMarkers(world, yard);
            BuildGreenery(world, m);
            TestBlockBuilder.BuildLighting(new List<(Vector3, Vector3)>
            {
                (new Vector3(-40f, 4f, 0f), new Vector3(90f, 30f, 130f)),
                (new Vector3(40f, 4f, 0f), new Vector3(90f, 30f, 130f)),
                (new Vector3(0f, 6f, 62f), new Vector3(160f, 30f, 30f)),
            }, "Assets/Masar/Scenes/DrivingSchoolPost.asset");

            // Player car, free-practice spawn by the school building, facing the pad
            var spawn = new GameObject("Spawn_SchoolEntrance").transform;
            spawn.position = new Vector3(-20f, 0.15f, 40f);
            spawn.rotation = Quaternion.Euler(0f, 180f, 0f);
            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.transform.SetPositionAndRotation(spawn.position, spawn.rotation);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(CameraRig));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.farClipPlane = 1500f; cam.nearClipPlane = 0.25f; cam.fieldOfView = 60f;
            camGo.transform.position = spawn.position + new Vector3(0f, 2f, 6f);
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            var rig = camGo.GetComponent<CameraRig>();
            rig.target = car.GetComponent<VehicleController>();

            var session = new GameObject("DriveSession").AddComponent<DriveSession>();
            session.vehicle = car.GetComponent<VehicleController>();
            session.cameraRig = rig;
            session.spawnPoint = spawn;

            var ls = new LightingSettings { bakedGI = false, realtimeGI = false, name = "DrivingSchoolLighting" };
            const string lsPath = "Assets/Masar/Scenes/DrivingSchoolLighting.lighting";
            if (AssetDatabase.LoadAssetAtPath<LightingSettings>(lsPath) != null) AssetDatabase.DeleteAsset(lsPath);
            AssetDatabase.CreateAsset(ls, lsPath);
            Lightmapping.lightingSettings = ls;
            EditorSceneManager.SaveScene(scene, ScenePath);
            bool baked = Lightmapping.Bake();
            EditorSceneManager.SaveScene(scene, ScenePath);

            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath))
            {
                // After the test block, before the city and its streamed blocks
                int at = Mathf.Min(2, list.Count);
                list.Insert(at, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[MASAR] Driving school yard built: {ScenePath} (environment bake {(baked ? "OK" : "FAILED")})");
        }

        sealed class YardMaterials
        {
            public readonly Material Cone = MaterialLibrary.Solid("Yard_ConeOrange", new Color(0.95f, 0.36f, 0.06f), 0.45f);
            public readonly Material ConeBand = MaterialLibrary.Solid("Yard_ConeBand", new Color(0.92f, 0.92f, 0.9f), 0.6f);
            public readonly Material Post = MaterialLibrary.Solid("Yard_PostYellow", new Color(0.93f, 0.72f, 0.06f), 0.5f);
            public readonly Material PostBlack = MaterialLibrary.Solid("Yard_PostBlack", new Color(0.05f, 0.05f, 0.05f), 0.4f);
            public readonly Material Wall = MaterialLibrary.Solid("Yard_Wall", new Color(0.86f, 0.80f, 0.70f), 0.25f);
            public readonly Material WallCap = MaterialLibrary.Solid("Yard_WallCap", new Color(0.72f, 0.70f, 0.66f), 0.3f);
        }

        // ------------------------------------------------------------------ pad and surroundings

        static void BuildPad(MeshBatch b, CityMaterials m)
        {
            b[m.Asphalt].FloorRect(YardLayout.PadMinX, YardLayout.PadMinZ, YardLayout.PadMaxX, YardLayout.PadMaxZ, 0f, 7f);
            // Access lane from the building forecourt down to the pad
            b[m.Asphalt].FloorRect(-30f, YardLayout.PadMaxZ, -10f, 52.5f, 0f, 7f);
        }

        /// <summary>Raised paving between the pad and the wall, with a kerb on the pad side, and the forecourt.</summary>
        static void BuildSurrounds(MeshBatch b, CityMaterials m)
        {
            const float h = 0.15f;
            Slab(b, m.Pavers, m.Concrete, WallMinX, WallMinZ, WallMaxX, YardLayout.PadMinZ, h);                  // south strip
            Slab(b, m.Pavers, m.Concrete, WallMinX, YardLayout.PadMinZ, YardLayout.PadMinX, YardLayout.PadMaxZ, h); // west strip
            // East strip: behind the parallel kerb it is the kerb's own pavement
            Slab(b, m.Pavers, m.Concrete, YardLayout.PadMaxX, YardLayout.PadMinZ, WallMaxX, YardLayout.PadMaxZ, h);
            // North: forecourt in front of the school, split by the access lane
            Slab(b, m.Pavers, m.Concrete, WallMinX, YardLayout.PadMaxZ, -30f, WallMaxZ, h);
            Slab(b, m.Pavers, m.Concrete, -10f, YardLayout.PadMaxZ, WallMaxX, WallMaxZ, h);
            b[m.Asphalt].FloorRect(-30f, 52.5f, -10f, WallMaxZ, 0f, 7f);
        }

        static void Slab(MeshBatch b, Material top, Material side, float x0, float z0, float x1, float z1, float h)
        {
            if (x1 - x0 < 0.05f || z1 - z0 < 0.05f) return;
            b[top].FloorRect(x0, z0, x1, z1, h, 1.5f);
            b[side].Box(new Vector3(x0, 0f, z0), new Vector3(x1, h - 0.001f, z1), 1f, false, false);
        }

        /// <summary>The parallel-parking kerb (black and yellow, as on Jeddah streets) with its pavement, and a named collider for the examiner.</summary>
        static void BuildParallelKerb(MeshBatch b, CityMaterials m, Transform world)
        {
            float x0 = YardLayout.KerbX, x1 = YardLayout.KerbX + YardLayout.KerbWidth, h = YardLayout.KerbHeight;
            int i = 0;
            for (float z = YardLayout.KerbZ0; z < YardLayout.KerbZ1; z += 1f, i++)
                b[i % 2 == 0 ? m.KerbBlack : m.KerbYellow].Box(new Vector3(x0, 0f, z), new Vector3(x1, h, Mathf.Min(YardLayout.KerbZ1, z + 1f)), 1f, false, true);
            Slab(b, m.Pavers, m.Concrete, x1, YardLayout.KerbZ0, YardLayout.PadMaxX, YardLayout.KerbZ1, h);
            var col = new GameObject("YardKerb").AddComponent<BoxCollider>();
            col.transform.SetParent(world, false);
            col.center = new Vector3((x0 + YardLayout.PadMaxX) * 0.5f, h * 0.5f, (YardLayout.KerbZ0 + YardLayout.KerbZ1) * 0.5f);
            col.size = new Vector3(YardLayout.PadMaxX - x0, h, YardLayout.KerbZ1 - YardLayout.KerbZ0);
        }

        // ------------------------------------------------------------------ markings

        static void BuildMarkings(MeshBatch b, CityMaterials m, YardMaterials yard)
        {
            var w = b[m.PaintWhite];
            var y = b[m.PaintYellow];
            float hl = LineW * 0.5f;

            // 1. Slalom: a dashed centre line through the cones, start and finish lines
            for (float x = YardLayout.SlalomX0 - 8f; x < YardLayout.SlalomFinishX; x += 4f)
                w.FloorRect(x, YardLayout.SlalomZ - hl, x + 1.5f, YardLayout.SlalomZ + hl, Paint);
            CrossLine(w, YardLayout.SlalomX0 - 6f, YardLayout.SlalomZ, 4f);
            CrossLine(w, YardLayout.SlalomFinishX, YardLayout.SlalomZ, 4f);

            // 2. Reversing lane: two solid side lines and the far line
            float rz0 = YardLayout.ReverseZ - YardLayout.ReverseHalfWidth, rz1 = YardLayout.ReverseZ + YardLayout.ReverseHalfWidth;
            w.FloorRect(YardLayout.ReverseFarX, rz0 - LineW, YardLayout.ReverseEntryX, rz0, Paint);
            w.FloorRect(YardLayout.ReverseFarX, rz1, YardLayout.ReverseEntryX, rz1 + LineW, Paint);
            w.FloorRect(YardLayout.ReverseFarX - LineW, rz0 - LineW, YardLayout.ReverseFarX, rz1 + LineW, Paint);

            // 3. Bays: side lines and back line of the whole row; the target bay's entrance in yellow
            float bz0 = YardLayout.BayEntryZ, bz1 = YardLayout.BayEntryZ + YardLayout.BayDepth;
            for (int i = 0; i <= YardLayout.BayCount; i++)
            {
                float x = YardLayout.BayX0(i);
                w.FloorRect(x - hl, bz0, x + hl, bz1, Paint);
            }
            w.FloorRect(YardLayout.BayX0(0) - hl, bz1, YardLayout.BayX0(YardLayout.BayCount) + hl, bz1 + LineW, Paint);
            y.FloorRect(YardLayout.BayX0(YardLayout.TargetBay) + hl, bz0 - LineW, YardLayout.BayX0(YardLayout.TargetBay + 1) - hl, bz0, Paint + 0.0005f);
            // Aisle edge line in front of the bays
            for (float x = YardLayout.BayRowX0 - 20f; x < YardLayout.BayX0(YardLayout.BayCount) + 20f; x += 4f)
                w.FloorRect(x, YardLayout.BayEntryZ - 7.5f - hl, x + 1.5f, YardLayout.BayEntryZ - 7.5f + hl, Paint);

            // 4. Parallel box: outer line and the two ends (the kerb is the fourth side)
            var pr = YardLayout.ParallelRect;
            w.FloorRect(pr.xMin - LineW, pr.yMin, pr.xMin, pr.yMax, Paint);
            w.FloorRect(pr.xMin - LineW, pr.yMin - LineW, pr.xMax, pr.yMin, Paint);
            w.FloorRect(pr.xMin - LineW, pr.yMax, pr.xMax, pr.yMax + LineW, Paint);
            // Edge line along the kerb outside the box
            w.FloorRect(YardLayout.KerbX - 0.4f - LineW, YardLayout.KerbZ0, YardLayout.KerbX - 0.4f, pr.yMin - 6f, Paint);
            w.FloorRect(YardLayout.KerbX - 0.4f - LineW, pr.yMax + 6f, YardLayout.KerbX - 0.4f, YardLayout.KerbZ1, Paint);

            // Start boxes: a yellow outline 3 x 6 m around each exercise's start, along its direction
            for (int e = 0; e < YardLayout.ExerciseCount; e++)
            {
                var ex = (YardExercise)e;
                var p = YardLayout.StartPosition(ex);
                bool alongX = Mathf.Abs(Mathf.Sin(YardLayout.StartYaw(ex) * Mathf.Deg2Rad)) > 0.5f;
                float hx = alongX ? 3.2f : 1.5f, hz = alongX ? 1.5f : 3.2f;
                y.FloorRect(p.x - hx, p.z - hz, p.x + hx, p.z - hz + LineW, Paint);
                y.FloorRect(p.x - hx, p.z + hz - LineW, p.x + hx, p.z + hz, Paint);
                y.FloorRect(p.x - hx, p.z - hz, p.x - hx + LineW, p.z + hz, Paint);
                y.FloorRect(p.x + hx - LineW, p.z - hz, p.x + hx, p.z + hz, Paint);
            }
        }

        static void CrossLine(MeshBuilder w, float x, float zCenter, float halfLength) =>
            w.FloorRect(x - 0.15f, zCenter - halfLength, x + 0.15f, zCenter + halfLength, Paint);

        // ------------------------------------------------------------------ ramp

        /// <summary>The hill-start ramp: up at 10 %, a flat top, down; concrete sides and parapets; a stop line on the climb.</summary>
        static void BuildRamp(MeshBatch b, CityMaterials m)
        {
            float x0 = YardLayout.RampX0, x1 = YardLayout.RampX1, H = YardLayout.RampHeight;
            float z0 = YardLayout.RampUpZ0, za = YardLayout.RampTopZ0, zb = YardLayout.RampTopZ1, z1 = YardLayout.RampDownZ1;
            var a = b[m.Asphalt];
            // Surface: three sloped/flat quads (wound to face up)
            a.Quad(new Vector3(x0, 0f, z0), new Vector3(x0, H, za), new Vector3(x1, H, za), new Vector3(x1, 0f, z0), 0.15f);
            a.Quad(new Vector3(x0, H, za), new Vector3(x0, H, zb), new Vector3(x1, H, zb), new Vector3(x1, H, za), 0.15f);
            a.Quad(new Vector3(x0, H, zb), new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), new Vector3(x1, H, zb), 0.15f);
            // Stop line on the climb
            var w = b[m.PaintWhite];
            float sz = YardLayout.HillStopZ, sy = YardLayout.RampY(sz) + Paint + 0.004f, sy2 = YardLayout.RampY(sz + 0.3f) + Paint + 0.004f;
            w.Quad(new Vector3(x0 + 0.3f, sy, sz), new Vector3(x0 + 0.3f, sy2, sz + 0.3f), new Vector3(x1 - 0.3f, sy2, sz + 0.3f), new Vector3(x1 - 0.3f, sy, sz), 1f);
            // Side walls of the embankment and parapets, both sides
            foreach (float x in new[] { x0, x1 })
            {
                float outward = x == x0 ? -1f : 1f;
                SlopedWall(b[m.Concrete], x, outward, 0f, z0, za, zb, z1, H);
                // Parapet 0.8 m above the surface, 0.3 m thick, standing on the ramp's edge
                float px = x - outward * 0.15f;
                SlopedBlock(b[m.KerbYellow], px - 0.15f, px + 0.15f, z0 + 3f, za, zb, z1 - 3f, 0.8f);
            }
        }

        /// <summary>A vertical face from the ground up to the ramp surface along x, facing outward.</summary>
        static void SlopedWall(MeshBuilder b, float x, float outward, float y0, float z0, float za, float zb, float z1, float H)
        {
            float Y(float z) => YardLayout.RampY(z);
            foreach (var (s, e) in new[] { (z0, za), (za, zb), (zb, z1) })
            {
                var p0 = new Vector3(x, y0, s); var p1 = new Vector3(x, Y(s), s); var p2 = new Vector3(x, Y(e), e); var p3 = new Vector3(x, y0, e);
                // Quad's normal is cross(b - a, d - a): (p0, p1, p2, p3) faces +X
                if (outward > 0f) b.Quad(p0, p1, p2, p3, 0.5f); else b.Quad(p3, p2, p1, p0, 0.5f);
            }
        }

        /// <summary>A block that follows the ramp surface (parapet), from zs to ze, height h above the surface.</summary>
        static void SlopedBlock(MeshBuilder b, float x0, float x1, float zs, float za, float zb, float ze, float h)
        {
            float Y(float z) => YardLayout.RampY(z);
            var stations = new List<float> { zs, za, zb, ze };
            for (int k = 0; k < stations.Count - 1; k++)
            {
                float s = stations[k], e = stations[k + 1];
                Vector3 S(float x, float z, float up) => new Vector3(x, Y(z) + up, z);
                b.Quad(S(x0, s, h), S(x0, e, h), S(x1, e, h), S(x1, s, h), 0.5f);              // top
                b.Quad(S(x0, s, 0f), S(x0, e, 0f), S(x0, e, h), S(x0, s, h), 0.5f);            // west face
                b.Quad(S(x1, s, h), S(x1, e, h), S(x1, e, 0f), S(x1, s, 0f), 0.5f);            // east face
            }
            Vector3 P(float x, float z, float up) => new Vector3(x, Y(z) + up, z);
            b.Quad(P(x0, zs, 0f), P(x0, zs, h), P(x1, zs, h), P(x1, zs, 0f), 0.5f);              // south end (faces -Z)
            b.Quad(P(x1, ze, 0f), P(x1, ze, h), P(x0, ze, h), P(x0, ze, 0f), 0.5f);              // north end (faces +Z)
        }

        // ------------------------------------------------------------------ walls, building, greenery

        static void BuildWalls(Transform world, CityMaterials m)
        {
            var b = new MeshBatch();
            var yard = new YardMaterials();
            var wall = b[yard.Wall];
            var cap = b[yard.WallCap];
            void Seg(float xa, float za, float xb, float zb)
            {
                wall.Box(new Vector3(xa, 0f, za), new Vector3(xb, WallH, zb), 2f, false, false);
                cap.Box(new Vector3(xa - 0.05f, WallH, za - 0.05f), new Vector3(xb + 0.05f, WallH + 0.12f, zb + 0.05f), 1f, false, true);
            }
            Seg(WallMinX - WallT, WallMinZ - WallT, WallMaxX + WallT, WallMinZ);   // south
            Seg(WallMinX - WallT, WallMaxZ, WallMaxX + WallT, WallMaxZ + WallT);   // north
            Seg(WallMinX - WallT, WallMinZ, WallMinX, WallMaxZ);                   // west
            Seg(WallMaxX, WallMinZ, WallMaxX + WallT, WallMaxZ);                   // east
            foreach (var g in b.Flush(world, "YardWall", MeshDir, collider: true)) TestBlockBuilder.MarkStatic(g, occluder: true);
        }

        static void BuildBuilding(Transform world, CityMaterials m)
        {
            var parent = new GameObject("SchoolBuilding").transform;
            parent.SetParent(world, false);
            var batch = new MeshBatch();
            var pos = new Vector3(25f, 0.15f, 64f);
            var spec = new BuildingKit.Spec { Width = 44f, Depth = 14f, Floors = 2, FloorHeight = 3.6f, GroundHeight = 4.4f, Shops = false, PlasterIndex = 0, Seed = 512, BalconyChance = 0f, AcChance = 0.8f, StoneGround = true };
            BuildingKit.Apartment(batch, m, pos, 180f, spec);
            foreach (var g in batch.Flush(parent, "SchoolBuilding", MeshDir, collider: false)) TestBlockBuilder.MarkStatic(g, occluder: true);
            float h = spec.GroundHeight + spec.Floors * spec.FloorHeight;
            var col = parent.gameObject.AddComponent<BoxCollider>();
            col.center = pos + Vector3.up * h * 0.5f;
            col.size = new Vector3(spec.Width, h, spec.Depth);
        }

        static void BuildGreenery(Transform world, CityMaterials m)
        {
            PalmKit.BuildVariants();
            var palms = new GameObject("DatePalms").transform;
            palms.SetParent(world, false);
            int seed = 300;
            for (float x = WallMinX + 4f; x < WallMaxX - 3f; x += 11f)
            {
                PalmKit.Place(palms, m, new Vector3(x, 0.15f, WallMinZ + 3.5f), seed++);
                if (x < -32f || x > -8f) PalmKit.Place(palms, m, new Vector3(x, 0.15f, YardLayout.PadMaxZ + 3f), seed++);
            }
            for (float z = WallMinZ + 12f; z < YardLayout.PadMaxZ; z += 12f)
                PalmKit.Place(palms, m, new Vector3(WallMinX + 3.5f, 0.15f, z), seed++);
            var batch = new MeshBatch();
            for (float x = -60f; x <= 60f; x += 30f)
                BuildingKit.StreetLight(batch, m, new Vector3(x, 0.15f, YardLayout.PadMinZ - 2f), false, 0f);
            foreach (var g in batch.Flush(world, "YardLights", MeshDir, collider: false)) TestBlockBuilder.MarkStatic(g, occluder: false);
        }

        // ------------------------------------------------------------------ cones and posts

        static Mesh s_ConeMesh, s_PostMesh;

        static void BuildMarkers(Transform world, YardMaterials yard)
        {
            var parent = new GameObject("YardMarkers").transform;
            parent.SetParent(world, false);
            s_ConeMesh = SaveMesh(ConeBuilder(), "Yard_Cone");
            s_PostMesh = SaveMesh(PostBuilder(), "Yard_Post");

            // Slalom cones
            for (int i = 0; i < YardLayout.SlalomCones; i++)
                Cone(parent, yard, new Vector3(YardLayout.SlalomConeX(i), 0f, YardLayout.SlalomZ), YardExercise.Slalom, i);
            // Reversing lane: posts every 6 m on both sides, 0.3 m outside the lines
            int k = 0;
            for (float x = YardLayout.ReverseFarX; x <= YardLayout.ReverseEntryX + 0.01f; x += 6f)
                foreach (int side in new[] { -1, 1 })
                    Post(parent, yard, new Vector3(x, 0f, YardLayout.ReverseZ + side * (YardLayout.ReverseHalfWidth + 0.35f)), YardExercise.Reverse, k++);
            // Target bay: posts at the back corners, just outside the lines
            var br = YardLayout.TargetBayRect;
            Post(parent, yard, new Vector3(br.xMin - 0.25f, 0f, br.yMax + 0.3f), YardExercise.Bay, 0);
            Post(parent, yard, new Vector3(br.xMax + 0.25f, 0f, br.yMax + 0.3f), YardExercise.Bay, 1);
            // Parallel box: posts at the two outer corners and on the kerb line at both ends
            var pr = YardLayout.ParallelRect;
            Post(parent, yard, new Vector3(pr.xMin - 0.3f, 0f, pr.yMin - 0.3f), YardExercise.Parallel, 0);
            Post(parent, yard, new Vector3(pr.xMin - 0.3f, 0f, pr.yMax + 0.3f), YardExercise.Parallel, 1);
            Post(parent, yard, new Vector3(YardLayout.KerbX + 0.15f, YardLayout.KerbHeight, pr.yMin - 0.3f), YardExercise.Parallel, 2);
            Post(parent, yard, new Vector3(YardLayout.KerbX + 0.15f, YardLayout.KerbHeight, pr.yMax + 0.3f), YardExercise.Parallel, 3);
        }

        static MeshBuilder ConeBuilder()
        {
            var b = new MeshBuilder();
            b.BoxC(new Vector3(0f, 0.02f, 0f), new Vector3(0.38f, 0.04f, 0.38f));
            b.Cylinder(new Vector3(0f, 0.04f, 0f), 0.16f, 0.035f, 0.68f, 16, true);
            return b;
        }

        static MeshBuilder PostBuilder()
        {
            var b = new MeshBuilder();
            b.Cylinder(Vector3.zero, 0.12f, 0.12f, 0.05f, 12, true);
            b.Cylinder(new Vector3(0f, 0.05f, 0f), 0.045f, 0.04f, 0.95f, 12, true);
            return b;
        }

        static Mesh SaveMesh(MeshBuilder b, string name)
        {
            b.FixWinding();
            var mesh = b.ToMesh(name);
            string path = $"{MeshDir}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Cone(Transform parent, YardMaterials yard, Vector3 pos, YardExercise ex, int index)
        {
            var go = new GameObject($"Cone_{ex}_{index}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = s_ConeMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = yard.Cone;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.02f, 0f); box.size = new Vector3(0.38f, 0.04f, 0.38f);
            var cap = go.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.38f, 0f); cap.radius = 0.1f; cap.height = 0.72f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            rb.centerOfMass = new Vector3(0f, 0.12f, 0f);
            var mk = go.AddComponent<YardMarker>();
            mk.exercise = ex; mk.index = index; mk.isCone = true;
        }

        static void Post(Transform parent, YardMaterials yard, Vector3 pos, YardExercise ex, int index)
        {
            var go = new GameObject($"Post_{ex}_{index}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = s_PostMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = index % 2 == 0 ? yard.Post : yard.PostBlack;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.5f, 0f); cap.radius = 0.06f; cap.height = 1.0f;
            var mk = go.AddComponent<YardMarker>();
            mk.exercise = ex; mk.index = index; mk.isCone = false;
        }
    }
}
