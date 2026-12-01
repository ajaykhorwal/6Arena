using System;
using System.Collections.Generic;
using SixArena.Movement;
using SixArena.Player;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SixArena.Editor
{
    public static class CharacterFoundationGenerator
    {
        private const string GeneratedRoot = "Assets/6Arena/Art/Characters/Generated/TacticalSoldier";
        private const string MaterialFolder = GeneratedRoot + "/Materials";
        private const string MeshFolder = GeneratedRoot + "/Meshes";
        private const string AnimationFolder = GeneratedRoot + "/Animations";
        private const string ManifestPath = GeneratedRoot + "/CharacterGenerationManifest.asset";
        private const string PrefabPath = "Assets/6Arena/Prefabs/Characters/TacticalSoldier.prefab";
        private const string MovementSettingsPath = "Assets/6Arena/Settings/CharacterMovementSettings.asset";
        private const string InputActionsPath = "Assets/6Arena/Settings/SixArenaControls.inputactions";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string CharacterTestScenePath = "Assets/6Arena/Scenes/Training/CharacterTest.unity";
        private const string BattlefieldRootName = "SixArena_GeneratedBattlefield";

        private const string SkinMaterialPath = MaterialFolder + "/TacticalSoldier_Skin.mat";
        private const string UniformMaterialPath = MaterialFolder + "/TacticalSoldier_Uniform.mat";
        private const string GearMaterialPath = MaterialFolder + "/TacticalSoldier_Gear.mat";
        private const string DarkMaterialPath = MaterialFolder + "/TacticalSoldier_DarkGear.mat";
        private const string BodyMeshPath = MeshFolder + "/TacticalSoldier_Body.asset";
        private const string UniformMeshPath = MeshFolder + "/TacticalSoldier_Uniform.asset";
        private const string GearMeshPath = MeshFolder + "/TacticalSoldier_Gear.asset";
        private const string DarkMeshPath = MeshFolder + "/TacticalSoldier_DarkGear.asset";
        private const string AvatarPath = MeshFolder + "/TacticalSoldier_HumanoidAvatar.asset";
        private const string ControllerPath = AnimationFolder + "/TacticalSoldier.controller";

        private static readonly string[] RequiredAnimationNames =
        {
            "Idle", "Walk", "Run", "Sprint", "JumpStart", "JumpAirborne", "Land",
            "Crouch", "CrouchWalk", "Slide", "Aim", "WeaponReady", "Damage", "Death"
        };
        private static readonly string[] HumanoidBoneOrder =
        {
            "Hips", "Spine", "Chest", "Neck", "Head",
            "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
            "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes",
            "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes"
        };

        public static void GenerateCharacterFoundation()
        {
            if (AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath) == null)
                throw new InvalidOperationException($"Required Input System asset is missing: {InputActionsPath}");

            EnsureOutputFolders();
            VerifyGeneratedFolderOwnership();

            GameObject character = null;
            try
            {
                Material skin = CreateOrUpdateMaterial(SkinMaterialPath, new Color(0.55f, 0.34f, 0.22f), 0.02f, 0.22f);
                Material uniform = CreateOrUpdateMaterial(UniformMaterialPath, new Color(0.19f, 0.24f, 0.17f), 0.04f, 0.24f);
                Material gear = CreateOrUpdateMaterial(GearMaterialPath, new Color(0.34f, 0.32f, 0.23f), 0.08f, 0.27f);
                Material darkGear = CreateOrUpdateMaterial(DarkMaterialPath, new Color(0.075f, 0.085f, 0.07f), 0.04f, 0.2f);
                CharacterMovementSettings movementSettings = CreateMovementSettings();

                character = new GameObject("TacticalSoldier");
                character.tag = "Player";
                int playerLayer = LayerMask.NameToLayer("Player");
                int localModelLayer = LayerMask.NameToLayer("LocalPlayerModel");
                if (playerLayer < 0 || localModelLayer < 0)
                    throw new InvalidOperationException("The Player and LocalPlayerModel layers must exist before generating the character.");
                character.layer = playerLayer;

                Transform visualRoot = new GameObject("VisualRig").transform;
                visualRoot.SetParent(character.transform, false);
                SetLayerRecursively(visualRoot.gameObject, localModelLayer);

                Dictionary<string, Transform> bones = CreateHumanoidSkeleton(visualRoot);
                Mesh bodyMesh = PersistMesh(BodyMeshPath, BuildBodyMesh(bones));
                Mesh uniformMesh = PersistMesh(UniformMeshPath, BuildUniformMesh(bones));
                Mesh gearMesh = PersistMesh(GearMeshPath, BuildGearMesh(bones));
                Mesh darkMesh = PersistMesh(DarkMeshPath, BuildDarkGearMesh(bones));

                SkinnedMeshRenderer bodyRenderer = AddSkinnedRenderer(visualRoot, "Body", bodyMesh, skin, bones);
                SkinnedMeshRenderer uniformRenderer = AddSkinnedRenderer(visualRoot, "Uniform", uniformMesh, uniform, bones);
                SkinnedMeshRenderer gearRenderer = AddSkinnedRenderer(visualRoot, "Equipment", gearMesh, gear, bones);
                SkinnedMeshRenderer darkRenderer = AddSkinnedRenderer(visualRoot, "BootsAndGloves", darkMesh, darkGear, bones);
                if (bodyRenderer.sharedMesh == null || uniformRenderer.sharedMesh == null
                    || gearRenderer.sharedMesh == null || darkRenderer.sharedMesh == null)
                    throw new InvalidOperationException("One or more generated character meshes were not assigned.");
                SetLayerRecursively(visualRoot.gameObject, localModelLayer);

                Avatar avatar = CreateHumanoidAvatar(visualRoot, bones);
                AnimatorController controller = CreateAnimatorController();
                CharacterMovementSettings settings = movementSettings;
                ConfigureCharacterComponents(character, visualRoot, avatar, controller, settings);

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(character, PrefabPath);
                if (savedPrefab == null)
                    throw new InvalidOperationException($"Unity failed to save the generated prefab: {PrefabPath}");
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log($"[6Arena] Generated original procedural tactical character, Humanoid Avatar, {RequiredAnimationNames.Length} animation clips, movement settings, and prefab at {PrefabPath}.");
                ValidateGeneratedPrefab();
            }
            finally
            {
                if (character != null && !EditorUtility.IsPersistent(character))
                    UnityEngine.Object.DestroyImmediate(character);
            }
        }

        public static void CompletePhase3Generation()
        {
            ExternalCharacterAssetGenerator.CompletePhase3Generation();
        }

        public static void CreateBattlefieldCharacterTestScene()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                throw new InvalidOperationException($"Generate the character prefab first: {PrefabPath}");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CharacterTestScenePath) != null)
            {
                Debug.LogWarning($"[6Arena] Test scene already exists and was not overwritten: {CharacterTestScenePath}");
                return;
            }

            Scene previousActiveScene = SceneManager.GetActiveScene();
            Scene battlefield = SceneManager.GetSceneByPath(BattlefieldScenePath);
            bool openedBattlefield = false;
            Scene testScene = default;

            try
            {
                if (!battlefield.IsValid() || !battlefield.isLoaded)
                {
                    battlefield = EditorSceneManager.OpenScene(BattlefieldScenePath, OpenSceneMode.Additive);
                    openedBattlefield = true;
                }

                if (battlefield.isDirty)
                    throw new InvalidOperationException("Save or discard Battlefield scene changes before creating a separate character test scene.");

                GameObject battlefieldRoot = FindRoot(battlefield, BattlefieldRootName);
                if (battlefieldRoot == null)
                    throw new InvalidOperationException($"Battlefield scene does not contain the generated root '{BattlefieldRootName}'.");

                testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(testScene);
                GameObject copiedBattlefield = UnityEngine.Object.Instantiate(battlefieldRoot);
                copiedBattlefield.name = BattlefieldRootName;
                SceneManager.MoveGameObjectToScene(copiedBattlefield, testScene);

                Transform previewCamera = copiedBattlefield.transform.Find("BattlefieldPreviewCamera");
                if (previewCamera != null)
                    previewCamera.gameObject.SetActive(false);

                Transform spawn = copiedBattlefield.transform.Find("SpawnPoints/Spawn_SW_OpenValley");
                if (spawn == null)
                    throw new InvalidOperationException("The Battlefield test copy has no Spawn_SW_OpenValley spawn point.");

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                GameObject player = PrefabUtility.InstantiatePrefab(prefab, testScene) as GameObject;
                if (player == null)
                    throw new InvalidOperationException("Unity failed to instantiate the generated character prefab in the test scene.");

                player.name = "LocalCharacter_TestOnly";
                player.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.08f, spawn.rotation);
                CharacterOwnership ownership = player.GetComponent<CharacterOwnership>();
                if (ownership == null)
                    throw new InvalidOperationException("Generated character prefab is missing CharacterOwnership.");
                ownership.SetOwnership(0, true);

                if (!AssetDatabase.IsValidFolder("Assets/6Arena/Scenes/Training"))
                    AssetDatabase.CreateFolder("Assets/6Arena/Scenes", "Training");
                if (!EditorSceneManager.SaveScene(testScene, CharacterTestScenePath))
                    throw new InvalidOperationException($"Unity failed to save the character test scene: {CharacterTestScenePath}");

                Debug.Log($"[6Arena] Created a separate Battlefield-derived character test scene with a locally-owned character at {CharacterTestScenePath}. The original Battlefield scene and Build Settings were not changed.");
            }
            finally
            {
                if (testScene.IsValid() && testScene.isLoaded)
                    EditorSceneManager.CloseScene(testScene, true);
                if (openedBattlefield && battlefield.IsValid() && battlefield.isLoaded)
                    EditorSceneManager.CloseScene(battlefield, true);
                if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                    SceneManager.SetActiveScene(previousActiveScene);
            }
        }

        public static void ValidateCharacterAssets()
        {
            ValidateGeneratedPrefab();

            Scene testScene = SceneManager.GetSceneByPath(CharacterTestScenePath);
            bool openedTestScene = false;
            try
            {
                if (!testScene.IsValid() || !testScene.isLoaded)
                {
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CharacterTestScenePath) == null)
                        throw new InvalidOperationException($"Character test scene is missing: {CharacterTestScenePath}");
                    testScene = EditorSceneManager.OpenScene(CharacterTestScenePath, OpenSceneMode.Additive);
                    openedTestScene = true;
                }

                GameObject generatedRoot = FindRoot(testScene, BattlefieldRootName);
                if (generatedRoot == null)
                    throw new InvalidOperationException("Character test scene is missing its copied Battlefield root.");
                if (generatedRoot.GetComponentInChildren<Terrain>(true) == null)
                    throw new InvalidOperationException("Character test scene has no Terrain.");
                NavMeshSurface navMeshSurface = generatedRoot.GetComponentInChildren<NavMeshSurface>(true);
                if (navMeshSurface == null || navMeshSurface.navMeshData == null)
                    throw new InvalidOperationException("Character test scene has no Navigation surface.");

                string[] expectedSpawns =
                {
                    "Spawn_NW_MountainRidge", "Spawn_NE_ForestEdge", "Spawn_SE_Ridge",
                    "Spawn_SW_OpenValley", "Spawn_Central_Plateau", "Spawn_East_CanyonPass"
                };
                Transform spawnRoot = generatedRoot.transform.Find("SpawnPoints");
                if (spawnRoot == null || spawnRoot.childCount < expectedSpawns.Length)
                    throw new InvalidOperationException("Character test scene does not contain all six Battlefield spawns.");
                foreach (string spawnName in expectedSpawns)
                {
                    if (spawnRoot.Find(spawnName) == null)
                        throw new InvalidOperationException($"Character test scene is missing spawn '{spawnName}'.");
                }

                int localCharacterCount = 0;
                GameObject localCharacter = null;
                foreach (GameObject root in testScene.GetRootGameObjects())
                {
                    CharacterOwnership ownership = root.GetComponentInChildren<CharacterOwnership>(true);
                    if (ownership != null && ownership.IsLocallyOwned)
                    {
                        localCharacterCount++;
                        localCharacter = ownership.gameObject;
                    }
                }
                if (localCharacterCount != 1)
                    throw new InvalidOperationException($"Expected one locally-owned test character; found {localCharacterCount}.");

                CharacterController characterController = localCharacter.GetComponent<CharacterController>();
                if (characterController == null)
                    throw new InvalidOperationException("Test character has no CharacterController.");
                if (!NavMesh.SamplePosition(localCharacter.transform.position, out NavMeshHit navHit, 0.5f, NavMesh.AllAreas)
                    || Vector3.Distance(navHit.position, localCharacter.transform.position) > 0.5f)
                    throw new InvalidOperationException("Test character spawn is not reachable on the copied Battlefield NavMesh.");

                Physics.SyncTransforms();
                Collider[] overlapBuffer = new Collider[32];
                Vector3 capsuleBottom = localCharacter.transform.position + Vector3.up * characterController.radius;
                Vector3 capsuleTop = localCharacter.transform.position
                    + Vector3.up * (characterController.height - characterController.radius);
                int overlapCount = Physics.OverlapCapsuleNonAlloc(
                    capsuleBottom,
                    capsuleTop,
                    characterController.radius - characterController.skinWidth,
                    overlapBuffer,
                    ~0,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < overlapCount; i++)
                {
                    Collider overlap = overlapBuffer[i];
                    if (overlap == null || overlap.transform.IsChildOf(localCharacter.transform)
                        || overlap.gameObject.scene != testScene)
                        continue;
                    if (overlap is TerrainCollider)
                        continue;
                    throw new InvalidOperationException($"Test character capsule overlaps obstacle '{overlap.name}' at its spawn.");
                }

                Debug.Log("[6Arena] Character asset validation passed: Humanoid Avatar, authored animation curves, meshes, Input System actions, movement/health components, Battlefield Terrain, NavMesh reachability, six spawn points, and a clear local character capsule.");
            }
            finally
            {
                if (openedTestScene && testScene.IsValid() && testScene.isLoaded)
                    EditorSceneManager.CloseScene(testScene, true);
            }
        }

        private static void ValidateGeneratedPrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                throw new InvalidOperationException($"Character prefab is missing: {PrefabPath}");

            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                int missingScripts = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(contents);
                if (missingScripts != 0)
                    throw new InvalidOperationException($"Character prefab contains {missingScripts} missing script component(s).");

                CharacterController characterController = contents.GetComponent<CharacterController>();
                CharacterMotor motor = contents.GetComponent<CharacterMotor>();
                CharacterInputSource input = contents.GetComponent<CharacterInputSource>();
                LocalCharacterDriver driver = contents.GetComponent<LocalCharacterDriver>();
                CharacterHealth health = contents.GetComponent<CharacterHealth>();
                CharacterOwnership ownership = contents.GetComponent<CharacterOwnership>();
                Animator animator = contents.GetComponent<Animator>();
                if (characterController == null || motor == null || input == null || driver == null
                    || health == null || ownership == null || animator == null)
                    throw new InvalidOperationException("Character prefab is missing one or more required runtime components.");

                if (ownership.IsLocallyOwned)
                    throw new InvalidOperationException("Reusable character prefab must not assume local ownership.");
                if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                    throw new InvalidOperationException("Generated Animator does not have a valid Humanoid Avatar.");
                if (animator.runtimeAnimatorController == null)
                    throw new InvalidOperationException("Generated Animator Controller is not assigned.");

                SkinnedMeshRenderer[] renderers = contents.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (renderers.Length < 4)
                    throw new InvalidOperationException($"Expected multiple authored skinned character meshes; found {renderers.Length}.");
                foreach (SkinnedMeshRenderer renderer in renderers)
                {
                    if (renderer.sharedMesh == null || renderer.sharedMaterial == null || renderer.bones.Length == 0)
                        throw new InvalidOperationException($"Skinned renderer '{renderer.name}' has a missing mesh, material, or skeleton.");
                    if (renderer.rootBone == null)
                        throw new InvalidOperationException($"Skinned renderer '{renderer.name}' has no Hips root bone.");
                    foreach (Transform bone in renderer.bones)
                    {
                        if (bone == null)
                            throw new InvalidOperationException($"Skinned renderer '{renderer.name}' contains a null bone reference.");
                    }
                    if (renderer.sharedMesh.bindposes == null || renderer.sharedMesh.bindposes.Length != renderer.bones.Length)
                        throw new InvalidOperationException($"Skinned mesh '{renderer.name}' has invalid bind poses.");
                }

                HashSet<string> clipsFound = new HashSet<string>(StringComparer.Ordinal);
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (clip != null)
                    {
                        clipsFound.Add(clip.name);
                        if (AnimationUtility.GetCurveBindings(clip).Length == 0)
                            throw new InvalidOperationException($"Animation clip '{clip.name}' has no authored transform curves.");
                    }
                }
                foreach (string clipName in RequiredAnimationNames)
                {
                    if (!clipsFound.Contains(clipName))
                        throw new InvalidOperationException($"Animator Controller is missing required animation clip '{clipName}'.");
                }

                SerializedObject inputObject = new SerializedObject(input);
                InputActionAsset inputAsset = inputObject.FindProperty("controls")?.objectReferenceValue as InputActionAsset;
                if (inputAsset == null)
                    throw new InvalidOperationException("CharacterInputSource has no InputActionAsset assigned.");
                InputActionMap gameplay = inputAsset.FindActionMap("Gameplay", false);
                string[] requiredActions = { "Move", "Look", "Walk", "Sprint", "Jump", "Crouch", "Slide", "Aim", "Pause", "Fire" };
                if (gameplay == null)
                    throw new InvalidOperationException("Character InputActionAsset has no Gameplay map.");
                foreach (string actionName in requiredActions)
                {
                    if (gameplay.FindAction(actionName, false) == null)
                        throw new InvalidOperationException($"Character InputActionAsset is missing '{actionName}'.");
                }
                SerializedObject motorObject = new SerializedObject(motor);
                if (motorObject.FindProperty("settings")?.objectReferenceValue == null)
                    throw new InvalidOperationException("CharacterMotor has no movement settings asset assigned.");

                Debug.Log($"[6Arena] Character prefab validation passed: Humanoid Avatar, {clipsFound.Count} animation clips, {renderers.Length} skinned mesh renderers, Input System reference, movement settings, health, CharacterController, and no missing scripts.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void ConfigureCharacterComponents(
            GameObject character,
            Transform visualRoot,
            Avatar avatar,
            AnimatorController controller,
            CharacterMovementSettings movementSettings)
        {
            CharacterController capsule = character.AddComponent<CharacterController>();
            capsule.height = 1.8f;
            capsule.radius = 0.3f;
            capsule.center = Vector3.up * 0.9f;
            capsule.slopeLimit = 50f;
            capsule.stepOffset = 0.3f;
            capsule.skinWidth = 0.05f;
            capsule.minMoveDistance = 0f;

            CharacterOwnership ownership = character.AddComponent<CharacterOwnership>();
            CharacterInputSource input = character.AddComponent<CharacterInputSource>();
            CharacterMotor motor = character.AddComponent<CharacterMotor>();
            ThirdPersonCameraController cameraController = character.AddComponent<ThirdPersonCameraController>();
            Animator animator = character.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            CharacterAnimationDriver animationDriver = character.AddComponent<CharacterAnimationDriver>();
            CharacterHealth health = character.AddComponent<CharacterHealth>();
            LocalCharacterDriver driver = character.AddComponent<LocalCharacterDriver>();

            Transform cameraPivot = new GameObject("CameraPivot").transform;
            cameraPivot.SetParent(character.transform, false);
            GameObject cameraObject = new GameObject("PlayerCamera");
            cameraObject.transform.SetParent(cameraPivot, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 62f;
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 1200f;
            camera.allowHDR = true;
            AudioListener audioListener = cameraObject.AddComponent<AudioListener>();
            audioListener.enabled = false;

            Camera followerCamera = camera;
            cameraController.Configure(character.transform, cameraPivot, followerCamera, audioListener);

            AssignObjectReference(input, "controls", AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            AssignObjectReference(motor, "settings", movementSettings);
            AssignObjectReference(motor, "characterController", capsule);
            AssignObjectReference(animationDriver, "animator", animator);
            AssignObjectReference(driver, "ownership", ownership);
            AssignObjectReference(driver, "inputSource", input);
            AssignObjectReference(driver, "motor", motor);
            AssignObjectReference(driver, "cameraController", cameraController);
            AssignObjectReference(driver, "animationDriver", animationDriver);
            AssignObjectReference(driver, "health", health);

            if (visualRoot == null)
                throw new InvalidOperationException("Character visual rig was not created.");
        }

        private static Dictionary<string, Transform> CreateHumanoidSkeleton(Transform root)
        {
            Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            Transform hips = CreateBone(root, "Hips", new Vector3(0f, 0.93f, 0f), bones);
            Transform spine = CreateBone(hips, "Spine", new Vector3(0f, 0.19f, 0f), bones);
            Transform chest = CreateBone(spine, "Chest", new Vector3(0f, 0.24f, 0f), bones);
            Transform neck = CreateBone(chest, "Neck", new Vector3(0f, 0.19f, 0f), bones);
            CreateBone(neck, "Head", new Vector3(0f, 0.15f, 0f), bones);

            CreateArm(chest, true, bones);
            CreateArm(chest, false, bones);
            CreateLeg(hips, true, bones);
            CreateLeg(hips, false, bones);
            return bones;
        }

        private static void CreateArm(Transform chest, bool left, Dictionary<string, Transform> bones)
        {
            string side = left ? "Left" : "Right";
            float sign = left ? -1f : 1f;
            Transform shoulder = CreateBone(chest, side + "Shoulder", new Vector3(sign * 0.17f, 0.1f, 0f), bones);
            Transform upperArm = CreateBone(shoulder, side + "UpperArm", new Vector3(sign * 0.08f, -0.02f, 0f), bones);
            Transform lowerArm = CreateBone(upperArm, side + "LowerArm", new Vector3(sign * 0.03f, -0.25f, 0.015f), bones);
            CreateBone(lowerArm, side + "Hand", new Vector3(sign * 0.015f, -0.22f, 0.015f), bones);
        }

        private static void CreateLeg(Transform hips, bool left, Dictionary<string, Transform> bones)
        {
            string side = left ? "Left" : "Right";
            float sign = left ? -1f : 1f;
            Transform upperLeg = CreateBone(hips, side + "UpperLeg", new Vector3(sign * 0.105f, -0.09f, 0f), bones);
            Transform lowerLeg = CreateBone(upperLeg, side + "LowerLeg", new Vector3(0f, -0.39f, 0.005f), bones);
            Transform foot = CreateBone(lowerLeg, side + "Foot", new Vector3(0f, -0.37f, 0.025f), bones);
            CreateBone(foot, side + "Toes", new Vector3(0f, 0f, 0.11f), bones);
        }

        private static Transform CreateBone(Transform parent, string name, Vector3 localPosition, Dictionary<string, Transform> bones)
        {
            Transform bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = localPosition;
            bones.Add(name, bone);
            return bone;
        }

        private static Mesh BuildBodyMesh(Dictionary<string, Transform> bones)
        {
            MeshBuilder builder = new MeshBuilder();
            int hips = BoneIndex(bones, "Hips");
            int spine = BoneIndex(bones, "Spine");
            int chest = BoneIndex(bones, "Chest");
            int head = BoneIndex(bones, "Head");
            int neck = BoneIndex(bones, "Neck");

            builder.AddSegment(new Vector3(0f, 1.0f, 0f), new Vector3(0f, 1.24f, 0f), 0.19f, 0.25f, spine, 12);
            builder.AddSegment(new Vector3(0f, 1.21f, 0f), new Vector3(0f, 1.53f, 0f), 0.25f, 0.29f, chest, 12);
            builder.AddSegment(new Vector3(0f, 1.52f, 0f), new Vector3(0f, 1.62f, 0f), 0.075f, 0.08f, neck, 10);
            builder.AddEllipsoid(new Vector3(0f, 1.72f, 0f), new Vector3(0.125f, 0.15f, 0.115f), head, 14, 10);

            AddFace(builder, head);
            AddLegMeshes(builder, bones, hips, false);
            AddLegMeshes(builder, bones, hips, true);
            AddArmMeshes(builder, bones, false);
            AddArmMeshes(builder, bones, true);
            return builder.Build("TacticalSoldier_Body");
        }

        private static void AddFace(MeshBuilder builder, int headBone)
        {
            builder.AddEllipsoid(new Vector3(-0.043f, 1.744f, 0.103f), new Vector3(0.016f, 0.011f, 0.008f), headBone, 8, 6);
            builder.AddEllipsoid(new Vector3(0.043f, 1.744f, 0.103f), new Vector3(0.016f, 0.011f, 0.008f), headBone, 8, 6);
            builder.AddEllipsoid(new Vector3(0f, 1.704f, 0.115f), new Vector3(0.017f, 0.035f, 0.018f), headBone, 8, 6);
            builder.AddSegment(new Vector3(-0.026f, 1.675f, 0.109f), new Vector3(0.026f, 1.675f, 0.109f), 0.006f, 0.006f, headBone, 6);
        }

        private static void AddLegMeshes(MeshBuilder builder, Dictionary<string, Transform> bones, int hipsBone, bool left)
        {
            string side = left ? "Left" : "Right";
            int upper = BoneIndex(bones, side + "UpperLeg");
            int lower = BoneIndex(bones, side + "LowerLeg");
            int foot = BoneIndex(bones, side + "Foot");
            float x = left ? -0.105f : 0.105f;

            builder.AddSegment(new Vector3(x, 0.84f, 0f), new Vector3(x, 0.49f, 0.005f), 0.105f, 0.085f, upper, 10);
            builder.AddSegment(new Vector3(x, 0.49f, 0.005f), new Vector3(x, 0.12f, 0.02f), 0.082f, 0.06f, lower, 10);
            builder.AddEllipsoid(new Vector3(x, 0.095f, 0.075f), new Vector3(0.07f, 0.055f, 0.13f), foot, 10, 7);
        }

        private static void AddArmMeshes(MeshBuilder builder, Dictionary<string, Transform> bones, bool left)
        {
            string side = left ? "Left" : "Right";
            float sign = left ? -1f : 1f;
            int upper = BoneIndex(bones, side + "UpperArm");
            int lower = BoneIndex(bones, side + "LowerArm");
            int hand = BoneIndex(bones, side + "Hand");

            Vector3 shoulder = new Vector3(sign * 0.22f, 1.48f, 0f);
            Vector3 elbow = new Vector3(sign * 0.28f, 1.19f, 0.015f);
            Vector3 wrist = new Vector3(sign * 0.29f, 0.97f, 0.035f);
            builder.AddSegment(shoulder, elbow, 0.075f, 0.065f, upper, 9);
            builder.AddSegment(elbow, wrist, 0.06f, 0.048f, lower, 9);
            builder.AddEllipsoid(new Vector3(sign * 0.29f, 0.92f, 0.045f), new Vector3(0.05f, 0.065f, 0.04f), hand, 9, 6);
        }

        private static Mesh BuildUniformMesh(Dictionary<string, Transform> bones)
        {
            MeshBuilder builder = new MeshBuilder();
            int hips = BoneIndex(bones, "Hips");
            int chest = BoneIndex(bones, "Chest");
            int upperLegL = BoneIndex(bones, "LeftUpperLeg");
            int upperLegR = BoneIndex(bones, "RightUpperLeg");
            int upperArmL = BoneIndex(bones, "LeftUpperArm");
            int upperArmR = BoneIndex(bones, "RightUpperArm");

            builder.AddSegment(new Vector3(0f, 1.0f, -0.01f), new Vector3(0f, 1.26f, -0.01f), 0.2f, 0.26f, hips, 10);
            builder.AddSegment(new Vector3(0f, 1.22f, -0.01f), new Vector3(0f, 1.53f, -0.01f), 0.27f, 0.3f, chest, 10);
            builder.AddSegment(new Vector3(-0.22f, 1.47f, 0f), new Vector3(-0.28f, 1.2f, 0.01f), 0.082f, 0.07f, upperArmL, 9);
            builder.AddSegment(new Vector3(0.22f, 1.47f, 0f), new Vector3(0.28f, 1.2f, 0.01f), 0.082f, 0.07f, upperArmR, 9);
            builder.AddSegment(new Vector3(-0.105f, 0.82f, -0.01f), new Vector3(-0.105f, 0.5f, -0.01f), 0.112f, 0.09f, upperLegL, 9);
            builder.AddSegment(new Vector3(0.105f, 0.82f, -0.01f), new Vector3(0.105f, 0.5f, -0.01f), 0.112f, 0.09f, upperLegR, 9);
            return builder.Build("TacticalSoldier_Uniform");
        }

        private static Mesh BuildGearMesh(Dictionary<string, Transform> bones)
        {
            MeshBuilder builder = new MeshBuilder();
            int chest = BoneIndex(bones, "Chest");
            int spine = BoneIndex(bones, "Spine");
            int head = BoneIndex(bones, "Head");
            int leftUpperArm = BoneIndex(bones, "LeftUpperArm");
            int rightUpperArm = BoneIndex(bones, "RightUpperArm");
            int leftUpperLeg = BoneIndex(bones, "LeftUpperLeg");
            int rightUpperLeg = BoneIndex(bones, "RightUpperLeg");

            builder.AddEllipsoid(new Vector3(0f, 1.37f, 0.125f), new Vector3(0.245f, 0.235f, 0.105f), chest, 12, 9);
            builder.AddSegment(new Vector3(-0.16f, 1.51f, 0.12f), new Vector3(-0.085f, 1.25f, 0.14f), 0.035f, 0.035f, chest, 8);
            builder.AddSegment(new Vector3(0.16f, 1.51f, 0.12f), new Vector3(0.085f, 1.25f, 0.14f), 0.035f, 0.035f, chest, 8);
            builder.AddEllipsoid(new Vector3(-0.14f, 1.35f, 0.215f), new Vector3(0.075f, 0.06f, 0.045f), chest, 9, 6);
            builder.AddEllipsoid(new Vector3(0.14f, 1.35f, 0.215f), new Vector3(0.075f, 0.06f, 0.045f), chest, 9, 6);
            builder.AddEllipsoid(new Vector3(0f, 1.56f, -0.12f), new Vector3(0.18f, 0.23f, 0.1f), spine, 10, 7);
            builder.AddEllipsoid(new Vector3(0f, 1.83f, 0f), new Vector3(0.15f, 0.075f, 0.14f), head, 12, 8);
            builder.AddEllipsoid(new Vector3(-0.22f, 1.45f, 0f), new Vector3(0.09f, 0.07f, 0.085f), leftUpperArm, 9, 6);
            builder.AddEllipsoid(new Vector3(0.22f, 1.45f, 0f), new Vector3(0.09f, 0.07f, 0.085f), rightUpperArm, 9, 6);
            builder.AddEllipsoid(new Vector3(-0.105f, 0.51f, 0.055f), new Vector3(0.09f, 0.075f, 0.075f), leftUpperLeg, 9, 6);
            builder.AddEllipsoid(new Vector3(0.105f, 0.51f, 0.055f), new Vector3(0.09f, 0.075f, 0.075f), rightUpperLeg, 9, 6);
            return builder.Build("TacticalSoldier_Gear");
        }

        private static Mesh BuildDarkGearMesh(Dictionary<string, Transform> bones)
        {
            MeshBuilder builder = new MeshBuilder();
            int hips = BoneIndex(bones, "Hips");
            int leftFoot = BoneIndex(bones, "LeftFoot");
            int rightFoot = BoneIndex(bones, "RightFoot");
            int leftHand = BoneIndex(bones, "LeftHand");
            int rightHand = BoneIndex(bones, "RightHand");

            builder.AddEllipsoid(new Vector3(-0.105f, 0.085f, 0.08f), new Vector3(0.08f, 0.07f, 0.145f), leftFoot, 10, 7);
            builder.AddEllipsoid(new Vector3(0.105f, 0.085f, 0.08f), new Vector3(0.08f, 0.07f, 0.145f), rightFoot, 10, 7);
            builder.AddEllipsoid(new Vector3(-0.29f, 0.92f, 0.055f), new Vector3(0.054f, 0.067f, 0.045f), leftHand, 9, 6);
            builder.AddEllipsoid(new Vector3(0.29f, 0.92f, 0.055f), new Vector3(0.054f, 0.067f, 0.045f), rightHand, 9, 6);
            builder.AddSegment(new Vector3(-0.22f, 0.91f, 0.01f), new Vector3(0.22f, 0.91f, 0.01f), 0.04f, 0.04f, hips, 10);
            return builder.Build("TacticalSoldier_DarkGear");
        }

        private static Avatar CreateHumanoidAvatar(Transform modelRoot, Dictionary<string, Transform> bones)
        {
            string[] requiredBoneNames =
            {
                "Hips", "Spine", "Chest", "Neck", "Head",
                "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
                "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
                "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes",
                "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes"
            };

            foreach (string boneName in requiredBoneNames)
            {
                if (!bones.TryGetValue(boneName, out Transform bone) || bone == null)
                    throw new InvalidOperationException($"Required Humanoid transform '{boneName}' is missing from the generated skeleton.");
                if (bone.name != boneName)
                    throw new InvalidOperationException($"Required Humanoid transform '{boneName}' has the wrong bone name.");
                if (!bone.IsChildOf(modelRoot))
                    throw new InvalidOperationException($"Required Humanoid transform '{boneName}' is not connected below '{modelRoot.name}'.");
            }

            Transform hips = bones["Hips"];
            if (hips.parent != modelRoot)
                throw new InvalidOperationException("Hips must be a direct child of the character visual root.");
            ValidateLegHierarchy(bones, "Left");
            ValidateLegHierarchy(bones, "Right");
            ValidateArmHierarchy(bones, "Left");
            ValidateArmHierarchy(bones, "Right");

            string[] humanNames =
            {
                "Hips", "Spine", "Chest", "Neck", "Head",
                "Left Shoulder", "Left Upper Arm", "Left Lower Arm", "Left Hand",
                "Right Shoulder", "Right Upper Arm", "Right Lower Arm", "Right Hand",
                "Left Upper Leg", "Left Lower Leg", "Left Foot", "Left Toes",
                "Right Upper Leg", "Right Lower Leg", "Right Foot", "Right Toes"
            };

            HumanBone[] human = new HumanBone[humanNames.Length];
            for (int i = 0; i < humanNames.Length; i++)
            {
                human[i] = new HumanBone
                {
                    humanName = humanNames[i],
                    boneName = HumanoidBoneOrder[i],
                    limit = new HumanLimit { useDefaultValues = true }
                };
            }

            List<SkeletonBone> skeleton = new List<SkeletonBone>();
            CollectSkeletonBones(modelRoot, modelRoot, skeleton);

            foreach (HumanBone humanBone in human)
            {
                if (humanBone.boneName == null
                    || !SkeletonContainsBone(skeleton, humanBone.boneName))
                    throw new InvalidOperationException($"Required HumanBone '{humanBone.humanName}' has no matching SkeletonBone '{humanBone.boneName}'.");
            }

            HumanDescription description = new HumanDescription
            {
                human = human,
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

            Avatar generated = AvatarBuilder.BuildHumanAvatar(modelRoot.gameObject, description);
            if (generated == null || !generated.isValid || !generated.isHuman)
            {
                if (generated != null && !EditorUtility.IsPersistent(generated))
                    UnityEngine.Object.DestroyImmediate(generated);
                throw new InvalidOperationException(
                    $"Unity could not build a valid Humanoid Avatar from '{modelRoot.name}'. " +
                    $"Generated=null:{generated == null}, Valid:{generated?.isValid}, Human:{generated?.isHuman}");
            }

            generated.name = "TacticalSoldier_HumanoidAvatar";
            return PersistAsset(AvatarPath, generated);
        }

        private static void ValidateLegHierarchy(Dictionary<string, Transform> bones, string side)
        {
            Transform upper = bones[side + "UpperLeg"];
            Transform lower = bones[side + "LowerLeg"];
            Transform foot = bones[side + "Foot"];
            Transform toes = bones[side + "Toes"];

            if (upper.parent != bones["Hips"])
                throw new InvalidOperationException($"{side}UpperLeg must be parented directly to Hips.");
            if (lower.parent != upper)
                throw new InvalidOperationException($"{side}LowerLeg must be parented directly to {side}UpperLeg.");
            if (foot.parent != lower)
                throw new InvalidOperationException($"{side}Foot must be parented directly to {side}LowerLeg.");
            if (toes.parent != foot)
                throw new InvalidOperationException($"{side}Toes must be parented directly to {side}Foot.");
            if (lower.position.y >= upper.position.y)
                throw new InvalidOperationException($"{side}LowerLeg is not below {side}UpperLeg.");
            if (foot.position.y >= lower.position.y)
                throw new InvalidOperationException($"{side}Foot is not below {side}LowerLeg.");
        }

        private static void ValidateArmHierarchy(Dictionary<string, Transform> bones, string side)
        {
            Transform shoulder = bones[side + "Shoulder"];
            Transform upper = bones[side + "UpperArm"];
            Transform lower = bones[side + "LowerArm"];
            Transform hand = bones[side + "Hand"];

            if (shoulder.parent != bones["Chest"])
                throw new InvalidOperationException($"{side}Shoulder must be parented directly to Chest.");
            if (upper.parent != shoulder)
                throw new InvalidOperationException($"{side}UpperArm must be parented directly to {side}Shoulder.");
            if (lower.parent != upper)
                throw new InvalidOperationException($"{side}LowerArm must be parented directly to {side}UpperArm.");
            if (hand.parent != lower)
                throw new InvalidOperationException($"{side}Hand must be parented directly to {side}LowerArm.");
        }

        private static void CollectSkeletonBones(Transform modelRoot, Transform transform, List<SkeletonBone> skeleton)
        {
            skeleton.Add(ToSkeletonBone(modelRoot, transform));
            for (int i = 0; i < transform.childCount; i++)
                CollectSkeletonBones(modelRoot, transform.GetChild(i), skeleton);
        }

        private static SkeletonBone ToSkeletonBone(Transform modelRoot, Transform transform)
        {
            Matrix4x4 worldToRoot = modelRoot.worldToLocalMatrix;
            Vector3 modelPosition = worldToRoot.MultiplyPoint3x4(transform.position);
            Quaternion modelRotation = (Quaternion.Inverse(modelRoot.rotation) * transform.rotation).normalized;

            return new SkeletonBone
            {
                name = transform.name,
                position = modelPosition,
                rotation = modelRotation,
                scale = transform.localScale
            };
        }

        private static bool SkeletonContainsBone(List<SkeletonBone> skeleton, string boneName)
        {
            foreach (SkeletonBone bone in skeleton)
            {
                if (bone.name == boneName)
                    return true;
            }
            return false;
        }

        private static SkeletonBone ToSkeletonBone(Transform transform)
        {
            return new SkeletonBone
            {
                name = transform.name,
                position = transform.localPosition,
                rotation = transform.localRotation,
                scale = transform.localScale
            };
        }

        private static SkinnedMeshRenderer AddSkinnedRenderer(
            Transform visualRoot,
            string name,
            Mesh mesh,
            Material material,
            Dictionary<string, Transform> bones)
        {
            Transform rendererTransform = new GameObject(name).transform;
            rendererTransform.SetParent(visualRoot, false);
            SkinnedMeshRenderer renderer = rendererTransform.gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.bones = GetOrderedBones(bones);
            renderer.rootBone = bones["Hips"];
            Matrix4x4[] bindposes = new Matrix4x4[renderer.bones.Length];
            for (int i = 0; i < bindposes.Length; i++)
                bindposes[i] = renderer.bones[i].worldToLocalMatrix * rendererTransform.localToWorldMatrix;
            mesh.bindposes = bindposes;
            EditorUtility.SetDirty(mesh);
            renderer.updateWhenOffscreen = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.quality = SkinQuality.Auto;
            return renderer;
        }

        private static Transform[] GetOrderedBones(Dictionary<string, Transform> bones)
        {
            Transform[] ordered = new Transform[HumanoidBoneOrder.Length];
            for (int i = 0; i < ordered.Length; i++)
                ordered[i] = bones[HumanoidBoneOrder[i]];
            return ordered;
        }

        private static int BoneIndex(Dictionary<string, Transform> bones, string name)
        {
            int index = Array.IndexOf(HumanoidBoneOrder, name);
            if (index < 0 || !bones.ContainsKey(name))
                throw new InvalidOperationException($"Humanoid skeleton is missing bone '{name}'.");
            return index;
        }

        private static AnimatorController CreateAnimatorController()
        {
            Dictionary<string, AnimationClip> clips = CreateAnimationClips();
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(ControllerPath) != null)
                    throw new InvalidOperationException($"An unexpected asset already occupies {ControllerPath}.");
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            if (controller.layers.Length == 0)
                controller.AddLayer("Base Layer");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (AnimatorStateTransition transition in machine.anyStateTransitions)
                machine.RemoveAnyStateTransition(transition);
            foreach (ChildAnimatorState child in machine.states)
            {
                foreach (AnimatorStateTransition transition in child.state.transitions)
                    child.state.RemoveTransition(transition);
                machine.RemoveState(child.state);
            }

            controller.parameters = new[]
            {
                new AnimatorControllerParameter { name = "MoveSpeed", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveX", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "MoveY", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "Walking", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true },
                new AnimatorControllerParameter { name = "Crouched", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Sliding", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Aiming", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "WeaponReady", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Landing", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "DamageActive", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Dead", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "JumpStart", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Land", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Damage", type = AnimatorControllerParameterType.Trigger }
            };

            Dictionary<string, AnimatorState> states = new Dictionary<string, AnimatorState>(StringComparer.Ordinal);
            float x = 280f;
            float y = 0f;
            foreach (string clipName in RequiredAnimationNames)
            {
                AnimatorState state = machine.AddState(clipName, new Vector3(x, y, 0f));
                state.motion = clips[clipName];
                states.Add(clipName, state);
                y += 65f;
            }
            machine.defaultState = states["Idle"];

            AddAnyTransition(machine, states["Death"], 0.12f, "Dead", AnimatorConditionMode.If);
            AddAnyTransition(machine, states["Damage"], 0.1f, "Damage", AnimatorConditionMode.If);
            AddAnyTransition(machine, states["JumpStart"], 0.08f, "JumpStart", AnimatorConditionMode.If);
            AddAnyTransition(machine, states["Land"], 0.08f, "Land", AnimatorConditionMode.If);
            AddAnyTransition(machine, states["Slide"], 0.08f, "Sliding", AnimatorConditionMode.If);
            AnimatorStateTransition crouchWalk = AddAnyTransition(machine, states["CrouchWalk"], 0.12f, "Crouched", AnimatorConditionMode.If, "MoveSpeed", AnimatorConditionMode.Greater, 0.05f);
            AddLocomotionExclusions(crouchWalk, true, false);
            AnimatorStateTransition crouch = AddAnyTransition(machine, states["Crouch"], 0.12f, "Crouched", AnimatorConditionMode.If, "MoveSpeed", AnimatorConditionMode.Less, 0.05f);
            AddLocomotionExclusions(crouch, true, false);
            AnimatorStateTransition aiming = AddAnyTransition(machine, states["Aim"], 0.16f, "Aiming", AnimatorConditionMode.If);
            AddLocomotionExclusions(aiming, true);
            aiming.AddCondition(AnimatorConditionMode.IfNot, 0f, "WeaponReady");
            AnimatorStateTransition weaponReady = AddAnyTransition(machine, states["WeaponReady"], 0.18f, "WeaponReady", AnimatorConditionMode.If);
            AddLocomotionExclusions(weaponReady, true);
            weaponReady.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aiming");
            AnimatorStateTransition sprint = AddAnyTransition(machine, states["Sprint"], 0.12f, "MoveSpeed", AnimatorConditionMode.Greater);
            AddLocomotionExclusions(sprint, true);
            sprint.AddCondition(AnimatorConditionMode.IfNot, 0f, "Walking");
            sprint.AddCondition(AnimatorConditionMode.Greater, 0.8f, "MoveSpeed");
            AnimatorStateTransition walk = AddAnyTransition(machine, states["Walk"], 0.12f, "Walking", AnimatorConditionMode.If, "MoveSpeed", AnimatorConditionMode.Greater, 0.05f);
            AddLocomotionExclusions(walk, true);
            AnimatorStateTransition run = AddAnyTransition(machine, states["Run"], 0.12f, "MoveSpeed", AnimatorConditionMode.Greater);
            AddLocomotionExclusions(run, true);
            run.AddCondition(AnimatorConditionMode.IfNot, 0f, "Walking");
            run.AddCondition(AnimatorConditionMode.Less, 0.8f, "MoveSpeed");

            AnimatorStateTransition idle = machine.AddAnyStateTransition(states["Idle"]);
            idle.hasExitTime = false;
            idle.duration = 0.12f;
            idle.canTransitionToSelf = false;
            idle.AddCondition(AnimatorConditionMode.Less, 0.05f, "MoveSpeed");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouched");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Sliding");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aiming");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "WeaponReady");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "DamageActive");
            idle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Landing");
            idle.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");

            AnimatorStateTransition startToAir = states["JumpStart"].AddTransition(states["JumpAirborne"]);
            startToAir.hasExitTime = true;
            startToAir.exitTime = 0.45f;
            startToAir.duration = 0.08f;
            startToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            AnimatorStateTransition airToLand = states["JumpAirborne"].AddTransition(states["Land"]);
            airToLand.hasExitTime = false;
            airToLand.duration = 0.08f;
            airToLand.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");

            AddExitTransition(states["Land"], states["Idle"], 0.15f, 0.9f);
            AddExitTransition(states["Damage"], states["Idle"], 0.2f, 0.85f);
            AddExitTransition(states["Slide"], states["Idle"], 0.16f, 0.9f);
            AddExitTransition(states["Death"], states["Death"], 0f, 1f);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private static AnimatorStateTransition AddAnyTransition(
            AnimatorStateMachine machine,
            AnimatorState target,
            float duration,
            string firstParameter,
            AnimatorConditionMode firstMode,
            string secondParameter = null,
            AnimatorConditionMode secondMode = AnimatorConditionMode.If,
            float secondThreshold = 0f)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(target);
            transition.hasExitTime = false;
            transition.duration = duration;
            transition.canTransitionToSelf = false;
            transition.AddCondition(firstMode, 0f, firstParameter);
            if (!string.IsNullOrEmpty(secondParameter))
                transition.AddCondition(secondMode, secondThreshold, secondParameter);
            return transition;
        }

        private static void AddLocomotionExclusions(
            AnimatorStateTransition transition,
            bool requireGrounded,
            bool excludeCrouched = true)
        {
            if (excludeCrouched)
                transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouched");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Sliding");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aiming");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "WeaponReady");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "DamageActive");
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Landing");
            if (requireGrounded)
                transition.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        }

        private static void AddExitTransition(AnimatorState source, AnimatorState target, float duration, float exitTime)
        {
            if (source == target)
                return;
            AnimatorStateTransition transition = source.AddTransition(target);
            transition.hasExitTime = true;
            transition.exitTime = exitTime;
            transition.duration = duration;
        }

        private static Dictionary<string, AnimationClip> CreateAnimationClips()
        {
            Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (string name in RequiredAnimationNames)
            {
                AnimationClip clip = BuildAnimationClip(name);
                string path = AnimationFolder + "/" + name + ".anim";
                clips.Add(name, PersistAsset(path, clip));
            }
            return clips;
        }

        private static AnimationClip BuildAnimationClip(string name)
        {
            float duration;
            bool loop;
            float stride;
            switch (name)
            {
                case "Idle": duration = 1.8f; loop = true; stride = 0.02f; break;
                case "Walk": duration = 0.92f; loop = true; stride = 0.45f; break;
                case "Run": duration = 0.62f; loop = true; stride = 0.78f; break;
                case "Sprint": duration = 0.48f; loop = true; stride = 1f; break;
                case "JumpStart": duration = 0.24f; loop = false; stride = 0.35f; break;
                case "JumpAirborne": duration = 0.8f; loop = true; stride = 0.18f; break;
                case "Land": duration = 0.28f; loop = false; stride = 0.25f; break;
                case "Crouch": duration = 1.5f; loop = true; stride = 0.08f; break;
                case "CrouchWalk": duration = 1.1f; loop = true; stride = 0.25f; break;
                case "Slide": duration = 0.85f; loop = false; stride = 0.3f; break;
                case "Aim": duration = 1.2f; loop = true; stride = 0.04f; break;
                case "WeaponReady": duration = 1.2f; loop = true; stride = 0.04f; break;
                case "Damage": duration = 0.55f; loop = false; stride = 0.2f; break;
                case "Death": duration = 1.25f; loop = false; stride = 0.5f; break;
                default: throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown animation state.");
            }

            AnimationClip clip = new AnimationClip { name = name, frameRate = 30f };
            string hips = "VisualRig/Hips";
            string leftLeg = hips + "/LeftUpperLeg";
            string rightLeg = hips + "/RightUpperLeg";
            string leftKnee = leftLeg + "/LeftLowerLeg";
            string rightKnee = rightLeg + "/RightLowerLeg";
            string leftArm = hips + "/Spine/Chest/LeftShoulder/LeftUpperArm";
            string rightArm = hips + "/Spine/Chest/RightShoulder/RightUpperArm";
            string leftForearm = leftArm + "/LeftLowerArm";
            string rightForearm = rightArm + "/RightLowerArm";

            if (name == "Aim" || name == "WeaponReady")
            {
                float lift = name == "Aim" ? 62f : 48f;
                AddCurve(clip, leftArm, "localEulerAnglesRaw.y", lift, 1f, 1f, 0f, duration);
                AddCurve(clip, rightArm, "localEulerAnglesRaw.y", -lift, 1f, 1f, 0f, duration);
                AddCurve(clip, leftForearm, "localEulerAnglesRaw.x", -28f, 1f, 1f, 0f, duration);
                AddCurve(clip, rightForearm, "localEulerAnglesRaw.x", -28f, 1f, 1f, 0f, duration);
                AddCurve(clip, "VisualRig/Hips/Spine", "localEulerAnglesRaw.x", -4f, 1f, 1f, 0f, duration);
            }
            else if (name == "Crouch" || name == "CrouchWalk")
            {
                AddCurve(clip, "VisualRig", "localScale.y", 0.62f, 0.004f, 1f, 0f, duration);
                AddCurve(clip, leftLeg, "localEulerAnglesRaw.x", 26f, stride * 22f, 1f, 0f, duration);
                AddCurve(clip, rightLeg, "localEulerAnglesRaw.x", 26f, stride * 22f, 1f, Mathf.PI, duration);
                AddCurve(clip, leftKnee, "localEulerAnglesRaw.x", -38f, stride * 28f, 1f, 0f, duration);
                AddCurve(clip, rightKnee, "localEulerAnglesRaw.x", -38f, stride * 28f, 1f, Mathf.PI, duration);
            }
            else if (name == "Slide")
            {
                AddCurve(clip, "VisualRig", "localScale.y", 0.5f, 0.004f, 1f, 0f, duration);
                AddCurve(clip, leftLeg, "localEulerAnglesRaw.x", 58f, 3f, 1f, 0f, duration);
                AddCurve(clip, rightLeg, "localEulerAnglesRaw.x", 72f, 3f, 1f, 0f, duration);
                AddCurve(clip, "VisualRig/Hips/Spine", "localEulerAnglesRaw.x", -24f, 2f, 1f, 0f, duration);
            }
            else if (name == "JumpStart" || name == "JumpAirborne" || name == "Land")
            {
                float legAngle = name == "Land" ? 34f : -10f;
                AddCurve(clip, hips, "localPosition.y", 0.93f, name == "JumpStart" ? 0.07f : 0.025f, 1f, 0f, duration);
                AddCurve(clip, leftLeg, "localEulerAnglesRaw.x", legAngle, stride * 25f, 1f, 0f, duration);
                AddCurve(clip, rightLeg, "localEulerAnglesRaw.x", legAngle, stride * 25f, 1f, Mathf.PI, duration);
                AddCurve(clip, leftArm, "localEulerAnglesRaw.x", -18f, 4f, 1f, 0f, duration);
                AddCurve(clip, rightArm, "localEulerAnglesRaw.x", -18f, 4f, 1f, 0f, duration);
            }
            else if (name == "Damage")
            {
                AddCurve(clip, "VisualRig/Hips/Spine/Chest", "localEulerAnglesRaw.x", -12f, 14f, 0.5f, 0f, duration);
                AddCurve(clip, leftArm, "localEulerAnglesRaw.x", 24f, 18f, 0.5f, 0f, duration);
                AddCurve(clip, rightArm, "localEulerAnglesRaw.x", -24f, 18f, 0.5f, 0f, duration);
            }
            else if (name == "Death")
            {
                AddCurve(clip, hips, "localPosition.y", 0.88f, 0.04f, 0.5f, 0f, duration);
                AddCurve(clip, hips, "localEulerAnglesRaw.z", 70f, 8f, 0.5f, 0f, duration);
                AddCurve(clip, "VisualRig/Hips/Spine", "localEulerAnglesRaw.x", 42f, 10f, 0.5f, 0f, duration);
                AddCurve(clip, leftLeg, "localEulerAnglesRaw.x", 48f, 16f, 0.5f, 0f, duration);
                AddCurve(clip, rightLeg, "localEulerAnglesRaw.x", 35f, 18f, 0.5f, 0.1f, duration);
            }
            else
            {
                float cycles = name == "Idle" ? 1f : 1f;
                AddCurve(clip, leftLeg, "localEulerAnglesRaw.x", 0f, stride * 34f, cycles, 0f, duration);
                AddCurve(clip, rightLeg, "localEulerAnglesRaw.x", 0f, stride * 34f, cycles, Mathf.PI, duration);
                AddCurve(clip, leftKnee, "localEulerAnglesRaw.x", -stride * 18f, stride * 20f, cycles, 0.6f, duration);
                AddCurve(clip, rightKnee, "localEulerAnglesRaw.x", -stride * 18f, stride * 20f, cycles, 0.6f + Mathf.PI, duration);
                AddCurve(clip, leftArm, "localEulerAnglesRaw.x", 0f, stride * 24f, cycles, Mathf.PI, duration);
                AddCurve(clip, rightArm, "localEulerAnglesRaw.x", 0f, stride * 24f, cycles, 0f, duration);
                AddCurve(clip, hips, "localPosition.y", 0.93f, name == "Idle" ? 0.008f : stride * 0.014f, cycles, 0f, duration);
                AddCurve(clip, "VisualRig/Hips/Spine", "localEulerAnglesRaw.x", 0f, stride * 3f, cycles, 0f, duration);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        private static void AddCurve(
            AnimationClip clip,
            string path,
            string property,
            float center,
            float amplitude,
            float cycles,
            float phase,
            float duration)
        {
            const int sampleCount = 24;
            Keyframe[] keys = new Keyframe[sampleCount + 1];
            for (int i = 0; i <= sampleCount; i++)
            {
                float normalizedTime = i / (float)sampleCount;
                float value = center + Mathf.Sin(normalizedTime * Mathf.PI * 2f * cycles + phase) * amplitude;
                keys[i] = new Keyframe(normalizedTime * duration, value);
            }
            clip.SetCurve(path, typeof(Transform), property, new AnimationCurve(keys));
        }

        private static CharacterMovementSettings CreateMovementSettings()
        {
            CharacterMovementSettings settings = AssetDatabase.LoadAssetAtPath<CharacterMovementSettings>(MovementSettingsPath);
            if (settings != null)
                return settings;
            if (AssetDatabase.LoadMainAssetAtPath(MovementSettingsPath) != null)
                throw new InvalidOperationException($"An unexpected asset already occupies {MovementSettingsPath}.");

            settings = ScriptableObject.CreateInstance<CharacterMovementSettings>();
            settings.name = "CharacterMovementSettings";
            AssetDatabase.CreateAsset(settings, MovementSettingsPath);
            return settings;
        }

        private static Material CreateOrUpdateMaterial(string path, Color color, float metallic, float smoothness)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("Universal Render Pipeline/Lit shader is unavailable; character materials cannot be created.");

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                    throw new InvalidOperationException($"An unexpected asset already occupies {path}.");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            material.name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh PersistMesh(string path, Mesh mesh)
        {
            if (mesh == null)
                throw new InvalidOperationException($"Failed to generate mesh for {path}.");
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            return PersistAsset(path, mesh);
        }

        private static T PersistAsset<T>(string path, T generated) where T : UnityEngine.Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(generated, existing);
                EditorUtility.SetDirty(existing);
                if (!EditorUtility.IsPersistent(generated))
                    UnityEngine.Object.DestroyImmediate(generated);
                return existing;
            }

            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                if (!EditorUtility.IsPersistent(generated))
                    UnityEngine.Object.DestroyImmediate(generated);
                throw new InvalidOperationException($"An unexpected asset already occupies {path}.");
            }

            AssetDatabase.CreateAsset(generated, path);
            EditorUtility.SetDirty(generated);
            return generated;
        }

        private static void EnsureOutputFolders()
        {
            EnsureFolder("Assets/6Arena/Art/Characters");
            EnsureFolder("Assets/6Arena/Art/Characters/Generated");
            EnsureFolder(GeneratedRoot);
            EnsureFolder(MaterialFolder);
            EnsureFolder(MeshFolder);
            EnsureFolder(AnimationFolder);
            EnsureFolder("Assets/6Arena/Prefabs");
            EnsureFolder("Assets/6Arena/Prefabs/Characters");
            EnsureFolder("Assets/6Arena/Settings");
            EnsureFolder("Assets/6Arena/Scenes");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int separator = path.LastIndexOf('/');
            string parent = path.Substring(0, separator);
            string folderName = path.Substring(separator + 1);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static void VerifyGeneratedFolderOwnership()
        {
            if (AssetDatabase.LoadAssetAtPath<CharacterGenerationManifest>(ManifestPath) != null)
                return;

            string[] existingGuids = AssetDatabase.FindAssets(string.Empty, new[] { GeneratedRoot });
            int existingOwnedAssetCount = 0;
            foreach (string guid in existingGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.IsValidFolder(assetPath))
                    continue;
                if (AssetDatabase.LoadMainAssetAtPath(assetPath) == null)
                    continue;
                if (assetPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;
                existingOwnedAssetCount++;
            }

            if (existingOwnedAssetCount > 0)
            {
                bool matchesExpectedCharacterAsset = true;
                foreach (string guid in existingGuids)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    if (AssetDatabase.IsValidFolder(assetPath))
                        continue;
                    if (assetPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!IsKnownTacticalSoldierAsset(assetPath))
                    {
                        matchesExpectedCharacterAsset = false;
                        break;
                    }
                }

                if (!matchesExpectedCharacterAsset)
                    throw new InvalidOperationException($"Generated folder contains assets not owned by the TacticalSoldier generator: {GeneratedRoot}");
            }

            CharacterGenerationManifest manifest = ScriptableObject.CreateInstance<CharacterGenerationManifest>();
            manifest.name = "CharacterGenerationManifest";
            AssetDatabase.CreateAsset(manifest, ManifestPath);
        }

        private static bool IsKnownTacticalSoldierAsset(string assetPath)
        {
            if (assetPath.StartsWith(MaterialFolder + "/", StringComparison.OrdinalIgnoreCase)
                || assetPath.StartsWith(MeshFolder + "/", StringComparison.OrdinalIgnoreCase)
                || assetPath.StartsWith(AnimationFolder + "/", StringComparison.OrdinalIgnoreCase)
                || string.Equals(assetPath, ManifestPath, StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private static void AssignObjectReference(Component component, string propertyName, UnityEngine.Object value)
        {
            SerializedObject serialized = new SerializedObject(component);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
                throw new InvalidOperationException($"Serialized reference '{propertyName}' was not found on {component.GetType().Name}.");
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

        private sealed class MeshBuilder
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<int> triangles = new List<int>();
            private readonly List<BoneWeight> weights = new List<BoneWeight>();

            public void AddSegment(Vector3 start, Vector3 end, float startRadius, float endRadius, int boneIndex, int sides)
            {
                Vector3 direction = (end - start).normalized;
                if (direction.sqrMagnitude < 0.5f)
                    return;

                Vector3 reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
                Vector3 axisA = Vector3.Cross(direction, reference).normalized;
                Vector3 axisB = Vector3.Cross(direction, axisA).normalized;
                const int ringCount = 5;
                int firstVertex = vertices.Count;

                for (int ring = 0; ring <= ringCount; ring++)
                {
                    float t = ring / (float)ringCount;
                    Vector3 center = Vector3.Lerp(start, end, t);
                    float radius = Mathf.Lerp(startRadius, endRadius, t);
                    for (int side = 0; side < sides; side++)
                    {
                        float angle = side / (float)sides * Mathf.PI * 2f;
                        Vector3 point = center + (axisA * Mathf.Cos(angle) + axisB * Mathf.Sin(angle)) * radius;
                        AddVertex(point, boneIndex);
                    }
                }

                for (int ring = 0; ring < ringCount; ring++)
                {
                    int row = firstVertex + ring * sides;
                    int nextRow = row + sides;
                    for (int side = 0; side < sides; side++)
                    {
                        int nextSide = (side + 1) % sides;
                        int a = row + side;
                        int b = row + nextSide;
                        int c = nextRow + side;
                        int d = nextRow + nextSide;
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                }
                AddCap(start, direction, startRadius, boneIndex, sides, firstVertex, false);
                AddCap(end, direction, endRadius, boneIndex, sides, firstVertex + ringCount * sides, true);
            }

            public void AddEllipsoid(Vector3 center, Vector3 scale, int boneIndex, int sides, int rings)
            {
                int firstVertex = vertices.Count;
                for (int ring = 0; ring <= rings; ring++)
                {
                    float latitude = -Mathf.PI * 0.5f + ring / (float)rings * Mathf.PI;
                    float ringRadius = Mathf.Cos(latitude);
                    float y = Mathf.Sin(latitude);
                    for (int side = 0; side < sides; side++)
                    {
                        float longitude = side / (float)sides * Mathf.PI * 2f;
                        Vector3 point = center + new Vector3(
                            Mathf.Cos(longitude) * ringRadius * scale.x,
                            y * scale.y,
                            Mathf.Sin(longitude) * ringRadius * scale.z);
                        AddVertex(point, boneIndex);
                    }
                }

                for (int ring = 0; ring < rings; ring++)
                {
                    int row = firstVertex + ring * sides;
                    int nextRow = row + sides;
                    for (int side = 0; side < sides; side++)
                    {
                        int nextSide = (side + 1) % sides;
                        int a = row + side;
                        int b = row + nextSide;
                        int c = nextRow + side;
                        int d = nextRow + nextSide;
                        triangles.Add(a); triangles.Add(c); triangles.Add(b);
                        triangles.Add(b); triangles.Add(c); triangles.Add(d);
                    }
                }
            }

            public Mesh Build(string name)
            {
                Mesh mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.boneWeights = weights.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            private void AddCap(Vector3 center, Vector3 direction, float radius, int boneIndex, int sides, int ringStart, bool top)
            {
                int centerIndex = vertices.Count;
                AddVertex(center, boneIndex);
                for (int side = 0; side < sides; side++)
                {
                    int nextSide = (side + 1) % sides;
                    if (top)
                    {
                        triangles.Add(centerIndex);
                        triangles.Add(ringStart + side);
                        triangles.Add(ringStart + nextSide);
                    }
                    else
                    {
                        triangles.Add(centerIndex);
                        triangles.Add(ringStart + nextSide);
                        triangles.Add(ringStart + side);
                    }
                }
            }

            private void AddVertex(Vector3 vertex, int boneIndex)
            {
                vertices.Add(vertex);
                weights.Add(new BoneWeight { boneIndex0 = boneIndex, weight0 = 1f });
            }
        }
    }

}
