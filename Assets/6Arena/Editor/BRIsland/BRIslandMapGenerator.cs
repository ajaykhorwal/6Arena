using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SixArena.Core;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SixArena.Editor.BRIsland
{
    /// <summary>
    /// Complete procedural generator and validator for the dedicated 6ARENA Battle Royale Island scene:
    /// Assets/6Arena/Scenes/BRIsland/BRIsland.unity (~220m x 220m tropical island for max 12 players).
    /// Completely non-destructive: never modifies Battlefield.unity or existing TDM/BR assets.
    /// </summary>
    public static class BRIslandMapGenerator
    {
        public const string ScenePath = "Assets/6Arena/Scenes/BRIsland/BRIsland.unity";
        public const string TerrainDataPath = BRIslandMaterialsAndMeshes.TerrainDir + "/BRIslandTerrainData.asset";
        public const string GeneratedRootName = "BRIsland_World";

        public const float TerrainSize = 250f;
        public const float TerrainMaxHeight = 36f;
        public const float WaterY = 4.0f;
        public const float IslandCenterX = 125f;
        public const float IslandCenterZ = 125f;
        public const int HeightmapRes = 513;
        public const int AlphamapRes = 512;
        public const int DetailRes = 512;
        public const int BoundarySegments = 116;

        private struct PadSpec
        {
            public Vector2 Center;
            public float Radius;
            public float TargetHeight;
            public float BlendWidth;
            public PadSpec(float x, float z, float r, float h, float b)
            { Center = new Vector2(x, z); Radius = r; TargetHeight = h; BlendWidth = b; }
        }

        private struct Footprint
        {
            public Vector2 Center;
            public float Radius;
            public Footprint(float x, float z, float r) { Center = new Vector2(x, z); Radius = r; }
        }

        // Exact POI coordinates matching layout:
        // Military Base = NW, Old Village = NE, Radar Hills = SW/Central-Left, Harbor = SE
        private static readonly Vector2 HangarPos = new(82f, 168f);
        private static readonly Vector2 BarracksPos = new(100f, 174f);
        private static readonly Vector2 WatchtowerPos = new(74f, 150f);
        private static readonly Vector2 MilPropsPos = new(90f, 158f);

        private static readonly Vector2 HouseAPos = new(162f, 174f);
        private static readonly Vector2 HouseBPos = new(176f, 160f);
        private static readonly Vector2 HouseCPos = new(168f, 144f);
        private static readonly Vector2 HouseDPos = new(152f, 160f);

        private static readonly Vector2 RadarPos = new(86f, 94f);

        private static readonly Vector2 WarehousePos = new(160f, 88f);
        private static readonly Vector2 DockPos = new(185.5f, 66.0f); // Meets SE bay shoreline and extends over water
        private static readonly Vector2 ContainerTealPos = new(150f, 76f);
        private static readonly Vector2 ContainerRustPos = new(171f, 94f);
        private static readonly Vector2 BoatPos = new(195.5f, 67.0f);

        private static readonly Vector2 CentralHutPos = new(126f, 127f);
        private static readonly Vector2 CentralContainer1Pos = new(110f, 140f);
        private static readonly Vector2 CentralContainer2Pos = new(142f, 113f);
        private static readonly Vector2 CentralRock1Pos = new(112f, 112f);
        private static readonly Vector2 CentralRock2Pos = new(140f, 139f);
        private static readonly Vector2 CentralRock3Pos = new(123f, 100f);

        [MenuItem("6Arena/Maps/Build 6ARENA BR Island", priority = 20)]
        public static void BuildBRIslandMenu() => BuildBRIsland(interactive: true);

        public static void BuildFromCli() => BuildBRIsland(interactive: false);

        [MenuItem("6Arena/Maps/Validate BR Island", priority = 21)]
        public static void ValidateBRIslandMenu()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var root = FindRoot(scene);
            var terrain = root != null ? root.GetComponentInChildren<Terrain>() : null;
            var errors = new List<string>();
            var report = new StringBuilder();
            ValidateScene(root, terrain, DockPos, errors, report);
            Debug.Log(report.ToString());
            if (errors.Count > 0)
                Debug.LogError("BRIsland Validation FAILED:\n- " + string.Join("\n- ", errors));
            else
                Debug.Log("BRIsland Validation PASSED (0 errors).");
        }

        public static void BuildBRIsland(bool interactive)
        {
            BRIslandMaterialsAndMeshes.ClearCaches();
            BRIslandMaterialsAndMeshes.EnsureDirectories();
            BRIslandLocationPrefabs.EnsureAllLocationPrefabs();

            // Create/reset dedicated BRIsland scene cleanly without touching Battlefield.unity
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject(GeneratedRootName);
            int envLayer = LayerMask.NameToLayer(GameConstants.LayerEnvironment);
            if (envLayer >= 0) root.layer = envLayer;

            // 1. Build Road splines + Location flattening pads
            var roadLoop = BuildMainRoadLoop();
            var dirtPaths = BuildSecondaryDirtPaths();
            var pads = BuildLocationPads();

            // 2. Build & sculpt 220x220 TerrainData
            Terrain terrain = CreateTerrain(root.transform, roadLoop, dirtPaths, pads);

            // 3. Place 4 POIs + Central Arena objects + Realistic Fences/Railings
            var footprints = new List<Footprint>();
            PlaceFourLocations(root.transform, terrain, footprints);
            PlaceCentralArenaObjects(root.transform, terrain, footprints);
            PlaceIslandFencing(root.transform, terrain, roadLoop, dirtPaths, footprints);

            // 4. Ocean water, shallow seabed, continuous shoreline perimeter + dock seal + water NavMesh exclusion
            CreateOceanAndSeabed(root.transform);
            CreateCoastlineBoundaryAndWaterExclusion(root.transform, terrain);

            // 5. Balanced tropical trees, bushes, terrain grass details & coastal rocks
            PlaceVegetationAndCoastalRocks(root.transform, terrain, roadLoop, dirtPaths, footprints);

            // 6. Bake NavMesh strictly inside walkable island surface
            BakeIslandNavMesh(root, terrain);

            // 7. Place 12 distributed multiplayer BR SpawnPoints (validated against NavMesh & obstacles)
            var spawns = PlaceTwelveSpawnPoints(root.transform, terrain, footprints);

            // 8. URP Lighting, Skybox, Global VolumeProfile & Overview Preview Camera
            SetupLightingAndSkybox(root.transform);
            SetupVolumeProfile(root.transform);
            EnsurePreviewCamera(root.transform);

            // Save scene & add to EditorBuildSettings cleanly
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();

            // Run verification + screenshots (if GPU available)
            var errors = new List<string>();
            var report = new StringBuilder();
            ValidateScene(root, terrain, DockPos, errors, report);
            CaptureVerificationScreenshots();
            WriteValidationArtifact(report.ToString(), errors);

            if (errors.Count > 0)
            {
                Debug.LogError("BRIsland build completed with validation errors:\n- " + string.Join("\n- ", errors));
                if (interactive)
                    EditorUtility.DisplayDialog("BR Island Validation Issues", string.Join("\n", errors), "OK");
            }
            else
            {
                Debug.Log($"6ARENA BR Island successfully built and verified: {ScenePath} ({spawns.Count} spawns).");
                if (interactive)
                    EditorUtility.DisplayDialog("6ARENA BR Island Built", $"Saved {ScenePath}\nValidation PASSED with 0 errors ({spawns.Count} spawns).", "OK");
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // COASTLINE PROFILE & TERRAIN SCULPTING
        // ─────────────────────────────────────────────────────────────────
        public static float GetIslandCoastRadius(float angleRad)
        {
            // Expanded ~250m island: organic radius around ~94-110m with mild Harbor cove indent in SE (-44 deg)
            float baseR = 101.5f
                        + 4.8f * Mathf.Sin(angleRad * 2f + 0.55f)
                        + 3.8f * Mathf.Cos(angleRad * 3f - 0.70f)
                        + 2.4f * Mathf.Sin(angleRad * 5f + 0.25f);

            // Slight natural harbor bay indentation around Dock azimuth (~ -44 deg)
            float deltaBay = Mathf.DeltaAngle(angleRad * Mathf.Rad2Deg, -44f) * Mathf.Deg2Rad;
            float bayIndent = 8.5f * Mathf.Exp(-(deltaBay * deltaBay) / 0.11f);
            return Mathf.Clamp(baseR - bayIndent, 90f, 110f);
        }

        private static List<Vector2> BuildMainRoadLoop()
        {
            // Control points clockwise connecting all 4 inland locations + outer loop
            Vector2[] ctrl =
            {
                new(90f, 152f),  // Military Base courtyard edge (NW)
                new(126f, 168f), // North ridge curve
                new(160f, 160f), // Old Village central lane (NE)
                new(174f, 125f), // East coastal road
                new(164f, 92f),  // Harbor yard approach (SE)
                new(125f, 78f),  // South meadow road
                new(94f, 88f),   // Radar Hills base road (SW)
                new(74f, 124f),  // West ridge road back toward Military Base
            };
            return SampleClosedCatmullRom(ctrl, 22);
        }

        private static List<List<Vector2>> BuildSecondaryDirtPaths()
        {
            var paths = new List<List<Vector2>>();
            // Central cross-island connector passing alongside central wooden hut
            paths.Add(SampleOpenPolyline(new[] { new Vector2(94f, 96f), new Vector2(119f, 120f), new Vector2(134f, 134f), new Vector2(154f, 154f) }, 26));
            // Spur from Harbor road to Dock entrance
            paths.Add(SampleOpenPolyline(new[] { new Vector2(164f, 92f), new Vector2(172f, 79f), new Vector2(180.5f, 71.0f) }, 14));
            // Spur up gentle Radar Hill pad
            paths.Add(SampleOpenPolyline(new[] { new Vector2(94f, 88f), new Vector2(86f, 94f) }, 10));
            // Spurs inside Old Village houses
            paths.Add(SampleOpenPolyline(new[] { new Vector2(160f, 160f), new Vector2(162f, 170f) }, 8));
            paths.Add(SampleOpenPolyline(new[] { new Vector2(160f, 160f), new Vector2(172f, 160f) }, 8));
            paths.Add(SampleOpenPolyline(new[] { new Vector2(160f, 160f), new Vector2(167f, 147f) }, 8));
            return paths;
        }

        private static List<PadSpec> BuildLocationPads()
        {
            // Gentle elevation continuity for inland POIs, central arena cover, and Harbor bay dock
            return new List<PadSpec>
            {
                // Military Base (NW) ~9.2m plateau
                new(HangarPos.x, HangarPos.y, 12.5f, 9.2f, 9.5f),
                new(BarracksPos.x, BarracksPos.y, 8.0f, 9.2f, 8.5f),
                new(WatchtowerPos.x, WatchtowerPos.y, 4.5f, 9.5f, 6.5f),
                new(MilPropsPos.x, MilPropsPos.y, 9.5f, 9.1f, 8.5f),

                // Old Village (NE) ~8.4m - 9.0m gentle terrace
                new(HouseAPos.x, HouseAPos.y, 6.8f, 8.8f, 7.5f),
                new(HouseBPos.x, HouseBPos.y, 7.2f, 8.6f, 7.5f),
                new(HouseCPos.x, HouseCPos.y, 6.8f, 8.4f, 7.5f),
                new(HouseDPos.x, HouseDPos.y, 6.5f, 8.8f, 7.0f),

                // Radar Hills (SW / central-left) gentle grassy hill ~12.4m (NO central mountain)
                new(RadarPos.x, RadarPos.y, 7.6f, 12.4f, 11.5f),

                // Harbor (SE) pulled inland stepping down to Harbor dock at shoreline
                new(WarehousePos.x, WarehousePos.y, 11.5f, 6.8f, 9.0f),
                new(ContainerTealPos.x, ContainerTealPos.y, 5.2f, 6.5f, 6.5f),
                new(ContainerRustPos.x, ContainerRustPos.y, 5.2f, 6.8f, 6.5f),
                new(180.5f, 71.0f, 4.6f, 5.05f, 6.8f), // Harbor dock shore abutment

                // Central Island cover pads (smooth flat spots in grassy central meadow)
                new(CentralHutPos.x, CentralHutPos.y, 5.8f, 8.3f, 6.5f),
                new(CentralContainer1Pos.x, CentralContainer1Pos.y, 4.6f, 8.2f, 5.5f),
                new(CentralContainer2Pos.x, CentralContainer2Pos.y, 4.6f, 8.1f, 5.5f),
            };
        }

        private static Terrain CreateTerrain(Transform parent, List<Vector2> roadLoop, List<List<Vector2>> dirtPaths, List<PadSpec> pads)
        {
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            bool create = td == null;
            if (create) td = new TerrainData();

            td.heightmapResolution = HeightmapRes;
            td.size = new Vector3(TerrainSize, TerrainMaxHeight, TerrainSize);
            td.alphamapResolution = AlphamapRes;
            td.SetDetailResolution(DetailRes, 16);

            // 5 Clean URP TerrainLayers: 0=LushGrass, 1=Sand, 2=DirtPath, 3=AsphaltRoad, 4=CoastalStone
            td.terrainLayers = new[]
            {
                BRIslandMaterialsAndMeshes.CreateTerrainLayer("Grass", new Vector2(8f, 8f), new Color(0.24f, 0.45f, 0.19f), 0.065f, 16f, 0f, 0.12f, 0.65f),
                BRIslandMaterialsAndMeshes.CreateTerrainLayer("Sand", new Vector2(7f, 7f), new Color(0.83f, 0.75f, 0.56f), 0.050f, 20f, 0f, 0.10f, 0.55f),
                BRIslandMaterialsAndMeshes.CreateTerrainLayer("Dirt", new Vector2(6f, 6f), new Color(0.45f, 0.36f, 0.25f), 0.065f, 18f, 0f, 0.10f, 0.70f),
                BRIslandMaterialsAndMeshes.CreateTerrainLayer("Road", new Vector2(5f, 5f), new Color(0.27f, 0.28f, 0.29f), 0.045f, 24f, 0.05f, 0.22f, 0.75f),
                BRIslandMaterialsAndMeshes.CreateTerrainLayer("Gravel", new Vector2(6f, 6f), new Color(0.44f, 0.44f, 0.42f), 0.075f, 20f, 0.02f, 0.18f, 0.85f),
            };

            // ── HEIGHTMAP ────────────────────────────────────────────────
            var heights = new float[HeightmapRes, HeightmapRes];
            for (int hz = 0; hz < HeightmapRes; hz++)
            for (int hx = 0; hx < HeightmapRes; hx++)
            {
                float wx = (hx / (float)(HeightmapRes - 1)) * TerrainSize;
                float wz = (hz / (float)(HeightmapRes - 1)) * TerrainSize;

                float dx = wx - IslandCenterX;
                float dz = wz - IslandCenterZ;
                float r = Mathf.Sqrt(dx * dx + dz * dz);
                float ang = Mathf.Atan2(dz, dx);
                float coastR = GetIslandCoastRadius(ang);
                float u = r / coastR;

                float h;
                if (u >= 1.12f)
                {
                    h = 1.2f; // Deep ocean seabed
                }
                else if (u >= 0.88f)
                {
                    // Gentle tropical beach slope down across shoreline WaterY = 4.0f
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.12f, 0.88f, u));
                    h = Mathf.Lerp(1.2f, 5.25f, t);
                }
                else
                {
                    // Gentle rolling tropical grassland (6.2m .. 13.0m, ZERO steep central mountain!)
                    float inlandT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 0.50f, u));
                    float baseIsland = Mathf.Lerp(5.25f, 8.3f, inlandT);
                    float roll1 = (Mathf.PerlinNoise(wx * 0.020f + 1.4f, wz * 0.020f + 2.8f) - 0.5f) * 3.0f;
                    float roll2 = (Mathf.PerlinNoise(wx * 0.048f + 5.1f, wz * 0.048f + 0.9f) - 0.5f) * 1.1f;

                    // Gentle grassy elevation swell centered at Radar Hills (SW)
                    float dRadar = Vector2.Distance(new Vector2(wx, wz), RadarPos);
                    float radarSwell = 4.2f * Mathf.Exp(-(dRadar * dRadar) / (2f * 26f * 26f));

                    // Mild grassy knoll near north ridge between MilBase & Village
                    float dNorthKnoll = Vector2.Distance(new Vector2(wx, wz), new Vector2(126f, 178f));
                    float northSwell = 1.6f * Mathf.Exp(-(dNorthKnoll * dNorthKnoll) / (2f * 22f * 22f));

                    // Low gentle coastal harbor dip in SE so Harbor meets water naturally around Y ~5.2m
                    float dHarbor = Vector2.Distance(new Vector2(wx, wz), new Vector2(174f, 78f));
                    float harborDip = 2.6f * Mathf.Exp(-(dHarbor * dHarbor) / (2f * 26f * 26f));

                    h = baseIsland + (roll1 + roll2) * Mathf.Lerp(0.35f, 1f, inlandT) + radarSwell + northSwell - harborDip;
                    h = Mathf.Clamp(h, 5.0f, 14.5f);
                }

                // Smoothly blend building pads without harsh ledges
                Vector2 p2 = new(wx, wz);
                foreach (var pad in pads)
                {
                    float dist = Vector2.Distance(p2, pad.Center);
                    if (dist <= pad.Radius)
                    {
                        h = pad.TargetHeight;
                    }
                    else if (dist < pad.Radius + pad.BlendWidth)
                    {
                        float blend = Mathf.SmoothStep(1f, 0f, (dist - pad.Radius) / pad.BlendWidth);
                        h = Mathf.Lerp(h, pad.TargetHeight, blend);
                    }
                }

                heights[hz, hx] = Mathf.Clamp01(h / TerrainMaxHeight);
            }
            td.SetHeights(0, 0, heights);

            // Gentle smoothing pass restricted along road centerline so vehicles/players run smoothly
            SmoothAlongPolyline(td, heights, roadLoop, 3.8f);
            td.SetHeights(0, 0, heights);

            // ── ALPHAMAP SPLAT PAINTING ──────────────────────────────────
            var alpha = new float[AlphamapRes, AlphamapRes, 5];
            for (int az = 0; az < AlphamapRes; az++)
            for (int ax = 0; ax < AlphamapRes; ax++)
            {
                float wx = (ax / (float)(AlphamapRes - 1)) * TerrainSize;
                float wz = (az / (float)(AlphamapRes - 1)) * TerrainSize;
                Vector2 p = new(wx, wz);

                float h = td.GetInterpolatedHeight(ax / (float)(AlphamapRes - 1), az / (float)(AlphamapRes - 1));
                float slope = td.GetSteepness(ax / (float)(AlphamapRes - 1), az / (float)(AlphamapRes - 1));
                float u = Vector2.Distance(p, new Vector2(IslandCenterX, IslandCenterZ)) / GetIslandCoastRadius(Mathf.Atan2(wz - IslandCenterZ, wx - IslandCenterX));

                float wGrass = 1f, wSand = 0f, wDirt = 0f, wRoad = 0f, wGravel = 0f;

                // Coastal sand transition
                float sandMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6.2f, 4.7f, h));
                if (u > 0.85f) sandMask = Mathf.Max(sandMask, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 0.94f, u)));
                wSand = sandMask;
                wGrass = 1f - sandMask;

                // Natural dirt patches + steeper subtle transition
                float patchNoise = Mathf.PerlinNoise(wx * 0.08f + 4.2f, wz * 0.08f + 7.1f);
                if (patchNoise > 0.72f && h > 5.8f)
                    wDirt = Mathf.Max(wDirt, (patchNoise - 0.72f) * 1.4f);

                // Location gravel / concrete aprons around POIs
                if (Vector2.Distance(p, MilPropsPos) < 13f || Vector2.Distance(p, HangarPos) < 13f)
                    wGravel = Mathf.Max(wGravel, 0.80f);
                if (Vector2.Distance(p, WarehousePos) < 13.5f || Vector2.Distance(p, new Vector2(162f, 82f)) < 12f)
                    wGravel = Mathf.Max(wGravel, 0.75f);
                if (Vector2.Distance(p, RadarPos) < 8.2f)
                    wGravel = Mathf.Max(wGravel, 0.85f);

                // Dirt paths
                foreach (var dp in dirtPaths)
                {
                    float dPath = DistanceToPolyline(p, dp, closed: false);
                    float edge = Mathf.PerlinNoise(wx * 0.35f, wz * 0.35f) * 0.55f;
                    if (dPath < 1.9f + edge)
                        wDirt = Mathf.Max(wDirt, Mathf.SmoothStep(1f, 0f, Mathf.Max(0f, dPath - 1.1f) / (0.8f + edge)));
                }

                // Paved curved island road loop (width ~4.4m with clean dirt shoulder feathering)
                float dRoad = DistanceToPolyline(p, roadLoop, closed: true);
                if (dRoad < 3.6f)
                {
                    float shoulder = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((dRoad - 2.1f) / 1.5f));
                    float roadCore = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((dRoad - 1.75f) / 0.85f));
                    wRoad = Mathf.Max(wRoad, roadCore);
                    wDirt = Mathf.Max(wDirt, shoulder * (1f - roadCore) * 0.75f);
                }

                if (slope > 22f && h > WaterY + 0.5f)
                    wGravel = Mathf.Max(wGravel, Mathf.Clamp01((slope - 22f) / 14f) * 0.45f);

                float sum = wGrass + wSand + wDirt + wRoad + wGravel + 0.0001f;
                alpha[az, ax, 0] = wGrass / sum;
                alpha[az, ax, 1] = wSand / sum;
                alpha[az, ax, 2] = wDirt / sum;
                alpha[az, ax, 3] = wRoad / sum;
                alpha[az, ax, 4] = wGravel / sum;
            }
            td.SetAlphamaps(0, 0, alpha);

            // ── LIGHTWEIGHT GPU-INSTANCED GRASS DETAIL BLADES ───────────
            SetupTerrainGrassDetails(td, alpha);

            if (create) AssetDatabase.CreateAsset(td, TerrainDataPath);
            else EditorUtility.SetDirty(td);

            var terrainGO = new GameObject("BRIsland_Terrain");
            terrainGO.transform.SetParent(parent, false);
            terrainGO.isStatic = true;
            int envLayer = LayerMask.NameToLayer(GameConstants.LayerEnvironment);
            if (envLayer >= 0) terrainGO.layer = envLayer;

            var terrain = terrainGO.AddComponent<Terrain>();
            terrain.terrainData = td;
            terrain.materialTemplate = BRIslandMaterialsAndMeshes.GetTerrainMaterial();
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = true;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 1000f;
            terrain.detailObjectDistance = 100f;
            terrain.detailObjectDensity = 0.45f;
            terrain.treeDistance = 200f;
            terrain.shadowCastingMode = ShadowCastingMode.TwoSided;

            td.SetTreeInstances(Array.Empty<TreeInstance>(), true);
            td.treePrototypes = Array.Empty<TreePrototype>();

            var tc = terrainGO.AddComponent<TerrainCollider>();
            tc.terrainData = td;

            return terrain;
        }

        private static void SetupTerrainGrassDetails(TerrainData td, float[,,] alpha)
        {
            var grassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/6Arena/Art/Environment/Vegetation/GrassClump.prefab");
            var bushPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/6Arena/Art/Environment/Vegetation/LowBush.prefab");
            if (grassPrefab == null && bushPrefab == null)
            {
                td.detailPrototypes = Array.Empty<DetailPrototype>();
                return;
            }

            var protos = new List<DetailPrototype>();
            int grassProtoIdx = -1;
            int bushProtoIdx = -1;

            if (grassPrefab != null)
            {
                grassProtoIdx = protos.Count;
                protos.Add(new DetailPrototype
                {
                    prototype = grassPrefab,
                    usePrototypeMesh = true,
                    renderMode = DetailRenderMode.VertexLit,
                    healthyColor = new Color(0.32f, 0.52f, 0.19f),
                    dryColor = new Color(0.46f, 0.44f, 0.21f),
                    minWidth = 0.55f,
                    maxWidth = 1.15f,
                    minHeight = 0.45f,
                    maxHeight = 0.92f,
                    noiseSpread = 0.15f,
                    useInstancing = true
                });
            }
            if (bushPrefab != null)
            {
                bushProtoIdx = protos.Count;
                protos.Add(new DetailPrototype
                {
                    prototype = bushPrefab,
                    usePrototypeMesh = true,
                    renderMode = DetailRenderMode.VertexLit,
                    healthyColor = new Color(0.22f, 0.42f, 0.16f),
                    dryColor = new Color(0.36f, 0.40f, 0.19f),
                    minWidth = 0.95f,
                    maxWidth = 1.65f,
                    minHeight = 0.60f,
                    maxHeight = 1.10f,
                    noiseSpread = 0.12f,
                    useInstancing = true
                });
            }

            td.detailPrototypes = protos.ToArray();

            var grassMap = new int[DetailRes, DetailRes];
            var bushMap = new int[DetailRes, DetailRes];
            for (int dz = 0; dz < DetailRes; dz++)
            for (int dx = 0; dx < DetailRes; dx++)
            {
                float wx = (dx / (float)(DetailRes - 1)) * TerrainSize;
                float wz = (dz / (float)(DetailRes - 1)) * TerrainSize;
                int ax = Mathf.Clamp(Mathf.RoundToInt((dx / (float)DetailRes) * (AlphamapRes - 1)), 0, AlphamapRes - 1);
                int az = Mathf.Clamp(Mathf.RoundToInt((dz / (float)DetailRes) * (AlphamapRes - 1)), 0, AlphamapRes - 1);
                float grassWeight = alpha[az, ax, 0];
                if (grassWeight < 0.78f) continue;

                float patch = Mathf.PerlinNoise(wx * 0.14f + 3f, wz * 0.14f + 8f);
                if (grassProtoIdx >= 0 && patch > 0.54f)
                    grassMap[dz, dx] = Mathf.Clamp(Mathf.RoundToInt((patch - 0.52f) * 5f), 1, 2);
                if (bushProtoIdx >= 0 && patch > 0.78f && ((dx * 17 + dz * 31) % 19 == 0))
                    bushMap[dz, dx] = 1;
            }
            if (grassProtoIdx >= 0) td.SetDetailLayer(0, 0, grassProtoIdx, grassMap);
            if (bushProtoIdx >= 0) td.SetDetailLayer(0, 0, bushProtoIdx, bushMap);
        }

        private static void SmoothAlongPolyline(TerrainData td, float[,] heights, List<Vector2> poly, float halfWidth)
        {
            var copy = (float[,])heights.Clone();
            for (int hz = 2; hz < HeightmapRes - 2; hz++)
            for (int hx = 2; hx < HeightmapRes - 2; hx++)
            {
                float wx = (hx / (float)(HeightmapRes - 1)) * TerrainSize;
                float wz = (hz / (float)(HeightmapRes - 1)) * TerrainSize;
                float d = DistanceToPolyline(new Vector2(wx, wz), poly, true);
                if (d > halfWidth) continue;

                float avg = 0f;
                for (int oz = -2; oz <= 2; oz++)
                for (int ox = -2; ox <= 2; ox++)
                    avg += copy[hz + oz, hx + ox];
                avg /= 25f;

                float w = Mathf.SmoothStep(1f, 0f, d / halfWidth) * 0.75f;
                heights[hz, hx] = Mathf.Lerp(copy[hz, hx], avg, w);
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // PLACEMENT OF 4 MAIN LOCATIONS
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceFourLocations(Transform root, Terrain terrain, List<Footprint> footprints)
        {
            var locRoot = new GameObject("Locations");
            locRoot.transform.SetParent(root, false);

            // A. MILITARY BASE — NORTHWEST
            var milGroup = new GameObject("Location_MilitaryBase_NW");
            milGroup.transform.SetParent(locRoot.transform, false);
            PlacePrefab(milGroup.transform, "BR_MilHangar", HangarPos, 146f, terrain, -0.02f, footprints, 12.5f);
            PlacePrefab(milGroup.transform, "BR_MilBarracks", BarracksPos, 184f, terrain, -0.02f, footprints, 7.8f);
            PlacePrefab(milGroup.transform, "BR_MilWatchtower", WatchtowerPos, 128f, terrain, -0.02f, footprints, 4.4f);
            PlacePrefab(milGroup.transform, "BR_MilParkingProps", MilPropsPos, 146f, terrain, -0.02f, footprints, 9.2f);

            // B. OLD VILLAGE — NORTHEAST (4 distinct newly built houses)
            var vilGroup = new GameObject("Location_OldVillage_NE");
            vilGroup.transform.SetParent(locRoot.transform, false);
            PlacePrefab(vilGroup.transform, "BR_VillageHouse_A_Cottage", HouseAPos, 200f, terrain, -0.02f, footprints, 6.8f);
            PlacePrefab(vilGroup.transform, "BR_VillageHouse_B_CourtyardL", HouseBPos, 255f, terrain, -0.02f, footprints, 7.2f);
            PlacePrefab(vilGroup.transform, "BR_VillageHouse_C_TwoStory", HouseCPos, 185f, terrain, -0.02f, footprints, 6.8f);
            PlacePrefab(vilGroup.transform, "BR_VillageHouse_D_StoneShop", HouseDPos, 140f, terrain, -0.02f, footprints, 6.4f);

            // C. RADAR HILLS — SOUTHWEST / CENTRAL-LEFT
            var radGroup = new GameObject("Location_RadarHills_SW");
            radGroup.transform.SetParent(locRoot.transform, false);
            PlacePrefab(radGroup.transform, "BR_RadarInstallation", RadarPos, 35f, terrain, -0.02f, footprints, 7.8f);

            // D. HARBOR — SOUTHEAST
            var harGroup = new GameObject("Location_Harbor_SE");
            harGroup.transform.SetParent(locRoot.transform, false);
            PlacePrefab(harGroup.transform, "BR_HarborWarehouse", WarehousePos, 134f, terrain, -0.02f, footprints, 11.2f);
            PlacePrefab(harGroup.transform, "BR_HarborContainer_Teal", ContainerTealPos, 46f, terrain, -0.02f, footprints, 4.6f);
            PlacePrefab(harGroup.transform, "BR_HarborContainer_Rust", ContainerRustPos, 136f, terrain, -0.02f, footprints, 4.6f);

            // Harbor Dock positioned at coastal edge extending out over Harbor cove water (Y = WaterY + 1.05 = 5.05m)
            var dockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_HarborDock.prefab");
            var dockGo = PrefabUtility.InstantiatePrefab(dockPrefab) as GameObject;
            dockGo.transform.SetParent(harGroup.transform, false);
            dockGo.transform.position = new Vector3(DockPos.x, WaterY + 1.02f, DockPos.y);
            dockGo.transform.rotation = Quaternion.Euler(0f, 136f, 0f);
            footprints.Add(new Footprint(DockPos.x, DockPos.y, 9.0f));

            // Small coastal harbor boat floating alongside dock
            var boatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_HarborBoat.prefab");
            var boatGo = PrefabUtility.InstantiatePrefab(boatPrefab) as GameObject;
            boatGo.transform.SetParent(harGroup.transform, false);
            boatGo.transform.position = new Vector3(BoatPos.x, WaterY - 0.14f, BoatPos.y);
            boatGo.transform.rotation = Quaternion.Euler(0f, 44f, 0f);
            footprints.Add(new Footprint(BoatPos.x, BoatPos.y, 4.5f));
        }

        private static void PlaceCentralArenaObjects(Transform root, Terrain terrain, List<Footprint> footprints)
        {
            var centralRoot = new GameObject("CentralArena");
            centralRoot.transform.SetParent(root, false);

            // 1. Accessible Wooden Hut (center landmark, two entries, interior cover, windows & roof)
            PlacePrefab(centralRoot.transform, "BR_CentralWoodenHut", CentralHutPos, 26f, terrain, -0.02f, footprints, 6.2f);

            // 2. Two tactical Shipping Containers on opposite central flanks (spread well apart for gunfight flow)
            PlacePrefab(centralRoot.transform, "BR_HarborContainer_Teal", CentralContainer1Pos, 126f, terrain, -0.02f, footprints, 4.8f);
            PlacePrefab(centralRoot.transform, "BR_HarborContainer_Rust", CentralContainer2Pos, 34f, terrain, -0.02f, footprints, 4.8f);

            // 3. Three Large Natural Rock Cover Outcrops spaced across center
            PlacePrefab(centralRoot.transform, "BR_CentralRock_0", CentralRock1Pos, 18f, terrain, -0.18f, footprints, 4.6f);
            PlacePrefab(centralRoot.transform, "BR_CentralRock_1", CentralRock2Pos, 112f, terrain, -0.18f, footprints, 4.6f);
            PlacePrefab(centralRoot.transform, "BR_CentralRock_2", CentralRock3Pos, 215f, terrain, -0.18f, footprints, 4.6f);
        }

        // ─────────────────────────────────────────────────────────────────
        // REALISTIC PERIMETER FENCING, GATES & SAFETY RAILINGS
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceIslandFencing(
            Transform root, Terrain terrain, List<Vector2> roadLoop, List<List<Vector2>> dirtPaths, List<Footprint> footprints)
        {
            var fenceRoot = new GameObject("FencesAndRailings");
            fenceRoot.transform.SetParent(root, false);

            var milFence = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_Fence_MilSecurity.prefab");
            var milGate = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_Fence_MilGate.prefab");
            var woodFence = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_Fence_WoodPostRail.prefab");
            var woodGap = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_Fence_WoodShortGap.prefab");
            var safetyRail = AssetDatabase.LoadAssetAtPath<GameObject>($"{BRIslandMaterialsAndMeshes.PrefabDir}/BR_Fence_MetalSafetyRail.prefab");

            // 1. MILITARY BASE (NW): Secure metal compound perimeter + 3 accessible gates
            var milGroup = new GameObject("Fences_MilitaryBase");
            milGroup.transform.SetParent(fenceRoot.transform, false);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(65f, 174f), new(78f, 186f), 4.75f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(78f, 186f), new(108f, 186f), 4.75f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(108f, 186f), new(113f, 176f), 4.75f, roadLoop, dirtPaths, checkRoads: true);
            PlaceGate(milGroup.transform, terrain, milGate, new(112.5f, 168f), 102f, footprints, 3.2f);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(111f, 160f), new(102f, 152f), 4.75f, roadLoop, dirtPaths, checkRoads: true);
            PlaceGate(milGroup.transform, terrain, milGate, new(94f, 147.5f), 152f, footprints, 3.2f);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(86f, 144f), new(74f, 142f), 4.75f, roadLoop, dirtPaths, checkRoads: true);
            PlaceGate(milGroup.transform, terrain, milGate, new(67f, 150f), 58f, footprints, 3.2f);
            PlaceFenceRun(milGroup.transform, terrain, milFence, new(64.5f, 158f), new(65f, 174f), 4.75f, roadLoop, dirtPaths, checkRoads: true);

            // 2. OLD VILLAGE (NE): Short decorative wooden yard fences around selected houses (village stays open)
            var vilGroup = new GameObject("Fences_OldVillage");
            vilGroup.transform.SetParent(fenceRoot.transform, false);
            PlaceFenceRun(vilGroup.transform, terrain, woodFence, new(156f, 183f), new(166f, 183f), 4.35f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(vilGroup.transform, terrain, woodGap, new(168.5f, 181.5f), new(170f, 173f), 4.35f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(vilGroup.transform, terrain, woodFence, new(183.5f, 154f), new(184f, 165f), 4.35f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(vilGroup.transform, terrain, woodGap, new(143.5f, 161f), new(145f, 167f), 4.35f, roadLoop, dirtPaths, checkRoads: true);

            // 3. RADAR HILLS (SW): Metal safety railings along elevated outer rims (keeps stairs & path open)
            var radGroup = new GameObject("Railings_RadarHills");
            radGroup.transform.SetParent(fenceRoot.transform, false);
            PlaceFenceRun(radGroup.transform, terrain, safetyRail, new(74.5f, 97f), new(75.5f, 86f), 3.95f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(radGroup.transform, terrain, safetyRail, new(76.5f, 85f), new(83.5f, 79.5f), 3.95f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(radGroup.transform, terrain, safetyRail, new(76f, 102f), new(83.5f, 107.5f), 3.95f, roadLoop, dirtPaths, checkRoads: true);

            // 4. HARBOR (SE): Metal safety railings along warehouse-side boundary & dock seawall apron (keeps dock/boat open)
            var harGroup = new GameObject("Railings_Harbor");
            harGroup.transform.SetParent(fenceRoot.transform, false);
            PlaceFenceRun(harGroup.transform, terrain, safetyRail, new(164f, 100f), new(173.5f, 92f), 3.95f, roadLoop, dirtPaths, checkRoads: true);
            PlaceFenceRun(harGroup.transform, terrain, safetyRail, new(183.5f, 74f), new(188.5f, 78f), 3.95f, roadLoop, dirtPaths, checkRoads: false);
            PlaceFenceRun(harGroup.transform, terrain, safetyRail, new(173.5f, 64f), new(177.5f, 68f), 3.95f, roadLoop, dirtPaths, checkRoads: false);

            // 5. CENTRAL AREA: Short wooden tactical cover fence sections (no movement obstruction)
            var cenGroup = new GameObject("Fences_CentralArea");
            cenGroup.transform.SetParent(fenceRoot.transform, false);
            PlaceFenceRun(cenGroup.transform, terrain, woodFence, new(118.5f, 129f), new(119.5f, 134f), 4.35f, roadLoop, dirtPaths, checkRoads: false);
            PlaceFenceRun(cenGroup.transform, terrain, woodGap, new(132.5f, 122f), new(134.5f, 127f), 4.35f, roadLoop, dirtPaths, checkRoads: false);
            PlaceFenceRun(cenGroup.transform, terrain, woodFence, new(133f, 141f), new(138f, 144f), 4.35f, roadLoop, dirtPaths, checkRoads: false);
        }

        private static void PlaceFenceRun(
            Transform parent, Terrain terrain, GameObject prefab, Vector2 startXZ, Vector2 endXZ, float panelLength,
            List<Vector2> roadLoop, List<List<Vector2>> dirtPaths, bool checkRoads)
        {
            if (prefab == null) return;
            float dist = Vector2.Distance(startXZ, endXZ);
            int count = Mathf.Max(1, Mathf.RoundToInt(dist / panelLength));
            for (int i = 0; i < count; i++)
            {
                float t0 = i / (float)count;
                float t1 = (i + 1) / (float)count;
                Vector2 a = Vector2.Lerp(startXZ, endXZ, t0);
                Vector2 b = Vector2.Lerp(startXZ, endXZ, t1);
                Vector2 mid = (a + b) * 0.5f;

                if (checkRoads)
                {
                    if (DistanceToPolyline(mid, roadLoop, true) < 2.85f) continue;
                    bool onPath = false;
                    foreach (var dp in dirtPaths)
                        if (DistanceToPolyline(mid, dp, false) < 1.85f) { onPath = true; break; }
                    if (onPath) continue;
                }

                float ha = terrain.SampleHeight(new Vector3(a.x, 0f, a.y));
                float hb = terrain.SampleHeight(new Vector3(b.x, 0f, b.y));
                float hMid = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
                Vector3 a3 = new(a.x, ha, a.y);
                Vector3 b3 = new(b.x, hb, b.y);
                Vector3 span3 = (b3 - a3).normalized;
                Vector3 fwd = Vector3.Cross(span3, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                Vector3 up = Vector3.Cross(fwd, span3).normalized;

                var inst = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                inst.transform.SetParent(parent, false);
                inst.transform.position = new Vector3(mid.x, hMid - 0.05f, mid.y);
                inst.transform.rotation = Quaternion.LookRotation(fwd, up);
            }
        }

        private static void PlaceGate(
            Transform parent, Terrain terrain, GameObject gatePrefab, Vector2 posXZ, float yawDeg, List<Footprint> footprints, float clearRadius)
        {
            if (gatePrefab == null) return;
            var gate = PrefabUtility.InstantiatePrefab(gatePrefab) as GameObject;
            gate.transform.SetParent(parent, false);
            float h = terrain.SampleHeight(new Vector3(posXZ.x, 0f, posXZ.y));
            gate.transform.position = new Vector3(posXZ.x, h - 0.04f, posXZ.y);
            gate.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            footprints.Add(new Footprint(posXZ.x, posXZ.y, clearRadius));
        }

        private static GameObject PlacePrefab(
            Transform parent, string prefabName, Vector2 xz, float yawDeg, Terrain terrain, float yOffset,
            List<Footprint> footprints, float radius)
        {
            string path = $"{BRIslandMaterialsAndMeshes.PrefabDir}/{prefabName}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"Missing prefab: {path}");
                return null;
            }
            var go = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            go.transform.SetParent(parent, false);
            float y = terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + yOffset;
            go.transform.position = new Vector3(xz.x, y, xz.y);
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            footprints.Add(new Footprint(xz.x, xz.y, radius));
            return go;
        }

        // ─────────────────────────────────────────────────────────────────
        // OCEAN, CONTINUOUS SHORELINE BOUNDARY & WATER NAVMESH EXCLUSION
        // ─────────────────────────────────────────────────────────────────
        private static void CreateOceanAndSeabed(Transform root)
        {
            var group = new GameObject("OceanAndWater");
            group.transform.SetParent(root, false);
            int waterLayer = LayerMask.NameToLayer("Water");

            var ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ocean.name = "Ocean_Surface";
            ocean.transform.SetParent(group.transform, false);
            ocean.transform.position = new Vector3(IslandCenterX, WaterY, IslandCenterZ);
            ocean.transform.localScale = new Vector3(80f, 1f, 80f);
            UnityEngine.Object.DestroyImmediate(ocean.GetComponent<Collider>());
            ocean.GetComponent<MeshRenderer>().sharedMaterial = BRIslandMaterialsAndMeshes.GetMaterial("OceanWater");
            if (waterLayer >= 0) ocean.layer = waterLayer;

            var seabed = GameObject.CreatePrimitive(PrimitiveType.Plane);
            seabed.name = "Ocean_Seabed";
            seabed.transform.SetParent(group.transform, false);
            seabed.transform.position = new Vector3(IslandCenterX, 1.15f, IslandCenterZ);
            seabed.transform.localScale = new Vector3(80f, 1f, 80f);
            UnityEngine.Object.DestroyImmediate(seabed.GetComponent<Collider>());
            seabed.GetComponent<MeshRenderer>().sharedMaterial = BRIslandMaterialsAndMeshes.GetMaterial("Seabed");
        }

        private static void CreateCoastlineBoundaryAndWaterExclusion(Transform root, Terrain terrain)
        {
            // NavMesh water exclusion volume (outer perimeter slabs covering ocean on 4 sides + shore water)
            var waterExclusionRoot = new GameObject("NavMeshWaterExclusion");
            waterExclusionRoot.transform.SetParent(root, false);
            AddWaterExclusionSlab(waterExclusionRoot.transform, "WaterExcl_W", new Vector3(11f, WaterY, IslandCenterZ), new Vector3(24f, 12f, TerrainSize));
            AddWaterExclusionSlab(waterExclusionRoot.transform, "WaterExcl_E", new Vector3(TerrainSize - 11f, WaterY, IslandCenterZ), new Vector3(24f, 12f, TerrainSize));
            AddWaterExclusionSlab(waterExclusionRoot.transform, "WaterExcl_S", new Vector3(IslandCenterX, WaterY, 11f), new Vector3(TerrainSize, 12f, 24f));
            AddWaterExclusionSlab(waterExclusionRoot.transform, "WaterExcl_N", new Vector3(IslandCenterX, WaterY, TerrainSize - 11f), new Vector3(TerrainSize, 12f, 24f));

            // Continuous 108-segment overlapping BoxCollider wall along dry beach edge (with clean dock portal!)
            var boundaryRoot = new GameObject("PlayableCoastlineBoundary");
            boundaryRoot.transform.SetParent(root, false);
            int envLayer = LayerMask.NameToLayer(GameConstants.LayerEnvironment);

            var pts = new List<Vector3>(BoundarySegments);
            for (int i = 0; i < BoundarySegments; i++)
            {
                float rad = (i / (float)BoundarySegments) * Mathf.PI * 2f;
                float rShore = FindShorelineRadius(terrain, rad) - 0.65f;
                float x = IslandCenterX + Mathf.Cos(rad) * rShore;
                float z = IslandCenterZ + Mathf.Sin(rad) * rShore;
                float y = Mathf.Max(WaterY + 0.5f, terrain.SampleHeight(new Vector3(x, 0f, z)));
                pts.Add(new Vector3(x, y, z));
            }

            // Portal center where Harbor Dock walks from Harbor terrace out onto dock deck
            Vector2 dockMouthCenter = DockPos - new Vector2(Mathf.Sin(136f * Mathf.Deg2Rad), Mathf.Cos(136f * Mathf.Deg2Rad)) * 5.0f;

            for (int i = 0; i < BoundarySegments; i++)
            {
                Vector3 a = pts[i];
                Vector3 b = pts[(i + 1) % BoundarySegments];
                Vector3 mid = (a + b) * 0.5f;

                // Keep dock boardwalk entry unobstructed; DockWaterGuard colliders seal all 3 dock edges!
                if (Vector2.Distance(new Vector2(mid.x, mid.z), dockMouthCenter) < 2.95f)
                    continue;

                Vector3 span = b - a;
                float len = new Vector2(span.x, span.z).magnitude;
                var seg = new GameObject("BoundarySeg_" + i);
                seg.transform.SetParent(boundaryRoot.transform, false);
                seg.transform.position = new Vector3(mid.x, WaterY + 4.5f, mid.z);
                seg.transform.rotation = Quaternion.LookRotation(new Vector3(span.x, 0f, span.z).normalized, Vector3.up);
                seg.isStatic = true;
                if (envLayer >= 0) seg.layer = envLayer;

                var bc = seg.AddComponent<BoxCollider>();
                bc.size = new Vector3(0.9f, 14f, len + 1.35f);
            }
        }

        private static void AddWaterExclusionSlab(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var mod = go.AddComponent<NavMeshModifierVolume>();
            mod.size = size;
            mod.center = Vector3.zero;
            mod.area = 1; // Not Walkable
        }

        private static float FindShorelineRadius(Terrain terrain, float rad)
        {
            float coastGuess = GetIslandCoastRadius(rad);
            float dx = Mathf.Cos(rad);
            float dz = Mathf.Sin(rad);
            for (float r = coastGuess + 6f; r >= 55f; r -= 0.45f)
            {
                float h = terrain.SampleHeight(new Vector3(IslandCenterX + dx * r, 0f, IslandCenterZ + dz * r));
                if (h >= WaterY + 0.48f) return r;
            }
            return coastGuess - 4f;
        }

        // ─────────────────────────────────────────────────────────────────
        // VEGETATION & COASTAL ROCKS
        // ─────────────────────────────────────────────────────────────────
        private static void PlaceVegetationAndCoastalRocks(
            Transform root, Terrain terrain, List<Vector2> roadLoop, List<List<Vector2>> dirtPaths, List<Footprint> footprints)
        {
            var treeRoot = new GameObject("Trees");
            treeRoot.transform.SetParent(root, false);

            // Reuse exact existing Battlefield tree prefabs (Pine, Oak, Birch)
            GameObject pinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/6Arena/Prefabs/Environment/CoastalTree_Pine.prefab")
                ?? SixArena.Editor.CoastalLandmarkBuilder.GetOrCreateTreePrefab("Pine");
            GameObject oakPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/6Arena/Prefabs/Environment/CoastalTree_Oak.prefab")
                ?? SixArena.Editor.CoastalLandmarkBuilder.GetOrCreateTreePrefab("Oak");
            GameObject birchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/6Arena/Prefabs/Environment/CoastalTree_Birch.prefab")
                ?? SixArena.Editor.CoastalLandmarkBuilder.GetOrCreateTreePrefab("Birch");

            GameObject[] bfTrees = { pinePrefab, oakPrefab, birchPrefab };
            var rockMat = BRIslandMaterialsAndMeshes.GetMaterial("CoastalRock");

            var rng = new System.Random(6042026);
            int treesPlaced = 0;
            var placedTreePositions = new List<Vector2>();

            // 1. Place Battlefield Pine/Oak/Birch trees naturally across open slopes, clear of roads, doors, POIs & spawns
            int attempts = 0;
            while (treesPlaced < 52 && attempts < 1800)
            {
                attempts++;
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rMax = GetIslandCoastRadius(ang) * 0.87f;
                float rMin = 10f;
                float r = Mathf.Lerp(rMin, rMax, Mathf.Sqrt((float)rng.NextDouble()));
                Vector2 p = new(IslandCenterX + Mathf.Cos(ang) * r, IslandCenterZ + Mathf.Sin(ang) * r);

                float h = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                float slope = terrain.terrainData.GetSteepness(p.x / TerrainSize, p.y / TerrainSize);
                if (h < WaterY + 1.55f || slope > 21f) continue;
                if (IsNearRoadOrFootprint(p, roadLoop, dirtPaths, footprints, 4.2f, 3.6f)) continue;

                bool tooClose = false;
                foreach (var tp in placedTreePositions)
                    if (Vector2.Distance(tp, p) < 8.0f) { tooClose = true; break; }
                if (tooClose) continue;

                var prefab = bfTrees[rng.Next(bfTrees.Length)];
                var tree = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (tree == null) continue;

                tree.name = $"{prefab.name}_{treesPlaced + 1:00}";
                tree.transform.SetParent(treeRoot.transform, false);
                tree.transform.position = new Vector3(p.x, h - 0.12f, p.y);
                tree.transform.rotation = Quaternion.Euler(
                    (float)(rng.NextDouble() * 4.0 - 2.0),
                    (float)(rng.NextDouble() * 360.0),
                    (float)(rng.NextDouble() * 4.0 - 2.0));
                float s = Mathf.Lerp(0.85f, 1.24f, (float)rng.NextDouble());
                tree.transform.localScale = new Vector3(s, s * Mathf.Lerp(0.95f, 1.12f, (float)rng.NextDouble()), s);

                placedTreePositions.Add(p);
                treesPlaced++;
            }

            // 2. Place small coastal rock accents strictly along beaches/headlands
            var natureRoot = new GameObject("CoastalRocks");
            natureRoot.transform.SetParent(root, false);
            var rocksGroup = natureRoot;
            int rockIdx = 0;
            for (int i = 0; i < 16; i++)
            {
                float ang = (i / 16f) * Mathf.PI * 2f + 0.18f;
                // Keep clear of Harbor dock water zone
                if (Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, -44f)) < 16f) continue;

                float rShore = FindShorelineRadius(terrain, ang) + 0.8f;
                Vector2 rp = new(IslandCenterX + Mathf.Cos(ang) * rShore, IslandCenterZ + Mathf.Sin(ang) * rShore);
                float ry = terrain.SampleHeight(new Vector3(rp.x, 0f, rp.y)) - 0.25f;

                var rock = new GameObject("CoastalRock_" + rockIdx++);
                rock.transform.SetParent(rocksGroup.transform, false);
                rock.transform.position = new Vector3(rp.x, ry, rp.y);
                rock.transform.rotation = Quaternion.Euler((float)(rng.NextDouble() * 14f - 7f), (float)(rng.NextDouble() * 360f), 0f);
                float sx = Mathf.Lerp(1.8f, 3.2f, (float)rng.NextDouble());
                float sy = Mathf.Lerp(1.0f, 1.9f, (float)rng.NextDouble());
                rock.transform.localScale = new Vector3(sx, sy, sx * 0.9f);
                var mesh = BRIslandMaterialsAndMeshes.GetCoastalRockMesh(i % 3);
                rock.AddComponent<MeshFilter>().sharedMesh = mesh;
                rock.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                var mc = rock.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
            }
            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(rocksGroup);
        }

        private static bool IsNearRoadOrFootprint(
            Vector2 p, List<Vector2> roadLoop, List<List<Vector2>> dirtPaths, List<Footprint> footprints, float roadBuffer, float pathBuffer)
        {
            if (DistanceToPolyline(p, roadLoop, true) < roadBuffer) return true;
            foreach (var dp in dirtPaths)
                if (DistanceToPolyline(p, dp, false) < pathBuffer) return true;
            foreach (var fp in footprints)
                if (Vector2.Distance(p, fp.Center) < fp.Radius) return true;
            return false;
        }

        // ─────────────────────────────────────────────────────────────────
        // NAVMESH BAKE + 12 DISTRIBUTED SPAWN POINTS
        // ─────────────────────────────────────────────────────────────────
        private static void BakeIslandNavMesh(GameObject root, Terrain terrain)
        {
            var navSurface = terrain.gameObject.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Volume;
            navSurface.center = new Vector3(IslandCenterX, 12f, IslandCenterZ);
            navSurface.size = new Vector3(228f, 36f, 228f);
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.BuildNavMesh();
        }

        private static List<GameObject> PlaceTwelveSpawnPoints(Transform root, Terrain terrain, List<Footprint> footprints)
        {
            Physics.SyncTransforms();
            var spawnRoot = new GameObject("SpawnPoints_BR12");
            spawnRoot.transform.SetParent(root, false);

            // 12 balanced BR spawn candidates across all 4 quadrants & natural flanks (for max 12 players)
            Vector2[] desired =
            {
                new(62f, 184f),  // 1. NW outer ridge overlooking Military Base
                new(112f, 198f), // 2. North bluff east of Barracks
                new(58f, 138f),  // 3. West bluff below Watchtower
                new(142f, 194f), // 4. North Village approach
                new(196f, 176f), // 5. NE Cottage beach overlook
                new(198f, 130f), // 6. East Village palm flank
                new(186f, 102f), // 7. SE Harbor north lane
                new(146f, 56f),  // 8. South Harbor beach flank
                new(102f, 56f),  // 9. South coastal meadow
                new(60f, 80f),   // 10. SW Radar beach overlook
                new(103f, 125f), // 11. Central-West open clearing
                new(149f, 126f), // 12. Central-East open clearing
            };

            var spawns = new List<GameObject>(12);
            for (int i = 0; i < desired.Length; i++)
            {
                Vector3 candidate = FindSafeSpawnPosition(desired[i], terrain, footprints);
                var sp = new GameObject($"SpawnPoint_{i + 1:00}");
                sp.transform.SetParent(spawnRoot.transform, false);
                sp.transform.position = candidate;
                Vector3 toCenter = new Vector3(IslandCenterX - candidate.x, 0f, IslandCenterZ - candidate.z);
                sp.transform.rotation = toCenter.sqrMagnitude > 0.1f ? Quaternion.LookRotation(toCenter.normalized, Vector3.up) : Quaternion.identity;
                sp.tag = GameConstants.TagSpawnPoint;
                spawns.Add(sp);
            }
            return spawns;
        }

        private static Vector3 FindSafeSpawnPosition(Vector2 targetXZ, Terrain terrain, List<Footprint> footprints)
        {
            Vector2 best = targetXZ;
            for (int ring = 0; ring <= 10; ring += 2)
            for (int a = 0; a < 12; a++)
            {
                float rad = a * (Mathf.PI * 2f / 12f);
                Vector2 p = targetXZ + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * ring;
                float rCenter = Vector2.Distance(p, new Vector2(IslandCenterX, IslandCenterZ));
                if (rCenter > GetIslandCoastRadius(Mathf.Atan2(p.y - IslandCenterZ, p.x - IslandCenterX)) - 5.5f)
                    continue;

                bool blocked = false;
                foreach (var fp in footprints)
                    if (Vector2.Distance(p, fp.Center) < fp.Radius + 1.2f) { blocked = true; break; }
                if (blocked) continue;

                float h = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                if (h < WaterY + 1.0f) continue;

                Vector3 world = new(p.x, h + 0.05f, p.y);
                if (NavMesh.SamplePosition(world, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                {
                    Vector3 candidate = hit.position + Vector3.up * 0.08f;
                    if (!Physics.CheckCapsule(candidate + Vector3.up * 0.45f, candidate + Vector3.up * 1.55f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
                        return candidate;
                }

                best = p;
            }
            float fbH = terrain.SampleHeight(new Vector3(best.x, 0f, best.y));
            return new Vector3(best.x, fbH + 0.1f, best.y);
        }

        // ─────────────────────────────────────────────────────────────────
        // LIGHTING, VOLUME & PREVIEW CAMERA
        // ─────────────────────────────────────────────────────────────────
        private static void SetupLightingAndSkybox(Transform root)
        {
            var sunGO = new GameObject("Sun_Directional_BRIsland");
            sunGO.transform.SetParent(root, false);
            sunGO.transform.rotation = Quaternion.Euler(44f, 214f, 0f);
            var sun = sunGO.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.42f;
            sun.color = new Color(1.0f, 0.96f, 0.89f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.76f;
            sun.shadowBias = 0.04f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.75f, 0.90f);
            RenderSettings.ambientEquatorColor = new Color(0.54f, 0.62f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.30f, 0.25f);
            RenderSettings.ambientIntensity = 1.04f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.71f, 0.81f, 0.89f);
            RenderSettings.fogStartDistance = 145f;
            RenderSettings.fogEndDistance = 470f;

            const string skyPath = BRIslandMaterialsAndMeshes.MatDir + "/Mat_BR_SkyboxDay.mat";
            var skyShader = Shader.Find("Skybox/Procedural");
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            bool create = skyMat == null;
            if (create) skyMat = new Material(skyShader) { name = "Mat_BR_SkyboxDay" };
            else skyMat.shader = skyShader;

            skyMat.SetFloat("_SunSize", 0.036f);
            skyMat.SetFloat("_AtmosphereThickness", 0.80f);
            skyMat.SetFloat("_Exposure", 1.14f);
            skyMat.SetColor("_SkyTint", new Color(0.49f, 0.68f, 0.88f));
            skyMat.SetColor("_GroundColor", new Color(0.22f, 0.40f, 0.48f));
            if (create) AssetDatabase.CreateAsset(skyMat, skyPath);
            else EditorUtility.SetDirty(skyMat);

            RenderSettings.skybox = skyMat;
            RenderSettings.sun = sun;
        }

        private static void SetupVolumeProfile(Transform root)
        {
            var volGO = new GameObject("GlobalVolume_BRIsland");
            volGO.transform.SetParent(root, false);
            var vol = volGO.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0;

            const string profilePath = "Assets/6Arena/Settings/BRIslandVolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "BRIslandVolumeProfile";
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            profile.components.RemoveAll(c => c == null);
            vol.sharedProfile = profile;

            GetOrAddVol<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            var ca = GetOrAddVol<ColorAdjustments>(profile);
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(5f);
            ca.saturation.Override(9f);
            var bloom = GetOrAddVol<Bloom>(profile);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.10f);
            GetOrAddVol<Vignette>(profile).intensity.Override(0.03f);
            EditorUtility.SetDirty(profile);
        }

        private static T GetOrAddVol<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T ex)) return ex;
            ex = profile.Add<T>(true);
            if (!AssetDatabase.Contains(ex)) AssetDatabase.AddObjectToAsset(ex, profile);
            EditorUtility.SetDirty(ex);
            return ex;
        }

        private static void EnsurePreviewCamera(Transform root)
        {
            var camGO = new GameObject("BRIslandPreviewCamera");
            camGO.transform.SetParent(root, false);
            var cam = camGO.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.enabled = false;
            Vector3 look = new(IslandCenterX, 10f, IslandCenterZ);
            Vector3 pos = new(24f, 76f, 24f);
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1500f;
            cam.allowHDR = true;
            cam.allowMSAA = true;

            var uac = camGO.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;
            uac.renderShadows = true;
            uac.volumeLayerMask = ~0;
            uac.volumeTrigger = cam.transform;
        }

        private static void AddSceneToBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in list)
                if (s.path == ScenePath) return;
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        // ─────────────────────────────────────────────────────────────────
        // VALIDATION CHECKS
        // ─────────────────────────────────────────────────────────────────
        private static void ValidateScene(GameObject root, Terrain terrain, Vector2 dockPos, List<string> errors, StringBuilder report)
        {
            report.AppendLine("6ARENA Battle Royale Island Verification - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (root == null) { errors.Add("BRIsland_World root missing."); return; }
            if (terrain == null || terrain.terrainData == null) { errors.Add("BRIsland Terrain missing."); return; }

            var td = terrain.terrainData;
            report.AppendLine($"Terrain: {td.size} | Heightmap: {td.heightmapResolution} | Layers: {td.terrainLayers?.Length ?? 0}");
            if (Mathf.Abs(td.size.x - TerrainSize) > 0.5f || Mathf.Abs(td.size.z - TerrainSize) > 0.5f)
                errors.Add($"Unexpected terrain size {td.size}");

            var locs = root.transform.Find("Locations");
            string[] expectedLocs =
            {
                "Location_MilitaryBase_NW/BR_MilHangar",
                "Location_MilitaryBase_NW/BR_MilBarracks",
                "Location_MilitaryBase_NW/BR_MilWatchtower",
                "Location_MilitaryBase_NW/BR_MilParkingProps",
                "Location_OldVillage_NE/BR_VillageHouse_A_Cottage",
                "Location_OldVillage_NE/BR_VillageHouse_B_CourtyardL",
                "Location_OldVillage_NE/BR_VillageHouse_C_TwoStory",
                "Location_OldVillage_NE/BR_VillageHouse_D_StoneShop",
                "Location_RadarHills_SW/BR_RadarInstallation",
                "Location_Harbor_SE/BR_HarborWarehouse",
                "Location_Harbor_SE/BR_HarborDock",
                "Location_Harbor_SE/BR_HarborBoat",
            };
            foreach (string lp in expectedLocs)
                if (locs == null || locs.Find(lp) == null)
                    errors.Add("Missing required structure: " + lp);

            // Verify watchtower & 2-story villa stairs are walkable (<= 45 deg)
            foreach (var ramp in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (ramp.gameObject.name == "RampCollider")
                {
                    float slope = Vector3.Angle(ramp.transform.up, Vector3.up);
                    string pName = ramp.transform.parent != null ? ramp.transform.parent.name : "Unknown";
                    report.AppendLine($"Stair Ramp {pName}: {slope:F1} deg");
                    if (slope > 45f) errors.Add($"Stair ramp slope too steep ({slope:F1} deg) on {pName}");
                }
            }

            // Sync physics transforms before capsule & raycast checks
            Physics.SyncTransforms();

            // Interior player capsule walkability check across major enterable structures
            string[] interiorChecks =
            {
                "Location_MilitaryBase_NW/BR_MilHangar",
                "Location_MilitaryBase_NW/BR_MilBarracks",
                "Location_OldVillage_NE/BR_VillageHouse_A_Cottage",
                "Location_OldVillage_NE/BR_VillageHouse_B_CourtyardL",
                "Location_OldVillage_NE/BR_VillageHouse_C_TwoStory",
                "Location_OldVillage_NE/BR_VillageHouse_D_StoneShop",
                "Location_Harbor_SE/BR_HarborWarehouse",
                "BR_CentralWoodenHut",
            };
            foreach (string rel in interiorChecks)
            {
                var st = rel == "BR_CentralWoodenHut"
                    ? root.transform.Find("CentralArena/BR_CentralWoodenHut")
                    : (locs != null ? locs.Find(rel) : null);
                if (st == null) continue;
                Vector3 c = st.position + Vector3.up * 0.45f;
                bool clear = !Physics.CheckCapsule(c + Vector3.up * 0.35f, c + Vector3.up * 1.45f, 0.30f, ~0, QueryTriggerInteraction.Ignore);
                report.AppendLine($"Interior Clear ({st.name}): {clear}");
                if (!clear) errors.Add($"Interior obstructed at center of {st.name}");
            }

            // Verify Central Arena exact cover counts (2 containers, 3 large rocks, 1 wooden hut)
            var central = root.transform.Find("CentralArena");
            int cContainers = 0, cRocks = 0, cHuts = 0;
            if (central != null)
            {
                foreach (Transform ct in central)
                {
                    if (ct.name.Contains("Container")) cContainers++;
                    else if (ct.name.StartsWith("BR_CentralRock_")) cRocks++;
                    else if (ct.name.StartsWith("BR_CentralWoodenHut")) cHuts++;
                }
            }
            report.AppendLine($"Central Arena Objects: Containers={cContainers}, LargeRocks={cRocks}, WoodenHuts={cHuts}");
            if (cContainers != 2 || cRocks != 3 || cHuts != 1)
                errors.Add($"Expected 2 containers, 3 rocks, 1 wooden hut in CentralArena; found {cContainers}, {cRocks}, {cHuts}.");

            // Verify inland coastline buffer for main buildings at all 4 locations (>= 20m from shore)
            var inlandChecks = new (string label, Vector2 pos)[]
            {
                ("MilBase_Hangar", HangarPos),
                ("MilBase_Barracks", BarracksPos),
                ("MilBase_Watchtower", WatchtowerPos),
                ("Village_Cottage", HouseAPos),
                ("Village_Courtyard", HouseBPos),
                ("Village_TwoStory", HouseCPos),
                ("Village_StoneShop", HouseDPos),
                ("Radar_Install", RadarPos),
                ("Harbor_Warehouse", WarehousePos),
            };
            float minPoiBuffer = float.MaxValue;
            foreach (var chk in inlandChecks)
            {
                float rad = Mathf.Atan2(chk.pos.y - IslandCenterZ, chk.pos.x - IslandCenterX);
                float rShore = FindShorelineRadius(terrain, rad);
                float rObj = Vector2.Distance(chk.pos, new Vector2(IslandCenterX, IslandCenterZ));
                float margin = rShore - rObj;
                if (margin < minPoiBuffer) minPoiBuffer = margin;
                if (margin < 20f)
                    errors.Add($"{chk.label} too close to shoreline ({margin:F1}m < 20m).");
            }
            report.AppendLine($"Min Location Coastline Buffer: {minPoiBuffer:F1}m");

            // Verify 12 SpawnPoints (valid NavMesh, clear of obstacles, >= 8m from shore)
            var spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            report.AppendLine($"SpawnPoints in BRIsland: {spawns.Length}");
            if (spawns.Length != 12) errors.Add($"Expected 12 SpawnPoints, found {spawns.Length}");
            foreach (var sp in spawns)
            {
                Vector3 p = sp.transform.position;
                float rad = Mathf.Atan2(p.z - IslandCenterZ, p.x - IslandCenterX);
                float shoreMargin = FindShorelineRadius(terrain, rad) - Vector2.Distance(new Vector2(p.x, p.z), new Vector2(IslandCenterX, IslandCenterZ));
                if (shoreMargin < 8f)
                    errors.Add($"{sp.name} too close to shoreline ({shoreMargin:F1}m).");
                if (!NavMesh.SamplePosition(p, out NavMeshHit _, 2.0f, NavMesh.AllAreas))
                    errors.Add($"{sp.name} is not anchored on baked NavMesh.");
                if (Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.55f, 0.28f, ~0, QueryTriggerInteraction.Ignore))
                    errors.Add($"{sp.name} overlaps an obstacle.");
            }

            // Check 360-degree radial coastline spherecasts for shoreline seal
            int leaks = 0;
            for (int deg = 0; deg < 360; deg += 3)
            {
                float rad = deg * Mathf.Deg2Rad;
                Vector3 dir = new(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                float rShore = FindShorelineRadius(terrain, rad);
                float rStart = Mathf.Max(12f, rShore - 3.5f);
                float sx = IslandCenterX + dir.x * rStart;
                float sz = IslandCenterZ + dir.z * rStart;
                float sy = Mathf.Max(WaterY + 1.3f, terrain.SampleHeight(new Vector3(sx, 0f, sz)) + 0.9f);
                if (!Physics.SphereCast(new Vector3(sx, sy, sz), 0.25f, dir, out RaycastHit _, 16f, ~0, QueryTriggerInteraction.Ignore))
                {
                    // Allow Harbor dock boardwalk ray only if dock deck / DockWaterGuard catches at dock end
                    if (Vector2.Distance(new Vector2(sx, sz), dockPos) > 14f)
                        leaks++;
                }
            }
            report.AppendLine($"Coastline Boundary Leaks: {leaks}/120 rays");
            if (leaks > 0) errors.Add($"Coastline perimeter leaked on {leaks} radial rays.");

            // NavMesh check
            var tri = NavMesh.CalculateTriangulation();
            report.AppendLine($"NavMesh: {tri.vertices.Length} verts, {tri.indices.Length / 3} tris");
            if (tri.vertices.Length == 0) errors.Add("Baked NavMesh has 0 vertices.");

            // Check URP Terrain Material & all 5 TerrainLayers + DetailPrototypes
            var tMat = terrain.materialTemplate;
            string tShader = tMat != null && tMat.shader != null ? tMat.shader.name : "NULL";
            report.AppendLine($"Terrain Material Shader: {tShader}");
            if (tMat == null || tMat.shader == null || !tMat.shader.name.Contains("Universal Render Pipeline/Terrain"))
                errors.Add($"Terrain material must use Universal Render Pipeline/Terrain/Lit (was {tShader}).");

            if (td.terrainLayers == null || td.terrainLayers.Length < 5)
            {
                errors.Add($"Expected 5 TerrainLayers, found {td.terrainLayers?.Length ?? 0}.");
            }
            else
            {
                for (int i = 0; i < td.terrainLayers.Length; i++)
                {
                    var tl = td.terrainLayers[i];
                    if (tl == null || tl.diffuseTexture == null || tl.normalMapTexture == null)
                        errors.Add($"TerrainLayer[{i}] is missing diffuse or normal texture.");
                }
            }

            if (td.detailPrototypes != null)
            {
                for (int i = 0; i < td.detailPrototypes.Length; i++)
                {
                    var dp = td.detailPrototypes[i];
                    var dpMat = dp.prototype != null ? dp.prototype.GetComponentInChildren<Renderer>()?.sharedMaterial : null;
                    if (dpMat == null || dpMat.shader == null || !dpMat.shader.name.Contains("Universal Render Pipeline"))
                        errors.Add($"Terrain DetailPrototype[{i}] missing URP shader.");
                }
            }

            // Verify existing Battlefield tree prefabs are used
            var treeParent = root.transform.Find("Trees");
            int treeCount = treeParent != null ? treeParent.childCount : 0;
            report.AppendLine($"Battlefield Trees Placed: {treeCount}");
            if (treeCount < 25)
                errors.Add($"Expected >= 25 Battlefield trees, found {treeCount}.");
            else if (treeParent != null)
            {
                foreach (Transform t in treeParent)
                {
                    string assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
                    if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/6Arena/Prefabs/Environment/CoastalTree_"))
                        errors.Add($"Tree {t.name} is not a Battlefield CoastalTree prefab ({assetPath}).");
                }
            }

            // Check URP materials & zero missing scripts across all renderers
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0)
                    errors.Add("Missing script component on " + t.name);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                    if (m == null || m.shader == null || m.shader.name.Contains("Error") || !m.shader.name.Contains("Universal Render Pipeline"))
                        errors.Add($"Non-URP or broken shader on {r.name}: {m?.shader?.name}");
            }

            // Verify ZERO glass panes or glass colliders remain in ANY building (Locations & CentralArena)
            int remainingBuildingGlass = 0;
            void ScanNoGlass(Transform container)
            {
                if (container == null) return;
                foreach (Transform child in container.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "WinGlass") remainingBuildingGlass++;
                    var mr = child.GetComponent<Renderer>();
                    if (mr != null && mr.sharedMaterial != null && mr.sharedMaterial.name.Contains("GlassPane") && child.name != "Windshield")
                        remainingBuildingGlass++;
                }
            }
            ScanNoGlass(locs);
            ScanNoGlass(central);
            report.AppendLine($"Building Window Glass Objects: {remainingBuildingGlass}");
            if (remainingBuildingGlass > 0)
                errors.Add($"Found {remainingBuildingGlass} remaining glass pane/collider objects in BRIsland buildings.");

            // Bi-directional window raycast test (outside->inside & inside->outside through open window openings)
            var windowChecks = new (Transform bldg, Vector3 localWinCenter, Vector3 localOutNormal)[]
            {
                (locs?.Find("Location_MilitaryBase_NW/BR_MilHangar"),              new Vector3(7.04f, 2.225f, 1.8f),  Vector3.right),
                (locs?.Find("Location_MilitaryBase_NW/BR_MilBarracks"),            new Vector3(0.8f, 1.85f, 3.28f),   Vector3.forward),
                (locs?.Find("Location_OldVillage_NE/BR_VillageHouse_A_Cottage"),   new Vector3(-2.4f, 1.95f, -3.28f), Vector3.back),
                (locs?.Find("Location_OldVillage_NE/BR_VillageHouse_B_CourtyardL"),new Vector3(-2.6f, 1.90f, -3.58f), Vector3.back),
                (locs?.Find("Location_OldVillage_NE/BR_VillageHouse_C_TwoStory"),  new Vector3(1.9f, 1.85f, -3.48f),  Vector3.back),
                (locs?.Find("Location_OldVillage_NE/BR_VillageHouse_D_StoneShop"), new Vector3(2.2f, 1.90f, -3.08f),  Vector3.back),
                (locs?.Find("Location_Harbor_SE/BR_HarborWarehouse"),              new Vector3(6.16f, 3.07f, 0f),     Vector3.right),
                (central?.Find("BR_CentralWoodenHut"),                             new Vector3(1.75f, 1.82f, -2.58f), Vector3.back),
            };
            int winPass = 0;
            foreach (var wc in windowChecks)
            {
                if (wc.bldg == null) continue;
                Vector3 centerW = wc.bldg.TransformPoint(wc.localWinCenter);
                Vector3 dirOut = wc.bldg.TransformDirection(wc.localOutNormal).normalized;
                Vector3 ptOut = centerW + dirOut * 1.4f;
                Vector3 ptIn = centerW - dirOut * 1.4f;
                bool outToIn = !Physics.Raycast(ptOut, -dirOut, 2.8f, ~0, QueryTriggerInteraction.Ignore);
                bool inToOut = !Physics.Raycast(ptIn, dirOut, 2.8f, ~0, QueryTriggerInteraction.Ignore);
                if (outToIn && inToOut) winPass++;
                else errors.Add($"Window shoot-through blocked on {wc.bldg.name} (out->in={outToIn}, in->out={inToOut}).");
            }
            report.AppendLine($"Bi-directional Window Shoot-Through Checks: {winPass}/{windowChecks.Length} clear");

            // Verify realistic fences exist with physical colliders & zero coast boundary removal
            var fencesParent = root.transform.Find("FencesAndRailings");
            int fenceCount = fencesParent != null ? fencesParent.GetComponentsInChildren<Collider>(true).Length : 0;
            var boundaryParent = root.transform.Find("PlayableCoastlineBoundary");
            int coastColliders = boundaryParent != null ? boundaryParent.GetComponentsInChildren<BoxCollider>(true).Length : 0;
            report.AppendLine($"Fence/Railing Colliders: {fenceCount} | Coastline Boundary Colliders: {coastColliders}");
            if (fenceCount < 20) errors.Add($"Expected >= 20 fence/railing colliders, found {fenceCount}.");
            if (coastColliders < 100) errors.Add($"Coastline boundary colliders degraded ({coastColliders}).");
        }

        private static void CaptureVerificationScreenshots()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            var previewObject = GameObject.Find("BRIslandPreviewCamera");
            var cam = previewObject != null ? previewObject.GetComponent<Camera>() : Camera.main;
            if (cam == null) return;

            var dir = "Logs";
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            var origPos = cam.transform.position;
            var origRot = cam.transform.rotation;

            (string name, Vector3 pos, Vector3 look)[] shots =
            {
                ("Logs/BRIsland_Overview.png",    new Vector3(125f, 206f, 14f),  new Vector3(125f, 7f, 125f)),
                ("Logs/BRIsland_CentralArea.png", new Vector3(103f, 23f, 97f),   new Vector3(126f, 9f, 126f)),
                ("Logs/BRIsland_MilBase.png",     new Vector3(62f, 26f, 134f),   new Vector3(88f, 10f, 165f)),
                ("Logs/BRIsland_Village.png",     new Vector3(136f, 24f, 134f),  new Vector3(165f, 9f, 160f)),
                ("Logs/BRIsland_Radar.png",       new Vector3(108f, 25f, 114f),  new Vector3(86f, 13f, 94f)),
                ("Logs/BRIsland_Harbor.png",      new Vector3(206f, 24f, 44f),   new Vector3(172f, 7f, 78f)),
            };

            const int w = 1280;
            const int h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            cam.targetTexture = rt;
            var prevActive = RenderTexture.active;

            try
            {
                foreach (var s in shots)
                {
                    cam.transform.position = s.pos;
                    cam.transform.rotation = Quaternion.LookRotation((s.look - s.pos).normalized, Vector3.up);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(s.name, tex.EncodeToPNG());
                }
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prevActive;
                cam.transform.position = origPos;
                cam.transform.rotation = origRot;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static void WriteValidationArtifact(string report, List<string> errors)
        {
            string logPath = "Logs/BRIsland_Validation.txt";
            var dir = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder(report);
            sb.AppendLine();
            sb.AppendLine(errors.Count == 0 ? "STATUS: PASSED (0 errors)" : "STATUS: FAILED\n- " + string.Join("\n- ", errors));
            File.WriteAllText(logPath, sb.ToString());
        }

        // ─────────────────────────────────────────────────────────────────
        // SPLINE / POLYLINE GEOMETRY HELPERS
        // ─────────────────────────────────────────────────────────────────
        private static List<Vector2> SampleClosedCatmullRom(Vector2[] ctrl, int samplesPerSeg)
        {
            var pts = new List<Vector2>(ctrl.Length * samplesPerSeg);
            int n = ctrl.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = ctrl[(i - 1 + n) % n];
                Vector2 p1 = ctrl[i];
                Vector2 p2 = ctrl[(i + 1) % n];
                Vector2 p3 = ctrl[(i + 2) % n];
                for (int s = 0; s < samplesPerSeg; s++)
                {
                    float t = s / (float)samplesPerSeg;
                    pts.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            return pts;
        }

        private static List<Vector2> SampleOpenPolyline(Vector2[] nodes, int samplesPerSeg)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i < nodes.Length - 1; i++)
            {
                int steps = Mathf.Max(2, samplesPerSeg / (nodes.Length - 1));
                for (int s = 0; s <= steps; s++)
                    pts.Add(Vector2.Lerp(nodes[i], nodes[i + 1], s / (float)steps));
            }
            return pts;
        }

        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1)
                + (-p0 + p2) * t
                + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static float DistanceToPolyline(Vector2 p, List<Vector2> poly, bool closed)
        {
            float bestSq = float.MaxValue;
            int count = closed ? poly.Count : poly.Count - 1;
            for (int i = 0; i < count; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Count];
                Vector2 ab = b - a;
                float abSq = Vector2.Dot(ab, ab);
                float t = abSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / abSq) : 0f;
                Vector2 closest = a + ab * t;
                float dSq = (p - closest).sqrMagnitude;
                if (dSq < bestSq) bestSq = dSq;
            }
            return Mathf.Sqrt(bestSq);
        }

        private static GameObject FindRoot(Scene scene)
        {
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == GeneratedRootName) return r;
            return null;
        }
    }
}
