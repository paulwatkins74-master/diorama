using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MatronsRise.DrowCave.EditorTools
{
    /// <summary>
    /// Tools > Matrons Rise > Drow Cave Generator.
    /// Builds a complete Underdark cavern: craggy walls and roof, a perfectly flat building floor,
    /// rock formations, animated glowing fungus, spores, mist, lighting and post-processing.
    /// </summary>
    public class DrowCaveGenerator : EditorWindow
    {
        [SerializeField] CaveSettings settings = new CaveSettings();
        [SerializeField] bool newScene = true;
        Vector2 scroll;
        SerializedObject so;

        [MenuItem("Tools/Matrons Rise/Drow Cave Generator")]
        public static void Open()
        {
            var w = GetWindow<DrowCaveGenerator>("Drow Cave");
            w.minSize = new Vector2(360, 520);
        }

        [MenuItem("Tools/Matrons Rise/Generate Drow Cave (default settings)")]
        public static void GenerateDefault() => Generate(new CaveSettings(), true);

        void OnEnable() { so = new SerializedObject(this); }

        void OnGUI()
        {
            so.Update();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox(
                "Builds a lifelike drow cavern with a flat, clear floor in the middle for your buildings " +
                "(the gold circle in the Scene view). Everything outside the circle is rock, formations and glowing fungus.",
                MessageType.Info);
            if (!IsURP())
                EditorGUILayout.HelpBox("This project isn't using URP. The cave shaders are made for URP and will show pink until URP is active.", MessageType.Warning);
            EditorGUILayout.PropertyField(so.FindProperty("settings"), new GUIContent("Cave Settings"), true);
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(so.FindProperty("newScene"), new GUIContent("Create a new scene", "Off = build into the scene that is open now."));
            so.ApplyModifiedProperties();
            EditorGUILayout.Space();
            if (GUILayout.Button("Generate Cave", GUILayout.Height(36))) Generate(settings, newScene);
            if (GUILayout.Button("New Random Seed")) { settings.seed = UnityEngine.Random.Range(1, 99999); }
            EditorGUILayout.EndScrollView();
        }

        // =====================================================================================

        public static string Root
        {
            get
            {
                var guid = AssetDatabase.FindAssets("CaveRock t:Shader").FirstOrDefault();
                if (guid == null) return "Assets/MatronsRise/DrowCave";
                string p = AssetDatabase.GUIDToAssetPath(guid);          // .../Shaders/CaveRock.shader
                return System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(p)).Replace('\\', '/');
            }
        }

        public static bool IsURP()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            return rp != null && rp.GetType().FullName.Contains("Universal");
        }

        public static void Generate(CaveSettings s, bool createScene)
        {
            if (createScene && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var started = DateTime.Now;
            try
            {
                string root = Root;
                string gen = root + "/Generated";
                if (AssetDatabase.IsValidFolder(gen)) AssetDatabase.DeleteAsset(gen);
                AssetDatabase.CreateFolder(root, "Generated");
                AssetDatabase.CreateFolder(gen, "Textures");
                AssetDatabase.CreateFolder(gen, "Prefabs");

                var tex = CaveTextureBaker.BakeAll(gen + "/Textures", s.textureSize, s.seed);
                var mats = MakeMaterials(gen, tex, s);

                Scene scene;
                if (createScene)
                {
                    scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                }
                else
                {
                    scene = SceneManager.GetActiveScene();
                    var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Drow Cave");
                    if (old) Object.DestroyImmediate(old);
                }

                var shape = new CaveShape(s);
                var meshAssetPath = gen + "/CaveMeshes.asset";
                var meshes = new MeshStore(meshAssetPath);

                var rootGO = new GameObject("Drow Cave");
                rootGO.AddComponent<CaveAmbience>();

                Progress("Shaping the cave walls...", 0.6f);
                BuildRock(rootGO.transform, shape, mats, meshes);

                var area = new GameObject("Building Floor (keep clear)").AddComponent<CaveBuildArea>();
                area.radius = s.buildRadius;
                area.transform.SetParent(rootGO.transform, false);

                Progress("Growing rock formations...", 0.7f);
                var rng = new Rng(s.seed * 7 + 1);
                var formations = Child(rootGO.transform, "Formations");
                var bases = BuildFormations(formations, shape, mats, meshes, rng);

                Progress("Growing glowing fungus...", 0.8f);
                var fungusRoot = Child(rootGO.transform, "Glowing Fungus");
                var prefabs = BuildFungusPrefabs(gen + "/Prefabs", mats, meshes, s);
                PlaceFungus(fungusRoot, shape, prefabs, rng, bases);

                Progress("Spores, mist and light...", 0.9f);
                BuildAtmosphere(Child(rootGO.transform, "Atmosphere"), shape, mats, rng, s);
                BuildLighting(rootGO.transform, shape, s);
                BuildPostProcessing(rootGO.transform, gen);
                if (createScene) BuildCamera(rootGO.transform, s);

                meshes.Save();

                if (createScene)
                {
                    EditorSceneManager.SaveScene(scene, root + "/DrowCave.unity");
                }
                else EditorSceneManager.MarkSceneDirty(scene);

                PrefabUtility.SaveAsPrefabAsset(rootGO, gen + "/Prefabs/DrowCave_Complete.prefab");
                Selection.activeGameObject = area.gameObject;
                SceneView.lastActiveSceneView?.FrameSelected();
                Debug.Log($"[Drow Cave] Built in {(DateTime.Now - started).TotalSeconds:0.0}s. Flat building floor: radius {s.buildRadius} m at y = 0. " +
                          "Tip: in your URP Renderer asset set Rendering Path to Forward+ so all the fungus lights show.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void Progress(string msg, float p) => EditorUtility.DisplayProgressBar("Drow Cave", msg, p);

        static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // ------------------------------------------------------------------ materials

        public class Mats
        {
            public Material wall, floor, formation, boulder;
            public Material[] giant, small, shelf;
            public Material threads, spore, sporeViolet, mist, glowMist;
            public Color[] giantGlow, smallGlow, shelfGlow;
        }

        static Material NewMat(string folder, string name, string shader)
        {
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogError("[Drow Cave] Missing shader " + shader); sh = Shader.Find("Standard"); }
            var m = new Material(sh) { name = name, enableInstancing = true };
            AssetDatabase.CreateAsset(m, folder + "/" + name + ".mat");
            return m;
        }

        static Mats MakeMaterials(string gen, CaveTextureBaker.Result t, CaveSettings s)
        {
            AssetDatabase.CreateFolder(gen, "Materials");
            string f = gen + "/Materials";
            var m = new Mats();

            Material Rock(string name, Texture2D a, Texture2D n, Texture2D mask, float tiling, float macro, Color tint, float wet, float flatten, float lichen)
            {
                var mat = NewMat(f, name, "MatronsRise/CaveRock");
                mat.SetTexture("_BaseMap", a);
                mat.SetTexture("_NormalMap", n);
                mat.SetTexture("_MaskMap", mask);
                mat.SetFloat("_Tiling", tiling);
                mat.SetFloat("_MacroTiling", macro);
                mat.SetColor("_Tint", tint);
                mat.SetFloat("_WetAmount", wet);
                mat.SetFloat("_FloorFlatten", flatten);
                mat.SetFloat("_LichenIntensity", lichen);
                mat.SetColor("_LichenColor", s.glowA);
                mat.SetColor("_LichenColor2", s.glowB);
                return mat;
            }

            m.wall = Rock("CaveWall", t.rockAlbedo, t.rockNormal, t.rockMask, 0.16f, 0.027f, new Color(0.42f, 0.40f, 0.46f), 0.35f, 0f, 1.8f);
            m.floor = Rock("CaveFloor", t.floorAlbedo, t.floorNormal, t.floorMask, 0.21f, 0.033f, new Color(0.46f, 0.43f, 0.44f), 0.5f, 1f, 1.2f);
            m.floor.SetFloat("_NormalStrength", 1.0f);
            m.floor.SetFloat("_StrataAmount", 0f);
            m.formation = Rock("Formations", t.rockAlbedo, t.rockNormal, t.rockMask, 0.45f, 0.08f, new Color(0.52f, 0.48f, 0.5f), 0.65f, 0f, 1.2f);
            m.formation.SetFloat("_WetSmoothness", 0.85f);
            m.formation.SetFloat("_StrataScale", 2.2f);
            m.boulder = Rock("Boulders", t.rockAlbedo, t.rockNormal, t.rockMask, 0.3f, 0.06f, new Color(0.44f, 0.42f, 0.47f), 0.3f, 0f, 1.6f);

            Material Fungus(string name, Color cap, Color stem, Color g1, Color g2, float intensity, float sway, float swaySpeed, float pulse)
            {
                var mat = NewMat(f, name, "MatronsRise/GlowFungus");
                mat.SetTexture("_DetailMap", t.fungusDetail);
                mat.SetColor("_CapColor", cap);
                mat.SetColor("_StemColor", stem);
                mat.SetColor("_GlowColor", g1);
                mat.SetColor("_GlowColor2", g2);
                mat.SetFloat("_GlowIntensity", intensity);
                mat.SetFloat("_SwayAmount", sway);
                mat.SetFloat("_SwaySpeed", swaySpeed);
                mat.SetFloat("_PulseSpeed", pulse);
                return mat;
            }

            Color gold = new Color(0.88f, 0.70f, 0.35f);   // Matrons Rise gold
            m.giant = new[]
            {
                Fungus("Giant_CyanLantern", new Color(0.10f, 0.13f, 0.22f), new Color(0.20f, 0.19f, 0.25f), s.glowA, Color.Lerp(s.glowA, s.glowB, 0.4f), 5.5f, 0.06f, 0.45f, 0.75f),
                Fungus("Giant_VioletMatron", new Color(0.22f, 0.10f, 0.32f), new Color(0.24f, 0.18f, 0.26f), s.glowB, s.glowC, 6f, 0.06f, 0.4f, 0.65f),
                Fungus("Giant_EmberGold", new Color(0.26f, 0.17f, 0.11f), new Color(0.25f, 0.21f, 0.2f), gold, new Color(1f, 0.45f, 0.25f), 4.5f, 0.05f, 0.42f, 0.7f),
            };
            m.giantGlow = new[] { s.glowA, s.glowB, gold };
            m.small = new[]
            {
                Fungus("Small_TealBonnet", new Color(0.12f, 0.2f, 0.22f), new Color(0.26f, 0.28f, 0.3f), new Color(0.3f, 1f, 0.82f), s.glowA, 7f, 0.018f, 0.9f, 1.1f),
                Fungus("Small_Magenta", new Color(0.28f, 0.1f, 0.22f), new Color(0.3f, 0.24f, 0.3f), s.glowC, s.glowB, 7f, 0.018f, 0.85f, 1.2f),
                Fungus("Small_Violet", new Color(0.18f, 0.1f, 0.3f), new Color(0.27f, 0.24f, 0.32f), s.glowB, s.glowA, 7f, 0.018f, 0.95f, 1.0f),
            };
            m.smallGlow = new[] { new Color(0.3f, 1f, 0.82f), s.glowC, s.glowB };
            m.shelf = new[]
            {
                Fungus("Shelf_Gold", new Color(0.3f, 0.2f, 0.1f), new Color(0.2f, 0.15f, 0.1f), gold, new Color(1f, 0.55f, 0.3f), 5f, 0.0f, 0.5f, 0.55f),
                Fungus("Shelf_Cyan", new Color(0.1f, 0.16f, 0.2f), new Color(0.12f, 0.14f, 0.18f), s.glowA, new Color(0.4f, 0.7f, 1f), 5f, 0.0f, 0.5f, 0.6f),
            };
            m.shelfGlow = new[] { gold, s.glowA };
            m.threads = Fungus("GlowThreads", new Color(0.05f, 0.05f, 0.07f), new Color(0.05f, 0.05f, 0.07f), new Color(0.55f, 0.9f, 1f), new Color(0.7f, 0.75f, 1f), 14f, 0.07f, 0.5f, 0.5f);
            m.threads.SetFloat("_RimGlow", 0f);
            m.threads.SetFloat("_CapTranslucency", 0f);

            Material Particle(string name, Texture2D tex, Color tint, bool additive)
            {
                var mat = NewMat(f, name, "MatronsRise/CaveParticle");
                mat.SetTexture("_MainTex", tex);
                mat.SetColor("_TintColor", tint);
                mat.SetFloat("_SrcBlend", additive ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = 3000;
                return mat;
            }
            m.spore = Particle("Spores", t.sporeDot, new Color(1f, 1f, 1f, 1f) * 2.2f, true);
            m.sporeViolet = Particle("SporesViolet", t.sporeDot, new Color(1f, 1f, 1f, 1f) * 1.6f, true);
            m.mist = Particle("Mist", t.mistPuff, new Color(0.16f, 0.13f, 0.22f, 0.55f), false);
            m.mist.SetFloat("_NearFade", 6f);
            m.glowMist = Particle("GlowHaze", t.mistPuff, new Color(1f, 1f, 1f, 1f) * 0.12f, true);
            m.glowMist.SetFloat("_NearFade", 6f);
            return m;
        }

        // ------------------------------------------------------------------ meshes on disk

        class MeshStore
        {
            readonly string path;
            readonly List<Mesh> list = new List<Mesh>();
            public MeshStore(string p) { path = p; }
            public Mesh Add(Mesh m)
            {
                if (list.Count == 0) AssetDatabase.CreateAsset(m, path);
                else AssetDatabase.AddObjectToAsset(m, path);
                list.Add(m);
                return m;
            }
            public void Save() { AssetDatabase.SaveAssets(); }
        }

        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat, bool collider, bool isStatic, ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (isStatic)
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.ReflectionProbeStatic);
            return go;
        }

        // ------------------------------------------------------------------ rock

        static void BuildRock(Transform root, CaveShape shape, Mats mats, MeshStore store)
        {
            var s = shape.s;
            var rock = Child(root, "Cave Rock");
            var walls = Child(rock, "Walls and Roof");
            foreach (var c in CaveMeshBuilder.BuildShell(shape, s.wallSegments, s.wallRings, 16, 3))
                MeshObject(c.name, walls, store.Add(c.mesh), mats.wall, true, true);
            var ground = Child(rock, "Ground");
            foreach (var c in CaveMeshBuilder.BuildGround(shape, s.wallSegments, 16, out _))
                MeshObject(c.name, ground, store.Add(c.mesh), mats.floor, true, true);
        }

        // ------------------------------------------------------------------ formations

        struct Spot { public Vector3 pos; public float size; }

        static float WallR(CaveShape shape, float theta) => shape.BaseRadius(theta) * 0.92f;

        static List<Spot> BuildFormations(Transform root, CaveShape shape, Mats mats, MeshStore store, Rng rng)
        {
            var s = shape.s;
            var bases = new List<Spot>();

            // Stalactites hanging from the roof, often in little families.
            var stalactiteMeshes = new Mesh[10];
            for (int i = 0; i < stalactiteMeshes.Length; i++)
                stalactiteMeshes[i] = store.Add(CaveMeshBuilder.BuildStalactite(s.seed * 100 + i, 1f, 0.13f));
            var tites = Child(root, "Stalactites");
            int made = 0, guard = 0;
            while (made < s.stalactites && guard++ < s.stalactites * 20)
            {
                float th = rng.Range(0f, Mathf.PI * 2f);
                float ph = rng.Range(0.3f, 1.45f);
                Vector3 p = shape.ShellPoint(th, ph);
                int family = rng.Range(1, 5);
                for (int k = 0; k < family && made < s.stalactites; k++)
                {
                    Vector3 q = p + new Vector3(rng.Range(-2.5f, 2.5f), 0, rng.Range(-2.5f, 2.5f)) * (k == 0 ? 0f : 1f);
                    float qth = Mathf.Atan2(q.z, q.x);
                    float y = shape.CeilingHeight(q.x, q.z);
                    float floorY = shape.GroundHeight(q.x, q.z);
                    float room = y - floorY;
                    if (room < 6f) continue;
                    float len = Mathf.Min(room * 0.4f, rng.Range(1.2f, 4f) * (k == 0 ? rng.Range(1f, 2.6f) : 1f));
                    var go = MeshObject("Stalactite", tites, rng.Pick(stalactiteMeshes), mats.formation, false, true);
                    go.transform.position = new Vector3(q.x, y + 0.3f, q.z);
                    float girth = rng.Range(0.7f, 1.4f);
                    go.transform.localScale = new Vector3(len * girth, len, len * girth);
                    go.transform.rotation = Quaternion.Euler(0, rng.Range(0f, 360f), 0);
                    made++;
                }
            }

            // Stalagmites on the rubble slope.
            var stalagmiteMeshes = new Mesh[8];
            for (int i = 0; i < stalagmiteMeshes.Length; i++)
                stalagmiteMeshes[i] = store.Add(CaveMeshBuilder.BuildStalagmite(s.seed * 200 + i, 1f, 0.28f));
            var mites = Child(root, "Stalagmites");
            for (int i = 0; i < s.stalagmites; i++)
            {
                float th = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(s.buildRadius + 6f, WallR(shape, th) - 1f);
                Vector3 p = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
                p.y = shape.GroundHeight(p.x, p.z) - 0.2f;
                float h = rng.Range(1f, 6.5f) * Mathf.Lerp(0.6f, 1.2f, Mathf.InverseLerp(s.buildRadius, WallR(shape, th), r));
                var go = MeshObject("Stalagmite", mites, rng.Pick(stalagmiteMeshes), mats.formation, true, true);
                go.transform.position = p;
                float girth = rng.Range(0.75f, 1.5f);
                go.transform.localScale = new Vector3(h * girth, h, h * girth);
                go.transform.rotation = Quaternion.Euler(0, rng.Range(0f, 360f), 0);
                bases.Add(new Spot { pos = p, size = h * 0.3f * girth });
            }

            // Great columns where roof meets floor.
            var cols = Child(root, "Columns");
            for (int i = 0; i < s.columns; i++)
            {
                float th = (i + rng.Range(0.2f, 0.8f)) / Mathf.Max(1, s.columns) * Mathf.PI * 2f;
                float r = rng.Range(s.buildRadius + 9f, Mathf.Max(s.buildRadius + 10f, WallR(shape, th) - 6f));
                Vector3 p = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
                p.y = shape.GroundHeight(p.x, p.z);
                float top = shape.CeilingHeight(p.x, p.z);
                float h = top - p.y;
                if (h < 5f) continue;
                float rad = rng.Range(1.6f, 4.2f);
                var mesh = store.Add(CaveMeshBuilder.BuildColumn(s.seed * 300 + i, h, rad));
                var go = MeshObject("Column", cols, mesh, mats.formation, true, true);
                go.transform.position = p;
                go.transform.rotation = Quaternion.Euler(0, rng.Range(0f, 360f), 0);
                bases.Add(new Spot { pos = p, size = rad * 1.4f });
            }

            // Boulders and scree.
            var boulderMeshes = new Mesh[12];
            for (int i = 0; i < boulderMeshes.Length; i++)
                boulderMeshes[i] = store.Add(CaveMeshBuilder.BuildBoulder(s.seed * 400 + i));
            var bould = Child(root, "Boulders");
            int total = s.boulders + s.boulders * 3 / 4;
            for (int i = 0; i < total; i++)
            {
                bool scree = i >= s.boulders;
                float th = rng.Range(0f, Mathf.PI * 2f);
                float wall = WallR(shape, th);
                float size = scree ? rng.Range(0.12f, 0.55f) : Mathf.Lerp(0.5f, 5.5f, Mathf.Pow(rng.Value, 2.2f));
                float minR = s.buildRadius + size + (scree ? 0.6f : 2.5f);
                float t01 = scree ? Mathf.Pow(rng.Value, 1.8f) * 0.45f : Mathf.Pow(rng.Value, 0.6f);
                float r = Mathf.Lerp(minR, wall + 1f, t01);
                Vector3 p = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
                p.y = shape.GroundHeight(p.x, p.z) - size * rng.Range(0.1f, 0.35f);
                var go = MeshObject(scree ? "Scree" : "Boulder", bould, rng.Pick(boulderMeshes), mats.boulder, !scree, true,
                                    scree ? ShadowCastingMode.Off : ShadowCastingMode.On);
                go.transform.position = p;
                go.transform.rotation = Quaternion.Euler(rng.Range(-12f, 12f), rng.Range(0f, 360f), rng.Range(-12f, 12f));
                go.transform.localScale = new Vector3(size * rng.Range(0.8f, 1.3f), size * rng.Range(0.6f, 1.1f), size * rng.Range(0.8f, 1.3f));
                if (!scree && size > 1.2f) bases.Add(new Spot { pos = p, size = size });
            }
            return bases;
        }

        // ------------------------------------------------------------------ fungus

        class FungusPrefabs
        {
            public GameObject[] giants, clusters, shelves, threads;
            public Color[] clusterGlow;
        }

        static FungusPrefabs BuildFungusPrefabs(string folder, Mats mats, MeshStore store, CaveSettings s)
        {
            var fp = new FungusPrefabs();
            var tmp = new GameObject("tmp");

            // Giant mushrooms: each has a breathing light under the cap and spores drifting from the gills.
            fp.giants = new GameObject[9];
            for (int i = 0; i < fp.giants.Length; i++)
            {
                int pal = i % mats.giant.Length;
                var mesh = store.Add(FungusMeshBuilder.GiantMushroom(s.seed * 500 + i));
                var go = MeshObject("GiantMushroom_" + i, tmp.transform, mesh, mats.giant[pal], true, false, ShadowCastingMode.Off);
                Bounds b = mesh.bounds;
                float capR = Mathf.Max(b.extents.x, b.extents.z);
                AddGlowLight(go.transform, new Vector3(b.center.x, b.max.y * 0.78f, b.center.z), mats.giantGlow[pal], 9f, capR * 3.6f, 0.65f);
                AddSpores(go.transform, new Vector3(b.center.x, b.max.y * 0.8f, b.center.z), capR * 0.7f, mats.giantGlow[pal], i % 2 == 0 ? mats.spore : mats.sporeViolet, 5f);
                fp.giants[i] = Save(go, folder);
            }

            fp.clusters = new GameObject[12];
            fp.clusterGlow = new Color[12];
            for (int i = 0; i < fp.clusters.Length; i++)
            {
                int pal = i % mats.small.Length;
                var mesh = store.Add(FungusMeshBuilder.SmallCluster(s.seed * 600 + i, 1f));
                var go = MeshObject("FungusCluster_" + i, tmp.transform, mesh, mats.small[pal], false, false, ShadowCastingMode.Off);
                fp.clusterGlow[i] = mats.smallGlow[pal];
                fp.clusters[i] = Save(go, folder);
            }

            fp.shelves = new GameObject[6];
            for (int i = 0; i < fp.shelves.Length; i++)
            {
                int pal = i % mats.shelf.Length;
                var mesh = store.Add(FungusMeshBuilder.ShelfFungus(s.seed * 700 + i));
                var go = MeshObject("ShelfFungus_" + i, tmp.transform, mesh, mats.shelf[pal], false, false, ShadowCastingMode.Off);
                Bounds b = mesh.bounds;
                AddGlowLight(go.transform, new Vector3(0, b.center.y, b.max.z + 0.4f), mats.shelfGlow[pal], 3f, 5f, 0.5f);
                fp.shelves[i] = Save(go, folder);
            }

            fp.threads = new GameObject[5];
            for (int i = 0; i < fp.threads.Length; i++)
            {
                var mesh = store.Add(FungusMeshBuilder.GlowThreads(s.seed * 800 + i));
                var go = MeshObject("GlowThreads_" + i, tmp.transform, mesh, mats.threads, false, false, ShadowCastingMode.Off);
                fp.threads[i] = Save(go, folder);
            }
            Object.DestroyImmediate(tmp);
            return fp;
        }

        static GameObject Save(GameObject go, string folder)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, folder + "/" + go.name + ".prefab");
            return prefab;
        }

        static Light AddGlowLight(Transform parent, Vector3 localPos, Color color, float intensity, float range, float pulseMin)
        {
            var lg = new GameObject("Glow Light");
            lg.transform.SetParent(parent, false);
            lg.transform.localPosition = localPos;
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.Auto;
            var g = lg.AddComponent<FungusGlowLight>();
            g.fungusRoot = parent;
            g.peakIntensity = intensity;
            g.pulseMin = pulseMin;
            g.pulseSpeed = 0.7f;
            return l;
        }

        static ParticleSystem AddSpores(Transform parent, Vector3 localPos, float radius, Color glow, Material mat, float rate)
        {
            var go = new GameObject("Spores");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(glow, Color.Lerp(glow, Color.white, 0.5f));
            main.gravityModifier = -0.004f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;
            var noise = ps.noise;
            noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.35f; noise.scrollSpeed = 0.15f; noise.quality = ParticleSystemNoiseQuality.Medium;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.maxParticleSize = 0.05f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot, float scale)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        static void PlaceFungus(Transform root, CaveShape shape, FungusPrefabs fp, Rng rng, List<Spot> bases)
        {
            var s = shape.s;
            float floorEdge = s.buildRadius + 0.6f;
            int clusterIndex = 0;
            var lightsRoot = Child(root, "Small Fungus Lights");

            void Cluster(Transform parent, Vector3 pos, float scale)
            {
                int pick = rng.Range(0, fp.clusters.Length);
                var go = Place(fp.clusters[pick], parent, pos, Quaternion.Euler(0, rng.Range(0f, 360f), 0), scale);
                if (clusterIndex++ % 3 == 0)
                {
                    var l = AddGlowLight(lightsRoot, Vector3.zero, fp.clusterGlow[pick], 1.6f * scale, 3.5f * scale, 0.5f);
                    l.transform.position = pos + Vector3.up * 0.45f * scale;
                    l.GetComponent<FungusGlowLight>().fungusRoot = go.transform;
                }
            }

            bool OnFloor(Vector3 p, float margin) => new Vector2(p.x, p.z).magnitude < s.buildRadius + margin;

            // Groves on the slope between the floor and the walls.
            for (int g = 0; g < s.fungusGroves; g++)
            {
                float th = (g + rng.Range(0.15f, 0.85f)) / Mathf.Max(1, s.fungusGroves) * Mathf.PI * 2f;
                float wall = WallR(shape, th);
                float r = Mathf.Lerp(s.buildRadius + 7f, wall - 7f, rng.Range(0.15f, 0.6f));
                r = Mathf.Max(r, s.buildRadius + 7f);
                Vector3 c = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
                var grove = Child(root, "Grove " + (g + 1));
                grove.position = new Vector3(c.x, shape.GroundHeight(c.x, c.z), c.z);

                for (int k = 0; k < s.giantsPerGrove; k++)
                {
                    Vector2 o = rng.InsideUnitCircle() * 7f;
                    Vector3 p = c + new Vector3(o.x, 0, o.y);
                    if (OnFloor(p, 4f)) p = p.normalized * (s.buildRadius + 4f + rng.Range(0f, 3f));
                    p.y = shape.GroundHeight(p.x, p.z) - 0.1f;
                    Place(rng.Pick(fp.giants), grove, p, Quaternion.Euler(0, rng.Range(0f, 360f), 0), rng.Range(0.75f, 1.3f));
                }
                for (int k = 0; k < s.smallClustersPerGrove; k++)
                {
                    Vector2 o = rng.InsideUnitCircle() * 12f;
                    Vector3 p = c + new Vector3(o.x, 0, o.y);
                    if (OnFloor(p, 0.6f)) continue;
                    p.y = shape.GroundHeight(p.x, p.z) - 0.03f;
                    Cluster(grove, p, rng.Range(0.7f, 1.8f));
                }
            }

            // Fungus at the feet of boulders, stalagmites and columns.
            var scattered = Child(root, "Scattered Clusters");
            foreach (var b in bases)
            {
                if (!rng.Chance(0.35f)) continue;
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 p = b.pos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (b.size * 0.9f + 0.3f);
                if (OnFloor(p, 0.6f)) continue;
                p.y = shape.GroundHeight(p.x, p.z) - 0.03f;
                Cluster(scattered, p, rng.Range(0.6f, 1.4f));
            }

            // A soft glowing fringe right at the edge of the building floor (never on it).
            if (s.fungusAtFloorEdge)
            {
                var edge = Child(root, "Floor Edge Clusters");
                int n = Mathf.RoundToInt(s.buildRadius * 0.5f);
                for (int i = 0; i < n; i++)
                {
                    float th = rng.Range(0f, Mathf.PI * 2f);
                    float r = floorEdge + rng.Range(0.2f, 2.5f);
                    Vector3 p = new Vector3(Mathf.Cos(th) * r, 0, Mathf.Sin(th) * r);
                    p.y = shape.GroundHeight(p.x, p.z) - 0.02f;
                    Cluster(edge, p, rng.Range(0.4f, 0.9f));
                }
            }

            // Shelf fungus stepping up the walls.
            var shelves = Child(root, "Wall Shelf Fungus");
            int placed = 0, guard = 0;
            while (placed < s.shelfFungusGroups && guard++ < s.shelfFungusGroups * 30)
            {
                float th = rng.Range(0f, Mathf.PI * 2f);
                float ph = rng.Range(0.02f, 0.42f);
                Vector3 p = shape.ShellPoint(th, ph);
                if (p.y < shape.GroundHeight(p.x * 0.97f, p.z * 0.97f) + 0.6f) continue;
                Vector3 n = shape.ShellNormal(th, ph);
                Vector3 outDir = new Vector3(n.x, 0, n.z);
                if (outDir.sqrMagnitude < 0.05f) continue;
                outDir.Normalize();
                Place(rng.Pick(fp.shelves), shelves, p - outDir * 0.15f, Quaternion.LookRotation(outDir, Vector3.up), rng.Range(1f, 2.6f));
                placed++;
            }

            // Glow-worm threads hanging from the roof.
            var threads = Child(root, "Hanging Glow Threads");
            for (int i = 0; i < s.glowThreadClusters; i++)
            {
                float th = rng.Range(0f, Mathf.PI * 2f);
                float ph = rng.Range(0.45f, 1.3f);
                Vector3 p = shape.ShellPoint(th, ph);
                float y = shape.CeilingHeight(p.x, p.z);
                Place(rng.Pick(fp.threads), threads, new Vector3(p.x, y, p.z), Quaternion.Euler(0, rng.Range(0f, 360f), 0), rng.Range(0.8f, 1.6f));
            }
        }

        // ------------------------------------------------------------------ atmosphere

        static void BuildAtmosphere(Transform root, CaveShape shape, Mats mats, Rng rng, CaveSettings s)
        {
            // Motes drifting through the whole cavern.
            var motes = new GameObject("Drifting Motes");
            motes.transform.SetParent(root, false);
            motes.transform.position = new Vector3(0, s.caveHeight * 0.3f, 0);
            var ps = motes.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 20f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 30f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(s.glowA * 0.7f, s.glowB * 0.7f);
            main.maxParticles = 1200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 45f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(s.caveRadius * 1.6f, s.caveHeight * 0.55f, s.caveRadius * 1.6f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 0.12f; noise.scrollSpeed = 0.05f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = motes.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mats.spore; r.maxParticleSize = 0.03f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();

            // Low mist rolling over the rubble slope (kept thin over the building floor).
            MakeMist(root, "Ground Mist", mats.mist, new Vector3(0, 1.2f, 0), (s.buildRadius + s.caveRadius) * 0.5f, (s.caveRadius - s.buildRadius) * 0.45f,
                     new Color(1, 1, 1, 0.5f), 10f, 22f, 4f, 220);
            MakeMist(root, "Floor Haze", mats.mist, new Vector3(0, 0.6f, 0), s.buildRadius * 0.55f, s.buildRadius * 0.45f,
                     new Color(1, 1, 1, 0.18f), 8f, 16f, 1.2f, 60);
        }

        static void MakeMist(Transform root, string name, Material mat, Vector3 pos, float radius, float donut, Color color, float minSize, float maxSize, float rate, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 30f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(25f, 45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Donut; sh.radius = radius; sh.donutRadius = donut;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.maxParticleSize = 4f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            ps.Play();
        }

        // ------------------------------------------------------------------ lighting

        static void BuildLighting(Transform root, CaveShape shape, CaveSettings s)
        {
            var lr = Child(root, "Lighting");

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float a = s.ambientBrightness;
            RenderSettings.ambientSkyColor = new Color(0.075f, 0.06f, 0.12f) * a;
            RenderSettings.ambientEquatorColor = new Color(0.045f, 0.035f, 0.07f) * a;
            RenderSettings.ambientGroundColor = new Color(0.025f, 0.02f, 0.03f) * a;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = s.fogColor;
            RenderSettings.fogDensity = s.fogDensity;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.sun = null;

            // Faint cold light from far above (keeps the floor and your buildings readable, casts soft shadows).
            var dirGO = new GameObject("Cold Fill (from above)");
            dirGO.transform.SetParent(lr, false);
            dirGO.transform.rotation = Quaternion.Euler(68f, 35f, 0f);
            var dir = dirGO.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = new Color(0.55f, 0.52f, 0.9f);
            dir.intensity = 0.16f * s.fillLight;
            dir.shadows = LightShadows.Soft;
            dir.shadowStrength = 0.8f;

            // Big soft washes over the building floor.
            Color[] washCols = { s.glowB, s.glowA, Color.Lerp(s.glowB, s.glowC, 0.5f) };
            for (int i = 0; i < 3; i++)
            {
                float th = i / 3f * Mathf.PI * 2f + 0.4f;
                var go = new GameObject("Floor Wash " + (i + 1));
                go.transform.SetParent(lr, false);
                go.transform.position = new Vector3(Mathf.Cos(th) * s.buildRadius * 0.45f, s.caveHeight * 0.55f, Mathf.Sin(th) * s.buildRadius * 0.45f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = washCols[i];
                l.range = s.caveRadius * 1.1f;
                l.intensity = 90f * s.fillLight;
                l.shadows = LightShadows.None;
            }

            // Reflection probe so wet rock and puddles mirror the glowing fungus.
            var probeGO = new GameObject("Cave Reflections");
            probeGO.transform.SetParent(lr, false);
            probeGO.transform.position = new Vector3(0, 6f, 0);
            var probe = probeGO.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.size = new Vector3(s.caveRadius * 2.6f, s.caveHeight * 2f, s.caveRadius * 2.6f);
            probe.resolution = 256;
            probe.hdr = true;
            probe.backgroundColor = s.fogColor;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.RenderProbe();
        }

        // ------------------------------------------------------------------ post-processing (via reflection so the script compiles without URP)

        static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        static void SetParam(object component, string field, object value)
        {
            var f = component.GetType().GetField(field, BindingFlags.Public | BindingFlags.Instance);
            if (f == null) return;
            var param = f.GetValue(component);
            if (param == null) return;
            var pt = param.GetType();
            pt.GetProperty("overrideState")?.SetValue(param, true);
            var vp = pt.GetProperty("value");
            if (vp != null)
            {
                object v = value;
                if (vp.PropertyType.IsEnum) v = Enum.ToObject(vp.PropertyType, value);
                vp.SetValue(param, v);
            }
        }

        static void BuildPostProcessing(Transform root, string gen)
        {
            var profileType = FindType("UnityEngine.Rendering.VolumeProfile");
            var volumeType = FindType("UnityEngine.Rendering.Volume");
            if (profileType == null || volumeType == null) { Debug.LogWarning("[Drow Cave] No volume system found (URP missing?), skipping bloom."); return; }

            var profile = ScriptableObject.CreateInstance(profileType);
            AssetDatabase.CreateAsset(profile, gen + "/DrowCave_PostFX.asset");
            var add = profileType.GetMethod("Add", new[] { typeof(Type), typeof(bool) });

            object Add(string typeName)
            {
                var t = FindType(typeName);
                if (t == null) return null;
                var c = add.Invoke(profile, new object[] { t, true });
                if (c is Object o) { o.name = t.Name; AssetDatabase.AddObjectToAsset(o, profile); }
                return c;
            }

            var bloom = Add("UnityEngine.Rendering.Universal.Bloom");
            if (bloom != null)
            {
                SetParam(bloom, "threshold", 0.8f);
                SetParam(bloom, "intensity", 1.35f);
                SetParam(bloom, "scatter", 0.72f);
                SetParam(bloom, "highQualityFiltering", true);
            }
            var tone = Add("UnityEngine.Rendering.Universal.Tonemapping");
            if (tone != null) SetParam(tone, "mode", 2); // ACES
            var ca = Add("UnityEngine.Rendering.Universal.ColorAdjustments");
            if (ca != null) { SetParam(ca, "postExposure", 0.35f); SetParam(ca, "contrast", 14f); SetParam(ca, "saturation", 10f); }
            var vig = Add("UnityEngine.Rendering.Universal.Vignette");
            if (vig != null) { SetParam(vig, "intensity", 0.32f); SetParam(vig, "smoothness", 0.45f); }
            var smh = Add("UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights");
            if (smh != null) SetParam(smh, "shadows", new Vector4(0.96f, 0.94f, 1.06f, 0f));
            EditorUtility.SetDirty(profile);

            var go = new GameObject("Post Processing");
            go.transform.SetParent(root, false);
            var vol = go.AddComponent(volumeType);
            volumeType.GetField("isGlobal")?.SetValue(vol, true);
            volumeType.GetProperty("isGlobal")?.SetValue(vol, true);
            volumeType.GetField("sharedProfile")?.SetValue(vol, profile);
            volumeType.GetField("priority")?.SetValue(vol, 1f);
            volumeType.GetProperty("priority")?.SetValue(vol, 1f);
        }

        static void BuildCamera(Transform root, CaveSettings s)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Cave Camera") { tag = "MainCamera" };
                go.transform.SetParent(root, false);
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.transform.position = new Vector3(0f, 16f, -(s.buildRadius + 22f));
            cam.transform.LookAt(new Vector3(0f, 2f, 12f));
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 500f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = s.fogColor;
            cam.allowHDR = true;

            var dataType = FindType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
            if (dataType != null)
            {
                var data = cam.GetComponent(dataType);
                if (data == null) data = cam.gameObject.AddComponent(dataType);
                dataType.GetProperty("renderPostProcessing")?.SetValue(data, true);
                var aa = dataType.GetProperty("antialiasing");
                if (aa != null) aa.SetValue(data, Enum.ToObject(aa.PropertyType, 2)); // SMAA
            }
        }
    }
}
