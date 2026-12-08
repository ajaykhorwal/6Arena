using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SixArena.Editor
{
    /// <summary>
    /// Phase 2: Complete Coastal Military Battlefield Generator.
    /// Produces a compact 180x180 playable island inside a 220x220 terrain footprint
    /// surrounded by ocean water, with continuous coastline collision boundary,
    /// 2 distinct houses, 2 climbable sniper towers, 2 shipping containers,
    /// fences, large boulders, 3 tree species, grass/shrubs, and 6 balanced spawns.
    /// </summary>
    [InitializeOnLoad]
    public static class ArenaTerrainGenerator
    {
        // ── Coastal Battlefield Dimensions ────────────────────────────────
        private const int TerrainSize = 220;
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;
        private const int DetailRes = 512;
        private const int DetailPatchRes = 32;
        private const float TerrainHeight = 45f;
        private const float WaterY = 4.0f;
        private const float IslandCenterX = 110f;
        private const float IslandCenterZ = 110f;
        private const float BaseCoastRadius = 86f;
        private const int BoundarySegments = 96;
        private const int GenerationSeed = 6042026;

        private const string ScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string GeneratedRootName = "SixArena_GeneratedBattlefield";
        private const string GeneratorVersionStamp = "CoastalBattlefield_v1";
        private const string VersionStampFile = "Logs/6Arena_CoastalBattlefield_Version.txt";
        private const string ReportLogFile = "Logs/6Arena_CoastalBattlefield_Report.log";
        private const string ScreenshotDir = "Logs/Screenshots";

        // ── Fixed Tactical Layout Specs (normalized around 110, 110) ──────
        private struct PadSpec
        {
            public string Name;
            public float X;
            public float Z;
            public float Radius;
            public float BlendRadius;
            public float TargetHeight;
        }

        private static readonly PadSpec[] LandmarkPads =
        {
            new PadSpec { Name = "House_NW_Outpost", X = 83f, Z = 136f, Radius = 6.8f, BlendRadius = 12.5f, TargetHeight = 8.4f },
            new PadSpec { Name = "House_SE_RadioStation", X = 137f, Z = 84f, Radius = 7.0f, BlendRadius = 12.5f, TargetHeight = 8.4f },
            new PadSpec { Name = "SniperTower_SW_Timber", X = 73f, Z = 94f, Radius = 5.4f, BlendRadius = 10.5f, TargetHeight = 9.0f },
            new PadSpec { Name = "SniperTower_NE_Steel", X = 147f, Z = 126f, Radius = 5.4f, BlendRadius = 10.5f, TargetHeight = 9.0f },
            new PadSpec { Name = "ShippingContainer_Central_Olive", X = 102f, Z = 117f, Radius = 4.8f, BlendRadius = 9.0f, TargetHeight = 8.0f },
            new PadSpec { Name = "ShippingContainer_East_RustBlue", X = 120f, Z = 99f, Radius = 4.8f, BlendRadius = 9.0f, TargetHeight = 8.0f },
        };

        private static readonly (float angleDeg, float normRadius, string label)[] SpawnSpecs =
        {
            (-135f, 0.60f, "Spawn_SW_OpenValley"), // Preserved exact name for CharacterTest compatibility
            (-75f,  0.59f, "Spawn_S_CoveTerrace"),
            (-15f,  0.60f, "Spawn_SE_RuinsApproach"),
            (45f,   0.60f, "Spawn_NE_Cliffside"),
            (105f,  0.62f, "Spawn_N_TimberGrove"),
            (165f,  0.60f, "Spawn_NW_CoastalOutpost"),
        };

        static ArenaTerrainGenerator()
        {
            EditorApplication.delayCall += AutoRunCoastalUpgradeIfPending;
        }

        private static void AutoRunCoastalUpgradeIfPending()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            string currentStamp = File.Exists(VersionStampFile) ? File.ReadAllText(VersionStampFile).Trim() : string.Empty;
            if (currentStamp == GeneratorVersionStamp)
                return;

            // Only auto-run if the active scene has no unsaved edits from another workflow
            var active = SceneManager.GetActiveScene();
            if (active.isDirty && active.path != ScenePath)
            {
                Debug.LogWarning("[ArenaTerrainGen] Active scene has unsaved changes; run '6Arena > Generate Coastal Battlefield' manually when ready.");
                return;
            }

            try
            {
                GenerateCoastalBattlefieldInternal(showDialog: false);
                File.WriteAllText(VersionStampFile, GeneratorVersionStamp);
                CoastalPlayTestRunner.ScheduleOneShotAfterGeneration();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // MENU ENTRY POINTS
        // ─────────────────────────────────────────────────────────────────
        [MenuItem("6Arena/Generate Coastal Battlefield", priority = 10)]
        public static void GenerateCoastalBattlefield()
        {
            GenerateCoastalBattlefieldInternal(showDialog: true);
            File.WriteAllText(VersionStampFile, GeneratorVersionStamp);
        }

        [MenuItem("6Arena/Generate Battlefield", priority = 11)]
        public static void GenerateBattlefieldLegacyAlias()
        {
            GenerateCoastalBattlefield();
        }

        [MenuItem("6Arena/Validate Battlefield", priority = 12)]
        public static void ValidateBattlefieldMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var errors = new List<string>();
            var report = new StringBuilder();
            var root = FindGeneratedRoot(scene);
            ValidateAll(root, errors, report);
            File.WriteAllText(ReportLogFile, report.ToString());

            if (errors.Count == 0)
            {
                Debug.Log("[ArenaTerrainGen] Coastal Battlefield validation PASSED.\n" + report);
                EditorUtility.DisplayDialog("6Arena Validation", "All Coastal Battlefield checks PASSED!\nSee Logs/6Arena_CoastalBattlefield_Report.log", "OK");
            }
            else
            {
                foreach (var e in errors) Debug.LogError("[ArenaTerrainGen] " + e);
                EditorUtility.DisplayDialog("6Arena Validation", $"Validation found {errors.Count} issue(s). Check Console & Logs.", "OK");
            }
        }

        [MenuItem("6Arena/Capture Battlefield Screenshots", priority = 13)]
        public static void CaptureScreenshotsMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var root = FindGeneratedRoot(scene);
            if (root != null)
            {
                CaptureAllScreenshots(root);
                Debug.Log("[ArenaTerrainGen] Screenshots captured to " + ScreenshotDir);
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // CORE PIPELINE
        // ─────────────────────────────────────────────────────────────────
        private static void GenerateCoastalBattlefieldInternal(bool showDialog)
        {
            Debug.Log("[ArenaTerrainGen] Starting Coastal Military Battlefield generation...");
            CoastalLandmarkBuilder.ClearCaches();
            EnsureDirectories();

            var scene = CreateOrOpenScene();
            var generatedRoot = PrepareGeneratedRoot();

            // 1. Terrain data + coastal heightmap + 5 textured terrain layers
            var terrainData = GenerateTerrainData();
            AssignCoastalTerrainLayers(terrainData);
            var terrainGO = CreateTerrainGameObject(terrainData, generatedRoot.transform);
            var terrain = terrainGO.GetComponent<Terrain>();

            // 2. Surrounding ocean water + continuous physical shoreline boundary + NavMesh water exclusion
            CreateOceanAndWaterExclusion(generatedRoot.transform);
            var boundaryPoints = CreateContinuousCoastlineBoundary(terrain, generatedRoot.transform);

            // 3. Zone A landmarks (2 Houses, 2 Sniper Towers, 2 Shipping Containers, Fences, Large Rocks)
            PlaceLandmarksAndCover(terrain, generatedRoot.transform);

            // 4. Vegetation (3 coastal tree species + grass/shrub terrain detail)
            PlantCoastalVegetation(terrain, terrainData, generatedRoot.transform);

            // 5. Bake NavMesh inside playable island only
            BakeCoastalNavMesh(generatedRoot.transform);

            // 6. Six balanced tactical spawns (validated against boundary, NavMesh & obstacles)
            PlaceSixBalancedSpawns(terrain, generatedRoot.transform);

            // 7. Coastal daytime lighting, skybox, horizon haze, URP Volume & Preview Camera
            SetupCoastalLightingAndSkybox(generatedRoot.transform);
            SetupVolumeProfile(generatedRoot.transform);
            EnsurePreviewCamera(generatedRoot.transform, terrain);

            // 8. Save assets, scene & build settings
            EditorUtility.SetDirty(terrainData);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Failed to save Battlefield scene to " + ScenePath);

            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();

            // 9. Comprehensive Validation + Traversal/Boundary Checks + Screenshot Capture
            var errors = new List<string>();
            var report = new StringBuilder();
            ValidateAll(generatedRoot, errors, report);
            RunTraversalAndBoundaryTests(terrain, generatedRoot, boundaryPoints, errors, report);
            CaptureAllScreenshots(generatedRoot);

            Directory.CreateDirectory(Path.GetDirectoryName(ReportLogFile)!);
            File.WriteAllText(ReportLogFile, report.ToString());

            if (errors.Count > 0)
            {
                foreach (var err in errors)
                    Debug.LogError("[ArenaTerrainGen] Validation Error: " + err);
                if (showDialog)
                    EditorUtility.DisplayDialog("6Arena Coastal Battlefield", $"Generated with {errors.Count} validation error(s). See Console.", "OK");
            }
            else
            {
                Debug.Log("[ArenaTerrainGen] Coastal Military Battlefield generated and verified with 0 errors!\n" + report);
                if (showDialog)
                    EditorUtility.DisplayDialog("6Arena Coastal Battlefield", "Coastal Battlefield generated, validated, and saved!\nSee Logs/6Arena_CoastalBattlefield_Report.log", "OK");
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // DIRECTORIES & SCENE MANAGEMENT
        // ─────────────────────────────────────────────────────────────────
        private static void EnsureDirectories()
        {
            var dirs = new[]
            {
                "Assets/6Arena/Scenes/Battlefield",
                "Assets/6Arena/Art/Terrain",
                "Assets/6Arena/Art/Environment/Structures",
                "Assets/6Arena/Art/Environment/Vegetation",
                "Assets/6Arena/Art/Materials/Terrain",
                "Assets/6Arena/Art/Materials/Environment",
                "Assets/6Arena/Art/Textures/Environment",
                "Assets/6Arena/Prefabs/Environment",
                "Assets/6Arena/Settings",
            };

            foreach (var d in dirs)
            {
                var parts = d.Split('/');
                string cur = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    string next = cur + "/" + parts[i];
                    if (!AssetDatabase.IsValidFolder(next))
                        AssetDatabase.CreateFolder(cur, parts[i]);
                    cur = next;
                }
            }

            Directory.CreateDirectory("Logs");
            Directory.CreateDirectory(ScreenshotDir);
        }

        private static Scene CreateOrOpenScene()
        {
            if (File.Exists(ScenePath))
                return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            return scene;
        }

        private static GameObject PrepareGeneratedRoot()
        {
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var toRemove = new List<GameObject>();
            foreach (var go in roots)
            {
                if (go.name == GeneratedRootName || IsLegacyRootName(go.name))
                    toRemove.Add(go);
            }

            foreach (var go in toRemove)
                Undo.DestroyObjectImmediate(go);

            var root = new GameObject(GeneratedRootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate Coastal Battlefield");
            return root;
        }

        private static bool IsLegacyRootName(string n) =>
            n == "Battlefield_Terrain" || n == "Structures" || n == "Navigation"
            || n == "SpawnPoints" || n == "Sun_Directional" || n == "GlobalVolume_Battlefield"
            || n == "BattlefieldPreviewCamera" || n == "Main Camera";

        // ─────────────────────────────────────────────────────────────────
        // COASTAL ISLAND HEIGHTMAP
        // ─────────────────────────────────────────────────────────────────
        private static TerrainData GenerateTerrainData()
        {
            const string assetPath = "Assets/6Arena/Art/Terrain/BattlefieldTerrainData.asset";
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            bool create = td == null;
            if (create) td = new TerrainData();

            td.heightmapResolution = HeightmapRes;
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            td.alphamapResolution = AlphamapRes;
            td.SetDetailResolution(DetailRes, DetailPatchRes);

            float[,] heights = new float[HeightmapRes, HeightmapRes];
            for (int z = 0; z < HeightmapRes; z++)
            {
                float worldZ = z / (float)(HeightmapRes - 1) * TerrainSize;
                for (int x = 0; x < HeightmapRes; x++)
                {
                    float worldX = x / (float)(HeightmapRes - 1) * TerrainSize;
                    float hMeters = EvaluateIslandHeightMeters(worldX, worldZ);
                    heights[z, x] = Mathf.Clamp01(hMeters / TerrainHeight);
                }
            }

            heights = SmoothHeights(heights, HeightmapRes, 1);
            td.SetHeights(0, 0, heights);

            if (create) AssetDatabase.CreateAsset(td, assetPath);
            else EditorUtility.SetDirty(td);
            return td;
        }

        public static float GetOrganicCoastRadius(float theta)
        {
            return BaseCoastRadius
                + 5.2f * Mathf.Sin(3f * theta + 0.6f)
                + 3.4f * Mathf.Cos(5f * theta - 1.1f)
                + 2.2f * Mathf.Sin(2f * theta + 2.0f);
        }

        private static float EvaluateIslandHeightMeters(float wx, float wz)
        {
            float dx = wx - IslandCenterX;
            float dz = wz - IslandCenterZ;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            float theta = Mathf.Atan2(dz, dx);
            float coastR = GetOrganicCoastRadius(theta);
            float u = r / Mathf.Max(1f, coastR);

            // Multi-octave micro terrain undulation
            float micro = (Mathf.PerlinNoise(wx * 0.032f + 19f, wz * 0.032f + 37f) - 0.5f) * 2.1f
                        + (Mathf.PerlinNoise(wx * 0.085f + 71f, wz * 0.085f + 53f) - 0.5f) * 0.65f;

            float height;
            if (u <= 0.48f)
            {
                // Zone A: Central combat area (gentle accessible terrain 7.4m .. 9.6m)
                float centerRise = Mathf.Sin(u / 0.48f * Mathf.PI) * 0.8f;
                height = 8.0f + centerRise + micro * 0.7f;
            }
            else if (u <= 0.76f)
            {
                // Zone B: Outer elevated tactical ground with 4 walkable passes
                float t = (u - 0.48f) / 0.28f;
                float bell = Mathf.Sin(t * Mathf.PI); // peaks around u = 0.62
                float passMod = 0.52f + 0.48f * Mathf.Cos(4f * theta + 0.8f); // 4 lower passes, 4 higher ridges
                float outerKnoll = bell * (2.6f + 4.8f * passMod);
                height = 8.2f + outerKnoll + micro * 0.85f;
            }
            else if (u <= 1.00f)
            {
                // Zone C: Transition from outer ridge down through sandy beach to WaterY (4.0m)
                float t = (u - 0.76f) / 0.24f;
                float s = t * t * (3f - 2f * t);
                // Add gentle beach shelf flattening between t=0.45 and t=0.80
                float ridgeEdge = 8.4f + micro * 0.4f;
                height = Mathf.Lerp(ridgeEdge, WaterY, s);
                if (t > 0.35f && t < 0.85f)
                {
                    float berm = Mathf.Sin(((t - 0.35f) / 0.5f) * Mathf.PI) * 0.55f;
                    height += berm;
                }
            }
            else
            {
                // Zone D: Underwater shallow coastal seabed down to 0.7m
                float t = Mathf.Clamp01((u - 1.00f) / 0.22f);
                float s = t * t * (3f - 2f * t);
                height = Mathf.Lerp(WaterY, 0.75f, s) + micro * 0.15f;
            }

            // Smooth flat terrain pads beneath Zone A buildings, towers, and shipping containers
            foreach (var pad in LandmarkPads)
            {
                float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(pad.X, pad.Z));
                if (d < pad.BlendRadius)
                {
                    float w = d <= pad.Radius
                        ? 1f
                        : 1f - Mathf.SmoothStep(0f, 1f, (d - pad.Radius) / (pad.BlendRadius - pad.Radius));
                    height = Mathf.Lerp(height, pad.TargetHeight, w);
                }
            }

            return Mathf.Clamp(height, 0.4f, TerrainHeight - 1f);
        }

        private static float[,] SmoothHeights(float[,] src, int res, int passes)
        {
            var cur = src;
            for (int p = 0; p < passes; p++)
            {
                var next = (float[,])cur.Clone();
                for (int z = 1; z < res - 1; z++)
                {
                    for (int x = 1; x < res - 1; x++)
                    {
                        next[z, x] = (cur[z, x] * 4f + cur[z - 1, x] + cur[z + 1, x] + cur[z, x - 1] + cur[z, x + 1]) / 8f;
                    }
                }
                cur = next;
            }
            return cur;
        }

        // ─────────────────────────────────────────────────────────────────
        // COASTAL TERRAIN TEXTURES & SPLATMAP (GRASS, DIRT, SAND, ROCK, GRAVEL)
        // ─────────────────────────────────────────────────────────────────
        private static void AssignCoastalTerrainLayers(TerrainData td)
        {
            var layers = new[]
            {
                CreateCoastalTerrainLayer("Grass",  new Color(0.32f, 0.47f, 0.21f), new Color(0.24f, 0.37f, 0.15f), 7f),
                CreateCoastalTerrainLayer("Dirt",   new Color(0.49f, 0.39f, 0.26f), new Color(0.38f, 0.30f, 0.19f), 6f),
                CreateCoastalTerrainLayer("Sand",   new Color(0.83f, 0.74f, 0.54f), new Color(0.75f, 0.65f, 0.45f), 8f),
                CreateCoastalTerrainLayer("Rock",   new Color(0.46f, 0.45f, 0.42f), new Color(0.36f, 0.35f, 0.32f), 5f),
                CreateCoastalTerrainLayer("Gravel", new Color(0.54f, 0.50f, 0.43f), new Color(0.42f, 0.39f, 0.33f), 5f),
            };
            td.terrainLayers = layers;

            float[,,] splat = new float[AlphamapRes, AlphamapRes, layers.Length];
            for (int z = 0; z < AlphamapRes; z++)
            {
                float nz = z / (float)(AlphamapRes - 1);
                float wz = nz * TerrainSize;
                for (int x = 0; x < AlphamapRes; x++)
                {
                    float nx = x / (float)(AlphamapRes - 1);
                    float wx = nx * TerrainSize;

                    float hMeters = td.GetInterpolatedHeight(nx, nz);
                    float steep = td.GetSteepness(nx, nz);
                    float r = Vector2.Distance(new Vector2(wx, wz), new Vector2(IslandCenterX, IslandCenterZ));
                    float u = r / Mathf.Max(1f, GetOrganicCoastRadius(Mathf.Atan2(wz - IslandCenterZ, wx - IslandCenterX)));

                    float sandLineNoise = (Mathf.PerlinNoise(wx * 0.08f + 12f, wz * 0.08f + 44f) - 0.5f) * 0.9f;
                    float patchNoise = Mathf.PerlinNoise(wx * 0.09f + 101f, wz * 0.09f + 203f);

                    float grass = 0f, dirt = 0f, sand = 0f, rock = 0f, gravel = 0f;

                    // Coastal sand belt along shore & seabed
                    if (u > 0.79f || hMeters < WaterY + 2.1f + sandLineNoise)
                    {
                        float tSand = Mathf.Clamp01(Mathf.Max((u - 0.77f) / 0.09f, (WaterY + 2.4f + sandLineNoise - hMeters) / 1.5f));
                        sand = tSand;
                        if (steep > 28f)
                        {
                            rock = Mathf.Clamp01((steep - 28f) / 15f) * 0.75f;
                            sand *= (1f - rock);
                        }
                        grass = Mathf.Max(0f, 1f - sand - rock) * 0.7f;
                        gravel = Mathf.Max(0f, 1f - sand - rock - grass);
                    }
                    else if (steep > 23f)
                    {
                        // Steep ridge slopes -> exposed rock + gravel
                        rock = Mathf.Clamp01((steep - 23f) / 16f);
                        gravel = (1f - rock) * 0.65f;
                        grass = (1f - rock) * 0.35f;
                    }
                    else
                    {
                        // Natural lush coastal meadow blended with dirt trails near landmarks
                        float roadDirt = ComputeLandmarkTrailWeight(wx, wz);
                        dirt = Mathf.Clamp01(roadDirt * 0.85f + Mathf.Max(0f, patchNoise - 0.58f) * 0.9f);
                        gravel = Mathf.Clamp01((steep - 14f) / 14f) * 0.35f;
                        grass = Mathf.Max(0.15f, 1f - dirt - gravel);
                    }

                    float sum = grass + dirt + sand + rock + gravel;
                    if (sum < 0.001f) { grass = 1f; sum = 1f; }
                    splat[z, x, 0] = grass / sum;
                    splat[z, x, 1] = dirt / sum;
                    splat[z, x, 2] = sand / sum;
                    splat[z, x, 3] = rock / sum;
                    splat[z, x, 4] = gravel / sum;
                }
            }

            td.SetAlphamaps(0, 0, splat);
        }

        private static float ComputeLandmarkTrailWeight(float wx, float wz)
        {
            float weight = 0f;
            var p = new Vector2(wx, wz);
            foreach (var pad in LandmarkPads)
            {
                float d = Vector2.Distance(p, new Vector2(pad.X, pad.Z));
                if (d < pad.BlendRadius)
                    weight = Mathf.Max(weight, 1f - d / pad.BlendRadius);
            }
            return weight;
        }

        private static TerrainLayer CreateCoastalTerrainLayer(string layerName, Color c1, Color c2, float tileSize)
        {
            const int size = 256;
            var albedo = new Color[size * size];
            var normal = new Color[size * size];
            var hMap = new float[size, size];

            int seed = GenerationSeed;
            foreach (char ch in layerName) seed = unchecked(seed * 31 + ch);
            float ox = (seed & 511) * 0.07f;
            float oy = ((seed >> 9) & 511) * 0.09f;

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float nBroad = CoastalLandmarkBuilder.SeamlessNoise(u, v, 5f, ox, oy);
                    float nMed = CoastalLandmarkBuilder.SeamlessNoise(u, v, 13f, ox + 17f, oy + 23f);
                    float nFine = CoastalLandmarkBuilder.SeamlessNoise(u, v, 29f, ox + 41f, oy + 53f);
                    float t = nBroad * 0.50f + nMed * 0.35f + nFine * 0.15f;
                    hMap[y, x] = t;
                    var col = Color.Lerp(c1, c2, t) * (0.86f + t * 0.28f);
                    albedo[y * size + x] = new Color(col.r, col.g, col.b, 1f);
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
                    float dx = hMap[y, x1] - hMap[y, x0];
                    float dy = hMap[y1, x] - hMap[y0, x];
                    normal[y * size + x] = new Color(0.5f - dx * 1.4f, 0.5f - dy * 1.4f, 1f, 1f);
                }
            }

            string aPath = $"Assets/6Arena/Art/Terrain/Tex_{layerName}_Albedo.png";
            string nPath = $"Assets/6Arena/Art/Terrain/Tex_{layerName}_Normal.png";
            var aTex = WriteAndImportTerrainTexture(aPath, size, albedo, false);
            var nTex = WriteAndImportTerrainTexture(nPath, size, normal, true);

            string layerPath = $"Assets/6Arena/Art/Terrain/TerrainLayer_{layerName}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            bool create = layer == null;
            if (create) layer = new TerrainLayer();

            layer.diffuseTexture = aTex;
            layer.normalMapTexture = nTex;
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.tileOffset = Vector2.zero;
            layer.normalScale = 0.65f;

            if (create) AssetDatabase.CreateAsset(layer, layerPath);
            else EditorUtility.SetDirty(layer);
            return layer;
        }

        private static Texture2D WriteAndImportTerrainTexture(string path, int size, Color[] pixels, bool isNormal)
        {
            var generated = new Texture2D(size, size, TextureFormat.RGBA32, true);
            generated.SetPixels(pixels);
            generated.Apply();
            File.WriteAllBytes(path, generated.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(generated);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                if (isNormal) importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static GameObject CreateTerrainGameObject(TerrainData td, Transform parent)
        {
            var terrainGO = Terrain.CreateTerrainGameObject(td);
            terrainGO.name = "Battlefield_Terrain";
            terrainGO.transform.SetParent(parent, false);
            terrainGO.transform.position = Vector3.zero;

            var terrain = terrainGO.GetComponent<Terrain>();
            terrain.materialTemplate = GetBattlefieldTerrainMaterial();
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = true;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 1000f;
            terrain.detailObjectDistance = 110f;
            terrain.detailObjectDensity = 0.45f;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;

            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) terrainGO.layer = envLayer;
            terrainGO.isStatic = true;
            return terrainGO;
        }

        private static Material GetBattlefieldTerrainMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
                throw new InvalidOperationException("Universal Render Pipeline/Terrain/Lit shader was not found.");

            const string matPath = "Assets/6Arena/Art/Materials/Terrain/Mat_BattlefieldTerrain.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BattlefieldTerrain" };
            else mat.shader = shader;

            if (create) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        // ─────────────────────────────────────────────────────────────────
        // OCEAN WATER & CONTINUOUS SHORELINE PLAYABLE BOUNDARY
        // ─────────────────────────────────────────────────────────────────
        private static void CreateOceanAndWaterExclusion(Transform generatedRoot)
        {
            var waterRoot = new GameObject("OceanAndWater");
            waterRoot.transform.SetParent(generatedRoot, false);

            // Water surface mesh (1000x1000) with URP/Lit blue-green coastal water + procedural wave normals
            var oceanMat = GetOrCreateCoastalWaterMaterial();
            var oceanMesh = GetOrCreateOceanPlaneMesh();

            var surfaceGO = new GameObject("Ocean_Surface");
            surfaceGO.transform.SetParent(waterRoot.transform, false);
            surfaceGO.transform.position = new Vector3(IslandCenterX, WaterY, IslandCenterZ);
            surfaceGO.transform.localScale = new Vector3(1100f, 1f, 1100f);
            surfaceGO.AddComponent<MeshFilter>().sharedMesh = oceanMesh;
            var mr = surfaceGO.AddComponent<MeshRenderer>();
            mr.sharedMaterial = oceanMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            int waterLayer = LayerMask.NameToLayer("Water");
            if (waterLayer >= 0) surfaceGO.layer = waterLayer;

            // Deep seabed backdrop plane beneath outer ocean beyond the 220x220 terrain edge
            var deepMat = GetOrCreateDeepOceanBackdropMaterial();
            var deepGO = new GameObject("Ocean_DeepBackdrop");
            deepGO.transform.SetParent(waterRoot.transform, false);
            deepGO.transform.position = new Vector3(IslandCenterX, 0.35f, IslandCenterZ);
            deepGO.transform.localScale = new Vector3(1200f, 1f, 1200f);
            deepGO.AddComponent<MeshFilter>().sharedMesh = oceanMesh;
            var deepMr = deepGO.AddComponent<MeshRenderer>();
            deepMr.sharedMaterial = deepMat;
            deepMr.shadowCastingMode = ShadowCastingMode.Off;
            if (waterLayer >= 0) deepGO.layer = waterLayer;

            // NavMeshModifierVolume marking all heights <= WaterY + 0.35m as Not Walkable (Area 1)
            // This strictly prevents NavMesh from ever generating underwater or on the ocean!
            var navExcludeGO = new GameObject("NavMesh_WaterExclusionVolume");
            navExcludeGO.transform.SetParent(waterRoot.transform, false);
            navExcludeGO.transform.position = new Vector3(IslandCenterX, WaterY * 0.5f - 0.5f, IslandCenterZ);
            var modVol = navExcludeGO.AddComponent<NavMeshModifierVolume>();
            modVol.center = Vector3.zero;
            modVol.size = new Vector3(TerrainSize + 40f, WaterY + 1.6f, TerrainSize + 40f);
            modVol.area = 1; // 1 = Not Walkable in Unity NavMesh
        }

        private static Material GetOrCreateCoastalWaterMaterial()
        {
            const string matPath = "Assets/6Arena/Art/Materials/Environment/Mat_CoastalOcean.mat";
            const string normalPath = "Assets/6Arena/Art/Textures/Environment/Tex_WaterWaves_Normal.png";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP/Lit shader missing.");

            const int size = 256;
            var normals = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float w1 = CoastalLandmarkBuilder.SeamlessNoise(u, v, 8f, 3f, 7f);
                    float w2 = CoastalLandmarkBuilder.SeamlessNoise(u, v, 19f, 21f, 31f);
                    float h = w1 * 0.65f + w2 * 0.35f;
                    float w1x = CoastalLandmarkBuilder.SeamlessNoise((u + 0.01f) % 1f, v, 8f, 3f, 7f) * 0.65f
                              + CoastalLandmarkBuilder.SeamlessNoise((u + 0.01f) % 1f, v, 19f, 21f, 31f) * 0.35f;
                    float w1y = CoastalLandmarkBuilder.SeamlessNoise(u, (v + 0.01f) % 1f, 8f, 3f, 7f) * 0.65f
                              + CoastalLandmarkBuilder.SeamlessNoise(u, (v + 0.01f) % 1f, 19f, 21f, 31f) * 0.35f;
                    normals[y * size + x] = new Color(0.5f - (w1x - h) * 3.5f, 0.5f - (w1y - h) * 3.5f, 1f, 1f);
                }
            }
            var waveNormal = CoastalLandmarkBuilder.GetOrCreateTextureAsset(normalPath, size, normals, true);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_CoastalOcean" };
            else mat.shader = shader;

            // Configure URP Transparent blue-green ocean water
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            mat.SetColor("_BaseColor", new Color(0.08f, 0.44f, 0.53f, 0.80f));
            mat.SetFloat("_Metallic", 0.05f);
            mat.SetFloat("_Smoothness", 0.90f);
            mat.SetTexture("_BumpMap", waveNormal);
            mat.SetTextureScale("_BumpMap", new Vector2(36f, 36f));
            mat.SetFloat("_BumpScale", 0.38f);
            mat.EnableKeyword("_NORMALMAP");

            if (create) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateDeepOceanBackdropMaterial()
        {
            const string matPath = "Assets/6Arena/Art/Materials/Environment/Mat_DeepOceanBackdrop.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_DeepOceanBackdrop" };
            else mat.shader = shader;

            mat.SetColor("_BaseColor", new Color(0.03f, 0.19f, 0.28f, 1f));
            mat.SetFloat("_Smoothness", 0.35f);
            if (create) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh GetOrCreateOceanPlaneMesh()
        {
            const string path = "Assets/6Arena/Art/Environment/Structures/OceanSurfaceMesh.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;

            mesh = new Mesh { name = "OceanSurfaceMesh" };
            const int grid = 24;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int z = 0; z <= grid; z++)
            {
                for (int x = 0; x <= grid; x++)
                {
                    float u = x / (float)grid;
                    float v = z / (float)grid;
                    verts.Add(new Vector3(u - 0.5f, 0f, v - 0.5f));
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (int z = 0; z < grid; z++)
            {
                for (int x = 0; x < grid; x++)
                {
                    int a = z * (grid + 1) + x;
                    int b = a + 1;
                    int c = a + grid + 1;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static List<Vector3> CreateContinuousCoastlineBoundary(Terrain terrain, Transform generatedRoot)
        {
            var boundaryRoot = new GameObject("PlayableCoastlineBoundary");
            boundaryRoot.transform.SetParent(generatedRoot, false);

            int envLayer = LayerMask.NameToLayer("Environment");
            var postMat = CoastalLandmarkBuilder.GetMaterial("DarkTimber", new Color(0.32f, 0.23f, 0.15f), 0.10f, 0f, "Wood");
            var blockMesh = CoastalLandmarkBuilder.GetBeveledBlockMesh();

            // Sample exact dry-sand shoreline contour slightly inland from water edge (u = 0.96 -> ~WaterY + 0.35m)
            var contour = new List<Vector3>(BoundarySegments);
            for (int i = 0; i < BoundarySegments; i++)
            {
                float theta = i * Mathf.PI * 2f / BoundarySegments;
                float rShore = FindShorelineBoundaryRadius(terrain, theta);
                float wx = IslandCenterX + Mathf.Cos(theta) * rShore;
                float wz = IslandCenterZ + Mathf.Sin(theta) * rShore;
                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz));
                contour.Add(new Vector3(wx, wy, wz));
            }

            for (int i = 0; i < BoundarySegments; i++)
            {
                Vector3 a = contour[i];
                Vector3 b = contour[(i + 1) % BoundarySegments];
                Vector3 mid = (a + b) * 0.5f;
                Vector3 delta = b - a;
                float segLen = new Vector2(delta.x, delta.z).magnitude;
                Quaternion rot = Quaternion.LookRotation(new Vector3(delta.x, 0f, delta.z).normalized, Vector3.up);

                // Continuous overlapping BoxCollider barrier extending high above & deep below sand
                var seg = new GameObject($"BoundarySeg_{i:00}");
                seg.transform.SetParent(boundaryRoot.transform, false);
                seg.transform.position = new Vector3(mid.x, WaterY + 2.5f, mid.z);
                seg.transform.rotation = rot;
                if (envLayer >= 0) seg.layer = envLayer;

                var bc = seg.AddComponent<BoxCollider>();
                bc.size = new Vector3(1.6f, 12f, segLen + 1.1f); // 1.1m overlap seals every corner against CharacterController

                var navMod = seg.AddComponent<NavMeshModifier>();
                navMod.overrideArea = true;
                navMod.area = 1; // Not Walkable

                // Visual coastal timber boundary marker bollard every 3 segments so beach perimeter is clearly readable
                if (i % 3 == 0)
                {
                    var post = new GameObject($"CoastalPost_{i:00}");
                    post.transform.SetParent(boundaryRoot.transform, false);
                    post.transform.position = new Vector3(a.x, a.y + 0.55f, a.z);
                    post.transform.rotation = Quaternion.Euler(0f, i * 17f, ((i % 2 == 0) ? 2.5f : -2.5f));
                    post.transform.localScale = new Vector3(0.22f, 1.35f, 0.22f);
                    post.AddComponent<MeshFilter>().sharedMesh = blockMesh;
                    post.AddComponent<MeshRenderer>().sharedMaterial = postMat;
                    post.AddComponent<BoxCollider>();
                    if (envLayer >= 0) post.layer = envLayer;
                    post.isStatic = true;
                }
            }

            return contour;
        }

        private static float FindShorelineBoundaryRadius(Terrain terrain, float theta)
        {
            float coastR = GetOrganicCoastRadius(theta);
            float minR = coastR * 0.78f;
            float maxR = coastR * 1.02f;
            // March inward from ocean toward beach until ground rises at least 0.35m above water level
            for (int step = 0; step <= 48; step++)
            {
                float r = Mathf.Lerp(maxR, minR, step / 48f);
                float wx = IslandCenterX + Mathf.Cos(theta) * r;
                float wz = IslandCenterZ + Mathf.Sin(theta) * r;
                float h = terrain.SampleHeight(new Vector3(wx, 0f, wz));
                if (h >= WaterY + 0.35f)
                    return r - 0.6f; // Pull 0.6m inland so players never touch water even with capsule radius
            }
            return coastR * 0.90f;
        }

        // ─────────────────────────────────────────────────────────────────
        // LANDMARKS: 2 HOUSES, 2 SNIPER TOWERS, 2 CONTAINERS, FENCES, ROCKS
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceLandmarksAndCover(Terrain terrain, Transform generatedRoot)
        {
            var structRoot = new GameObject("Structures");
            structRoot.transform.SetParent(generatedRoot, false);

            // Exactly 2 distinct houses
            PlaceAtTerrain(structRoot.transform, terrain, CoastalLandmarkBuilder.BuildHouse1Outpost("House_NW_Outpost"),
                83f, 136f, 24f);
            PlaceAtTerrain(structRoot.transform, terrain, CoastalLandmarkBuilder.BuildHouse2RadioStation("House_SE_RadioStation"),
                137f, 84f, -152f);

            // Exactly 2 climbable sniper towers
            PlaceAtTerrain(structRoot.transform, terrain, CoastalLandmarkBuilder.BuildSniperTower1Timber("SniperTower_SW_Timber"),
                73f, 94f, 52f);
            PlaceAtTerrain(structRoot.transform, terrain, CoastalLandmarkBuilder.BuildSniperTower2Steel("SniperTower_NE_Steel"),
                147f, 126f, -128f);

            // Exactly 2 distinct shipping containers
            PlaceAtTerrain(structRoot.transform, terrain,
                CoastalLandmarkBuilder.BuildShippingContainer("ShippingContainer_Central_Olive", new Color(0.28f, 0.36f, 0.24f), true),
                102f, 117f, 22f);
            PlaceAtTerrain(structRoot.transform, terrain,
                CoastalLandmarkBuilder.BuildShippingContainer("ShippingContainer_East_RustBlue", new Color(0.24f, 0.36f, 0.45f), false),
                120f, 99f, -58f);

            // Fences (tactical weathered wooden fences of varied lengths & broken sections)
            var fenceRoot = new GameObject("Fences");
            fenceRoot.transform.SetParent(structRoot.transform, false);
            var fenceSpecs = new[]
            {
                (x: 94f,  z: 142f, yaw: 18f,   len: 6.2f, broken: true),
                (x: 72f,  z: 126f, yaw: 88f,   len: 5.4f, broken: false),
                (x: 126f, z: 75f,  yaw: -22f,  len: 6.4f, broken: true),
                (x: 148f, z: 95f,  yaw: 78f,   len: 4.8f, broken: false),
                (x: 92f,  z: 92f,  yaw: -42f,  len: 5.0f, broken: false),
                (x: 128f, z: 128f, yaw: 132f,  len: 5.2f, broken: true),
                (x: 110f, z: 144f, yaw: 6f,    len: 6.5f, broken: false),
                (x: 108f, z: 73f,  yaw: -10f,  len: 6.0f, broken: true),
                (x: 64f,  z: 110f, yaw: 84f,   len: 5.5f, broken: false),
                (x: 156f, z: 108f, yaw: -82f,  len: 5.2f, broken: false),
            };
            for (int i = 0; i < fenceSpecs.Length; i++)
            {
                var f = fenceSpecs[i];
                PlaceAtTerrain(fenceRoot.transform, terrain,
                    CoastalLandmarkBuilder.BuildWeatheredFence($"Fence_{i + 1:00}", f.len, f.broken),
                    f.x, f.z, f.yaw);
            }

            // Large Rock Formations (real player cover across central flanks, ridges & coast)
            var rockRoot = new GameObject("LargeRocks");
            rockRoot.transform.SetParent(structRoot.transform, false);
            var rockSpecs = new[]
            {
                // Central combat cover rocks
                (x: 110f, z: 107f, yaw: 15f,  variant: 0, scale: 1.25f),
                (x: 92f,  z: 109f, yaw: 68f,  variant: 1, scale: 1.35f),
                (x: 126f, z: 114f, yaw: 142f, variant: 2, scale: 1.30f),
                (x: 109f, z: 132f, yaw: -30f, variant: 3, scale: 1.40f),
                (x: 112f, z: 86f,  yaw: 105f, variant: 0, scale: 1.35f),
                // Outer elevated ridge & spawn flank cover rocks
                (x: 68f,  z: 144f, yaw: 34f,  variant: 2, scale: 1.65f),
                (x: 124f, z: 158f, yaw: 92f,  variant: 1, scale: 1.60f),
                (x: 162f, z: 124f, yaw: -55f, variant: 3, scale: 1.55f),
                (x: 150f, z: 66f,  yaw: 18f,  variant: 0, scale: 1.70f),
                (x: 84f,  z: 66f,  yaw: 124f, variant: 2, scale: 1.60f),
                (x: 52f,  z: 116f, yaw: -75f, variant: 1, scale: 1.65f),
                // Dramatic coastal rocks on the beach/headlands
                (x: 34f,  z: 88f,  yaw: 40f,  variant: 3, scale: 1.95f),
                (x: 178f, z: 146f, yaw: 112f, variant: 0, scale: 1.90f),
                (x: 142f, z: 36f,  yaw: -20f, variant: 2, scale: 1.85f),
            };
            for (int i = 0; i < rockSpecs.Length; i++)
            {
                var r = rockSpecs[i];
                PlaceAtTerrain(rockRoot.transform, terrain,
                    CoastalLandmarkBuilder.BuildLargeRockFormation($"LargeRock_{i + 1:00}", r.variant, r.scale),
                    r.x, r.z, r.yaw);
            }
        }

        private static void PlaceAtTerrain(Transform parent, Terrain terrain, GameObject go, float wx, float wz, float yawDeg)
        {
            float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz));
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(wx, wy, wz);
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
        }

        // ─────────────────────────────────────────────────────────────────
        // COASTAL VEGETATION (3 URP/LIT TREE PREFAB SPECIES + GRASS/BUSHES)
        // ─────────────────────────────────────────────────────────────────
        private static void PlantCoastalVegetation(Terrain terrain, TerrainData td, Transform generatedRoot)
        {
            var treeRoot = new GameObject("Trees");
            treeRoot.transform.SetParent(generatedRoot, false);

            var prefabs = new[]
            {
                CoastalLandmarkBuilder.GetOrCreateTreePrefab("Pine"),
                CoastalLandmarkBuilder.GetOrCreateTreePrefab("Oak"),
                CoastalLandmarkBuilder.GetOrCreateTreePrefab("Birch"),
            };

            // Also configure empty Terrain treePrototypes so Terrain doesn't emit Nature/Soft Occlusion advisories
            td.SetTreeInstances(Array.Empty<TreeInstance>(), true);
            td.treePrototypes = Array.Empty<TreePrototype>();

            var rng = new System.Random(GenerationSeed + 77);
            int placed = 0;
            int attempts = 0;

            while (placed < 54 && attempts < 1400)
            {
                attempts++;
                float theta = (float)(rng.NextDouble() * Mathf.PI * 2f);
                // Bias trees across outer ridge (u=0.45..0.80) + scattered tactical pockets around u=0.28..0.44
                float u = 0.28f + (float)rng.NextDouble() * 0.54f;
                float r = u * GetOrganicCoastRadius(theta);
                float wx = IslandCenterX + Mathf.Cos(theta) * r;
                float wz = IslandCenterZ + Mathf.Sin(theta) * r;

                float nx = wx / TerrainSize;
                float nz = wz / TerrainSize;
                if (nx < 0.05f || nx > 0.95f || nz < 0.05f || nz > 0.95f) continue;

                float h = terrain.SampleHeight(new Vector3(wx, 0f, wz));
                float slope = td.GetSteepness(nx, nz);
                if (h < WaterY + 2.1f || slope > 27f) continue;

                // Keep clear of buildings, towers, containers, and spawn positions
                if (IsNearLandmarkOrSpawn(wx, wz, 10.5f, 7.5f)) continue;

                int speciesIdx = rng.Next(prefabs.Length);
                var instance = PrefabUtility.InstantiatePrefab(prefabs[speciesIdx]) as GameObject;
                if (instance == null) continue;

                instance.name = $"CoastalTree_{prefabs[speciesIdx].name.Replace("CoastalTree_", "")}_{placed + 1:00}";
                instance.transform.SetParent(treeRoot.transform, false);
                instance.transform.position = new Vector3(wx, h - 0.12f, wz);
                instance.transform.rotation = Quaternion.Euler(
                    (float)(rng.NextDouble() * 4f - 2f),
                    (float)(rng.NextDouble() * 360f),
                    (float)(rng.NextDouble() * 4f - 2f));
                float s = 0.85f + (float)rng.NextDouble() * 0.45f;
                instance.transform.localScale = new Vector3(s, s * (0.95f + (float)rng.NextDouble() * 0.18f), s);
                placed++;
            }

            PlantCoastalGrassAndBushes(td);
        }

        private static bool IsNearLandmarkOrSpawn(float wx, float wz, float landmarkClearance, float spawnClearance)
        {
            var p = new Vector2(wx, wz);
            foreach (var pad in LandmarkPads)
            {
                if (Vector2.Distance(p, new Vector2(pad.X, pad.Z)) < pad.Radius + landmarkClearance * 0.5f)
                    return true;
            }

            foreach (var sp in SpawnSpecs)
            {
                float rad = sp.angleDeg * Mathf.Deg2Rad;
                float r = sp.normRadius * GetOrganicCoastRadius(rad);
                float sx = IslandCenterX + Mathf.Cos(rad) * r;
                float sz = IslandCenterZ + Mathf.Sin(rad) * r;
                if (Vector2.Distance(p, new Vector2(sx, sz)) < spawnClearance)
                    return true;
            }
            return false;
        }

        private static void PlantCoastalGrassAndBushes(TerrainData td)
        {
            var grassProto = CreateDetailPrototype("GrassClump", BuildGrassClumpMesh(),
                new Color(0.33f, 0.51f, 0.19f), new Color(0.47f, 0.43f, 0.20f), 0.55f, 1.15f, 0.45f, 0.95f);
            var bushProto = CreateDetailPrototype("LowBush", BuildLowBushMesh(),
                new Color(0.22f, 0.41f, 0.15f), new Color(0.35f, 0.39f, 0.18f), 1.0f, 1.9f, 0.65f, 1.25f);

            td.detailPrototypes = new[] { grassProto, bushProto };

            int w = td.detailWidth;
            int h = td.detailHeight;
            var grassMap = new int[h, w];
            var bushMap = new int[h, w];
            var rng = new System.Random(GenerationSeed + 99);

            for (int z = 0; z < h; z++)
            {
                float nz = (z + 0.5f) / h;
                float wz = nz * TerrainSize;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w;
                    float wx = nx * TerrainSize;
                    float heightMeters = td.GetInterpolatedHeight(nx, nz);
                    float slope = td.GetSteepness(nx, nz);
                    if (heightMeters < WaterY + 2.3f || slope > 25f) continue;

                    float r = Vector2.Distance(new Vector2(wx, wz), new Vector2(IslandCenterX, IslandCenterZ));
                    float u = r / Mathf.Max(1f, GetOrganicCoastRadius(Mathf.Atan2(wz - IslandCenterZ, wx - IslandCenterX)));
                    if (u > 0.77f) continue;

                    if (IsNearLandmarkOrSpawn(wx, wz, 2.0f, 3.2f)) continue;

                    double gChance = u > 0.45f ? 0.34 : 0.18;
                    if (rng.NextDouble() < gChance)
                        grassMap[z, x] = rng.Next(1, 3);
                    if (rng.NextDouble() < (u > 0.48f ? 0.045 : 0.015))
                        bushMap[z, x] = 1;
                }
            }

            td.SetDetailLayer(0, 0, 0, grassMap);
            td.SetDetailLayer(0, 0, 1, bushMap);
        }

        private static DetailPrototype CreateDetailPrototype(
            string name, Mesh mesh, Color healthy, Color dry,
            float minW, float maxW, float minH, float maxH)
        {
            string meshPath = $"Assets/6Arena/Art/Environment/Vegetation/{name}Mesh.asset";
            var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (savedMesh == null)
            {
                mesh.name = name + "Mesh";
                AssetDatabase.CreateAsset(mesh, meshPath);
                savedMesh = mesh;
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            var mat = CoastalLandmarkBuilder.GetMaterial(name, healthy, 0.05f, 0f, "Foliage");
            string prefabPath = $"Assets/6Arena/Art/Environment/Vegetation/{name}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                var go = new GameObject(name);
                go.AddComponent<MeshFilter>().sharedMesh = savedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                UnityEngine.Object.DestroyImmediate(go);
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            }

            return new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                minWidth = minW,
                maxWidth = maxW,
                minHeight = minH,
                maxHeight = maxH,
                noiseSpread = 0.12f,
                healthyColor = healthy,
                dryColor = dry,
                useInstancing = true,
            };
        }

        private static Mesh BuildGrassClumpMesh()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int b = 0; b < 5; b++)
            {
                float a = b * Mathf.PI / 5f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.09f;
                var side = new Vector3(-dir.z, 0f, dir.x);
                float h = 0.45f + (b % 3) * 0.10f;
                int s = verts.Count;
                verts.Add(-dir - side); uvs.Add(new Vector2(0, 0));
                verts.Add(-dir + side); uvs.Add(new Vector2(1, 0));
                verts.Add(dir + Vector3.up * h); uvs.Add(new Vector2(0.5f, 1));
                verts.Add(dir - Vector3.up * 0.02f); uvs.Add(new Vector2(0.5f, 0));
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3, s + 2, s + 1, s, s + 3, s + 2, s });
            }
            var m = new Mesh();
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildLowBushMesh()
        {
            var m = new Mesh { name = "LowBushMesh" };
            var block = CoastalLandmarkBuilder.GetBeveledBlockMesh();
            var parts = new List<CombineInstance>();
            var offsets = new[]
            {
                new Vector3(0f, 0.35f, 0f),
                new Vector3(0.32f, 0.25f, 0.14f),
                new Vector3(-0.30f, 0.28f, -0.18f),
                new Vector3(0.08f, 0.40f, -0.26f),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                parts.Add(new CombineInstance
                {
                    mesh = block,
                    transform = Matrix4x4.TRS(offsets[i], Quaternion.Euler(i * 15f, i * 47f, i * 11f), new Vector3(0.62f, 0.56f, 0.62f))
                });
            }
            m.CombineMeshes(parts.ToArray(), true, true);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // ─────────────────────────────────────────────────────────────────
        // NAVIGATION & SIX BALANCED SPAWN POSITIONS
        // ─────────────────────────────────────────────────────────────────
        private static void BakeCoastalNavMesh(Transform generatedRoot)
        {
            Physics.SyncTransforms();

            var navGO = generatedRoot.Find("Navigation")?.gameObject;
            if (navGO == null)
            {
                navGO = new GameObject("Navigation");
                navGO.transform.SetParent(generatedRoot, false);
            }

            var surface = navGO.GetComponent<NavMeshSurface>() ?? navGO.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(IslandCenterX, TerrainHeight * 0.5f, IslandCenterZ);
            surface.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;
            surface.BuildNavMesh();

            if (surface.navMeshData == null)
                throw new InvalidOperationException("NavMeshSurface failed to generate NavMesh data.");
        }

        private static void PlaceSixBalancedSpawns(Terrain terrain, Transform generatedRoot)
        {
            var spawnRoot = new GameObject("SpawnPoints");
            spawnRoot.transform.SetParent(generatedRoot, false);
            Physics.SyncTransforms();

            for (int i = 0; i < SpawnSpecs.Length; i++)
            {
                var spec = SpawnSpecs[i];
                float rad = spec.angleDeg * Mathf.Deg2Rad;
                float r = spec.normRadius * GetOrganicCoastRadius(rad);
                float baseX = IslandCenterX + Mathf.Cos(rad) * r;
                float baseZ = IslandCenterZ + Mathf.Sin(rad) * r;

                if (!TryFindClearSpawnPoint(terrain, baseX, baseZ, out Vector3 finalPos))
                    throw new InvalidOperationException($"Could not find unobstructed walkable spawn for {spec.label}.");

                var spawnGO = new GameObject(spec.label);
                spawnGO.transform.SetParent(spawnRoot.transform, false);
                spawnGO.transform.position = finalPos;
                Vector3 toCenter = new Vector3(IslandCenterX - finalPos.x, 0f, IslandCenterZ - finalPos.z).normalized;
                spawnGO.transform.rotation = Quaternion.LookRotation(toCenter, Vector3.up);
                spawnGO.tag = "SpawnPoint";
            }
        }

        private static bool TryFindClearSpawnPoint(Terrain terrain, float bx, float bz, out Vector3 position)
        {
            position = Vector3.zero;
            for (int ring = 0; ring <= 6; ring++)
            {
                int steps = ring == 0 ? 1 : 16;
                for (int s = 0; s < steps; s++)
                {
                    float ang = s * Mathf.PI * 2f / steps;
                    float wx = bx + Mathf.Cos(ang) * ring * 1.4f;
                    float wz = bz + Mathf.Sin(ang) * ring * 1.4f;
                    float nx = wx / TerrainSize;
                    float nz = wz / TerrainSize;
                    if (nx < 0.08f || nx > 0.92f || nz < 0.08f || nz > 0.92f) continue;

                    float h = terrain.SampleHeight(new Vector3(wx, 0f, wz));
                    if (h < WaterY + 1.8f) continue;
                    if (terrain.terrainData.GetSteepness(nx, nz) > 25f) continue;

                    Vector3 ground = new Vector3(wx, h, wz);
                    if (!NavMesh.SamplePosition(ground, out var hit, 1.5f, NavMesh.AllAreas)) continue;

                    var overlaps = Physics.OverlapCapsule(
                        hit.position + Vector3.up * 0.45f,
                        hit.position + Vector3.up * 1.65f,
                        0.55f, ~0, QueryTriggerInteraction.Ignore);

                    bool blocked = false;
                    foreach (var col in overlaps)
                    {
                        if (col.GetComponent<TerrainCollider>() == null)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (blocked) continue;

                    position = hit.position + Vector3.up * 0.05f;
                    return true;
                }
            }
            return false;
        }

        // ─────────────────────────────────────────────────────────────────
        // LIGHTING, ATMOSPHERE, VOLUME & GAME VIEW CAMERA
        // ─────────────────────────────────────────────────────────────────
        private static void SetupCoastalLightingAndSkybox(Transform generatedRoot)
        {
            var sunGO = new GameObject("Sun_Directional");
            sunGO.transform.SetParent(generatedRoot, false);
            sunGO.transform.rotation = Quaternion.Euler(42f, 212f, 0f);
            var sun = sunGO.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.45f;
            sun.color = new Color(1.00f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.78f;
            sun.shadowBias = 0.04f;

            // Balanced coastal ambient (avoids black shadows)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.74f, 0.90f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.62f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.30f, 0.25f);
            RenderSettings.ambientIntensity = 1.05f;

            // Subtle coastal horizon haze (map itself 0..180m stays crystal clear)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.70f, 0.80f, 0.88f);
            RenderSettings.fogStartDistance = 135f;
            RenderSettings.fogEndDistance = 460f;

            const string skyPath = "Assets/6Arena/Art/Materials/Environment/Mat_Skybox_Day.mat";
            var skyShader = Shader.Find("Skybox/Procedural");
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            bool create = skyMat == null;
            if (create) skyMat = new Material(skyShader) { name = "Mat_Skybox_Day" };
            else skyMat.shader = skyShader;

            skyMat.SetFloat("_SunSize", 0.035f);
            skyMat.SetFloat("_AtmosphereThickness", 0.82f);
            skyMat.SetFloat("_Exposure", 1.15f);
            skyMat.SetColor("_SkyTint", new Color(0.50f, 0.68f, 0.88f));
            skyMat.SetColor("_GroundColor", new Color(0.24f, 0.40f, 0.48f));
            if (create) AssetDatabase.CreateAsset(skyMat, skyPath);
            else EditorUtility.SetDirty(skyMat);

            RenderSettings.skybox = skyMat;
            RenderSettings.sun = sun;
        }

        private static void SetupVolumeProfile(Transform generatedRoot)
        {
            var volumeGO = new GameObject("GlobalVolume_Battlefield");
            volumeGO.transform.SetParent(generatedRoot, false);
            var volume = volumeGO.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0;

            const string profilePath = "Assets/6Arena/Settings/BattlefieldVolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "BattlefieldVolumeProfile";
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            profile.components.RemoveAll(c => c == null);
            volume.sharedProfile = profile;

            GetOrAddVolumeComponent<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            var ca = GetOrAddVolumeComponent<ColorAdjustments>(profile);
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(6f);
            ca.saturation.Override(10f);
            var bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.10f);
            GetOrAddVolumeComponent<Vignette>(profile).intensity.Override(0.03f);

            EditorUtility.SetDirty(profile);
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing)) return existing;
            existing = profile.Add<T>(true);
            if (!AssetDatabase.Contains(existing))
                AssetDatabase.AddObjectToAsset(existing, profile);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void EnsurePreviewCamera(Transform generatedRoot, Terrain terrain)
        {
            var camGO = new GameObject("BattlefieldPreviewCamera");
            camGO.transform.SetParent(generatedRoot, false);
            var cam = camGO.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.enabled = false;

            // Elevated 3/4 SW coastal vantage framing the beach, ocean perimeter, SW tower, central containers, both houses, NE tower & outer ridges
            Vector3 lookTarget = new Vector3(IslandCenterX, 10.5f, IslandCenterZ + 2f);
            Vector3 camPos = new Vector3(32f, 52f, 24f);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1500f;
            cam.allowHDR = true;
            cam.allowMSAA = true;

            var camData = camGO.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.renderShadows = true;
            camData.volumeLayerMask = ~0;
            camData.volumeTrigger = cam.transform;
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes)
                if (s.path == ScenePath) return;

            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static GameObject FindGeneratedRoot(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == GeneratedRootName) return root;
            return null;
        }

        // ─────────────────────────────────────────────────────────────────
        // VALIDATION + AUTOMATED TRAVERSAL, BOUNDARY & SCREENSHOT CHECKS
        // ─────────────────────────────────────────────────────────────────
        private static void ValidateAll(GameObject root, List<string> errors, StringBuilder report)
        {
            report.AppendLine("6Arena Coastal Battlefield Verification - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (root == null) { errors.Add("Generated root missing."); return; }

            var terrain = root.GetComponentInChildren<Terrain>();
            if (terrain == null || terrain.terrainData == null) { errors.Add("Terrain missing."); return; }
            var td = terrain.terrainData;
            report.AppendLine($"Terrain Size: {td.size} | HeightmapRes: {td.heightmapResolution} | Layers: {td.terrainLayers?.Length ?? 0}");

            if (Mathf.Abs(td.size.x - TerrainSize) > 1f || Mathf.Abs(td.size.z - TerrainSize) > 1f)
                errors.Add($"Unexpected terrain size: {td.size}");
            if (td.terrainLayers == null || td.terrainLayers.Length < 5)
                errors.Add("Expected 5 terrain layers (Grass, Dirt, Sand, Rock, Gravel).");

            var ocean = root.transform.Find("OceanAndWater/Ocean_Surface");
            if (ocean == null || ocean.GetComponent<Renderer>()?.sharedMaterial == null)
                errors.Add("Ocean surface or material missing.");

            var boundaryRoot = root.transform.Find("PlayableCoastlineBoundary");
            int boundaryColliders = 0;
            if (boundaryRoot != null)
            {
                foreach (var bc in boundaryRoot.GetComponentsInChildren<BoxCollider>())
                    if (bc.gameObject.name.StartsWith("BoundarySeg_")) boundaryColliders++;
            }
            if (boundaryColliders != BoundarySegments)
                errors.Add($"Expected {BoundarySegments} coastline boundary colliders, found {boundaryColliders}.");
            report.AppendLine($"Coastline Boundary Colliders: {boundaryColliders}");

            var structs = root.transform.Find("Structures");
            if (structs == null) { errors.Add("Structures missing."); return; }

            int houses = 0, towers = 0, containers = 0, fences = 0, rocks = 0;
            foreach (Transform t in structs)
            {
                if (t.name.StartsWith("House_")) houses++;
                else if (t.name.StartsWith("SniperTower_")) towers++;
                else if (t.name.StartsWith("ShippingContainer_")) containers++;
                else if (t.name == "Fences") fences = t.childCount;
                else if (t.name == "LargeRocks") rocks = t.childCount;
            }
            var treeRoot = root.transform.Find("Trees");
            int trees = treeRoot != null ? treeRoot.childCount : 0;

            report.AppendLine($"Landmarks: Houses={houses}, SniperTowers={towers}, ShippingContainers={containers}, Fences={fences}, LargeRocks={rocks}, Trees={trees}");
            if (houses != 2) errors.Add($"Expected exactly 2 houses, found {houses}.");
            if (towers != 2) errors.Add($"Expected exactly 2 sniper towers, found {towers}.");
            if (containers != 2) errors.Add($"Expected exactly 2 shipping containers, found {containers}.");
            if (fences < 6) errors.Add($"Expected multiple fence sections, found {fences}.");
            if (rocks < 8) errors.Add($"Expected multiple large rock formations, found {rocks}.");
            if (trees < 25) errors.Add($"Expected at least 25 trees, found {trees}.");

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) errors.Add("Disabled renderer: " + r.name);
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || !m.shader.name.Contains("Universal Render Pipeline"))
                        errors.Add($"Non-URP or missing material on {r.name}: {m?.shader?.name}");
                }
            }

            // Spawn checks
            var spawnRoot = root.transform.Find("SpawnPoints");
            int spawns = spawnRoot != null ? spawnRoot.childCount : 0;
            report.AppendLine($"Spawn Points: {spawns}");
            if (spawns != 6) errors.Add($"Expected 6 spawn points, found {spawns}.");

            if (spawnRoot != null)
            {
                var posList = new List<Vector3>();
                foreach (Transform sp in spawnRoot)
                {
                    posList.Add(sp.position);
                    float terrainY = terrain.SampleHeight(sp.position);
                    if (terrainY <= WaterY + 1.0f)
                        errors.Add($"Spawn {sp.name} is too close to / in water (y={terrainY:F2}).");
                    if (!NavMesh.SamplePosition(sp.position, out _, 1.5f, NavMesh.AllAreas))
                        errors.Add($"Spawn {sp.name} is not on NavMesh.");
                    report.AppendLine($"  - {sp.name}: pos={sp.position:F1} (groundY={terrainY:F1})");
                }
                for (int i = 0; i < posList.Count; i++)
                for (int j = i + 1; j < posList.Count; j++)
                {
                    float dist = Vector3.Distance(posList[i], posList[j]);
                    if (dist < 35f) errors.Add($"Spawns {i} and {j} are too close ({dist:F1}m).");
                }
            }

            // NavMesh coverage check (ensure inside island and NOT over ocean!)
            var tri = NavMesh.CalculateTriangulation();
            int waterLeaks = 0;
            foreach (var v in tri.vertices)
            {
                float r = Vector2.Distance(new Vector2(v.x, v.z), new Vector2(IslandCenterX, IslandCenterZ));
                float coastR = GetOrganicCoastRadius(Mathf.Atan2(v.z - IslandCenterZ, v.x - IslandCenterX));
                if (v.y < WaterY + 0.1f || r > coastR)
                    waterLeaks++;
            }
            report.AppendLine($"NavMesh Vertices: {tri.vertices.Length} | Triangles: {tri.indices.Length / 3} | Ocean/Water Leaks: {waterLeaks}");
            if (tri.vertices.Length == 0) errors.Add("NavMesh has 0 vertices.");
            if (waterLeaks > 0) errors.Add($"NavMesh leaked into water/outside coast ({waterLeaks} vertices).");

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0)
                    errors.Add("Missing script on " + t.name);
            }
        }

        private static void RunTraversalAndBoundaryTests(
            Terrain terrain, GameObject root, List<Vector3> boundaryContour, List<string> errors, StringBuilder report)
        {
            Physics.SyncTransforms();

            // 1. 360-degree radial spherecast from 3.5m inland of shoreline toward ocean -> must hit PlayableCoastlineBoundary
            int unblockedRays = 0;
            int hitBoundaryCount = 0;
            for (int deg = 0; deg < 360; deg += 2)
            {
                float rad = deg * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                float rShore = FindShorelineBoundaryRadius(terrain, rad);
                float rStart = Mathf.Max(10f, rShore - 3.2f);
                float sx = IslandCenterX + dir.x * rStart;
                float sz = IslandCenterZ + dir.z * rStart;
                float sy = Mathf.Max(WaterY + 1.4f, terrain.SampleHeight(new Vector3(sx, 0f, sz)) + 0.9f);
                Vector3 start = new Vector3(sx, sy, sz);

                if (Physics.SphereCast(start, 0.25f, dir, out RaycastHit hit, 8.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.gameObject.name.StartsWith("BoundarySeg_"))
                        hitBoundaryCount++;
                }
                else
                {
                    unblockedRays++;
                }
            }
            report.AppendLine($"360-deg Coastline Boundary Sweep: HitBoundary={hitBoundaryCount}/180, Leaks={unblockedRays}");
            if (unblockedRays > 0)
                errors.Add($"Coastline boundary leaked on {unblockedRays} radial rays.");

            // 2. Tower walkability check: verify UpperDeck & StairFlights exist and slope <= 45 deg
            var structs = root.transform.Find("Structures");
            foreach (var towerName in new[] { "SniperTower_SW_Timber", "SniperTower_NE_Steel" })
            {
                var tower = structs.Find(towerName);
                var deck = tower?.Find("UpperDeck");
                var f1 = tower?.Find("StairFlight_1/RampCollider");
                var f2 = tower?.Find("StairFlight_2/RampCollider");
                if (deck == null || f1 == null || f2 == null)
                {
                    errors.Add($"Tower {towerName} is missing walkable ramp/deck.");
                    continue;
                }
                float slope1 = Vector3.Angle(f1.up, Vector3.up);
                float slope2 = Vector3.Angle(f2.up, Vector3.up);
                report.AppendLine($"Tower {towerName}: UpperDeckY={deck.position.y:F2}, Flight1Slope={slope1:F1}deg, Flight2Slope={slope2:F1}deg");
                if (slope1 > 45f || slope2 > 45f)
                    errors.Add($"Tower {towerName} stair slope exceeds 45 deg ({slope1:F1}, {slope2:F1}).");
            }

            // 3. House doorway clearance & interior floor check (TacticalSoldier capsule radius=0.3m, height=1.8m)
            foreach (var houseName in new[] { "House_NW_Outpost", "House_SE_RadioStation" })
            {
                var house = structs.Find(houseName);
                if (house == null) { errors.Add($"House {houseName} missing."); continue; }
                Vector3 center = house.position + Vector3.up * 0.45f;
                bool interiorClear = !Physics.CheckCapsule(center + Vector3.up * 0.35f, center + Vector3.up * 1.45f, 0.32f, ~0, QueryTriggerInteraction.Ignore);
                report.AppendLine($"House {houseName}: InteriorCapsuleClear={interiorClear}");
                if (!interiorClear)
                    errors.Add($"House {houseName} interior center is obstructed.");
            }
        }

        private static void CaptureAllScreenshots(GameObject root)
        {
            Directory.CreateDirectory(ScreenshotDir);

            // 1. Main Game View Preview Camera
            var previewCam = root.GetComponentInChildren<Camera>();
            if (previewCam != null)
                RenderCameraToPng(previewCam, Path.Combine(ScreenshotDir, "01_GameView_Overview.png"), 1280, 720);

            // Helper offscreen camera for diagnostic views
            var camGO = new GameObject("TempDiagnosticCam");
            var diagCam = camGO.AddComponent<Camera>();
            diagCam.fieldOfView = 50f;
            diagCam.nearClipPlane = 0.3f;
            diagCam.farClipPlane = 1500f;
            diagCam.clearFlags = CameraClearFlags.Skybox;
            diagCam.allowHDR = true;
            var uac = camGO.AddComponent<UniversalAdditionalCameraData>();
            uac.renderShadows = true;
            uac.renderPostProcessing = true;

            try
            {
                // 2. Top-Down Island Map view (verify coastline, beach, ocean ring, landmark distribution)
                diagCam.transform.position = new Vector3(IslandCenterX, 195f, IslandCenterZ);
                diagCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                RenderCameraToPng(diagCam, Path.Combine(ScreenshotDir, "02_TopDown_IslandMap.png"), 1280, 720);

                // 3. Central Combat Close-up (containers, houses, towers, trees, fences, rocks)
                diagCam.transform.position = new Vector3(114f, 20f, 70f);
                diagCam.transform.LookAt(new Vector3(106f, 10f, 118f));
                RenderCameraToPng(diagCam, Path.Combine(ScreenshotDir, "03_CentralCombat_Close.png"), 1280, 720);

                // 4. Beach, Water & SW Tower Close-up
                diagCam.transform.position = new Vector3(36f, 16f, 70f);
                diagCam.transform.LookAt(new Vector3(76f, 10f, 96f));
                RenderCameraToPng(diagCam, Path.Combine(ScreenshotDir, "04_Coastline_Beach_Tower.png"), 1280, 720);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGO);
            }
        }

        private static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
        {
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(filePath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
