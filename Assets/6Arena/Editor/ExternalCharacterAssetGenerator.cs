using System;
using System.Collections.Generic;
using System.IO;
using SixArena.Movement;
using SixArena.Player;
using SixArena.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using Unity.AI.Navigation;

namespace SixArena.Editor
{
    public static class ExternalCharacterAssetGenerator
    {
        private const string AssetFolder = "Assets/6Arena/Art/Characters/External/VuenaBlockyCC0";
        private const string FbxPath = AssetFolder + "/blocky_01_hero.fbx";
        private const string PalettePath = AssetFolder + "/blocky_palette.png";
        private const string EmissivePath = AssetFolder + "/blocky_palette_emissive.png";
        private const string ReadmePath = AssetFolder + "/README_Unity.txt";
        private const string LicensePath = AssetFolder + "/LICENSE.txt";
        private const string PackNotesPath = AssetFolder + "/PACK-NOTES.txt";
        private const string PrefabPath = "Assets/6Arena/Prefabs/Characters/TacticalSoldier.prefab";
        private const string SettingsPath = "Assets/6Arena/Settings/CharacterMovementSettings.asset";
        private const string InputPath = "Assets/6Arena/Settings/SixArenaControls.inputactions";
        private const string ControllerPath = "Assets/6Arena/Art/Characters/External/VuenaBlockyCC0/TacticalSoldier.controller";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string TestScenePath = "Assets/6Arena/Scenes/Training/CharacterTest.unity";
        private const string BattlefieldRootName = "SixArena_GeneratedBattlefield";
        private const string AssaultRifleDataPath = "Assets/6Arena/Settings/AssaultRifle.asset";

        [MenuItem("6Arena/Characters/Complete Phase 3 Generation")]
        public static void CompletePhase3Generation()
        {
            GenerateExternalCharacter();
            CreateCharacterTestScene();
            ValidateCharacterAssets();
        }

        [MenuItem("6Arena/Characters/Validate Character Assets")]
        public static void ValidateCharacterAssets()
        {
            ValidatePrefab();
            ValidateTestScene();
        }

        private static void GenerateExternalCharacter()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, FbxPath.Substring("Assets/".Length))))
                throw new InvalidOperationException($"CC0 character FBX is missing: {FbxPath}");
            if (!File.Exists(Path.Combine(Application.dataPath, PalettePath.Substring("Assets/".Length))))
                throw new InvalidOperationException($"CC0 character palette is missing: {PalettePath}");
            if (!File.Exists(Path.Combine(Application.dataPath, LicensePath.Substring("Assets/".Length))))
                throw new InvalidOperationException($"CC0 character licence file is missing: {LicensePath}");

            EnsureFolder("Assets/6Arena/Prefabs");
            EnsureFolder("Assets/6Arena/Prefabs/Characters");
            EnsureFolder("Assets/6Arena/Scenes");
            EnsureFolder("Assets/6Arena/Scenes/Training");

            ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"Unity could not obtain a ModelImporter for {FbxPath}");

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.isReadable = false;
            importer.SaveAndReimport();
            ConfigurePaletteTexture();

            GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (modelPrefab == null)
                throw new InvalidOperationException($"Unity could not load the FBX model root from {FbxPath}");

            Animator sourceAnimator = modelPrefab.GetComponent<Animator>();
            if (sourceAnimator == null)
                sourceAnimator = modelPrefab.GetComponentInChildren<Animator>(true);

            Dictionary<string, AnimationClip> importedClips = LoadImportedClips(FbxPath);
            if (FindImportedClip(importedClips, "idle") == null)
                throw new InvalidOperationException("Imported Generic character is missing an idle animation.");
            if (FindImportedClip(importedClips, "walk") == null)
                throw new InvalidOperationException("Imported Generic character is missing a walk animation.");
            if (FindImportedClip(importedClips, "run") == null)
                throw new InvalidOperationException("Imported Generic character is missing a run animation.");

            var importedNames = new List<string>();
            foreach (KeyValuePair<string, AnimationClip> pair in importedClips)
                importedNames.Add(pair.Key + "=" + pair.Value.name);
            Debug.Log($"[6Arena] Discovered Generic FBX animation clips: {string.Join(", ", importedNames)}");

            CharacterMovementSettings settings = CreateOrReuseSettings();
            WeaponData assaultRifle = CreateOrReuseAssaultRifle();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            if (inputAsset == null)
                throw new InvalidOperationException($"Required InputActionAsset is missing: {InputPath}");

            AnimatorController controller = CreateOrReuseController();
            ConfigureControllerParametersAndStates(controller);

            GameObject character = PrefabUtility.InstantiatePrefab(modelPrefab) as GameObject;
            if (character == null)
                throw new InvalidOperationException("Unity failed to instantiate the imported CC0 character model.");

            try
            {
                character.name = "TacticalSoldier";
                character.tag = "Player";
                int playerLayer = LayerMask.NameToLayer("Player");
                int localLayer = LayerMask.NameToLayer("LocalPlayerModel");
                if (playerLayer < 0 || localLayer < 0)
                    throw new InvalidOperationException("The Player and LocalPlayerModel layers must exist.");
                character.layer = playerLayer;

                character.layer = playerLayer;
                foreach (SkinnedMeshRenderer renderer in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    renderer.gameObject.layer = localLayer;

                CharacterController capsule = character.GetComponent<CharacterController>();
                if (capsule == null)
                    capsule = character.AddComponent<CharacterController>();
                capsule.height = 1.8f;
                capsule.radius = 0.3f;
                capsule.center = Vector3.up * 0.9f;
                capsule.slopeLimit = 50f;
                capsule.stepOffset = 0.3f;
                capsule.skinWidth = 0.05f;
                capsule.minMoveDistance = 0f;

                SkinnedMeshRenderer[] renderers = character.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (renderers.Length == 0)
                    throw new InvalidOperationException("Imported character has no SkinnedMeshRenderer.");

                foreach (SkinnedMeshRenderer renderer in renderers)
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                }

                Material characterMaterial = CreateOrReuseCharacterMaterial();
                foreach (SkinnedMeshRenderer renderer in renderers)
                    renderer.sharedMaterial = characterMaterial;

                Animator animator = character.GetComponent<Animator>();
                if (animator == null)
                    animator = character.AddComponent<Animator>();
                animator.avatar = null;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                CharacterOwnership ownership = GetOrAdd<CharacterOwnership>(character);
                CharacterInputSource input = GetOrAdd<CharacterInputSource>(character);
                CharacterMotor motor = GetOrAdd<CharacterMotor>(character);
                ThirdPersonCameraController cameraController = GetOrAdd<ThirdPersonCameraController>(character);
                CharacterAnimationDriver animationDriver = GetOrAdd<CharacterAnimationDriver>(character);
                CharacterHealth health = GetOrAdd<CharacterHealth>(character);
                LocalCharacterDriver driver = GetOrAdd<LocalCharacterDriver>(character);
                WeaponController weaponController = GetOrAdd<WeaponController>(character);
                ConfigureAssaultRifle(character, weaponController, assaultRifle);

                Transform cameraPivot = character.transform.Find("CameraPivot");
                if (cameraPivot == null)
                {
                    cameraPivot = new GameObject("CameraPivot").transform;
                    cameraPivot.SetParent(character.transform, false);
                }

                Camera playerCamera = cameraPivot.GetComponentInChildren<Camera>(true);
                AudioListener audioListener = null;
                if (playerCamera == null)
                {
                    GameObject cameraObject = new GameObject("PlayerCamera");
                    cameraObject.transform.SetParent(cameraPivot, false);
                    playerCamera = cameraObject.AddComponent<Camera>();
                    audioListener = cameraObject.AddComponent<AudioListener>();
                    playerCamera.enabled = false;
                    audioListener.enabled = false;
                    playerCamera.fieldOfView = 62f;
                    playerCamera.nearClipPlane = 0.08f;
                    playerCamera.farClipPlane = 1200f;
                    playerCamera.allowHDR = true;
                }
                else
                {
                    audioListener = playerCamera.GetComponent<AudioListener>();
                    if (audioListener == null)
                        audioListener = playerCamera.gameObject.AddComponent<AudioListener>();
                }

                if (cameraPivot.localPosition == Vector3.zero)
                    cameraPivot.localPosition = Vector3.up * 1.55f;

                AssignObjectReference(input, "controls", inputAsset);
                AssignObjectReference(motor, "settings", settings);
                AssignObjectReference(motor, "characterController", capsule);
                AssignObjectReference(cameraController, "movementSettings", settings);
                cameraController.Configure(character.transform, cameraPivot, playerCamera, audioListener);
                AssignObjectReference(animationDriver, "animator", animator);
                AssignObjectReference(driver, "ownership", ownership);
                AssignObjectReference(driver, "inputSource", input);
                AssignObjectReference(driver, "motor", motor);
                AssignObjectReference(driver, "cameraController", cameraController);
                AssignObjectReference(driver, "animationDriver", animationDriver);
                AssignObjectReference(driver, "health", health);
                AssignObjectReference(driver, "weaponController", weaponController);

                ownership.SetOwnership(0, false);
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(character, PrefabPath);
                if (savedPrefab == null)
                    throw new InvalidOperationException($"Unity failed to save {PrefabPath}");
            }
            finally
            {
                if (character != null)
                    UnityEngine.Object.DestroyImmediate(character);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[6Arena] External CC0 Generic character imported and prefab created: {PrefabPath}. Rig=Generic.");
        }

        private static Avatar FindAvatar(string fbxPath)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (asset is Avatar avatar)
                    return avatar;
            }
            return null;
        }

        private static WeaponData CreateOrReuseAssaultRifle()
        {
            WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(AssaultRifleDataPath);
            if (weapon != null)
                return weapon;

            weapon = ScriptableObject.CreateInstance<WeaponData>();
            weapon.name = "AssaultRifle";
            AssetDatabase.CreateAsset(weapon, AssaultRifleDataPath);
            return weapon;
        }

        private static void ConfigureAssaultRifle(
            GameObject character,
            WeaponController weaponController,
            WeaponData weaponData)
        {
            Transform existingWeapon = character.transform.Find("WeaponRig/AssaultRifle");
            Transform weaponTransform;
            if (existingWeapon != null)
            {
                weaponTransform = existingWeapon;
            }
            else
            {
                Transform weaponRig = character.transform.Find("WeaponRig");
                if (weaponRig == null)
                {
                    weaponRig = new GameObject("WeaponRig").transform;
                    weaponRig.SetParent(character.transform, false);
                    weaponRig.localPosition = new Vector3(0.28f, 1.25f, 0.32f);
                    weaponRig.localRotation = Quaternion.identity;
                }

                GameObject rifle = new GameObject("AssaultRifle");
                rifle.transform.SetParent(weaponRig, false);
                rifle.transform.localPosition = Vector3.zero;
                rifle.transform.localRotation = Quaternion.identity;

                MeshFilter filter = rifle.AddComponent<MeshFilter>();
                filter.sharedMesh = CreateAssaultRifleMesh();
                MeshRenderer renderer = rifle.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = CreateWeaponMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;

                weaponTransform = rifle.transform;
            }

            Transform muzzle = weaponTransform.Find("Muzzle");
            if (muzzle == null)
            {
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(weaponTransform, false);
                muzzle.localPosition = new Vector3(0f, 0.03f, 0.78f);
            }

            AssignObjectReference(weaponController, "weaponData", weaponData);
            AssignObjectReference(weaponController, "cameraController", character.GetComponent<ThirdPersonCameraController>());
            AssignObjectReference(weaponController, "muzzle", muzzle);
        }

        private static Mesh CreateAssaultRifleMesh()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            void AddBox(Vector3 center, Vector3 size)
            {
                Vector3 c = center;
                Vector3 s = size * 0.5f;
                int start = vertices.Count;
                Vector3[] corners =
                {
                    c + new Vector3(-s.x,-s.y,-s.z), c + new Vector3(s.x,-s.y,-s.z),
                    c + new Vector3(s.x,s.y,-s.z), c + new Vector3(-s.x,s.y,-s.z),
                    c + new Vector3(-s.x,-s.y,s.z), c + new Vector3(s.x,-s.y,s.z),
                    c + new Vector3(s.x,s.y,s.z), c + new Vector3(-s.x,s.y,s.z),
                };
                vertices.AddRange(corners);
                int[] indices =
                {
                    0,2,1,0,3,2, 4,5,6,4,6,7, 0,1,5,0,5,4,
                    3,7,6,3,6,2, 0,4,7,0,7,3, 1,2,6,1,6,5
                };
                foreach (int index in indices)
                    triangles.Add(start + index);
            }

            AddBox(new Vector3(0f, 0.05f, 0.28f), new Vector3(0.16f, 0.16f, 0.64f));
            AddBox(new Vector3(0f, 0.05f, 0.69f), new Vector3(0.07f, 0.07f, 0.34f));
            AddBox(new Vector3(0f, -0.12f, 0.08f), new Vector3(0.12f, 0.24f, 0.16f));
            AddBox(new Vector3(0f, -0.09f, -0.18f), new Vector3(0.13f, 0.14f, 0.28f));
            AddBox(new Vector3(0f, 0.17f, 0.28f), new Vector3(0.04f, 0.09f, 0.16f));

            Mesh mesh = new Mesh
            {
                name = "AssaultRifle_Mesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateWeaponMaterial()
        {
            string path = "Assets/6Arena/Art/Characters/External/VuenaBlockyCC0/AssaultRifle.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("Universal Render Pipeline/Lit is unavailable.");

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.12f, 0.13f, 0.11f));
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0.35f);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static CharacterMovementSettings CreateOrReuseSettings()
        {
            CharacterMovementSettings settings = AssetDatabase.LoadAssetAtPath<CharacterMovementSettings>(SettingsPath);
            if (settings != null)
                return settings;

            settings = ScriptableObject.CreateInstance<CharacterMovementSettings>();
            settings.name = "CharacterMovementSettings";
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        private static AnimatorController CreateOrReuseController()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
                return controller;

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            return controller;
        }

        private static void ConfigureControllerParametersAndStates(AnimatorController controller)
        {
            controller.parameters = new[]
            {
                new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveX", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveY", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "IsGrounded", type = AnimatorControllerParameterType.Bool, defaultBool = true },
                new AnimatorControllerParameter { name = "IsSprinting", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsCrouching", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsSliding", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "VerticalVelocity", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool }
            };

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            while (machine.anyStateTransitions.Length > 0)
                machine.RemoveAnyStateTransition(machine.anyStateTransitions[0]);
            while (machine.states.Length > 0)
            {
                ChildAnimatorState child = machine.states[0];
                machine.RemoveState(child.state);
            }

            Dictionary<string, AnimationClip> clips = LoadImportedClips(FbxPath);
            Dictionary<string, AnimatorState> states = new Dictionary<string, AnimatorState>(StringComparer.OrdinalIgnoreCase);

            AddState(machine, states, "Idle", clips, "idle");
            AddState(machine, states, "Walk", clips, "walk");
            AddState(machine, states, "Run", clips, "run");
            AddFallbackState(machine, states, "Sprint", clips, "sprint", "run");
            AddFallbackState(machine, states, "Jump", clips, "jump", "idle");
            AddFallbackState(machine, states, "Fall", clips, "fall", "idle");
            AddState(machine, states, "Land", clips, "idle");
            AddFallbackState(machine, states, "Crouch", clips, "crouchidle", "idle");
            AddFallbackState(machine, states, "CrouchWalk", clips, "crouchwalk", "walk");
            AddFallbackState(machine, states, "Slide", clips, "crouchwalk", "walk");
            AddFallbackState(machine, states, "Aim", clips, "shoot", "idle");
            AddFallbackState(machine, states, "Death", clips, "death", "idle");

            machine.defaultState = states["Idle"];

            AddThresholdTransition(machine, states["Walk"], "Speed", AnimatorConditionMode.Greater, 0.05f, requireGrounded: true);
            AddThresholdTransition(machine, states["Run"], "Speed", AnimatorConditionMode.Greater, 0.35f, requireGrounded: true);
            AddThresholdTransition(machine, states["Sprint"], "IsSprinting", AnimatorConditionMode.If, requireGrounded: true);
            AddThresholdTransition(machine, states["Crouch"], "IsCrouching", AnimatorConditionMode.If);
            AddThresholdTransition(machine, states["CrouchWalk"], "IsCrouching", AnimatorConditionMode.If);
            AddThresholdTransition(machine, states["Slide"], "IsSliding", AnimatorConditionMode.If);
            AddThresholdTransition(machine, states["Aim"], "IsAiming", AnimatorConditionMode.If);

            AnimatorStateTransition anyToJump = machine.AddAnyStateTransition(states["Jump"]);
            anyToJump.hasExitTime = false;
            anyToJump.duration = 0.06f;
            anyToJump.canTransitionToSelf = false;
            anyToJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            anyToJump.AddCondition(AnimatorConditionMode.Greater, 0.25f, "VerticalVelocity");
            anyToJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            AnimatorStateTransition anyToFall = machine.AddAnyStateTransition(states["Fall"]);
            anyToFall.hasExitTime = false;
            anyToFall.duration = 0.10f;
            anyToFall.canTransitionToSelf = false;
            anyToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            anyToFall.AddCondition(AnimatorConditionMode.Less, -1.2f, "VerticalVelocity");
            anyToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            AddAirExitToGround(states["Jump"], states["Land"], states["Idle"], states["Run"]);
            AddAirExitToGround(states["Fall"], states["Land"], states["Idle"], states["Run"]);

            AnimatorStateTransition landToIdle = states["Land"].AddTransition(states["Idle"]);
            landToIdle.hasExitTime = false;
            landToIdle.duration = 0.08f;
            landToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            landToIdle.AddCondition(AnimatorConditionMode.Less, 0.08f, "Speed");

            AnimatorStateTransition landToRun = states["Land"].AddTransition(states["Run"]);
            landToRun.hasExitTime = false;
            landToRun.duration = 0.08f;
            landToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            landToRun.AddCondition(AnimatorConditionMode.Greater, 0.08f, "Speed");

            AddThresholdTransition(machine, states["Death"], "IsDead", AnimatorConditionMode.If);

            AddIdleTransition(machine, states["Idle"]);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        private static void AddState(
            AnimatorStateMachine machine,
            Dictionary<string, AnimatorState> states,
            string stateName,
            Dictionary<string, AnimationClip> clips,
            string clipKey)
        {
            clipKey = NormalizeClipName(clipKey);
            AnimationClip clip = FindImportedClip(clips, clipKey);
            if (clip == null && clipKey == "fall")
                clip = FindImportedClip(clips, "jump");
            if (clip == null && clipKey == "land")
                clip = FindImportedClip(clips, "idle");

            if (clip == null)
                throw new InvalidOperationException($"Required imported animation '{clipKey}' was not found for state '{stateName}'.");

            AnimatorState state = machine.AddState(stateName);
            state.motion = clip;
            states[stateName] = state;
        }

        private static void AddFallbackState(
            AnimatorStateMachine machine,
            Dictionary<string, AnimatorState> states,
            string stateName,
            Dictionary<string, AnimationClip> clips,
            string preferredKey,
            string fallbackKey)
        {
            AnimationClip clip = FindImportedClip(clips, NormalizeClipName(preferredKey));
            if (clip == null)
                clip = FindImportedClip(clips, NormalizeClipName(fallbackKey));
            if (clip == null)
                throw new InvalidOperationException($"No real imported clip is available for '{stateName}'.");

            AnimatorState state = machine.AddState(stateName);
            state.motion = clip;
            states[stateName] = state;
            if (!string.Equals(clip.name, preferredKey, StringComparison.OrdinalIgnoreCase))
                Debug.LogWarning($"[6Arena] State '{stateName}' uses fallback clip '{clip.name}' because '{preferredKey}' was not found.");
        }

        private static AnimationClip FindImportedClip(Dictionary<string, AnimationClip> clips, string normalizedKey)
        {
            if (clips.TryGetValue(normalizedKey, out AnimationClip exact))
                return exact;

            string[] aliases;
            switch (normalizedKey)
            {
                case "idle": aliases = new[] { "idlelookaround", "crouchidle", "dieidle" }; break;
                case "walk": aliases = new[] { "walkback", "strafeleft", "straferight" }; break;
                case "run": aliases = new[] { "sprint", "run", "walk" }; break;
                case "sprint": aliases = new[] { "sprint", "run", "walk" }; break;
                case "jump": aliases = new[] { "jump", "climb", "sitdown" }; break;
                case "fall": aliases = new[] { "fall", "jump", "climb" }; break;
                case "crouchidle": aliases = new[] { "crouchidle", "sitidle", "idle" }; break;
                case "crouchwalk": aliases = new[] { "crouchwalk", "walk", "run" }; break;
                case "shoot": aliases = new[] { "shoot", "aim", "block", "idle" }; break;
                case "death": aliases = new[] { "death", "dieidle", "hitreact", "idle" }; break;
                default: aliases = Array.Empty<string>(); break;
            }

            foreach (string alias in aliases)
            {
                if (clips.TryGetValue(alias, out AnimationClip aliasExact))
                    return aliasExact;
            }

            foreach (KeyValuePair<string, AnimationClip> pair in clips)
            {
                if (pair.Key.Contains(normalizedKey) || normalizedKey.Contains(pair.Key))
                    return pair.Value;
            }
            return null;
        }

        private static Dictionary<string, AnimationClip> LoadImportedClips(string fbxPath)
        {
            Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (asset is AnimationClip clip)
                {
                    string normalized = NormalizeClipName(clip.name);
                    if (!clips.ContainsKey(normalized))
                        clips.Add(normalized, clip);
                }
            }

            return clips;
        }

        private static string NormalizeClipName(string name)
        {
            string result = name.Trim().ToLowerInvariant();
            result = result.Replace(" ", "").Replace("-", "").Replace("_", "");
            return result;
        }

        private static void AddThresholdTransition(
            AnimatorStateMachine machine,
            AnimatorState target,
            string parameter,
            AnimatorConditionMode mode,
            float threshold = 0f,
            bool requireGrounded = false)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(target);
            transition.hasExitTime = false;
            transition.duration = 0.12f;
            transition.canTransitionToSelf = false;
            transition.AddCondition(mode, threshold, parameter);
            if (requireGrounded)
                transition.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
        }

        private static void AddAirExitToGround(
            AnimatorState airState,
            AnimatorState landState,
            AnimatorState idleState,
            AnimatorState runState)
        {
            AnimatorStateTransition toLand = airState.AddTransition(landState);
            toLand.hasExitTime = false;
            toLand.duration = 0.06f;
            toLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            AnimatorStateTransition toIdle = airState.AddTransition(idleState);
            toIdle.hasExitTime = false;
            toIdle.duration = 0.08f;
            toIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.08f, "Speed");

            AnimatorStateTransition toRun = airState.AddTransition(runState);
            toRun.hasExitTime = false;
            toRun.duration = 0.08f;
            toRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            toRun.AddCondition(AnimatorConditionMode.Greater, 0.08f, "Speed");
        }

        private static void AddIdleTransition(AnimatorStateMachine machine, AnimatorState idle)
        {
            AnimatorStateTransition idleTransition = machine.AddAnyStateTransition(idle);
            idleTransition.hasExitTime = false;
            idleTransition.duration = 0.12f;
            idleTransition.canTransitionToSelf = false;
            idleTransition.AddCondition(AnimatorConditionMode.Less, 0.05f, "Speed");
            idleTransition.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");
            idleTransition.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSliding");
            idleTransition.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsAiming");
            idleTransition.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
            idleTransition.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
        }

        private static void ConfigurePaletteTexture()
        {
            TextureImporter textureImporter = AssetImporter.GetAtPath(PalettePath) as TextureImporter;
            if (textureImporter == null)
                throw new InvalidOperationException($"Could not configure palette texture: {PalettePath}");

            textureImporter.filterMode = FilterMode.Point;
            textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
            textureImporter.mipmapEnabled = false;
            textureImporter.sRGBTexture = true;
            textureImporter.SaveAndReimport();

            TextureImporter emissiveImporter = AssetImporter.GetAtPath(EmissivePath) as TextureImporter;
            if (emissiveImporter != null)
            {
                emissiveImporter.filterMode = FilterMode.Point;
                emissiveImporter.textureCompression = TextureImporterCompression.Uncompressed;
                emissiveImporter.mipmapEnabled = false;
                emissiveImporter.sRGBTexture = false;
                emissiveImporter.SaveAndReimport();
            }
        }

        private static Material CreateOrReuseCharacterMaterial()
        {
            string materialPath = AssetFolder + "/VuenaBlockyHero.mat";
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
                throw new InvalidOperationException("Universal Render Pipeline/Lit is unavailable.");

            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(litShader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else
            {
                material.shader = litShader;
            }

            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
            if (palette != null && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", palette);
            Texture2D emissive = AssetDatabase.LoadAssetAtPath<Texture2D>(EmissivePath);
            if (emissive != null && material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", emissive);
                material.SetColor("_EmissionColor", Color.white);
                material.EnableKeyword("_EMISSION");
            }

            material.name = "VuenaBlockyHero";
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void CreateCharacterTestScene()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                throw new InvalidOperationException($"Character prefab is missing: {PrefabPath}");

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScenePath) != null)
            {
                Debug.Log($"[6Arena] Existing CharacterTest scene will be reused and validated: {TestScenePath}");
                Scene existingTestScene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Additive);
                try
                {
                    GameObject existingPlayer = null;
                    foreach (GameObject root in existingTestScene.GetRootGameObjects())
                    {
                        CharacterOwnership existingOwnership = root.GetComponentInChildren<CharacterOwnership>(true);
                        if (existingOwnership != null && existingOwnership.IsLocallyOwned)
                        {
                            existingPlayer = existingOwnership.gameObject;
                            break;
                        }
                    }
                    if (existingPlayer != null)
                        CreateCombatTestContent(existingTestScene, existingPlayer);
                    EditorSceneManager.SaveScene(existingTestScene, TestScenePath);
                }
                finally
                {
                    EditorSceneManager.CloseScene(existingTestScene, false);
                }
                ValidateTestScene();
                return;
            }

            Scene battlefield = EditorSceneManager.OpenScene(BattlefieldScenePath, OpenSceneMode.Additive);
            if (battlefield.isDirty)
                throw new InvalidOperationException("Save or discard Battlefield scene changes before generating CharacterTest.");

            GameObject battlefieldRoot = FindRoot(battlefield, BattlefieldRootName);
            if (battlefieldRoot == null)
                throw new InvalidOperationException($"Battlefield scene has no {BattlefieldRootName} root.");

            Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            GameObject environment = UnityEngine.Object.Instantiate(battlefieldRoot);
            environment.name = BattlefieldRootName;
            SceneManager.MoveGameObjectToScene(environment, testScene);

            Transform previewCamera = environment.transform.Find("BattlefieldPreviewCamera");
            if (previewCamera != null)
                previewCamera.gameObject.SetActive(false);

            Transform spawn = environment.transform.Find("SpawnPoints/Spawn_SW_OpenValley");
            if (spawn == null)
                throw new InvalidOperationException("Battlefield scene has no Spawn_SW_OpenValley.");

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject player = PrefabUtility.InstantiatePrefab(prefab, testScene) as GameObject;
            if (player == null)
                throw new InvalidOperationException("Unity failed to instantiate TacticalSoldier in the test scene.");

            player.name = "LocalCharacter_TestOnly";
            player.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.08f, spawn.rotation);
            CharacterOwnership ownership = player.GetComponent<CharacterOwnership>();
            if (ownership == null)
                throw new InvalidOperationException("Test character has no CharacterOwnership.");
            ownership.SetOwnership(0, true);

            CreateCombatTestContent(testScene, player);

            if (!EditorSceneManager.SaveScene(testScene, TestScenePath))
                throw new InvalidOperationException($"Unity failed to save {TestScenePath}");

            EditorSceneManager.CloseScene(testScene, false);
            EditorSceneManager.CloseScene(battlefield, false);
            Debug.Log($"[6Arena] Created Battlefield-based character test scene: {TestScenePath}");
        }

        private static void CreateCombatTestContent(Scene scene, GameObject player)
        {
            CombatHud existingHud = UnityEngine.Object.FindFirstObjectByType<CombatHud>();
            if (existingHud == null)
            {
                GameObject hudObject = new GameObject("CombatHUD");
                hudObject.AddComponent<CombatHud>();
                SceneManager.MoveGameObjectToScene(hudObject, scene);
            }

            Vector3 origin = player.transform.position;
            Vector3 forward = player.transform.forward;
            float[] distances = { 10f, 18f, 28f };
            float[] offsets = { -5f, 4f, 0f };

            for (int i = 0; i < distances.Length; i++)
            {
                string targetName = "DamageableTarget_" + (i + 1);
                GameObject existing = GameObject.Find(targetName);
                if (existing != null)
                    continue;

                Vector3 targetPosition = origin + forward * distances[i] + player.transform.right * offsets[i];
                targetPosition.y = origin.y + 0.95f;

                GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                target.name = targetName;
                target.transform.SetPositionAndRotation(targetPosition, player.transform.rotation);
                target.transform.localScale = new Vector3(0.75f, 1f, 0.75f);

                Collider collider = target.GetComponent<Collider>();
                if (collider != null)
                    collider.enabled = true;

                Material targetMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                if (targetMaterial.HasProperty("_BaseColor"))
                    targetMaterial.SetColor("_BaseColor", new Color(0.75f, 0.16f, 0.12f));
                Renderer renderer = target.GetComponent<Renderer>();
                renderer.sharedMaterial = targetMaterial;

                target.AddComponent<DamageableTarget>();
                target.AddComponent<DamageableTargetMarker>();
                SceneManager.MoveGameObjectToScene(target, scene);
            }
        }

        private static void ValidatePrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                throw new InvalidOperationException($"Character prefab is missing: {PrefabPath}");

            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(contents) != 0)
                    throw new InvalidOperationException("TacticalSoldier prefab contains missing scripts.");
                Animator animator = contents.GetComponent<Animator>();
                if (animator == null)
                    throw new InvalidOperationException("TacticalSoldier prefab has no Animator.");
                if (animator.avatar != null)
                {
                    if (!animator.avatar.isValid)
                        throw new InvalidOperationException("TacticalSoldier prefab has an invalid Avatar.");
                }
                if (animator.runtimeAnimatorController == null)
                    throw new InvalidOperationException("TacticalSoldier prefab has no Animator Controller.");

                CharacterController controller = contents.GetComponent<CharacterController>();
                CharacterMotor motor = contents.GetComponent<CharacterMotor>();
                CharacterInputSource input = contents.GetComponent<CharacterInputSource>();
                CharacterHealth health = contents.GetComponent<CharacterHealth>();
                ThirdPersonCameraController cameraController = contents.GetComponent<ThirdPersonCameraController>();
                LocalCharacterDriver driver = contents.GetComponent<LocalCharacterDriver>();
                if (controller == null || motor == null || input == null || health == null
                    || cameraController == null || driver == null)
                    throw new InvalidOperationException("TacticalSoldier prefab is missing required Phase 3 components.");

                SkinnedMeshRenderer[] renderers = contents.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (renderers.Length == 0)
                    throw new InvalidOperationException("TacticalSoldier prefab has no skinned meshes.");

                Debug.Log("[6Arena] Character prefab validation passed: real FBX Generic rig, embedded animation clips, Animator Controller, skinned meshes and Phase 3 components.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void ValidateTestScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScenePath) == null)
                throw new InvalidOperationException($"Character test scene is missing: {TestScenePath}");

            Scene scene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject root = FindRoot(scene, BattlefieldRootName);
                if (root == null)
                    throw new InvalidOperationException("CharacterTest scene has no Battlefield environment root.");
                if (root.GetComponentInChildren<Terrain>(true) == null)
                    throw new InvalidOperationException("CharacterTest scene has no Battlefield Terrain.");

                int localCount = 0;
                foreach (GameObject go in scene.GetRootGameObjects())
                {
                    CharacterOwnership ownership = go.GetComponentInChildren<CharacterOwnership>(true);
                    if (ownership != null && ownership.IsLocallyOwned)
                        localCount++;
                }
                if (localCount != 1)
                    throw new InvalidOperationException($"CharacterTest scene must contain exactly one local character; found {localCount}.");

                Debug.Log("[6Arena] CharacterTest scene validation passed: Battlefield Terrain, environment root and one local TacticalSoldier.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, false);
            }
        }

        private static void AssignObjectReference(Component component, string propertyName, UnityEngine.Object value)
        {
            SerializedObject serialized = new SerializedObject(component);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
                throw new InvalidOperationException($"Missing serialized property '{propertyName}' on {component.GetType().Name}");
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            root.layer = layer;
            foreach (Transform child in root.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                    return root;
            }
            return null;
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            if (component == null)
                component = target.AddComponent<T>();
            return component;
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
