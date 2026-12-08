using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SixArena.Editor.BRIsland
{
    /// <summary>
    /// Builds modular, collider-complete, walkable architectural and prop prefabs
    /// for all four 6ARENA BR Island locations:
    /// - Military Base (NW): Hangar, Barracks, New Steel Watchtower, Parking Props
    /// - Old Village (NE): 4 distinct houses (Cottage, L-Courtyard, TwoStory, StoneShop)
    /// - Radar Hills (SW): Steel lattice pedestal + Parabolic Radar Dish + Control unit
    /// - Harbor (SE): Warehouse, Timber Dock + Pilings, Shipping Containers, Small Boat
    /// </summary>
    public static class BRIslandLocationPrefabs
    {
        private static string PrefabDir => BRIslandMaterialsAndMeshes.PrefabDir;
        private static Material Mat(string key) => BRIslandMaterialsAndMeshes.GetMaterial(key);
        private static Mesh BoxMesh => BRIslandMaterialsAndMeshes.GetBeveledBlockMesh();
        private static Mesh CylMesh => BRIslandMaterialsAndMeshes.GetCylinderMesh(12);

        public static void EnsureAllLocationPrefabs()
        {
            BRIslandMaterialsAndMeshes.EnsureDirectories();

            BuildMilHangarPrefab();
            BuildMilBarracksPrefab();
            BuildMilWatchtowerPrefab();
            BuildMilPropClusterPrefab();

            BuildVillageHouseAPrefab();
            BuildVillageHouseBPrefab();
            BuildVillageHouseCPrefab();
            BuildVillageHouseDPrefab();

            BuildRadarInstallationPrefab();

            BuildHarborWarehousePrefab();
            BuildHarborDockPrefab();
            BuildHarborContainerPrefab("BR_HarborContainer_Teal", "ContainerTeal", openEnds: true);
            BuildHarborContainerPrefab("BR_HarborContainer_Rust", "ContainerRust", openEnds: false);
            BuildHarborBoatPrefab();

            BuildCentralWoodenHutPrefab();
            BuildCentralLargeRockPrefab(0);
            BuildCentralLargeRockPrefab(1);
            BuildCentralLargeRockPrefab(2);

            BuildMilSecurityFencePrefab();
            BuildMilGatePrefab();
            BuildWoodPostRailFencePrefab("BR_Fence_WoodPostRail", withWalkGap: false);
            BuildWoodPostRailFencePrefab("BR_Fence_WoodShortGap", withWalkGap: true);
            BuildMetalSafetyRailPrefab();
        }

        // ═════════════════════════════════════════════════════════════════
        // A. MILITARY BASE — NORTHWEST
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildMilHangarPrefab()
        {
            string path = $"{PrefabDir}/BR_MilHangar.prefab";
            var root = new GameObject("BR_MilHangar");

            const float w = 14.4f;
            const float d = 18.0f;
            const float wallH = 3.2f;
            const float archPeak = 3.9f;
            const float bayHalf = 3.2f; // 6.4m wide hangar bay opening

            var concrete = Mat("ConcretePad");
            var metalWall = Mat("HangarMetal");
            var roofMat = Mat("HangarRoof");
            var darkSteel = Mat("DarkSteel");
            var olive = Mat("MilOlive");
            var crateMat = Mat("CrateWood");
            var hazard = Mat("HazardYellow");

            // Concrete floor slab + front & rear gently sloped entry aprons
            AddBox(root, "FloorSlab", new Vector3(0f, 0.10f, 0f), new Vector3(w + 0.6f, 0.20f, d + 0.6f), concrete, true);
            AddRamp(root, "FrontApron", new Vector3(0f, 0.18f, d * 0.5f + 0.28f), new Vector3(0f, 0.0f, d * 0.5f + 1.45f), 7.4f, concrete);
            AddRamp(root, "BackApron", new Vector3(0f, 0.18f, -d * 0.5f - 0.28f), new Vector3(0f, 0.0f, -d * 0.5f - 1.45f), 7.4f, concrete);

            // Interior floor hazard stripes
            for (int side = -1; side <= 1; side += 2)
                AddBox(root, "BayStripe_" + side, new Vector3(side * bayHalf, 0.205f, 0f), new Vector3(0.14f, 0.01f, d - 0.6f), hazard, false);

            // Side steel walls with concrete wainscot base + clerestory framed windows
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * (w * 0.5f - 0.16f);
                AddBox(root, "Wainscot_" + side, new Vector3(sx, 0.70f, 0f), new Vector3(0.32f, 1.0f, d), concrete, true);
                AddWindowedWall(root, "SideWall_" + side, new Vector3(sx, 1.2f, 0f), 90f, d, wallH - 1.0f, 0.24f,
                    new[] { -5.4f, -1.8f, 1.8f, 5.4f }, 1.9f, 0.95f, 0.55f, metalWall, darkSteel);
            }

            // Front & back bay piers + upper lintel headers framing huge open hangar doorways
            for (int end = -1; end <= 1; end += 2)
            {
                float ez = end * (d * 0.5f - 0.16f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float pierW = (w * 0.5f) - bayHalf;
                    float px = side * (bayHalf + pierW * 0.5f);
                    AddBox(root, $"BayPier_{end}_{side}", new Vector3(px, 0.2f + wallH * 0.5f, ez), new Vector3(pierW, wallH, 0.34f), metalWall, true);
                    AddBox(root, $"BayJamb_{end}_{side}", new Vector3(side * bayHalf, 0.2f + wallH * 0.5f, ez), new Vector3(0.22f, wallH + 0.1f, 0.42f), darkSteel, true);
                }

                // Overhead sliding door track rail + pushed-open sliding hangar door leaves (angled/slid onto pier side for CQB cover)
                AddBox(root, "DoorTrack_" + end, new Vector3(0f, 0.2f + wallH + 0.22f, ez + end * 0.26f), new Vector3(w - 0.4f, 0.22f, 0.24f), darkSteel, true);
                for (int side = -1; side <= 1; side += 2)
                {
                    AddBox(root, $"SlidingDoor_{end}_{side}",
                        new Vector3(side * (bayHalf + 1.65f), 0.2f + wallH * 0.5f, ez + end * 0.24f),
                        new Vector3(3.35f, wallH - 0.08f, 0.14f), olive, true);
                }

                // Semi-circular arched gable infill wall above lintel
                AddBox(root, "HeaderBeam_" + end, new Vector3(0f, 0.2f + wallH + 0.40f, ez), new Vector3(w - 0.2f, 0.65f, 0.34f), darkSteel, true);
                AddCustomMesh(root, "ArchInfill_" + end, BRIslandMaterialsAndMeshes.GetArchedShellMesh(),
                    new Vector3(0f, 0.2f + wallH, ez), new Vector3(w - 0.4f, archPeak - 0.15f, 0.22f), Quaternion.identity, metalWall, false);
            }

            // Curved Barrel-Vault Arched Roof Shell (single thick double-sided mesh + convex/box roof collider coverage)
            AddCustomMesh(root, "CurvedHangarRoof", BRIslandMaterialsAndMeshes.GetArchedShellMesh(),
                new Vector3(0f, 0.2f + wallH, 0f), new Vector3(w + 0.6f, archPeak, d + 0.8f), Quaternion.identity, roofMat, false);

            // Solid roof collider facets so grenades/bullets/players never pass through curved shell
            for (int r = 0; r < 5; r++)
            {
                float a = Mathf.Lerp(0.18f, Mathf.PI - 0.18f, r / 4f);
                float cx = -Mathf.Cos(a) * (w * 0.48f);
                float cy = 0.2f + wallH + Mathf.Sin(a) * (archPeak * 0.94f);
                float tilt = (a - Mathf.PI * 0.5f) * Mathf.Rad2Deg;
                var roofCol = new GameObject("RoofCol_" + r);
                roofCol.transform.SetParent(root.transform, false);
                roofCol.transform.localPosition = new Vector3(cx, cy, 0f);
                roofCol.transform.localRotation = Quaternion.Euler(0f, 0f, -tilt);
                roofCol.transform.localScale = new Vector3(w * 0.32f, 0.25f, d + 0.6f);
                roofCol.AddComponent<BoxCollider>();
            }

            // Interior heavy curved structural steel I-beam ribs & tie beams
            for (int i = -2; i <= 2; i++)
            {
                float rz = i * 4.0f;
                AddCustomMesh(root, "ArchRib_" + i, BRIslandMaterialsAndMeshes.GetArchedShellMesh(),
                    new Vector3(0f, 0.2f + wallH - 0.05f, rz), new Vector3(w - 0.45f, archPeak - 0.12f, 0.26f), Quaternion.identity, darkSteel, false);
            }

            // Interior military props (crates, fuel barrels, workbench for CQB cover)
            AddCrateCluster(root, "IntCrates_L", new Vector3(-4.6f, 0.2f, -3.5f), crateMat, olive);
            AddCrateCluster(root, "IntCrates_R", new Vector3(4.7f, 0.2f, 2.8f), crateMat, olive);
            AddBox(root, "Workbench", new Vector3(-5.8f, 0.68f, 4.2f), new Vector3(1.1f, 0.92f, 3.2f), darkSteel, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildMilBarracksPrefab()
        {
            string path = $"{PrefabDir}/BR_MilBarracks.prefab";
            var root = new GameObject("BR_MilBarracks");

            const float w = 10.8f;
            const float d = 6.8f;
            const float h = 3.1f;

            var concrete = Mat("Concrete");
            var olive = Mat("MilOlive");
            var darkSteel = Mat("DarkSteel");
            var roofMat = Mat("HangarRoof");
            var crateMat = Mat("CrateWood");

            // Concrete plinth + front/back entry steps
            AddBox(root, "Foundation", new Vector3(0f, 0.16f, 0f), new Vector3(w + 0.4f, 0.32f, d + 0.4f), concrete, true);
            AddRamp(root, "EntryRamp_F", new Vector3(-2.4f, 0.30f, d * 0.5f + 0.2f), new Vector3(-2.4f, 0f, d * 0.5f + 1.0f), 1.8f, concrete);
            AddRamp(root, "EntryRamp_B", new Vector3(2.4f, 0.30f, -d * 0.5f - 0.2f), new Vector3(2.4f, 0f, -d * 0.5f - 1.0f), 1.8f, concrete);

            // Corner steel columns
            AddCornerColumns(root, w, d, h, 0.32f, 0.26f, darkSteel);

            // Front & back walls with wide doorways & framed windows
            AddDoorAndWindowWall(root, "Wall_Front", new Vector3(0f, 0.32f, d * 0.5f - 0.12f), 0f, w, h, 0.24f,
                -2.4f, 1.45f, 2.35f, new[] { 0.8f, 3.3f }, 1.45f, olive, darkSteel);
            AddDoorAndWindowWall(root, "Wall_Back", new Vector3(0f, 0.32f, -d * 0.5f + 0.12f), 0f, w, h, 0.24f,
                2.4f, 1.45f, 2.35f, new[] { -3.3f, -0.8f }, 1.45f, olive, darkSteel);

            // Side walls with double windows
            AddWindowedWall(root, "Wall_Left", new Vector3(-w * 0.5f + 0.12f, 0.32f, 0f), 90f, d, h, 0.24f,
                new[] { -1.4f, 1.4f }, 1.15f, 1.05f, 1.0f, olive, darkSteel);
            AddWindowedWall(root, "Wall_Right", new Vector3(w * 0.5f - 0.12f, 0.32f, 0f), 90f, d, h, 0.24f,
                new[] { -1.4f, 1.4f }, 1.15f, 1.05f, 1.0f, olive, darkSteel);

            // Entry steel awnings
            AddBox(root, "Awning_F", new Vector3(-2.4f, 2.95f, d * 0.5f + 0.45f), new Vector3(2.1f, 0.10f, 0.9f), darkSteel, true);
            AddBox(root, "Awning_B", new Vector3(2.4f, 2.95f, -d * 0.5f - 0.45f), new Vector3(2.1f, 0.10f, 0.9f), darkSteel, true);

            // Interior CQB partition wall with clear middle doorway + bunk/locker units
            AddDoorAndWindowWall(root, "InteriorDivider", Vector3.zero + Vector3.up * 0.32f, 90f, d - 0.5f, h - 0.1f, 0.18f,
                0f, 1.5f, 2.35f, System.Array.Empty<float>(), 0f, concrete, darkSteel);
            AddBox(root, "Bunk_L", new Vector3(-3.8f, 0.85f, -1.9f), new Vector3(1.9f, 1.05f, 0.9f), darkSteel, true);
            AddBox(root, "Locker_R", new Vector3(4.0f, 1.25f, 1.9f), new Vector3(1.6f, 1.85f, 0.65f), crateMat, true);

            // Pitched metal roof with eaves overhang & HVAC box
            AddCustomMesh(root, "BarracksRoof", BRIslandMaterialsAndMeshes.GetGableRoofMesh(),
                new Vector3(0f, 0.32f + h, 0f), new Vector3(d + 0.9f, 1.35f, w + 0.9f), Quaternion.Euler(0f, 90f, 0f), roofMat, true);
            AddBox(root, "RoofVent", new Vector3(2.5f, 0.32f + h + 0.75f, 0f), new Vector3(1.1f, 0.55f, 0.9f), darkSteel, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        /// <summary>
        /// Completely NEW high-quality steel truss military watchtower (never reuses Battlefield sniper towers).
        /// Walkable two-flight steel stairs with continuous RampColliders & railings up to enclosed observation cabin.
        /// </summary>
        public static GameObject BuildMilWatchtowerPrefab()
        {
            string path = $"{PrefabDir}/BR_MilWatchtower.prefab";
            var root = new GameObject("BR_MilWatchtower");

            const float legSpan = 4.6f; // 4.6m structural steel watchtower footprint
            const float half = legSpan * 0.5f;
            const float midY = 2.55f;
            const float deckY = 5.10f;
            const float cabinH = 2.45f;

            var darkSteel = Mat("DarkSteel");
            var olive = Mat("MilOlive");
            var concrete = Mat("Concrete");
            var roofMat = Mat("HangarRoof");
            var beacon = Mat("EmissiveAmber");

            // Concrete plinth base pad
            AddBox(root, "TowerBasePad", new Vector3(0f, 0.12f, 0f), new Vector3(legSpan + 1.2f, 0.24f, legSpan + 1.2f), concrete, true);

            // 4 Heavy corner structural steel columns up to roof eave
            float totalColH = deckY + cabinH;
            Vector3[] corners =
            {
                new(-half, 0f, -half), new(half, 0f, -half),
                new(-half, 0f, half),  new(half, 0f, half)
            };
            for (int i = 0; i < 4; i++)
            {
                AddBox(root, "Plinth_" + i, corners[i] + Vector3.up * 0.32f, new Vector3(0.46f, 0.44f, 0.46f), concrete, true);
                AddBox(root, "Column_" + i, corners[i] + Vector3.up * (totalColH * 0.5f), new Vector3(0.24f, totalColH, 0.24f), darkSteel, true);
            }

            // Mid structural horizontal girts & diagonal cross-bracing on back & side bays
            AddBox(root, "MidGirt_Back", new Vector3(0f, midY, half), new Vector3(legSpan, 0.18f, 0.18f), darkSteel, true);
            AddBox(root, "MidGirt_Left", new Vector3(-half, midY, 0f), new Vector3(0.18f, 0.18f, legSpan), darkSteel, true);
            AddBox(root, "MidGirt_Right", new Vector3(half, midY, 0f), new Vector3(0.18f, 0.18f, legSpan), darkSteel, true);
            AddDiagonalBrace(root, "Brace_BackA", new Vector3(-half, 0.4f, half), new Vector3(half, midY, half), 0.11f, darkSteel);
            AddDiagonalBrace(root, "Brace_BackB", new Vector3(half, 0.4f, half), new Vector3(-half, midY, half), 0.11f, darkSteel);
            AddDiagonalBrace(root, "Brace_LeftA", new Vector3(-half, midY, -half), new Vector3(-half, deckY, half), 0.11f, darkSteel);
            AddDiagonalBrace(root, "Brace_RightA", new Vector3(half, 0.4f, -half), new Vector3(half, midY, half), 0.11f, darkSteel);

            // Mid-landing platform at back corner connecting both stair flights cleanly
            AddBox(root, "MidLanding", new Vector3(0f, midY, half - 0.55f), new Vector3(4.25f, 0.18f, 1.55f), darkSteel, true);
            AddBox(root, "MidLandingRail_Back", new Vector3(0f, midY + 0.55f, half + 0.16f), new Vector3(4.25f, 0.95f, 0.10f), olive, true);
            AddBox(root, "MidLandingRail_Left", new Vector3(-2.06f, midY + 0.55f, half - 0.55f), new Vector3(0.10f, 0.95f, 1.55f), olive, true);
            AddBox(root, "MidLandingRail_Right", new Vector3(2.06f, midY + 0.55f, half - 0.55f), new Vector3(0.10f, 0.95f, 1.55f), olive, true);

            // Stair Flight 1: Ground front (-half) up to MidLanding (29.1 deg slope)
            AddWalkableStairFlight(root, "StairFlight_1",
                new Vector3(-1.15f, 0.24f, -half - 0.90f),
                new Vector3(-1.15f, midY + 0.06f, 1.05f),
                1.12f, 11, darkSteel, olive);

            // Stair Flight 2: MidLanding (+X side) returning forward to Upper Observation Deck (37.7 deg slope)
            AddWalkableStairFlight(root, "StairFlight_2",
                new Vector3(1.15f, midY + 0.06f, 1.05f),
                new Vector3(1.15f, deckY + 0.06f, -half + 0.05f),
                1.12f, 11, darkSteel, olive);

            // Upper Observation Cabin Floor (stairwell cutout along +X side Z in [-1.65, +2.35])
            AddBox(root, "UpperDeck_Left", new Vector3(-0.98f, deckY, 0f), new Vector3(2.90f, 0.20f, legSpan + 0.65f), darkSteel, true);
            AddBox(root, "UpperDeck_FrontRight", new Vector3(1.32f, deckY, -half + 0.02f), new Vector3(1.95f, 0.20f, 1.10f), darkSteel, true);
            // Safety rail around stairwell floor cutout
            AddBox(root, "StairWellRail", new Vector3(0.42f, deckY + 0.56f, 0.45f), new Vector3(0.10f, 0.95f, 3.25f), olive, true);

            // Enclosed Observation Cabin: chest-high armor skirt + top pipe safety railings + roof
            float skirtH = 1.05f;
            AddBox(root, "CabinSkirt_N", new Vector3(-0.98f, deckY + skirtH * 0.5f, half + 0.22f), new Vector3(2.9f, skirtH, 0.16f), olive, true);
            AddBox(root, "CabinSkirt_S", new Vector3(0f, deckY + skirtH * 0.5f, -half - 0.45f), new Vector3(legSpan + 0.5f, skirtH, 0.16f), olive, true);
            AddBox(root, "CabinSkirt_W", new Vector3(-half - 0.22f, deckY + skirtH * 0.5f, 0f), new Vector3(0.16f, skirtH, legSpan + 0.6f), olive, true);
            AddBox(root, "CabinSkirt_E", new Vector3(half + 0.22f, deckY + skirtH * 0.5f, 0f), new Vector3(0.16f, skirtH, legSpan + 0.6f), olive, true);

            // Top safety window lintel frames + pipe railing bar for crisp shooter cover without blocking firing sightlines
            float railY = deckY + 1.25f;
            AddBox(root, "SafetyBar_N", new Vector3(0f, railY, half + 0.22f), new Vector3(legSpan + 0.5f, 0.08f, 0.08f), darkSteel, false);
            AddBox(root, "SafetyBar_W", new Vector3(-half - 0.22f, railY, 0f), new Vector3(0.08f, 0.08f, legSpan + 0.5f), darkSteel, false);
            AddBox(root, "SafetyBar_E", new Vector3(half + 0.22f, railY, 0f), new Vector3(0.08f, 0.08f, legSpan + 0.5f), darkSteel, false);

            // Overhanging flat/pitched industrial roof canopy + rooftop mast & beacon
            float roofY = deckY + cabinH;
            AddBox(root, "CabinRoofFascia", new Vector3(0f, roofY, 0f), new Vector3(legSpan + 1.15f, 0.18f, legSpan + 1.15f), darkSteel, true);
            AddCustomMesh(root, "CabinRoofCap", BRIslandMaterialsAndMeshes.GetHipRoofMesh(),
                new Vector3(0f, roofY + 0.08f, 0f), new Vector3(legSpan + 1.0f, 0.72f, legSpan + 1.0f), Quaternion.identity, roofMat, true);
            AddCustomMesh(root, "CommMast", CylMesh, new Vector3(1.2f, roofY + 1.55f, 1.2f), new Vector3(0.10f, 2.2f, 0.10f), Quaternion.identity, darkSteel, false);
            AddBox(root, "CommBeacon", new Vector3(1.2f, roofY + 2.70f, 1.2f), new Vector3(0.16f, 0.18f, 0.16f), beacon, false);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildMilPropClusterPrefab()
        {
            string path = $"{PrefabDir}/BR_MilParkingProps.prefab";
            var root = new GameObject("BR_MilParkingProps");

            var concrete = Mat("ConcretePad");
            var barrierMat = Mat("Concrete");
            var sandbagMat = Mat("Sandbag");
            var hazard = Mat("HazardYellow");
            var olive = Mat("MilOlive");
            var crateMat = Mat("CrateWood");
            var barrelMat = Mat("BarrelRed");
            var darkSteel = Mat("DarkSteel");

            // Concrete parking apron + painted parking bay markings
            AddBox(root, "ParkingApron", new Vector3(0f, 0.04f, 0f), new Vector3(15.5f, 0.10f, 11.5f), concrete, true);
            for (int i = -1; i <= 1; i++)
                AddBox(root, "Stripe_" + i, new Vector3(i * 4.2f, 0.095f, -3.5f), new Vector3(0.14f, 0.01f, 3.6f), hazard, false);

            // Jersey barriers along road edge for tactical firefights
            for (int i = 0; i < 3; i++)
                AddBox(root, "JerseyBarrier_" + i, new Vector3(-4.2f + i * 3.1f, 0.48f, 5.1f), new Vector3(2.4f, 0.88f, 0.62f), barrierMat, true);

            // Sandbag defensive bunker curve on east corner
            AddBox(root, "Sandbag_A", new Vector3(5.6f, 0.42f, 2.6f), new Vector3(0.85f, 0.84f, 2.8f), sandbagMat, true);
            AddBox(root, "Sandbag_B", new Vector3(4.5f, 0.42f, 4.1f), new Vector3(2.5f, 0.84f, 0.85f), sandbagMat, true);

            // Military supply crate & fuel drum staging area
            AddCrateCluster(root, "StagingCrates", new Vector3(-5.2f, 0.09f, -2.8f), crateMat, olive);
            AddFuelDrumPair(root, "StagingDrums", new Vector3(4.8f, 0.09f, -3.2f), barrelMat, darkSteel);

            // Light pole with glowing amber lamp
            AddCustomMesh(root, "YardLampPole", CylMesh, new Vector3(-6.8f, 3.1f, 4.8f), new Vector3(0.18f, 6.2f, 0.18f), Quaternion.identity, darkSteel, true);
            AddBox(root, "YardLampArm", new Vector3(-6.3f, 6.0f, 4.8f), new Vector3(1.1f, 0.12f, 0.22f), darkSteel, false);
            AddBox(root, "YardLampGlow", new Vector3(-5.85f, 5.92f, 4.8f), new Vector3(0.35f, 0.08f, 0.24f), hazard, false);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // B. OLD VILLAGE — NORTHEAST (4 DISTINCT WALKABLE HOUSES)
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildVillageHouseAPrefab()
        {
            string path = $"{PrefabDir}/BR_VillageHouse_A_Cottage.prefab";
            var root = new GameObject("BR_VillageHouse_A_Cottage");

            const float w = 8.2f;
            const float d = 6.8f;
            const float h = 3.0f;

            var stone = Mat("StoneWall");
            var stucco = Mat("StuccoCream");
            var timber = Mat("TimberDark");
            var roof = Mat("RoofTerracotta");
            var crateMat = Mat("CrateWood");

            // Stone foundation + front porch deck & steps
            AddBox(root, "Foundation", new Vector3(0f, 0.22f, 0f), new Vector3(w + 0.4f, 0.44f, d + 0.4f), stone, true);
            AddBox(root, "PorchFloor", new Vector3(0f, 0.20f, -d * 0.5f - 0.95f), new Vector3(4.4f, 0.40f, 1.9f), stone, true);
            AddRamp(root, "PorchRamp", new Vector3(0f, 0.40f, -d * 0.5f - 1.85f), new Vector3(0f, 0f, -d * 0.5f - 2.75f), 1.8f, stone);

            AddCornerColumns(root, w, d, h, 0.44f, 0.26f, timber);

            // Exterior walls with framed doors + windows
            AddDoorAndWindowWall(root, "Wall_Front", new Vector3(0f, 0.44f, -d * 0.5f + 0.12f), 0f, w, h, 0.24f,
                0f, 1.35f, 2.30f, new[] { -2.4f, 2.4f }, 1.25f, stucco, timber);
            AddDoorAndWindowWall(root, "Wall_Back", new Vector3(0f, 0.44f, d * 0.5f - 0.12f), 0f, w, h, 0.24f,
                1.6f, 1.30f, 2.25f, new[] { -2.0f }, 1.35f, stucco, timber);
            AddWindowedWall(root, "Wall_Left", new Vector3(-w * 0.5f + 0.12f, 0.44f, 0f), 90f, d, h, 0.24f,
                new[] { -1.2f, 1.2f }, 1.15f, 1.05f, 1.0f, stucco, timber);
            AddWindowedWall(root, "Wall_Right", new Vector3(w * 0.5f - 0.12f, 0.44f, 0f), 90f, d, h, 0.24f,
                new[] { 0f }, 1.5f, 1.05f, 1.0f, stucco, timber);

            // Front porch timber posts & canopy roof
            AddBox(root, "PorchPost_L", new Vector3(-1.9f, 1.65f, -d * 0.5f - 1.65f), new Vector3(0.20f, 2.55f, 0.20f), timber, true);
            AddBox(root, "PorchPost_R", new Vector3(1.9f, 1.65f, -d * 0.5f - 1.65f), new Vector3(0.20f, 2.55f, 0.20f), timber, true);
            AddBox(root, "PorchRoof", new Vector3(0f, 2.98f, -d * 0.5f - 0.95f), new Vector3(4.6f, 0.16f, 2.0f), roof, true);

            // Terracotta hip roof + stone chimney
            AddCustomMesh(root, "HipRoof", BRIslandMaterialsAndMeshes.GetHipRoofMesh(),
                new Vector3(0f, 0.44f + h, 0f), new Vector3(w + 0.95f, 1.85f, d + 0.95f), Quaternion.identity, roof, true);
            AddBox(root, "Chimney", new Vector3(-2.6f, 0.44f + h + 1.15f, 1.3f), new Vector3(0.68f, 1.75f, 0.68f), stone, true);

            // Interior wooden partition & table
            AddBox(root, "IntTable", new Vector3(-2.1f, 0.85f, 1.2f), new Vector3(1.5f, 0.78f, 0.9f), crateMat, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildVillageHouseBPrefab()
        {
            string path = $"{PrefabDir}/BR_VillageHouse_B_CourtyardL.prefab";
            var root = new GameObject("BR_VillageHouse_B_CourtyardL");

            const float w = 9.0f;
            const float d = 7.4f;
            const float h = 3.1f;

            var stone = Mat("StoneWall");
            var ochre = Mat("StuccoOchre");
            var timber = Mat("TimberDark");
            var slate = Mat("RoofSlate");
            var crateMat = Mat("CrateWood");

            // Main foundation + courtyard patio slab
            AddBox(root, "Foundation", new Vector3(0f, 0.20f, 0f), new Vector3(w + 0.4f, 0.40f, d + 0.4f), stone, true);
            AddBox(root, "CourtyardSlab", new Vector3(0f, 0.10f, -d * 0.5f - 1.5f), new Vector3(6.6f, 0.20f, 3.0f), stone, true);
            AddRamp(root, "EntryRamp", new Vector3(0f, 0.40f, -d * 0.5f - 0.1f), new Vector3(0f, 0.18f, -d * 0.5f - 0.9f), 2.0f, stone);

            // Low tactical courtyard stone perimeter wall with wide front opening
            AddBox(root, "CourtyardWall_L", new Vector3(-3.2f, 0.65f, -d * 0.5f - 1.5f), new Vector3(0.32f, 1.1f, 3.0f), stone, true);
            AddBox(root, "CourtyardWall_R", new Vector3(3.2f, 0.65f, -d * 0.5f - 1.5f), new Vector3(0.32f, 1.1f, 3.0f), stone, true);
            AddBox(root, "CourtyardWall_FL", new Vector3(-2.15f, 0.65f, -d * 0.5f - 2.9f), new Vector3(2.1f, 1.1f, 0.32f), stone, true);
            AddBox(root, "CourtyardWall_FR", new Vector3(2.15f, 0.65f, -d * 0.5f - 2.9f), new Vector3(2.1f, 1.1f, 0.32f), stone, true);

            AddCornerColumns(root, w, d, h, 0.40f, 0.28f, timber);

            AddDoorAndWindowWall(root, "Wall_Front", new Vector3(0f, 0.40f, -d * 0.5f + 0.12f), 0f, w, h, 0.24f,
                0f, 1.45f, 2.35f, new[] { -2.6f, 2.6f }, 1.35f, ochre, timber);
            AddDoorAndWindowWall(root, "Wall_Back", new Vector3(0f, 0.40f, d * 0.5f - 0.12f), 0f, w, h, 0.24f,
                -2.2f, 1.35f, 2.30f, new[] { 1.6f }, 1.45f, ochre, timber);
            AddWindowedWall(root, "Wall_Left", new Vector3(-w * 0.5f + 0.12f, 0.40f, 0f), 90f, d, h, 0.24f,
                new[] { -1.5f, 1.5f }, 1.20f, 1.05f, 1.0f, ochre, timber);
            AddWindowedWall(root, "Wall_Right", new Vector3(w * 0.5f - 0.12f, 0.40f, 0f), 90f, d, h, 0.24f,
                new[] { -1.5f, 1.5f }, 1.20f, 1.05f, 1.0f, ochre, timber);

            // Slate-blue dual gable roof silhouette
            AddCustomMesh(root, "SlateRoofMain", BRIslandMaterialsAndMeshes.GetGableRoofMesh(),
                new Vector3(0f, 0.40f + h, 0f), new Vector3(w + 0.9f, 1.9f, d + 0.9f), Quaternion.identity, slate, true);
            AddCustomMesh(root, "SlateRoofCrossWing", BRIslandMaterialsAndMeshes.GetGableRoofMesh(),
                new Vector3(1.6f, 0.40f + h, -0.8f), new Vector3(5.2f, 1.65f, 5.4f), Quaternion.Euler(0f, 90f, 0f), slate, true);

            // Courtyard wooden crate cover
            AddBox(root, "YardCrate", new Vector3(-2.0f, 0.55f, -d * 0.5f - 1.4f), new Vector3(1.0f, 0.72f, 0.9f), crateMat, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildVillageHouseCPrefab()
        {
            string path = $"{PrefabDir}/BR_VillageHouse_C_TwoStory.prefab";
            var root = new GameObject("BR_VillageHouse_C_TwoStory");

            const float w = 8.4f;
            const float d = 7.2f;
            const float f1H = 3.0f;
            const float f2H = 2.75f;
            const float baseTop = 0.36f;
            float f2FloorY = baseTop + f1H;

            var stone = Mat("StoneWall");
            var whitewash = Mat("StuccoWhitewash");
            var timber = Mat("TimberDark");
            var roof = Mat("RoofTerracotta");
            var woodFloor = Mat("DockPlanks");

            // Ground stone plinth + entry ramp
            AddBox(root, "Foundation", new Vector3(0f, 0.18f, 0f), new Vector3(w + 0.4f, baseTop, d + 0.4f), stone, true);
            AddRamp(root, "EntryRamp", new Vector3(-1.4f, baseTop, -d * 0.5f - 0.15f), new Vector3(-1.4f, 0f, -d * 0.5f - 1.0f), 1.8f, stone);

            // Ground floor exterior walls
            AddCornerColumns(root, w, d, f1H + f2H, baseTop, 0.28f, timber);
            AddDoorAndWindowWall(root, "F1_Front", new Vector3(0f, baseTop, -d * 0.5f + 0.12f), 0f, w, f1H, 0.24f,
                -1.4f, 1.40f, 2.35f, new[] { 1.9f }, 1.45f, stone, timber);
            AddDoorAndWindowWall(root, "F1_Back", new Vector3(0f, baseTop, d * 0.5f - 0.12f), 0f, w, f1H, 0.24f,
                -1.4f, 1.35f, 2.30f, new[] { 1.8f }, 1.35f, stone, timber);
            AddWindowedWall(root, "F1_Left", new Vector3(-w * 0.5f + 0.12f, baseTop, 0f), 90f, d, f1H, 0.24f,
                new[] { 0f }, 1.6f, 1.05f, 1.0f, stone, timber);
            AddWindowedWall(root, "F1_Right", new Vector3(w * 0.5f - 0.12f, baseTop, 0f), 90f, d, f1H, 0.24f,
                new[] { 0f }, 1.6f, 1.05f, 1.0f, stone, timber);

            // Interior Wooden Staircase on right side rising from Z = -1.8 up to Z = +2.6 -> upper floor landing!
            AddWalkableStairFlight(root, "InteriorStairs",
                new Vector3(2.65f, baseTop, -1.85f),
                new Vector3(2.65f, f2FloorY + 0.08f, 2.05f),
                1.35f, 11, woodFloor, timber);

            // Second-story wooden floor deck (leaving stairwell cutout on +X / +Z rear right!)
            AddBox(root, "F2_FloorMain", new Vector3(-1.15f, f2FloorY, 0f), new Vector3(5.9f, 0.20f, d - 0.2f), woodFloor, true);
            AddBox(root, "F2_FloorFrontRight", new Vector3(2.90f, f2FloorY, 2.65f), new Vector3(2.25f, 0.20f, 1.75f), woodFloor, true);
            AddBox(root, "F2_FloorBalcony", new Vector3(-1.1f, f2FloorY, -d * 0.5f - 0.85f), new Vector3(5.2f, 0.18f, 1.75f), woodFloor, true);

            // Balcony wooden safety railing
            AddBox(root, "BalconyRail_F", new Vector3(-1.1f, f2FloorY + 0.55f, -d * 0.5f - 1.65f), new Vector3(5.2f, 0.95f, 0.12f), timber, true);
            AddBox(root, "BalconyRail_L", new Vector3(-3.64f, f2FloorY + 0.55f, -d * 0.5f - 0.85f), new Vector3(0.12f, 0.95f, 1.7f), timber, true);
            AddBox(root, "BalconyRail_R", new Vector3(1.44f, f2FloorY + 0.55f, -d * 0.5f - 0.85f), new Vector3(0.12f, 0.95f, 1.7f), timber, true);

            // Second floor whitewashed walls (balcony doorway facing -Z + lookout windows)
            AddDoorAndWindowWall(root, "F2_Front", new Vector3(0f, f2FloorY + 0.10f, -d * 0.5f + 0.12f), 0f, w, f2H, 0.22f,
                -1.1f, 1.45f, 2.25f, new[] { 2.0f }, 1.35f, whitewash, timber);
            AddWindowedWall(root, "F2_Back", new Vector3(0f, f2FloorY + 0.10f, d * 0.5f - 0.12f), 0f, w, f2H, 0.22f,
                new[] { -2.0f, 2.0f }, 1.35f, 1.0f, 0.95f, whitewash, timber);
            AddWindowedWall(root, "F2_Left", new Vector3(-w * 0.5f + 0.12f, f2FloorY + 0.10f, 0f), 90f, d, f2H, 0.22f,
                new[] { -1.3f, 1.3f }, 1.25f, 1.0f, 0.95f, whitewash, timber);
            AddWindowedWall(root, "F2_Right", new Vector3(w * 0.5f - 0.12f, f2FloorY + 0.10f, 0f), 90f, d, f2H, 0.22f,
                new[] { -1.3f, 1.3f }, 1.25f, 1.0f, 0.95f, whitewash, timber);

            // Second floor roof
            AddCustomMesh(root, "F2_Roof", BRIslandMaterialsAndMeshes.GetGableRoofMesh(),
                new Vector3(0f, f2FloorY + 0.10f + f2H, 0f), new Vector3(w + 0.95f, 1.95f, d + 1.15f), Quaternion.identity, roof, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildVillageHouseDPrefab()
        {
            string path = $"{PrefabDir}/BR_VillageHouse_D_StoneShop.prefab";
            var root = new GameObject("BR_VillageHouse_D_StoneShop");

            const float w = 7.8f;
            const float d = 6.4f;
            const float h = 3.05f;

            var stone = Mat("StoneWall");
            var whitewash = Mat("StuccoWhitewash");
            var timber = Mat("TimberDark");
            var greenRoof = Mat("RoofGreenMetal");
            var crateMat = Mat("CrateWood");
            var barrelMat = Mat("BarrelRed");

            AddBox(root, "Foundation", new Vector3(0f, 0.20f, 0f), new Vector3(w + 0.4f, 0.40f, d + 0.4f), stone, true);
            AddRamp(root, "ShopRamp", new Vector3(0f, 0.38f, -d * 0.5f - 0.15f), new Vector3(0f, 0f, -d * 0.5f - 1.05f), 2.4f, stone);

            AddCornerColumns(root, w, d, h, 0.40f, 0.26f, stone);

            // Wide shopfront opening + window, stone & whitewash walls
            AddDoorAndWindowWall(root, "Wall_Front", new Vector3(0f, 0.40f, -d * 0.5f + 0.12f), 0f, w, h, 0.24f,
                -0.6f, 2.0f, 2.38f, new[] { 2.2f }, 1.55f, stone, timber);
            AddWindowedWall(root, "Wall_Back", new Vector3(0f, 0.40f, d * 0.5f - 0.12f), 0f, w, h, 0.24f,
                new[] { -1.9f, 1.9f }, 1.35f, 1.05f, 1.0f, whitewash, timber);
            AddWindowedWall(root, "Wall_Left", new Vector3(-w * 0.5f + 0.12f, 0.40f, 0f), 90f, d, h, 0.24f,
                new[] { 0f }, 1.55f, 1.05f, 1.0f, whitewash, timber);
            AddDoorAndWindowWall(root, "Wall_Right", new Vector3(w * 0.5f - 0.12f, 0.40f, 0f), 90f, d, h, 0.24f,
                0.8f, 1.30f, 2.25f, new[] { -1.6f }, 1.25f, stone, timber);

            // Veranda sloped corrugated metal canopy over shop front
            var veranda = new GameObject("FrontVerandaRoof");
            veranda.transform.SetParent(root.transform, false);
            veranda.transform.localPosition = new Vector3(0f, 2.95f, -d * 0.5f - 0.92f);
            veranda.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            veranda.transform.localScale = new Vector3(w + 0.3f, 0.12f, 2.15f);
            veranda.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            veranda.AddComponent<MeshRenderer>().sharedMaterial = greenRoof;
            veranda.AddComponent<BoxCollider>();

            AddBox(root, "VerandaPost_L", new Vector3(-3.3f, 1.48f, -d * 0.5f - 1.75f), new Vector3(0.20f, 2.7f, 0.20f), timber, true);
            AddBox(root, "VerandaPost_R", new Vector3(3.3f, 1.48f, -d * 0.5f - 1.75f), new Vector3(0.20f, 2.7f, 0.20f), timber, true);

            // Roof
            AddCustomMesh(root, "ShopRoof", BRIslandMaterialsAndMeshes.GetHipRoofMesh(),
                new Vector3(0f, 0.40f + h, 0f), new Vector3(w + 0.9f, 1.6f, d + 0.9f), Quaternion.identity, greenRoof, true);

            // Interior shop counter + exterior supply barrels/crates
            AddBox(root, "ShopCounter", new Vector3(1.5f, 0.85f, 1.2f), new Vector3(2.4f, 0.95f, 0.75f), timber, true);
            AddCrateCluster(root, "ShopCrates", new Vector3(-2.4f, 0.0f, -d * 0.5f - 1.05f), crateMat, stone);
            AddFuelDrumPair(root, "ShopBarrels", new Vector3(2.6f, 0.0f, -d * 0.5f - 1.10f), barrelMat, timber);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // C. RADAR HILLS — SOUTHWEST / CENTRAL-LEFT
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildRadarInstallationPrefab()
        {
            string path = $"{PrefabDir}/BR_RadarInstallation.prefab";
            var root = new GameObject("BR_RadarInstallation");

            var concrete = Mat("ConcretePad");
            var radarSteel = Mat("RadarSteel");
            var darkSteel = Mat("DarkSteel");
            var dishMat = Mat("RadarDish");
            var olive = Mat("MilOlive");
            var glowGreen = Mat("EmissiveGreen");
            var glowAmber = Mat("EmissiveAmber");

            // Concrete pad + perimeter curb + entry ramp
            AddBox(root, "RadarPad", new Vector3(0f, 0.14f, 0f), new Vector3(10.6f, 0.28f, 10.6f), concrete, true);
            AddRamp(root, "PadRamp", new Vector3(0f, 0.27f, -5.3f), new Vector3(0f, 0f, -6.3f), 3.0f, concrete);

            // Perimeter safety bollards around concrete pad
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                if (Mathf.Abs(x) < 2 && Mathf.Abs(z) < 2) continue;
                if (z == -2 && Mathf.Abs(x) <= 1) continue;
                AddCustomMesh(root, $"Bollard_{x}_{z}", CylMesh,
                    new Vector3(x * 2.4f, 0.65f, z * 2.4f), new Vector3(0.16f, 0.85f, 0.16f), Quaternion.identity, darkSteel, true);
            }

            // 4-legged heavy lattice steel support tower (tapering slightly inward toward platform Y = 4.4m)
            const float botSpan = 3.4f;
            const float topSpan = 2.1f;
            const float platY = 4.4f;
            Vector3[] botPts = { new(-botSpan * 0.5f, 0.28f, -botSpan * 0.5f), new(botSpan * 0.5f, 0.28f, -botSpan * 0.5f), new(-botSpan * 0.5f, 0.28f, botSpan * 0.5f), new(botSpan * 0.5f, 0.28f, botSpan * 0.5f) };
            Vector3[] topPts = { new(-topSpan * 0.5f, platY, -topSpan * 0.5f), new(topSpan * 0.5f, platY, -topSpan * 0.5f), new(-topSpan * 0.5f, platY, topSpan * 0.5f), new(topSpan * 0.5f, platY, topSpan * 0.5f) };

            for (int i = 0; i < 4; i++)
            {
                AddBox(root, "FootPad_" + i, botPts[i] + Vector3.up * 0.15f, new Vector3(0.55f, 0.30f, 0.55f), concrete, true);
                AddDiagonalBrace(root, "LatticeLeg_" + i, botPts[i], topPts[i], 0.22f, radarSteel);
            }

            // Horizontal & X cross-bracing on all 4 faces
            int[][] faceEdges = { new[] { 0, 1 }, new[] { 1, 3 }, new[] { 3, 2 }, new[] { 2, 0 } };
            for (int f = 0; f < 4; f++)
            {
                int a = faceEdges[f][0], b = faceEdges[f][1];
                Vector3 ma = Vector3.Lerp(botPts[a], topPts[a], 0.5f);
                Vector3 mb = Vector3.Lerp(botPts[b], topPts[b], 0.5f);
                AddDiagonalBrace(root, $"Girt_{f}", ma, mb, 0.13f, radarSteel);
                AddDiagonalBrace(root, $"DiagLow_{f}", botPts[a], mb, 0.11f, radarSteel);
                AddDiagonalBrace(root, $"DiagHigh_{f}", ma, topPts[b], 0.11f, radarSteel);
            }

            // Walkable steel access stair up to mid maintenance deck + ladder extension to top platform
            AddWalkableStairFlight(root, "RadarStair",
                new Vector3(2.85f, 0.28f, -1.5f),
                new Vector3(1.85f, 2.35f, 1.5f),
                0.95f, 9, darkSteel, radarSteel);

            // Top turntable platform deck + safety perimeter railings
            AddBox(root, "RadarPlatform", new Vector3(0f, platY, 0f), new Vector3(3.1f, 0.22f, 3.1f), darkSteel, true);
            AddBox(root, "PlatRail_N", new Vector3(0f, platY + 0.55f, 1.48f), new Vector3(3.0f, 0.9f, 0.08f), radarSteel, true);
            AddBox(root, "PlatRail_S", new Vector3(0f, platY + 0.55f, -1.48f), new Vector3(3.0f, 0.9f, 0.08f), radarSteel, true);
            AddBox(root, "PlatRail_W", new Vector3(-1.48f, platY + 0.55f, 0f), new Vector3(0.08f, 0.9f, 3.0f), radarSteel, true);
            AddBox(root, "PlatRail_E", new Vector3(1.48f, platY + 0.55f, 0f), new Vector3(0.08f, 0.9f, 3.0f), radarSteel, true);

            // Rotating Azimuth Turntable Pedestal + Tilted Parabolic Dish + Feed Horn Tripod
            AddCustomMesh(root, "TurntableHub", CylMesh, new Vector3(0f, platY + 0.85f, 0f), new Vector3(1.15f, 1.45f, 1.15f), Quaternion.identity, darkSteel, true);
            AddBox(root, "ElevationYoke", new Vector3(0f, platY + 1.85f, 0f), new Vector3(1.35f, 0.85f, 0.85f), radarSteel, true);

            var dishMount = new GameObject("RadarDishAssembly");
            dishMount.transform.SetParent(root.transform, false);
            dishMount.transform.localPosition = new Vector3(0f, platY + 2.45f, 0.35f);
            dishMount.transform.localRotation = Quaternion.Euler(-28f, 18f, 0f); // aimed skyward toward NE island center

            AddCustomMesh(dishMount, "ParabolicDish", BRIslandMaterialsAndMeshes.GetParabolicDishMesh(),
                Vector3.zero, new Vector3(4.8f, 4.8f, 4.8f), Quaternion.identity, dishMat, true);
            AddBox(dishMount, "DishBackingRing", new Vector3(0f, 0f, -0.18f), new Vector3(1.8f, 1.8f, 0.28f), darkSteel, false);

            // 3-leg Feed Horn Receiver Tripod extending out into dish focal point
            Vector3 focalPt = new Vector3(0f, 0f, 2.05f);
            for (int leg = 0; leg < 3; leg++)
            {
                float ang = (leg * 120f + 30f) * Mathf.Deg2Rad;
                Vector3 rim = new Vector3(Mathf.Cos(ang) * 1.65f, Mathf.Sin(ang) * 1.65f, 0.45f);
                AddDiagonalBrace(dishMount, "FeedStrut_" + leg, rim, focalPt, 0.08f, darkSteel);
            }
            AddCustomMesh(dishMount, "FeedHornReceiver", CylMesh, focalPt, new Vector3(0.38f, 0.55f, 0.38f), Quaternion.Euler(90f, 0f, 0f), darkSteel, false);
            AddBox(dishMount, "DishBeacon", new Vector3(0f, 2.42f, 1.0f), new Vector3(0.16f, 0.22f, 0.16f), glowAmber, false);

            // Compact Armored Equipment / Generator Area on Pad corner (NO extra unnecessary building)
            AddBox(root, "EquipmentCabinet_A", new Vector3(-3.3f, 0.28f + 1.05f, 2.8f), new Vector3(1.8f, 2.1f, 1.3f), olive, true);
            AddBox(root, "EquipmentCabinet_B", new Vector3(-3.3f, 0.28f + 0.85f, 1.1f), new Vector3(1.4f, 1.7f, 1.2f), darkSteel, true);
            AddBox(root, "TelemetryScreen", new Vector3(-2.38f, 1.62f, 2.8f), new Vector3(0.06f, 0.48f, 0.65f), glowGreen, false);
            AddBox(root, "PowerConduit", new Vector3(-1.9f, 0.34f, 1.8f), new Vector3(2.4f, 0.12f, 0.25f), darkSteel, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // D. HARBOR — SOUTHEAST (WAREHOUSE, DOCK, CONTAINERS, BOAT)
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildHarborWarehousePrefab()
        {
            string path = $"{PrefabDir}/BR_HarborWarehouse.prefab";
            var root = new GameObject("BR_HarborWarehouse");

            const float w = 12.6f;
            const float d = 15.6f;
            const float h = 4.6f;
            const float doorHalf = 1.9f; // 3.8m open roll-up bay door

            var concrete = Mat("ConcretePad");
            var wallMat = Mat("WarehouseWall");
            var roofMat = Mat("HangarRoof");
            var darkSteel = Mat("DarkSteel");
            var crateMat = Mat("CrateWood");
            var hazard = Mat("HazardYellow");

            AddBox(root, "WarehouseFloor", new Vector3(0f, 0.16f, 0f), new Vector3(w + 0.6f, 0.32f, d + 0.6f), concrete, true);
            AddRamp(root, "BayRamp_F", new Vector3(0f, 0.31f, -d * 0.5f - 0.2f), new Vector3(0f, 0f, -d * 0.5f - 1.3f), 4.2f, concrete);
            AddRamp(root, "BayRamp_B", new Vector3(0f, 0.31f, d * 0.5f + 0.2f), new Vector3(0f, 0f, d * 0.5f + 1.3f), 4.2f, concrete);

            AddCornerColumns(root, w, d, h, 0.32f, 0.30f, darkSteel);

            // Side corrugated walls with upper clerestory industrial windows + side pedestrian door on -X
            AddDoorAndWindowWall(root, "SideWall_Left", new Vector3(-w * 0.5f + 0.14f, 0.32f, 0f), 90f, d, h, 0.26f,
                -3.5f, 1.35f, 2.35f, new[] { 0.5f, 4.2f }, 2.2f, wallMat, darkSteel);
            AddWindowedWall(root, "SideWall_Right", new Vector3(w * 0.5f - 0.14f, 0.32f, 0f), 90f, d, h, 0.26f,
                new[] { -4.2f, 0f, 4.2f }, 2.2f, 2.3f, 0.9f, wallMat, darkSteel);

            // Front & Rear large open freight bay doors with rolled-up shutter boxes above lintel
            for (int end = -1; end <= 1; end += 2)
            {
                float ez = end * (d * 0.5f - 0.14f);
                float pierW = w * 0.5f - doorHalf;
                for (int s = -1; s <= 1; s += 2)
                    AddBox(root, $"Pier_{end}_{s}", new Vector3(s * (doorHalf + pierW * 0.5f), 0.32f + h * 0.5f, ez), new Vector3(pierW, h, 0.28f), wallMat, true);

                AddBox(root, "Header_" + end, new Vector3(0f, 0.32f + 3.45f + (h - 3.45f) * 0.5f, ez), new Vector3(doorHalf * 2f + 0.2f, h - 3.45f, 0.28f), wallMat, true);
                AddBox(root, "ShutterRoll_" + end, new Vector3(0f, 0.32f + 3.55f, ez + end * 0.22f), new Vector3(doorHalf * 2f + 0.3f, 0.48f, 0.42f), hazard, true);
            }

            // Overhanging Industrial Truss Gable Roof + exposed steel roof trusses inside
            AddCustomMesh(root, "WarehouseRoof", BRIslandMaterialsAndMeshes.GetGableRoofMesh(),
                new Vector3(0f, 0.32f + h, 0f), new Vector3(w + 0.9f, 2.15f, d + 0.9f), Quaternion.identity, roofMat, true);
            for (int i = -2; i <= 2; i++)
                AddBox(root, "RoofTrussTie_" + i, new Vector3(0f, 0.32f + h - 0.12f, i * 3.2f), new Vector3(w - 0.5f, 0.22f, 0.20f), darkSteel, false);

            // Interior wooden pallets & cargo shelving stacks for harbor warehouse cover
            AddCrateCluster(root, "WhCrates_A", new Vector3(-4.0f, 0.32f, 2.4f), crateMat, darkSteel);
            AddCrateCluster(root, "WhCrates_B", new Vector3(4.1f, 0.32f, -2.5f), crateMat, darkSteel);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildHarborDockPrefab()
        {
            string path = $"{PrefabDir}/BR_HarborDock.prefab";
            var root = new GameObject("BR_HarborDock");

            const float w = 6.2f;
            const float len = 14.8f; // Local +Z extends from land (z = -len/2) out over water (z = +len/2)

            var planks = Mat("DockPlanks");
            var timber = Mat("TimberDark");
            var darkSteel = Mat("DarkSteel");
            var crateMat = Mat("CrateWood");

            // Main walkable timber plank deck + thick cross stringers underneath
            AddBox(root, "DockDeck", new Vector3(0f, 0f, 0f), new Vector3(w, 0.28f, len), planks, true);
            AddBox(root, "Curb_L", new Vector3(-w * 0.5f + 0.14f, 0.20f, 0f), new Vector3(0.24f, 0.18f, len), timber, true);
            AddBox(root, "Curb_R", new Vector3(w * 0.5f - 0.14f, 0.20f, 0f), new Vector3(0.24f, 0.18f, len), timber, true);
            AddBox(root, "Curb_End", new Vector3(0f, 0.20f, len * 0.5f - 0.14f), new Vector3(w, 0.18f, 0.24f), timber, true);

            // Heavy timber pilings extending well down into ocean floor
            for (int row = -2; row <= 3; row++)
            {
                float pz = row * 2.6f - 0.8f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float px = s * (w * 0.5f - 0.28f);
                    AddCustomMesh(root, $"Piling_{row}_{s}", CylMesh,
                        new Vector3(px, -1.6f, pz), new Vector3(0.36f, 4.4f, 0.36f), Quaternion.identity, timber, true);
                }
            }

            // Mooring cleats / bollards along dock edges
            for (int b = -1; b <= 2; b++)
            {
                AddCustomMesh(root, "Bollard_L_" + b, CylMesh,
                    new Vector3(-w * 0.5f + 0.35f, 0.42f, b * 3.4f), new Vector3(0.24f, 0.52f, 0.24f), Quaternion.identity, darkSteel, true);
                AddCustomMesh(root, "Bollard_R_" + b, CylMesh,
                    new Vector3(w * 0.5f - 0.35f, 0.42f, b * 3.4f), new Vector3(0.24f, 0.52f, 0.24f), Quaternion.identity, darkSteel, true);
            }

            // Harbor deck cargo crates for tactical dock cover
            AddCrateCluster(root, "DockCargo", new Vector3(1.65f, 0.14f, 2.2f), crateMat, timber);

            // Metal safety stanchions & double guardrails along the 3 water-facing dock edges
            // + tall invisible water-edge blockers so players fight on the dock without falling in water
            var radarSteel = Mat("RadarSteel");
            for (int r = 0; r <= 5; r++)
            {
                float rz = -3.4f + r * 2.15f;
                AddCustomMesh(root, "DockPost_L_" + r, CylMesh, new Vector3(-w * 0.5f + 0.12f, 0.58f, rz), new Vector3(0.09f, 0.96f, 0.09f), Quaternion.identity, darkSteel, false);
                AddCustomMesh(root, "DockPost_R_" + r, CylMesh, new Vector3(w * 0.5f - 0.12f, 0.58f, rz), new Vector3(0.09f, 0.96f, 0.09f), Quaternion.identity, darkSteel, false);
            }
            for (int e = 1; e <= 3; e++)
            {
                float ex = Mathf.Lerp(-w * 0.5f + 0.12f, w * 0.5f - 0.12f, e / 4f);
                AddCustomMesh(root, "DockPost_End_" + e, CylMesh, new Vector3(ex, 0.58f, len * 0.5f - 0.12f), new Vector3(0.09f, 0.96f, 0.09f), Quaternion.identity, darkSteel, false);
            }
            AddBox(root, "DockRailTop_L", new Vector3(-w * 0.5f + 0.12f, 1.02f, 1.98f), new Vector3(0.08f, 0.08f, len - 3.9f), radarSteel, false);
            AddBox(root, "DockRailMid_L", new Vector3(-w * 0.5f + 0.12f, 0.62f, 1.98f), new Vector3(0.07f, 0.06f, len - 3.9f), darkSteel, false);
            AddBox(root, "DockRailTop_R", new Vector3(w * 0.5f - 0.12f, 1.02f, 1.98f), new Vector3(0.08f, 0.08f, len - 3.9f), radarSteel, false);
            AddBox(root, "DockRailMid_R", new Vector3(w * 0.5f - 0.12f, 0.62f, 1.98f), new Vector3(0.07f, 0.06f, len - 3.9f), darkSteel, false);
            AddBox(root, "DockRailTop_End", new Vector3(0f, 1.02f, len * 0.5f - 0.12f), new Vector3(w - 0.18f, 0.08f, 0.08f), radarSteel, false);
            AddBox(root, "DockRailMid_End", new Vector3(0f, 0.62f, len * 0.5f - 0.12f), new Vector3(w - 0.18f, 0.06f, 0.07f), darkSteel, false);

            AddInvisibleBarrier(root, "DockWaterGuard_L", new Vector3(-w * 0.5f + 0.04f, 4.2f, 1.5f), new Vector3(0.24f, 9.0f, len - 2.8f));
            AddInvisibleBarrier(root, "DockWaterGuard_R", new Vector3(w * 0.5f - 0.04f, 4.2f, 1.5f), new Vector3(0.24f, 9.0f, len - 2.8f));
            AddInvisibleBarrier(root, "DockWaterGuard_End", new Vector3(0f, 4.2f, len * 0.5f - 0.04f), new Vector3(w, 9.0f, 0.24f));

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildHarborContainerPrefab(string prefabName, string wallMatKey, bool openEnds)
        {
            string path = $"{PrefabDir}/{prefabName}.prefab";
            var root = new GameObject(prefabName);

            const float w = 2.48f;
            const float h = 2.62f;
            const float l = 6.10f;

            var wallMat = Mat(wallMatKey);
            var darkSteel = Mat("DarkSteel");
            var floorMat = Mat("DockPlanks");

            // Structural frame + floor + roof + side corrugated walls
            AddBox(root, "Floor", new Vector3(0f, 0.08f, 0f), new Vector3(w, 0.16f, l), floorMat, true);
            AddBox(root, "Roof", new Vector3(0f, h - 0.07f, 0f), new Vector3(w, 0.14f, l), wallMat, true);
            AddBox(root, "Side_L", new Vector3(-w * 0.5f + 0.07f, h * 0.5f, 0f), new Vector3(0.14f, h, l), wallMat, true);
            AddBox(root, "Side_R", new Vector3(w * 0.5f - 0.07f, h * 0.5f, 0f), new Vector3(0.14f, h, l), wallMat, true);

            // Corner steel posts & top rails
            AddCornerColumns(root, w + 0.02f, l + 0.02f, h, 0f, 0.18f, darkSteel);

            if (!openEnds)
            {
                AddBox(root, "EndFront", new Vector3(0f, h * 0.5f, -l * 0.5f + 0.07f), new Vector3(w - 0.16f, h - 0.14f, 0.14f), wallMat, true);
                AddBox(root, "EndBack", new Vector3(0f, h * 0.5f, l * 0.5f - 0.07f), new Vector3(w - 0.16f, h - 0.14f, 0.14f), wallMat, true);
                AddBox(root, "LockBar_A", new Vector3(-0.35f, h * 0.5f, -l * 0.5f - 0.03f), new Vector3(0.06f, h - 0.3f, 0.06f), darkSteel, false);
                AddBox(root, "LockBar_B", new Vector3(0.35f, h * 0.5f, -l * 0.5f - 0.03f), new Vector3(0.06f, h - 0.3f, 0.06f), darkSteel, false);
            }
            else
            {
                // Swung-open doors folded back against sides for playable walk-through tunnel cover
                for (int end = -1; end <= 1; end += 2)
                for (int s = -1; s <= 1; s += 2)
                {
                    AddBox(root, $"OpenDoor_{end}_{s}",
                        new Vector3(s * (w * 0.5f + 0.08f), h * 0.5f, end * (l * 0.5f - 0.65f)),
                        new Vector3(0.10f, h - 0.20f, 1.15f), wallMat, true);
                }
            }

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildHarborBoatPrefab()
        {
            string path = $"{PrefabDir}/BR_HarborBoat.prefab";
            var root = new GameObject("BR_HarborBoat");

            var hullMat = Mat("BoatHull");
            var trimMat = Mat("BoatTrim");
            var woodMat = Mat("DockPlanks");
            var darkSteel = Mat("DarkSteel");
            var glassMat = Mat("GlassPane");

            // Modular small coastal patrol/fishing skiff (~6.2m length)
            AddBox(root, "HullMain", new Vector3(0f, 0.25f, -0.35f), new Vector3(2.25f, 0.72f, 4.3f), hullMat, true);
            AddBox(root, "HullTrim", new Vector3(0f, 0.52f, -0.35f), new Vector3(2.32f, 0.16f, 4.35f), trimMat, false);

            // Tapered bow nose
            var bow = new GameObject("Bow");
            bow.transform.SetParent(root.transform, false);
            bow.transform.localPosition = new Vector3(0f, 0.30f, 2.25f);
            bow.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            bow.transform.localScale = new Vector3(1.60f, 0.72f, 1.60f);
            bow.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            bow.AddComponent<MeshRenderer>().sharedMaterial = hullMat;
            bow.AddComponent<BoxCollider>();

            // Inner wooden deck + bench seats + gunwales
            AddBox(root, "Deck", new Vector3(0f, 0.42f, -0.2f), new Vector3(1.85f, 0.12f, 3.8f), woodMat, true);
            AddBox(root, "Seat_Bow", new Vector3(0f, 0.58f, 1.25f), new Vector3(1.65f, 0.14f, 0.52f), woodMat, false);
            AddBox(root, "Seat_Stern", new Vector3(0f, 0.58f, -1.95f), new Vector3(1.85f, 0.14f, 0.52f), woodMat, false);

            // Center helm console + windshield + outboard motor at stern
            AddBox(root, "HelmConsole", new Vector3(0f, 0.92f, -0.15f), new Vector3(0.95f, 0.95f, 0.72f), trimMat, true);
            var shield = new GameObject("Windshield");
            shield.transform.SetParent(root.transform, false);
            shield.transform.localPosition = new Vector3(0f, 1.56f, 0.12f);
            shield.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            shield.transform.localScale = new Vector3(0.92f, 0.52f, 0.06f);
            shield.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            shield.AddComponent<MeshRenderer>().sharedMaterial = glassMat;

            AddBox(root, "OutboardEngine", new Vector3(0f, 0.48f, -2.68f), new Vector3(0.48f, 0.85f, 0.55f), darkSteel, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // E. CENTRAL ISLAND ARENA (WOODEN HUT & NATURAL BOULDERS)
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildCentralWoodenHutPrefab()
        {
            string path = $"{PrefabDir}/BR_CentralWoodenHut.prefab";
            var root = new GameObject("BR_CentralWoodenHut");

            const float w = 6.4f;
            const float d = 5.4f;
            const float h = 2.95f;
            const float baseTop = 0.30f;

            var stone = Mat("StoneWall");
            var planks = Mat("DockPlanks");
            var timber = Mat("TimberDark");
            var roofMat = Mat("RoofTerracotta");
            var crateMat = Mat("CrateWood");

            // Raised timber deck & stone foundation + accessible front/back entry ramps
            AddBox(root, "FoundationStone", new Vector3(0f, baseTop * 0.5f, 0f), new Vector3(w + 0.35f, baseTop, d + 0.35f), stone, true);
            AddBox(root, "PorchDeck", new Vector3(0f, 0.14f, -d * 0.5f - 0.82f), new Vector3(4.0f, 0.28f, 1.55f), planks, true);
            AddRamp(root, "FrontRamp", new Vector3(0f, baseTop - 0.02f, -d * 0.5f - 1.56f), new Vector3(0f, 0f, -d * 0.5f - 2.35f), 2.1f, planks);
            AddRamp(root, "BackRamp", new Vector3(0f, baseTop - 0.02f, d * 0.5f + 0.14f), new Vector3(0f, 0f, d * 0.5f + 0.95f), 1.9f, planks);

            // Heavy vertical corner timber posts & top fascia framing
            AddCornerColumns(root, w, d, h, baseTop, 0.28f, timber);

            // Accessible wooden plank walls with front/back doorways + 3 framed windows
            AddDoorAndWindowWall(root, "Wall_Front", new Vector3(0f, baseTop, -d * 0.5f + 0.12f), 0f, w, h, 0.22f,
                -0.8f, 1.50f, 2.35f, new[] { 1.75f }, 1.25f, planks, timber);
            AddDoorAndWindowWall(root, "Wall_Back", new Vector3(0f, baseTop, d * 0.5f - 0.12f), 0f, w, h, 0.22f,
                0.8f, 1.45f, 2.35f, new[] { -1.75f }, 1.25f, planks, timber);
            AddWindowedWall(root, "Wall_Left", new Vector3(-w * 0.5f + 0.12f, baseTop, 0f), 90f, d, h, 0.22f,
                new[] { 0f }, 1.45f, 1.05f, 1.0f, planks, timber);
            AddWindowedWall(root, "Wall_Right", new Vector3(w * 0.5f - 0.12f, baseTop, 0f), 90f, d, h, 0.22f,
                new[] { 0f }, 1.45f, 1.05f, 1.0f, planks, timber);

            // Front timber veranda posts & sloped canopy awning
            AddBox(root, "PorchPost_L", new Vector3(-1.75f, 1.52f, -d * 0.5f - 1.42f), new Vector3(0.20f, 2.55f, 0.20f), timber, true);
            AddBox(root, "PorchPost_R", new Vector3(1.75f, 1.52f, -d * 0.5f - 1.42f), new Vector3(0.20f, 2.55f, 0.20f), timber, true);
            var awning = new GameObject("PorchAwning");
            awning.transform.SetParent(root.transform, false);
            awning.transform.localPosition = new Vector3(0f, 2.78f, -d * 0.5f - 0.82f);
            awning.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            awning.transform.localScale = new Vector3(4.3f, 0.12f, 1.85f);
            awning.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            awning.AddComponent<MeshRenderer>().sharedMaterial = roofMat;
            awning.AddComponent<BoxCollider>();

            // Overhanging tiled hip roof + timber ridge beam
            AddCustomMesh(root, "HutRoof", BRIslandMaterialsAndMeshes.GetHipRoofMesh(),
                new Vector3(0f, baseTop + h, 0f), new Vector3(w + 0.95f, 1.65f, d + 0.95f), Quaternion.identity, roofMat, true);

            // Corner interior crate/table cover leaving center clear for FPS/TPS walk-through
            AddBox(root, "HutInteriorBench", new Vector3(-2.15f, baseTop + 0.40f, 1.65f), new Vector3(1.25f, 0.80f, 0.85f), crateMat, true);
            AddBox(root, "PorchCrate", new Vector3(1.55f, 0.62f, -d * 0.5f - 0.85f), new Vector3(0.75f, 0.70f, 0.75f), crateMat, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildCentralLargeRockPrefab(int variant)
        {
            string path = $"{PrefabDir}/BR_CentralRock_{variant}.prefab";
            var root = new GameObject($"BR_CentralRock_{variant}");

            var rockMat = Mat("CoastalRock");
            var mainMesh = BRIslandMaterialsAndMeshes.GetLargeNaturalRockMesh(variant % 3);
            var sideMesh = BRIslandMaterialsAndMeshes.GetLargeNaturalRockMesh((variant + 1) % 3);

            // Main sculpted granite boulder outcrop
            AddCustomMesh(root, "MainBoulder", mainMesh, new Vector3(0f, 0.92f, 0f), new Vector3(3.9f, 2.45f, 3.3f), Quaternion.Euler(0f, variant * 42f, 0f), rockMat, true);
            // Secondary buttress shoulder rock so silhouette reads as an authentic multi-boulder outcrop
            AddCustomMesh(root, "ShoulderBoulder", sideMesh, new Vector3(-1.45f, 0.55f, 0.85f), new Vector3(2.2f, 1.55f, 2.0f), Quaternion.Euler(8f, variant * 75f + 30f, -6f), rockMat, true);
            AddCustomMesh(root, "LowAnchorRock", sideMesh, new Vector3(1.35f, 0.35f, -0.75f), new Vector3(1.65f, 1.05f, 1.55f), Quaternion.Euler(-4f, variant * 31f + 90f, 5f), rockMat, true);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // F. REALISTIC PERIMETER FENCING, GATES & SAFETY RAILINGS
        // ═════════════════════════════════════════════════════════════════
        public static GameObject BuildMilSecurityFencePrefab()
        {
            string path = $"{PrefabDir}/BR_Fence_MilSecurity.prefab";
            var root = new GameObject("BR_Fence_MilSecurity");

            const float len = 4.8f;
            const float h = 2.05f;
            var concrete = Mat("Concrete");
            var darkSteel = Mat("DarkSteel");
            var olive = Mat("MilOlive");

            // Concrete base footing curb
            AddBox(root, "CurbBase", new Vector3(0f, 0.11f, 0f), new Vector3(len + 0.12f, 0.22f, 0.24f), concrete, true);

            // 3 Flanged steel upright H-posts + angled security top extension arms
            for (int p = -1; p <= 1; p++)
            {
                float px = p * (len * 0.5f - 0.06f);
                AddBox(root, "Post_" + p, new Vector3(px, 0.22f + h * 0.5f, 0f), new Vector3(0.13f, h, 0.13f), darkSteel, true);
                AddBox(root, "PostBase_" + p, new Vector3(px, 0.24f, 0f), new Vector3(0.22f, 0.06f, 0.22f), darkSteel, false);
                var arm = new GameObject("TopArm_" + p);
                arm.transform.SetParent(root.transform, false);
                arm.transform.localPosition = new Vector3(px, 0.22f + h + 0.16f, -0.10f);
                arm.transform.localRotation = Quaternion.Euler(-32f, 0f, 0f);
                arm.transform.localScale = new Vector3(0.08f, 0.38f, 0.08f);
                arm.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
                arm.AddComponent<MeshRenderer>().sharedMaterial = darkSteel;
            }

            // Horizontal structural top/mid/bottom rails
            AddBox(root, "Rail_Bot", new Vector3(0f, 0.34f, 0f), new Vector3(len, 0.08f, 0.08f), olive, false);
            AddBox(root, "Rail_Mid", new Vector3(0f, 1.20f, 0f), new Vector3(len, 0.08f, 0.08f), olive, false);
            AddBox(root, "Rail_Top", new Vector3(0f, 0.22f + h - 0.08f, 0f), new Vector3(len, 0.09f, 0.09f), darkSteel, false);
            // Upper strand tension bar
            AddBox(root, "TensionBar", new Vector3(0f, 0.22f + h + 0.28f, -0.19f), new Vector3(len + 0.04f, 0.05f, 0.05f), darkSteel, false);

            // Open vertical security pickets (visible gaps so shots/sightlines pass visually clean while barrier collider blocks players)
            for (int i = -7; i <= 7; i++)
            {
                if (i == 0 || i == -7 || i == 7) continue;
                AddBox(root, "Picket_" + i, new Vector3(i * 0.31f, 0.22f + h * 0.5f, 0f), new Vector3(0.045f, h - 0.12f, 0.045f), darkSteel, false);
            }

            // Single clean perimeter physical collider across the panel
            AddInvisibleBarrier(root, "FenceCollider", new Vector3(0f, 1.25f, 0f), new Vector3(len, 2.25f, 0.24f));

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildMilGatePrefab()
        {
            string path = $"{PrefabDir}/BR_Fence_MilGate.prefab";
            var root = new GameObject("BR_Fence_MilGate");

            const float clearHalf = 2.25f; // 4.5m unobstructed drive-through/walk-through bay
            const float postH = 3.25f;
            var concrete = Mat("Concrete");
            var darkSteel = Mat("DarkSteel");
            var olive = Mat("MilOlive");
            var hazard = Mat("HazardYellow");

            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (clearHalf + 0.30f);
                AddBox(root, "GatePier_" + s, new Vector3(x, 0.45f, 0f), new Vector3(0.55f, 0.90f, 0.55f), concrete, true);
                AddBox(root, "GateColumn_" + s, new Vector3(x, postH * 0.5f, 0f), new Vector3(0.28f, postH, 0.28f), darkSteel, true);

                // Swung-open security gate leaf tucked outward cleanly out of doorway bay
                var leaf = new GameObject("GateLeaf_" + s);
                leaf.transform.SetParent(root.transform, false);
                leaf.transform.localPosition = new Vector3(s * (clearHalf + 0.15f), 1.10f, 1.05f);
                leaf.transform.localRotation = Quaternion.Euler(0f, s * 78f, 0f);
                AddBox(leaf, "LeafFrameTop", new Vector3(0f, 0.85f, 0f), new Vector3(2.05f, 0.09f, 0.08f), olive, true);
                AddBox(leaf, "LeafFrameBot", new Vector3(0f, -0.78f, 0f), new Vector3(2.05f, 0.09f, 0.08f), olive, true);
                for (int r = -3; r <= 3; r++)
                    AddBox(leaf, "LeafBar_" + r, new Vector3(r * 0.28f, 0.03f, 0f), new Vector3(0.05f, 1.60f, 0.05f), darkSteel, false);
            }

            // Overhead clearance steel gantry header (Y = 3.30m — well clear of TPS camera & jumping players)
            AddBox(root, "GateHeader", new Vector3(0f, postH + 0.12f, 0f), new Vector3(clearHalf * 2f + 0.95f, 0.26f, 0.32f), darkSteel, true);
            AddBox(root, "GateSignPlate", new Vector3(0f, postH + 0.12f, -0.18f), new Vector3(2.6f, 0.34f, 0.06f), hazard, false);

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildWoodPostRailFencePrefab(string prefabName, bool withWalkGap)
        {
            string path = $"{PrefabDir}/{prefabName}.prefab";
            var root = new GameObject(prefabName);

            const float len = 4.4f;
            const float h = 1.08f;
            var timber = Mat("TimberDark");
            var planks = Mat("DockPlanks");

            void BuildSpan(float xStart, float xEnd, string tag)
            {
                float spanW = xEnd - xStart;
                float cx = (xStart + xEnd) * 0.5f;
                // Two end posts
                AddBox(root, $"PostA_{tag}", new Vector3(xStart + 0.08f, h * 0.5f, 0f), new Vector3(0.16f, h, 0.16f), timber, true);
                AddBox(root, $"PostB_{tag}", new Vector3(xEnd - 0.08f, h * 0.5f, 0f), new Vector3(0.16f, h, 0.16f), timber, true);
                // Top & mid rails + cross brace
                AddBox(root, $"TopRail_{tag}", new Vector3(cx, 0.88f, 0.02f), new Vector3(spanW, 0.10f, 0.07f), planks, false);
                AddBox(root, $"BotRail_{tag}", new Vector3(cx, 0.40f, 0.02f), new Vector3(spanW, 0.10f, 0.07f), planks, false);
                int pickets = Mathf.Max(2, Mathf.FloorToInt(spanW / 0.42f));
                for (int i = 1; i < pickets; i++)
                {
                    float px = Mathf.Lerp(xStart + 0.18f, xEnd - 0.18f, i / (float)pickets);
                    AddBox(root, $"Picket_{tag}_{i}", new Vector3(px, 0.52f, -0.02f), new Vector3(0.11f, 0.92f, 0.05f), planks, false);
                }
                AddInvisibleBarrier(root, $"FenceCol_{tag}", new Vector3(cx, 0.56f, 0f), new Vector3(spanW, 1.12f, 0.20f));
            }

            if (withWalkGap)
            {
                BuildSpan(-len * 0.5f, -0.85f, "L");
                BuildSpan(0.85f, len * 0.5f, "R");
            }
            else
            {
                AddBox(root, "CenterPost", new Vector3(0f, h * 0.5f, 0f), new Vector3(0.16f, h, 0.16f), timber, true);
                BuildSpan(-len * 0.5f, 0f, "L");
                BuildSpan(0f, len * 0.5f, "R");
            }

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        public static GameObject BuildMetalSafetyRailPrefab()
        {
            string path = $"{PrefabDir}/BR_Fence_MetalSafetyRail.prefab";
            var root = new GameObject("BR_Fence_MetalSafetyRail");

            const float len = 4.0f;
            const float h = 1.05f;
            var darkSteel = Mat("DarkSteel");
            var radarSteel = Mat("RadarSteel");
            var hazard = Mat("HazardYellow");

            for (int i = 0; i < 4; i++)
            {
                float px = Mathf.Lerp(-len * 0.5f + 0.08f, len * 0.5f - 0.08f, i / 3f);
                AddBox(root, "BasePlate_" + i, new Vector3(px, 0.03f, 0f), new Vector3(0.20f, 0.06f, 0.20f), darkSteel, false);
                AddCustomMesh(root, "Stanchion_" + i, CylMesh, new Vector3(px, h * 0.5f, 0f), new Vector3(0.09f, h, 0.09f), Quaternion.identity, darkSteel, true);
            }

            AddBox(root, "TopRail", new Vector3(0f, h - 0.04f, 0f), new Vector3(len + 0.06f, 0.09f, 0.09f), radarSteel, false);
            AddBox(root, "MidRail", new Vector3(0f, 0.56f, 0f), new Vector3(len, 0.07f, 0.07f), darkSteel, false);
            AddBox(root, "KickPlate", new Vector3(0f, 0.12f, 0f), new Vector3(len, 0.14f, 0.05f), hazard, false);

            AddInvisibleBarrier(root, "SafetyRailCol", new Vector3(0f, 0.55f, 0f), new Vector3(len + 0.06f, 1.10f, 0.20f));

            BRIslandMaterialsAndMeshes.MarkEnvironmentStatic(root);
            return BRIslandMaterialsAndMeshes.SavePrefab(root, path);
        }

        // ═════════════════════════════════════════════════════════════════
        // SHARED MODULAR ARCHITECTURE HELPERS (NO DUPLICATED GEOMETRY CODE)
        // ═════════════════════════════════════════════════════════════════
        private static void AddCornerColumns(GameObject parent, float w, float d, float h, float baseY, float size, Material mat)
        {
            float hx = w * 0.5f - size * 0.35f;
            float hz = d * 0.5f - size * 0.35f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                AddBox(parent, $"Col_{sx}_{sz}", new Vector3(sx * hx, baseY + h * 0.5f, sz * hz), new Vector3(size, h, size), mat, true);
        }

        private static void AddWindowedWall(
            GameObject parent, string name, Vector3 centerBottom, float yawDeg, float len, float h, float thick,
            float[] windowCenters, float winW, float winH, float sillH, Material wallMat, Material trimMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent.transform, false);
            holder.transform.localPosition = centerBottom;
            holder.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            var list = new List<float>(windowCenters);
            list.Sort();
            float cursor = -len * 0.5f;
            foreach (float wc in list)
            {
                float wl = Mathf.Max(cursor, wc - winW * 0.5f);
                float wr = Mathf.Min(len * 0.5f, wc + winW * 0.5f);
                if (wl > cursor + 0.04f)
                    AddBox(holder, "Seg_" + cursor.ToString("F1"), new Vector3((cursor + wl) * 0.5f, h * 0.5f, 0f), new Vector3(wl - cursor, h, thick), wallMat, true);

                float spanW = wr - wl;
                if (spanW > 0.1f)
                {
                    if (sillH > 0.04f)
                        AddBox(holder, "SillWall_" + wc.ToString("F1"), new Vector3(wc, sillH * 0.5f, 0f), new Vector3(spanW, sillH, thick), wallMat, true);
                    float lintelH = Mathf.Max(0.15f, h - (sillH + winH));
                    AddBox(holder, "Lintel_" + wc.ToString("F1"), new Vector3(wc, sillH + winH + lintelH * 0.5f, 0f), new Vector3(spanW, lintelH, thick), wallMat, true);
                    AddFramedWindow(holder, wc, sillH, spanW, winH, thick, trimMat);
                }
                cursor = wr;
            }
            if (len * 0.5f > cursor + 0.04f)
                AddBox(holder, "Seg_End", new Vector3((cursor + len * 0.5f) * 0.5f, h * 0.5f, 0f), new Vector3(len * 0.5f - cursor, h, thick), wallMat, true);
        }

        private static void AddDoorAndWindowWall(
            GameObject parent, string name, Vector3 centerBottom, float yawDeg, float len, float h, float thick,
            float doorCenter, float doorW, float doorH, float[] windowCenters, float winW, Material wallMat, Material trimMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent.transform, false);
            holder.transform.localPosition = centerBottom;
            holder.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            var openings = new List<(float c, float w, bool isDoor)> { (doorCenter, doorW, true) };
            foreach (float wc in windowCenters) openings.Add((wc, winW, false));
            openings.Sort((a, b) => a.c.CompareTo(b.c));

            float cursor = -len * 0.5f;
            foreach (var op in openings)
            {
                float ol = Mathf.Max(cursor, op.c - op.w * 0.5f);
                float or = Mathf.Min(len * 0.5f, op.c + op.w * 0.5f);
                if (ol > cursor + 0.04f)
                    AddBox(holder, "Seg_" + cursor.ToString("F1"), new Vector3((cursor + ol) * 0.5f, h * 0.5f, 0f), new Vector3(ol - cursor, h, thick), wallMat, true);

                float spanW = or - ol;
                if (spanW > 0.1f)
                {
                    if (op.isDoor)
                    {
                        float lh = Mathf.Max(0.15f, h - doorH);
                        AddBox(holder, "DoorHeader", new Vector3(op.c, doorH + lh * 0.5f, 0f), new Vector3(spanW, lh, thick), wallMat, true);
                        AddBox(holder, "DoorJamb_L", new Vector3(ol + 0.04f, doorH * 0.5f, 0f), new Vector3(0.09f, doorH, thick + 0.06f), trimMat, false);
                        AddBox(holder, "DoorJamb_R", new Vector3(or - 0.04f, doorH * 0.5f, 0f), new Vector3(0.09f, doorH, thick + 0.06f), trimMat, false);
                        AddBox(holder, "DoorLintelTrim", new Vector3(op.c, doorH + 0.04f, 0f), new Vector3(spanW + 0.12f, 0.09f, thick + 0.08f), trimMat, false);
                        // Visual ajar door leaf angled inward safely out of player doorway clearance
                        var leaf = new GameObject("DoorLeaf_Open");
                        leaf.transform.SetParent(holder.transform, false);
                        leaf.transform.localPosition = new Vector3(ol + 0.12f, (doorH - 0.06f) * 0.5f, 0.44f);
                        leaf.transform.localRotation = Quaternion.Euler(0f, -72f, 0f);
                        leaf.transform.localScale = new Vector3(0.88f, doorH - 0.08f, 0.07f);
                        leaf.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
                        leaf.AddComponent<MeshRenderer>().sharedMaterial = trimMat;
                    }
                    else
                    {
                        const float sillH = 1.02f;
                        const float winH = 1.05f;
                        AddBox(holder, "SillWall_" + op.c.ToString("F1"), new Vector3(op.c, sillH * 0.5f, 0f), new Vector3(spanW, sillH, thick), wallMat, true);
                        float lh = Mathf.Max(0.15f, h - (sillH + winH));
                        AddBox(holder, "WinLintel_" + op.c.ToString("F1"), new Vector3(op.c, sillH + winH + lh * 0.5f, 0f), new Vector3(spanW, lh, thick), wallMat, true);
                        AddFramedWindow(holder, op.c, sillH, spanW, winH, thick, trimMat);
                    }
                }
                cursor = or;
            }
            if (len * 0.5f > cursor + 0.04f)
                AddBox(holder, "Seg_End", new Vector3((cursor + len * 0.5f) * 0.5f, h * 0.5f, 0f), new Vector3(len * 0.5f - cursor, h, thick), wallMat, true);
        }

        private static void AddFramedWindow(GameObject parent, float cx, float sillH, float w, float h, float wallThick, Material trimMat)
        {
            float cy = sillH + h * 0.5f;
            float ft = wallThick + 0.06f;
            AddBox(parent, "WinSill", new Vector3(cx, sillH + 0.04f, 0f), new Vector3(w + 0.12f, 0.08f, ft + 0.06f), trimMat, false);
            AddBox(parent, "WinTop", new Vector3(cx, sillH + h - 0.04f, 0f), new Vector3(w + 0.10f, 0.08f, ft), trimMat, false);
            AddBox(parent, "WinLeft", new Vector3(cx - w * 0.5f + 0.04f, cy, 0f), new Vector3(0.08f, h, ft), trimMat, false);
            AddBox(parent, "WinRight", new Vector3(cx + w * 0.5f - 0.04f, cy, 0f), new Vector3(0.08f, h, ft), trimMat, false);
        }

        private static void AddWalkableStairFlight(
            GameObject parent, string name, Vector3 botCenter, Vector3 topCenter, float width, int steps, Material treadMat, Material railMat)
        {
            var flight = new GameObject(name);
            flight.transform.SetParent(parent.transform, false);

            Vector3 span = topCenter - botCenter;
            Vector3 horiz = new(span.x, 0f, span.z);
            float len = span.magnitude;
            Quaternion yawRot = Quaternion.LookRotation(horiz.normalized, Vector3.up);
            float pitchDeg = -Mathf.Atan2(span.y, horiz.magnitude) * Mathf.Rad2Deg;
            Quaternion rampRot = yawRot * Quaternion.Euler(pitchDeg, 0f, 0f);

            var ramp = new GameObject("RampCollider");
            ramp.transform.SetParent(flight.transform, false);
            ramp.transform.localPosition = (botCenter + topCenter) * 0.5f + Vector3.up * -0.09f;
            ramp.transform.localRotation = rampRot;
            ramp.transform.localScale = new Vector3(width, 0.14f, len + 0.16f);
            ramp.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            ramp.AddComponent<MeshRenderer>().sharedMaterial = railMat;
            ramp.AddComponent<BoxCollider>();

            float rise = span.y / steps;
            float run = horiz.magnitude / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector3 pos = Vector3.Lerp(botCenter, topCenter, (i + 0.5f) / steps);
                var tr = new GameObject("Tread_" + i);
                tr.transform.SetParent(flight.transform, false);
                tr.transform.localPosition = pos + Vector3.up * (-rise * 0.22f);
                tr.transform.localRotation = yawRot;
                tr.transform.localScale = new Vector3(width - 0.06f, Mathf.Max(0.10f, rise * 0.65f), run + 0.06f);
                tr.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
                tr.AddComponent<MeshRenderer>().sharedMaterial = treadMat;
            }

            Vector3 side = (yawRot * Vector3.right) * (width * 0.48f);
            for (int s = -1; s <= 1; s += 2)
            {
                var rail = new GameObject(s < 0 ? "Rail_L" : "Rail_R");
                rail.transform.SetParent(flight.transform, false);
                rail.transform.localPosition = (botCenter + topCenter) * 0.5f + side * s + Vector3.up * 0.78f;
                rail.transform.localRotation = rampRot;
                rail.transform.localScale = new Vector3(0.08f, 0.09f, len + 0.12f);
                rail.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
                rail.AddComponent<MeshRenderer>().sharedMaterial = railMat;
                rail.AddComponent<BoxCollider>();
            }
        }

        private static void AddRamp(GameObject parent, string name, Vector3 topEdge, Vector3 botEdge, float width, Material mat)
        {
            Vector3 span = botEdge - topEdge;
            Vector3 horiz = new(span.x, 0f, span.z);
            float len = span.magnitude;
            Quaternion yaw = Quaternion.LookRotation(horiz.normalized, Vector3.up);
            float pitch = -Mathf.Atan2(span.y, horiz.magnitude) * Mathf.Rad2Deg;
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = (topEdge + botEdge) * 0.5f + Vector3.up * -0.05f;
            go.transform.localRotation = yaw * Quaternion.Euler(pitch, 0f, 0f);
            go.transform.localScale = new Vector3(width, 0.14f, len + 0.1f);
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<BoxCollider>();
        }

        private static void AddDiagonalBrace(GameObject parent, string name, Vector3 a, Vector3 b, float thick, Material mat)
        {
            Vector3 d = b - a;
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.LookRotation(d.normalized);
            go.transform.localScale = new Vector3(thick, thick, d.magnitude);
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void AddCrateCluster(GameObject parent, string name, Vector3 basePos, Material crateMat, Material darkMat)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = basePos;
            AddBox(g, "Crate_A", new Vector3(0f, 0.45f, 0f), new Vector3(0.95f, 0.90f, 0.95f), crateMat, true);
            AddBox(g, "Crate_B", new Vector3(1.02f, 0.36f, 0.25f), new Vector3(0.85f, 0.72f, 0.85f), darkMat, true);
            AddBox(g, "Crate_Top", new Vector3(0.10f, 1.24f, 0.05f), new Vector3(0.68f, 0.68f, 0.68f), crateMat, true);
        }

        private static void AddFuelDrumPair(GameObject parent, string name, Vector3 basePos, Material drumMat, Material rimMat)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = basePos;
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = new(i * 0.76f, 0.52f, (i % 2) * 0.22f);
                AddCustomMesh(g, "Drum_" + i, CylMesh, p, new Vector3(0.62f, 1.04f, 0.62f), Quaternion.identity, drumMat, true);
                AddCustomMesh(g, "DrumCap_" + i, CylMesh, p + Vector3.up * 0.51f, new Vector3(0.64f, 0.04f, 0.64f), Quaternion.identity, rimMat, false);
            }
        }

        private static void AddBox(GameObject parent, string name, Vector3 pos, Vector3 scale, Material mat, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<BoxCollider>();
        }

        private static void AddInvisibleBarrier(GameObject parent, string name, Vector3 pos, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<BoxCollider>();
        }

        private static void AddCustomMesh(GameObject parent, string name, Mesh mesh, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = false;
            }
        }
    }
}
