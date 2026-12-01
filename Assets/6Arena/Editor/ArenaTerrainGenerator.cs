using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SixArena.Editor
{
    /// <summary>
    /// Phase 2: Procedural battlefield terrain generator.
    /// Menu: 6Arena / Generate Battlefield
    /// Creates a 1024x1024 terrain with mountains, ridges, valleys, forest,
    /// structures, six spawn points, lighting, fog and atmosphere.
    /// </summary>
    public static class ArenaTerrainGenerator
    {
        // ── Terrain config ────────────────────────────────────────────────
        private const int   TerrainSize       = 1024;
        private const int   HeightmapRes      = 513;   // must be 2^n+1
        private const int   AlphamapRes       = 512;
        private const int   DetailRes         = 512;
        private const int   DetailPatchRes    = 32;
        private const float TerrainHeight     = 160f;  // max world-space height
        private const int   GenerationSeed    = 6042026;
        private const string SceneName        = "Battlefield";
        private const string ScenePath        = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string GeneratedRootName = "SixArena_GeneratedBattlefield";

        // ── Spawn point world positions (set after terrain is shaped) ─────
        // These are (normalised x, normalised z) in [0,1] terrain space
        // Chosen for tactical spread across the map zones
        private static readonly (float nx, float nz, string label)[] SpawnPoints =
        {
            (0.12f, 0.82f, "Spawn_NW_MountainRidge"),
            (0.92f, 0.88f, "Spawn_NE_ForestEdge"),
            (0.90f, 0.12f, "Spawn_SE_Ridge"),
            (0.16f, 0.16f, "Spawn_SW_OpenValley"),
            (0.46f, 0.50f, "Spawn_Central_Plateau"),
            (0.72f, 0.50f, "Spawn_East_CanyonPass"),
        };

        // ─────────────────────────────────────────────────────────────────
        // ENTRY POINT
        // ─────────────────────────────────────────────────────────────────
        [MenuItem("6Arena/Generate Battlefield", priority = 10)]
        public static void GenerateBattlefield()
        {
            Debug.Log("[ArenaTerrainGen] Starting Phase 2 — Battlefield generation…");

            _materialCache.Clear();

            // 1. Ensure directories exist
            EnsureDirectories();

            // 2. Create / open Battlefield scene
            var scene = CreateOrOpenScene();

            // Replace only output owned by this generator; preserve unrelated scene content.
            var generatedRoot = PrepareGeneratedRoot();

            // 4. Generate terrain asset
            var terrainData = GenerateTerrainData();

            // 5. Generate terrain textures (programmatic Texture2D)
            AssignTerrainTextures(terrainData);

            // 6. Create Terrain GameObject
            var terrainGO = CreateTerrainGameObject(terrainData);
            terrainGO.transform.SetParent(generatedRoot.transform, true);
            var terrain = terrainGO.GetComponent<Terrain>();

            // 7. Place environment structures
            PlaceEnvironmentStructures(terrainData, terrain, generatedRoot.transform);

            // 8. Plant vegetation
            PlantVegetation(terrainData, terrain);

            // 9. Bake traversal data before resolving spawn positions.
            BakeNavigationAndValidateSpawns(generatedRoot.transform);

            // 10. Place spawn points
            PlaceSpawnPoints(terrain, generatedRoot.transform);

            // 11. Setup lighting & atmosphere
            SetupLightingAndAtmosphere(generatedRoot.transform);

            // 12. Create sky + fog volume
            SetupVolumeProfile(generatedRoot.transform);

            // Provide a useful Game view until the gameplay camera is added in a later phase.
            EnsurePreviewCamera(generatedRoot.transform);

            // 13. Save scene
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath))
                throw new System.InvalidOperationException("Unity failed to save the Battlefield scene.");

            // 14. Add scene to build settings
            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();

            Debug.Log("[ArenaTerrainGen] ✅ Battlefield generation complete! Scene saved to: " + ScenePath);
            EditorUtility.DisplayDialog("6Arena", "Battlefield generated successfully!\n\nScene: " + ScenePath, "OK");
        }

        [MenuItem("6Arena/Repair Battlefield Presentation", priority = 12)]
        private static void RepairBattlefieldPresentation()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                EditorUtility.DisplayDialog("6Arena",
                    "Open the saved Battlefield scene before repairing its presentation.", "OK");
                return;
            }

            EnsureDirectories();
            var generatedRoot = FindGeneratedRoot(scene);
            if (generatedRoot == null)
                throw new System.InvalidOperationException("The generated Battlefield root was not found.");

            var terrain = generatedRoot.GetComponentInChildren<Terrain>();
            if (terrain == null || terrain.terrainData == null)
                throw new System.InvalidOperationException("Battlefield Terrain or TerrainData is missing.");

            Undo.RecordObject(terrain, "Repair Battlefield Presentation");
            Undo.RecordObject(terrain.terrainData, "Refresh Battlefield Terrain Textures");
            AssignTerrainTextures(terrain.terrainData, true);
            terrain.materialTemplate = GetBattlefieldTerrainMaterial();
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 1500f;
            terrain.detailObjectDistance = 250f;
            terrain.detailObjectDensity = 0.85f;
            terrain.treeDistance = 1200f;
            terrain.treeBillboardDistance = terrain.treeDistance;
            terrain.treeMaximumFullLODCount = 1500;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;
            EditorUtility.SetDirty(terrain);
            EditorUtility.SetDirty(terrain.terrainData);

            ConfigureTreePrototypeRenderers(terrain.terrainData);
            terrain.Flush();
            Physics.SyncTransforms();
            BakeNavigationAndValidateSpawns(generatedRoot.transform);
            ConfigureBattlefieldLighting(generatedRoot);
            ConfigureBattlefieldAtmosphere();
            ConfigureExistingVolume(generatedRoot);
            EnsurePreviewCamera(generatedRoot.transform);

            foreach (var renderer in generatedRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled)
                {
                    Undo.RecordObject(renderer, "Enable Battlefield Renderer");
                    renderer.enabled = true;
                    EditorUtility.SetDirty(renderer);
                }
            }

            AssetDatabase.SaveAssets();
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath))
                throw new System.InvalidOperationException("Unity failed to save the Battlefield scene.");

            var validationErrors = new List<string>();
            ValidateGeneratedBattlefield(generatedRoot, validationErrors);
            if (validationErrors.Count > 0)
            {
                foreach (var error in validationErrors)
                    Debug.LogError("[ArenaTerrainGen] Post-repair validation: " + error);
                EditorUtility.DisplayDialog("6Arena",
                    "Presentation repair was saved, but validation found "
                    + validationErrors.Count + " issue(s). See the Console for details.", "OK");
                return;
            }

            Debug.Log("[ArenaTerrainGen] Battlefield presentation repaired: URP Terrain Lit, refreshed terrain textures, "
                + "close preview framing, reduced distance fog, upgraded URP tree meshes, and structural validation passed.");
            EditorUtility.DisplayDialog("6Arena",
                "Battlefield presentation and generated tree assets were updated. Structural validation passed.\n\n"
                + "Review the Game view and Console; the terrain-tree shader advisory may remain because "
                + "the URP-compatible full-mesh materials intentionally do not use the Built-in Render Pipeline shader.",
                "OK");
        }

        private static Material GetBattlefieldTerrainMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
                throw new System.InvalidOperationException(
                    "URP 17.3 Terrain Lit shader was not found; battlefield terrain was not reassigned.");

            const string materialPath = "Assets/6Arena/Art/Materials/Terrain/Mat_BattlefieldTerrain.mat";
            var material = LoadGeneratedAsset<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "Mat_BattlefieldTerrain" };
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }

            return material;
        }

        private static void ConfigureTreePrototypeRenderers(TerrainData terrainData)
        {
            var prototypes = terrainData.treePrototypes;
            for (int i = 0; i < prototypes.Length; i++)
            {
                var prototype = prototypes[i];
                var prefab = prototype.prefab;
                if (prefab == null)
                    throw new System.InvalidOperationException("A Battlefield tree prototype prefab is missing.");

                string species = prefab.name.Replace("TreePrefab_", string.Empty);
                if (species != "Pine" && species != "Oak" && species != "Birch")
                    throw new System.InvalidOperationException("Unknown Battlefield tree prototype: " + prefab.name);
                prototypes[i] = CreateTreePrototype(species);
            }

            terrainData.treePrototypes = prototypes;
            EditorUtility.SetDirty(terrainData);
        }

        private static void ConfigureBattlefieldAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.55f, 0.62f, 0.66f);
            RenderSettings.fogStartDistance = 650f;
            RenderSettings.fogEndDistance = 1800f;
        }

        private static void ConfigureBattlefieldLighting(GameObject generatedRoot)
        {
            var sunObject = generatedRoot.transform.Find("Sun_Directional");
            var sun = sunObject != null ? sunObject.GetComponent<Light>() : null;
            if (sun == null)
                throw new System.InvalidOperationException("Battlefield directional sunlight is missing.");

            Undo.RecordObject(sun, "Configure Battlefield Sunlight");
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.84f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sunObject.rotation = Quaternion.Euler(45f, 225f, 0f);
            EditorUtility.SetDirty(sun);
            EditorUtility.SetDirty(sunObject);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.68f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.52f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.18f);
            RenderSettings.ambientIntensity = 1f;
        }

        private static void ConfigureExistingVolume(GameObject generatedRoot)
        {
            var volume = generatedRoot.GetComponentInChildren<Volume>(true);
            if (volume == null)
                throw new System.InvalidOperationException("Battlefield Global Volume is missing.");

            var profile = volume.sharedProfile;
            if (profile == null)
                profile = LoadGeneratedAsset<VolumeProfile>(
                    "Assets/6Arena/Settings/BattlefieldVolumeProfile.asset");
            if (profile == null)
                throw new System.InvalidOperationException("Battlefield Volume Profile is missing.");

            Undo.RecordObject(volume, "Repair Battlefield Volume");
            Undo.RecordObject(profile, "Repair Battlefield Volume Profile");
            RemoveNullVolumeComponents(profile);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            GetOrAddVolumeComponent<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            var colorAdjustments = GetOrAddVolumeComponent<ColorAdjustments>(profile);
            colorAdjustments.postExposure.Override(0f);
            colorAdjustments.contrast.Override(5f);
            colorAdjustments.saturation.Override(8f);
            GetOrAddVolumeComponent<Bloom>(profile).intensity.Override(0.08f);
            GetOrAddVolumeComponent<Vignette>(profile).intensity.Override(0.04f);
            EditorUtility.SetDirty(volume);
            EditorUtility.SetDirty(profile);
        }

        // ─────────────────────────────────────────────────────────────────
        // DIRECTORIES
        // ─────────────────────────────────────────────────────────────────
        private static void EnsureDirectories()
        {
            var dirs = new[]
            {
                "Assets/6Arena/Scenes/Battlefield",
                "Assets/6Arena/Art",
                "Assets/6Arena/Art/Terrain",
                "Assets/6Arena/Art/Environment",
                "Assets/6Arena/Art/Environment/Structures",
                "Assets/6Arena/Art/Environment/Vegetation",
                "Assets/6Arena/Art/Materials",
                "Assets/6Arena/Art/Materials/Terrain",
                "Assets/6Arena/Art/Materials/Environment",
                "Assets/6Arena/Art/Textures",
                "Assets/6Arena/Art/Textures/Environment",
                "Assets/6Arena/Settings",
            };
            foreach (var d in dirs)
            {
                var parts = d.Split('/');
                var current = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    var next = current + "/" + parts[i];
                    if (!AssetDatabase.IsValidFolder(next))
                        AssetDatabase.CreateFolder(current, parts[i]);
                    current = next;
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // SCENE
        // ─────────────────────────────────────────────────────────────────
        private static UnityEngine.SceneManagement.Scene CreateOrOpenScene()
        {
            // Ensure parent folder exists
            if (!Directory.Exists("Assets/6Arena/Scenes/Battlefield"))
                Directory.CreateDirectory("Assets/6Arena/Scenes/Battlefield");

            // If scene asset doesn't exist, create it
            if (!File.Exists(ScenePath))
            {
                var newScene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                    UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                    UnityEditor.SceneManagement.NewSceneMode.Single);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(newScene, ScenePath);
                return newScene;
            }
            else
            {
                return UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            }
        }

        private static GameObject PrepareGeneratedRoot()
        {
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            var toRemove = new List<GameObject>();
            foreach (var go in roots)
            {
                if (go.name == GeneratedRootName)
                {
                    if (!ContainsGeneratedBattlefieldSignature(go))
                        throw new System.InvalidOperationException(
                            "A scene object named '" + GeneratedRootName +
                            "' exists but is not a recognized generated battlefield root. It was left untouched.");
                    toRemove.Add(go);
                }
                else if (IsLegacyGeneratedRootName(go.name))
                {
                    if (!IsRecognizedLegacyGeneratedRoot(go))
                        throw new System.InvalidOperationException(
                            "A scene object named '" + go.name +
                            "' conflicts with a legacy generator output name. It was left untouched.");
                    toRemove.Add(go);
                }
            }

            foreach (var go in toRemove)
                Undo.DestroyObjectImmediate(go);

            var generatedRoot = new GameObject(GeneratedRootName);
            Undo.RegisterCreatedObjectUndo(generatedRoot, "Generate 6Arena Battlefield");
            return generatedRoot;
        }

        private static T LoadGeneratedAsset<T>(string assetPath) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null)
                return asset;

            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null || File.Exists(assetPath))
                throw new System.InvalidOperationException(
                    "Generated asset path is occupied by an incompatible or unimported asset: " + assetPath);

            return null;
        }

        private static bool IsLegacyGeneratedRootName(string name)
        {
            return name == "Battlefield_Terrain"
                || name == "Structures"
                || name == "Navigation"
                || name == "SpawnPoints"
                || name == "Sun_Directional"
                || name == "GlobalVolume_Battlefield"
                || name == "BattlefieldPreviewCamera";
        }

        private static bool IsRecognizedLegacyGeneratedRoot(GameObject root)
        {
            switch (root.name)
            {
                case "Battlefield_Terrain":
                    return root.GetComponent<Terrain>() != null
                        && root.GetComponent<TerrainCollider>() != null;
                case "Structures":
                    return HasDirectChild(root.transform, "Watchtower_Central")
                        || HasDirectChild(root.transform, "AbandonedBuilding_NE");
                case "Navigation":
                    return root.GetComponent<NavMeshSurface>() != null;
                case "SpawnPoints":
                    return HasDirectChild(root.transform, "Spawn_NW_MountainRidge");
                case "Sun_Directional":
                    var light = root.GetComponent<Light>();
                    return light != null && light.type == LightType.Directional;
                case "GlobalVolume_Battlefield":
                    var volume = root.GetComponent<Volume>();
                    return volume != null && volume.isGlobal;
                case "BattlefieldPreviewCamera":
                    return root.GetComponent<Camera>() != null;
                default:
                    return false;
            }
        }

        private static bool ContainsGeneratedBattlefieldSignature(GameObject root)
        {
            return root.GetComponentInChildren<Terrain>(true) != null
                && root.GetComponentInChildren<NavMeshSurface>(true) != null
                && HasDescendantNamed(root.transform, "SpawnPoints");
        }

        private static bool HasDirectChild(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name) return true;
            }
            return false;
        }

        private static bool HasDescendantNamed(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name || HasDescendantNamed(child, name)) return true;
            }
            return false;
        }

        // ─────────────────────────────────────────────────────────────────
        // TERRAIN DATA — HEIGHTMAP
        // ─────────────────────────────────────────────────────────────────
        private static TerrainData GenerateTerrainData()
        {
            Debug.Log("[ArenaTerrainGen] Generating heightmap…");

            string assetPath = "Assets/6Arena/Art/Terrain/BattlefieldTerrainData.asset";
            var td = LoadGeneratedAsset<TerrainData>(assetPath);
            bool createAsset = td == null;
            if (createAsset)
                td = new TerrainData();

            td.heightmapResolution = HeightmapRes;
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            td.alphamapResolution = AlphamapRes;
            td.SetDetailResolution(DetailRes, DetailPatchRes);

            int res = HeightmapRes;
            float[,] heights = new float[res, res];

            // ── Layer 1: continental base (Perlin macro) ──────────────────
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float nx = x / (float)(res - 1);
                    float nz = z / (float)(res - 1);
                    heights[z, x] = SampleHeightmap(nx, nz);
                }
            }

            // ── Smooth pass (3x3 average, 2 iterations) ───────────────────
            heights = SmoothHeights(heights, res, 2);

            td.SetHeights(0, 0, heights);

            // Create new output only when absent; keep existing asset identity and references.
            if (createAsset)
                AssetDatabase.CreateAsset(td, assetPath);
            else
                EditorUtility.SetDirty(td);

            Debug.Log("[ArenaTerrainGen] TerrainData saved: " + assetPath);
            return td;
        }

        /// <summary>
        /// Multi-octave heightmap: base hills + mountain ridges + valley carving + open plains
        /// </summary>
        private static float SampleHeightmap(float nx, float nz)
        {
            // ── Base rolling terrain ───────────────────────────────────────
            float h = 0f;

            // Octave 1 — large-scale undulation
            h += 0.35f * Mathf.PerlinNoise(nx * 2.1f + 100f, nz * 2.1f + 100f);
            // Octave 2 — medium hills
            h += 0.20f * Mathf.PerlinNoise(nx * 4.3f + 50f, nz * 4.3f + 50f);
            // Octave 3 — small variation
            h += 0.10f * Mathf.PerlinNoise(nx * 9.0f + 200f, nz * 9.0f + 200f);
            // Octave 4 — micro-detail
            h += 0.05f * Mathf.PerlinNoise(nx * 18f + 300f, nz * 18f + 300f);

            // ── NW Mountain (spawn area, high elevation) ──────────────────
            float mNW = MountainPeak(nx, nz, 0.12f, 0.82f, 0.22f, 0.70f);
            h = Mathf.Max(h, mNW);

            // ── NE Forest ridge (medium elevation) ───────────────────────
            float rNE = MountainPeak(nx, nz, 0.82f, 0.78f, 0.14f, 0.42f);
            h = Mathf.Max(h, rNE);

            // ── Central plateau ───────────────────────────────────────────
            float plateau = Plateau(nx, nz, 0.50f, 0.52f, 0.09f, 0.30f);
            h = Mathf.Max(h, plateau);

            // ── South mountain spine (east side) ─────────────────────────
            float mSE = MountainPeak(nx, nz, 0.78f, 0.20f, 0.12f, 0.38f);
            h = Mathf.Max(h, mSE);

            // ── Canyon pass — carve a narrow valley ───────────────────────
            float canyon = CanyonMask(nx, nz, 0.65f, 0.50f, 0.04f, 0.08f);
            h *= canyon;

            // ── SW open valley — flatten ──────────────────────────────────
            float valleyMask = 1f - 0.5f * Mathf.Clamp01(1f - Dist(nx, nz, 0.18f, 0.18f) / 0.18f);
            h = Mathf.Lerp(h * valleyMask, h, 0.5f);

            // ── Clamp ─────────────────────────────────────────────────────
            return Mathf.Clamp01(h);
        }

        private static float MountainPeak(float nx, float nz, float cx, float cz, float radius, float height)
        {
            float d = Dist(nx, nz, cx, cz);
            float t = Mathf.Clamp01(1f - d / radius);
            t = t * t * (3f - 2f * t); // smoothstep
            return t * height;
        }

        private static float Plateau(float nx, float nz, float cx, float cz, float radius, float height)
        {
            float d = Dist(nx, nz, cx, cz);
            float t = Mathf.Clamp01(1f - d / radius);
            t = Mathf.Clamp01(t * 3f); // flat top, steep sides
            return t * height;
        }

        private static float CanyonMask(float nx, float nz, float cx, float cz, float width, float length)
        {
            // Returns values < 1 near the canyon center to carve it down
            float dx = nx - cx;
            float dz = nz - cz;
            // Canyon runs roughly N-S
            float crossDist = Mathf.Abs(dx);
            float alongDist = Mathf.Abs(dz);
            if (crossDist < width && alongDist < length)
            {
                float t = crossDist / width;
                return 0.3f + 0.7f * t; // deeper in center
            }
            return 1f;
        }

        private static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float[,] SmoothHeights(float[,] h, int res, int passes)
        {
            for (int p = 0; p < passes; p++)
            {
                var smoothed = (float[,])h.Clone();
                for (int z = 1; z < res - 1; z++)
                {
                    for (int x = 1; x < res - 1; x++)
                    {
                        smoothed[z, x] = (h[z, x] + h[z-1, x] + h[z+1, x] + h[z, x-1] + h[z, x+1]) / 5f;
                    }
                }
                h = smoothed;
            }
            return h;
        }

        // ─────────────────────────────────────────────────────────────────
        // TERRAIN TEXTURES
        // ─────────────────────────────────────────────────────────────────
        private static void AssignTerrainTextures(TerrainData td, bool refreshTextures = false)
        {
            Debug.Log("[ArenaTerrainGen] Generating terrain textures…");

            var layers = new TerrainLayer[]
            {
                CreateTerrainLayer("Grass",   new Color(0.28f, 0.42f, 0.18f), new Color(0.18f, 0.32f, 0.10f), 8f, refreshTextures),
                CreateTerrainLayer("Dirt",    new Color(0.52f, 0.38f, 0.22f), new Color(0.38f, 0.26f, 0.14f), 6f, refreshTextures),
                CreateTerrainLayer("Rock",    new Color(0.50f, 0.46f, 0.40f), new Color(0.36f, 0.33f, 0.28f), 5f, refreshTextures),
                CreateTerrainLayer("Gravel",  new Color(0.44f, 0.40f, 0.34f), new Color(0.30f, 0.28f, 0.22f), 4f, refreshTextures),
                CreateTerrainLayer("Snow",    new Color(0.90f, 0.92f, 0.95f), new Color(0.75f, 0.80f, 0.85f), 10f, refreshTextures),
            };
            td.terrainLayers = layers;

            // Paint splatmap: grass=default, rock on steep slopes, snow on peaks
            int aRes = td.alphamapResolution;
            float[,,] splatmap = new float[aRes, aRes, layers.Length];

            for (int z = 0; z < aRes; z++)
            {
                for (int x = 0; x < aRes; x++)
                {
                    float nx = x / (float)(aRes - 1);
                    float nz = z / (float)(aRes - 1);

                    // Sample normalized height
                    float h = td.GetInterpolatedHeight(nx, nz) / TerrainHeight;
                    float slope = td.GetSteepness(nx, nz) / 90f; // 0..1

                    float grass  = 0f, dirt = 0f, rock = 0f, gravel = 0f, snow = 0f;

                    if (h > 0.68f)
                    {
                        // High peaks — snow + rock mix
                        snow  = Mathf.Clamp01((h - 0.68f) / 0.15f);
                        rock  = 1f - snow;
                    }
                    else if (slope > 0.4f)
                    {
                        // Steep slopes — rock/gravel
                        rock   = Mathf.Clamp01((slope - 0.4f) / 0.3f);
                        gravel = 1f - rock;
                    }
                    else if (h < 0.1f)
                    {
                        // Valley floor — dirt
                        dirt = 1f;
                    }
                    else
                    {
                        // Rolling terrain — mostly grass with dirt blend
                        float dirtBlend = Mathf.Clamp01(slope * 2f);
                        grass = 1f - dirtBlend;
                        dirt  = dirtBlend;
                    }

                    splatmap[z, x, 0] = grass;
                    splatmap[z, x, 1] = dirt;
                    splatmap[z, x, 2] = rock;
                    splatmap[z, x, 3] = gravel;
                    splatmap[z, x, 4] = snow;
                }
            }

            td.SetAlphamaps(0, 0, splatmap);
            Debug.Log("[ArenaTerrainGen] Splatmap painted with 5 terrain layers.");
        }

        private static TerrainLayer CreateTerrainLayer(string name, Color color1, Color color2, float tileSize,
            bool refreshTextures = false)
        {
            const int texSize = 128;
            var albedoPixels = new Color[texSize * texSize];
            var normalPixels = new Color[texSize * texSize];
            int seed = GenerationSeed;
            foreach (char character in name)
                seed = unchecked(seed * 31 + character);
            float offsetX = (seed & 1023) * 0.037f;
            float offsetY = ((seed >> 10) & 1023) * 0.037f;

            for (int y = 0; y < texSize; y++)
            {
                for (int x = 0; x < texSize; x++)
                {
                    float nx = x / (float)texSize;
                    float ny = y / (float)texSize;
                    float broad = Mathf.PerlinNoise(nx * 7f + offsetX, ny * 7f + offsetY);
                    float medium = Mathf.PerlinNoise(nx * 23f + offsetX + 13f, ny * 23f + offsetY + 29f);
                    float fine = Mathf.PerlinNoise(nx * 61f + offsetX + 47f, ny * 61f + offsetY + 61f);
                    float t = broad * 0.55f + medium * 0.32f + fine * 0.13f;
                    float tonal = 0.58f + 0.84f * t;
                    var color = Color.Lerp(color1, color2, t) * tonal;
                    albedoPixels[y * texSize + x] = new Color(color.r, color.g, color.b, 1f);

                    float nh = Mathf.PerlinNoise(nx * 31f + offsetX, ny * 31f + offsetY);
                    normalPixels[y * texSize + x] = new Color(
                        0.5f + (nh - 0.5f) * 0.24f,
                        0.5f + (nh - 0.5f) * 0.24f,
                        1f,
                        1f);
                }
            }

            string albedoPath = "Assets/6Arena/Art/Terrain/Tex_" + name + "_Albedo.png";
            string normalPath = "Assets/6Arena/Art/Terrain/Tex_" + name + "_Normal.png";
            var albedoTex = GetOrCreateTexture(albedoPath, texSize, albedoPixels, false, refreshTextures);
            var normalTex = GetOrCreateTexture(normalPath, texSize, normalPixels, true, refreshTextures);

            string layerPath = "Assets/6Arena/Art/Terrain/TerrainLayer_" + name + ".terrainlayer";
            var layer = LoadGeneratedAsset<TerrainLayer>(layerPath);
            bool createAsset = layer == null;
            if (createAsset)
                layer = new TerrainLayer();

            layer.diffuseTexture  = albedoTex;
            layer.normalMapTexture = normalTex;
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.tileOffset = Vector2.zero;
            layer.normalScale = 0.7f;

            if (createAsset)
                AssetDatabase.CreateAsset(layer, layerPath);
            else
                EditorUtility.SetDirty(layer);

            return layer;
        }

        private static Texture2D GetOrCreateTexture(string assetPath, int size, Color[] pixels, bool normalMap,
            bool refreshExisting = false)
        {
            var texture = LoadGeneratedAsset<Texture2D>(assetPath);
            if (texture == null || refreshExisting)
            {
                var generated = new Texture2D(size, size, TextureFormat.RGBA32, true);
                generated.SetPixels(pixels);
                generated.Apply();
                var png = generated.EncodeToPNG();
                Object.DestroyImmediate(generated);

                File.WriteAllBytes(assetPath, png);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                texture = LoadGeneratedAsset<Texture2D>(assetPath);
                if (texture == null)
                    throw new System.InvalidOperationException("Unity failed to import generated texture: " + assetPath);
            }

            if (normalMap)
            {
                var normalImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (normalImporter != null && normalImporter.textureType != TextureImporterType.NormalMap)
                {
                    normalImporter.textureType = TextureImporterType.NormalMap;
                    normalImporter.SaveAndReimport();
                    texture = LoadGeneratedAsset<Texture2D>(assetPath);
                }
            }

            return texture;
        }
        // ─────────────────────────────────────────────────────────────────
        // TERRAIN GAMEOBJECT
        // ─────────────────────────────────────────────────────────────────
        private static GameObject CreateTerrainGameObject(TerrainData td)
        {
            var terrainGO = Terrain.CreateTerrainGameObject(td);
            terrainGO.name = "Battlefield_Terrain";
            terrainGO.transform.position = Vector3.zero;

            var terrain = terrainGO.GetComponent<Terrain>();
            terrain.materialTemplate = GetBattlefieldTerrainMaterial();
            terrain.drawInstanced   = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 1500f;
            terrain.detailObjectDistance = 250f;
            terrain.detailObjectDensity = 0.85f;
            terrain.treeDistance = 1200f;
            terrain.treeBillboardDistance = terrain.treeDistance;
            terrain.treeCrossFadeLength = 10f;
            terrain.treeMaximumFullLODCount = 1500;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;

            // Set terrain layers
            int layer = LayerMask.NameToLayer("Environment");
            if (layer >= 0) terrainGO.layer = layer;

            // LOD group for child collider
            var terrainCollider = terrainGO.GetComponent<TerrainCollider>();
            if (terrainCollider != null) terrainCollider.terrainData = td;

            Debug.Log("[ArenaTerrainGen] Terrain GameObject created.");
            return terrainGO;
        }

        // ─────────────────────────────────────────────────────────────────
        // ENVIRONMENT STRUCTURES
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceEnvironmentStructures(TerrainData td, Terrain terrain, Transform generatedRoot)
        {
            Debug.Log("[ArenaTerrainGen] Placing environment structures…");

            var structRoot = new GameObject("Structures");
            structRoot.transform.position = Vector3.zero;
            structRoot.transform.SetParent(generatedRoot, true);

            // ── Watchtower (central plateau) ──────────────────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildWatchtower, 0.50f, 0.52f, "Watchtower_Central");

            // ── Ruined building cluster (SE) ──────────────────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildRuinedBuilding, 0.80f, 0.22f, "RuinedBuilding_SE_A");
            PlaceStructure(structRoot.transform, td, terrain,
                BuildRuinedBuilding, 0.74f, 0.16f, "RuinedBuilding_SE_B");

            // ── Concrete walls / barriers (canyon pass) ───────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildConcreteBarricade, 0.65f, 0.46f, "Barricade_Canyon_A");
            PlaceStructure(structRoot.transform, td, terrain,
                BuildConcreteBarricade, 0.63f, 0.54f, "Barricade_Canyon_B");

            // ── Boulder cluster (NW ridge) ─────────────────────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildBoulderCluster, 0.06f, 0.73f, "Boulders_NW_A");
            PlaceStructure(structRoot.transform, td, terrain,
                BuildBoulderCluster, 0.22f, 0.90f, "Boulders_NW_B");

            // ── Abandoned building (NE forest) ────────────────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildAbandonedBuilding, 0.84f, 0.80f, "AbandonedBuilding_NE");

            // ── Ruin walls (SW valley entrance) ───────────────────────────
            PlaceStructure(structRoot.transform, td, terrain,
                BuildRuinWall, 0.26f, 0.22f, "RuinWall_SW_A");
            PlaceStructure(structRoot.transform, td, terrain,
                BuildRuinWall, 0.25f, 0.12f, "RuinWall_SW_B");
        }

        private delegate GameObject StructureBuilder(string name);

        private static void PlaceStructure(Transform parent, TerrainData td, Terrain terrain,
            StructureBuilder builder, float nx, float nz, string name)
        {
            float worldX = nx * TerrainSize;
            float worldZ = nz * TerrainSize;
            float worldY = terrain.SampleHeight(new Vector3(worldX, 0, worldZ));

            var go = builder(name);
            go.transform.SetParent(parent);
            go.transform.position = new Vector3(worldX, worldY, worldZ);

            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) SetLayerRecursively(go, envLayer);
        }

        // ─────────────────────────────────────────────────────────────────
        // PROCEDURAL MESH BUILDERS
        // ─────────────────────────────────────────────────────────────────
        private static GameObject BuildWatchtower(string name)
        {
            var root = new GameObject(name);

            // Base platform
            AppendBox(root, "Platform", new Vector3(0, 0, 0), new Vector3(4f, 0.3f, 4f), GetMaterial("Concrete"));

            // Four legs
            float[] lx = { -1.6f, 1.6f, -1.6f, 1.6f };
            float[] lz = { -1.6f, -1.6f, 1.6f, 1.6f };
            for (int i = 0; i < 4; i++)
                AppendBox(root, "Leg" + i, new Vector3(lx[i], 4f, lz[i]), new Vector3(0.3f, 8f, 0.3f), GetMaterial("WoodDark"));

            // Upper deck
            AppendBox(root, "UpperDeck", new Vector3(0, 8.1f, 0), new Vector3(4.5f, 0.3f, 4.5f), GetMaterial("Concrete"));

            // Railing walls (4 sides, open for shooting)
            AppendBox(root, "RailN", new Vector3(0, 9f, 2f),    new Vector3(4.5f, 1.2f, 0.15f), GetMaterial("Concrete"));
            AppendBox(root, "RailS", new Vector3(0, 9f, -2f),   new Vector3(4.5f, 1.2f, 0.15f), GetMaterial("Concrete"));
            AppendBox(root, "RailE", new Vector3(2f, 9f, 0),    new Vector3(0.15f, 1.2f, 4.5f), GetMaterial("Concrete"));
            AppendBox(root, "RailW_N", new Vector3(-2f, 9f, 1.5f), new Vector3(0.15f, 1.2f, 1.5f), GetMaterial("Concrete"));
            AppendBox(root, "RailW_S", new Vector3(-2f, 9f, -1.5f), new Vector3(0.15f, 1.2f, 1.5f), GetMaterial("Concrete"));

            // Roof
            AppendBox(root, "Roof", new Vector3(0, 10.5f, 0), new Vector3(5f, 0.2f, 5f), GetMaterial("MetalDark"));

            var ramp = AppendBox(root, "AccessRamp", new Vector3(-12.25f, 4.2f, 0f),
                new Vector3(21.58f, 0.3f, 2.4f), GetMaterial("Concrete"));
            ramp.transform.localRotation = Quaternion.Euler(0f, 0f, 22f);

            return root;
        }

        private static GameObject BuildRuinedBuilding(string name)
        {
            var root = new GameObject(name);
            var mat  = GetMaterial("Concrete");
            var matB = GetMaterial("BrickRed");

            // Floor
            AppendBox(root, "Floor", new Vector3(0, 0.1f, 0), new Vector3(8f, 0.2f, 6f), mat);

            // Walls (partial — ruined)
            AppendBox(root, "WallN_Full", new Vector3(0, 1.5f, 3f), new Vector3(8f, 3f, 0.3f), matB);
            AppendBox(root, "WallS_Half", new Vector3(-2f, 0.8f, -3f), new Vector3(3f, 1.6f, 0.3f), matB);
            AppendBox(root, "WallE_Full", new Vector3(4f, 1.5f, 0), new Vector3(0.3f, 3f, 6f), matB);
            AppendBox(root, "WallW_Low",  new Vector3(-4f, 0.6f, 0), new Vector3(0.3f, 1.2f, 6f), matB);

            // Rubble piles (simple boxes)
            AppendBox(root, "Rubble_A", new Vector3(1f, 0.3f, -2f), new Vector3(1.5f, 0.6f, 1f), mat);
            AppendBox(root, "Rubble_B", new Vector3(-3f, 0.2f, 2f), new Vector3(1f, 0.4f, 1.5f), mat);

            // Doorway cutout (visual gap — just don't place a wall there)
            // Window openings represented by keeping gaps between wall segments

            return root;
        }

        private static GameObject BuildConcreteBarricade(string name)
        {
            var root = new GameObject(name);
            var mat  = GetMaterial("Concrete");

            // Jersey barrier shape: wider base, narrower top
            AppendBox(root, "Base",   new Vector3(0, 0.3f, 0), new Vector3(3f, 0.6f, 1.0f), mat);
            AppendBox(root, "Middle", new Vector3(0, 0.9f, 0), new Vector3(2.4f, 0.6f, 0.8f), mat);
            AppendBox(root, "Top",    new Vector3(0, 1.4f, 0), new Vector3(2.0f, 0.4f, 0.6f), mat);

            return root;
        }

        private static GameObject BuildBoulderCluster(string name)
        {
            var root = new GameObject(name);
            var mat  = GetMaterial("Rock");

            var configs = new[]
            {
                (new Vector3(0, 0.6f, 0),     new Vector3(1.2f, 1.4f, 1.2f)),
                (new Vector3(1.2f, 0.4f, 0.5f), new Vector3(0.8f, 0.9f, 0.8f)),
                (new Vector3(-0.8f, 0.3f, 0.8f), new Vector3(0.7f, 0.7f, 0.7f)),
                (new Vector3(0.5f, 0.3f, -1f), new Vector3(0.6f, 0.65f, 0.6f)),
            };

            for (int i = 0; i < configs.Length; i++)
            {
                var bGO = new GameObject("Boulder_" + i);
                var mesh = GetBoulderMesh(i);
                bGO.AddComponent<MeshFilter>().sharedMesh = mesh;
                bGO.AddComponent<MeshRenderer>().sharedMaterial = mat;
                bGO.AddComponent<MeshCollider>().sharedMesh = mesh;
                bGO.name = "Boulder_" + i;
                bGO.transform.SetParent(root.transform);
                bGO.transform.localPosition = configs[i].Item1;
                bGO.transform.localScale    = configs[i].Item2;
                int clusterSeed = GenerationSeed + i;
                foreach (char character in name)
                    clusterSeed = unchecked(clusterSeed * 31 + character);
                var rng = new System.Random(clusterSeed);
                bGO.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 30f - 15f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 30f - 15f);
            }
            return root;
        }

        private static Mesh GetBoulderMesh(int variant)
        {
            string meshPath = "Assets/6Arena/Art/Environment/Structures/BoulderMesh_" + variant + ".asset";
            var mesh = LoadGeneratedAsset<Mesh>(meshPath);
            if (mesh != null) return mesh;

            mesh = BuildIcoSphere(1f, 0);
            var vertices = mesh.vertices;
            var rng = new System.Random(GenerationSeed + variant * 31);
            for (int i = 0; i < vertices.Length; i++)
            {
                float irregularity = 0.82f + (float)rng.NextDouble() * 0.36f;
                vertices[i] *= irregularity;
                if (vertices[i].y < -0.45f)
                    vertices[i].y = -0.45f + (vertices[i].y + 0.45f) * 0.2f;
            }

            mesh.name = "BoulderMesh_" + variant;
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshPath);
            return mesh;
        }

        private static GameObject BuildAbandonedBuilding(string name)
        {
            var root = new GameObject(name);
            var mat  = GetMaterial("BrickRed");
            var matC = GetMaterial("Concrete");

            // Floor
            AppendBox(root, "Floor", Vector3.up * 0.1f, new Vector3(10f, 0.2f, 8f), matC);

            // 4 full walls with door gap in south wall
            AppendBox(root, "WallN", new Vector3(0, 2f, 4f),   new Vector3(10f, 4f, 0.3f), mat);
            AppendBox(root, "WallE", new Vector3(5f, 2f, 0),   new Vector3(0.3f, 4f, 8f), mat);
            AppendBox(root, "WallW", new Vector3(-5f, 2f, 0),  new Vector3(0.3f, 4f, 8f), mat);

            // South wall with door gap
            AppendBox(root, "WallS_L", new Vector3(-3f, 2f, -4f),  new Vector3(4f, 4f, 0.3f), mat);
            AppendBox(root, "WallS_R", new Vector3(3f, 2f, -4f),   new Vector3(4f, 4f, 0.3f), mat);
            AppendBox(root, "WallS_Top", new Vector3(0, 3.5f, -4f), new Vector3(2f, 1f, 0.3f), mat);

            // Window openings (above door height on N wall)
            // Represented as two wall segments with a gap
            // (Already handled by not extending wall over window area — simplified)

            // Roof (broken — only partial)
            AppendBox(root, "Roof_L", new Vector3(-3f, 4.1f, 0), new Vector3(4f, 0.2f, 8f), matC);
            AppendBox(root, "Roof_R", new Vector3(3f, 4.1f, 0),  new Vector3(3f, 0.2f, 8f), matC);

            // Door pivot object (simple rotation)
            var doorPivot = new GameObject("DoorPivot");
            doorPivot.transform.SetParent(root.transform);
            doorPivot.transform.localPosition = new Vector3(-1f, 1.1f, -4f);

            var door = AppendBox(doorPivot, "Door", new Vector3(0.9f, 0, 0), new Vector3(2f, 2.2f, 0.08f), GetMaterial("WoodDark"));
            // Door script tag for future interaction system
            door.tag = "Door";

            return root;
        }

        private static GameObject BuildRuinWall(string name)
        {
            var root = new GameObject(name);
            var mat  = GetMaterial("BrickRed");

            // A section of broken wall with varied height segments
            AppendBox(root, "Seg_A", new Vector3(0, 1f, 0),    new Vector3(3f, 2f, 0.4f), mat);
            AppendBox(root, "Seg_B", new Vector3(3.5f, 0.6f, 0), new Vector3(2f, 1.2f, 0.4f), mat);
            AppendBox(root, "Seg_C", new Vector3(-3.5f, 0.8f, 0), new Vector3(2.5f, 1.6f, 0.4f), mat);

            // Rubble at base
            AppendBox(root, "Rubble", new Vector3(0, 0.15f, 0.3f), new Vector3(3f, 0.3f, 0.5f), mat);

            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // HELPERS — Mesh append
        // ─────────────────────────────────────────────────────────────────
        private static GameObject AppendBox(GameObject parent, string partName, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = new GameObject(partName);
            go.name = partName;
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale    = size;
            go.transform.localRotation = Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = GetStructureBlockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<BoxCollider>();
            return go;
        }

        private static Mesh GetStructureBlockMesh()
        {
            const string meshPath = "Assets/6Arena/Art/Environment/Structures/BeveledBlockMesh.asset";
            var mesh = LoadGeneratedAsset<Mesh>(meshPath);
            if (mesh != null) return mesh;

            mesh = new Mesh { name = "BeveledBlockMesh" };
            const int segments = 3;
            const float bevel = 0.07f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var normals = new[]
            {
                Vector3.right, Vector3.left, Vector3.up,
                Vector3.down, Vector3.forward, Vector3.back,
            };

            foreach (var faceNormal in normals)
            {
                var axisU = Mathf.Abs(faceNormal.y) > 0.5f ? Vector3.right : Vector3.up;
                var axisV = Vector3.Cross(faceNormal, axisU);
                int start = vertices.Count;

                for (int y = 0; y <= segments; y++)
                {
                    for (int x = 0; x <= segments; x++)
                    {
                        float u = x / (float)segments - 0.5f;
                        float v = y / (float)segments - 0.5f;
                        var point = faceNormal * 0.5f + axisU * u + axisV * v;
                        var inner = new Vector3(
                            Mathf.Clamp(point.x, -0.5f + bevel, 0.5f - bevel),
                            Mathf.Clamp(point.y, -0.5f + bevel, 0.5f - bevel),
                            Mathf.Clamp(point.z, -0.5f + bevel, 0.5f - bevel));
                        vertices.Add(inner + (point - inner).normalized * bevel);
                    }
                }

                for (int y = 0; y < segments; y++)
                {
                    for (int x = 0; x < segments; x++)
                    {
                        int a = start + y * (segments + 1) + x;
                        int b = a + 1;
                        int c = a + segments + 1;
                        int d = c + 1;
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshPath);
            return mesh;
        }

        private static GameObject AppendBox(GameObject parent, string partName, Vector3 localPos, Vector3 size, Material mat, bool collider)
        {
            var go = AppendBox(parent, partName, localPos, size, mat);
            if (!collider) Object.DestroyImmediate(go.GetComponent<BoxCollider>());
            return go;
        }

        private static GameObject AppendBox(Transform parent, string partName, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = AppendBox(parent.gameObject, partName, localPos, size, mat);
            go.transform.SetParent(parent);
            return go;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        // ─────────────────────────────────────────────────────────────────
        // MATERIALS
        // ─────────────────────────────────────────────────────────────────
        private static Dictionary<string, Material> _materialCache = new Dictionary<string, Material>();

        private static Material GetMaterial(string matName)
        {
            if (_materialCache.TryGetValue(matName, out var cached)) return cached;

            string matPath = "Assets/6Arena/Art/Materials/Environment/Mat_" + matName + ".mat";
            var existing = LoadGeneratedAsset<Material>(matPath);
            if (existing != null)
            {
                _materialCache[matName] = existing;
                return existing;
            }

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new System.InvalidOperationException("The URP/Lit shader could not be found.");
            var mat = new Material(shader);
            mat.name = "Mat_" + matName;

            switch (matName)
            {
                case "Concrete":  mat.color = new Color(0.60f, 0.58f, 0.54f); break;
                case "BrickRed":  mat.color = new Color(0.70f, 0.32f, 0.22f); break;
                case "WoodDark":  mat.color = new Color(0.30f, 0.22f, 0.14f); break;
                case "MetalDark": mat.color = new Color(0.25f, 0.25f, 0.28f); break;
                case "Rock":      mat.color = new Color(0.48f, 0.44f, 0.38f); break;
                default:          mat.color = Color.gray; break;
            }

            // Add slight roughness
            mat.SetFloat("_Smoothness", 0.1f);
            ApplyProceduralSurfaceTextures(mat, matName);

            AssetDatabase.CreateAsset(mat, matPath);
            _materialCache[matName] = mat;
            return mat;
        }

        private static void ApplyProceduralSurfaceTextures(Material material, string surfaceName)
        {
            const int size = 128;
            var albedoPixels = new Color[size * size];
            var normalPixels = new Color[size * size];
            var heights = new float[size, size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float broad = Mathf.PerlinNoise(x * 0.035f + 13f, y * 0.035f + 29f);
                    float fine = Mathf.PerlinNoise(x * 0.17f + 47f, y * 0.17f + 61f);
                    float grain = surfaceName == "WoodDark"
                        ? Mathf.PerlinNoise(x * 0.018f + 5f, y * 0.12f + 11f)
                        : fine;
                    float height = broad * 0.7f + grain * 0.3f;
                    heights[y, x] = height;

                    float value = 0.72f + broad * 0.22f + fine * 0.10f;
                    if (surfaceName == "BrickRed")
                    {
                        bool mortar = y % 24 < 2 || (x + ((y / 24) % 2) * 12) % 32 < 2;
                        if (mortar) value *= 0.55f;
                    }
                    albedoPixels[y * size + x] = new Color(value, value, value, 1f);
                }
            }

            for (int y = 0; y < size; y++)
            {
                int y0 = (y + size - 1) % size;
                int y1 = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int x0 = (x + size - 1) % size;
                    int x1 = (x + 1) % size;
                    float dx = heights[y, x1] - heights[y, x0];
                    float dy = heights[y1, x] - heights[y0, x];
                    normalPixels[y * size + x] = new Color(
                        0.5f - dx * 1.8f,
                        0.5f - dy * 1.8f,
                        1f,
                        1f);
                }
            }

            string albedoPath = "Assets/6Arena/Art/Textures/Environment/" + surfaceName + "_Albedo.png";
            string normalPath = "Assets/6Arena/Art/Textures/Environment/" + surfaceName + "_Normal.png";
            material.SetTexture("_BaseMap", GetOrCreateTexture(albedoPath, size, albedoPixels, false));
            material.SetTexture("_BumpMap", GetOrCreateTexture(normalPath, size, normalPixels, true));
            material.SetFloat("_BumpScale", 0.35f);
            material.EnableKeyword("_NORMALMAP");
        }

        // ─────────────────────────────────────────────────────────────────
        // VEGETATION
        // ─────────────────────────────────────────────────────────────────
        private static void PlantVegetation(TerrainData td, Terrain terrain)
        {
            Debug.Log("[ArenaTerrainGen] Planting vegetation…");

            // Build tree prototypes
            var treeProtos = new TreePrototype[]
            {
                CreateTreePrototype("Pine"),
                CreateTreePrototype("Oak"),
                CreateTreePrototype("Birch"),
            };
            td.treePrototypes = treeProtos;

            // Place trees procedurally
            var treeInstances = new List<TreeInstance>();

            PlaceTreeCluster(treeInstances, terrain, td, 0.82f, 0.78f, 0.14f, 240, new int[] { 0, 1 });
            PlaceTreeCluster(treeInstances, terrain, td, 0.12f, 0.80f, 0.10f, 120, new int[] { 0 });
            PlaceTreeCluster(treeInstances, terrain, td, 0.40f, 0.65f, 0.08f, 90, new int[] { 1, 2 });
            PlaceTreeCluster(treeInstances, terrain, td, 0.30f, 0.40f, 0.09f, 120, new int[] { 0, 1, 2 });
            PlaceTreeCluster(treeInstances, terrain, td, 0.68f, 0.38f, 0.07f, 100, new int[] { 2 });
            PlaceTreeCluster(treeInstances, terrain, td, 0.40f, 0.22f, 0.08f, 80, new int[] { 1, 2 });

            td.SetTreeInstances(treeInstances.ToArray(), true);
            terrain.Flush();

            Debug.Log("[ArenaTerrainGen] Planted " + treeInstances.Count + " trees.");
            PlantGrassAndBushes(td);
        }

        private static void PlantGrassAndBushes(TerrainData td)
        {
            var grassPrototype = CreateDetailPrototype(
                "GrassClump", BuildGrassClumpMesh, new Color(0.30f, 0.48f, 0.15f),
                new Color(0.42f, 0.38f, 0.17f), 0.7f, 1.5f, 0.5f, 1.2f);
            var bushPrototype = CreateDetailPrototype(
                "LowBush", BuildBushMesh, new Color(0.16f, 0.34f, 0.10f),
                new Color(0.28f, 0.31f, 0.13f), 1.2f, 2.8f, 0.7f, 1.5f);

            td.detailPrototypes = new[] { grassPrototype, bushPrototype };
            int width = td.detailWidth;
            int height = td.detailHeight;
            var grassMap = new int[height, width];
            var bushMap = new int[height, width];
            var rng = new System.Random(GenerationSeed);

            for (int z = 0; z < height; z++)
            {
                float nz = (z + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width;
                    if (InSpawnClearZone(nx, nz)) continue;

                    float slope = td.GetSteepness(nx, nz);
                    if (slope > 28f) continue;

                    float normalizedHeight = td.GetInterpolatedHeight(nx, nz) / TerrainHeight;
                    if (normalizedHeight > 0.68f) continue;

                    bool forest = InForestZone(nx, nz);
                    if (rng.NextDouble() < (forest ? 0.42 : 0.23))
                        grassMap[z, x] = forest ? rng.Next(1, 4) : rng.Next(1, 3);

                    double bushChance = forest ? 0.10 : 0.018;
                    if (rng.NextDouble() < bushChance)
                        bushMap[z, x] = 1;
                }
            }

            td.SetDetailLayer(0, 0, 0, grassMap);
            td.SetDetailLayer(0, 0, 1, bushMap);
            Debug.Log("[ArenaTerrainGen] Added instanced grass and bush detail layers.");
        }

        private static DetailPrototype CreateDetailPrototype(string name, System.Func<Mesh> buildMesh, Color healthy,
            Color dry, float minWidth, float maxWidth, float minHeight, float maxHeight)
        {
            string meshPath = "Assets/6Arena/Art/Environment/Vegetation/" + name + "Mesh.asset";
            var savedMesh = LoadGeneratedAsset<Mesh>(meshPath);
            if (savedMesh == null)
            {
                savedMesh = buildMesh();
                savedMesh.name = name + "Mesh";
                AssetDatabase.CreateAsset(savedMesh, meshPath);
            }

            string materialPath = "Assets/6Arena/Art/Materials/Environment/Mat_" + name + ".mat";
            var material = LoadGeneratedAsset<Material>(materialPath);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    throw new System.InvalidOperationException("The URP/Lit shader could not be found.");
                material = new Material(shader);
                material.name = "Mat_" + name;
                material.color = healthy;
                material.SetFloat("_Smoothness", 0f);
                material.enableInstancing = true;
                AssetDatabase.CreateAsset(material, materialPath);
            }

            string prefabPath = "Assets/6Arena/Art/Environment/Vegetation/" + name + ".prefab";
            var prefab = LoadGeneratedAsset<GameObject>(prefabPath);
            if (prefab == null)
            {
                var instance = new GameObject(name);
                instance.AddComponent<MeshFilter>().sharedMesh = savedMesh;
                instance.AddComponent<MeshRenderer>().sharedMaterial = material;
                prefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                Object.DestroyImmediate(instance);
                prefab = LoadGeneratedAsset<GameObject>(prefabPath);
            }

            if (prefab == null
                || prefab.GetComponent<MeshFilter>()?.sharedMesh == null
                || prefab.GetComponent<MeshRenderer>()?.sharedMaterial == null)
                throw new System.InvalidOperationException("Vegetation detail prefab is incomplete: " + prefabPath);

            return new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                minWidth = minWidth,
                maxWidth = maxWidth,
                minHeight = minHeight,
                maxHeight = maxHeight,
                noiseSpread = 0.1f,
                healthyColor = healthy,
                dryColor = dry,
                useInstancing = true,
            };
        }

        private static Mesh BuildGrassClumpMesh()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int blade = 0; blade < 5; blade++)
            {
                float angle = blade * Mathf.PI / 5f;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.09f;
                var side = new Vector3(-direction.z, 0f, direction.x);
                float height = 0.55f + (blade % 3) * 0.12f;
                int start = vertices.Count;
                vertices.Add(-direction - side);
                vertices.Add(-direction + side);
                vertices.Add(direction + Vector3.up * height);
                vertices.Add(direction - Vector3.up * 0.03f);
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
                triangles.Add(start + 2); triangles.Add(start + 1); triangles.Add(start);
                triangles.Add(start + 3); triangles.Add(start + 2); triangles.Add(start);
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildBushMesh()
        {
            var parts = new List<CombineInstance>();
            var offsets = new[]
            {
                new Vector3(0f, 0.35f, 0f),
                new Vector3(0.42f, 0.28f, 0.1f),
                new Vector3(-0.38f, 0.3f, -0.12f),
                new Vector3(0.05f, 0.48f, 0.36f),
                new Vector3(-0.08f, 0.25f, -0.4f),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                var lobe = BuildIcoSphere(0.48f, 0);
                var scale = i == 0 ? Vector3.one : new Vector3(0.78f, 0.85f, 0.78f);
                parts.Add(new CombineInstance
                {
                    mesh = lobe,
                    transform = Matrix4x4.TRS(offsets[i], Quaternion.Euler(i * 19f, i * 41f, i * 13f), scale),
                });
            }

            var mesh = new Mesh { name = "LowBushMesh" };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            foreach (var part in parts)
                Object.DestroyImmediate(part.mesh);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static bool InForestZone(float nx, float nz)
        {
            return Dist(nx, nz, 0.82f, 0.78f) < 0.14f
                || Dist(nx, nz, 0.12f, 0.80f) < 0.10f
                || Dist(nx, nz, 0.40f, 0.65f) < 0.08f
                || Dist(nx, nz, 0.30f, 0.40f) < 0.09f
                || Dist(nx, nz, 0.68f, 0.38f) < 0.07f
                || Dist(nx, nz, 0.40f, 0.22f) < 0.08f;
        }

        private static bool InSpawnClearZone(float nx, float nz)
        {
            const float clearRadius = 0.035f;
            foreach (var spawn in SpawnPoints)
            {
                if (Dist(nx, nz, spawn.nx, spawn.nz) < clearRadius)
                    return true;
            }
            return false;
        }

        private static TreePrototype CreateTreePrototype(string species)
        {
            string meshPath = "Assets/6Arena/Art/Environment/Vegetation/TreeMesh_" + species + ".asset";
            var mesh = LoadGeneratedAsset<Mesh>(meshPath);
            var generatedMesh = BuildTreeMesh(species);
            if (mesh == null)
            {
                mesh = generatedMesh;
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                EditorUtility.CopySerialized(generatedMesh, mesh);
                mesh.name = "Tree_" + species;
                EditorUtility.SetDirty(mesh);
                Object.DestroyImmediate(generatedMesh);
            }

            var materials = new[] { GetTreeBarkMaterial(), GetTreeMaterial(species) };

            string prefabPath = "Assets/6Arena/Art/Environment/Vegetation/TreePrefab_" + species + ".prefab";
            var treePrefab = LoadGeneratedAsset<GameObject>(prefabPath);
            bool prefabExists = treePrefab != null;
            var prefabContents = prefabExists
                ? PrefabUtility.LoadPrefabContents(prefabPath)
                : new GameObject("TreePrefab_" + species);
            try
            {
                var meshFilter = prefabContents.GetComponent<MeshFilter>();
                if (meshFilter == null) meshFilter = prefabContents.AddComponent<MeshFilter>();
                meshFilter.sharedMesh = mesh;

                var renderer = prefabContents.GetComponent<MeshRenderer>();
                if (renderer == null) renderer = prefabContents.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;

                foreach (var collider in prefabContents.GetComponents<Collider>())
                    if (!(collider is CapsuleCollider))
                        Object.DestroyImmediate(collider);
                var capsule = prefabContents.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = prefabContents.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
                capsule.center = Vector3.up * (GetTreeTrunkHeight(species) * 0.5f);
                capsule.height = GetTreeTrunkHeight(species);
                capsule.radius = GetTreeTrunkRadius(species);

                PrefabUtility.SaveAsPrefabAsset(prefabContents, prefabPath);
            }
            finally
            {
                if (prefabExists)
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                else
                    Object.DestroyImmediate(prefabContents);
            }

            treePrefab = LoadGeneratedAsset<GameObject>(prefabPath);
            if (treePrefab == null
                || treePrefab.GetComponent<MeshFilter>()?.sharedMesh == null
                || treePrefab.GetComponent<MeshRenderer>()?.sharedMaterials.Length != 2
                || treePrefab.GetComponent<CapsuleCollider>() == null)
                throw new System.InvalidOperationException("Tree prototype prefab is incomplete: " + prefabPath);

            return new TreePrototype { prefab = treePrefab };
        }

        private static float GetTreeTrunkHeight(string species)
        {
            switch (species)
            {
                case "Pine": return 8.5f;
                case "Oak": return 6f;
                default: return 8f;
            }
        }

        private static float GetTreeTrunkRadius(string species)
        {
            switch (species)
            {
                case "Pine": return 0.28f;
                case "Oak": return 0.38f;
                default: return 0.20f;
            }
        }

        private static Mesh BuildTreeMesh(string species)
        {
            var barkParts = new List<CombineInstance>();
            var foliageParts = new List<CombineInstance>();
            float trunkH = GetTreeTrunkHeight(species);
            float trunkR = GetTreeTrunkRadius(species);
            var trunk = BuildCylinder(trunkR, trunkH, 10);
            barkParts.Add(new CombineInstance { mesh = trunk, transform = Matrix4x4.identity });

            if (species == "Pine")
            {
                for (int tier = 0; tier < 7; tier++)
                {
                    float fraction = tier / 7f;
                    float radius = Mathf.Lerp(2.35f, 0.55f, fraction);
                    float height = Mathf.Lerp(2.9f, 1.15f, fraction);
                    var tierMesh = BuildCone(radius, height, 12);
                    foliageParts.Add(new CombineInstance
                    {
                        mesh = tierMesh,
                        transform = Matrix4x4.TRS(
                            new Vector3(0f, 1.4f + tier * 0.95f, 0f),
                            Quaternion.identity,
                            Vector3.one)
                    });
                }
            }
            else
            {
                int branchCount = species == "Oak" ? 7 : 5;
                float branchStart = species == "Oak" ? 2.5f : 4.0f;
                float branchEnd = species == "Oak" ? 6.4f : 7.7f;
                float leafRadius = species == "Oak" ? 1.65f : 1.05f;
                for (int branch = 0; branch < branchCount; branch++)
                {
                    float angle = branch * Mathf.PI * 2f / branchCount + 0.3f;
                    float reach = species == "Oak" ? 1.7f : 1.0f;
                    var end = new Vector3(
                        Mathf.Cos(angle) * reach,
                        branchEnd - (branch % 2) * 0.45f,
                        Mathf.Sin(angle) * reach);
                    AddTreeBranch(barkParts, new Vector3(0f, branchStart, 0f), end,
                        species == "Oak" ? 0.16f : 0.09f);

                    var cluster = BuildIcoSphere(leafRadius * (0.82f + (branch % 3) * 0.08f), 0);
                    foliageParts.Add(new CombineInstance
                    {
                        mesh = cluster,
                        transform = Matrix4x4.TRS(end, Quaternion.Euler(0f, branch * 31f, 0f), Vector3.one)
                    });
                }

                var crown = BuildIcoSphere(species == "Oak" ? 2.1f : 1.3f, 0);
                foliageParts.Add(new CombineInstance
                {
                    mesh = crown,
                    transform = Matrix4x4.TRS(
                        new Vector3(0f, species == "Oak" ? 6.8f : 7.4f, 0f),
                        Quaternion.identity,
                        species == "Birch" ? new Vector3(0.9f, 1.15f, 0.9f) : Vector3.one)
                });
            }

            return CombineTreeSubmeshes(species, barkParts, foliageParts);
        }

        private static void AddTreeBranch(List<CombineInstance> branches, Vector3 start, Vector3 end, float radius)
        {
            var direction = end - start;
            var branchMesh = BuildCylinder(radius, direction.magnitude, 8);
            branches.Add(new CombineInstance
            {
                mesh = branchMesh,
                transform = Matrix4x4.TRS(start, Quaternion.FromToRotation(Vector3.up, direction.normalized), Vector3.one)
            });
        }

        private static Mesh CombineTreeSubmeshes(string species, List<CombineInstance> barkParts,
            List<CombineInstance> foliageParts)
        {
            var barkMesh = new Mesh { name = "Tree_" + species + "_Bark" };
            barkMesh.CombineMeshes(barkParts.ToArray(), true, true);
            var foliageMesh = new Mesh { name = "Tree_" + species + "_Foliage" };
            foliageMesh.CombineMeshes(foliageParts.ToArray(), true, true);

            foreach (var part in barkParts)
                Object.DestroyImmediate(part.mesh);
            foreach (var part in foliageParts)
                Object.DestroyImmediate(part.mesh);

            var treeMesh = new Mesh { name = "Tree_" + species };
            treeMesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = barkMesh, transform = Matrix4x4.identity },
                new CombineInstance { mesh = foliageMesh, transform = Matrix4x4.identity },
            }, false, true);
            Object.DestroyImmediate(barkMesh);
            Object.DestroyImmediate(foliageMesh);
            treeMesh.RecalculateNormals();
            treeMesh.RecalculateBounds();
            return treeMesh;
        }

        private static Mesh BuildCylinder(float radius, float height, int segments)
        {
            var verts = new List<Vector3>();
            var tris  = new List<int>();
            float angleStep = 2 * Mathf.PI / segments;
            // Bottom cap center
            verts.Add(Vector3.zero);
            for (int i = 0; i < segments; i++)
            {
                float a = i * angleStep;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
            // Top ring
            int topOffset = verts.Count;
            verts.Add(new Vector3(0, height, 0));
            for (int i = 0; i < segments; i++)
            {
                float a = i * angleStep;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius));
            }
            // Bottom cap
            for (int i = 0; i < segments; i++)
            {
                tris.Add(0); tris.Add(i + 1); tris.Add((i + 1) % segments + 1);
            }
            // Top cap
            for (int i = 0; i < segments; i++)
            {
                tris.Add(topOffset); tris.Add(topOffset + (i + 1) % segments + 1); tris.Add(topOffset + i + 1);
            }
            // Side quads
            for (int i = 0; i < segments; i++)
            {
                int b0 = i + 1, b1 = (i + 1) % segments + 1;
                int t0 = topOffset + i + 1, t1 = topOffset + (i + 1) % segments + 1;
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(b1); tris.Add(t0); tris.Add(t1);
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh BuildCone(float radius, float height, int segments)
        {
            var verts = new List<Vector3>();
            var tris  = new List<int>();
            float step = 2 * Mathf.PI / segments;
            verts.Add(new Vector3(0, height, 0)); // apex = index 0
            for (int i = 0; i < segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
            // Base center
            verts.Add(Vector3.zero);
            int baseCenter = verts.Count - 1;
            // Side faces
            for (int i = 0; i < segments; i++)
            {
                tris.Add(0); tris.Add((i + 1) % segments + 1); tris.Add(i + 1);
            }
            // Base cap
            for (int i = 0; i < segments; i++)
            {
                tris.Add(baseCenter); tris.Add(i + 1); tris.Add((i + 1) % segments + 1);
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh BuildIcoSphere(float radius, int subdivisions)
        {
            // Start with icosahedron vertices
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new Vector3(-1,  t, 0).normalized * radius,
                new Vector3( 1,  t, 0).normalized * radius,
                new Vector3(-1, -t, 0).normalized * radius,
                new Vector3( 1, -t, 0).normalized * radius,
                new Vector3(0, -1,  t).normalized * radius,
                new Vector3(0,  1,  t).normalized * radius,
                new Vector3(0, -1, -t).normalized * radius,
                new Vector3(0,  1, -t).normalized * radius,
                new Vector3( t, 0, -1).normalized * radius,
                new Vector3( t, 0,  1).normalized * radius,
                new Vector3(-t, 0, -1).normalized * radius,
                new Vector3(-t, 0,  1).normalized * radius,
            };
            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            // No subdivision for simplicity (subdivision=0 is icosahedron)
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Material GetTreeMaterial(string species)
        {
            string matPath = "Assets/6Arena/Art/Materials/Environment/Mat_Tree_" + species + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new System.InvalidOperationException("The URP/Lit shader could not be found.");
            var mat = LoadGeneratedAsset<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = "Mat_Tree_" + species;
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            switch (species)
            {
                case "Pine":  mat.color = new Color(0.22f, 0.38f, 0.16f); break;
                case "Oak":   mat.color = new Color(0.34f, 0.46f, 0.20f); break;
                case "Birch": mat.color = new Color(0.48f, 0.55f, 0.27f); break;
            }
            mat.SetFloat("_Smoothness", 0.0f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetTreeBarkMaterial()
        {
            const string matPath = "Assets/6Arena/Art/Materials/Environment/Mat_Tree_Bark.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new System.InvalidOperationException("The URP/Lit shader could not be found.");

            var material = LoadGeneratedAsset<Material>(matPath);
            if (material == null)
            {
                material = new Material(shader) { name = "Mat_Tree_Bark" };
                AssetDatabase.CreateAsset(material, matPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.color = new Color(0.34f, 0.25f, 0.17f);
            material.SetFloat("_Smoothness", 0.08f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }
        private static void PlaceTreeCluster(List<TreeInstance> instances, Terrain terrain, TerrainData td,
            float cx, float cz, float radius, int count, int[] protoIndices)
        {
            int clusterSeed = Mathf.RoundToInt(cx * 10000f) ^ Mathf.RoundToInt(cz * 10000f) ^ GenerationSeed;
            var rng = new System.Random(clusterSeed);
            for (int i = 0; i < count; i++)
            {
                // Random point within circle
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float dist  = (float)(rng.NextDouble() * radius);
                float nx    = Mathf.Clamp01(cx + Mathf.Cos(angle) * dist);
                float nz    = Mathf.Clamp01(cz + Mathf.Sin(angle) * dist);
                if (InSpawnClearZone(nx, nz)) continue;

                // Don't place trees on very steep slopes
                float slope = td.GetSteepness(nx, nz);
                if (slope > 40f) continue;

                // Don't place too high (snow zone)
                float h = td.GetInterpolatedHeight(nx, nz);
                if (h / TerrainHeight > 0.72f) continue;

                float scale = 0.8f + (float)rng.NextDouble() * 0.6f;
                int proto = protoIndices[rng.Next(protoIndices.Length)];

                var ti = new TreeInstance
                {
                    position       = new Vector3(nx, 0, nz),
                    prototypeIndex = proto,
                    widthScale     = scale,
                    heightScale    = scale,
                    color          = Color.white,
                    lightmapColor  = Color.white,
                };
                instances.Add(ti);
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // SPAWN POINTS
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceSpawnPoints(Terrain terrain, Transform generatedRoot)
        {
            Debug.Log("[ArenaTerrainGen] Placing spawn points…");

            var spawnRoot = new GameObject("SpawnPoints");
            spawnRoot.transform.SetParent(generatedRoot, true);

            Physics.SyncTransforms();

            for (int i = 0; i < SpawnPoints.Length; i++)
            {
                var (nx, nz, label) = SpawnPoints[i];
                if (!TryFindSafeSpawnPosition(terrain, nx, nz, out var position))
                    throw new System.InvalidOperationException(
                        "No clear, walkable position could be found for " + label + ".");

                var spawnGO = new GameObject(label);
                spawnGO.transform.SetParent(spawnRoot.transform);
                spawnGO.transform.position = position;
                spawnGO.tag = "SpawnPoint";

                Debug.Log($"[ArenaTerrainGen] Spawn {i + 1}: {label} at ({position.x:F0}, {position.y:F1}, {position.z:F0})");
            }
        }

        private static bool TryFindSafeSpawnPosition(Terrain terrain, float nx, float nz, out Vector3 position)
        {
            const float searchStep = 0.005f;
            const float capsuleRadius = 0.4f;
            position = Vector3.zero;

            for (int ring = 0; ring <= 4; ring++)
            {
                int segments = ring == 0 ? 1 : 16;
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    float candidateX = Mathf.Clamp01(nx + Mathf.Cos(angle) * ring * searchStep);
                    float candidateZ = Mathf.Clamp01(nz + Mathf.Sin(angle) * ring * searchStep);

                    if (terrain.terrainData.GetSteepness(candidateX, candidateZ) > 30f)
                        continue;

                    float worldX = terrain.transform.position.x + candidateX * TerrainSize;
                    float worldZ = terrain.transform.position.z + candidateZ * TerrainSize;
                    float groundY = terrain.SampleHeight(new Vector3(worldX, 0f, worldZ))
                        + terrain.transform.position.y;
                    var groundPosition = new Vector3(worldX, groundY, worldZ);

                    var lower = groundPosition + Vector3.up * 0.5f;
                    var upper = groundPosition + Vector3.up * 1.4f;
                    var overlaps = Physics.OverlapCapsule(
                        lower, upper, capsuleRadius, ~0, QueryTriggerInteraction.Ignore);
                    bool obstructed = false;
                    foreach (var overlap in overlaps)
                    {
                        if (overlap.GetComponent<TerrainCollider>() == null)
                        {
                            obstructed = true;
                            break;
                        }
                    }
                    if (obstructed)
                        continue;

                    if (!NavMesh.SamplePosition(groundPosition, out var navHit, 2f, NavMesh.AllAreas))
                        continue;

                    position = navHit.position + Vector3.up * 0.05f;
                    return true;
                }
            }

            return false;
        }

        private static void BakeNavigationAndValidateSpawns(Transform generatedRoot)
        {
            var surface = generatedRoot.GetComponentInChildren<NavMeshSurface>(true);
            if (surface == null)
            {
                var navigation = generatedRoot.Find("Navigation");
                if (navigation == null)
                {
                    var navigationObject = new GameObject("Navigation");
                    navigationObject.transform.SetParent(generatedRoot, true);
                    navigation = navigationObject.transform;
                }
                surface = navigation.GetComponent<NavMeshSurface>();
                if (surface == null)
                    surface = navigation.gameObject.AddComponent<NavMeshSurface>();
            }

            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(TerrainSize * 0.5f, TerrainHeight * 0.5f, TerrainSize * 0.5f);
            surface.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;
            surface.BuildNavMesh();

            if (surface.navMeshData == null)
                throw new System.InvalidOperationException("Unity did not create battlefield navigation data.");
        }

        // ─────────────────────────────────────────────────────────────────
        // LIGHTING & ATMOSPHERE
        // ─────────────────────────────────────────────────────────────────
        private static void SetupLightingAndAtmosphere(Transform generatedRoot)
        {
            Debug.Log("[ArenaTerrainGen] Setting up lighting…");

            // ── Directional light (sun) ───────────────────────────────────
            var sunGO = new GameObject("Sun_Directional");
            sunGO.transform.SetParent(generatedRoot, true);
            var sunLight = sunGO.AddComponent<Light>();
            sunLight.type      = LightType.Directional;
            sunLight.intensity = 1.2f;
            sunLight.color     = new Color(1.00f, 0.96f, 0.84f); // warm afternoon
            sunLight.shadows   = LightShadows.Soft;
            sunLight.shadowStrength = 0.85f;
            sunLight.shadowBias = 0.05f;
            sunGO.transform.rotation = Quaternion.Euler(45f, 225f, 0f); // 45° elevation, SW direction

            // ── Ambient lighting ──────────────────────────────────────────
            RenderSettings.ambientMode      = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor   = new Color(0.52f, 0.68f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.52f, 0.42f);
            RenderSettings.ambientGroundColor  = new Color(0.22f, 0.20f, 0.18f);
            RenderSettings.ambientIntensity    = 1.0f;

            // ── Fog ───────────────────────────────────────────────────────
            ConfigureBattlefieldAtmosphere();

            // ── Skybox (use built-in Procedural skybox) ───────────────────
            const string skyPath = "Assets/6Arena/Art/Materials/Environment/Mat_Skybox_Day.mat";
            var skyMat = LoadGeneratedAsset<Material>(skyPath);
            if (skyMat == null)
            {
                var skyShader = Shader.Find("Skybox/Procedural");
                if (skyShader == null)
                    throw new System.InvalidOperationException("The procedural skybox shader could not be found.");
                skyMat = new Material(skyShader) { name = "Mat_Skybox_Day" };
                skyMat.SetFloat("_SunSize", 0.03f);
                skyMat.SetFloat("_AtmosphereThickness", 1.0f);
                skyMat.SetColor("_GroundColor", new Color(0.36f, 0.35f, 0.34f));
                skyMat.SetColor("_SkyTint", new Color(0.52f, 0.68f, 0.86f));
                AssetDatabase.CreateAsset(skyMat, skyPath);
            }
            RenderSettings.skybox = skyMat;
        }

        // ─────────────────────────────────────────────────────────────────
        // VOLUME PROFILE (URP post-process)
        // ─────────────────────────────────────────────────────────────────
        private static void SetupVolumeProfile(Transform generatedRoot)
        {
            Debug.Log("[ArenaTerrainGen] Creating URP Volume Profile…");

            // Create a Global Volume with a profile
            var volumeGO = new GameObject("GlobalVolume_Battlefield");
            volumeGO.transform.SetParent(generatedRoot, true);
            var volume   = volumeGO.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0;

            string profilePath = "Assets/6Arena/Settings/BattlefieldVolumeProfile.asset";
            var profile = LoadGeneratedAsset<VolumeProfile>(profilePath);
            bool createAsset = profile == null;
            if (createAsset)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "BattlefieldVolumeProfile";
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            RemoveNullVolumeComponents(profile);
            volume.sharedProfile = profile;

            // Add Tonemapping
            var tonemap = GetOrAddVolumeComponent<Tonemapping>(profile);
            tonemap.mode.Override(TonemappingMode.ACES);

            // Add Color Adjustments
            var ca = GetOrAddVolumeComponent<ColorAdjustments>(profile);
            ca.postExposure.Override(0f);
            ca.contrast.Override(5f);
            ca.saturation.Override(8f);

            // Add Bloom
            var bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(0.08f);

            // Add Depth of Field (subtle — not gameplay-obstructive)
            // Skip DOF for FPS game clarity

            // Add Vignette (subtle)
            var vignette = GetOrAddVolumeComponent<Vignette>(profile);
            vignette.intensity.Override(0.04f);
            vignette.smoothness.Override(0.5f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaTerrainGen] Volume Profile saved: " + profilePath);
        }

        private static void RemoveNullVolumeComponents(VolumeProfile profile)
        {
            profile.components.RemoveAll(component => component == null);
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component))
                return component;

            component = profile.Add<T>(true);
            if (!AssetDatabase.Contains(component))
                AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(component);
            return component;
        }

        private static void EnsurePreviewCamera(Transform generatedRoot)
        {
            var terrain = generatedRoot.GetComponentInChildren<Terrain>();
            if (terrain == null || terrain.terrainData == null)
                throw new System.InvalidOperationException("Cannot create the battlefield preview camera without terrain.");

            var cameraObject = generatedRoot.Find("BattlefieldPreviewCamera");
            Camera camera;
            if (cameraObject == null)
            {
                var newCameraObject = new GameObject("BattlefieldPreviewCamera");
                newCameraObject.transform.SetParent(generatedRoot, true);
                camera = newCameraObject.AddComponent<Camera>();
            }
            else
            {
                camera = cameraObject.GetComponent<Camera>();
                if (camera == null)
                    camera = cameraObject.gameObject.AddComponent<Camera>();
            }
            ConfigurePreviewCamera(generatedRoot, terrain);
            camera.allowHDR = true;
            camera.allowMSAA = true;

            bool hasMainCamera = false;
            foreach (var sceneRoot in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var existingCamera in sceneRoot.GetComponentsInChildren<Camera>(true))
                {
                    if (existingCamera != camera && existingCamera.CompareTag("MainCamera"))
                    {
                        hasMainCamera = true;
                        break;
                    }
                }
                if (hasMainCamera) break;
            }
            if (!hasMainCamera)
                camera.tag = "MainCamera";
        }

        private static void ConfigurePreviewCamera(Transform generatedRoot, Terrain terrain)
        {
            Camera previewCamera = null;
            foreach (var camera in generatedRoot.GetComponentsInChildren<Camera>(true))
            {
                if (camera.name == "BattlefieldPreviewCamera")
                {
                    previewCamera = camera;
                    break;
                }
            }

            if (previewCamera == null)
                throw new System.InvalidOperationException("Battlefield preview camera could not be created.");

            var center = terrain.transform.position + terrain.terrainData.size * 0.5f;
            Undo.RecordObject(previewCamera.transform, "Frame Battlefield Preview Camera");
            Undo.RecordObject(previewCamera, "Configure Battlefield Preview Camera");
            previewCamera.transform.position = center + new Vector3(0f, 100f, -220f);
            previewCamera.transform.rotation = Quaternion.LookRotation(center - previewCamera.transform.position);
            previewCamera.clearFlags = CameraClearFlags.Skybox;
            previewCamera.fieldOfView = 60f;
            previewCamera.nearClipPlane = 0.3f;
            previewCamera.farClipPlane = 2400f;
            previewCamera.cullingMask = ~0;
            previewCamera.enabled = true;
            var cameraData = previewCamera.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData == null)
                cameraData = previewCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.renderShadows = true;
            cameraData.volumeLayerMask = ~0;
            cameraData.volumeTrigger = previewCamera.transform;
            EditorUtility.SetDirty(previewCamera.transform);
            EditorUtility.SetDirty(previewCamera);
            EditorUtility.SetDirty(cameraData);
        }

        [MenuItem("6Arena/Validate Battlefield", priority = 11)]
        private static void ValidateBattlefield()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                EditorUtility.DisplayDialog("6Arena Validation",
                    "Open the saved Battlefield scene before running validation.", "OK");
                return;
            }

            var errors = new List<string>();
            var generatedRoot = FindGeneratedRoot(scene);
            if (generatedRoot == null)
            {
                errors.Add("Generated battlefield root is missing.");
            }
            else
            {
                ValidateGeneratedBattlefield(generatedRoot, errors);
            }

            bool buildSceneEnabled = false;
            foreach (var buildScene in EditorBuildSettings.scenes)
            {
                if (buildScene.path == ScenePath && buildScene.enabled)
                {
                    buildSceneEnabled = true;
                    break;
                }
            }
            if (!buildSceneEnabled)
                errors.Add("Battlefield is not enabled in Build Settings.");

            if (errors.Count == 0)
            {
                Debug.Log("[ArenaTerrainGen] Battlefield validation passed.");
                EditorUtility.DisplayDialog("6Arena Validation",
                    "Structural validation passed. Open the Game view and inspect the scene visually.", "OK");
                return;
            }

            foreach (var error in errors)
                Debug.LogError("[ArenaTerrainGen] " + error);
            EditorUtility.DisplayDialog("6Arena Validation",
                "Validation found " + errors.Count + " issue(s). See the Console for details.", "OK");
        }

        private static GameObject FindGeneratedRoot(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == GeneratedRootName)
                    return root;
            }
            return null;
        }

        private static void ValidateGeneratedBattlefield(GameObject generatedRoot, List<string> errors)
        {
            var terrain = generatedRoot.GetComponentInChildren<Terrain>();
            if (terrain == null || terrain.terrainData == null)
            {
                errors.Add("Terrain or TerrainData reference is missing.");
                return;
            }

            var terrainCollider = terrain.GetComponent<TerrainCollider>();
            if (terrainCollider == null || terrainCollider.terrainData != terrain.terrainData)
                errors.Add("Terrain collider is missing or references different TerrainData.");
            if (terrain.terrainData.terrainLayers == null || terrain.terrainData.terrainLayers.Length < 5)
                errors.Add("Expected five terrain layers.");
            else
            {
                foreach (var layer in terrain.terrainData.terrainLayers)
                {
                    if (layer == null || layer.diffuseTexture == null)
                        errors.Add("A terrain layer is missing its albedo texture.");
                }
            }
            if (terrain.materialTemplate == null || terrain.materialTemplate.shader == null
                || terrain.materialTemplate.shader.name != "Universal Render Pipeline/Terrain/Lit")
                errors.Add("Terrain does not have the URP Terrain Lit material assigned.");
            if (terrain.treeDistance < 1000f || terrain.treeBillboardDistance < terrain.treeDistance)
                errors.Add("Tree draw/billboard distances do not preserve full-mesh URP tree rendering.");
            if (terrain.terrainData.treePrototypes == null || terrain.terrainData.treePrototypes.Length < 3
                || terrain.terrainData.treeInstanceCount == 0)
                errors.Add("Tree prototypes or placed trees are missing.");
            else
            {
                var treeSpecies = new HashSet<string>();
                foreach (var prototype in terrain.terrainData.treePrototypes)
                {
                    if (prototype.prefab != null)
                        treeSpecies.Add(prototype.prefab.name);
                    if (prototype.prefab == null
                        || prototype.prefab.GetComponent<MeshFilter>()?.sharedMesh == null
                        || prototype.prefab.GetComponent<MeshRenderer>()?.sharedMaterials.Length != 2
                        || prototype.prefab.GetComponent<CapsuleCollider>() == null)
                    {
                        errors.Add("A tree prototype is missing its two-material mesh or trunk collider.");
                        continue;
                    }

                    var renderer = prototype.prefab.GetComponent<MeshRenderer>();
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null || material.shader == null
                            || material.shader.name != "Universal Render Pipeline/Lit")
                            errors.Add("Tree prototype has a missing or non-URP material: " + prototype.prefab.name);
                    }

                    if (prototype.prefab.GetComponent<MeshFilter>().sharedMesh.subMeshCount != 2)
                        errors.Add("Tree prototype does not separate bark and foliage: " + prototype.prefab.name);
                }
                if (treeSpecies.Count != 3)
                    errors.Add("Pine, Oak, and Birch tree prototypes are not all configured.");
            }
            if (terrain.terrainData.detailPrototypes == null || terrain.terrainData.detailPrototypes.Length < 2)
                errors.Add("Grass and bush detail prototypes are missing.");

            var structures = generatedRoot.transform.Find("Structures");
            if (structures == null)
            {
                errors.Add("Generated structures root is missing.");
            }
            else
            {
                int structureColliderCount = 0;
                foreach (var renderer in structures.GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled || renderer.forceRenderingOff)
                        errors.Add("Structure renderer is disabled: " + renderer.name);
                    if (renderer.GetComponent<Collider>() == null)
                        errors.Add("Rendered structure has no collider: " + renderer.name);
                    else
                        structureColliderCount++;
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null || material.shader == null)
                            errors.Add("Structure renderer has a missing material or shader: " + renderer.name);
                    }
                }
                if (structureColliderCount == 0)
                    errors.Add("No collidable structures were found.");

                string[] requiredLandmarks =
                {
                    "Watchtower_Central", "RuinedBuilding_SE_A", "AbandonedBuilding_NE",
                    "Boulders_NW_A", "Barricade_Canyon_A", "RuinWall_SW_A"
                };
                foreach (var landmark in requiredLandmarks)
                    if (structures.transform.Find(landmark) == null)
                        errors.Add("A required Battlefield landmark is missing: " + landmark);
            }

            float[,] heights = terrain.terrainData.GetHeights(0, 0,
                terrain.terrainData.heightmapResolution, terrain.terrainData.heightmapResolution);
            float minHeight = 1f;
            float maxHeight = 0f;
            for (int z = 0; z < heights.GetLength(0); z++)
            {
                for (int x = 0; x < heights.GetLength(1); x++)
                {
                    minHeight = Mathf.Min(minHeight, heights[z, x]);
                    maxHeight = Mathf.Max(maxHeight, heights[z, x]);
                }
            }
            if ((maxHeight - minHeight) * terrain.terrainData.size.y < 20f)
                errors.Add("Terrain elevation range is unexpectedly low.");

            int spawnCount = 0;
            var spawnPositions = new List<Vector3>();
            foreach (var transform in generatedRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!transform.name.StartsWith("Spawn_", System.StringComparison.Ordinal))
                    continue;

                spawnCount++;
                spawnPositions.Add(transform.position);
                var normalized = new Vector3(
                    (transform.position.x - terrain.transform.position.x) / terrain.terrainData.size.x,
                    0f,
                    (transform.position.z - terrain.transform.position.z) / terrain.terrainData.size.z);
                if (normalized.x < 0f || normalized.x > 1f || normalized.z < 0f || normalized.z > 1f)
                    errors.Add("Spawn point lies outside the terrain: " + transform.name);
                if (!NavMesh.SamplePosition(transform.position, out _, 1f, NavMesh.AllAreas))
                    errors.Add("Spawn point is not NavMesh-reachable: " + transform.name);

                var overlaps = Physics.OverlapCapsule(
                    transform.position + Vector3.up * 0.5f,
                    transform.position + Vector3.up * 1.4f,
                    0.4f,
                    ~0,
                    QueryTriggerInteraction.Ignore);
                foreach (var overlap in overlaps)
                {
                    if (overlap.GetComponent<TerrainCollider>() == null)
                    {
                        errors.Add("Spawn point overlaps an obstacle: " + transform.name);
                        break;
                    }
                }
            }
            if (spawnCount != SpawnPoints.Length)
                errors.Add("Expected six distinct spawn points; found " + spawnCount + ".");
            for (int i = 0; i < spawnPositions.Count; i++)
            {
                for (int j = i + 1; j < spawnPositions.Count; j++)
                {
                    if (Vector3.Distance(spawnPositions[i], spawnPositions[j]) < 20f)
                        errors.Add("Spawn points are too close together.");
                }
            }

            var navMeshSurface = generatedRoot.GetComponentInChildren<NavMeshSurface>();
            if (navMeshSurface == null)
                errors.Add("NavMeshSurface component is missing.");
            else if (navMeshSurface.navMeshData == null
                || navMeshSurface.collectObjects != CollectObjects.Volume
                || (navMeshSurface.size - terrain.terrainData.size).sqrMagnitude > 0.01f)
                errors.Add("NavMesh data or its terrain-sized collection bounds are invalid.");
            else if (NavMesh.CalculateTriangulation().vertices.Length == 0)
                errors.Add("Navigation data contains no walkable NavMesh polygons.");
            if (generatedRoot.GetComponentInChildren<Camera>() == null)
                errors.Add("Battlefield preview camera is missing.");
            if (Camera.main == null)
                errors.Add("Scene has no MainCamera for Game-view preview.");
            var previewCamera = generatedRoot.GetComponentInChildren<Camera>();
            if (previewCamera != null)
            {
                var cameraData = previewCamera.GetComponent<UniversalAdditionalCameraData>();
                if (cameraData == null || !cameraData.renderPostProcessing)
                    errors.Add("Preview camera is not configured to render the supported Volume Profile effects.");
            }
            var volume = generatedRoot.GetComponentInChildren<Volume>();
            if (volume == null || volume.sharedProfile == null
                || volume.sharedProfile.components.Count < 4
                || volume.sharedProfile.components.Contains(null))
                errors.Add("Global Volume profile is missing or has incomplete component references.");

            foreach (var gameObject in generatedRoot.GetComponentsInChildren<Transform>(true))
            {
                if (UnityEditor.GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject.gameObject) > 0)
                    errors.Add("Missing script found on " + gameObject.name + ".");
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // BUILD SETTINGS
        // ─────────────────────────────────────────────────────────────────
        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            foreach (var s in scenes)
            {
                if (s.path == ScenePath) { found = true; break; }
            }
            if (!found)
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log("[ArenaTerrainGen] Battlefield scene added to build settings.");
            }
        }
    }
}
