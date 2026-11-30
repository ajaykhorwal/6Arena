using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using SixArena.Core;

namespace SixArena.Editor
{
    /// <summary>
    /// Phase 1 project foundation setup: installs Netcode for GameObjects, configures and persists
    /// Tags/Layers, Physics Collision Matrix, TimeManager (60 Hz), PlayerSettings, URP Quality Presets,
    /// and logs compilation & package verification to Logs/6Arena_Phase1_Setup.log.
    /// </summary>
    [InitializeOnLoad]
    public static class ArenaProjectSetup
    {
        private const string NgoPackageId = "com.unity.netcode.gameobjects";
        private const string TransportPackageId = "com.unity.transport";
        private const string SetupDoneSessionKey = "SixArena_Phase1_AutoRan_v3";
        private const string NgoRequestedSessionKey = "SixArena_Phase1_NGORequested_v3";

        private static AddRequest _addNgoRequest;
        private static int _lastCompileErrors;
        private static int _lastCompileWarnings;
        private static readonly List<string> _compileMessages = new List<string>();

        static ArenaProjectSetup()
        {
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
            EditorApplication.delayCall += RunAutomaticPhase1Check;
        }

        private static void OnAssemblyCompilationFinished(string assemblyPath, CompilerMessage[] messages)
        {
            if (messages == null) return;
            foreach (CompilerMessage msg in messages)
            {
                if (msg.type == CompilerMessageType.Error)
                {
                    _lastCompileErrors++;
                    _compileMessages.Add($"[ERROR] {Path.GetFileName(assemblyPath)}: {msg.message} ({msg.file}:{msg.line})");
                }
                else if (msg.type == CompilerMessageType.Warning && msg.file != null && msg.file.Contains("6Arena"))
                {
                    _lastCompileWarnings++;
                    _compileMessages.Add($"[WARN] {Path.GetFileName(assemblyPath)}: {msg.message} ({msg.file}:{msg.line})");
                }
            }
        }

        private static void RunAutomaticPhase1Check()
        {
            if (SessionState.GetBool(SetupDoneSessionKey, false))
            {
                return;
            }
            SessionState.SetBool(SetupDoneSessionKey, true);
            ExecuteFullPhase1Setup(forcePackageCheck: false);
        }

        [MenuItem("6Arena/Setup/1. Run Phase 1 Foundation Setup")]
        public static void RunFullPhase1SetupMenu()
        {
            ExecuteFullPhase1Setup(forcePackageCheck: true);
            Debug.Log("[6Arena] Phase 1 foundation setup completed. See Logs/6Arena_Phase1_Setup.log.");
        }

        private static void ExecuteFullPhase1Setup(bool forcePackageCheck)
        {
            ConfigureTagsAndLayers();
            ConfigureTimeManager();
            ConfigurePlayerAndPhysicsSettings();
            ArenaQualitySetup.ConfigureUrpQualityPresets();
            EnsureNetworkingPackagesInstalled(forcePackageCheck);
            PersistProjectSettingsToDisk();
            WriteVerificationLog();
        }

        [MenuItem("6Arena/Setup/2. Write Verification Report")]
        public static void WriteVerificationLog()
        {
            string projectRoot = Directory.GetCurrentDirectory();
            string logPath = Path.Combine(projectRoot, "Logs", "6Arena_Phase1_Setup.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

            var registered = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            var ngoPkg = registered.FirstOrDefault(p => p.name == NgoPackageId);
            var transportPkg = registered.FirstOrDefault(p => p.name == TransportPackageId);
            var urpPkg = registered.FirstOrDefault(p => p.name == "com.unity.render-pipelines.universal");
            var inputPkg = registered.FirstOrDefault(p => p.name == "com.unity.inputsystem");

            string editorDir = Path.GetDirectoryName(EditorApplication.applicationPath)!;
            string dedicatedServerModuleDir = Path.Combine(editorDir, "Data", "PlaybackEngines", "windowsdedicatedserversupport");
            bool hasDedicatedServerModule = Directory.Exists(dedicatedServerModuleDir);

            var sb = new StringBuilder();
            sb.AppendLine($"6Arena Phase 1 Verification - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Unity Version: {Application.unityVersion}");
            sb.AppendLine($"Product Name: {PlayerSettings.productName}");
            sb.AppendLine($"Company Name: {PlayerSettings.companyName}");
            sb.AppendLine($"Run In Background: {PlayerSettings.runInBackground}");
            sb.AppendLine($"Resizable Window: {PlayerSettings.resizableWindow}");
            sb.AppendLine($"Dedicated Server Optimizations: {PlayerSettings.dedicatedServerOptimizations}");
            sb.AppendLine($"Fixed Timestep: {Time.fixedDeltaTime:F6}s ({Mathf.RoundToInt(1f / Time.fixedDeltaTime)} Hz)");
            sb.AppendLine();
            sb.AppendLine("Registered Packages:");
            sb.AppendLine($"  - {NgoPackageId}: {(ngoPkg != null ? ngoPkg.version : "NOT INSTALLED")}");
            sb.AppendLine($"  - {TransportPackageId}: {(transportPkg != null ? transportPkg.version : "NOT INSTALLED")}");
            sb.AppendLine($"  - com.unity.render-pipelines.universal: {(urpPkg != null ? urpPkg.version : "NOT INSTALLED")}");
            sb.AppendLine($"  - com.unity.inputsystem: {(inputPkg != null ? inputPkg.version : "NOT INSTALLED")}");
            sb.AppendLine();
            sb.AppendLine($"Quality Levels ({QualitySettings.names.Length}): {string.Join(", ", QualitySettings.names)}");
            sb.AppendLine($"Active Quality Level: {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            sb.AppendLine($"Native Windows Dedicated Server Module Present: {hasDedicatedServerModule} ({dedicatedServerModuleDir})");
            sb.AppendLine();
            sb.AppendLine("Configured Layers:");
            string[] layers =
            {
                GameConstants.LayerPlayer,
                GameConstants.LayerLocalPlayerModel,
                GameConstants.LayerRemotePlayerModel,
                GameConstants.LayerHitbox,
                GameConstants.LayerEnvironment,
                GameConstants.LayerDestructible,
                GameConstants.LayerProjectile,
                GameConstants.LayerWeaponPreview,
                GameConstants.LayerMinimapOnly
            };
            foreach (string layer in layers)
            {
                sb.AppendLine($"  - {layer}: index {LayerMask.NameToLayer(layer)}");
            }

            int hitbox = LayerMask.NameToLayer(GameConstants.LayerHitbox);
            int projectile = LayerMask.NameToLayer(GameConstants.LayerProjectile);
            int player = LayerMask.NameToLayer(GameConstants.LayerPlayer);
            int localModel = LayerMask.NameToLayer(GameConstants.LayerLocalPlayerModel);
            sb.AppendLine();
            sb.AppendLine("Physics Collision Checks:");
            sb.AppendLine($"  - Ignore(Hitbox, Player): {(hitbox >= 0 && player >= 0 && Physics.GetIgnoreLayerCollision(hitbox, player))}");
            sb.AppendLine($"  - Ignore(Hitbox, Projectile): {(hitbox >= 0 && projectile >= 0 && Physics.GetIgnoreLayerCollision(hitbox, projectile))}");
            sb.AppendLine($"  - Ignore(LocalPlayerModel, Player): {(localModel >= 0 && player >= 0 && Physics.GetIgnoreLayerCollision(localModel, player))}");
            sb.AppendLine();
            sb.AppendLine($"6Arena Compilation Errors Observed: {_lastCompileErrors}");
            sb.AppendLine($"6Arena Compilation Warnings Observed: {_lastCompileWarnings}");
            foreach (string msg in _compileMessages)
            {
                sb.AppendLine($"  {msg}");
            }

            File.WriteAllText(logPath, sb.ToString());
        }

        private static void EnsureNetworkingPackagesInstalled(bool forceRequest)
        {
            var registered = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            if (registered.Any(p => p.name == NgoPackageId))
            {
                return;
            }

            if (!forceRequest && SessionState.GetBool(NgoRequestedSessionKey, false))
            {
                return;
            }

            SessionState.SetBool(NgoRequestedSessionKey, true);
            Debug.Log($"[6Arena] Requesting Unity Package Manager installation of {NgoPackageId}...");
            _addNgoRequest = Client.Add(NgoPackageId);
            EditorApplication.update += PollPackageAddRequest;
        }

        private static void PollPackageAddRequest()
        {
            if (_addNgoRequest == null || !_addNgoRequest.IsCompleted)
            {
                return;
            }

            EditorApplication.update -= PollPackageAddRequest;
            if (_addNgoRequest.Status == StatusCode.Success)
            {
                Debug.Log($"[6Arena] Installed {_addNgoRequest.Result.packageId} ({_addNgoRequest.Result.version}).");
            }
            else if (_addNgoRequest.Status >= StatusCode.Failure)
            {
                Debug.LogError($"[6Arena] Failed to install {NgoPackageId}: {_addNgoRequest.Error?.message}");
            }

            _addNgoRequest = null;
            WriteVerificationLog();
        }

        private static void ConfigureTagsAndLayers()
        {
            UnityEngine.Object[] tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (tagManagerAssets == null || tagManagerAssets.Length == 0)
            {
                Debug.LogError("[6Arena] Could not load ProjectSettings/TagManager.asset");
                return;
            }

            SerializedObject tagManager = new SerializedObject(tagManagerAssets[0]);
            SerializedProperty tagsProp = tagManager.FindProperty("tags");
            SerializedProperty layersProp = tagManager.FindProperty("layers");

            string[] requiredTags =
            {
                GameConstants.TagSpawnPoint,
                GameConstants.TagDestructible,
                GameConstants.TagWeaponPreview,
                GameConstants.TagHitboxHead,
                GameConstants.TagHitboxBody,
                GameConstants.TagHitboxLimb,
                GameConstants.TagIndoorAudioZone,
                GameConstants.TagDoor
            };

            foreach (string tag in requiredTags)
            {
                AddTagIfMissing(tagsProp, tag);
            }

            var desiredLayers = new Dictionary<int, string>
            {
                { 6, GameConstants.LayerPlayer },
                { 7, GameConstants.LayerLocalPlayerModel },
                { 8, GameConstants.LayerRemotePlayerModel },
                { 9, GameConstants.LayerHitbox },
                { 10, GameConstants.LayerEnvironment },
                { 11, GameConstants.LayerDestructible },
                { 12, GameConstants.LayerProjectile },
                { 13, GameConstants.LayerWeaponPreview },
                { 14, GameConstants.LayerMinimapOnly }
            };

            foreach (var kvp in desiredLayers)
            {
                SetLayerSlot(layersProp, kvp.Key, kvp.Value);
            }

            tagManager.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(tagManagerAssets[0]);
        }

        private static void ConfigureTimeManager()
        {
            UnityEngine.Object[] timeAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset");
            if (timeAssets != null && timeAssets.Length > 0)
            {
                SerializedObject timeSo = new SerializedObject(timeAssets[0]);
                SerializedProperty fixedTimestep = timeSo.FindProperty("Fixed Timestep");
                if (fixedTimestep != null)
                {
                    fixedTimestep.floatValue = 1f / GameConstants.ServerSimulationTickRate;
                    timeSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(timeAssets[0]);
                }
            }
            Time.fixedDeltaTime = 1f / GameConstants.ServerSimulationTickRate;
        }

        private static void AddTagIfMissing(SerializedProperty tagsProp, string tag)
        {
            for (int i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag)
                {
                    return;
                }
            }

            int idx = tagsProp.arraySize;
            tagsProp.InsertArrayElementAtIndex(idx);
            tagsProp.GetArrayElementAtIndex(idx).stringValue = tag;
        }

        private static void SetLayerSlot(SerializedProperty layersProp, int slot, string layerName)
        {
            if (slot < 0 || slot >= layersProp.arraySize)
            {
                return;
            }

            SerializedProperty elem = layersProp.GetArrayElementAtIndex(slot);
            if (string.IsNullOrEmpty(elem.stringValue) || elem.stringValue == layerName)
            {
                elem.stringValue = layerName;
                return;
            }

            for (int i = 6; i < layersProp.arraySize; i++)
            {
                if (layersProp.GetArrayElementAtIndex(i).stringValue == layerName)
                {
                    return;
                }
            }

            for (int i = 6; i < layersProp.arraySize; i++)
            {
                SerializedProperty candidate = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(candidate.stringValue))
                {
                    candidate.stringValue = layerName;
                    return;
                }
            }
        }

        private static void ConfigurePlayerAndPhysicsSettings()
        {
            PlayerSettings.companyName = "6ArenaStudio";
            PlayerSettings.productName = GameConstants.GameTitle;
            PlayerSettings.runInBackground = true;
            PlayerSettings.dedicatedServerOptimizations = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.resizableWindow = true;

            int playerLayer = LayerMask.NameToLayer(GameConstants.LayerPlayer);
            int localModelLayer = LayerMask.NameToLayer(GameConstants.LayerLocalPlayerModel);
            int remoteModelLayer = LayerMask.NameToLayer(GameConstants.LayerRemotePlayerModel);
            int hitboxLayer = LayerMask.NameToLayer(GameConstants.LayerHitbox);
            int previewLayer = LayerMask.NameToLayer(GameConstants.LayerWeaponPreview);
            int minimapLayer = LayerMask.NameToLayer(GameConstants.LayerMinimapOnly);
            int projectileLayer = LayerMask.NameToLayer(GameConstants.LayerProjectile);

            if (localModelLayer >= 0 && playerLayer >= 0)
            {
                Physics.IgnoreLayerCollision(localModelLayer, playerLayer, true);
            }

            if (hitboxLayer >= 0)
            {
                for (int i = 0; i < 32; i++)
                {
                    bool collideWithProjectiles = (i == projectileLayer);
                    Physics.IgnoreLayerCollision(hitboxLayer, i, !collideWithProjectiles);
                }
            }

            if (remoteModelLayer >= 0 && playerLayer >= 0)
            {
                Physics.IgnoreLayerCollision(remoteModelLayer, playerLayer, true);
            }

            if (previewLayer >= 0)
            {
                for (int i = 0; i < 32; i++)
                {
                    Physics.IgnoreLayerCollision(previewLayer, i, i != previewLayer);
                }
            }

            if (minimapLayer >= 0)
            {
                for (int i = 0; i < 32; i++)
                {
                    Physics.IgnoreLayerCollision(minimapLayer, i, true);
                }
            }

            UnityEngine.Object[] dynAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
            if (dynAssets != null && dynAssets.Length > 0)
            {
                EditorUtility.SetDirty(dynAssets[0]);
            }
        }

        private static void PersistProjectSettingsToDisk()
        {
            AssetDatabase.SaveAssets();
            EditorApplication.ExecuteMenuItem("File/Save Project");
        }
    }
}
