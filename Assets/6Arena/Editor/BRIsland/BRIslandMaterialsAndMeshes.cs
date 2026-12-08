using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SixArena.Editor.BRIsland
{
    /// <summary>
    /// Creates and caches all procedural seamless PBR textures, GPU-instanced URP materials,
    /// custom 3D architectural/prop/nature meshes, and LOD foliage prefabs for 6ARENA BR Island.
    /// Completely isolated under Assets/6Arena/Art/BRIsland and Assets/6Arena/Prefabs/BRIsland.
    /// </summary>
    public static class BRIslandMaterialsAndMeshes
    {
        public const string ArtRoot = "Assets/6Arena/Art/BRIsland";
        public const string TexDir = ArtRoot + "/Textures";
        public const string MatDir = ArtRoot + "/Materials";
        public const string MeshDir = ArtRoot + "/Meshes";
        public const string TerrainDir = ArtRoot + "/Terrain";
        public const string PrefabDir = "Assets/6Arena/Prefabs/BRIsland";

        private static readonly Dictionary<string, Material> MatCache = new();
        private static readonly Dictionary<string, Mesh> MeshCache = new();

        public static void EnsureDirectories()
        {
            string[] dirs =
            {
                "Assets/6Arena/Scenes/BRIsland",
                ArtRoot, TexDir, MatDir, MeshDir, TerrainDir,
                PrefabDir, "Assets/6Arena/Settings"
            };
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d))
                    Directory.CreateDirectory(d);
            }
        }

        public static void ClearCaches()
        {
            MatCache.Clear();
            MeshCache.Clear();
        }

        // ─────────────────────────────────────────────────────────────────
        // SEAMLESS PROCEDURAL TEXTURES + URP MATERIALS
        // ─────────────────────────────────────────────────────────────────
        public static Material GetMaterial(string key)
        {
            if (MatCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            string matPath = $"{MatDir}/Mat_BR_{key}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Material m = existing != null ? existing : null;

            switch (key)
            {
                // Metals & Military
                case "HangarMetal":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.36f, 0.40f, 0.37f), 0.055f, 22, true), true, 0.48f, 0.38f, new Vector2(4f, 3f));
                    break;
                case "HangarRoof":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.28f, 0.31f, 0.30f), 0.050f, 28, true), true, 0.55f, 0.44f, new Vector2(6f, 4f));
                    break;
                case "MilOlive":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.28f, 0.33f, 0.23f), 0.045f, 12f), true, 0.28f, 0.34f, Vector2.one);
                    break;
                case "DarkSteel":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.18f, 0.20f, 0.22f), 0.035f, 16f), true, 0.72f, 0.48f, Vector2.one);
                    break;
                case "RadarSteel":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.68f, 0.71f, 0.74f), 0.030f, 18f), true, 0.58f, 0.56f, Vector2.one);
                    break;
                case "RadarDish":
                    m = BuildLitMat(matPath, key, MakePanelPixels(256, new Color(0.84f, 0.86f, 0.88f), 0.025f, 6), true, 0.35f, 0.60f, Vector2.one);
                    break;
                // Concrete & Masonry
                case "Concrete":
                    m = BuildLitMat(matPath, key, MakeConcretePixels(256, new Color(0.56f, 0.56f, 0.54f), 0.060f), true, 0.04f, 0.24f, new Vector2(2f, 2f));
                    break;
                case "ConcretePad":
                    m = BuildLitMat(matPath, key, MakeConcretePixels(256, new Color(0.48f, 0.49f, 0.47f), 0.065f), true, 0.05f, 0.22f, new Vector2(4f, 4f));
                    break;
                case "StoneWall":
                    m = BuildLitMat(matPath, key, MakeStoneBlockPixels(256, new Color(0.52f, 0.50f, 0.46f), 0.075f), true, 0.02f, 0.20f, new Vector2(2f, 2f));
                    break;
                // Village Stucco & Roofs
                case "StuccoCream":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.86f, 0.82f, 0.72f), 0.045f, 18f), true, 0f, 0.18f, new Vector2(2f, 2f));
                    break;
                case "StuccoOchre":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.80f, 0.63f, 0.40f), 0.050f, 16f), true, 0f, 0.20f, new Vector2(2f, 2f));
                    break;
                case "StuccoWhitewash":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.82f, 0.84f, 0.80f), 0.045f, 14f), true, 0f, 0.16f, new Vector2(2f, 2f));
                    break;
                case "RoofTerracotta":
                    m = BuildLitMat(matPath, key, MakeRoofTilePixels(256, new Color(0.64f, 0.29f, 0.20f), 0.060f), true, 0.04f, 0.30f, new Vector2(4f, 3f));
                    break;
                case "RoofSlate":
                    m = BuildLitMat(matPath, key, MakeRoofTilePixels(256, new Color(0.24f, 0.31f, 0.38f), 0.050f), true, 0.08f, 0.36f, new Vector2(4f, 3f));
                    break;
                case "RoofGreenMetal":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.22f, 0.36f, 0.27f), 0.045f, 24, false), true, 0.36f, 0.40f, new Vector2(3f, 2f));
                    break;
                // Wood, Harbor, Containers & Boats
                case "TimberDark":
                    m = BuildLitMat(matPath, key, MakeWoodPlankPixels(256, new Color(0.35f, 0.24f, 0.16f), 0.055f, 6), true, 0.02f, 0.24f, new Vector2(1f, 2f));
                    break;
                case "DockPlanks":
                    m = BuildLitMat(matPath, key, MakeWoodPlankPixels(256, new Color(0.46f, 0.36f, 0.25f), 0.065f, 8), true, 0.02f, 0.22f, new Vector2(2f, 4f));
                    break;
                case "WarehouseWall":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.32f, 0.39f, 0.45f), 0.050f, 24, true), true, 0.42f, 0.38f, new Vector2(4f, 2f));
                    break;
                case "ContainerTeal":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.16f, 0.41f, 0.48f), 0.055f, 20, true), true, 0.35f, 0.36f, new Vector2(2f, 1f));
                    break;
                case "ContainerRust":
                    m = BuildLitMat(matPath, key, MakeCorrugatedPixels(256, new Color(0.58f, 0.26f, 0.19f), 0.060f, 20, true), true, 0.28f, 0.30f, new Vector2(2f, 1f));
                    break;
                case "BoatHull":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.86f, 0.87f, 0.85f), 0.025f, 10f), false, 0.12f, 0.62f, Vector2.one);
                    break;
                case "BoatTrim":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(256, new Color(0.16f, 0.34f, 0.56f), 0.025f, 10f), false, 0.10f, 0.55f, Vector2.one);
                    break;
                // Props & Foliage
                case "Sandbag":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(128, new Color(0.62f, 0.55f, 0.40f), 0.06f, 22f), false, 0f, 0.12f, Vector2.one);
                    break;
                case "CrateWood":
                    m = BuildLitMat(matPath, key, MakeWoodPlankPixels(128, new Color(0.55f, 0.42f, 0.26f), 0.055f, 5), true, 0f, 0.24f, Vector2.one);
                    break;
                case "HazardYellow":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(128, new Color(0.82f, 0.64f, 0.16f), 0.04f, 14f), false, 0.08f, 0.35f, Vector2.one);
                    break;
                case "BarrelRed":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(128, new Color(0.66f, 0.19f, 0.16f), 0.04f, 16f), false, 0.40f, 0.42f, Vector2.one);
                    break;
                case "CoastalRock":
                    m = BuildLitMat(matPath, key, MakeStoneBlockPixels(256, new Color(0.42f, 0.43f, 0.41f), 0.08f), true, 0.02f, 0.20f, new Vector2(2f, 2f));
                    break;
                case "GlassPane":
                    m = BuildGlassMat(matPath, key);
                    break;
                case "EmissiveAmber":
                    m = BuildEmissiveMat(matPath, key, new Color(1.0f, 0.68f, 0.18f), 2.2f);
                    break;
                case "EmissiveGreen":
                    m = BuildEmissiveMat(matPath, key, new Color(0.22f, 0.95f, 0.45f), 2.0f);
                    break;
                case "OceanWater":
                    m = BuildOceanMat(matPath);
                    break;
                case "Seabed":
                    m = BuildLitMat(matPath, key, MakeNoisePixels(128, new Color(0.10f, 0.24f, 0.28f), 0.03f, 8f), false, 0f, 0.15f, Vector2.one);
                    break;
                default:
                    m = BuildLitMat(matPath, key, MakeNoisePixels(128, new Color(0.6f, 0.6f, 0.6f), 0.04f, 12f), false, 0f, 0.25f, Vector2.one);
                    break;
            }

            MatCache[key] = m;
            return m;
        }

        public static TerrainLayer CreateTerrainLayer(string name, Vector2 tileSize, Color baseColor, float noiseAmp, float freq, float metallic, float smoothness, float bumpScale = 0.7f)
        {
            EnsureDirectories();
            string path = $"{TerrainDir}/TL_BR_{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool create = layer == null;
            if (create) layer = new TerrainLayer();

            const int sz = 256;
            var pixels = MakeNoisePixels(sz, baseColor, noiseAmp, freq);
            var tex = SaveTextureAsset($"{TexDir}/T_Terrain_{name}.png", sz, pixels, false);
            var nrm = SaveTextureAsset($"{TexDir}/T_Terrain_{name}_N.png", sz, HeightToNormalPixels(pixels, sz, bumpScale * 3.0f), true);

            layer.diffuseTexture = tex;
            layer.normalMapTexture = nrm;
            layer.normalScale = bumpScale;
            layer.tileSize = tileSize;
            layer.metallic = metallic;
            layer.smoothness = smoothness;

            if (create) AssetDatabase.CreateAsset(layer, path);
            else EditorUtility.SetDirty(layer);
            return layer;
        }

        public static Material GetTerrainMaterial()
        {
            EnsureDirectories();
            var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
                throw new System.InvalidOperationException("Universal Render Pipeline/Terrain/Lit shader was not found.");

            string matPath = $"{MatDir}/Mat_BR_Terrain.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BR_Terrain" };
            else mat.shader = shader;

            if (create) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material BuildLitMat(string path, string key, Color[] pixels, bool withNormal, float metallic, float smoothness, Vector2 tiling)
        {
            int sz = Mathf.RoundToInt(Mathf.Sqrt(pixels.Length));
            var albedo = SaveTextureAsset($"{TexDir}/T_BR_{key}.png", sz, pixels, false);
            Texture2D normal = withNormal
                ? SaveTextureAsset($"{TexDir}/T_BR_{key}_N.png", sz, HeightToNormalPixels(pixels, sz, 2.8f), true)
                : null;

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BR_" + key };
            else mat.shader = shader;

            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetTextureScale("_BaseMap", tiling);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.85f);
                mat.SetTextureScale("_BumpMap", tiling);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.enableInstancing = true;

            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material BuildGlassMat(string path, string key)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BR_" + key };
            else mat.shader = shader;

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetColor("_BaseColor", new Color(0.28f, 0.48f, 0.56f, 0.52f));
            mat.SetFloat("_Metallic", 0.15f);
            mat.SetFloat("_Smoothness", 0.88f);
            mat.enableInstancing = true;

            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material BuildEmissiveMat(string path, string key, Color glowColor, float intensity)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BR_" + key };
            else mat.shader = shader;

            mat.SetColor("_BaseColor", glowColor);
            mat.SetColor("_EmissionColor", glowColor * intensity);
            mat.EnableKeyword("_EMISSION");
            mat.enableInstancing = true;

            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material BuildOceanMat(string path)
        {
            const int sz = 256;
            var ripplePixels = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float n1 = SeamlessNoise(u, v, 8f, 1.3f, 2.7f);
                float n2 = SeamlessNoise(u, v, 18f, 4.1f, 5.9f);
                float h = n1 * 0.65f + n2 * 0.35f;
                ripplePixels[y * sz + x] = new Color(h, h, h, 1f);
            }
            var normal = SaveTextureAsset($"{TexDir}/T_BR_OceanWater_N.png", sz, HeightToNormalPixels(ripplePixels, sz, 2.0f), true);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create) mat = new Material(shader) { name = "Mat_BR_OceanWater" };
            else mat.shader = shader;

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetColor("_BaseColor", new Color(0.06f, 0.42f, 0.56f, 0.86f));
            mat.SetFloat("_Metallic", 0.04f);
            mat.SetFloat("_Smoothness", 0.91f);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 0.38f);
            mat.SetTextureScale("_BumpMap", new Vector2(44f, 44f));
            mat.EnableKeyword("_NORMALMAP");

            if (create) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            return mat;
        }

        // ─────────────────────────────────────────────────────────────────
        // PIXEL GENERATORS (SEAMLESS)
        // ─────────────────────────────────────────────────────────────────
        private static Color[] MakeNoisePixels(int sz, Color baseCol, float amp, float freq)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float n = SeamlessNoise(u, v, freq, 2.1f, 3.7f) * 0.65f + SeamlessNoise(u, v, freq * 2.3f, 5.4f, 1.9f) * 0.35f;
                float delta = (n - 0.5f) * 2f * amp;
                p[y * sz + x] = ClampColor(baseCol.r + delta, baseCol.g + delta, baseCol.b + delta);
            }
            return p;
        }

        private static Color[] MakeCorrugatedPixels(int sz, Color baseCol, float amp, int ribCount, bool vertical)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float wave = Mathf.Sin((vertical ? u : v) * ribCount * Mathf.PI * 2f) * 0.5f + 0.5f;
                float grit = (SeamlessNoise(u, v, 14f, 1.2f, 4.4f) - 0.5f) * amp;
                float d = (wave - 0.5f) * amp * 1.4f + grit;
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] MakePanelPixels(int sz, Color baseCol, float amp, int grid)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float gx = Mathf.Repeat(u * grid, 1f);
                float gy = Mathf.Repeat(v * grid, 1f);
                bool seam = gx < 0.03f || gy < 0.03f;
                float n = (SeamlessNoise(u, v, 12f, 0.5f, 1.8f) - 0.5f) * amp;
                float d = seam ? -0.10f : n;
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] MakeConcretePixels(int sz, Color baseCol, float amp)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float gx = Mathf.Repeat(u * 2f, 1f);
                float gy = Mathf.Repeat(v * 2f, 1f);
                bool joint = gx < 0.016f || gy < 0.016f;
                float n = SeamlessNoise(u, v, 10f, 3.1f, 2.2f) * 0.6f + SeamlessNoise(u, v, 24f, 6.4f, 4.7f) * 0.4f;
                float d = (n - 0.5f) * amp * 2f + (joint ? -0.11f : 0f);
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] MakeStoneBlockPixels(int sz, Color baseCol, float amp)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                int row = Mathf.FloorToInt(v * 6f);
                float ox = (row % 2) * 0.5f;
                float bx = Mathf.Repeat(u * 3f + ox, 1f);
                float by = Mathf.Repeat(v * 6f, 1f);
                bool mortar = bx < 0.055f || by < 0.08f;
                float blockTone = ((Mathf.FloorToInt(u * 3f + ox) * 37 + row * 71) % 7 - 3) * 0.016f;
                float n = (SeamlessNoise(u, v, 18f, 2.2f, 3.3f) - 0.5f) * amp;
                float d = mortar ? -0.13f : (blockTone + n);
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] MakeRoofTilePixels(int sz, Color baseCol, float amp)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float arch = Mathf.Sin(Mathf.Repeat(u * 10f, 1f) * Mathf.PI);
                float course = Mathf.Repeat(v * 8f, 1f);
                bool lip = course < 0.11f;
                float n = (SeamlessNoise(u, v, 14f, 4.1f, 2.8f) - 0.5f) * amp;
                float d = (arch - 0.5f) * 0.08f + (lip ? -0.10f : 0f) + n;
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] MakeWoodPlankPixels(int sz, Color baseCol, float amp, int planks)
        {
            var p = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float v = y / (float)sz;
                float py = Mathf.Repeat(u * planks, 1f);
                int idx = Mathf.FloorToInt(u * planks);
                bool seam = py < 0.045f;
                float grain = Mathf.Sin((u * 40f + SeamlessNoise(u, v, 8f, 1f, 3f) * 4f) * Mathf.PI) * 0.5f * amp;
                float tone = ((idx * 29) % 5 - 2) * 0.018f;
                float d = seam ? -0.16f : (grain + tone);
                p[y * sz + x] = ClampColor(baseCol.r + d, baseCol.g + d, baseCol.b + d);
            }
            return p;
        }

        private static Color[] HeightToNormalPixels(Color[] src, int sz, float strength)
        {
            var nrm = new Color[sz * sz];
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float l = src[y * sz + ((x - 1 + sz) % sz)].grayscale;
                float r = src[y * sz + ((x + 1) % sz)].grayscale;
                float d = src[((y - 1 + sz) % sz) * sz + x].grayscale;
                float u = src[((y + 1) % sz) * sz + x].grayscale;
                Vector3 n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                nrm[y * sz + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            return nrm;
        }

        private static float SeamlessNoise(float u, float v, float freq, float ox, float oy)
        {
            float nx = Mathf.PerlinNoise(u * freq + ox, v * freq + oy);
            float n2 = Mathf.PerlinNoise((u - 1f) * freq + ox, v * freq + oy);
            float n3 = Mathf.PerlinNoise(u * freq + ox, (v - 1f) * freq + oy);
            float n4 = Mathf.PerlinNoise((u - 1f) * freq + ox, (v - 1f) * freq + oy);
            float a = Mathf.Lerp(nx, n2, u);
            float b = Mathf.Lerp(n3, n4, u);
            return Mathf.Lerp(a, b, v);
        }

        private static Color ClampColor(float r, float g, float b)
            => new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);

        private static Texture2D SaveTextureAsset(string path, int size, Color[] pixels, bool isNormal)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, isNormal);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = !isNormal;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 512;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ─────────────────────────────────────────────────────────────────
        // PROCEDURAL ARCHITECTURAL & PROP MESHES (UNIT-SCALED, PERSISTENT)
        // ─────────────────────────────────────────────────────────────────
        public static Mesh GetBeveledBlockMesh()
        {
            string path = $"{MeshDir}/M_BR_BeveledBlock.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_BeveledBlock", out bool existed);
            const int segs = 2;
            const float bevel = 0.04f;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

            foreach (var fn in normals)
            {
                var au = Mathf.Abs(fn.y) > 0.5f ? Vector3.right : Vector3.up;
                var av = Vector3.Cross(fn, au);
                int start = verts.Count;
                for (int y = 0; y <= segs; y++)
                for (int x = 0; x <= segs; x++)
                {
                    float fx = x / (float)segs;
                    float fy = y / (float)segs;
                    Vector3 pt = fn * 0.5f + au * (fx - 0.5f) + av * (fy - 0.5f);
                    Vector3 inner = new Vector3(
                        Mathf.Clamp(pt.x, -0.5f + bevel, 0.5f - bevel),
                        Mathf.Clamp(pt.y, -0.5f + bevel, 0.5f - bevel),
                        Mathf.Clamp(pt.z, -0.5f + bevel, 0.5f - bevel));
                    verts.Add(inner + (pt - inner).normalized * bevel);
                    uvs.Add(new Vector2(fx, fy));
                }
                for (int y = 0; y < segs; y++)
                for (int x = 0; x < segs; x++)
                {
                    int a = start + y * (segs + 1) + x;
                    int b = a + 1;
                    int c = a + segs + 1;
                    int d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            }

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        /// <summary>
        /// Thick curved Quonset/industrial barrel-vault shell spanning X [-0.5, 0.5], Z [-0.5, 0.5], Y [0, 1].
        /// Both exterior top and interior ceiling are visible.
        /// </summary>
        public static Mesh GetArchedShellMesh()
        {
            string path = $"{MeshDir}/M_BR_ArchedShell.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_ArchedShell", out bool existed);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            const int steps = 16;
            const float innerRatio = 0.88f;

            void AddStrip(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, float u0, float u1)
            {
                int i = verts.Count;
                verts.Add(a0); uvs.Add(new Vector2(u0, 0f));
                verts.Add(a1); uvs.Add(new Vector2(u0, 1f));
                verts.Add(b1); uvs.Add(new Vector2(u1, 1f));
                verts.Add(b0); uvs.Add(new Vector2(u1, 0f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            for (int s = 0; s < steps; s++)
            {
                float t0 = s / (float)steps;
                float t1 = (s + 1) / (float)steps;
                float a0 = t0 * Mathf.PI;
                float a1 = t1 * Mathf.PI;

                Vector3 out0 = new Vector3(-Mathf.Cos(a0) * 0.5f, Mathf.Sin(a0), 0f);
                Vector3 out1 = new Vector3(-Mathf.Cos(a1) * 0.5f, Mathf.Sin(a1), 0f);
                Vector3 in0 = new Vector3(out0.x * innerRatio, out0.y * innerRatio, 0f);
                Vector3 in1 = new Vector3(out1.x * innerRatio, out1.y * innerRatio, 0f);

                // Exterior arch (outward normal)
                AddStrip(out0 + Vector3.forward * 0.5f, out0 + Vector3.back * 0.5f, out1 + Vector3.back * 0.5f, out1 + Vector3.forward * 0.5f, t0, t1);
                // Interior arch (inward normal)
                AddStrip(in0 + Vector3.back * 0.5f, in0 + Vector3.forward * 0.5f, in1 + Vector3.forward * 0.5f, in1 + Vector3.back * 0.5f, t0, t1);
                // Front cap rim (+Z)
                AddStrip(in0 + Vector3.forward * 0.5f, out0 + Vector3.forward * 0.5f, out1 + Vector3.forward * 0.5f, in1 + Vector3.forward * 0.5f, t0, t1);
                // Back cap rim (-Z)
                AddStrip(out0 + Vector3.back * 0.5f, in0 + Vector3.back * 0.5f, in1 + Vector3.back * 0.5f, out1 + Vector3.back * 0.5f, t0, t1);
            }

            // Left & right springline soffit caps
            AddStrip(new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f * innerRatio, 0f, -0.5f), new Vector3(-0.5f * innerRatio, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f), 0f, 1f);
            AddStrip(new Vector3(0.5f * innerRatio, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f * innerRatio, 0f, 0.5f), 0f, 1f);

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        public static Mesh GetGableRoofMesh()
        {
            string path = $"{MeshDir}/M_BR_GableRoof.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_GableRoof", out bool existed);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0.5f, 1f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            Vector3 fl = new(-0.5f, 0f, 0.5f), fr = new(0.5f, 0f, 0.5f), fTop = new(0f, 1f, 0.5f);
            Vector3 bl = new(-0.5f, 0f, -0.5f), br = new(0.5f, 0f, -0.5f), bTop = new(0f, 1f, -0.5f);

            Quad(bl, fl, fTop, bTop);
            Quad(fr, br, bTop, fTop);
            Quad(fl, bl, br, fr);
            Tri(fl, fr, fTop);
            Tri(br, bl, bTop);

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        public static Mesh GetHipRoofMesh()
        {
            string path = $"{MeshDir}/M_BR_HipRoof.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_HipRoof", out bool existed);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0.5f, 1f));
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            Vector3 fl = new(-0.5f, 0f, 0.5f), fr = new(0.5f, 0f, 0.5f);
            Vector3 bl = new(-0.5f, 0f, -0.5f), br = new(0.5f, 0f, -0.5f);
            Vector3 rF = new(0f, 1f, 0.24f), rB = new(0f, 1f, -0.24f);

            Quad(bl, fl, rF, rB);
            Quad(fr, br, rB, rF);
            Tri(fl, fr, rF);
            Tri(br, bl, rB);
            Quad(fl, bl, br, fr);

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        /// <summary>
        /// Concave parabolic radar reflector dish opening along +Z, unit radius 0.5m, depth 0.22m.
        /// </summary>
        public static Mesh GetParabolicDishMesh()
        {
            string path = $"{MeshDir}/M_BR_ParabolicDish.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_ParabolicDish", out bool existed);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            const int rings = 6;
            const int segs = 24;
            const float radius = 0.5f;
            const float depth = 0.22f;
            const float thickness = 0.035f;

            void BuildSurface(bool back)
            {
                int offset = verts.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float frac = r / (float)rings;
                    float rad = frac * radius;
                    float z = frac * frac * depth - (back ? thickness : 0f);
                    for (int s = 0; s <= segs; s++)
                    {
                        float ang = (s / (float)segs) * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, z));
                        uvs.Add(new Vector2(s / (float)segs, frac));
                    }
                }
                int row = segs + 1;
                for (int r = 0; r < rings; r++)
                for (int s = 0; s < segs; s++)
                {
                    int a = offset + r * row + s;
                    int b = a + 1;
                    int c = a + row;
                    int d = c + 1;
                    if (!back)
                    {
                        tris.Add(a); tris.Add(c); tris.Add(b);
                        tris.Add(b); tris.Add(c); tris.Add(d);
                    }
                    else
                    {
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(b); tris.Add(d); tris.Add(c);
                    }
                }
            }

            BuildSurface(false);
            BuildSurface(true);

            // Outer rim band
            int rimStart = verts.Count;
            for (int s = 0; s <= segs; s++)
            {
                float ang = (s / (float)segs) * Mathf.PI * 2f;
                float x = Mathf.Cos(ang) * radius;
                float y = Mathf.Sin(ang) * radius;
                verts.Add(new Vector3(x, y, depth)); uvs.Add(new Vector2(s / (float)segs, 0f));
                verts.Add(new Vector3(x, y, depth - thickness)); uvs.Add(new Vector2(s / (float)segs, 1f));
            }
            for (int s = 0; s < segs; s++)
            {
                int a = rimStart + s * 2;
                tris.Add(a); tris.Add(a + 2); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(a + 2); tris.Add(a + 3);
            }

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        public static Mesh GetCylinderMesh(int sides = 14)
        {
            string path = $"{MeshDir}/M_BR_Cylinder{sides}.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, "M_BR_Cylinder" + sides, out bool existed);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int sideStart = verts.Count;
            for (int i = 0; i <= sides; i++)
            {
                float u = i / (float)sides;
                float ang = u * Mathf.PI * 2f;
                float x = Mathf.Cos(ang) * 0.5f;
                float z = Mathf.Sin(ang) * 0.5f;
                verts.Add(new Vector3(x, -0.5f, z)); uvs.Add(new Vector2(u, 0f));
                verts.Add(new Vector3(x, 0.5f, z)); uvs.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = sideStart + i * 2;
                tris.Add(a); tris.Add(a + 1); tris.Add(a + 3);
                tris.Add(a); tris.Add(a + 3); tris.Add(a + 2);
            }

            void Cap(float y, bool flip)
            {
                int c = verts.Count;
                verts.Add(new Vector3(0f, y, 0f)); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= sides; i++)
                {
                    float ang = (i / (float)sides) * Mathf.PI * 2f;
                    float x = Mathf.Cos(ang) * 0.5f;
                    float z = Mathf.Sin(ang) * 0.5f;
                    verts.Add(new Vector3(x, y, z)); uvs.Add(new Vector2(x + 0.5f, z + 0.5f));
                }
                for (int i = 0; i < sides; i++)
                {
                    if (!flip) { tris.Add(c); tris.Add(c + 1 + i); tris.Add(c + 2 + i); }
                    else { tris.Add(c); tris.Add(c + 2 + i); tris.Add(c + 1 + i); }
                }
            }
            Cap(0.5f, true);
            Cap(-0.5f, false);

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        public static Mesh GetCoastalRockMesh(int variant)
        {
            string path = $"{MeshDir}/M_BR_Rock_{variant}.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, $"M_BR_Rock_{variant}", out bool existed);
            var baseDirs = new List<Vector3>();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] ico =
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            foreach (var v in ico) baseDirs.Add(v.normalized);
            int[] idx =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            var triList = new List<int>(idx);
            var midCache = new Dictionary<long, int>();

            int Mid(int a, int b)
            {
                long k = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                if (midCache.TryGetValue(k, out int m)) return m;
                m = baseDirs.Count;
                baseDirs.Add(((baseDirs[a] + baseDirs[b]) * 0.5f).normalized);
                midCache[k] = m;
                return m;
            }

            // 1 subdivision gives crisp faceted coastal granite look without high poly bloat
            var nextTris = new List<int>();
            for (int i = 0; i < triList.Count; i += 3)
            {
                int a = triList[i], b = triList[i + 1], c = triList[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                nextTris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }

            float seed = 3.1f + variant * 5.7f;
            for (int i = 0; i < baseDirs.Count; i++)
            {
                Vector3 d = baseDirs[i];
                float n = Mathf.PerlinNoise(d.x * 2.1f + seed, d.z * 2.1f + d.y * 1.3f + seed);
                float r = 0.50f * (0.76f + 0.44f * n);
                Vector3 p = new Vector3(d.x * r * 1.15f, d.y * r * 0.72f, d.z * r);
                if (p.y < -0.22f) p.y = -0.22f;
                verts.Add(p);
                uvs.Add(new Vector2(Mathf.Atan2(d.z, d.x) / (Mathf.PI * 2f) + 0.5f, d.y * 0.5f + 0.5f));
            }
            tris.AddRange(nextTris);

            return FinalizeMesh(mesh, path, existed, verts, uvs, tris);
        }

        /// <summary>
        /// High-detail multi-faceted natural boulder mesh (2 icosphere subdivisions + layered crag displacement)
        /// for large central tactical rock cover outcrops.
        /// </summary>
        public static Mesh GetLargeNaturalRockMesh(int variant)
        {
            string path = $"{MeshDir}/M_BR_LargeRock_{variant}.asset";
            if (TryGetMesh(path, out var cached)) return cached;

            var mesh = CreateOrClearMesh(path, $"M_BR_LargeRock_{variant}", out bool existed);
            var dirs = new List<Vector3>();
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] ico =
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            foreach (var v in ico) dirs.Add(v.normalized);
            var triList = new List<int>(new[]
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            });
            var midCache = new Dictionary<long, int>();

            int Mid(int a, int b)
            {
                long k = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                if (midCache.TryGetValue(k, out int m)) return m;
                m = dirs.Count;
                dirs.Add(((dirs[a] + dirs[b]) * 0.5f).normalized);
                midCache[k] = m;
                return m;
            }

            for (int sub = 0; sub < 2; sub++)
            {
                var next = new List<int>(triList.Count * 4);
                for (int i = 0; i < triList.Count; i += 3)
                {
                    int a = triList[i], b = triList[i + 1], c = triList[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                triList = next;
            }

            float seed = 9.4f + variant * 7.3f;
            var verts = new List<Vector3>(dirs.Count);
            var uvs = new List<Vector2>(dirs.Count);
            for (int i = 0; i < dirs.Count; i++)
            {
                Vector3 d = dirs[i];
                float n1 = Mathf.PerlinNoise(d.x * 1.9f + seed, d.z * 1.9f + d.y * 1.4f + seed);
                float n2 = Mathf.PerlinNoise(d.x * 4.2f + seed * 1.7f, d.z * 4.2f + d.y * 2.1f);
                float ridge = Mathf.Abs(n1 - 0.5f) * 0.35f;
                float r = 0.50f * (0.72f + 0.42f * n1 + 0.18f * n2 - ridge);
                Vector3 p = new(d.x * r * 1.24f, d.y * r * 0.84f, d.z * r * 1.05f);
                if (p.y < -0.24f) p.y = -0.24f;
                verts.Add(p);
                uvs.Add(new Vector2(Mathf.Atan2(d.z, d.x) / (Mathf.PI * 2f) + 0.5f, d.y * 0.5f + 0.5f));
            }

            return FinalizeMesh(mesh, path, existed, verts, uvs, triList);
        }

        // ─────────────────────────────────────────────────────────────────
        // INTERNAL UTILITIES
        // ─────────────────────────────────────────────────────────────────
        public static GameObject SavePrefab(GameObject root, string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static void MarkEnvironmentStatic(GameObject root)
        {
            int envLayer = LayerMask.NameToLayer("Environment");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
                if (envLayer >= 0) t.gameObject.layer = envLayer;
            }
        }

        private static bool TryGetMesh(string path, out Mesh mesh)
        {
            if (MeshCache.TryGetValue(path, out mesh) && mesh != null) return true;
            mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null && mesh.vertexCount > 0)
            {
                MeshCache[path] = mesh;
                return true;
            }
            return false;
        }

        private static Mesh CreateOrClearMesh(string path, string name, out bool existed)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            existed = mesh != null;
            if (!existed) mesh = new Mesh { name = name };
            else mesh.Clear();
            return mesh;
        }

        private static Mesh FinalizeMesh(Mesh mesh, string path, bool existed, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (!existed) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            MeshCache[path] = mesh;
            return mesh;
        }
    }
}
