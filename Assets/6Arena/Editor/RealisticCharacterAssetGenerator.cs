using System;
using System.Collections.Generic;
using System.IO;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Multiplayer;
using SixArena.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace SixArena.Editor
{
    /// <summary>
    /// Configures all 10 external CC0 realistic human characters as Humanoid rigs with URP Lit PBR materials,
    /// builds the shared SixArena Humanoid AnimatorController (Blend Trees, UpperBody AvatarMask, IK),
    /// and generates playable character prefabs in Assets/6Arena/Prefabs/Characters/Realistic.
    /// </summary>
    [InitializeOnLoad]
    public static class RealisticCharacterAssetGenerator
    {
        private const string AutoSetupSessionKey = "SixArena_RealisticSetup_Auto_v16";
        private const string AutoSetupCompletedPrefKey = "SixArena_RealisticSetup_Done_v16";
        private const string ExternalRoot = "Assets/6Arena/Art/Characters/External/Grab3DCC0";
        private const string PrefabRoot = "Assets/6Arena/Prefabs/Characters/Realistic";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string TestScenePath = "Assets/6Arena/Scenes/Training/CharacterTest.unity";
        private const string AnimationsRoot = "Assets/6Arena/Art/Animations";
        private const string CustomHumanoidClipsFolder = AnimationsRoot + "/Humanoid";
        private const string GeneratedHumanoidClipsFolder = AnimationsRoot + "/GeneratedHumanoid";
        private const string SharedControllerPath = AnimationsRoot + "/SixArena_Humanoid.controller";
        private const string UpperBodyMaskPath = AnimationsRoot + "/SixArena_UpperBody.mask";
        private const string MovementSettingsPath = "Assets/6Arena/Settings/CharacterMovementSettings.asset";
        private const string InputActionsPath = "Assets/6Arena/Settings/SixArenaControls.inputactions";

        private readonly struct CharacterSpec
        {
            public readonly string Id;
            public readonly string Folder;
            public readonly string FbxFile;
            public readonly bool HasDuplicateArmature;

            public CharacterSpec(string id, string folder, string fbxFile, bool hasDuplicateArmature = false)
            {
                Id = id;
                Folder = folder;
                FbxFile = fbxFile;
                HasDuplicateArmature = hasDuplicateArmature;
            }
        }

        private static readonly CharacterSpec[] Characters =
        {
            new CharacterSpec("SciFiSoldier", "SciFiSoldier", "sci-fi-soldier-rigged.fbx"),
            new CharacterSpec("Cyborg", "Cyborg", "cyborg-rigged.fbx"),
            new CharacterSpec("Ninja", "Ninja", "ninja-rigged.fbx"),
            new CharacterSpec("Samurai", "Samurai", "samurai-rigged.fbx"),
            new CharacterSpec("ManBase", "ManBase", "man-base-character-rigged.fbx"),
            new CharacterSpec("WomanBase", "WomanBase", "woman-base-character-rigged.fbx"),
            new CharacterSpec("CasualMan", "CasualMan", "man-rigged.fbx"),
            new CharacterSpec("Pirate", "Pirate", "pirate-rigged.fbx"),
            new CharacterSpec("Astronaut", "Astronaut", "astronaut-in-spacesuit-rigged.fbx")
        };

        private static readonly (string BoneName, string HumanName)[] Standard24BoneMap =
        {
            ("Hips", "Hips"),
            ("LeftUpLeg", "LeftUpperLeg"),
            ("LeftLeg", "LeftLowerLeg"),
            ("LeftFoot", "LeftFoot"),
            ("LeftToeBase", "LeftToes"),
            ("RightUpLeg", "RightUpperLeg"),
            ("RightLeg", "RightLowerLeg"),
            ("RightFoot", "RightFoot"),
            ("RightToeBase", "RightToes"),
            ("Spine", "Spine"),
            ("Spine01", "Chest"),
            ("Spine02", "UpperChest"),
            ("LeftShoulder", "LeftShoulder"),
            ("LeftArm", "LeftUpperArm"),
            ("LeftForeArm", "LeftLowerArm"),
            ("LeftHand", "LeftHand"),
            ("neck", "Neck"),
            ("Head", "Head"),
            ("RightShoulder", "RightShoulder"),
            ("RightArm", "RightUpperArm"),
            ("RightForeArm", "RightLowerArm"),
            ("RightHand", "RightHand")
        };

        static RealisticCharacterAssetGenerator()
        {
            EditorApplication.delayCall += RunOneTimeSetupAndReplace;
        }

        private static void RunOneTimeSetupAndReplace()
        {
            if (SessionState.GetBool(AutoSetupSessionKey, false) || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            SessionState.SetBool(AutoSetupSessionKey, true);

            string prefKey = $"{AutoSetupCompletedPrefKey}_{Application.dataPath.GetHashCode()}";
            bool needsRun = !EditorPrefs.GetBool(prefKey, false)
                || AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/SciFiSoldier.prefab") == null
                || AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Soldier.prefab") != null;

            if (needsRun)
            {
                string removedVikram = $"{PrefabRoot}/Soldier.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(removedVikram) != null)
                    AssetDatabase.DeleteAsset(removedVikram);

                SetupAllRealisticCharacters();
                BattleRoyaleSceneSetup.BuildScenesAndManagers();
                EditorPrefs.SetBool(prefKey, true);
            }
        }

        [MenuItem("6Arena/Characters/Setup 10 Realistic Characters")]
        public static void SetupAllRealisticCharacters()
        {
            WeaponCatalogAssetGenerator.CreateAllWeaponAssets();
            EnsureFolder("Assets/6Arena/Prefabs");
            EnsureFolder("Assets/6Arena/Prefabs/Characters");
            EnsureFolder(PrefabRoot);
            EnsureFolder(AnimationsRoot);
            EnsureFolder(CustomHumanoidClipsFolder);
            EnsureFolder(GeneratedHumanoidClipsFolder);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                throw new InvalidOperationException("Universal Render Pipeline/Lit shader is unavailable.");

            CharacterMovementSettings movementSettings = AssetDatabase.LoadAssetAtPath<CharacterMovementSettings>(MovementSettingsPath);
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);

            foreach (CharacterSpec spec in Characters)
                ConfigureFbxImporter(spec);

            AvatarMask upperBodyMask = CreateOrReuseUpperBodyMask();
            cachedIdlePoseReady = false;
            AnimatorController sharedController = BuildSharedHumanoidAnimatorController(upperBodyMask);

            int createdCount = 0;
            foreach (CharacterSpec spec in Characters)
            {
                SetupSingleCharacterPrefab(spec, urpLit, sharedController, movementSettings, inputAsset);
                createdCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            VerifyAllPrefabsIdleStance(sharedController);
            Debug.Log($"[6Arena] Configured {createdCount} Humanoid realistic characters and shared controller at {SharedControllerPath}.");
        }

        [MenuItem("6Arena/Characters/Use In Test Scene/SciFiSoldier (Recommended)")]
        public static void UseSciFiSoldierMenu() => EnsureAndReplaceCharacter("SciFiSoldier");

        [MenuItem("6Arena/Characters/Use In Test Scene/Samurai")]
        public static void UseSamuraiMenu() => EnsureAndReplaceCharacter("Samurai");

        [MenuItem("6Arena/Characters/Use In Test Scene/Cyborg")]
        public static void UseCyborgMenu() => EnsureAndReplaceCharacter("Cyborg");

        [MenuItem("6Arena/Characters/Use In Test Scene/Ninja")]
        public static void UseNinjaMenu() => EnsureAndReplaceCharacter("Ninja");

        [MenuItem("6Arena/Characters/Use In Test Scene/Pirate")]
        public static void UsePirateMenu() => EnsureAndReplaceCharacter("Pirate");

        [MenuItem("6Arena/Characters/Use In Test Scene/Astronaut")]
        public static void UseAstronautMenu() => EnsureAndReplaceCharacter("Astronaut");

        [MenuItem("6Arena/Characters/Use In Test Scene/CasualMan")]
        public static void UseCasualManMenu() => EnsureAndReplaceCharacter("CasualMan");

        [MenuItem("6Arena/Characters/Use In Test Scene/ManBase")]
        public static void UseManBaseMenu() => EnsureAndReplaceCharacter("ManBase");

        [MenuItem("6Arena/Characters/Use In Test Scene/WomanBase")]
        public static void UseWomanBaseMenu() => EnsureAndReplaceCharacter("WomanBase");

        private static void EnsureAndReplaceCharacter(string characterId)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/{characterId}.prefab") == null)
                SetupAllRealisticCharacters();
            ReplaceCurrentCharacterWith(characterId);
        }

        [MenuItem("6Arena/Characters/Sync CharacterTest Scene With Battlefield")]
        public static void SyncCharacterTestSceneMenu()
        {
            SyncCharacterTestSceneFromBattlefield();
            string selectedId = EditorPrefs.GetString(BattlefieldPlayModeBootstrap.SelectedCharacterPrefKey, "SciFiSoldier");
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/{selectedId}.prefab") == null)
                selectedId = "SciFiSoldier";
            ReplaceCurrentCharacterWith(selectedId);
        }

        public static void SyncCharacterTestSceneFromBattlefield()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BattlefieldScenePath) == null)
                return;

            EnsureFolder("Assets/6Arena/Scenes");
            EnsureFolder("Assets/6Arena/Scenes/Training");

            Scene activeScene = SceneManager.GetActiveScene();
            bool testSceneWasActive = activeScene.IsValid() && activeScene.path == TestScenePath;
            bool battlefieldWasLoaded = SceneManager.GetSceneByPath(BattlefieldScenePath).isLoaded;

            if (!testSceneWasActive)
            {
                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                string srcDisk = Path.Combine(projectRoot, BattlefieldScenePath.Replace('/', Path.DirectorySeparatorChar));
                string dstDisk = Path.Combine(projectRoot, TestScenePath.Replace('/', Path.DirectorySeparatorChar));
                File.Copy(srcDisk, dstDisk, overwrite: true);
                AssetDatabase.ImportAsset(TestScenePath, ImportAssetOptions.ForceUpdate);

                Scene openedTest = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Additive);
                try
                {
                    foreach (GameObject root in openedTest.GetRootGameObjects())
                    {
                        if (root.name == "BattlefieldPreviewCamera")
                            UnityEngine.Object.DestroyImmediate(root);
                    }

                    EditorSceneManager.MarkSceneDirty(openedTest);
                    EditorSceneManager.SaveScene(openedTest, TestScenePath);
                    Debug.Log("[6Arena] Synced CharacterTest.unity terrain and structures with Battlefield.unity (zero floating objects).");
                }
                finally
                {
                    EditorSceneManager.CloseScene(openedTest, true);
                }
                return;
            }

            if (battlefieldWasLoaded)
            {
                Debug.LogWarning("[6Arena] Close Battlefield.unity from Hierarchy before running Sync CharacterTest Scene.");
                return;
            }

            Scene testScene = activeScene;
            Scene battlefieldScene = EditorSceneManager.OpenScene(BattlefieldScenePath, OpenSceneMode.Additive);
            try
            {
                foreach (GameObject oldRoot in testScene.GetRootGameObjects())
                {
                    if (oldRoot.name != "LocalCharacter_TestOnly")
                        UnityEngine.Object.DestroyImmediate(oldRoot);
                }

                foreach (GameObject bfRoot in battlefieldScene.GetRootGameObjects())
                {
                    if (bfRoot.name == "BattlefieldPreviewCamera")
                        continue;

                    SceneManager.MoveGameObjectToScene(bfRoot, testScene);
                }

                GameObject spawnPoint = null;
                foreach (GameObject root in testScene.GetRootGameObjects())
                {
                    Transform found = FindChildRecursive(root.transform, "Spawn_SW_OpenValley");
                    if (found != null)
                    {
                        spawnPoint = found.gameObject;
                        break;
                    }
                }

                foreach (GameObject root in testScene.GetRootGameObjects())
                {
                    if (root.name == "LocalCharacter_TestOnly" && spawnPoint != null)
                        root.transform.SetPositionAndRotation(spawnPoint.transform.position + Vector3.up * 0.04f, spawnPoint.transform.rotation);
                }

                EditorSceneManager.MarkSceneDirty(testScene);
                EditorSceneManager.SaveScene(testScene, TestScenePath);
                Debug.Log("[6Arena] Synced CharacterTest.unity terrain and structures with Battlefield.unity (zero floating objects).");
            }
            finally
            {
                if (battlefieldScene.IsValid() && battlefieldScene.isLoaded)
                    EditorSceneManager.CloseScene(battlefieldScene, true);
            }
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name)
                return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform hit = FindChildRecursive(parent.GetChild(i), name);
                if (hit != null)
                    return hit;
            }
            return null;
        }

        public static void ReplaceCurrentCharacterWith(string characterId)
        {
            string prefabPath = $"{PrefabRoot}/{characterId}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
                throw new InvalidOperationException($"Realistic character prefab not found: {prefabPath}");

            EditorPrefs.SetString(BattlefieldPlayModeBootstrap.SelectedCharacterPrefKey, characterId);

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.path == TestScenePath)
            {
                ReplaceInScene(activeScene, prefab, characterId, saveScene: !activeScene.isDirty);
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScenePath) == null)
                return;

            Scene testScene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Additive);
            try
            {
                ReplaceInScene(testScene, prefab, characterId, saveScene: true);
            }
            finally
            {
                EditorSceneManager.CloseScene(testScene, false);
            }
        }

        private static void ReplaceInScene(Scene scene, GameObject prefab, string characterId, bool saveScene)
        {
            Vector3 spawnPos = new Vector3(68f, 10f, 68f);
            Quaternion spawnRot = Quaternion.identity;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform spawnFound = FindChildRecursive(root.transform, "Spawn_SW_OpenValley");
                if (spawnFound != null)
                {
                    spawnPos = spawnFound.position + Vector3.up * 0.04f;
                    spawnRot = spawnFound.rotation;
                    break;
                }
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "LocalCharacter_TestOnly" || root.GetComponent<LocalCharacterDriver>() != null)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            GameObject replacement = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            if (replacement == null)
                throw new InvalidOperationException($"Failed to instantiate {characterId} prefab in {scene.name}.");

            replacement.name = "LocalCharacter_TestOnly";
            replacement.transform.SetPositionAndRotation(spawnPos, spawnRot);

            CharacterOwnership ownership = replacement.GetComponent<CharacterOwnership>();
            if (ownership != null)
            {
                ownership.SetOwnership(0, true);
                EditorUtility.SetDirty(ownership);
                PrefabUtility.RecordPrefabInstancePropertyModifications(ownership);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (saveScene)
                EditorSceneManager.SaveScene(scene, scene.path);

            Debug.Log($"[6Arena] Replaced test character in {scene.name} with realistic Humanoid '{characterId}'.");
        }

        private static void ConfigureFbxImporter(CharacterSpec spec)
        {
            string fbxPath = $"{ExternalRoot}/{spec.Folder}/{spec.FbxFile}";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath) == null)
                throw new InvalidOperationException($"Missing character FBX asset: {fbxPath}");

            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"Could not load ModelImporter for {fbxPath}");

            ModelImporterAnimationType desiredType = spec.HasDuplicateArmature
                ? ModelImporterAnimationType.Generic
                : ModelImporterAnimationType.Human;

            ModelImporterAvatarSetup desiredAvatarSetup = spec.HasDuplicateArmature
                ? ModelImporterAvatarSetup.NoAvatar
                : ModelImporterAvatarSetup.CreateFromThisModel;

            bool needsRigReimport = importer.animationType != desiredType
                || importer.avatarSetup != desiredAvatarSetup
                || !importer.importAnimation
                || importer.importCameras
                || importer.importLights
                || importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription;

            if (needsRigReimport)
            {
                importer.animationType = desiredType;
                importer.avatarSetup = desiredAvatarSetup;
                importer.importAnimation = true;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.SaveAndReimport();
            }

            if (!spec.HasDuplicateArmature)
                EnsureLoopingClipSettings(importer);
        }

        private static void EnsureLoopingClipSettings(ModelImporter importer)
        {
            ModelImporterClipAnimation[] sourceClips = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                ? importer.clipAnimations
                : importer.defaultClipAnimations;

            if (sourceClips == null || sourceClips.Length == 0)
                return;

            bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
            for (int i = 0; i < sourceClips.Length; i++)
            {
                ModelImporterClipAnimation clip = sourceClips[i];
                string normalized = NormalizeKey(clip.name);
                bool shouldLoop = normalized.Contains("walk")
                    || normalized.Contains("run")
                    || normalized.Contains("idle")
                    || normalized.Contains("sprint")
                    || normalized.Contains("crawl")
                    || normalized.Contains("crouch");

                if (shouldLoop && (!clip.loopTime || !clip.loopPose || !clip.lockRootRotation || !clip.lockRootPositionXZ || !clip.keepOriginalOrientation || !clip.keepOriginalPositionY))
                {
                    clip.loopTime = true;
                    clip.loopPose = true;
                    clip.lockRootRotation = true;
                    clip.lockRootPositionXZ = true;
                    clip.lockRootHeightY = false;
                    clip.keepOriginalOrientation = true;
                    clip.keepOriginalPositionY = true;
                    clip.keepOriginalPositionXZ = true;
                    changed = true;
                }
            }

            if (changed)
            {
                importer.clipAnimations = sourceClips;
                importer.SaveAndReimport();
            }
        }

        private static void SetupSingleCharacterPrefab(
            CharacterSpec spec,
            Shader urpLit,
            AnimatorController sharedController,
            CharacterMovementSettings movementSettings,
            InputActionAsset inputAsset)
        {
            string charFolder = $"{ExternalRoot}/{spec.Folder}";
            string fbxPath = $"{charFolder}/{spec.FbxFile}";
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"Could not load ModelImporter for {fbxPath}");

            string texturesFolder = $"{charFolder}/Textures";
            string materialsFolder = $"{charFolder}/Materials";
            EnsureFolder(texturesFolder);
            EnsureFolder(materialsFolder);

            importer.ExtractTextures(texturesFolder);
            AssetDatabase.Refresh();

            string effectiveTexturesFolder = FindTextureByToken(texturesFolder, "basecolor") != null
                ? texturesFolder
                : $"{ExternalRoot}/Samurai/Textures";

            Material material = CreateOrUpdateUrpMaterial(spec.Id, effectiveTexturesFolder, materialsFolder, urpLit);

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject instance = PrefabUtility.InstantiatePrefab(modelAsset) as GameObject;
            if (instance == null)
                throw new InvalidOperationException($"Failed to instantiate {fbxPath}");

            try
            {
                instance.name = spec.Id;

                if (spec.HasDuplicateArmature)
                {
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(instance))
                        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                    RemoveChildIfExists(instance.transform, "Armature.001");
                    RemoveChildIfExists(instance.transform, "char1.001");
                }

                Avatar avatar = spec.HasDuplicateArmature
                    ? BuildAndPersistHumanoidAvatar(instance, $"{charFolder}/{spec.Id}_HumanoidAvatar.asset")
                    : FindAvatar(fbxPath);

                TrySetTagAndLayers(instance);

                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                    if (renderer is SkinnedMeshRenderer smr)
                        smr.updateWhenOffscreen = true;
                }

                CharacterController capsule = GetOrAdd<CharacterController>(instance);
                capsule.height = movementSettings != null ? movementSettings.StandingHeight : 1.8f;
                capsule.radius = 0.3f;
                capsule.center = Vector3.up * (capsule.height * 0.5f);
                capsule.slopeLimit = 50f;
                capsule.stepOffset = 0.3f;
                capsule.skinWidth = 0.015f;
                capsule.minMoveDistance = 0f;

                Animator animator = GetOrAdd<Animator>(instance);
                if (avatar != null)
                    animator.avatar = avatar;
                animator.runtimeAnimatorController = sharedController;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                CharacterOwnership ownership = GetOrAdd<CharacterOwnership>(instance);
                CharacterInputSource inputSource = GetOrAdd<CharacterInputSource>(instance);
                CharacterMotor motor = GetOrAdd<CharacterMotor>(instance);
                ThirdPersonCameraController cameraController = GetOrAdd<ThirdPersonCameraController>(instance);
                CharacterAnimationDriver animDriver = GetOrAdd<CharacterAnimationDriver>(instance);
                CharacterHealth health = GetOrAdd<CharacterHealth>(instance);
                WeaponController weaponController = GetOrAdd<WeaponController>(instance);
                PlayerInventoryController inventory = GetOrAdd<PlayerInventoryController>(instance);
                PlayerInteractionController interaction = GetOrAdd<PlayerInteractionController>(instance);
                SpectatorController spectator = GetOrAdd<SpectatorController>(instance);
                LocalCharacterDriver localDriver = GetOrAdd<LocalCharacterDriver>(instance);
                GetOrAdd<NetworkObject>(instance);
                PlayerNetworkController netController = GetOrAdd<PlayerNetworkController>(instance);

                ConfigureDualCameraRig(instance, cameraController, movementSettings, out FirstPersonViewRig fpsRig);
                AttachWeaponAndIkSockets(animator, instance.transform, out Transform tpsMount, out Transform backPrimaryMount, out Transform backSecondaryMount);
                ConfigureHitboxZones(animator, health);
                ConfigureCharacterLodGroup(instance);

                if (inputAsset != null)
                    AssignObjectReference(inputSource, "controls", inputAsset);
                if (movementSettings != null)
                {
                    AssignObjectReference(motor, "settings", movementSettings);
                    AssignObjectReference(cameraController, "movementSettings", movementSettings);
                }
                AssignObjectReference(motor, "characterController", capsule);
                AssignObjectReference(cameraController, "motor", motor);
                AssignObjectReference(cameraController, "firstPersonRig", fpsRig);
                AssignObjectReference(animDriver, "animator", animator);

                AssignObjectReference(weaponController, "cameraController", cameraController);
                AssignObjectReference(weaponController, "motor", motor);
                AssignObjectReference(weaponController, "tpsWeaponMount", tpsMount);
                AssignObjectReference(weaponController, "tpsBackPrimaryMount", backPrimaryMount);
                AssignObjectReference(weaponController, "tpsBackSecondaryMount", backSecondaryMount);
                if (fpsRig != null && fpsRig.WeaponAnchor != null)
                    AssignObjectReference(weaponController, "fpsWeaponAnchor", fpsRig.WeaponAnchor);
                AssignDefaultWeapons(weaponController);

                AssignObjectReference(inventory, "health", health);
                AssignObjectReference(inventory, "weaponController", weaponController);
                AssignObjectReference(inventory, "animationDriver", animDriver);

                AssignObjectReference(interaction, "inventory", inventory);
                AssignObjectReference(interaction, "animationDriver", animDriver);
                AssignObjectReference(spectator, "health", health);
                AssignObjectReference(spectator, "cameraController", cameraController);

                AssignObjectReference(localDriver, "ownership", ownership);
                AssignObjectReference(localDriver, "inputSource", inputSource);
                AssignObjectReference(localDriver, "motor", motor);
                AssignObjectReference(localDriver, "cameraController", cameraController);
                AssignObjectReference(localDriver, "animationDriver", animDriver);
                AssignObjectReference(localDriver, "health", health);
                AssignObjectReference(localDriver, "weaponController", weaponController);
                AssignObjectReference(localDriver, "firstPersonRig", fpsRig);
                AssignObjectReference(localDriver, "inventoryController", inventory);
                AssignObjectReference(localDriver, "interactionController", interaction);

                AssignObjectReference(netController, "ownership", ownership);
                AssignObjectReference(netController, "inputSource", inputSource);
                AssignObjectReference(netController, "motor", motor);
                AssignObjectReference(netController, "cameraController", cameraController);
                AssignObjectReference(netController, "animationDriver", animDriver);
                AssignObjectReference(netController, "health", health);
                AssignObjectReference(netController, "weaponController", weaponController);
                AssignObjectReference(netController, "localDriver", localDriver);

                ownership.SetOwnership(0, false);

                string prefabPath = $"{PrefabRoot}/{spec.Id}.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"Failed to save character prefab: {prefabPath}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static Avatar BuildAndPersistHumanoidAvatar(GameObject root, string avatarPath)
        {
            var skeleton = new List<SkeletonBone>();
            CollectSkeletonBones(root.transform, skeleton);

            var humanBones = new List<HumanBone>();
            foreach ((string boneName, string humanName) in Standard24BoneMap)
            {
                if (TryFindMatchingBoneName(skeleton, boneName, out string matchedName))
                {
                    humanBones.Add(new HumanBone
                    {
                        boneName = matchedName,
                        humanName = humanName,
                        limit = new HumanLimit { useDefaultValues = true }
                    });
                }
            }

            var description = new HumanDescription
            {
                human = humanBones.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false
            };

            Avatar built = AvatarBuilder.BuildHumanAvatar(root, description);
            if (built == null || !built.isValid || !built.isHuman)
            {
                if (built != null)
                    UnityEngine.Object.DestroyImmediate(built);
                Debug.LogWarning($"[6Arena] Custom Humanoid Avatar build fell back on '{root.name}'; using clean single-rig characters (e.g., SciFiSoldier) is recommended.");
                return null;
            }

            Avatar existing = AssetDatabase.LoadAssetAtPath<Avatar>(avatarPath);
            if (existing != null)
                AssetDatabase.DeleteAsset(avatarPath);

            built.name = Path.GetFileNameWithoutExtension(avatarPath);
            AssetDatabase.CreateAsset(built, avatarPath);
            return AssetDatabase.LoadAssetAtPath<Avatar>(avatarPath);
        }

        private static void CollectSkeletonBones(Transform current, List<SkeletonBone> skeleton)
        {
            skeleton.Add(new SkeletonBone
            {
                name = current.name,
                position = current.localPosition,
                rotation = current.localRotation,
                scale = current.localScale
            });

            for (int i = 0; i < current.childCount; i++)
                CollectSkeletonBones(current.GetChild(i), skeleton);
        }

        private static bool TryFindMatchingBoneName(List<SkeletonBone> skeleton, string boneName, out string matched)
        {
            foreach (SkeletonBone bone in skeleton)
            {
                if (string.Equals(bone.name, boneName, StringComparison.OrdinalIgnoreCase))
                {
                    matched = bone.name;
                    return true;
                }
            }
            matched = null;
            return false;
        }

        private static void RemoveChildIfExists(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null)
                UnityEngine.Object.DestroyImmediate(child.gameObject);
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp == null)
                comp = go.AddComponent<T>();
            return comp;
        }

        private static AvatarMask CreateOrReuseUpperBodyMask()
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
            }

            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static AnimatorController BuildSharedHumanoidAnimatorController(AvatarMask upperBodyMask)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SharedControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(SharedControllerPath);

            controller.parameters = new[]
            {
                new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveX", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveY", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "TurnRate", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "VerticalVelocity", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "IsGrounded", type = AnimatorControllerParameterType.Bool, defaultBool = true },
                new AnimatorControllerParameter { name = "IsSprinting", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsCrouching", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsProne", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsSliding", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsVaulting", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsClimbing", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "WeaponType", type = AnimatorControllerParameterType.Int },
                new AnimatorControllerParameter { name = "Jump", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Reload", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "WeaponSwitch", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Melee", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Grenade", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "HitReact", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Revive", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Heal", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "LootPickup", type = AnimatorControllerParameterType.Trigger }
            };

            while (controller.layers.Length < 2)
                controller.AddLayer("UpperBody");

            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].name = "Base Layer";
            layers[0].iKPass = true;
            layers[1].name = "UpperBody";
            layers[1].avatarMask = upperBodyMask;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].defaultWeight = 0f;
            layers[1].iKPass = true;
            controller.layers = layers;

            Dictionary<string, AnimationClip> clips = CollectAvailableHumanoidClips();

            ClearStateMachine(layers[0].stateMachine);
            AnimationClip idleClip = BuildBaseLocomotionLayer(controller, layers[0].stateMachine, clips);

            ClearStateMachine(layers[1].stateMachine);
            BuildUpperBodyLayer(layers[1].stateMachine, clips);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            SolveIdleClipUsingController(controller, idleClip, clips);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private static AnimationClip BuildBaseLocomotionLayer(
            AnimatorController controller,
            AnimatorStateMachine machine,
            Dictionary<string, AnimationClip> clips)
        {
            AnimationClip idleClip = GetOrCreateHumanoidPoseClip("Idle", clips, true, 0f, 0f, 0f);
            AnimationClip walkClip = GetClipOrFallback(clips, "walk", idleClip);
            AnimationClip runClip = GetClipOrFallback(clips, "run", walkClip);
            AnimationClip sprintClip = GetClipOrFallback(clips, "sprint", runClip);

            BlendTree locoTree = new BlendTree
            {
                name = "Locomotion2D",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            locoTree.AddChild(idleClip, new Vector2(0f, 0f));
            locoTree.AddChild(walkClip, new Vector2(0f, 0.35f));
            locoTree.AddChild(walkClip, new Vector2(0f, -0.35f));
            locoTree.AddChild(walkClip, new Vector2(-0.35f, 0f));
            locoTree.AddChild(walkClip, new Vector2(0.35f, 0f));
            locoTree.AddChild(runClip, new Vector2(0f, 0.68f));
            locoTree.AddChild(runClip, new Vector2(-0.68f, 0f));
            locoTree.AddChild(runClip, new Vector2(0.68f, 0f));
            locoTree.AddChild(runClip, new Vector2(0f, -0.68f));
            locoTree.AddChild(sprintClip, new Vector2(0f, 1f));

            AnimatorState locomotionState = machine.AddState("Locomotion");
            locomotionState.motion = locoTree;
            machine.defaultState = locomotionState;

            AnimationClip crouchIdle = GetOrCreateHumanoidPoseClip("CrouchIdle", clips, true, 0.35f, -0.45f, 0.75f, rootHeightRatio: 0.62f);
            AnimationClip crouchWalk = GetClipOrFallback(clips, "crouchwalk", walkClip);
            BlendTree crouchTree = new BlendTree
            {
                name = "Crouch1D",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(crouchTree, controller);
            crouchTree.AddChild(crouchIdle, 0f);
            crouchTree.AddChild(crouchWalk, 0.3f);
            AnimatorState crouchState = machine.AddState("Crouch");
            crouchState.motion = crouchTree;

            AnimationClip proneIdle = GetOrCreateHumanoidPoseClip("ProneIdle", clips, true, 0.75f, 0.1f, 0.15f, rootHeightRatio: 0.18f);
            AnimationClip proneCrawl = GetClipOrFallback(clips, "pronecrawl", proneIdle);
            BlendTree proneTree = new BlendTree
            {
                name = "Prone1D",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(proneTree, controller);
            proneTree.AddChild(proneIdle, 0f);
            proneTree.AddChild(proneCrawl, 0.2f);
            AnimatorState proneState = machine.AddState("Prone");
            proneState.motion = proneTree;

            AnimatorState jumpState = machine.AddState("Jump");
            jumpState.motion = GetOrCreateHumanoidPoseClip("Jump", clips, false, 0.08f, -0.22f, 0.30f, rootHeightRatio: 0.98f);
            AnimatorState fallState = machine.AddState("Fall");
            fallState.motion = GetOrCreateHumanoidPoseClip("Fall", clips, true, 0.08f, -0.16f, 0.25f, rootHeightRatio: 0.96f);
            AnimatorState landState = machine.AddState("Land");
            landState.motion = GetOrCreateHumanoidPoseClip("Land", clips, false, 0.08f, -0.10f, 0.16f, rootHeightRatio: 0.95f);
            AnimatorState slideState = machine.AddState("Slide");
            slideState.motion = GetOrCreateHumanoidPoseClip("Slide", clips, true, 0.4f, 0.35f, 0.25f, rootHeightRatio: 0.48f);
            AnimatorState vaultState = machine.AddState("Vault");
            vaultState.motion = GetOrCreateHumanoidPoseClip("Vault", clips, false, 0.2f, 0.4f, 0.4f, rootHeightRatio: 1.02f);
            AnimatorState climbState = machine.AddState("Climb");
            climbState.motion = GetOrCreateHumanoidPoseClip("Climb", clips, true, 0.15f, -0.3f, 0.45f, rootHeightRatio: 0.96f);
            AnimatorState reviveState = machine.AddState("Reviving");
            reviveState.motion = GetOrCreateHumanoidPoseClip("Reviving", clips, true, 0.45f, -0.4f, 0.65f, rootHeightRatio: 0.62f);
            AnimatorState healState = machine.AddState("Healing");
            healState.motion = GetOrCreateHumanoidPoseClip("Healing", clips, false, 0.1f, 0f, 0f, rootHeightRatio: 0.98f);
            AnimatorState lootState = machine.AddState("LootPickup");
            lootState.motion = GetOrCreateHumanoidPoseClip("LootPickup", clips, false, 0.3f, -0.25f, 0.4f, rootHeightRatio: 0.74f);
            AnimatorState deathState = machine.AddState("Death");
            deathState.motion = CreateDeathAnimationClip(clips);

            AddAnyTransition(machine, deathState, "IsDead", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, vaultState, "IsVaulting", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, climbState, "IsClimbing", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, slideState, "IsSliding", AnimatorConditionMode.If, 0f);

            AnimatorStateTransition toJump = machine.AddAnyStateTransition(jumpState);
            toJump.hasExitTime = false;
            toJump.duration = 0.05f;
            toJump.canTransitionToSelf = false;
            toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsVaulting");
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            AnimatorStateTransition toFall = machine.AddAnyStateTransition(fallState);
            toFall.hasExitTime = false;
            toFall.duration = 0.10f;
            toFall.canTransitionToSelf = false;
            toFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            toFall.AddCondition(AnimatorConditionMode.Less, -1.5f, "VerticalVelocity");
            toFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsVaulting");
            toFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsClimbing");
            toFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            AddAnyTransition(machine, reviveState, "Revive", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, healState, "Heal", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, lootState, "LootPickup", AnimatorConditionMode.If, 0f);

            AddExitTransition(crouchState, locomotionState, "IsCrouching", AnimatorConditionMode.IfNot);
            AddExitTransition(proneState, locomotionState, "IsProne", AnimatorConditionMode.IfNot);
            AddExitTransition(slideState, locomotionState, "IsSliding", AnimatorConditionMode.IfNot);
            AddExitTransition(vaultState, locomotionState, "IsVaulting", AnimatorConditionMode.IfNot);
            AddExitTransition(climbState, locomotionState, "IsClimbing", AnimatorConditionMode.IfNot);

            AnimatorStateTransition jumpToLoco = jumpState.AddTransition(locomotionState);
            jumpToLoco.hasExitTime = false;
            jumpToLoco.duration = 0.08f;
            jumpToLoco.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            AnimatorStateTransition jumpToFallVel = jumpState.AddTransition(fallState);
            jumpToFallVel.hasExitTime = false;
            jumpToFallVel.duration = 0.12f;
            jumpToFallVel.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            jumpToFallVel.AddCondition(AnimatorConditionMode.Less, -0.5f, "VerticalVelocity");

            AnimatorStateTransition jumpToFallExit = jumpState.AddTransition(fallState);
            jumpToFallExit.hasExitTime = true;
            jumpToFallExit.exitTime = 0.88f;
            jumpToFallExit.duration = 0.10f;
            jumpToFallExit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            AnimatorStateTransition fallToLand = fallState.AddTransition(landState);
            fallToLand.hasExitTime = false;
            fallToLand.duration = 0.05f;
            fallToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            AnimatorStateTransition landToLocoMoving = landState.AddTransition(locomotionState);
            landToLocoMoving.hasExitTime = false;
            landToLocoMoving.duration = 0.06f;
            landToLocoMoving.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            landToLocoMoving.AddCondition(AnimatorConditionMode.Greater, 0.12f, "Speed");

            AnimatorStateTransition landToLoco = landState.AddTransition(locomotionState);
            landToLoco.hasExitTime = true;
            landToLoco.exitTime = 0.72f;
            landToLoco.duration = 0.08f;
            landToLoco.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            AddTimedExit(reviveState, locomotionState, 0.85f);
            AddTimedExit(healState, locomotionState, 0.85f);
            AddTimedExit(lootState, locomotionState, 0.45f);
            return idleClip;
        }

        private static void BuildUpperBodyLayer(
            AnimatorStateMachine machine,
            Dictionary<string, AnimationClip> clips)
        {
            AnimatorState emptyState = machine.AddState("Empty");
            emptyState.motion = null;
            machine.defaultState = emptyState;

            AnimatorState holdState = machine.AddState("WeaponHold");
            holdState.motion = CreateAnimatedWeaponClip("WeaponHold", 1.2f, true, WeaponClipKind.Hold);

            AnimatorState aimState = machine.AddState("Aim");
            aimState.motion = CreateAnimatedWeaponClip("Aim", 1.0f, true, WeaponClipKind.Aim);

            AnimatorState fireState = machine.AddState("Fire");
            fireState.motion = CreateAnimatedWeaponClip("Fire", 0.16f, false, WeaponClipKind.Fire);

            AnimatorState reloadState = machine.AddState("Reload");
            reloadState.motion = CreateAnimatedWeaponClip("Reload", 1.60f, false, WeaponClipKind.Reload);

            AnimatorState switchState = machine.AddState("WeaponSwitch");
            switchState.motion = CreateAnimatedWeaponClip("WeaponSwitch", 0.42f, false, WeaponClipKind.Switch);

            AnimatorState meleeState = machine.AddState("Melee");
            meleeState.motion = GetOrCreateHumanoidPoseClip("Melee", clips, false, 0.15f, 0f, 0f, armRaise: 0.85f, setRootAndLegs: false);

            AnimatorState grenadeState = machine.AddState("GrenadeThrow");
            grenadeState.motion = GetOrCreateHumanoidPoseClip("GrenadeThrow", clips, false, 0.1f, 0f, 0f, armRaise: 0.92f, setRootAndLegs: false);

            AnimatorState hitState = machine.AddState("HitReaction");
            hitState.motion = GetOrCreateHumanoidPoseClip("HitReaction", clips, false, -0.18f, 0f, 0f, armRaise: 0.25f, setRootAndLegs: false);

            AnimatorStateTransition toHold = emptyState.AddTransition(holdState);
            toHold.hasExitTime = false;
            toHold.duration = 0.14f;
            toHold.AddCondition(AnimatorConditionMode.Greater, 0f, "WeaponType");

            AnimatorStateTransition toEmpty = holdState.AddTransition(emptyState);
            toEmpty.hasExitTime = false;
            toEmpty.duration = 0.14f;
            toEmpty.AddCondition(AnimatorConditionMode.Equals, 0f, "WeaponType");

            AnimatorStateTransition aimToEmpty = aimState.AddTransition(emptyState);
            aimToEmpty.hasExitTime = false;
            aimToEmpty.duration = 0.12f;
            aimToEmpty.AddCondition(AnimatorConditionMode.Equals, 0f, "WeaponType");

            AnimatorStateTransition toAim = holdState.AddTransition(aimState);
            toAim.hasExitTime = false;
            toAim.duration = 0.1f;
            toAim.AddCondition(AnimatorConditionMode.If, 0f, "IsAiming");

            AnimatorStateTransition fromAim = aimState.AddTransition(holdState);
            fromAim.hasExitTime = false;
            fromAim.duration = 0.12f;
            fromAim.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsAiming");

            AddAnyTransition(machine, fireState, "Fire", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, reloadState, "Reload", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, switchState, "WeaponSwitch", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, meleeState, "Melee", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, grenadeState, "Grenade", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, hitState, "HitReact", AnimatorConditionMode.If, 0f);
            AddAnyTransition(machine, emptyState, "IsDead", AnimatorConditionMode.If, 0f);

            AddTimedExit(fireState, holdState, 0.85f);
            AddTimedExit(reloadState, holdState, 0.92f);
            AddTimedExit(switchState, holdState, 0.88f);
            AddTimedExit(meleeState, holdState, 0.80f);
            AddTimedExit(grenadeState, holdState, 0.85f);
            AddTimedExit(hitState, holdState, 0.80f);
        }

        private enum WeaponClipKind
        {
            Hold,
            Aim,
            Fire,
            Reload,
            Switch
        }

        private static AnimationClip CreateDeathAnimationClip(Dictionary<string, AnimationClip> clips)
        {
            string clipPath = $"{GeneratedHumanoidClipsFolder}/SixArena_Death.anim";
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = "SixArena_Death" };
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.ClearCurves();
            const float dur = 1.35f;
            float standY = ResolveStandingRootHeight(clips);
            float standLegFB = cachedIdlePoseReady ? cachedIdlePose.LeftUpperLegFrontBack : 0.529f;
            float standLegIO = cachedIdlePoseReady ? cachedIdlePose.LeftUpperLegInOut : -0.068f;
            float standSpine = cachedIdlePoseReady ? cachedIdlePose.SpineFrontBack : 0.029f;

            // BGMI / Free Fire dramatic fall: impact recoil -> knee buckle -> backward/side collapse -> ground impact settle
            Quaternion q0 = Quaternion.identity;
            Quaternion q1 = Quaternion.Euler(-14f, 6f, 4f);
            Quaternion q2 = Quaternion.Euler(-52f, 14f, 12f);
            Quaternion q3 = Quaternion.Euler(-85f, 18f, 16f);
            Quaternion q4 = Quaternion.Euler(-88f, 18f, 16f);

            float[] times = { 0f, 0.14f, 0.44f, 0.80f, 1.04f, dur };
            Quaternion[] rots = { q0, q1, q2, q3, q4, q4 };

            var qx = new AnimationCurve();
            var qy = new AnimationCurve();
            var qz = new AnimationCurve();
            var qw = new AnimationCurve();
            for (int i = 0; i < times.Length; i++)
            {
                qx.AddKey(times[i], rots[i].x);
                qy.AddKey(times[i], rots[i].y);
                qz.AddKey(times[i], rots[i].z);
                qw.AddKey(times[i], rots[i].w);
            }

            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.x", qx);
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.y", qy);
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.z", qz);
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.w", qw);

            clip.SetCurve(string.Empty, typeof(Animator), "RootT.x", new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.44f, -0.08f),
                new Keyframe(0.80f, -0.15f),
                new Keyframe(dur, -0.15f)));
            clip.SetCurve(string.Empty, typeof(Animator), "RootT.y", new AnimationCurve(
                new Keyframe(0f, standY),
                new Keyframe(0.14f, standY * 0.88f),
                new Keyframe(0.44f, standY * 0.48f),
                new Keyframe(0.80f, 0.14f),
                new Keyframe(0.95f, 0.17f),
                new Keyframe(1.12f, 0.13f),
                new Keyframe(dur, 0.13f)));
            clip.SetCurve(string.Empty, typeof(Animator), "RootT.z", new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.14f, -0.06f),
                new Keyframe(0.44f, -0.24f),
                new Keyframe(0.80f, -0.50f),
                new Keyframe(dur, -0.52f)));

            clip.SetCurve(string.Empty, typeof(Animator), "Spine Front-Back", new AnimationCurve(
                new Keyframe(0f, standSpine),
                new Keyframe(0.14f, -0.32f),
                new Keyframe(0.44f, -0.15f),
                new Keyframe(0.80f, 0.06f),
                new Keyframe(dur, 0.04f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", new AnimationCurve(
                new Keyframe(0f, standSpine * 0.5f + 0.03f),
                new Keyframe(0.14f, -0.28f),
                new Keyframe(0.44f, -0.10f),
                new Keyframe(0.80f, 0.05f),
                new Keyframe(dur, 0.03f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Head Nod Down-Up", new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.14f, 0.42f),
                new Keyframe(0.80f, 0.12f),
                new Keyframe(dur, 0.10f)));

            // Knees buckle at impact then leg collapses limp
            clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg Front-Back", new AnimationCurve(
                new Keyframe(0f, standLegFB),
                new Keyframe(0.14f, 0.22f),
                new Keyframe(0.44f, 0.10f),
                new Keyframe(0.80f, 0.40f),
                new Keyframe(dur, 0.44f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg Front-Back", new AnimationCurve(
                new Keyframe(0f, standLegFB),
                new Keyframe(0.14f, 0.30f),
                new Keyframe(0.44f, 0.18f),
                new Keyframe(0.80f, 0.46f),
                new Keyframe(dur, 0.48f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Lower Leg Stretch", new AnimationCurve(
                new Keyframe(0f, 1.0f),
                new Keyframe(0.14f, 0.35f),
                new Keyframe(0.44f, -0.15f),
                new Keyframe(0.80f, 0.65f),
                new Keyframe(dur, 0.72f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Lower Leg Stretch", new AnimationCurve(
                new Keyframe(0f, 1.0f),
                new Keyframe(0.14f, 0.42f),
                new Keyframe(0.44f, -0.05f),
                new Keyframe(0.80f, 0.75f),
                new Keyframe(dur, 0.80f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg In-Out", new AnimationCurve(
                new Keyframe(0f, standLegIO),
                new Keyframe(0.80f, 0.14f),
                new Keyframe(dur, 0.16f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg In-Out", new AnimationCurve(
                new Keyframe(0f, standLegIO),
                new Keyframe(0.80f, 0.08f),
                new Keyframe(dur, 0.10f)));

            // Arms throw open on hit and fall limp beside body
            clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", new AnimationCurve(
                new Keyframe(0f, -0.72f),
                new Keyframe(0.14f, -0.18f),
                new Keyframe(0.44f, 0.22f),
                new Keyframe(0.80f, -0.25f),
                new Keyframe(dur, -0.32f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", new AnimationCurve(
                new Keyframe(0f, -0.72f),
                new Keyframe(0.14f, -0.24f),
                new Keyframe(0.44f, 0.18f),
                new Keyframe(0.80f, -0.28f),
                new Keyframe(dur, -0.35f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", new AnimationCurve(
                new Keyframe(0f, 0.05f),
                new Keyframe(0.14f, 0.35f),
                new Keyframe(0.80f, 0.12f),
                new Keyframe(dur, 0.08f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", new AnimationCurve(
                new Keyframe(0f, 0.05f),
                new Keyframe(0.14f, 0.32f),
                new Keyframe(0.80f, 0.05f),
                new Keyframe(dur, 0.02f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", new AnimationCurve(
                new Keyframe(0f, 0.78f),
                new Keyframe(0.44f, 0.45f),
                new Keyframe(0.80f, 0.65f),
                new Keyframe(dur, 0.72f)));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", new AnimationCurve(
                new Keyframe(0f, 0.78f),
                new Keyframe(0.44f, 0.50f),
                new Keyframe(0.80f, 0.68f),
                new Keyframe(dur, 0.75f)));

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.loopBlendOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            settings.keepOriginalOrientation = true;
            settings.heightFromFeet = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static AnimationClip CreateAnimatedWeaponClip(string clipName, float duration, bool loop, WeaponClipKind kind)
        {
            string clipPath = $"{GeneratedHumanoidClipsFolder}/SixArena_{clipName}.anim";
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = $"SixArena_{clipName}" };
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.ClearCurves();

            switch (kind)
            {
                case WeaponClipKind.Hold:
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.42f), new Keyframe(0.6f, 0.44f), new Keyframe(1.2f, 0.42f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.38f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.32f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Twist In-Out", AnimationCurve.Constant(0f, duration, 0.45f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.58f), new Keyframe(0.6f, 0.60f), new Keyframe(1.2f, 0.58f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.35f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.25f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Twist In-Out", AnimationCurve.Constant(0f, duration, -0.65f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(0.6f, 0.04f), new Keyframe(1.2f, 0.02f)));
                    break;

                case WeaponClipKind.Aim:
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.62f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.22f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.42f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Twist In-Out", AnimationCurve.Constant(0f, duration, 0.48f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.72f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.25f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.18f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Twist In-Out", AnimationCurve.Constant(0f, duration, -0.65f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", AnimationCurve.Constant(0f, duration, 0.06f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Head Tilt Left-Right", AnimationCurve.Constant(0f, duration, 0.14f));
                    break;

                case WeaponClipKind.Fire:
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.62f), new Keyframe(0.04f, 0.74f), new Keyframe(0.16f, 0.62f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", new AnimationCurve(new Keyframe(0f, -0.22f), new Keyframe(0.04f, -0.08f), new Keyframe(0.16f, -0.22f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", new AnimationCurve(new Keyframe(0f, -0.40f), new Keyframe(0.04f, -0.50f), new Keyframe(0.16f, -0.40f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.72f), new Keyframe(0.04f, 0.80f), new Keyframe(0.16f, 0.72f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.18f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Twist In-Out", AnimationCurve.Constant(0f, duration, -0.65f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", new AnimationCurve(new Keyframe(0f, 0.04f), new Keyframe(0.04f, -0.06f), new Keyframe(0.16f, 0.04f)));
                    break;

                case WeaponClipKind.Reload:
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.42f), new Keyframe(0.30f, 0.38f), new Keyframe(1.10f, 0.40f), new Keyframe(1.60f, 0.42f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", new AnimationCurve(new Keyframe(0f, -0.38f), new Keyframe(0.30f, -0.24f), new Keyframe(1.60f, -0.38f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, -0.35f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.58f), new Keyframe(0.40f, 0.14f), new Keyframe(0.95f, 0.60f), new Keyframe(1.22f, 0.48f), new Keyframe(1.60f, 0.58f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", new AnimationCurve(new Keyframe(0f, -0.35f), new Keyframe(0.40f, -0.68f), new Keyframe(0.95f, -0.28f), new Keyframe(1.25f, -0.18f), new Keyframe(1.60f, -0.35f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", new AnimationCurve(new Keyframe(0f, -0.25f), new Keyframe(0.40f, -0.55f), new Keyframe(0.95f, -0.18f), new Keyframe(1.22f, -0.60f), new Keyframe(1.60f, -0.25f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(0.45f, 0.12f), new Keyframe(1.60f, 0.02f)));
                    break;

                case WeaponClipKind.Switch:
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.16f, -0.18f), new Keyframe(0.42f, 0.42f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", new AnimationCurve(new Keyframe(0f, -0.38f), new Keyframe(0.16f, 0.32f), new Keyframe(0.42f, -0.38f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", new AnimationCurve(new Keyframe(0f, -0.32f), new Keyframe(0.16f, -0.68f), new Keyframe(0.42f, -0.32f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", new AnimationCurve(new Keyframe(0f, 0.50f), new Keyframe(0.16f, 0.16f), new Keyframe(0.42f, 0.58f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", new AnimationCurve(new Keyframe(0f, -0.35f), new Keyframe(0.16f, -0.58f), new Keyframe(0.42f, -0.35f)));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", new AnimationCurve(new Keyframe(0f, -0.25f), new Keyframe(0.16f, -0.55f), new Keyframe(0.42f, -0.25f)));
                    break;
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static Dictionary<string, AnimationClip> CollectAvailableHumanoidClips()
        {
            var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);

            // Load real Humanoid clips from clean single-armature Cyborg FBX (walk, run)
            string cyborgFbx = $"{ExternalRoot}/Cyborg/cyborg-rigged.fbx";
            LoadClipsFromPath(cyborgFbx, clips);

            if (AssetDatabase.IsValidFolder(CustomHumanoidClipsFolder))
            {
                string[] guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { CustomHumanoidClipsFolder });
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    LoadClipsFromPath(path, clips);
                }
            }

            return clips;
        }

        private static void LoadClipsFromPath(string assetPath, Dictionary<string, AnimationClip> clips)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    string key = NormalizeKey(clip.name);
                    if (!clips.ContainsKey(key))
                        clips.Add(key, clip);
                }
            }
        }

        private static AnimationClip GetClipOrFallback(Dictionary<string, AnimationClip> clips, string key, AnimationClip fallback)
        {
            string normalized = NormalizeKey(key);
            if (clips.TryGetValue(normalized, out AnimationClip exact))
                return exact;
            foreach (KeyValuePair<string, AnimationClip> pair in clips)
            {
                if (pair.Key.Contains(normalized))
                    return pair.Value;
            }
            return fallback;
        }

        private struct StraightStandingPoseData
        {
            public float RootY;
            public float SpineFrontBack;
            public float ChestFrontBack;
            public float LeftUpperLegFrontBack;
            public float RightUpperLegFrontBack;
            public float LeftUpperLegInOut;
            public float RightUpperLegInOut;
            public float LeftUpperLegTwist;
            public float RightUpperLegTwist;
            public float LeftLowerLegStretch;
            public float RightLowerLegStretch;
            public float LeftFootUpDown;
            public float RightFootUpDown;
        }

        private static bool cachedIdlePoseReady;
        private static StraightStandingPoseData cachedIdlePose;
        private static string lastSolverLog = string.Empty;

        private static StraightStandingPoseData ResolveStraightStandingPose(AnimationClip targetClip, Dictionary<string, AnimationClip> clips)
        {
            if (cachedIdlePoseReady)
                return cachedIdlePose;

            return new StraightStandingPoseData
            {
                RootY = ResolveStandingRootHeight(clips),
                SpineFrontBack = 0f,
                ChestFrontBack = 0.04f,
                LeftUpperLegFrontBack = 0.35f,
                RightUpperLegFrontBack = 0.35f,
                LeftUpperLegInOut = -0.25f,
                RightUpperLegInOut = -0.25f,
                LeftUpperLegTwist = -0.02f,
                RightUpperLegTwist = -0.02f,
                LeftLowerLegStretch = 1.0f,
                RightLowerLegStretch = 1.0f,
                LeftFootUpDown = 0f,
                RightFootUpDown = 0f
            };
        }

        private static void SolveIdleClipUsingController(
            AnimatorController controller,
            AnimationClip targetClip,
            Dictionary<string, AnimationClip> clips)
        {
            var result = new StraightStandingPoseData
            {
                RootY = ResolveStandingRootHeight(clips),
                SpineFrontBack = 0f,
                ChestFrontBack = 0.04f,
                LeftUpperLegFrontBack = 0.35f,
                RightUpperLegFrontBack = 0.35f,
                LeftUpperLegInOut = -0.25f,
                RightUpperLegInOut = -0.25f,
                LeftUpperLegTwist = -0.02f,
                RightUpperLegTwist = -0.02f,
                LeftLowerLegStretch = 1.0f,
                RightLowerLegStretch = 1.0f,
                LeftFootUpDown = 0f,
                RightFootUpDown = 0f
            };

            string[] refFbxPaths =
            {
                $"{ExternalRoot}/CasualMan/man-rigged.fbx",
                $"{ExternalRoot}/SciFiSoldier/sci-fi-soldier-rigged.fbx",
                $"{ExternalRoot}/Cyborg/cyborg-rigged.fbx"
            };

            var rigSamples = new List<(GameObject go, Animator anim, Transform hips, Transform spine, Transform head, Transform leftUp, Transform leftKnee, Transform leftFoot, Transform rightUp, Transform rightKnee, Transform rightFoot)>();
            var report = new System.Text.StringBuilder();
            report.AppendLine($"[6Arena] Direct AnimatorController Idle Solver ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");

            try
            {
                foreach (string fbxPath in refFbxPaths)
                {
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                    Avatar avatar = FindAvatar(fbxPath);
                    if (asset == null || avatar == null || !avatar.isHuman)
                        continue;

                    GameObject go = UnityEngine.Object.Instantiate(asset, Vector3.zero, Quaternion.identity);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    Animator anim = GetOrAdd<Animator>(go);
                    anim.avatar = avatar;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    anim.runtimeAnimatorController = controller;

                    Transform hips = FindChildRecursive(go.transform, "Hips");
                    Transform spine = FindChildRecursive(go.transform, "Spine") ?? FindChildRecursive(go.transform, "Spine01");
                    Transform head = FindChildRecursive(go.transform, "Head");
                    Transform leftUp = FindChildRecursive(go.transform, "LeftUpLeg");
                    Transform leftKnee = FindChildRecursive(go.transform, "LeftLeg");
                    Transform leftFoot = FindChildRecursive(go.transform, "LeftFoot");
                    Transform rightUp = FindChildRecursive(go.transform, "RightUpLeg");
                    Transform rightKnee = FindChildRecursive(go.transform, "RightLeg");
                    Transform rightFoot = FindChildRecursive(go.transform, "RightFoot");

                    if (hips == null || leftUp == null || leftKnee == null || leftFoot == null ||
                        rightUp == null || rightKnee == null || rightFoot == null)
                    {
                        UnityEngine.Object.DestroyImmediate(go);
                        continue;
                    }

                    rigSamples.Add((go, anim, hips, spine, head, leftUp, leftKnee, leftFoot, rightUp, rightKnee, rightFoot));
                }

                if (rigSamples.Count == 0)
                    return;

                (float fwdDeg, float spreadDeg, float torsoDeg, float kneeDeg, float footY) EvalPose(float legFB, float legIO, float spineFB)
                {
                    WriteStandingClipCurves(targetClip, 1.8f, result.RootY, spineFB, spineFB * 0.5f + 0.04f, legFB, legIO, -0.02f, 1.0f, 0f);
                    EditorUtility.SetDirty(targetClip);
                    AssetDatabase.SaveAssets();

                    float sumFwd = 0f, sumSpread = 0f, sumTorso = 0f, sumKnee = 0f, sumFootY = 0f;

                    for (int i = 0; i < rigSamples.Count; i++)
                    {
                        var r = rigSamples[i];
                        r.anim.runtimeAnimatorController = null;
                        r.anim.runtimeAnimatorController = controller;
                        r.anim.Rebind();
                        r.anim.SetBool("IsGrounded", true);
                        r.anim.SetFloat("Speed", 0f);
                        r.anim.SetFloat("MoveX", 0f);
                        r.anim.SetFloat("MoveY", 0f);
                        r.anim.SetInteger("WeaponType", 1);
                        if (r.anim.layerCount > 1)
                            r.anim.SetLayerWeight(1, 1f);

                        r.anim.Update(0.15f);
                        r.anim.Update(0.15f);

                        Vector3 lLeg = r.leftFoot.position - r.leftUp.position;
                        Vector3 rLeg = r.rightFoot.position - r.rightUp.position;
                        float lFwd = Mathf.Atan2(Vector3.Dot(lLeg, r.go.transform.forward), -Vector3.Dot(lLeg, r.go.transform.up)) * Mathf.Rad2Deg;
                        float rFwd = Mathf.Atan2(Vector3.Dot(rLeg, r.go.transform.forward), -Vector3.Dot(rLeg, r.go.transform.up)) * Mathf.Rad2Deg;
                        sumFwd += 0.5f * (lFwd + rFwd);

                        Vector3 lThigh = r.leftKnee.position - r.leftUp.position;
                        Vector3 rThigh = r.rightKnee.position - r.rightUp.position;
                        float lSp = Mathf.Atan2(-Vector3.Dot(lThigh, r.go.transform.right), -Vector3.Dot(lThigh, r.go.transform.up)) * Mathf.Rad2Deg;
                        float rSp = Mathf.Atan2(Vector3.Dot(rThigh, r.go.transform.right), -Vector3.Dot(rThigh, r.go.transform.up)) * Mathf.Rad2Deg;
                        sumSpread += 0.5f * (lSp + rSp);

                        Transform top = r.head ?? r.spine;
                        if (top != null)
                        {
                            Vector3 torso = top.position - r.hips.position;
                            sumTorso += Mathf.Atan2(Vector3.Dot(torso, r.go.transform.forward), Vector3.Dot(torso, r.go.transform.up)) * Mathf.Rad2Deg;
                        }

                        sumKnee += Vector3.Angle(r.leftUp.position - r.leftKnee.position, r.leftFoot.position - r.leftKnee.position);
                        sumFootY += 0.5f * (r.leftFoot.position.y + r.rightFoot.position.y);
                    }

                    float inv = 1f / rigSamples.Count;
                    return (sumFwd * inv, sumSpread * inv, sumTorso * inv, sumKnee * inv, sumFootY * inv);
                }

                // 1) Sweep Upper Leg Front-Back across [-0.40, +0.90] directly through AnimatorController
                float[] fbSweep = { -0.35f, -0.15f, 0.0f, 0.15f, 0.30f, 0.45f, 0.60f, 0.75f, 0.90f };
                float bestFb = 0.35f;
                float bestAbsFwd = float.MaxValue;
                float loFb = fbSweep[0], hiFb = fbSweep[fbSweep.Length - 1];
                float loFwd = 0f, hiFwd = 0f;
                bool foundBracket = false;

                for (int i = 0; i < fbSweep.Length; i++)
                {
                    var m = EvalPose(fbSweep[i], -0.25f, 0f);
                    report.AppendLine($"Sweep LegFB={fbSweep[i]:+0.000;-0.000} -> fwdDeg={m.fwdDeg:+0.00;-0.00}, spread={m.spreadDeg:+0.00;-0.00}, torso={m.torsoDeg:+0.00;-0.00}, knee={m.kneeDeg:0.0}, footY={m.footY:0.000}");
                    if (Mathf.Abs(m.fwdDeg) < bestAbsFwd)
                    {
                        bestAbsFwd = Mathf.Abs(m.fwdDeg);
                        bestFb = fbSweep[i];
                    }

                    if (i > 0)
                    {
                        if (!foundBracket && ((loFwd <= 0f && m.fwdDeg >= 0f) || (loFwd >= 0f && m.fwdDeg <= 0f)))
                        {
                            loFb = fbSweep[i - 1];
                            hiFb = fbSweep[i];
                            hiFwd = m.fwdDeg;
                            foundBracket = true;
                        }
                        else if (!foundBracket)
                        {
                            loFwd = m.fwdDeg;
                        }
                    }
                    else
                    {
                        loFwd = m.fwdDeg;
                    }
                }

                if (foundBracket)
                {
                    for (int iter = 0; iter < 10; iter++)
                    {
                        float midFb = 0.5f * (loFb + hiFb);
                        float midFwd = EvalPose(midFb, -0.25f, 0f).fwdDeg;
                        if ((loFwd <= 0f && midFwd <= 0f) || (loFwd >= 0f && midFwd >= 0f))
                        {
                            loFb = midFb;
                            loFwd = midFwd;
                        }
                        else
                        {
                            hiFb = midFb;
                            hiFwd = midFwd;
                        }
                        bestFb = midFb;
                    }
                }

                // 2) Sweep Upper Leg In-Out for clean tall warrior hip-width stance (~2.5 deg)
                float[] ioSweep = { -0.85f, -0.60f, -0.35f, -0.10f, 0.15f, 0.40f };
                float bestIo = -0.25f;
                float bestAbsSpread = float.MaxValue;
                float loIo = ioSweep[0], hiIo = ioSweep[ioSweep.Length - 1];
                float loSp = 0f;
                bool foundIoBracket = false;
                for (int i = 0; i < ioSweep.Length; i++)
                {
                    float sp = EvalPose(bestFb, ioSweep[i], 0f).spreadDeg - 2.5f;
                    report.AppendLine($"Sweep LegIO={ioSweep[i]:+0.000;-0.000} -> spread={sp + 2.5f:+0.00;-0.00}");
                    if (Mathf.Abs(sp) < bestAbsSpread)
                    {
                        bestAbsSpread = Mathf.Abs(sp);
                        bestIo = ioSweep[i];
                    }
                    if (i > 0 && !foundIoBracket && ((loSp <= 0f && sp >= 0f) || (loSp >= 0f && sp <= 0f)))
                    {
                        loIo = ioSweep[i - 1];
                        hiIo = ioSweep[i];
                        foundIoBracket = true;
                    }
                    else if (!foundIoBracket)
                    {
                        loSp = sp;
                    }
                }
                if (foundIoBracket)
                {
                    for (int iter = 0; iter < 8; iter++)
                    {
                        float midIo = 0.5f * (loIo + hiIo);
                        float midSp = EvalPose(bestFb, midIo, 0f).spreadDeg - 2.5f;
                        if ((loSp <= 0f && midSp <= 0f) || (loSp >= 0f && midSp >= 0f))
                        {
                            loIo = midIo;
                            loSp = midSp;
                        }
                        else
                        {
                            hiIo = midIo;
                        }
                        bestIo = midIo;
                    }
                }

                // 3) Sweep Spine Front-Back for tall proud upright torso (0.0 deg pitch)
                float[] spineSweep = { -0.25f, -0.10f, 0.0f, 0.10f, 0.25f };
                float bestSpine = 0f;
                float bestAbsTorso = float.MaxValue;
                float loSpn = spineSweep[0], hiSpn = spineSweep[spineSweep.Length - 1];
                float loTor = 0f;
                bool foundSpineBracket = false;
                for (int i = 0; i < spineSweep.Length; i++)
                {
                    float tDeg = EvalPose(bestFb, bestIo, spineSweep[i]).torsoDeg;
                    report.AppendLine($"Sweep SpineFB={spineSweep[i]:+0.000;-0.000} -> torso={tDeg:+0.00;-0.00}");
                    if (Mathf.Abs(tDeg) < bestAbsTorso)
                    {
                        bestAbsTorso = Mathf.Abs(tDeg);
                        bestSpine = spineSweep[i];
                    }
                    if (i > 0 && !foundSpineBracket && ((loTor <= 0f && tDeg >= 0f) || (loTor >= 0f && tDeg <= 0f)))
                    {
                        loSpn = spineSweep[i - 1];
                        hiSpn = spineSweep[i];
                        foundSpineBracket = true;
                    }
                    else if (!foundSpineBracket)
                    {
                        loTor = tDeg;
                    }
                }
                if (foundSpineBracket)
                {
                    for (int iter = 0; iter < 8; iter++)
                    {
                        float midSpn = 0.5f * (loSpn + hiSpn);
                        float midTor = EvalPose(bestFb, bestIo, midSpn).torsoDeg;
                        if ((loTor <= 0f && midTor <= 0f) || (loTor >= 0f && midTor >= 0f))
                        {
                            loSpn = midSpn;
                            loTor = midTor;
                        }
                        else
                        {
                            hiSpn = midSpn;
                        }
                        bestSpine = midSpn;
                    }
                }

                var finalEval = EvalPose(bestFb, bestIo, bestSpine);
                result.SpineFrontBack = bestSpine;
                result.ChestFrontBack = bestSpine * 0.5f + 0.04f;
                result.LeftUpperLegFrontBack = bestFb;
                result.RightUpperLegFrontBack = bestFb;
                result.LeftUpperLegInOut = bestIo;
                result.RightUpperLegInOut = bestIo;

                WriteStandingClipCurves(targetClip, 1.8f, result.RootY, result.SpineFrontBack, result.ChestFrontBack, bestFb, bestIo, -0.02f, 1.0f, 0f);
                EditorUtility.SetDirty(targetClip);

                AnimationClip healClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{GeneratedHumanoidClipsFolder}/SixArena_Healing.anim");
                if (healClip != null)
                {
                    WriteStandingClipCurves(healClip, 0.45f, result.RootY, result.SpineFrontBack, result.ChestFrontBack, bestFb, bestIo, -0.02f, 1.0f, 0f);
                    EditorUtility.SetDirty(healClip);
                }

                report.AppendLine($"SOLVED: UpperLegFB={bestFb:F4}, UpperLegInOut={bestIo:F4}, SpineFB={bestSpine:F4} => fwdDeg={finalEval.fwdDeg:+0.00;-0.00}, spread={finalEval.spreadDeg:+0.00;-0.00}, torso={finalEval.torsoDeg:+0.00;-0.00}, knee={finalEval.kneeDeg:0.0}, footY={finalEval.footY:0.000}");
            }
            finally
            {
                for (int i = 0; i < rigSamples.Count; i++)
                    UnityEngine.Object.DestroyImmediate(rigSamples[i].go);
                lastSolverLog = report.ToString();
            }

            cachedIdlePose = result;
            cachedIdlePoseReady = true;
        }

        private static void VerifyAllPrefabsIdleStance(AnimatorController controller)
        {
            var sb = new System.Text.StringBuilder();
            if (!string.IsNullOrEmpty(lastSolverLog))
                sb.AppendLine(lastSolverLog);
            sb.AppendLine("[6Arena] Full AnimatorController Idle Verification Across All 9 Prefabs:");

            foreach (CharacterSpec spec in Characters)
            {
                string prefabPath = $"{PrefabRoot}/{spec.Id}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                    continue;

                GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (instance == null)
                    continue;

                instance.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    Animator anim = instance.GetComponent<Animator>();
                    if (anim == null)
                        continue;

                    anim.runtimeAnimatorController = controller;
                    anim.applyRootMotion = false;
                    anim.Rebind();
                    anim.SetBool("IsGrounded", true);
                    anim.SetFloat("Speed", 0f);
                    anim.SetFloat("MoveX", 0f);
                    anim.SetFloat("MoveY", 0f);
                    anim.SetInteger("WeaponType", 1);
                    if (anim.layerCount > 1)
                        anim.SetLayerWeight(1, 1f);

                    anim.Update(0.15f);
                    anim.Update(0.15f);

                    Transform hips = FindChildRecursive(instance.transform, "Hips");
                    Transform spine = FindChildRecursive(instance.transform, "Spine") ?? FindChildRecursive(instance.transform, "Spine01");
                    Transform head = FindChildRecursive(instance.transform, "Head");
                    Transform leftUp = FindChildRecursive(instance.transform, "LeftUpLeg");
                    Transform leftKnee = FindChildRecursive(instance.transform, "LeftLeg");
                    Transform leftFoot = FindChildRecursive(instance.transform, "LeftFoot");
                    Transform rightUp = FindChildRecursive(instance.transform, "RightUpLeg");
                    Transform rightFoot = FindChildRecursive(instance.transform, "RightFoot");

                    if (hips == null || leftUp == null || leftKnee == null || leftFoot == null || rightUp == null || rightFoot == null)
                        continue;

                    Vector3 lLeg = leftFoot.position - leftUp.position;
                    Vector3 rLeg = rightFoot.position - rightUp.position;
                    float lFwd = Mathf.Atan2(lLeg.z, -lLeg.y) * Mathf.Rad2Deg;
                    float rFwd = Mathf.Atan2(rLeg.z, -rLeg.y) * Mathf.Rad2Deg;
                    Vector3 lThigh = leftKnee.position - leftUp.position;
                    float lSp = Mathf.Atan2(-lThigh.x, -lThigh.y) * Mathf.Rad2Deg;
                    float kneeDeg = Vector3.Angle(leftUp.position - leftKnee.position, leftFoot.position - leftKnee.position);
                    Transform top = head ?? spine;
                    float torsoDeg = top != null ? Mathf.Atan2((top.position - hips.position).z, (top.position - hips.position).y) * Mathf.Rad2Deg : 0f;

                    sb.AppendLine($"  {spec.Id,-14} LeftFwd={lFwd:+0.00;-0.00}deg  RightFwd={rFwd:+0.00;-0.00}deg  Spread={lSp:+0.00;-0.00}deg  Torso={torsoDeg:+0.00;-0.00}deg  Knee={kneeDeg:0.0}deg  FootY={leftFoot.position.y:0.000}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string logsDir = Path.Combine(projectRoot, "Logs");
            Directory.CreateDirectory(logsDir);
            string logPath = Path.Combine(logsDir, "SixArena_IdleVerify.txt");
            File.WriteAllText(logPath, sb.ToString());
            Debug.Log(sb.ToString());
        }

        private static void WriteStandingClipCurves(
            AnimationClip clip,
            float duration,
            float rootY,
            float baseSpine,
            float baseChest,
            float legFB,
            float legIO,
            float legTwist,
            float kneeStretch,
            float footUD)
        {
            clip.ClearCurves();
            float midTime = duration * 0.5f;

            AnimationCurve spineCurve = new AnimationCurve(
                new Keyframe(0f, baseSpine),
                new Keyframe(midTime, baseSpine - 0.008f),
                new Keyframe(duration, baseSpine));
            AnimationCurve chestCurve = new AnimationCurve(
                new Keyframe(0f, baseChest),
                new Keyframe(midTime, baseChest + 0.014f),
                new Keyframe(duration, baseChest));

            clip.SetCurve(string.Empty, typeof(Animator), "Spine Front-Back", spineCurve);
            clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", chestCurve);

            clip.SetCurve(string.Empty, typeof(Animator), "RootT.x", AnimationCurve.Constant(0f, duration, 0f));
            clip.SetCurve(string.Empty, typeof(Animator), "RootT.y", AnimationCurve.Constant(0f, duration, rootY));
            clip.SetCurve(string.Empty, typeof(Animator), "RootT.z", AnimationCurve.Constant(0f, duration, 0f));
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.x", AnimationCurve.Constant(0f, duration, 0f));
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.y", AnimationCurve.Constant(0f, duration, 0f));
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.z", AnimationCurve.Constant(0f, duration, 0f));
            clip.SetCurve(string.Empty, typeof(Animator), "RootQ.w", AnimationCurve.Constant(0f, duration, 1f));

            clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg Front-Back", AnimationCurve.Constant(0f, duration, legFB));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg Front-Back", AnimationCurve.Constant(0f, duration, legFB));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Lower Leg Stretch", AnimationCurve.Constant(0f, duration, kneeStretch));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Lower Leg Stretch", AnimationCurve.Constant(0f, duration, kneeStretch));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg In-Out", AnimationCurve.Constant(0f, duration, legIO));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg In-Out", AnimationCurve.Constant(0f, duration, legIO));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg Twist In-Out", AnimationCurve.Constant(0f, duration, legTwist));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg Twist In-Out", AnimationCurve.Constant(0f, duration, legTwist));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Foot Up-Down", AnimationCurve.Constant(0f, duration, footUD));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Foot Up-Down", AnimationCurve.Constant(0f, duration, footUD));

            clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.72f));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.72f));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.78f));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.78f));
            clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.05f));
            clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.05f));

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.loopBlendOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            settings.keepOriginalOrientation = true;
            settings.heightFromFeet = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        private static float ResolveStandingRootHeight(Dictionary<string, AnimationClip> clips)
        {
            AnimationClip reference = GetClipOrFallback(clips, "walk", null) ?? GetClipOrFallback(clips, "run", null);
            if (reference != null)
            {
                EditorCurveBinding rootYBinding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), "RootT.y");
                AnimationCurve rootYCurve = AnimationUtility.GetEditorCurve(reference, rootYBinding);
                if (rootYCurve != null && rootYCurve.length > 0)
                {
                    float sum = 0f;
                    for (int i = 0; i < rootYCurve.length; i++)
                        sum += rootYCurve.keys[i].value;
                    float average = sum / rootYCurve.length;
                    if (average > 0.6f && average < 1.3f)
                        return Mathf.Clamp(average, 0.90f, 1.02f);
                }
            }
            return 0.955f;
        }

        private static AnimationClip GetOrCreateHumanoidPoseClip(
            string clipName,
            Dictionary<string, AnimationClip> clips,
            bool loop,
            float spineBend,
            float hipLegBend,
            float kneeBend,
            float armRaise = 0f,
            float rootHeightRatio = 1f,
            bool setRootAndLegs = true)
        {
            string normalized = NormalizeKey(clipName);
            if (clips.TryGetValue(normalized, out AnimationClip existingExternal))
                return existingExternal;

            string clipPath = $"{GeneratedHumanoidClipsFolder}/SixArena_{clipName}.anim";
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = $"SixArena_{clipName}" };
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.ClearCurves();
            float duration = loop ? 1.8f : (clipName == "Land" ? 0.18f : (clipName == "Jump" ? 0.30f : 0.45f));
            float midTime = duration * 0.5f;
            bool isStraightStand = Mathf.Abs(hipLegBend) <= 0.001f && Mathf.Abs(kneeBend) <= 0.001f;
            StraightStandingPoseData straightPose = isStraightStand ? ResolveStraightStandingPose(clip, clips) : default;

            if (isStraightStand && setRootAndLegs)
            {
                WriteStandingClipCurves(
                    clip,
                    duration,
                    straightPose.RootY * rootHeightRatio,
                    straightPose.SpineFrontBack,
                    straightPose.ChestFrontBack,
                    straightPose.LeftUpperLegFrontBack,
                    straightPose.LeftUpperLegInOut,
                    straightPose.LeftUpperLegTwist,
                    straightPose.LeftLowerLegStretch,
                    straightPose.LeftFootUpDown);
            }
            else
            {
                float baseSpine = isStraightStand ? straightPose.SpineFrontBack : -spineBend;
                float baseChest = isStraightStand ? straightPose.ChestFrontBack : -spineBend * 0.5f;

                AnimationCurve spineCurve = loop
                    ? new AnimationCurve(
                        new Keyframe(0f, baseSpine),
                        new Keyframe(midTime, baseSpine - 0.015f),
                        new Keyframe(duration, baseSpine))
                    : AnimationCurve.Constant(0f, duration, baseSpine);

                AnimationCurve chestCurve = loop
                    ? new AnimationCurve(
                        new Keyframe(0f, baseChest),
                        new Keyframe(midTime, baseChest + 0.025f),
                        new Keyframe(duration, baseChest))
                    : AnimationCurve.Constant(0f, duration, baseChest);

                clip.SetCurve(string.Empty, typeof(Animator), "Spine Front-Back", spineCurve);
                clip.SetCurve(string.Empty, typeof(Animator), "Chest Front-Back", chestCurve);

                if (setRootAndLegs)
                {
                    float standingRootY = isStraightStand ? straightPose.RootY : ResolveStandingRootHeight(clips);
                    float targetRootY = Mathf.Max(0.12f, standingRootY * rootHeightRatio);
                    clip.SetCurve(string.Empty, typeof(Animator), "RootT.x", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootT.y", AnimationCurve.Constant(0f, duration, targetRootY));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootT.z", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootQ.x", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootQ.y", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootQ.z", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "RootQ.w", AnimationCurve.Constant(0f, duration, 1f));

                    clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg Front-Back", AnimationCurve.Constant(0f, duration, -hipLegBend));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg Front-Back", AnimationCurve.Constant(0f, duration, -hipLegBend));
                    float kneeVal = Mathf.Abs(kneeBend) > 0.001f ? -kneeBend : 0.96f;
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Lower Leg Stretch", AnimationCurve.Constant(0f, duration, kneeVal));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Lower Leg Stretch", AnimationCurve.Constant(0f, duration, kneeVal));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg In-Out", AnimationCurve.Constant(0f, duration, -0.10f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg In-Out", AnimationCurve.Constant(0f, duration, -0.10f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Upper Leg Twist In-Out", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Upper Leg Twist In-Out", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Foot Up-Down", AnimationCurve.Constant(0f, duration, 0f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Foot Up-Down", AnimationCurve.Constant(0f, duration, 0f));
                }

                if (armRaise > 0.001f)
                {
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", AnimationCurve.Constant(0f, duration, armRaise));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.35f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.45f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", AnimationCurve.Constant(0f, duration, armRaise * 0.85f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.35f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.55f));
                }
                else
                {
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.72f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Down-Up", AnimationCurve.Constant(0f, duration, -0.72f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.78f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Forearm Stretch", AnimationCurve.Constant(0f, duration, 0.78f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Right Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.05f));
                    clip.SetCurve(string.Empty, typeof(Animator), "Left Arm Front-Back", AnimationCurve.Constant(0f, duration, 0.05f));
                }
            }

            AnimationClipSettings clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = loop;
            clipSettings.loopBlendPositionY = true;
            clipSettings.loopBlendPositionXZ = true;
            clipSettings.loopBlendOrientation = true;
            clipSettings.keepOriginalPositionY = true;
            clipSettings.keepOriginalPositionXZ = true;
            clipSettings.keepOriginalOrientation = true;
            clipSettings.heightFromFeet = false;
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static string NormalizeKey(string value)
        {
            return value.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
        }

        private static void ClearStateMachine(AnimatorStateMachine machine)
        {
            while (machine.anyStateTransitions.Length > 0)
                machine.RemoveAnyStateTransition(machine.anyStateTransitions[0]);
            while (machine.states.Length > 0)
                machine.RemoveState(machine.states[0].state);
        }

        private static void AddAnyTransition(
            AnimatorStateMachine machine,
            AnimatorState target,
            string param,
            AnimatorConditionMode mode,
            float threshold)
        {
            AnimatorStateTransition t = machine.AddAnyStateTransition(target);
            t.hasExitTime = false;
            t.duration = 0.1f;
            t.canTransitionToSelf = false;
            t.AddCondition(mode, threshold, param);
        }

        private static void AddExitTransition(
            AnimatorState source,
            AnimatorState target,
            string param,
            AnimatorConditionMode mode)
        {
            AnimatorStateTransition t = source.AddTransition(target);
            t.hasExitTime = false;
            t.duration = 0.14f;
            t.AddCondition(mode, 0f, param);
        }

        private static void AddTimedExit(AnimatorState source, AnimatorState target, float exitTime)
        {
            AnimatorStateTransition t = source.AddTransition(target);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = 0.12f;
        }

        private static Material CreateOrUpdateUrpMaterial(
            string id,
            string texturesFolder,
            string materialsFolder,
            Shader urpLit)
        {
            string materialPath = $"{materialsFolder}/{id}_Lit.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(urpLit);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else
            {
                material.shader = urpLit;
            }

            Texture2D baseColor = FindTextureByToken(texturesFolder, "basecolor");
            Texture2D normalMap = FindTextureByToken(texturesFolder, "normal");
            Texture2D metallicMap = FindTextureByToken(texturesFolder, "_metallic.");
            Texture2D roughnessMap = FindTextureByToken(texturesFolder, "roughness.");

            if (baseColor != null && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", baseColor);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", Color.white);

            if (normalMap != null)
            {
                ConfigureNormalMap(normalMap);
                if (material.HasProperty("_BumpMap"))
                {
                    material.SetTexture("_BumpMap", normalMap);
                    material.EnableKeyword("_NORMALMAP");
                }
            }

            Texture2D packedMetallicGloss = CreatePackedMetallicGlossTexture(
                id,
                texturesFolder,
                metallicMap,
                roughnessMap);

            if (packedMetallicGloss != null && material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", packedMetallicGloss);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                if (material.HasProperty("_Smoothness"))
                    material.SetFloat("_Smoothness", 1f);
            }
            else
            {
                if (material.HasProperty("_Metallic"))
                    material.SetFloat("_Metallic", 0.1f);
                if (material.HasProperty("_Smoothness"))
                    material.SetFloat("_Smoothness", 0.35f);
            }

            material.name = $"{id}_Lit";
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D CreatePackedMetallicGlossTexture(
            string id,
            string texturesFolder,
            Texture2D metallicMap,
            Texture2D roughnessMap)
        {
            if (metallicMap == null && roughnessMap == null)
                return null;

            string packedPath = $"{texturesFolder}/{id}_MetallicSmoothness.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);
            if (existing != null)
                return existing;

            Texture2D reference = roughnessMap != null ? roughnessMap : metallicMap;
            int width = reference.width;
            int height = reference.height;

            bool restoreMetal = SetTextureReadable(metallicMap, true);
            bool restoreRough = SetTextureReadable(roughnessMap, true);

            try
            {
                Color32[] metalPixels = metallicMap != null && metallicMap.width == width && metallicMap.height == height
                    ? metallicMap.GetPixels32()
                    : null;
                Color32[] roughPixels = roughnessMap != null && roughnessMap.width == width && roughnessMap.height == height
                    ? roughnessMap.GetPixels32()
                    : null;

                Color32[] output = new Color32[width * height];
                for (int i = 0; i < output.Length; i++)
                {
                    byte m = metalPixels != null ? metalPixels[i].r : (byte)0;
                    byte s = roughPixels != null ? (byte)(255 - roughPixels[i].r) : (byte)90;
                    output[i] = new Color32(m, m, m, s);
                }

                Texture2D packed = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                packed.SetPixels32(output);
                packed.Apply();

                string diskPath = Path.Combine(
                    Directory.GetParent(Application.dataPath).FullName,
                    packedPath.Replace('/', Path.DirectorySeparatorChar));
                File.WriteAllBytes(diskPath, packed.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(packed);
            }
            finally
            {
                if (restoreMetal)
                    SetTextureReadable(metallicMap, false);
                if (restoreRough)
                    SetTextureReadable(roughnessMap, false);
            }

            AssetDatabase.ImportAsset(packedPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(packedPath) as TextureImporter;
            if (importer != null)
            {
                importer.sRGBTexture = false;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);
        }

        private static bool SetTextureReadable(Texture2D texture, bool readable)
        {
            if (texture == null)
                return false;

            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.isReadable == readable)
                return false;

            importer.isReadable = readable;
            importer.SaveAndReimport();
            return true;
        }

        private static void ConfigureNormalMap(Texture2D normalMap)
        {
            string path = AssetDatabase.GetAssetPath(normalMap);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }

        private static Texture2D FindTextureByToken(string texturesFolder, string token)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { texturesFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileName(path).ToLowerInvariant();
                if (fileName.Contains(token.ToLowerInvariant()))
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return null;
        }

        private static Avatar FindAvatar(string fbxPath)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (asset is Avatar avatar && avatar.isValid)
                    return avatar;
            }
            return null;
        }

        private static void TrySetTagAndLayers(GameObject root)
        {
            root.tag = "Player";
            int playerLayer = LayerMask.NameToLayer("Player");
            int modelLayer = LayerMask.NameToLayer("LocalPlayerModel");
            if (playerLayer >= 0)
                root.layer = playerLayer;
            if (modelLayer >= 0)
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                    renderer.gameObject.layer = modelLayer;
            }
        }

        private static void ConfigureDualCameraRig(
            GameObject character,
            ThirdPersonCameraController cameraController,
            CharacterMovementSettings movementSettings,
            out FirstPersonViewRig fpsRig)
        {
            Transform pivot = character.transform.Find("CameraPivot");
            if (pivot == null)
            {
                pivot = new GameObject("CameraPivot").transform;
                pivot.SetParent(character.transform, false);
                pivot.localPosition = Vector3.up * (movementSettings != null ? movementSettings.CameraFollowHeight : 1.55f);
            }

            Camera cam = pivot.GetComponentInChildren<Camera>(true);
            AudioListener listener;
            if (cam == null)
            {
                GameObject camObj = new GameObject("PlayerCamera");
                camObj.transform.SetParent(pivot, false);
                cam = camObj.AddComponent<Camera>();
                listener = camObj.AddComponent<AudioListener>();
                cam.enabled = false;
                listener.enabled = false;
                cam.fieldOfView = 62f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 1200f;
                cam.allowHDR = true;
            }
            else
            {
                listener = GetOrAdd<AudioListener>(cam.gameObject);
            }

            Transform fpsRoot = cam.transform.Find("FirstPersonRig");
            if (fpsRoot == null)
            {
                fpsRoot = new GameObject("FirstPersonRig").transform;
                fpsRoot.SetParent(cam.transform, false);
            }

            fpsRig = GetOrAdd<FirstPersonViewRig>(fpsRoot.gameObject);
            Transform weaponAnchor = fpsRoot.Find("WeaponAnchor");
            if (weaponAnchor == null)
            {
                weaponAnchor = new GameObject("WeaponAnchor").transform;
                weaponAnchor.SetParent(fpsRoot, false);
            }

            int fpsLayer = LayerMask.NameToLayer("WeaponPreview");
            if (fpsLayer >= 0)
                weaponAnchor.gameObject.layer = fpsLayer;

            fpsRig.Configure(weaponAnchor, null);
            cameraController.Configure(character.transform, pivot, cam, listener);
        }

        private static void ConfigureCharacterLodGroup(GameObject root)
        {
            LODGroup lodGroup = GetOrAdd<LODGroup>(root);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;

            lodGroup.SetLODs(new[] { new LOD(0.02f, renderers) });
            lodGroup.RecalculateBounds();
        }

        private static void AssignDefaultWeapons(WeaponController weaponController)
        {
            WeaponStatsSO ak47 = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/AssaultRifle_VX17.asset");
            WeaponStatsSO awm = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Sniper_AX50.asset");
            WeaponStatsSO ump = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/SMG_Vector9.asset");
            WeaponStatsSO katta = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Shotgun_M870.asset");
            WeaponStatsSO knife = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Melee_CombatKnife.asset");
            WeaponStatsSO frag = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Grenade_Frag.asset");

            AssignObjectReference(weaponController, "defaultPrimaryWeapon", ak47);
            AssignObjectReference(weaponController, "defaultSecondaryWeapon", ump);
            AssignObjectReference(weaponController, "defaultMeleeWeapon", knife);
            AssignObjectReference(weaponController, "defaultThrowableWeapon", frag);
            AssignObjectReference(weaponController, "ak47Stats", ak47);
            AssignObjectReference(weaponController, "awmStats", awm);
            AssignObjectReference(weaponController, "umpStats", ump);
            AssignObjectReference(weaponController, "kattaShotgunStats", katta);
        }

        private static void ConfigureHitboxZones(Animator animator, CharacterHealth health)
        {
            if (animator == null || !animator.isHuman)
                return;

            int hitboxLayer = LayerMask.NameToLayer(GameConstants.LayerHitbox);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
                EnsureHitbox(head, GameConstants.TagHitboxHead, HitZone.Head, health, hitboxLayer, 0.14f);

            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            if (chest != null)
                EnsureHitbox(chest, GameConstants.TagHitboxBody, HitZone.Body, health, hitboxLayer, 0.24f);
        }

        private static void EnsureHitbox(
            Transform bone,
            string tagName,
            HitZone zone,
            CharacterHealth health,
            int layer,
            float radius)
        {
            Transform existing = bone.Find($"Hitbox_{zone}");
            GameObject go = existing != null ? existing.gameObject : new GameObject($"Hitbox_{zone}");
            if (existing == null)
                go.transform.SetParent(bone, false);

            go.tag = tagName;
            if (layer >= 0)
                go.layer = layer;

            SphereCollider col = GetOrAdd<SphereCollider>(go);
            col.radius = radius;
            col.isTrigger = false;

            HitboxZone hz = GetOrAdd<HitboxZone>(go);
            hz.Configure(zone, health);
        }

        private static void AttachWeaponAndIkSockets(
            Animator animator,
            Transform root,
            out Transform mount,
            out Transform backPrimaryMount,
            out Transform backSecondaryMount)
        {
            Transform hand = animator != null && animator.isHuman
                ? animator.GetBoneTransform(HumanBodyBones.RightHand)
                : null;
            Transform chest = animator != null && animator.isHuman
                ? (animator.GetBoneTransform(HumanBodyBones.UpperChest)
                   ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                   ?? animator.GetBoneTransform(HumanBodyBones.Spine))
                : null;
            Transform chestParent = chest != null ? chest : root;
            Vector3 chestPos = chest != null ? chest.position : root.position + Vector3.up * 1.25f;

            // Remove any legacy RightHand-parented mount before placing chest tactical rifle socket
            if (hand != null)
            {
                Transform staleMount = hand.Find("WeaponMount");
                if (staleMount != null && staleMount != chestParent.Find("WeaponMount"))
                    UnityEngine.Object.DestroyImmediate(staleMount.gameObject);
            }

            // BGMI / Free Fire chest-carried tactical rifle pose: stable across torso rather than dangling off twisted wrist bones
            mount = chestParent.Find("WeaponMount");
            if (mount == null)
                mount = new GameObject("WeaponMount").transform;

            mount.SetParent(null, false);
            mount.SetPositionAndRotation(
                chestPos + root.forward * 0.25f + root.right * 0.14f + root.up * 0.02f,
                Quaternion.LookRotation((root.forward * 0.88f - root.right * 0.45f - root.up * 0.10f).normalized, root.up));
            mount.SetParent(chestParent, true);

            if (mount.Find("LeftHandIKTarget") == null)
            {
                Transform ik = new GameObject("LeftHandIKTarget").transform;
                ik.SetParent(mount, false);
                ik.localPosition = new Vector3(-0.02f, 0.00f, 0.28f);
                ik.localRotation = Quaternion.identity;
            }

            backPrimaryMount = chestParent.Find("BackPrimaryMount");
            if (backPrimaryMount == null)
                backPrimaryMount = new GameObject("BackPrimaryMount").transform;
            backPrimaryMount.SetParent(null, false);
            backPrimaryMount.SetPositionAndRotation(
                chestPos - root.forward * 0.13f + root.up * 0.05f - root.right * 0.04f,
                Quaternion.LookRotation((root.up * 0.80f + root.right * 0.56f - root.forward * 0.05f).normalized, -root.forward));
            backPrimaryMount.SetParent(chestParent, true);

            backSecondaryMount = chestParent.Find("BackSecondaryMount");
            if (backSecondaryMount == null)
                backSecondaryMount = new GameObject("BackSecondaryMount").transform;
            backSecondaryMount.SetParent(null, false);
            backSecondaryMount.SetPositionAndRotation(
                chestPos - root.forward * 0.15f + root.up * 0.02f + root.right * 0.04f,
                Quaternion.LookRotation((root.up * 0.80f - root.right * 0.56f - root.forward * 0.05f).normalized, -root.forward));
            backSecondaryMount.SetParent(chestParent, true);
        }

        private static void AssignObjectReference(Component component, string propertyName, UnityEngine.Object value)
        {
            SerializedObject serialized = new SerializedObject(component);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property != null)
            {
                property.objectReferenceValue = value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int separator = path.LastIndexOf('/');
            string parent = path.Substring(0, separator);
            string folderName = path.Substring(separator + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
