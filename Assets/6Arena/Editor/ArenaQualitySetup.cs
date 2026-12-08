using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SixArena.Editor
{
    /// <summary>
    /// Creates and configures URP Quality Presets (LOW, MEDIUM, HIGH, ULTRA) in Assets/6Arena/Settings
    /// and binds them to ProjectSettings/QualitySettings.asset.
    /// </summary>
    public static class ArenaQualitySetup
    {
        private const string BaseUrpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        private const string SettingsFolder = "Assets/6Arena/Settings";

        private readonly struct PresetSpec
        {
            public readonly string Name;
            public readonly string AssetFile;
            public readonly float RenderScale;
            public readonly int Msaa;
            public readonly int MainShadowRes;
            public readonly int AddShadowRes;
            public readonly float ShadowDistance;
            public readonly int Cascades;
            public readonly bool SoftShadows;
            public readonly int SoftShadowQuality;
            public readonly bool Hdr;
            public readonly float LodBias;
            public readonly int Aniso;
            public readonly int SkinWeights;

            public PresetSpec(
                string name, string assetFile, float renderScale, int msaa,
                int mainShadowRes, int addShadowRes, float shadowDistance, int cascades,
                bool softShadows, int softShadowQuality, bool hdr, float lodBias, int aniso, int skinWeights)
            {
                Name = name;
                AssetFile = assetFile;
                RenderScale = renderScale;
                Msaa = msaa;
                MainShadowRes = mainShadowRes;
                AddShadowRes = addShadowRes;
                ShadowDistance = shadowDistance;
                Cascades = cascades;
                SoftShadows = softShadows;
                SoftShadowQuality = softShadowQuality;
                Hdr = hdr;
                LodBias = lodBias;
                Aniso = aniso;
                SkinWeights = skinWeights;
            }
        }

        private static readonly PresetSpec[] Specs =
        {
            new PresetSpec("LOW",    "URP_Low.asset",    0.85f, 1,  512,  256,  50f, 2, false, 0, false, 0.7f, 0, 2),
            new PresetSpec("MEDIUM", "URP_Medium.asset", 1.00f, 1, 1024,  512,  80f, 3, true,  1, true,  1.0f, 1, 4),
            new PresetSpec("HIGH",   "URP_High.asset",   1.00f, 2, 2048, 1024, 120f, 4, true,  2, true,  1.5f, 2, 4),
            new PresetSpec("ULTRA",  "URP_Ultra.asset",  1.00f, 4, 4096, 2048, 160f, 4, true,  3, true,  2.0f, 2, 4)
        };

        [MenuItem("6Arena/Setup/Configure URP Quality Presets")]
        public static void ConfigureUrpQualityPresets()
        {
            UniversalRenderPipelineAsset baseAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(BaseUrpAssetPath);
            if (baseAsset == null)
            {
                Debug.LogError($"[6Arena] Base URP asset not found at {BaseUrpAssetPath}");
                return;
            }

            Directory.CreateDirectory(SettingsFolder);
            var urpAssets = new UniversalRenderPipelineAsset[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                urpAssets[i] = CreateOrUpdateUrpPreset(baseAsset, Specs[i]);
            }

            ApplyToQualitySettingsAsset(urpAssets);
            AssetDatabase.SaveAssets();
        }

        private static UniversalRenderPipelineAsset CreateOrUpdateUrpPreset(UniversalRenderPipelineAsset baseAsset, PresetSpec spec)
        {
            string targetPath = $"{SettingsFolder}/{spec.AssetFile}";
            UniversalRenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(targetPath);
            if (asset == null)
            {
                AssetDatabase.CopyAsset(BaseUrpAssetPath, targetPath);
                AssetDatabase.ImportAsset(targetPath);
                asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(targetPath);
            }

            if (asset == null)
            {
                Debug.LogError($"[6Arena] Failed to load cloned URP asset at {targetPath}");
                return baseAsset;
            }

            SerializedObject so = new SerializedObject(asset);
            SetFloat(so, "m_RenderScale", spec.RenderScale);
            SetInt(so, "m_MSAA", spec.Msaa);
            SetInt(so, "m_MainLightShadowmapResolution", spec.MainShadowRes);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", spec.AddShadowRes);
            SetFloat(so, "m_ShadowDistance", spec.ShadowDistance);
            SetInt(so, "m_ShadowCascadeCount", spec.Cascades);
            SetBool(so, "m_SoftShadowsSupported", spec.SoftShadows);
            SetInt(so, "m_SoftShadowQuality", spec.SoftShadowQuality);
            SetBool(so, "m_SupportsHDR", spec.Hdr);
            SetBool(so, "m_EnableLODCrossFade", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void ApplyToQualitySettingsAsset(UniversalRenderPipelineAsset[] urpAssets)
        {
            Object[] qsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (qsAssets == null || qsAssets.Length == 0)
            {
                Debug.LogError("[6Arena] Could not load ProjectSettings/QualitySettings.asset");
                return;
            }

            SerializedObject qs = new SerializedObject(qsAssets[0]);
            SerializedProperty listProp = qs.FindProperty("m_QualitySettings");
            if (listProp == null || listProp.arraySize == 0)
            {
                return;
            }

            // Use existing PC (or last) entry as template so all Unity 6 fields stay initialized.
            int templateIndex = listProp.arraySize - 1;
            while (listProp.arraySize < Specs.Length)
            {
                listProp.InsertArrayElementAtIndex(templateIndex);
            }
            while (listProp.arraySize > Specs.Length)
            {
                listProp.DeleteArrayElementAtIndex(listProp.arraySize - 1);
            }

            for (int i = 0; i < Specs.Length; i++)
            {
                SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                PresetSpec spec = Specs[i];

                SetString(elem, "name", spec.Name);
                SetObject(elem, "customRenderPipeline", urpAssets[i]);
                SetFloat(elem, "shadowDistance", spec.ShadowDistance);
                SetInt(elem, "shadowCascades", spec.Cascades);
                SetInt(elem, "shadowResolution", i);
                SetFloat(elem, "lodBias", spec.LodBias);
                SetInt(elem, "anisotropicTextures", spec.Aniso);
                SetInt(elem, "skinWeights", spec.SkinWeights);
                SetInt(elem, "antiAliasing", 0); // URP manages MSAA on the URP asset
                SetInt(elem, "vSyncCount", 0);
                SetBool(elem, "enableLODCrossFade", true);
                SetBool(elem, "streamingMipmapsActive", true);

                SerializedProperty excluded = elem.FindPropertyRelative("excludedTargetPlatforms");
                if (excluded != null)
                {
                    excluded.ClearArray();
                }
            }

            // Default Standalone to MEDIUM (index 1) and Server to LOW (index 0).
            SerializedProperty currentQuality = qs.FindProperty("m_CurrentQuality");
            if (currentQuality != null)
            {
                currentQuality.intValue = 1;
            }

            SerializedProperty perPlatform = qs.FindProperty("m_PerPlatformDefaultQuality");
            if (perPlatform != null)
            {
                for (int i = 0; i < perPlatform.arraySize; i++)
                {
                    SerializedProperty pair = perPlatform.GetArrayElementAtIndex(i);
                    SerializedProperty key = pair.FindPropertyRelative("first");
                    SerializedProperty val = pair.FindPropertyRelative("second");
                    if (key != null && val != null)
                    {
                        if (key.stringValue == "Standalone") val.intValue = 1;
                        else if (key.stringValue == "Server") val.intValue = 0;
                    }
                }
            }

            qs.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(qsAssets[0]);
        }

        private static void SetInt(SerializedObject obj, string prop, int val)
        {
            SerializedProperty p = obj.FindProperty(prop);
            SetIntProperty(p, val);
        }

        private static void SetFloat(SerializedObject obj, string prop, float val)
        {
            SerializedProperty p = obj.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }

        private static void SetBool(SerializedObject obj, string prop, bool val)
        {
            SerializedProperty p = obj.FindProperty(prop);
            SetBoolProperty(p, val);
        }

        private static void SetInt(SerializedProperty parent, string prop, int val)
        {
            SerializedProperty p = parent.FindPropertyRelative(prop);
            SetIntProperty(p, val);
        }

        private static void SetFloat(SerializedProperty parent, string prop, float val)
        {
            SerializedProperty p = parent.FindPropertyRelative(prop);
            if (p != null) p.floatValue = val;
        }

        private static void SetBool(SerializedProperty parent, string prop, bool val)
        {
            SerializedProperty p = parent.FindPropertyRelative(prop);
            SetBoolProperty(p, val);
        }

        private static void SetIntProperty(SerializedProperty p, int val)
        {
            if (p == null)
                return;

            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer:
                    p.intValue = val;
                    break;
                case SerializedPropertyType.Enum:
                    p.enumValueIndex = Mathf.Clamp(val, 0, p.enumNames.Length - 1);
                    break;
                case SerializedPropertyType.Boolean:
                    p.boolValue = val != 0;
                    break;
                case SerializedPropertyType.Float:
                    p.floatValue = val;
                    break;
                default:
                    Debug.LogWarning($"[6Arena] Quality property '{p.propertyPath}' has unsupported integer target type {p.propertyType}; no assignment was made.");
                    break;
            }
        }

        private static void SetBoolProperty(SerializedProperty p, bool val)
        {
            if (p == null)
                return;

            if (p.propertyType == SerializedPropertyType.Boolean)
            {
                p.boolValue = val;
                return;
            }

            if (p.propertyType == SerializedPropertyType.Integer)
            {
                p.intValue = val ? 1 : 0;
                return;
            }

            if (p.propertyType == SerializedPropertyType.Enum)
            {
                p.enumValueIndex = val ? Mathf.Min(1, p.enumNames.Length - 1) : 0;
                return;
            }

            Debug.LogWarning($"[6Arena] Quality property '{p.propertyPath}' has unsupported boolean target type {p.propertyType}; no assignment was made.");
        }

        private static void SetString(SerializedProperty parent, string prop, string val)
        {
            SerializedProperty p = parent.FindPropertyRelative(prop);
            if (p != null) p.stringValue = val;
        }

        private static void SetObject(SerializedProperty parent, string prop, Object val)
        {
            SerializedProperty p = parent.FindPropertyRelative(prop);
            if (p != null) p.objectReferenceValue = val;
        }
    }
}
