using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SixArena.Editor
{
    /// <summary>
    /// Procedural 3D architectural, cover, rock, fence, and vegetation builders
    /// for the 6Arena Coastal Military Battlefield. Uses URP/Lit materials with
    /// seamless procedural textures and persistent Mesh/Prefab assets.
    /// </summary>
    public static class CoastalLandmarkBuilder
    {
        private const int Seed = 6042026;
        private const string MeshDir = "Assets/6Arena/Art/Environment/Structures";
        private const string VegDir = "Assets/6Arena/Art/Environment/Vegetation";
        private const string MatDir = "Assets/6Arena/Art/Materials/Environment";
        private const string TexDir = "Assets/6Arena/Art/Textures/Environment";
        private const string PrefabDir = "Assets/6Arena/Prefabs/Environment";

        private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();

        public static void ClearCaches()
        {
            MaterialCache.Clear();
            MeshCache.Clear();
        }

        // ─────────────────────────────────────────────────────────────────
        // ZONE A — HOUSE 1: NW COASTAL MILITARY OUTPOST (WALKABLE INTERIOR)
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildHouse1Outpost(string name)
        {
            var root = new GameObject(name);
            var concrete = GetMaterial("CoastalConcrete", new Color(0.72f, 0.71f, 0.67f), 0.14f, 0f, "Concrete");
            var plaster = GetMaterial("CoastalStucco", new Color(0.81f, 0.78f, 0.70f), 0.10f, 0f, "Plaster");
            var metalRoof = GetMaterial("CorrugatedRoof", new Color(0.36f, 0.41f, 0.43f), 0.34f, 0.45f, "Corrugated");
            var timber = GetMaterial("WeatheredTimber", new Color(0.45f, 0.33f, 0.21f), 0.12f, 0f, "Wood");
            var sandbag = GetMaterial("SandbagTan", new Color(0.66f, 0.59f, 0.44f), 0.08f, 0f, "Canvas");

            // Solid stepped foundation (step height <= 0.18m so CharacterController walks right in)
            AddPart(root, "Foundation", new Vector3(0f, 0.12f, 0f), new Vector3(9.4f, 0.24f, 7.8f), concrete, true);
            AddPart(root, "EntryStep_South", new Vector3(0f, 0.06f, -4.35f), new Vector3(2.8f, 0.12f, 0.9f), concrete, true);
            AddPart(root, "EntryStep_East", new Vector3(5.1f, 0.06f, 0.4f), new Vector3(0.8f, 0.12f, 2.4f), concrete, true);

            float wallH = 3.1f;
            float baseY = 0.24f;

            // South Wall (doorway opening centered at x = 0, width 2.0m)
            AddWall(root, "WallS_Left", new Vector3(-2.75f, baseY + wallH * 0.5f, -3.6f), new Vector3(3.5f, wallH, 0.32f), plaster);
            AddWall(root, "WallS_Right", new Vector3(2.75f, baseY + wallH * 0.5f, -3.6f), new Vector3(3.5f, wallH, 0.32f), plaster);
            AddWall(root, "WallS_Header", new Vector3(0f, baseY + 2.75f, -3.6f), new Vector3(2.0f, 0.7f, 0.32f), plaster);

            // North Wall (2 open tactical windows: x = -2.2 and x = +2.2)
            AddWall(root, "WallN_Sill", new Vector3(0f, baseY + 0.55f, 3.6f), new Vector3(9.0f, 1.1f, 0.32f), concrete);
            AddWall(root, "WallN_Header", new Vector3(0f, baseY + 2.75f, 3.6f), new Vector3(9.0f, 0.7f, 0.32f), plaster);
            AddWall(root, "WallN_PillarL", new Vector3(-4.0f, baseY + 1.75f, 3.6f), new Vector3(1.0f, 1.3f, 0.32f), plaster);
            AddWall(root, "WallN_PillarC", new Vector3(0f, baseY + 1.75f, 3.6f), new Vector3(1.6f, 1.3f, 0.32f), plaster);
            AddWall(root, "WallN_PillarR", new Vector3(4.0f, baseY + 1.75f, 3.6f), new Vector3(1.0f, 1.3f, 0.32f), plaster);

            // West Wall (wide framed window centered)
            AddWall(root, "WallW_Sill", new Vector3(-4.35f, baseY + 0.55f, 0f), new Vector3(0.32f, 1.1f, 7.2f), concrete);
            AddWall(root, "WallW_Header", new Vector3(-4.35f, baseY + 2.75f, 0f), new Vector3(0.32f, 0.7f, 7.2f), plaster);
            AddWall(root, "WallW_PillarN", new Vector3(-4.35f, baseY + 1.75f, 2.3f), new Vector3(0.32f, 1.3f, 2.6f), plaster);
            AddWall(root, "WallW_PillarS", new Vector3(-4.35f, baseY + 1.75f, -2.3f), new Vector3(0.32f, 1.3f, 2.6f), plaster);

            // East Wall (side entrance doorway at z = 0.4, width 1.9m)
            AddWall(root, "WallE_South", new Vector3(4.35f, baseY + wallH * 0.5f, -2.075f), new Vector3(0.32f, wallH, 3.05f), plaster);
            AddWall(root, "WallE_North", new Vector3(4.35f, baseY + wallH * 0.5f, 2.475f), new Vector3(0.32f, wallH, 2.25f), plaster);
            AddWall(root, "WallE_Header", new Vector3(4.35f, baseY + 2.75f, 0.4f), new Vector3(0.32f, 0.7f, 1.9f), plaster);

            // Timber corner trim & door/window lintels
            float[] cx = { -4.42f, 4.42f, -4.42f, 4.42f };
            float[] cz = { -3.68f, -3.68f, 3.68f, 3.68f };
            for (int i = 0; i < 4; i++)
                AddPart(root, "CornerBeam_" + i, new Vector3(cx[i], baseY + wallH * 0.5f, cz[i]), new Vector3(0.26f, wallH, 0.26f), timber, false);

            // Window sills & timber frames
            AddPart(root, "WindowSill_N1", new Vector3(-2.15f, baseY + 1.12f, 3.6f), new Vector3(2.5f, 0.08f, 0.42f), timber, false);
            AddPart(root, "WindowSill_N2", new Vector3(2.15f, baseY + 1.12f, 3.6f), new Vector3(2.5f, 0.08f, 0.42f), timber, false);
            AddPart(root, "WindowSill_W", new Vector3(-4.35f, baseY + 1.12f, 0f), new Vector3(0.42f, 0.08f, 2.0f), timber, false);

            // Sloped pitched corrugated roof with porch overhang
            var roofMesh = GetPitchedRoofMesh();
            var roofGO = AddCustomMeshPart(root, "PitchedRoof", roofMesh, new Vector3(0f, baseY + wallH + 0.05f, -0.2f),
                new Vector3(10.6f, 1.35f, 9.2f), Quaternion.identity, metalRoof, true);
            roofGO.name = "PitchedRoof";

            // Porch support pillars in front (South porch)
            AddPart(root, "PorchPost_L", new Vector3(-4.2f, baseY + wallH * 0.5f, -4.65f), new Vector3(0.22f, wallH, 0.22f), timber, true);
            AddPart(root, "PorchPost_R", new Vector3(4.2f, baseY + wallH * 0.5f, -4.65f), new Vector3(0.22f, wallH, 0.22f), timber, true);

            // Interior military supply table & crate (tactical interior cover)
            AddPart(root, "Interior_SupplyCrate", new Vector3(-1.8f, baseY + 0.52f, 0.8f), new Vector3(1.2f, 1.04f, 1.0f), timber, true);

            // Exterior sandbag & concrete cover beside entrance
            AddPart(root, "Exterior_Sandbags_S", new Vector3(-2.5f, 0.52f, -5.2f), new Vector3(2.8f, 1.04f, 0.72f), sandbag, true);
            AddPart(root, "Exterior_LowWall_E", new Vector3(6.0f, 0.6f, -2.0f), new Vector3(0.65f, 1.2f, 2.6f), concrete, true);

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // ZONE A — HOUSE 2: SE WEATHERED BRICK BUNKER / RADIO STATION
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildHouse2RadioStation(string name)
        {
            var root = new GameObject(name);
            var brick = GetMaterial("CoastalBrick", new Color(0.64f, 0.38f, 0.29f), 0.12f, 0f, "Brick");
            var concrete = GetMaterial("CoastalConcrete", new Color(0.72f, 0.71f, 0.67f), 0.14f, 0f, "Concrete");
            var steel = GetMaterial("DarkSteel", new Color(0.24f, 0.27f, 0.30f), 0.38f, 0.55f, "Metal");
            var wood = GetMaterial("WeatheredTimber", new Color(0.45f, 0.33f, 0.21f), 0.12f, 0f, "Wood");

            // Concrete bunker pad + ramp steps on West and North doorways
            AddPart(root, "BunkerPad", new Vector3(0f, 0.14f, 0f), new Vector3(10.2f, 0.28f, 7.2f), concrete, true);
            AddPart(root, "Step_West", new Vector3(-5.45f, 0.07f, 0f), new Vector3(0.8f, 0.14f, 2.2f), concrete, true);
            AddPart(root, "Step_North", new Vector3(1.2f, 0.07f, 3.95f), new Vector3(2.2f, 0.14f, 0.8f), concrete, true);

            float baseY = 0.28f;
            float wallH = 3.25f;

            // North Wall (doorway at x = 1.2, width 2.0m; window on left x = -2.4)
            AddWall(root, "WallN_Left", new Vector3(-4.0f, baseY + wallH * 0.5f, 3.35f), new Vector3(1.8f, wallH, 0.35f), brick);
            AddWall(root, "WallN_WinSill", new Vector3(-1.9f, baseY + 0.58f, 3.35f), new Vector3(2.4f, 1.16f, 0.35f), concrete);
            AddWall(root, "WallN_WinHeader", new Vector3(-1.9f, baseY + 2.8f, 3.35f), new Vector3(2.4f, 0.9f, 0.35f), brick);
            AddWall(root, "WallN_Mid", new Vector3(-0.35f, baseY + wallH * 0.5f, 3.35f), new Vector3(0.9f, wallH, 0.35f), brick);
            AddWall(root, "WallN_DoorHeader", new Vector3(1.2f, baseY + 2.8f, 3.35f), new Vector3(2.2f, 0.9f, 0.35f), concrete);
            AddWall(root, "WallN_Right", new Vector3(3.6f, baseY + wallH * 0.5f, 3.35f), new Vector3(2.6f, wallH, 0.35f), brick);

            // South Wall (two firing slits/windows)
            AddWall(root, "WallS_Sill", new Vector3(0f, baseY + 0.58f, -3.35f), new Vector3(9.8f, 1.16f, 0.35f), concrete);
            AddWall(root, "WallS_Header", new Vector3(0f, baseY + 2.8f, -3.35f), new Vector3(9.8f, 0.9f, 0.35f), brick);
            AddWall(root, "WallS_PillarL", new Vector3(-4.2f, baseY + 1.75f, -3.35f), new Vector3(1.4f, 1.25f, 0.35f), brick);
            AddWall(root, "WallS_PillarC", new Vector3(0f, baseY + 1.75f, -3.35f), new Vector3(2.0f, 1.25f, 0.35f), brick);
            AddWall(root, "WallS_PillarR", new Vector3(4.2f, baseY + 1.75f, -3.35f), new Vector3(1.4f, 1.25f, 0.35f), brick);

            // West Wall (open doorway at center z = 0, width 2.1m)
            AddWall(root, "WallW_South", new Vector3(-4.75f, baseY + wallH * 0.5f, -2.18f), new Vector3(0.35f, wallH, 2.35f), brick);
            AddWall(root, "WallW_North", new Vector3(-4.75f, baseY + wallH * 0.5f, 2.18f), new Vector3(0.35f, wallH, 2.35f), brick);
            AddWall(root, "WallW_Header", new Vector3(-4.75f, baseY + 2.8f, 0f), new Vector3(0.35f, 0.9f, 2.0f), concrete);

            // East Wall (solid with one window)
            AddWall(root, "WallE_Sill", new Vector3(4.75f, baseY + 0.58f, 0f), new Vector3(0.35f, 1.16f, 6.7f), concrete);
            AddWall(root, "WallE_Header", new Vector3(4.75f, baseY + 2.8f, 0f), new Vector3(0.35f, 0.9f, 6.7f), brick);
            AddWall(root, "WallE_PillarS", new Vector3(4.75f, baseY + 1.75f, -2.2f), new Vector3(0.35f, 1.25f, 2.3f), brick);
            AddWall(root, "WallE_PillarN", new Vector3(4.75f, baseY + 1.75f, 2.2f), new Vector3(0.35f, 1.25f, 2.3f), brick);

            // Flat bunker roof + raised parapet walls + radio antenna mast + awning
            AddPart(root, "RoofSlab", new Vector3(0f, baseY + wallH + 0.14f, 0f), new Vector3(10.4f, 0.28f, 7.4f), concrete, true);
            AddPart(root, "Parapet_N", new Vector3(0f, baseY + wallH + 0.52f, 3.55f), new Vector3(10.4f, 0.48f, 0.26f), concrete, true);
            AddPart(root, "Parapet_S", new Vector3(0f, baseY + wallH + 0.52f, -3.55f), new Vector3(10.4f, 0.48f, 0.26f), concrete, true);
            AddPart(root, "Parapet_W", new Vector3(-5.05f, baseY + wallH + 0.52f, 0f), new Vector3(0.26f, 0.48f, 7.1f), concrete, true);
            AddPart(root, "Parapet_E", new Vector3(5.05f, baseY + wallH + 0.52f, 0f), new Vector3(0.26f, 0.48f, 7.1f), concrete, true);

            // Rooftop radio mast & dish frame (distinct silhouette vs House 1)
            AddPart(root, "RadioUnit", new Vector3(2.8f, baseY + wallH + 0.65f, -1.6f), new Vector3(1.1f, 0.75f, 0.9f), steel, false);
            AddPart(root, "RadioMast", new Vector3(2.8f, baseY + wallH + 2.4f, -1.6f), new Vector3(0.14f, 3.2f, 0.14f), steel, false);
            AddPart(root, "Awning_West", new Vector3(-5.65f, baseY + 2.65f, 0f), new Vector3(1.4f, 0.12f, 2.8f), steel, false);

            // Interior divider wall for CQB room splits
            AddPart(root, "Interior_Partition", new Vector3(-0.6f, baseY + wallH * 0.46f, -0.5f), new Vector3(0.26f, wallH * 0.92f, 3.2f), brick, true);
            AddPart(root, "Interior_RadioDesk", new Vector3(2.6f, baseY + 0.48f, -1.8f), new Vector3(2.0f, 0.96f, 0.85f), wood, true);

            // Exterior jersey cover outside West doorway
            AddPart(root, "Exterior_CoverBarrier", new Vector3(-6.9f, 0.6f, 1.4f), new Vector3(0.65f, 1.2f, 2.8f), concrete, true);

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // ZONE A — SNIPER TOWER 1: SW TIMBER & STEEL COASTAL WATCHTOWER
        // Walkable switchback wooden stair-ramp + partial sightline shields
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildSniperTower1Timber(string name)
        {
            var root = new GameObject(name);
            var wood = GetMaterial("WeatheredTimber", new Color(0.45f, 0.33f, 0.21f), 0.12f, 0f, "Wood");
            var concrete = GetMaterial("CoastalConcrete", new Color(0.72f, 0.71f, 0.67f), 0.14f, 0f, "Concrete");
            var steel = GetMaterial("DarkSteel", new Color(0.24f, 0.27f, 0.30f), 0.38f, 0.55f, "Metal");
            var roof = GetMaterial("CorrugatedRoof", new Color(0.36f, 0.41f, 0.43f), 0.34f, 0.45f, "Corrugated");

            float deckH = 4.6f;

            // Concrete pad beneath tower & stair approach
            AddPart(root, "BasePad", new Vector3(-1.2f, 0.08f, -0.3f), new Vector3(7.6f, 0.16f, 7.0f), concrete, true);

            // Four heavy timber legs
            float[] lx = { -1.9f, 1.9f, -1.9f, 1.9f };
            float[] lz = { -1.9f, -1.9f, 1.9f, 1.9f };
            for (int i = 0; i < 4; i++)
                AddPart(root, "Leg_" + i, new Vector3(lx[i], deckH * 0.5f + 1.1f, lz[i]), new Vector3(0.32f, deckH + 2.4f, 0.32f), wood, true);

            // Upper deck (4.4 x 4.4)
            AddPart(root, "UpperDeck", new Vector3(0f, deckH, 0f), new Vector3(4.4f, 0.26f, 4.4f), wood, true);

            // Chest-high guardrails (leaving SE gap x:[0.35, 1.74] open to TopEntryPorch)
            AddPart(root, "Rail_North", new Vector3(0f, deckH + 0.62f, 2.08f), new Vector3(4.3f, 1.05f, 0.18f), wood, true);
            AddPart(root, "Rail_East", new Vector3(2.08f, deckH + 0.62f, 0f), new Vector3(0.18f, 1.05f, 4.3f), wood, true);
            AddPart(root, "Rail_West", new Vector3(-2.08f, deckH + 0.62f, 0f), new Vector3(0.18f, 1.05f, 4.3f), wood, true);
            AddPart(root, "Rail_South_W", new Vector3(-0.9f, deckH + 0.62f, -2.08f), new Vector3(2.5f, 1.05f, 0.18f), wood, true);

            // Partial sniper sightline blinders (limit cross-map exposure & add cover)
            AddPart(root, "BlinderPanel_W", new Vector3(-2.12f, deckH + 1.45f, 1.25f), new Vector3(0.12f, 1.55f, 1.6f), roof, true);
            AddPart(root, "BlinderPanel_S", new Vector3(-1.25f, deckH + 1.45f, -2.12f), new Vector3(1.6f, 1.55f, 0.12f), roof, true);

            // Overhanging sloped timber/corrugated canopy roof
            var roofMesh = GetPitchedRoofMesh();
            AddCustomMeshPart(root, "TowerRoof", roofMesh, new Vector3(0f, deckH + 2.45f, 0f),
                new Vector3(5.0f, 0.9f, 5.0f), Quaternion.identity, roof, true);

            // Top Entry Porch at SE opening
            AddPart(root, "TopEntryPorch", new Vector3(1.05f, deckH, -2.9f), new Vector3(1.65f, 0.24f, 1.6f), wood, true);
            AddPart(root, "TopPorch_GuardE", new Vector3(1.82f, deckH + 0.62f, -2.9f), new Vector3(0.14f, 1.05f, 1.6f), steel, true);
            AddPart(root, "TopPorch_GuardS", new Vector3(1.05f, deckH + 0.62f, -3.62f), new Vector3(1.65f, 1.05f, 0.14f), steel, true);

            // Mid Landing at SW exterior corner
            AddPart(root, "MidLanding", new Vector3(-3.6f, 2.25f, -2.9f), new Vector3(1.8f, 0.24f, 1.8f), wood, true);
            AddPart(root, "MidLanding_PostA", new Vector3(-4.4f, 1.12f, -3.7f), new Vector3(0.22f, 2.25f, 0.22f), wood, true);
            AddPart(root, "MidLanding_PostB", new Vector3(-2.8f, 1.12f, -3.7f), new Vector3(0.22f, 2.25f, 0.22f), wood, true);
            AddPart(root, "MidLanding_GuardW", new Vector3(-4.42f, 2.85f, -2.9f), new Vector3(0.14f, 0.95f, 1.8f), steel, true);
            AddPart(root, "MidLanding_GuardS", new Vector3(-3.6f, 2.85f, -3.72f), new Vector3(1.8f, 0.95f, 0.14f), steel, true);

            // Walkable 2-flight switchback stairs
            BuildWalkableStairFlight(root, "StairFlight_1",
                new Vector3(-3.6f, 0.05f, 2.4f),
                new Vector3(-3.6f, 2.32f, -2.05f),
                1.55f, 10, wood, steel);

            BuildWalkableStairFlight(root, "StairFlight_2",
                new Vector3(-2.75f, 2.32f, -2.9f),
                new Vector3(0.30f, 4.65f, -2.9f),
                1.50f, 10, wood, steel);

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // ZONE A — SNIPER TOWER 2: NE INDUSTRIAL STEEL OBSERVATION TOWER
        // Distinct aesthetic + walkable steel flight ramp + asymmetric cover
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildSniperTower2Steel(string name)
        {
            var root = new GameObject(name);
            var steel = GetMaterial("DarkSteel", new Color(0.24f, 0.27f, 0.30f), 0.38f, 0.55f, "Metal");
            var oliveSteel = GetMaterial("OliveSteel", new Color(0.32f, 0.36f, 0.27f), 0.28f, 0.40f, "Metal");
            var concrete = GetMaterial("CoastalConcrete", new Color(0.72f, 0.71f, 0.67f), 0.14f, 0f, "Concrete");
            var grating = GetMaterial("SteelGrating", new Color(0.35f, 0.37f, 0.38f), 0.42f, 0.60f, "Metal");

            float deckH = 4.9f;
            AddPart(root, "ConcreteBase", new Vector3(-1.2f, 0.08f, 0.3f), new Vector3(7.6f, 0.16f, 7.4f), concrete, true);

            // 4 steel columns
            float[] lx = { -1.9f, 1.9f, -1.9f, 1.9f };
            float[] lz = { -1.9f, -1.9f, 1.9f, 1.9f };
            for (int i = 0; i < 4; i++)
                AddPart(root, "Column_" + i, new Vector3(lx[i], deckH * 0.5f + 1.15f, lz[i]), new Vector3(0.26f, deckH + 2.4f, 0.26f), steel, true);

            // Cross braces on East & South faces
            AddDiagonalBrace(root, "Brace_E", new Vector3(1.9f, 0.2f, -1.8f), new Vector3(1.9f, 4.6f, 1.8f), 0.12f, steel);
            AddDiagonalBrace(root, "Brace_S", new Vector3(-1.8f, 0.2f, -1.9f), new Vector3(1.8f, 4.6f, -1.9f), 0.12f, steel);

            // Upper steel deck
            AddPart(root, "UpperDeck", new Vector3(0f, deckH, 0f), new Vector3(4.3f, 0.24f, 4.3f), grating, true);

            // Guardrails + armored olive-steel sniper cover shields (open on NE TopEntryPorch)
            AddPart(root, "Rail_West", new Vector3(-2.05f, deckH + 0.62f, 0f), new Vector3(0.16f, 1.08f, 4.2f), oliveSteel, true);
            AddPart(root, "Rail_South", new Vector3(0f, deckH + 0.62f, -2.05f), new Vector3(4.2f, 1.08f, 0.16f), oliveSteel, true);
            AddPart(root, "Rail_North", new Vector3(-0.9f, deckH + 0.62f, 2.05f), new Vector3(2.5f, 1.08f, 0.16f), oliveSteel, true);
            AddPart(root, "Rail_East", new Vector3(2.05f, deckH + 0.62f, 0f), new Vector3(0.16f, 1.08f, 4.2f), oliveSteel, true);

            // Armor blinders blocking full map dominance
            AddPart(root, "ArmorShield_N", new Vector3(-1.2f, deckH + 1.45f, 2.09f), new Vector3(1.5f, 1.5f, 0.10f), steel, true);
            AddPart(root, "ArmorShield_E", new Vector3(2.09f, deckH + 1.45f, -1.1f), new Vector3(0.10f, 1.5f, 1.6f), steel, true);

            // Flat cantilevered industrial sunshade roof
            AddPart(root, "RoofCanopy", new Vector3(0f, deckH + 2.45f, 0f), new Vector3(4.9f, 0.16f, 4.9f), oliveSteel, true);
            AddPart(root, "RoofBeam", new Vector3(0f, deckH + 2.58f, 0f), new Vector3(0.35f, 0.18f, 4.6f), steel, false);

            // Top Entry Porch at NE opening
            AddPart(root, "TopEntryPorch", new Vector3(1.05f, deckH, 2.85f), new Vector3(1.65f, 0.22f, 1.6f), grating, true);
            AddPart(root, "TopPorch_GuardN", new Vector3(1.05f, deckH + 0.6f, 3.58f), new Vector3(1.65f, 1.0f, 0.14f), steel, true);
            AddPart(root, "TopPorch_GuardE", new Vector3(1.82f, deckH + 0.6f, 2.85f), new Vector3(0.14f, 1.0f, 1.6f), steel, true);

            // Mid Landing at NW exterior corner
            AddPart(root, "MidLanding", new Vector3(-3.9f, 2.45f, 2.85f), new Vector3(1.7f, 0.22f, 1.7f), grating, true);
            AddPart(root, "MidLanding_Leg", new Vector3(-4.6f, 1.22f, 3.55f), new Vector3(0.22f, 2.44f, 0.22f), steel, true);
            AddPart(root, "MidLanding_GuardN", new Vector3(-3.9f, 3.02f, 3.62f), new Vector3(1.7f, 0.96f, 0.14f), steel, true);
            AddPart(root, "MidLanding_GuardW", new Vector3(-4.68f, 3.02f, 2.85f), new Vector3(0.14f, 0.96f, 1.7f), steel, true);

            // Walkable 2-flight industrial steel stair-ramp
            BuildWalkableStairFlight(root, "StairFlight_1",
                new Vector3(-3.9f, 0.05f, -2.3f),
                new Vector3(-3.9f, 2.52f, 2.05f),
                1.50f, 10, grating, steel);

            BuildWalkableStairFlight(root, "StairFlight_2",
                new Vector3(-3.10f, 2.52f, 2.85f),
                new Vector3(0.30f, 4.95f, 2.85f),
                1.50f, 10, grating, steel);

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // ZONE A — SHIPPING CONTAINERS (2 DISTINCT CORRUGATED UNITS)
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildShippingContainer(string name, Color paintColor, bool withCargoCrate)
        {
            var root = new GameObject(name);
            string key = "Container_" + ColorUtility.ToHtmlStringRGB(paintColor);
            var bodyMat = GetMaterial(key, paintColor, 0.25f, 0.35f, "Corrugated");
            var trimMat = GetMaterial("DarkSteel", new Color(0.24f, 0.27f, 0.30f), 0.38f, 0.55f, "Metal");

            float len = 7.2f;
            float wid = 2.5f;
            float hgt = 2.6f;

            // Main corrugated container mesh (saved asset, single crisp collider)
            var containerMesh = GetShippingContainerMesh(len, hgt, wid);
            var body = new GameObject("ContainerHull");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, hgt * 0.5f, 0f);
            body.AddComponent<MeshFilter>().sharedMesh = containerMesh;
            body.AddComponent<MeshRenderer>().sharedMaterial = bodyMat;
            var bc = body.AddComponent<BoxCollider>();
            bc.size = new Vector3(wid, hgt, len);

            // Corner steel rails & lock bars on front cargo doors
            float[] rx = { -wid * 0.48f, wid * 0.48f };
            float[] rz = { -len * 0.485f, len * 0.485f };
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                AddPart(root, $"CornerPost_{ix}_{iz}", new Vector3(rx[ix], hgt * 0.5f, rz[iz]),
                    new Vector3(0.14f, hgt + 0.04f, 0.14f), trimMat, false);

            // Door latch bars on +Z end
            AddPart(root, "DoorBar_L", new Vector3(-0.35f, hgt * 0.5f, len * 0.505f), new Vector3(0.06f, hgt * 0.85f, 0.06f), trimMat, false);
            AddPart(root, "DoorBar_R", new Vector3(0.35f, hgt * 0.5f, len * 0.505f), new Vector3(0.06f, hgt * 0.85f, 0.06f), trimMat, false);

            if (withCargoCrate)
            {
                var crateMat = GetMaterial("WeatheredTimber", new Color(0.45f, 0.33f, 0.21f), 0.12f, 0f, "Wood");
                AddPart(root, "AdjacentCrate", new Vector3(wid * 0.5f + 0.72f, 0.58f, -1.2f), new Vector3(1.15f, 1.16f, 1.15f), crateMat, true);
            }

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // FENCES (WEATHERED TIMBER POST-AND-RAIL + SLATS, VARIED LENGTHS)
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildWeatheredFence(string name, float length, bool brokenSection)
        {
            var root = new GameObject(name);
            var wood = GetMaterial("WeatheredTimber", new Color(0.45f, 0.33f, 0.21f), 0.12f, 0f, "Wood");
            var darkWood = GetMaterial("DarkTimber", new Color(0.32f, 0.23f, 0.15f), 0.10f, 0f, "Wood");

            float height = 1.32f;
            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 1.8f) + 1);
            float halfLen = length * 0.5f;

            for (int i = 0; i < posts; i++)
            {
                float x = Mathf.Lerp(-halfLen, halfLen, i / (float)(posts - 1));
                float tilt = brokenSection && i == posts / 2 ? 7f : 0f;
                var post = AddPart(root, "Post_" + i, new Vector3(x, height * 0.5f, 0f),
                    new Vector3(0.14f, height + 0.08f, 0.14f), darkWood, false);
                post.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }

            // Horizontal rails (if broken section, leave a center gap or angled fallen rail)
            if (brokenSection && length >= 4.0f)
            {
                float segLen = length * 0.34f;
                AddPart(root, "RailTop_L", new Vector3(-halfLen + segLen * 0.5f, 1.05f, 0f), new Vector3(segLen, 0.10f, 0.08f), wood, false);
                AddPart(root, "RailBot_L", new Vector3(-halfLen + segLen * 0.5f, 0.48f, 0f), new Vector3(segLen, 0.10f, 0.08f), wood, false);
                AddPart(root, "RailTop_R", new Vector3(halfLen - segLen * 0.5f, 1.05f, 0f), new Vector3(segLen, 0.10f, 0.08f), wood, false);
                AddPart(root, "RailBot_R", new Vector3(halfLen - segLen * 0.5f, 0.48f, 0f), new Vector3(segLen, 0.10f, 0.08f), wood, false);
            }
            else
            {
                AddPart(root, "RailTop", new Vector3(0f, 1.05f, 0f), new Vector3(length, 0.10f, 0.08f), wood, false);
                AddPart(root, "RailMid", new Vector3(0f, 0.62f, 0f), new Vector3(length, 0.10f, 0.08f), wood, false);

                int slats = Mathf.Max(4, Mathf.RoundToInt(length * 2.2f));
                for (int s = 0; s < slats; s++)
                {
                    if (brokenSection && s % 3 == 1) continue;
                    float x = Mathf.Lerp(-halfLen + 0.15f, halfLen - 0.15f, s / (float)Mathf.Max(1, slats - 1));
                    float hVar = 1.15f + ((s * 37) % 10) * 0.015f;
                    AddPart(root, "Slat_" + s, new Vector3(x, hVar * 0.5f, 0.05f),
                        new Vector3(0.18f, hVar, 0.04f), (s % 2 == 0) ? wood : darkWood, false);
                }
            }

            // Clean collision box(es) matching fence length (if broken with center gap >= 1.2m, split colliders so player can walk through broken gap!)
            if (brokenSection && length >= 4.0f)
            {
                float segLen = length * 0.34f;
                var cL = new GameObject("Collider_L");
                cL.transform.SetParent(root.transform, false);
                cL.transform.localPosition = new Vector3(-halfLen + segLen * 0.5f, height * 0.5f, 0f);
                cL.AddComponent<BoxCollider>().size = new Vector3(segLen, height, 0.24f);

                var cR = new GameObject("Collider_R");
                cR.transform.SetParent(root.transform, false);
                cR.transform.localPosition = new Vector3(halfLen - segLen * 0.5f, height * 0.5f, 0f);
                cR.AddComponent<BoxCollider>().size = new Vector3(segLen, height, 0.24f);
            }
            else
            {
                var col = new GameObject("Collider");
                col.transform.SetParent(root.transform, false);
                col.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                col.AddComponent<BoxCollider>().size = new Vector3(length, height, 0.24f);
            }

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // LARGE ROCKS (PLAYER-COVER SCULPTED BOULDER FORMATIONS)
        // ─────────────────────────────────────────────────────────────────
        public static GameObject BuildLargeRockFormation(string name, int variant, float scaleMultiplier)
        {
            var root = new GameObject(name);
            var rockMat = GetMaterial("CoastalRock", new Color(0.49f, 0.47f, 0.43f), 0.14f, 0f, "Rock");

            var mainMesh = GetRockMesh(variant);
            var mainGO = new GameObject("MainRock");
            mainGO.transform.SetParent(root.transform, false);
            mainGO.transform.localPosition = new Vector3(0f, 0.72f * scaleMultiplier, 0f);
            mainGO.transform.localScale = new Vector3(1.65f, 1.25f, 1.45f) * scaleMultiplier;
            mainGO.AddComponent<MeshFilter>().sharedMesh = mainMesh;
            mainGO.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
            var mcMain = mainGO.AddComponent<MeshCollider>();
            mcMain.sharedMesh = mainMesh;
            mcMain.convex = true;

            var sideMesh = GetRockMesh((variant + 1) % 4);
            var sideGO = new GameObject("ShoulderRock");
            sideGO.transform.SetParent(root.transform, false);
            sideGO.transform.localPosition = new Vector3(1.1f * scaleMultiplier, 0.45f * scaleMultiplier, 0.45f * scaleMultiplier);
            sideGO.transform.localRotation = Quaternion.Euler(8f, 48f * (variant + 1), -6f);
            sideGO.transform.localScale = new Vector3(1.05f, 0.85f, 1.0f) * scaleMultiplier;
            sideGO.AddComponent<MeshFilter>().sharedMesh = sideMesh;
            sideGO.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
            var mcSide = sideGO.AddComponent<MeshCollider>();
            mcSide.sharedMesh = sideMesh;
            mcSide.convex = true;

            MarkStatic(root);
            return root;
        }

        // ─────────────────────────────────────────────────────────────────
        // TREES (URP/LIT MULTI-SUBMESH PREFABS + TRUNK CAPSULE COLLIDERS)
        // ─────────────────────────────────────────────────────────────────
        public static GameObject GetOrCreateTreePrefab(string species)
        {
            string prefabPath = $"{PrefabDir}/CoastalTree_{species}.prefab";
            var mesh = GetOrCreateTreeMesh(species);
            var barkMat = GetMaterial("TreeBark", new Color(0.36f, 0.27f, 0.19f), 0.10f, 0f, "Wood");
            var leafColor = species switch
            {
                "Pine" => new Color(0.20f, 0.40f, 0.17f),
                "Oak" => new Color(0.29f, 0.48f, 0.19f),
                _ => new Color(0.36f, 0.54f, 0.22f)
            };
            var leafMat = GetMaterial("TreeLeaf_" + species, leafColor, 0.08f, 0f, "Foliage");

            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            bool existed = existing != null;
            var instance = existed ? PrefabUtility.LoadPrefabContents(prefabPath) : new GameObject("CoastalTree_" + species);
            try
            {
                var mf = instance.GetComponent<MeshFilter>();
                if (mf == null)
                    mf = instance.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;

                var mr = instance.GetComponent<MeshRenderer>();
                if (mr == null)
                    mr = instance.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { barkMat, leafMat };
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;

                foreach (var old in instance.GetComponents<Collider>())
                    if (!(old is CapsuleCollider))
                        UnityEngine.Object.DestroyImmediate(old);

                var cap = instance.GetComponent<CapsuleCollider>();
                if (cap == null)
                    cap = instance.AddComponent<CapsuleCollider>();
                float trunkH = species == "Pine" ? 5.6f : species == "Oak" ? 4.4f : 5.2f;
                float trunkR = species == "Oak" ? 0.34f : 0.24f;
                cap.direction = 1;
                cap.center = Vector3.up * (trunkH * 0.5f);
                cap.height = trunkH;
                cap.radius = trunkR;

                int envLayer = LayerMask.NameToLayer("Environment");
                if (envLayer >= 0) instance.layer = envLayer;
                instance.isStatic = true;

                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                if (existed) PrefabUtility.UnloadPrefabContents(instance);
                else UnityEngine.Object.DestroyImmediate(instance);
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        }

        // ─────────────────────────────────────────────────────────────────
        // WALKABLE STAIR FLIGHT BUILDER (SMOOTH RAMP COLLIDER + VISUAL STEPS)
        // ─────────────────────────────────────────────────────────────────
        private static void BuildWalkableStairFlight(
            GameObject parent,
            string flightName,
            Vector3 bottomCenter,
            Vector3 topCenter,
            float width,
            int stepCount,
            Material treadMat,
            Material railMat)
        {
            var flightRoot = new GameObject(flightName);
            flightRoot.transform.SetParent(parent.transform, false);

            Vector3 span = topCenter - bottomCenter;
            Vector3 horiz = new Vector3(span.x, 0f, span.z);
            float length = span.magnitude;
            Vector3 dir = span.normalized;
            Vector3 horizDir = horiz.normalized;
            Quaternion yawRot = Quaternion.LookRotation(horizDir, Vector3.up);
            float pitchDeg = -Mathf.Atan2(span.y, horiz.magnitude) * Mathf.Rad2Deg;
            Quaternion rampRot = yawRot * Quaternion.Euler(pitchDeg, 0f, 0f);

            // Continuous sloped ramp BoxCollider underneath steps so CharacterController walks up fluidly without snagging
            var rampColliderGO = new GameObject("RampCollider");
            rampColliderGO.transform.SetParent(flightRoot.transform, false);
            rampColliderGO.transform.localPosition = (bottomCenter + topCenter) * 0.5f + Vector3.up * -0.10f;
            rampColliderGO.transform.localRotation = rampRot;
            rampColliderGO.transform.localScale = new Vector3(width, 0.14f, length + 0.15f);
            rampColliderGO.AddComponent<MeshFilter>().sharedMesh = GetBeveledBlockMesh();
            rampColliderGO.AddComponent<MeshRenderer>().sharedMaterial = railMat;
            rampColliderGO.AddComponent<BoxCollider>();

            // Individual non-colliding visual stair treads flush along ramp surface
            float stepRise = span.y / stepCount;
            float stepRun = horiz.magnitude / stepCount;
            for (int i = 0; i < stepCount; i++)
            {
                float t = (i + 0.5f) / stepCount;
                Vector3 pos = Vector3.Lerp(bottomCenter, topCenter, t);
                var tread = new GameObject("Tread_" + i);
                tread.transform.SetParent(flightRoot.transform, false);
                tread.transform.localPosition = pos + Vector3.up * (-stepRise * 0.25f);
                tread.transform.localRotation = yawRot;
                tread.transform.localScale = new Vector3(width - 0.06f, Mathf.Max(0.10f, stepRise * 0.65f), stepRun + 0.06f);
                tread.AddComponent<MeshFilter>().sharedMesh = GetBeveledBlockMesh();
                tread.AddComponent<MeshRenderer>().sharedMaterial = treadMat;
            }

            // Left & Right Handrails
            Vector3 sideOffset = (yawRot * Vector3.right) * (width * 0.48f);
            for (int side = -1; side <= 1; side += 2)
            {
                var rail = new GameObject(side < 0 ? "Handrail_L" : "Handrail_R");
                rail.transform.SetParent(flightRoot.transform, false);
                rail.transform.localPosition = (bottomCenter + topCenter) * 0.5f + sideOffset * side + Vector3.up * 0.78f;
                rail.transform.localRotation = rampRot;
                rail.transform.localScale = new Vector3(0.08f, 0.10f, length + 0.1f);
                rail.AddComponent<MeshFilter>().sharedMesh = GetBeveledBlockMesh();
                rail.AddComponent<MeshRenderer>().sharedMaterial = railMat;
                rail.AddComponent<BoxCollider>();
            }
        }

        private static void AddDiagonalBrace(GameObject parent, string name, Vector3 a, Vector3 b, float thickness, Material mat)
        {
            Vector3 dir = b - a;
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.LookRotation(dir.normalized);
            go.transform.localScale = new Vector3(thickness, thickness, dir.magnitude);
            go.AddComponent<MeshFilter>().sharedMesh = GetBeveledBlockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        // ─────────────────────────────────────────────────────────────────
        // HELPERS — WALLS & BEVELED ARCHITECTURAL PARTS
        // ─────────────────────────────────────────────────────────────────
        private static GameObject AddWall(GameObject parent, string name, Vector3 localPos, Vector3 size, Material mat)
            => AddPart(parent, name, localPos, size, mat, true);

        private static GameObject AddPart(GameObject parent, string name, Vector3 localPos, Vector3 size, Material mat, bool withCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = GetBeveledBlockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (withCollider)
                go.AddComponent<BoxCollider>();
            return go;
        }

        private static GameObject AddCustomMeshPart(
            GameObject parent, string name, Mesh mesh, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, bool convexCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = convexCollider;
            return go;
        }

        private static void MarkStatic(GameObject root)
        {
            int envLayer = LayerMask.NameToLayer("Environment");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
                if (envLayer >= 0) t.gameObject.layer = envLayer;
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // PROCEDURAL MESHES (WITH UVs, NORMALS, PERSISTENT ASSETS)
        // ─────────────────────────────────────────────────────────────────
        public static Mesh GetBeveledBlockMesh()
        {
            string path = MeshDir + "/BeveledBlockMesh.asset";
            if (MeshCache.TryGetValue(path, out var cached) && cached != null) return cached;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null && mesh.uv != null && mesh.uv.Length == mesh.vertexCount)
            {
                MeshCache[path] = mesh;
                return mesh;
            }

            bool existed = mesh != null;
            if (!existed) mesh = new Mesh { name = "BeveledBlockMesh" };
            else mesh.Clear();

            const int segments = 3;
            const float bevel = 0.05f;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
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
                        float fx = x / (float)segments;
                        float fy = y / (float)segments;
                        float u = fx - 0.5f;
                        float v = fy - 0.5f;
                        var point = faceNormal * 0.5f + axisU * u + axisV * v;
                        var inner = new Vector3(
                            Mathf.Clamp(point.x, -0.5f + bevel, 0.5f - bevel),
                            Mathf.Clamp(point.y, -0.5f + bevel, 0.5f - bevel),
                            Mathf.Clamp(point.z, -0.5f + bevel, 0.5f - bevel));
                        vertices.Add(inner + (point - inner).normalized * bevel);
                        uvs.Add(new Vector2(fx, fy));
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
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            if (!existed) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            MeshCache[path] = mesh;
            return mesh;
        }

        private static Mesh GetPitchedRoofMesh()
        {
            string path = MeshDir + "/PitchedRoofMesh.asset";
            if (MeshCache.TryGetValue(path, out var cached) && cached != null) return cached;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                MeshCache[path] = mesh;
                return mesh;
            }

            // Gable roof profile centered at base y = 0, peak y = 1, x in [-0.5, 0.5], z in [-0.5, 0.5]
            mesh = new Mesh { name = "PitchedRoofMesh" };
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0));
                uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }

            void AddTri(Vector3 a, Vector3 b, Vector3 c)
            {
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0.5f, 1));
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
            }

            Vector3 fl = new Vector3(-0.5f, 0f, -0.5f), fr = new Vector3(0.5f, 0f, -0.5f), fTop = new Vector3(0f, 1f, -0.5f);
            Vector3 bl = new Vector3(-0.5f, 0f, 0.5f), br = new Vector3(0.5f, 0f, 0.5f), bTop = new Vector3(0f, 1f, 0.5f);

            AddTri(fl, fTop, fr);
            AddTri(br, bTop, bl);
            AddQuad(fl, bl, bTop, fTop);   // Left slope
            AddQuad(fTop, bTop, br, fr);   // Right slope
            AddQuad(fr, br, bl, fl);       // Bottom ceiling

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            MeshCache[path] = mesh;
            return mesh;
        }

        private static Mesh GetShippingContainerMesh(float len, float hgt, float wid)
        {
            string path = MeshDir + "/ShippingContainerMesh.asset";
            if (MeshCache.TryGetValue(path, out var cached) && cached != null) return cached;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                MeshCache[path] = mesh;
                return mesh;
            }

            // Build corrugated shipping container mesh with vertical steel side ribs + roof ribs
            mesh = new Mesh { name = "ShippingContainerMesh" };
            var parts = new List<CombineInstance>();
            var block = GetBeveledBlockMesh();

            // Inner hull
            parts.Add(new CombineInstance
            {
                mesh = block,
                transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(wid - 0.12f, hgt - 0.08f, len - 0.08f))
            });

            // 14 vertical ribs along both X sides
            int ribs = 14;
            for (int i = 0; i < ribs; i++)
            {
                float z = Mathf.Lerp(-len * 0.44f, len * 0.44f, i / (float)(ribs - 1));
                parts.Add(new CombineInstance
                {
                    mesh = block,
                    transform = Matrix4x4.TRS(new Vector3(0f, 0f, z), Quaternion.identity, new Vector3(wid, hgt - 0.18f, 0.22f))
                });
            }

            // Top & bottom perimeter frame rails
            for (int sy = -1; sy <= 1; sy += 2)
            {
                float y = sy * (hgt * 0.5f - 0.07f);
                parts.Add(new CombineInstance
                {
                    mesh = block,
                    transform = Matrix4x4.TRS(new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(wid + 0.02f, 0.14f, len))
                });
            }

            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            MeshCache[path] = mesh;
            return mesh;
        }

        private static Mesh GetRockMesh(int variant)
        {
            string path = $"{MeshDir}/CoastalBoulderMesh_{variant}.asset";
            if (MeshCache.TryGetValue(path, out var cached) && cached != null) return cached;

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                MeshCache[path] = mesh;
                return mesh;
            }

            mesh = BuildSubdividedIcoSphere(1.0f);
            var verts = mesh.vertices;
            var uvs = new Vector2[verts.Length];
            var rng = new System.Random(Seed + variant * 97);
            Vector3 bias = new Vector3(
                (float)(rng.NextDouble() * 0.3f - 0.15f),
                0f,
                (float)(rng.NextDouble() * 0.3f - 0.15f));

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                float n = Mathf.PerlinNoise((v.x + 2f + variant * 5f) * 1.4f, (v.z + 2f + v.y) * 1.4f);
                float ridge = Mathf.Abs(Mathf.PerlinNoise((v.y + 4f) * 2.1f, (v.x + variant) * 2.1f) - 0.5f) * 0.45f;
                float scale = 0.78f + n * 0.42f - ridge * 0.2f;
                v = (v + bias) * scale;
                if (v.y < -0.52f)
                    v.y = -0.52f + (v.y + 0.52f) * 0.25f;
                verts[i] = v;
                uvs[i] = new Vector2(v.x * 0.5f + 0.5f, v.z * 0.5f + 0.5f);
            }

            mesh.name = "CoastalBoulderMesh_" + variant;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            MeshCache[path] = mesh;
            return mesh;
        }

        private static Mesh GetOrCreateTreeMesh(string species)
        {
            string path = $"{VegDir}/CoastalTreeMesh_{species}.asset";
            if (MeshCache.TryGetValue(path, out var cached) && cached != null) return cached;

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                MeshCache[path] = existing;
                return existing;
            }

            var barkParts = new List<CombineInstance>();
            var foliageParts = new List<CombineInstance>();

            if (species == "Pine")
            {
                float trunkH = 5.8f;
                AddMeshPart(barkParts, BuildCylinder(0.24f, trunkH, 9), Vector3.zero, Quaternion.identity, Vector3.one);
                for (int tier = 0; tier < 6; tier++)
                {
                    float t = tier / 5f;
                    float rad = Mathf.Lerp(2.15f, 0.58f, t);
                    float coneH = Mathf.Lerp(2.3f, 1.35f, t);
                    AddMeshPart(foliageParts, BuildCone(rad, coneH, 10),
                        new Vector3(0f, 1.7f + tier * 0.92f, 0f),
                        Quaternion.Euler(0f, tier * 24f, 0f),
                        Vector3.one);
                }
            }
            else if (species == "Oak")
            {
                float trunkH = 4.2f;
                AddMeshPart(barkParts, BuildCylinder(0.32f, trunkH, 9), Vector3.zero, Quaternion.identity, Vector3.one);
                int branches = 6;
                for (int i = 0; i < branches; i++)
                {
                    float ang = i * Mathf.PI * 2f / branches + 0.25f;
                    Vector3 start = new Vector3(0f, 2.3f, 0f);
                    Vector3 end = new Vector3(Mathf.Cos(ang) * 1.65f, 4.7f + (i % 2) * 0.55f, Mathf.Sin(ang) * 1.65f);
                    Vector3 d = end - start;
                    AddMeshPart(barkParts, BuildCylinder(0.13f, d.magnitude, 7),
                        start, Quaternion.FromToRotation(Vector3.up, d.normalized), Vector3.one);
                    AddMeshPart(foliageParts, BuildSubdividedIcoSphere(1.55f),
                        end, Quaternion.Euler(i * 17f, i * 39f, 0f), new Vector3(1.1f, 0.85f, 1.1f));
                }
                AddMeshPart(foliageParts, BuildSubdividedIcoSphere(1.95f),
                    new Vector3(0f, 5.5f, 0f), Quaternion.identity, new Vector3(1.15f, 0.9f, 1.15f));
            }
            else // Birch / Coastal Acacia
            {
                float trunkH = 5.4f;
                AddMeshPart(barkParts, BuildCylinder(0.20f, trunkH, 8), Vector3.zero, Quaternion.identity, Vector3.one);
                for (int i = 0; i < 4; i++)
                {
                    float ang = i * Mathf.PI * 0.5f + 0.4f;
                    Vector3 start = new Vector3(0f, 3.2f, 0f);
                    Vector3 end = new Vector3(Mathf.Cos(ang) * 1.25f, 5.8f + (i % 2) * 0.45f, Mathf.Sin(ang) * 1.25f);
                    Vector3 d = end - start;
                    AddMeshPart(barkParts, BuildCylinder(0.09f, d.magnitude, 6),
                        start, Quaternion.FromToRotation(Vector3.up, d.normalized), Vector3.one);
                    AddMeshPart(foliageParts, BuildSubdividedIcoSphere(1.15f),
                        end, Quaternion.Euler(0f, i * 45f, 0f), new Vector3(1.25f, 0.75f, 1.25f));
                }
                AddMeshPart(foliageParts, BuildSubdividedIcoSphere(1.45f),
                    new Vector3(0f, 6.45f, 0f), Quaternion.identity, new Vector3(1.2f, 0.8f, 1.2f));
            }

            var barkMesh = new Mesh();
            barkMesh.CombineMeshes(barkParts.ToArray(), true, true);
            var leafMesh = new Mesh();
            leafMesh.CombineMeshes(foliageParts.ToArray(), true, true);

            foreach (var p in barkParts) UnityEngine.Object.DestroyImmediate(p.mesh);
            foreach (var p in foliageParts) UnityEngine.Object.DestroyImmediate(p.mesh);

            var treeMesh = new Mesh { name = "CoastalTreeMesh_" + species };
            treeMesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = barkMesh, transform = Matrix4x4.identity },
                new CombineInstance { mesh = leafMesh, transform = Matrix4x4.identity }
            }, false, true);
            UnityEngine.Object.DestroyImmediate(barkMesh);
            UnityEngine.Object.DestroyImmediate(leafMesh);
            treeMesh.RecalculateNormals();
            treeMesh.RecalculateBounds();
            AssetDatabase.CreateAsset(treeMesh, path);
            MeshCache[path] = treeMesh;
            return treeMesh;
        }

        private static void AddMeshPart(List<CombineInstance> list, Mesh m, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            list.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, rot, scale) });
        }

        private static Mesh BuildCylinder(float radius, float height, int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float step = Mathf.PI * 2f / segments;

            verts.Add(Vector3.zero);
            uvs.Add(new Vector2(0.5f, 0f));
            for (int i = 0; i < segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                uvs.Add(new Vector2(i / (float)segments, 0f));
            }

            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, height, 0f));
            uvs.Add(new Vector2(0.5f, 1f));
            for (int i = 0; i < segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(Mathf.Cos(a) * radius * 0.78f, height, Mathf.Sin(a) * radius * 0.78f));
                uvs.Add(new Vector2(i / (float)segments, 1f));
            }

            for (int i = 0; i < segments; i++)
            {
                int n = (i + 1) % segments;
                tris.Add(0); tris.Add(i + 1); tris.Add(n + 1);
                tris.Add(topCenter); tris.Add(topCenter + n + 1); tris.Add(topCenter + i + 1);
                tris.Add(i + 1); tris.Add(topCenter + i + 1); tris.Add(n + 1);
                tris.Add(n + 1); tris.Add(topCenter + i + 1); tris.Add(topCenter + n + 1);
            }

            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh BuildCone(float radius, float height, int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float step = Mathf.PI * 2f / segments;

            verts.Add(new Vector3(0f, height, 0f));
            uvs.Add(new Vector2(0.5f, 1f));
            for (int i = 0; i < segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                uvs.Add(new Vector2(i / (float)segments, 0f));
            }
            int center = verts.Count;
            verts.Add(Vector3.zero);
            uvs.Add(new Vector2(0.5f, 0f));

            for (int i = 0; i < segments; i++)
            {
                int n = (i + 1) % segments;
                tris.Add(0); tris.Add(n + 1); tris.Add(i + 1);
                tris.Add(center); tris.Add(i + 1); tris.Add(n + 1);
            }

            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh BuildSubdividedIcoSphere(float radius)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var verts = new List<Vector3>
            {
                new Vector3(-1,  t, 0).normalized, new Vector3( 1,  t, 0).normalized,
                new Vector3(-1, -t, 0).normalized, new Vector3( 1, -t, 0).normalized,
                new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
                new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
                new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
                new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
            };
            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            // 1 subdivision pass for natural rocky/leafy silhouettes (80 triangles)
            var midCache = new Dictionary<long, int>();
            int GetMid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
                if (midCache.TryGetValue(key, out int idx)) return idx;
                Vector3 mid = ((verts[a] + verts[b]) * 0.5f).normalized;
                idx = verts.Count;
                verts.Add(mid);
                midCache[key] = idx;
                return idx;
            }

            var nextTris = new List<int>(tris.Count * 4);
            for (int i = 0; i < tris.Count; i += 3)
            {
                int v0 = tris[i], v1 = tris[i + 1], v2 = tris[i + 2];
                int a = GetMid(v0, v1), b = GetMid(v1, v2), c = GetMid(v2, v0);
                nextTris.AddRange(new[] { v0, a, c, v1, b, a, v2, c, b, a, b, c });
            }

            var uvs = new Vector2[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                uvs[i] = new Vector2(verts[i].x * 0.5f + 0.5f, verts[i].z * 0.5f + 0.5f);
                verts[i] *= radius;
            }

            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(nextTris, 0);
            m.RecalculateNormals();
            return m;
        }

        // ─────────────────────────────────────────────────────────────────
        // SEAMLESS URP/LIT MATERIALS & PROCEDURAL TEXTURES
        // ─────────────────────────────────────────────────────────────────
        public static Material GetMaterial(string matName, Color tint, float smoothness, float metallic, string pattern)
        {
            if (MaterialCache.TryGetValue(matName, out var cached) && cached != null)
                return cached;

            string matPath = $"{MatDir}/Mat_{matName}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("Universal Render Pipeline/Lit shader was not found.");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create)
                mat = new Material(shader) { name = "Mat_" + matName };
            else
                mat.shader = shader;

            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.enableInstancing = true;

            ApplyPatternTextures(mat, matName, pattern);

            if (create) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);

            MaterialCache[matName] = mat;
            return mat;
        }

        private static void ApplyPatternTextures(Material mat, string matName, string pattern)
        {
            const int size = 128;
            var albedo = new Color[size * size];
            var normal = new Color[size * size];
            var hMap = new float[size, size];

            int hash = Seed;
            foreach (char c in pattern) hash = unchecked(hash * 31 + c);
            float ox = (hash & 511) * 0.13f;
            float oy = ((hash >> 9) & 511) * 0.17f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float n = SeamlessNoise(u, v, 4f, ox, oy) * 0.65f + SeamlessNoise(u, v, 11f, ox + 7f, oy + 11f) * 0.35f;
                    float val = 0.80f + n * 0.24f;
                    float h = n;

                    if (pattern == "Brick")
                    {
                        bool mortar = (y % 24 < 3) || ((x + (y / 24 % 2) * 20) % 40 < 3);
                        if (mortar) { val *= 0.62f; h *= 0.35f; }
                    }
                    else if (pattern == "Corrugated")
                    {
                        float wave = 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 2f * 8f);
                        val *= (0.82f + wave * 0.22f);
                        h = h * 0.4f + wave * 0.6f;
                    }
                    else if (pattern == "Wood")
                    {
                        float grain = 0.5f + 0.5f * Mathf.Sin((u * 6f + n * 1.4f) * Mathf.PI * 2f);
                        val *= (0.78f + grain * 0.26f);
                        h = h * 0.5f + grain * 0.5f;
                    }
                    else if (pattern == "Foliage")
                    {
                        float leaf = SeamlessNoise(u, v, 9f, ox + 19f, oy + 23f);
                        val = 0.78f + leaf * 0.30f;
                        h = leaf;
                    }

                    hMap[y, x] = h;
                    albedo[y * size + x] = new Color(val, val, val, 1f);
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

            string aPath = $"{TexDir}/Tex_{pattern}_Albedo.png";
            string nPath = $"{TexDir}/Tex_{pattern}_Normal.png";
            mat.SetTexture("_BaseMap", GetOrCreateTextureAsset(aPath, size, albedo, false));
            mat.SetTexture("_BumpMap", GetOrCreateTextureAsset(nPath, size, normal, true));
            mat.SetFloat("_BumpScale", pattern == "Foliage" ? 0.25f : 0.45f);
            mat.EnableKeyword("_NORMALMAP");
        }

        public static Texture2D GetOrCreateTextureAsset(string path, int size, Color[] pixels, bool isNormal)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null)
            {
                var created = new Texture2D(size, size, TextureFormat.RGBA32, true);
                created.SetPixels(pixels);
                created.Apply();
                File.WriteAllBytes(path, created.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(created);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (importer.wrapMode != TextureWrapMode.Repeat)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    dirty = true;
                }
                if (isNormal && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (dirty)
                {
                    importer.SaveAndReimport();
                    tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
            }

            return tex;
        }

        public static float SeamlessNoise(float u, float v, float freq, float ox, float oy)
        {
            // 2D periodic interpolation across tile wrap so generated textures tile seamlessly
            float n00 = Mathf.PerlinNoise(u * freq + ox, v * freq + oy);
            float n10 = Mathf.PerlinNoise((u - 1f) * freq + ox, v * freq + oy);
            float n01 = Mathf.PerlinNoise(u * freq + ox, (v - 1f) * freq + oy);
            float n11 = Mathf.PerlinNoise((u - 1f) * freq + ox, (v - 1f) * freq + oy);
            float nx0 = Mathf.Lerp(n00, n10, u);
            float nx1 = Mathf.Lerp(n01, n11, u);
            return Mathf.Lerp(nx0, nx1, v);
        }
    }
}
