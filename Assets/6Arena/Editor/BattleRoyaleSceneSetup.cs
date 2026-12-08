using System.Collections.Generic;
using System.IO;
using SixArena.Audio;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.UI;
using SixArena.Utilities;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SixArena.Editor
{
    /// <summary>
    /// Builds MainMenu.unity with the 3-step Pre-Match flow (10-Character Select w/ 3D showcase,
    /// 2-Gun Loadout Select from 4 weapons, and 6-Player Ready Lobby), registers all 10 character
    /// NetworkPrefabs cleanly on NetworkManager/MatchManager, and generates weapon & loot assets.
    /// </summary>
    [InitializeOnLoad]
    public static class BattleRoyaleSceneSetup
    {
        private const string AutoMenuSessionKey = "SixArena_MainMenu_Auto_v10";
        private const string AutoMenuDonePrefKey = "SixArena_MainMenu_Done_v10";
        private const string UiArtFolder = "Assets/6Arena/Art/UI";
        private const string LogoSpritePath = UiArtFolder + "/SixArena_Logo.png";
        private const string BackdropTexturePath = UiArtFolder + "/Lobby_SkyBackdrop.png";
        private const string MainMenuScenePath = "Assets/6Arena/Scenes/MainMenu/MainMenu.unity";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string RealisticPrefabsRoot = "Assets/6Arena/Prefabs/Characters/Realistic";
        private const string LootFolder = "Assets/6Arena/Settings/Loot";
        private const string GameplayPrefabsFolder = "Assets/6Arena/Prefabs/Gameplay";
        private const string LootPrefabPath = GameplayPrefabsFolder + "/WorldLootPickup.prefab";
        private const string MatchSystemsPrefabPath = GameplayPrefabsFolder + "/MatchSystems.prefab";

        static BattleRoyaleSceneSetup()
        {
            EditorApplication.delayCall += RunOneTimeMenuBuildIfPending;
        }

        private static void RunOneTimeMenuBuildIfPending()
        {
            if (SessionState.GetBool(AutoMenuSessionKey, false) || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            SessionState.SetBool(AutoMenuSessionKey, true);
            string prefKey = $"{AutoMenuDonePrefKey}_{Application.dataPath.GetHashCode()}";
            bool needsBuild = !EditorPrefs.GetBool(prefKey, false)
                || AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath) == null;

            if (needsBuild && AssetDatabase.LoadAssetAtPath<GameObject>($"{RealisticPrefabsRoot}/SciFiSoldier.prefab") != null)
            {
                BuildScenesAndManagers();
                EditorPrefs.SetBool(prefKey, true);
            }
        }

        [MenuItem("6Arena/Setup/3. Build MainMenu & Weapon/Loot Assets")]
        public static void BuildScenesAndManagers()
        {
            WeaponCatalogAssetGenerator.CreateAllWeaponAssets();
            LootItemSO[] lootAssets = CreateLootAssets();
            WorldLootPickup lootPickup = CreateOrReuseLootPrefab();
            var charPrefabs = LoadRealisticCharacterPrefabs(out PlayerNetworkController[] netChars);
            NetworkObject matchSystemsPrefab = CreateOrUpdateMatchSystemsPrefab(netChars, lootAssets, lootPickup);

            EnsureMainMenuScene(lootPickup, matchSystemsPrefab, charPrefabs, netChars);
            EnsureBuildSettingsOrder();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorPrefs.SetBool($"{AutoMenuDonePrefKey}_{Application.dataPath.GetHashCode()}", true);
            Debug.Log("[6Arena] Built MainMenu.unity (10-Character Select, 2-Gun Loadout, 6-Player Ready Lobby) without modifying map scenes.");
        }

        private static GameObject[] LoadRealisticCharacterPrefabs(out PlayerNetworkController[] netChars)
        {
            var charPrefabs = new GameObject[GameManager.CharacterNames.Length];
            netChars = new PlayerNetworkController[GameManager.CharacterNames.Length];
            for (int i = 0; i < GameManager.CharacterNames.Length; i++)
            {
                string prefabPath = $"{RealisticPrefabsRoot}/{GameManager.CharacterNames[i]}.prefab";
                GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                charPrefabs[i] = p;
                netChars[i] = p != null ? p.GetComponent<PlayerNetworkController>() : null;
            }
            return charPrefabs;
        }

        private static NetworkObject CreateOrUpdateMatchSystemsPrefab(
            PlayerNetworkController[] netChars,
            LootItemSO[] lootAssets,
            WorldLootPickup lootPickup)
        {
            DirectoryEnsure("Assets/6Arena/Prefabs");
            DirectoryEnsure(GameplayPrefabsFolder);

            var go = new GameObject("MatchSystems");
            try
            {
                NetworkObject netObj = go.AddComponent<NetworkObject>();
                MatchManager matchMgr = go.AddComponent<MatchManager>();
                go.AddComponent<ZoneManager>();
                go.AddComponent<SafeZoneVisualizer>();
                LootManager lootMgr = go.AddComponent<LootManager>();

                WireArrayProperty(matchMgr, "characterPrefabs", netChars);
                WireArrayProperty(lootMgr, "lootTable", lootAssets);
                if (lootPickup != null)
                    AssignObject(lootMgr, "defaultLootPrefab", lootPickup);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, MatchSystemsPrefabPath);
                return saved != null ? saved.GetComponent<NetworkObject>() : netObj;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static LootItemSO[] CreateLootAssets()
        {
            DirectoryEnsure("Assets/6Arena/Settings");
            DirectoryEnsure(LootFolder);

            var list = new List<LootItemSO>
            {
                CreateLoot("Loot_Medkit.asset", l => { l.itemId = "medkit"; l.displayName = "First Aid Kit"; l.itemType = LootItemType.Medkit; l.rarity = LootRarity.Rare; l.weight = 10; l.restoreAmount = 75f; }),
                CreateLoot("Loot_Bandage.asset", l => { l.itemId = "bandage"; l.displayName = "Bandage"; l.itemType = LootItemType.Bandage; l.rarity = LootRarity.Common; l.weight = 3; l.defaultQuantity = 3; l.restoreAmount = 20f; }),
                CreateLoot("Loot_ArmorVest.asset", l => { l.itemId = "vest_lv2"; l.displayName = "Tactical Armor Vest"; l.itemType = LootItemType.ArmorVest; l.rarity = LootRarity.Uncommon; l.weight = 0; l.restoreAmount = 75f; }),
                CreateLoot("Loot_Helmet.asset", l => { l.itemId = "helmet_lv2"; l.displayName = "Ballistic Helmet"; l.itemType = LootItemType.Helmet; l.rarity = LootRarity.Rare; l.weight = 0; }),
                CreateLoot("Loot_Backpack.asset", l => { l.itemId = "bag_lv2"; l.displayName = "Combat Backpack"; l.itemType = LootItemType.Backpack; l.rarity = LootRarity.Rare; l.weight = 0; }),
                CreateLoot("Loot_Ammo556.asset", l => { l.itemId = "ammo_primary"; l.displayName = "Primary Ammo (60)"; l.itemType = LootItemType.Ammo; l.rarity = LootRarity.Common; l.weight = 0; l.defaultQuantity = 60; l.ammoTargetSlot = WeaponSlot.Primary; }),
                CreateLoot("Loot_SMG.asset", l => { l.itemId = "weapon_smg"; l.displayName = "UMP-45"; l.itemType = LootItemType.Weapon; l.rarity = LootRarity.Uncommon; l.weight = 0; l.weaponStats = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/SMG_Vector9.asset"); }),
                CreateLoot("Loot_Sniper.asset", l => { l.itemId = "weapon_sniper"; l.displayName = "AWM"; l.itemType = LootItemType.Weapon; l.rarity = LootRarity.Legendary; l.weight = 0; l.weaponStats = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Sniper_AX50.asset"); }),
                CreateLoot("Loot_Scope4x.asset", l => { l.itemId = "att_4x"; l.displayName = "4x Tactical Scope"; l.itemType = LootItemType.Attachment; l.rarity = LootRarity.Epic; l.weight = 0; l.attachment = AssetDatabase.LoadAssetAtPath<WeaponAttachmentSO>("Assets/6Arena/Settings/Weapons/Attachments/Optic_4xScope.asset"); })
            };

            return list.ToArray();
        }

        private static LootItemSO CreateLoot(string fileName, System.Action<LootItemSO> configure)
        {
            string path = $"{LootFolder}/{fileName}";
            LootItemSO item = AssetDatabase.LoadAssetAtPath<LootItemSO>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<LootItemSO>();
                AssetDatabase.CreateAsset(item, path);
            }
            configure(item);
            EditorUtility.SetDirty(item);
            return item;
        }

        private static WorldLootPickup CreateOrReuseLootPrefab()
        {
            DirectoryEnsure("Assets/6Arena/Prefabs");
            DirectoryEnsure(GameplayPrefabsFolder);

            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(LootPrefabPath);
            if (existing != null)
                return existing.GetComponent<WorldLootPickup>();

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "WorldLootPickup";
            go.transform.localScale = new Vector3(0.45f, 0.25f, 0.45f);
            go.AddComponent<NetworkObject>();
            go.AddComponent<WorldLootPickup>();
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, LootPrefabPath);
            Object.DestroyImmediate(go);
            return saved.GetComponent<WorldLootPickup>();
        }

        private static void EnsureMainMenuScene(
            WorldLootPickup lootPickup,
            NetworkObject matchSystemsPrefab,
            GameObject[] charPrefabs,
            PlayerNetworkController[] netChars)
        {
            DirectoryEnsure("Assets/6Arena/Scenes/MainMenu");

            Scene active = SceneManager.GetActiveScene();
            bool menuWasActive = active.IsValid() && active.path == MainMenuScenePath;
            Scene scene = menuWasActive
                ? EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Additive);

            try
            {
                if (!menuWasActive)
                    SceneManager.SetActiveScene(scene);

                // Position menu camera cleanly for the right-side 3D showcase pedestal
                Camera mainCam = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    Camera cam = root.GetComponent<Camera>();
                    if (cam != null)
                    {
                        mainCam = cam;
                        break;
                    }
                }
                if (mainCam != null)
                {
                    mainCam.transform.position = new Vector3(0f, 1.24f, 3.25f);
                    mainCam.transform.rotation = Quaternion.Euler(5f, 180f, 0f);
                    mainCam.fieldOfView = 42f;
                    mainCam.backgroundColor = new Color(0.032f, 0.043f, 0.094f, 1f);
                    mainCam.clearFlags = CameraClearFlags.SolidColor;
                }

                EnsureLobbyArtAssets(out Sprite logoSprite, out Texture2D skyBackdropTex);

                // Fixed Studio Environment (Dusk Battleground Sky Backdrop + Hangar Pillars + Tech Floor)
                GameObject envRoot = new GameObject("LobbyArenaEnvironment");
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");

                GameObject backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
                backdrop.name = "LobbySkyBackdrop";
                backdrop.transform.SetParent(envRoot.transform, false);
                backdrop.transform.position = new Vector3(0f, 1.45f, -5.2f);
                backdrop.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                backdrop.transform.localScale = new Vector3(17.5f, 9.8f, 1f);
                Renderer bgRend = backdrop.GetComponent<Renderer>();
                if (bgRend != null && urpUnlit != null)
                {
                    Material bgMat = new Material(urpUnlit);
                    bgMat.mainTexture = skyBackdropTex;
                    if (bgMat.HasProperty("_BaseMap"))
                        bgMat.SetTexture("_BaseMap", skyBackdropTex);
                    if (bgMat.HasProperty("_BaseColor"))
                        bgMat.SetColor("_BaseColor", Color.white);
                    bgRend.sharedMaterial = bgMat;
                    bgRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    bgRend.receiveShadows = false;
                }

                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "ArenaStageFloor";
                floor.transform.SetParent(envRoot.transform, false);
                floor.transform.position = new Vector3(0f, -0.15f, -0.5f);
                floor.transform.localScale = new Vector3(16f, 0.1f, 14f);
                Renderer floorRenderer = floor.GetComponent<Renderer>();
                if (floorRenderer != null)
                    floorRenderer.sharedMaterial = new Material(urpLit) { color = new Color(0.055f, 0.075f, 0.15f, 1f) };

                CreateHangarPillar(envRoot.transform, urpLit, urpUnlit, "HangarPillar_Left", new Vector3(2.85f, 1.6f, -1.9f), new Color(0.64f, 0.24f, 1.0f, 1f));
                CreateHangarPillar(envRoot.transform, urpLit, urpUnlit, "HangarPillar_Right", new Vector3(-2.85f, 1.6f, -1.9f), new Color(0.11f, 0.84f, 1.0f, 1f));

                GameObject fillLightGo = new GameObject("ShowcaseFrontFillLight");
                fillLightGo.transform.SetParent(envRoot.transform, false);
                fillLightGo.transform.position = new Vector3(1.5f, 2.1f, 2.8f);
                Light fill = fillLightGo.AddComponent<Light>();
                fill.type = LightType.Point;
                fill.range = 14f;
                fill.intensity = 15f;
                fill.color = new Color(0.92f, 0.96f, 1.0f, 1f);

                GameObject rimLightGo = new GameObject("ShowcaseRimLight");
                rimLightGo.transform.SetParent(envRoot.transform, false);
                rimLightGo.transform.position = new Vector3(-1.8f, 2.4f, -1.7f);
                Light rim = rimLightGo.AddComponent<Light>();
                rim.type = LightType.Point;
                rim.range = 12f;
                rim.intensity = 22f;
                rim.color = new Color(0.14f, 0.85f, 1f, 1f);

                GameObject amberRimGo = new GameObject("ShowcaseVioletRimLight");
                amberRimGo.transform.SetParent(envRoot.transform, false);
                amberRimGo.transform.position = new Vector3(1.9f, 2.2f, -1.7f);
                Light amberRim = amberRimGo.AddComponent<Light>();
                amberRim.type = LightType.Point;
                amberRim.range = 12f;
                amberRim.intensity = 20f;
                amberRim.color = new Color(0.66f, 0.26f, 1f, 1f);

                // Moveable Pedestal + Fighter Stage (shifts left smoothly in Lobby without moving Sky Backdrop)
                GameObject stage = new GameObject("ShowcaseStage");
                GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pedestal.name = "Pedestal";
                pedestal.transform.SetParent(stage.transform, false);
                pedestal.transform.position = new Vector3(0f, -0.05f, 0f);
                pedestal.transform.localScale = new Vector3(1.48f, 0.05f, 1.48f);
                Renderer pedRenderer = pedestal.GetComponent<Renderer>();
                if (pedRenderer != null)
                    pedRenderer.sharedMaterial = new Material(urpLit) { color = new Color(0.055f, 0.08f, 0.155f, 1f) };

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "PedestalNeonRing";
                ring.transform.SetParent(pedestal.transform, false);
                ring.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                ring.transform.localScale = new Vector3(1.12f, 0.35f, 1.12f);
                Renderer ringRenderer = ring.GetComponent<Renderer>();
                if (ringRenderer != null)
                {
                    Shader ringShader = urpUnlit ?? urpLit;
                    Material ringMat = new Material(ringShader);
                    Color ringCyan = new Color(0.12f, 0.85f, 1f, 1f);
                    ringMat.color = ringCyan;
                    if (ringMat.HasProperty("_BaseColor"))
                        ringMat.SetColor("_BaseColor", ringCyan);
                    ringRenderer.sharedMaterial = ringMat;
                }

                GameObject previewPivot = new GameObject("PreviewStagePivot");
                previewPivot.transform.SetParent(stage.transform, false);
                previewPivot.transform.localPosition = Vector3.zero;
                previewPivot.transform.localRotation = Quaternion.Euler(0f, 165f, 0f);

                GameObject weaponPivot = new GameObject("WeaponShowcasePivot");
                weaponPivot.transform.SetParent(envRoot.transform, false);
                weaponPivot.transform.localPosition = new Vector3(0f, 1.04f, 0.35f);
                weaponPivot.transform.localRotation = Quaternion.Euler(5f, 70f, 0f);

                // Core Systems (NetworkManager + Session + GameManager + WeaponManager + Audio + Pool)
                GameObject coreRoot = new GameObject("SixArena_CoreSystems");
                NetworkManager nm = coreRoot.AddComponent<NetworkManager>();
                UnityTransport utp = coreRoot.AddComponent<UnityTransport>();
                utp.UseWebSockets = true;
                var connData = utp.ConnectionData;
                connData.WebSocketPath = GameConstants.WebSocketPath;
                utp.ConnectionData = connData;
                utp.HeartbeatTimeoutMS = 4000;
                utp.ConnectTimeoutMS = 3000;
                utp.MaxConnectAttempts = 10;
                utp.DisconnectTimeoutMS = 20000;
                utp.MaxPacketQueueSize = 4096;
                utp.MaxPayloadSize = 16384;

                nm.NetworkConfig.NetworkTransport = utp;
                nm.NetworkConfig.EnableSceneManagement = true;
                nm.NetworkConfig.TickRate = GameConstants.ServerSimulationTickRate;
                nm.NetworkConfig.ClientConnectionBufferTimeout = 15;

                RegisterNetworkPrefabs(nm, charPrefabs, lootPickup != null ? lootPickup.gameObject : null, matchSystemsPrefab != null ? matchSystemsPrefab.gameObject : null);

                NetworkSessionManager sessionMgr = coreRoot.AddComponent<NetworkSessionManager>();
                GameManager gameMgr = coreRoot.AddComponent<GameManager>();
                WeaponManager weaponMgr = coreRoot.AddComponent<WeaponManager>();
                coreRoot.AddComponent<LobbyMusicPlayer>();
                coreRoot.AddComponent<AudioManager>();
                coreRoot.AddComponent<ObjectPoolService>();

                GameObject lobbyObj = new GameObject("SixArena_LobbyManager");
                lobbyObj.AddComponent<NetworkObject>();
                lobbyObj.AddComponent<LobbyManager>();

                WeaponStatsSO[] allServerWeapons =
                {
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/AssaultRifle_VX17.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Sniper_AX50.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/SMG_Vector9.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Shotgun_M870.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Melee_CombatKnife.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Grenade_Frag.asset")
                };
                WireArrayProperty(weaponMgr, "weaponCatalog", allServerWeapons);

                WireArrayProperty(sessionMgr, "characterNetworkPrefabs", charPrefabs);
                WireArrayProperty(gameMgr, "registeredCharacterPrefabs", netChars);
                if (matchSystemsPrefab != null)
                    AssignObject(gameMgr, "matchSystemsPrefab", matchSystemsPrefab);

                // EventSystem
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();

                // Canvas + 3-Step Pre-Match UI
                GameObject canvasObj = new GameObject("MainMenuCanvas");
                Canvas canvas = canvasObj.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                canvasObj.AddComponent<GraphicRaycaster>();

                WeaponStatsSO[] weaponCatalog =
                {
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/AssaultRifle_VX17.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Sniper_AX50.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/SMG_Vector9.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Shotgun_M870.asset")
                };

                MainMenuController menu = canvasObj.AddComponent<MainMenuController>();
                BuildPreMatchPanels(
                    canvasObj.transform,
                    menu,
                    stage.transform,
                    pedestal,
                    previewPivot.transform,
                    weaponPivot.transform,
                    charPrefabs,
                    weaponCatalog,
                    logoSprite);

                EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            }
            finally
            {
                if (!menuWasActive && active.IsValid() && active.isLoaded)
                {
                    SceneManager.SetActiveScene(active);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void RegisterNetworkPrefabs(NetworkManager nm, GameObject[] charPrefabs, GameObject lootPrefab, GameObject matchSystemsPrefab)
        {
            if (nm.NetworkConfig.Prefabs == null)
                nm.NetworkConfig.Prefabs = new NetworkPrefabs();

            foreach (GameObject p in charPrefabs)
            {
                if (p != null)
                    nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = p });
            }
            if (lootPrefab != null)
                nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = lootPrefab });
            if (matchSystemsPrefab != null)
                nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = matchSystemsPrefab });
        }

        private static void BuildPreMatchPanels(
            Transform canvasRoot,
            MainMenuController menu,
            Transform showcaseStage,
            GameObject pedestalObject,
            Transform previewPivot,
            Transform weaponPivot,
            GameObject[] charPrefabs,
            WeaponStatsSO[] weaponCatalog,
            Sprite logoSprite)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // ─── SCREEN 1: CYBER-NEON 3D CHARACTER SHOWCASE (9 FIGHTERS) ─────────────
            GameObject charPanel = CreatePanel(canvasRoot, "CharacterSelectPanel", new Color(0f, 0f, 0f, 0f));

            GameObject charTopBar = CreateAnchoredBox(charPanel.transform, "CharTopBar", new Vector2(0f, 0.84f), new Vector2(1f, 1f), new Color(0.032f, 0.045f, 0.105f, 0.90f));
            CreateAccentStripe(charTopBar.transform, new Vector2(0f, 0f), new Vector2(1f, 0.045f), new Color(0.11f, 0.83f, 1f, 0.95f));
            CreateTopLeftLogoBadge(charTopBar.transform, font, logoSprite, new Vector2(0.012f, 0.06f), new Vector2(0.16f, 0.94f));

            Text selectedLabel = CreateAnchoredLabel(charTopBar.transform, font, "VECTOR  •  EXO ASSAULTER   [1 / 9]", new Vector2(0.18f, 0.45f), new Vector2(0.685f, 0.94f), 28, TextAnchor.MiddleCenter);
            selectedLabel.color = new Color(0.32f, 0.90f, 1f);
            Text roleLabel = CreateAnchoredLabel(charTopBar.transform, font, "Armored exo-trooper built for sustained suppression under fire.", new Vector2(0.18f, 0.06f), new Vector2(0.685f, 0.44f), 16, TextAnchor.MiddleCenter);
            roleLabel.color = new Color(0.82f, 0.88f, 0.98f);

            CreateAnchoredButton(charTopBar.transform, font, "PROFILE", new Vector2(0.70f, 0.20f), new Vector2(0.79f, 0.80f), menu.OnProfileClicked, new Color(0.08f, 0.12f, 0.24f, 0.96f), 16, new Color(0.18f, 0.78f, 1f, 0.78f));
            CreateAnchoredButton(charTopBar.transform, font, "SETTINGS", new Vector2(0.80f, 0.20f), new Vector2(0.89f, 0.80f), menu.OnSettingsClicked, new Color(0.08f, 0.20f, 0.34f, 0.96f), 16, new Color(0.24f, 0.92f, 0.84f, 0.82f));
            CreateAnchoredButton(charTopBar.transform, font, "HISTORY", new Vector2(0.90f, 0.20f), new Vector2(0.985f, 0.80f), menu.OnMatchHistoryClicked, new Color(0.08f, 0.12f, 0.24f, 0.96f), 16, new Color(0.60f, 0.26f, 1f, 0.78f));

            // Big Left / Right Next-Prev Arrows around center 3D character
            CreateAnchoredButton(charPanel.transform, font, "<  PREV", new Vector2(0.03f, 0.44f), new Vector2(0.12f, 0.56f), menu.OnPrevCharacterClicked, new Color(0.055f, 0.08f, 0.175f, 0.92f), 22, new Color(0.60f, 0.25f, 1f, 0.88f));
            CreateAnchoredButton(charPanel.transform, font, "NEXT  >", new Vector2(0.88f, 0.44f), new Vector2(0.97f, 0.56f), menu.OnNextCharacterClicked, new Color(0.055f, 0.08f, 0.175f, 0.92f), 22, new Color(0.12f, 0.84f, 1f, 0.88f));

            // Bottom Strip showing ALL 9 fighters symmetrically + Confirm CTA
            GameObject charBottomStrip = CreateAnchoredBox(charPanel.transform, "CharBottomStrip", new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.24f), new Color(0.032f, 0.045f, 0.105f, 0.92f));
            CreateAccentStripe(charBottomStrip.transform, new Vector2(0f, 0.96f), new Vector2(1f, 1f), new Color(0.60f, 0.25f, 1f, 0.88f));
            var charBtns = new Button[GameManager.CharacterNames.Length];
            for (int i = 0; i < GameManager.CharacterNames.Length; i++)
            {
                float x0 = 0.01f + i * 0.1095f;
                float x1 = x0 + 0.1035f;
                string label = $"#{i + 1}\n{GameManager.GetCharacterDisplayName(i)}";
                Button btn = CreateAnchoredButton(charBottomStrip.transform, font, label, new Vector2(x0, 0.44f), new Vector2(x1, 0.92f), null, new Color(0.07f, 0.10f, 0.19f, 0.94f), 16, new Color(0.24f, 0.56f, 0.92f, 0.65f));
                UnityEventTools.AddIntPersistentListener(btn.onClick, menu.OnSelectCharacter, i);
                charBtns[i] = btn;
            }
            CreateAnchoredButton(charBottomStrip.transform, font, "SELECT FIGHTER & CHOOSE 2 GUNS  ->", new Vector2(0.32f, 0.06f), new Vector2(0.68f, 0.38f), menu.OnGoToWeaponLoadout, new Color(0.08f, 0.54f, 0.78f, 1f), 21, new Color(0.24f, 0.92f, 1f, 0.95f));

            // ─── SCREEN 2: CYBER-NEON 3D GUN ARMORY (2 GUNS OUT OF 4) ─────────────────
            GameObject loadoutPanel = CreatePanel(canvasRoot, "WeaponLoadoutPanel", new Color(0f, 0f, 0f, 0f));

            GameObject gunTopBar = CreateAnchoredBox(loadoutPanel.transform, "GunTopBar", new Vector2(0f, 0.82f), new Vector2(1f, 1f), new Color(0.032f, 0.045f, 0.105f, 0.92f));
            CreateAccentStripe(gunTopBar.transform, new Vector2(0f, 0f), new Vector2(1f, 0.04f), new Color(0.11f, 0.83f, 1f, 0.95f));
            CreateTopLeftLogoBadge(gunTopBar.transform, font, logoSprite, new Vector2(0.012f, 0.06f), new Vector2(0.16f, 0.94f));
            Text inspectedTitle = CreateAnchoredLabel(gunTopBar.transform, font, "AKM  [1 / 4]  •  SLOT 1: PRIMARY", new Vector2(0.18f, 0.54f), new Vector2(0.96f, 0.95f), 29, TextAnchor.MiddleCenter);
            inspectedTitle.color = new Color(0.32f, 0.90f, 1f);
            Text inspectedStats = CreateAnchoredLabel(gunTopBar.transform, font, "7.62mm Assault Rifle | DMG: 36 | MAG: 30 | OPTIC: 2x Red-Dot", new Vector2(0.18f, 0.27f), new Vector2(0.96f, 0.54f), 18, TextAnchor.MiddleCenter);
            inspectedStats.color = new Color(0.80f, 0.92f, 1f);
            Text loadoutSummary = CreateAnchoredLabel(gunTopBar.transform, font, "FIGHTER: VECTOR  |  EQUIPPED (2/2):  [SLOT 1] AKM  +  [SLOT 2] UMP45", new Vector2(0.18f, 0.04f), new Vector2(0.96f, 0.27f), 19, TextAnchor.MiddleCenter);
            loadoutSummary.color = new Color(0.76f, 0.62f, 1f);

            // Left / Right Gun Carousel Arrows around center 3D rotating gun
            CreateAnchoredButton(loadoutPanel.transform, font, "<  PREV", new Vector2(0.03f, 0.44f), new Vector2(0.12f, 0.56f), menu.OnPrevWeaponClicked, new Color(0.055f, 0.08f, 0.175f, 0.92f), 22, new Color(0.60f, 0.25f, 1f, 0.88f));
            CreateAnchoredButton(loadoutPanel.transform, font, "NEXT  >", new Vector2(0.88f, 0.44f), new Vector2(0.97f, 0.56f), menu.OnNextWeaponClicked, new Color(0.055f, 0.08f, 0.175f, 0.92f), 22, new Color(0.12f, 0.84f, 1f, 0.88f));

            // Bottom Armory Strip showing ALL 4 guns + Equip + Next Lobby
            GameObject gunBottomStrip = CreateAnchoredBox(loadoutPanel.transform, "GunBottomStrip", new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.27f), new Color(0.032f, 0.045f, 0.105f, 0.92f));
            CreateAccentStripe(gunBottomStrip.transform, new Vector2(0f, 0.96f), new Vector2(1f, 1f), new Color(0.12f, 0.82f, 1f, 0.85f));
            Button ak47Btn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 1]  AKM (AK-47)\n36 DMG | 2x Red-Dot", new Vector2(0.01f, 0.44f), new Vector2(0.245f, 0.92f), menu.OnSelectPrimaryAk47, new Color(0.07f, 0.10f, 0.19f, 0.94f), 18, new Color(0.36f, 0.34f, 0.84f, 0.70f));
            Button awmBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 1]  AWM\n105 DMG | 8x Sniper Scope", new Vector2(0.255f, 0.44f), new Vector2(0.495f, 0.92f), menu.OnSelectPrimaryAwm, new Color(0.07f, 0.10f, 0.19f, 0.94f), 18, new Color(0.36f, 0.34f, 0.84f, 0.70f));
            Button umpBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 2]  UMP45\n26 DMG | Holo Tactical SMG", new Vector2(0.505f, 0.44f), new Vector2(0.745f, 0.92f), menu.OnSelectSecondaryUmp, new Color(0.07f, 0.10f, 0.19f, 0.94f), 18, new Color(0.22f, 0.68f, 0.95f, 0.70f));
            Button kattaBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 2]  M1887 KATTA\nDouble-Barrel Heavy Shotgun", new Vector2(0.755f, 0.44f), new Vector2(0.99f, 0.92f), menu.OnSelectSecondaryKatta, new Color(0.07f, 0.10f, 0.19f, 0.94f), 18, new Color(0.22f, 0.68f, 0.95f, 0.70f));

            CreateAnchoredButton(gunBottomStrip.transform, font, "<- CHANGE FIGHTER", new Vector2(0.01f, 0.06f), new Vector2(0.25f, 0.37f), menu.OnGoToCharacterSelect, new Color(0.09f, 0.13f, 0.25f, 0.96f), 19, new Color(0.35f, 0.52f, 0.88f, 0.65f));
            Button equipBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "EQUIP TO SLOT 1", new Vector2(0.30f, 0.06f), new Vector2(0.70f, 0.37f), menu.OnEquipInspectedWeaponClicked, new Color(0.45f, 0.18f, 0.82f, 1f), 20, new Color(0.72f, 0.42f, 1f, 0.92f));
            Text equipBtnTxt = equipBtn.GetComponentInChildren<Text>();
            CreateAnchoredButton(gunBottomStrip.transform, font, "NEXT: SQUAD LOBBY  ->", new Vector2(0.75f, 0.06f), new Vector2(0.99f, 0.37f), menu.OnGoToLobby, new Color(0.08f, 0.56f, 0.82f, 1f), 19, new Color(0.24f, 0.92f, 1f, 0.95f));

            // ─── SCREEN 3: CYBER-NEON SQUAD LOBBY + TOP-LEFT LOGO + TRAINING ───────────
            GameObject lobbyPanel = CreatePanel(canvasRoot, "LobbyPanel", new Color(0f, 0f, 0f, 0f));

            GameObject lobbyTopLogo = CreateAnchoredBox(lobbyPanel.transform, "LobbyTopLeftLogo", new Vector2(0.016f, 0.78f), new Vector2(0.20f, 0.97f), new Color(0.025f, 0.036f, 0.082f, 0.76f));
            AddBorderOutline(lobbyTopLogo, new Color(0.12f, 0.84f, 1f, 0.78f));
            CreateTopLeftLogoBadge(lobbyTopLogo.transform, font, logoSprite, new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f));

            GameObject heroPedestalCard = CreateAnchoredBox(lobbyPanel.transform, "HeroPedestalCard", new Vector2(0.03f, 0.04f), new Vector2(0.41f, 0.13f), new Color(0.032f, 0.045f, 0.105f, 0.92f));
            AddBorderOutline(heroPedestalCard, new Color(0.60f, 0.25f, 1f, 0.88f));
            CreateAccentStripe(heroPedestalCard.transform, new Vector2(0f, 0.93f), new Vector2(1f, 1f), new Color(0.11f, 0.84f, 1f, 0.95f));
            Text lobbyHeroCardLabel = CreateAnchoredLabel(heroPedestalCard.transform, font, "VECTOR   •   AKM  +  UMP45", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.88f), 21, TextAnchor.MiddleCenter);
            lobbyHeroCardLabel.color = new Color(0.72f, 0.93f, 1f);

            GameObject lobbyCard = CreateAnchoredBox(lobbyPanel.transform, "LobbyRightCard", new Vector2(0.44f, 0.04f), new Vector2(0.98f, 0.96f), new Color(0.032f, 0.045f, 0.105f, 0.93f));
            AddBorderOutline(lobbyCard, new Color(0.11f, 0.83f, 1f, 0.85f));
            CreateAccentStripe(lobbyCard.transform, new Vector2(0f, 0.985f), new Vector2(1f, 1f), new Color(0.62f, 0.24f, 1f, 0.95f));

            Text lobbyHeader = CreateAnchoredLabel(lobbyCard.transform, font, "CUSTOM ROOM  •  6-PLAYER CLASSIC / 12-PLAYER BR ISLAND", new Vector2(0.03f, 0.92f), new Vector2(0.97f, 0.98f), 23, TextAnchor.MiddleCenter);
            lobbyHeader.color = new Color(0.28f, 0.90f, 1f);
            Text lobbyLoadoutBanner = CreateAnchoredLabel(lobbyCard.transform, font, "ACTIVE SETUP  ->  VECTOR  |  [1] AKM + [2] UMP45", new Vector2(0.03f, 0.87f), new Vector2(0.97f, 0.92f), 16, TextAnchor.MiddleCenter);
            lobbyLoadoutBanner.color = new Color(0.76f, 0.68f, 1f);
            Text lanInfoBanner = CreateAnchoredLabel(lobbyCard.transform, font, "THIS PC LAN IP: 127.0.0.1:7777  |  WEBSOCKET 60Hz READY", new Vector2(0.03f, 0.825f), new Vector2(0.97f, 0.87f), 15, TextAnchor.MiddleCenter);
            lanInfoBanner.color = new Color(0.45f, 0.96f, 0.72f);

            GameObject rosterBox = CreateAnchoredBox(lobbyCard.transform, "RosterBox", new Vector2(0.03f, 0.525f), new Vector2(0.97f, 0.82f), new Color(0.052f, 0.072f, 0.152f, 0.96f));
            AddBorderOutline(rosterBox, new Color(0.38f, 0.30f, 0.85f, 0.72f));
            Text lobbyPlayers = CreateAnchoredLabel(rosterBox.transform, font, "1. Host / Join by IP or Dropdown...", new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.96f), 16, TextAnchor.MiddleLeft);

            Dropdown hostedGamesDropdown = CreateAnchoredDropdown(lobbyCard.transform, font, "No hosted games found on LAN (Click REFRESH or HOST ROOM)", new Vector2(0.03f, 0.445f), new Vector2(0.65f, 0.51f));
            Button joinSelectedBtn = CreateAnchoredButton(lobbyCard.transform, font, "JOIN HOST", new Vector2(0.66f, 0.445f), new Vector2(0.825f, 0.51f), menu.OnJoinSelectedHostClicked, new Color(0.07f, 0.44f, 0.34f, 0.98f), 14, new Color(0.32f, 0.96f, 0.64f, 0.90f));
            Button refreshHostsBtn = CreateAnchoredButton(lobbyCard.transform, font, "REFRESH", new Vector2(0.835f, 0.445f), new Vector2(0.97f, 0.51f), menu.OnRefreshHostsClicked, new Color(0.09f, 0.14f, 0.28f, 0.96f), 14, new Color(0.24f, 0.78f, 0.98f, 0.78f));

            Text lobbyStatus = CreateAnchoredLabel(lobbyCard.transform, font, "Host a room or select a Hosted Game / enter host IP (up to 12 players).", new Vector2(0.03f, 0.395f), new Vector2(0.97f, 0.44f), 15, TextAnchor.MiddleCenter);
            lobbyStatus.color = new Color(0.58f, 0.92f, 1f);

            Button modeBtn = CreateAnchoredButton(lobbyCard.transform, font, "MODE: BATTLE ROYALE", new Vector2(0.03f, 0.32f), new Vector2(0.48f, 0.39f), menu.OnToggleMatchModeClicked, new Color(0.11f, 0.18f, 0.36f, 0.98f), 14, new Color(0.26f, 0.88f, 1f, 0.85f));
            Text modeBtnTxt = modeBtn.GetComponentInChildren<Text>();
            Button switchTeamBtn = CreateAnchoredButton(lobbyCard.transform, font, "SWITCH TEAM (BLUE/RED)", new Vector2(0.50f, 0.32f), new Vector2(0.78f, 0.39f), menu.OnSwitchTeamClicked, new Color(0.22f, 0.12f, 0.40f, 0.96f), 14, new Color(0.70f, 0.42f, 1f, 0.82f));
            CreateAnchoredButton(lobbyCard.transform, font, "SETTINGS", new Vector2(0.80f, 0.32f), new Vector2(0.97f, 0.39f), menu.OnSettingsClicked, new Color(0.08f, 0.22f, 0.34f, 0.96f), 14, new Color(0.28f, 0.92f, 0.82f, 0.84f));

            Text ipBoxHint = CreateAnchoredLabel(lobbyCard.transform, font, "SERVER IP:", new Vector2(0.03f, 0.23f), new Vector2(0.145f, 0.305f), 14, TextAnchor.MiddleLeft);
            ipBoxHint.color = new Color(0.75f, 0.88f, 1f);
            InputField ipInput = CreateAnchoredInputField(lobbyCard.transform, font, "127.0.0.1", new Vector2(0.145f, 0.23f), new Vector2(0.39f, 0.305f));
            CreateAnchoredButton(lobbyCard.transform, font, "HOST ROOM", new Vector2(0.40f, 0.23f), new Vector2(0.575f, 0.305f), menu.OnCreateRoomClicked, new Color(0.09f, 0.13f, 0.26f, 0.96f), 15, new Color(0.22f, 0.74f, 0.96f, 0.78f));
            CreateAnchoredButton(lobbyCard.transform, font, "JOIN (IP)", new Vector2(0.585f, 0.23f), new Vector2(0.76f, 0.305f), menu.OnJoinRoomClicked, new Color(0.09f, 0.13f, 0.26f, 0.96f), 15, new Color(0.60f, 0.28f, 0.96f, 0.78f));
            Button leaveBtn = CreateAnchoredButton(lobbyCard.transform, font, "CLOSE / LEAVE", new Vector2(0.77f, 0.23f), new Vector2(0.97f, 0.305f), menu.OnLeaveRoomClicked, new Color(0.36f, 0.09f, 0.14f, 0.96f), 14, new Color(0.95f, 0.30f, 0.34f, 0.85f));
            Text leaveBtnTxt = leaveBtn.GetComponentInChildren<Text>();

            Button readyBtn = CreateAnchoredButton(lobbyCard.transform, font, "CLICK READY", new Vector2(0.03f, 0.13f), new Vector2(0.49f, 0.215f), menu.OnToggleReadyClicked, new Color(0.48f, 0.18f, 0.86f, 1f), 20, new Color(0.74f, 0.42f, 1f, 0.92f));
            Text readyBtnTxt = readyBtn.GetComponentInChildren<Text>();
            Image readyBtnImg = readyBtn.GetComponent<Image>();

            Button startMatchBtn = CreateAnchoredButton(lobbyCard.transform, font, "START MATCH (HOST)", new Vector2(0.51f, 0.13f), new Vector2(0.97f, 0.215f), menu.OnStartMatchClicked, new Color(0.06f, 0.54f, 0.76f, 1f), 18, new Color(0.26f, 0.92f, 1f, 0.95f));
            Text startMatchBtnTxt = startMatchBtn.GetComponentInChildren<Text>();

            CreateAnchoredButton(lobbyCard.transform, font, "<- FIGHTER", new Vector2(0.03f, 0.03f), new Vector2(0.23f, 0.115f), menu.OnGoToCharacterSelect, new Color(0.09f, 0.13f, 0.25f, 0.96f), 16, new Color(0.36f, 0.46f, 0.88f, 0.65f));
            CreateAnchoredButton(lobbyCard.transform, font, "<- GUNS", new Vector2(0.25f, 0.03f), new Vector2(0.45f, 0.115f), menu.OnGoToWeaponLoadout, new Color(0.09f, 0.13f, 0.25f, 0.96f), 16, new Color(0.36f, 0.46f, 0.88f, 0.65f));
            CreateAnchoredButton(lobbyCard.transform, font, "SOLO TRAINING (5 BOTS)", new Vector2(0.47f, 0.03f), new Vector2(0.97f, 0.115f), menu.OnTrainingClicked, new Color(0.08f, 0.42f, 0.66f, 1f), 18, new Color(0.28f, 0.92f, 1f, 0.85f));

            // ─── PROFILE, SETTINGS & MATCH HISTORY ──────────────────────────────────────
            GameObject profilePanel = CreatePanel(canvasRoot, "ProfilePanel", new Color(0.032f, 0.045f, 0.095f, 0.96f));
            CreateAnchoredLabel(profilePanel.transform, font, "PLAYER PROFILE", new Vector2(0.25f, 0.65f), new Vector2(0.75f, 0.78f), 32, TextAnchor.MiddleCenter);
            InputField nameInput = CreateAnchoredInputField(profilePanel.transform, font, "Operator", new Vector2(0.35f, 0.50f), new Vector2(0.65f, 0.58f));
            CreateAnchoredButton(profilePanel.transform, font, "SAVE NAME", new Vector2(0.38f, 0.38f), new Vector2(0.62f, 0.46f), menu.OnSaveProfileName, new Color(0.08f, 0.56f, 0.82f, 1f), 20, new Color(0.24f, 0.92f, 1f, 0.90f));
            CreateAnchoredButton(profilePanel.transform, font, "<- BACK TO LOBBY", new Vector2(0.38f, 0.26f), new Vector2(0.62f, 0.34f), menu.OnGoToCharacterSelect, new Color(0.10f, 0.14f, 0.28f, 0.96f), 20, new Color(0.60f, 0.28f, 0.96f, 0.80f));

            GameObject historyPanel = CreatePanel(canvasRoot, "MatchHistoryPanel", new Color(0.032f, 0.045f, 0.095f, 0.96f));
            CreateAnchoredLabel(historyPanel.transform, font, "MATCH HISTORY", new Vector2(0.20f, 0.72f), new Vector2(0.80f, 0.84f), 32, TextAnchor.MiddleCenter);
            Text historyText = CreateAnchoredLabel(historyPanel.transform, font, "No matches played yet.", new Vector2(0.15f, 0.30f), new Vector2(0.85f, 0.68f), 20, TextAnchor.MiddleCenter);
            CreateAnchoredButton(historyPanel.transform, font, "<- BACK", new Vector2(0.38f, 0.14f), new Vector2(0.62f, 0.22f), menu.OnGoToCharacterSelect, new Color(0.10f, 0.14f, 0.28f, 0.96f), 20, new Color(0.60f, 0.28f, 0.96f, 0.80f));

            GameObject settingsPanel = CreatePanel(canvasRoot, "SettingsPanel", new Color(0.025f, 0.038f, 0.085f, 0.95f));
            GameObject settingsCard = CreateAnchoredBox(settingsPanel.transform, "SettingsCard", new Vector2(0.20f, 0.10f), new Vector2(0.80f, 0.90f), new Color(0.045f, 0.065f, 0.14f, 0.98f));
            AddBorderOutline(settingsCard, new Color(0.16f, 0.82f, 1f, 0.85f));
            CreateAccentStripe(settingsCard.transform, new Vector2(0f, 0.985f), new Vector2(1f, 1f), new Color(0.16f, 0.88f, 1f, 1f));
            Text settingsTitle = CreateAnchoredLabel(settingsCard.transform, font, "LOBBY & COMBAT SETTINGS", new Vector2(0.05f, 0.87f), new Vector2(0.95f, 0.96f), 28, TextAnchor.MiddleCenter);
            settingsTitle.color = new Color(0.30f, 0.92f, 1f);

            CreateAnchoredLabel(settingsCard.transform, font, "MOUSE SENSITIVITY", new Vector2(0.05f, 0.74f), new Vector2(0.36f, 0.82f), 17, TextAnchor.MiddleLeft);
            Slider mouseSensSlider = CreateAnchoredSlider(settingsCard.transform, new Vector2(0.38f, 0.755f), new Vector2(0.81f, 0.805f), 0.15f, 3.0f, 1.0f);
            Text sensValLabel = CreateAnchoredLabel(settingsCard.transform, font, "1.00", new Vector2(0.83f, 0.74f), new Vector2(0.95f, 0.82f), 17, TextAnchor.MiddleRight);

            CreateAnchoredLabel(settingsCard.transform, font, "ADS SCOPE SENS", new Vector2(0.05f, 0.62f), new Vector2(0.36f, 0.70f), 17, TextAnchor.MiddleLeft);
            Slider adsSensSlider = CreateAnchoredSlider(settingsCard.transform, new Vector2(0.38f, 0.635f), new Vector2(0.81f, 0.685f), 0.20f, 1.5f, 0.65f);
            Text adsValLabel = CreateAnchoredLabel(settingsCard.transform, font, "0.65", new Vector2(0.83f, 0.62f), new Vector2(0.95f, 0.70f), 17, TextAnchor.MiddleRight);

            CreateAnchoredLabel(settingsCard.transform, font, "MASTER VOLUME", new Vector2(0.05f, 0.50f), new Vector2(0.36f, 0.58f), 17, TextAnchor.MiddleLeft);
            Slider masterVolSlider = CreateAnchoredSlider(settingsCard.transform, new Vector2(0.38f, 0.515f), new Vector2(0.81f, 0.565f), 0f, 1f, 0.85f);
            Text masterValLabel = CreateAnchoredLabel(settingsCard.transform, font, "85%", new Vector2(0.83f, 0.50f), new Vector2(0.95f, 0.58f), 17, TextAnchor.MiddleRight);

            CreateAnchoredLabel(settingsCard.transform, font, "LOBBY MUSIC VOLUME", new Vector2(0.05f, 0.38f), new Vector2(0.36f, 0.46f), 17, TextAnchor.MiddleLeft);
            Slider musicVolSlider = CreateAnchoredSlider(settingsCard.transform, new Vector2(0.38f, 0.395f), new Vector2(0.81f, 0.445f), 0f, 1f, 0.65f);
            Text musicValLabel = CreateAnchoredLabel(settingsCard.transform, font, "65%", new Vector2(0.83f, 0.38f), new Vector2(0.95f, 0.46f), 17, TextAnchor.MiddleRight);

            Button defaultViewBtn = CreateAnchoredButton(settingsCard.transform, font, "VIEW: THIRD-PERSON (TPS)", new Vector2(0.05f, 0.21f), new Vector2(0.35f, 0.31f), menu.OnToggleDefaultViewClicked, new Color(0.09f, 0.16f, 0.32f, 0.96f), 14, new Color(0.24f, 0.84f, 1f, 0.78f));
            Text defaultViewTxt = defaultViewBtn.GetComponentInChildren<Text>();
            Button invertYBtn = CreateAnchoredButton(settingsCard.transform, font, "INVERT Y: OFF", new Vector2(0.37f, 0.21f), new Vector2(0.64f, 0.31f), menu.OnToggleInvertYClicked, new Color(0.09f, 0.16f, 0.32f, 0.96f), 14, new Color(0.24f, 0.84f, 1f, 0.78f));
            Text invertYTxt = invertYBtn.GetComponentInChildren<Text>();
            Button qualityBtn = CreateAnchoredButton(settingsCard.transform, font, "QUALITY: ULTRA", new Vector2(0.66f, 0.21f), new Vector2(0.95f, 0.31f), menu.OnCycleQualityClicked, new Color(0.14f, 0.12f, 0.34f, 0.96f), 14, new Color(0.66f, 0.32f, 1f, 0.78f));
            Text qualityTxt = qualityBtn.GetComponentInChildren<Text>();

            CreateAnchoredButton(settingsCard.transform, font, "SAVE & BACK", new Vector2(0.28f, 0.06f), new Vector2(0.72f, 0.16f), menu.OnSaveAndCloseSettingsClicked, new Color(0.06f, 0.56f, 0.78f, 1f), 20, new Color(0.28f, 0.94f, 1f, 0.95f));

            // Bind Serialized References cleanly
            SerializedObject so = new SerializedObject(menu);
            so.FindProperty("characterSelectPanel").objectReferenceValue = charPanel;
            so.FindProperty("weaponLoadoutPanel").objectReferenceValue = loadoutPanel;
            so.FindProperty("lobbyPanel").objectReferenceValue = lobbyPanel;
            so.FindProperty("profilePanel").objectReferenceValue = profilePanel;
            so.FindProperty("matchHistoryPanel").objectReferenceValue = historyPanel;
            so.FindProperty("settingsPanel").objectReferenceValue = settingsPanel;
            so.FindProperty("showcaseStageTransform").objectReferenceValue = showcaseStage;
            so.FindProperty("characterPedestalObject").objectReferenceValue = pedestalObject;
            so.FindProperty("previewStagePivot").objectReferenceValue = previewPivot;
            so.FindProperty("weaponShowcasePivot").objectReferenceValue = weaponPivot;

            SerializedProperty previewArr = so.FindProperty("previewCharacterPrefabs");
            previewArr.arraySize = charPrefabs.Length;
            for (int i = 0; i < charPrefabs.Length; i++)
                previewArr.GetArrayElementAtIndex(i).objectReferenceValue = charPrefabs[i];

            SerializedProperty weaponArr = so.FindProperty("previewWeaponStats");
            weaponArr.arraySize = weaponCatalog.Length;
            for (int i = 0; i < weaponCatalog.Length; i++)
                weaponArr.GetArrayElementAtIndex(i).objectReferenceValue = weaponCatalog[i];

            SerializedProperty btnsProp = so.FindProperty("characterButtons");
            btnsProp.arraySize = charBtns.Length;
            for (int i = 0; i < charBtns.Length; i++)
                btnsProp.GetArrayElementAtIndex(i).objectReferenceValue = charBtns[i];

            so.FindProperty("selectedCharacterLabel").objectReferenceValue = selectedLabel;
            so.FindProperty("characterRoleLabel").objectReferenceValue = roleLabel;
            so.FindProperty("inspectedWeaponTitleLabel").objectReferenceValue = inspectedTitle;
            so.FindProperty("inspectedWeaponStatsLabel").objectReferenceValue = inspectedStats;
            so.FindProperty("loadoutSummaryLabel").objectReferenceValue = loadoutSummary;
            so.FindProperty("equipWeaponButton").objectReferenceValue = equipBtn;
            so.FindProperty("equipWeaponButtonLabel").objectReferenceValue = equipBtnTxt;
            so.FindProperty("ak47Button").objectReferenceValue = ak47Btn;
            so.FindProperty("awmButton").objectReferenceValue = awmBtn;
            so.FindProperty("umpButton").objectReferenceValue = umpBtn;
            so.FindProperty("kattaButton").objectReferenceValue = kattaBtn;
            so.FindProperty("lobbyHeroCardLabel").objectReferenceValue = lobbyHeroCardLabel;
            so.FindProperty("lobbyLoadoutBanner").objectReferenceValue = lobbyLoadoutBanner;
            so.FindProperty("lobbyPlayersLabel").objectReferenceValue = lobbyPlayers;
            so.FindProperty("lobbyStatusLabel").objectReferenceValue = lobbyStatus;
            so.FindProperty("lanInfoBannerLabel").objectReferenceValue = lanInfoBanner;
            so.FindProperty("readyButtonLabel").objectReferenceValue = readyBtnTxt;
            so.FindProperty("readyButtonBackground").objectReferenceValue = readyBtnImg;
            so.FindProperty("leaveRoomButton").objectReferenceValue = leaveBtn;
            so.FindProperty("leaveRoomButtonLabel").objectReferenceValue = leaveBtnTxt;
            so.FindProperty("startMatchButton").objectReferenceValue = startMatchBtn;
            so.FindProperty("startMatchButtonLabel").objectReferenceValue = startMatchBtnTxt;
            so.FindProperty("hostedGamesDropdown").objectReferenceValue = hostedGamesDropdown;
            so.FindProperty("joinSelectedHostButton").objectReferenceValue = joinSelectedBtn;
            so.FindProperty("refreshHostsButton").objectReferenceValue = refreshHostsBtn;
            so.FindProperty("discoveredServerButton").objectReferenceValue = null;
            so.FindProperty("discoveredServerButtonLabel").objectReferenceValue = null;
            so.FindProperty("matchHistoryLabel").objectReferenceValue = historyText;
            so.FindProperty("joinIpInput").objectReferenceValue = ipInput;
            so.FindProperty("playerNameInput").objectReferenceValue = nameInput;
            so.FindProperty("modeButton").objectReferenceValue = modeBtn;
            so.FindProperty("modeButtonLabel").objectReferenceValue = modeBtnTxt;
            so.FindProperty("switchTeamButton").objectReferenceValue = switchTeamBtn;
            so.FindProperty("mouseSensSlider").objectReferenceValue = mouseSensSlider;
            so.FindProperty("adsSensSlider").objectReferenceValue = adsSensSlider;
            so.FindProperty("masterVolSlider").objectReferenceValue = masterVolSlider;
            so.FindProperty("musicVolSlider").objectReferenceValue = musicVolSlider;
            so.FindProperty("sensValueLabel").objectReferenceValue = sensValLabel;
            so.FindProperty("adsSensValueLabel").objectReferenceValue = adsValLabel;
            so.FindProperty("masterVolValueLabel").objectReferenceValue = masterValLabel;
            so.FindProperty("musicVolValueLabel").objectReferenceValue = musicValLabel;
            so.FindProperty("defaultViewBtnLabel").objectReferenceValue = defaultViewTxt;
            so.FindProperty("invertYBtnLabel").objectReferenceValue = invertYTxt;
            so.FindProperty("qualityBtnLabel").objectReferenceValue = qualityTxt;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static GameObject CreateAnchoredBox(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private static Text CreateAnchoredLabel(Transform parent, Font font, string content, Vector2 anchorMin, Vector2 anchorMax, int fontSize, TextAnchor alignment)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Text txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.alignment = alignment;
            txt.color = Color.white;
            txt.text = content;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 11;
            txt.resizeTextMaxSize = fontSize;
            return txt;
        }

        private static Button CreateAnchoredButton(
            Transform parent,
            Font font,
            string label,
            Vector2 anchorMin,
            Vector2 anchorMax,
            UnityAction onClick,
            Color color,
            int fontSize = 18,
            Color? borderColor = null)
        {
            var go = new GameObject($"Btn_{label}");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.color = color;
            AddBorderOutline(go, borderColor ?? new Color(1f, 1f, 1f, 0.18f));
            Button btn = go.AddComponent<Button>();
            if (onClick != null)
                UnityEventTools.AddPersistentListener(btn.onClick, onClick);

            Text txt = CreateAnchoredLabel(go.transform, font, label, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), fontSize, TextAnchor.MiddleCenter);
            txt.color = Color.white;
            Shadow sh = txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.65f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return btn;
        }

        private static void AddBorderOutline(GameObject go, Color borderColor)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(2f, -2f);
        }

        private static void CreateAccentStripe(Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            var go = new GameObject("AccentStripe");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static InputField CreateAnchoredInputField(Transform parent, Font font, string placeholder, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject("InputField");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image bg = go.AddComponent<Image>();
            bg.color = new Color(0.055f, 0.08f, 0.17f, 1f);
            AddBorderOutline(go, new Color(0.16f, 0.62f, 0.96f, 0.72f));
            InputField field = go.AddComponent<InputField>();

            Text text = CreateAnchoredLabel(go.transform, font, placeholder, new Vector2(0.06f, 0.1f), new Vector2(0.94f, 0.9f), 20, TextAnchor.MiddleCenter);
            field.textComponent = text;
            field.text = placeholder;
            return field;
        }

        private static Dropdown CreateAnchoredDropdown(Transform parent, Font font, string initialOption, Vector2 anchorMin, Vector2 anchorMax)
        {
            var root = new GameObject("HostedGamesDropdown");
            root.transform.SetParent(parent, false);
            RectTransform rt = root.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image rootBg = root.AddComponent<Image>();
            rootBg.color = new Color(0.055f, 0.085f, 0.18f, 0.98f);
            AddBorderOutline(root, new Color(0.18f, 0.78f, 0.98f, 0.82f));

            Dropdown dd = root.AddComponent<Dropdown>();
            dd.targetGraphic = rootBg;

            Text caption = CreateAnchoredLabel(root.transform, font, initialOption, new Vector2(0.03f, 0.08f), new Vector2(0.90f, 0.92f), 14, TextAnchor.MiddleLeft);
            caption.color = new Color(0.84f, 0.95f, 1f);
            dd.captionText = caption;

            Text arrow = CreateAnchoredLabel(root.transform, font, "▼", new Vector2(0.90f, 0.10f), new Vector2(0.98f, 0.90f), 14, TextAnchor.MiddleCenter);
            arrow.color = new Color(0.28f, 0.90f, 1f);
            arrow.raycastTarget = false;

            // Dropdown Template (Popup list)
            var templateGo = new GameObject("Template");
            templateGo.transform.SetParent(root.transform, false);
            RectTransform tplRt = templateGo.AddComponent<RectTransform>();
            tplRt.anchorMin = new Vector2(0f, 0f);
            tplRt.anchorMax = new Vector2(1f, 0f);
            tplRt.pivot = new Vector2(0.5f, 1f);
            tplRt.anchoredPosition = new Vector2(0f, -2f);
            tplRt.sizeDelta = new Vector2(0f, 180f);
            Image tplImg = templateGo.AddComponent<Image>();
            tplImg.color = new Color(0.04f, 0.06f, 0.14f, 0.98f);
            AddBorderOutline(templateGo, new Color(0.22f, 0.84f, 1f, 0.90f));
            ScrollRect sr = templateGo.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(templateGo.transform, false);
            RectTransform vpRt = viewportGo.AddComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(2f, 2f);
            vpRt.offsetMax = new Vector2(-2f, -2f);
            viewportGo.AddComponent<RectMask2D>();
            sr.viewport = vpRt;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            RectTransform contentRt = contentGo.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.sizeDelta = new Vector2(0f, 34f);
            sr.content = contentRt;

            var itemGo = new GameObject("Item");
            itemGo.transform.SetParent(contentGo.transform, false);
            RectTransform itemRt = itemGo.AddComponent<RectTransform>();
            itemRt.anchorMin = new Vector2(0f, 0.5f);
            itemRt.anchorMax = new Vector2(1f, 0.5f);
            itemRt.sizeDelta = new Vector2(0f, 34f);
            Toggle itemToggle = itemGo.AddComponent<Toggle>();

            var itemBgGo = new GameObject("Item Background");
            itemBgGo.transform.SetParent(itemGo.transform, false);
            RectTransform ibRt = itemBgGo.AddComponent<RectTransform>();
            ibRt.anchorMin = Vector2.zero;
            ibRt.anchorMax = Vector2.one;
            ibRt.offsetMin = Vector2.zero;
            ibRt.offsetMax = Vector2.zero;
            Image itemBg = itemBgGo.AddComponent<Image>();
            itemBg.color = new Color(0.08f, 0.14f, 0.28f, 0.95f);

            var itemCheckGo = new GameObject("Item Checkmark");
            itemCheckGo.transform.SetParent(itemGo.transform, false);
            RectTransform icRt = itemCheckGo.AddComponent<RectTransform>();
            icRt.anchorMin = new Vector2(0.01f, 0.25f);
            icRt.anchorMax = new Vector2(0.045f, 0.75f);
            icRt.offsetMin = Vector2.zero;
            icRt.offsetMax = Vector2.zero;
            Image itemCheck = itemCheckGo.AddComponent<Image>();
            itemCheck.color = new Color(0.24f, 0.92f, 1f, 1f);

            Text itemLabel = CreateAnchoredLabel(itemGo.transform, font, "Hosted Server", new Vector2(0.06f, 0.05f), new Vector2(0.98f, 0.95f), 14, TextAnchor.MiddleLeft);
            itemLabel.color = Color.white;

            itemToggle.targetGraphic = itemBg;
            itemToggle.graphic = itemCheck;
            itemToggle.isOn = true;

            dd.template = tplRt;
            dd.itemText = itemLabel;
            dd.options = new List<Dropdown.OptionData> { new Dropdown.OptionData(initialOption) };
            templateGo.SetActive(false);
            return dd;
        }

        private static Slider CreateAnchoredSlider(
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            float minValue,
            float maxValue,
            float defaultValue)
        {
            var root = new GameObject("Slider");
            root.transform.SetParent(parent, false);
            RectTransform rt = root.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(root.transform, false);
            RectTransform bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.28f);
            bgRt.anchorMax = new Vector2(1f, 0.72f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0.08f, 0.12f, 0.24f, 1f);

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(root.transform, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.28f);
            faRt.anchorMax = new Vector2(1f, 0.72f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            RectTransform fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.color = new Color(0.16f, 0.84f, 1f, 0.95f);

            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(root.transform, false);
            RectTransform haRt = handleArea.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(handleArea.transform, false);
            RectTransform hRt = handleGo.AddComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(18f, 0f);
            Image handleImg = handleGo.AddComponent<Image>();
            handleImg.color = new Color(0.95f, 0.98f, 1f, 1f);

            Slider slider = root.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = hRt;
            slider.targetGraphic = handleImg;
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.value = defaultValue;
            return slider;
        }

        private static void CreateTopLeftLogoBadge(Transform parent, Font font, Sprite logoSprite, Vector2 anchorMin, Vector2 anchorMax)
        {
            GameObject container = CreateAnchoredBox(parent, "BrandLogoBadge", anchorMin, anchorMax, new Color(0f, 0f, 0f, 0f));
            container.GetComponent<Image>().raycastTarget = false;

            if (logoSprite != null)
            {
                GameObject iconGo = new GameObject("BrandLogoGraphic");
                iconGo.transform.SetParent(container.transform, false);
                RectTransform irt = iconGo.AddComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.02f, 0.04f);
                irt.anchorMax = new Vector2(0.98f, 0.96f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                Image iconImg = iconGo.AddComponent<Image>();
                iconImg.sprite = logoSprite;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }
            else
            {
                Text title = CreateAnchoredLabel(container.transform, font, "6-ARENA", new Vector2(0.04f, 0.12f), new Vector2(0.96f, 0.88f), 30, TextAnchor.MiddleLeft);
                title.color = new Color(0.28f, 0.90f, 1f);
                title.fontStyle = FontStyle.Bold;
            }
        }

        private static void CreateHangarPillar(Transform parent, Shader litShader, Shader unlitShader, string name, Vector3 pos, Color glowColor)
        {
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pillar.name = name;
            pillar.transform.SetParent(parent, false);
            pillar.transform.position = pos;
            pillar.transform.localScale = new Vector3(0.34f, 3.8f, 0.42f);
            Renderer r = pillar.GetComponent<Renderer>();
            if (r != null)
                r.sharedMaterial = new Material(litShader) { color = new Color(0.08f, 0.11f, 0.16f, 1f) };

            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = name + "_Neon";
            strip.transform.SetParent(pillar.transform, false);
            strip.transform.localPosition = new Vector3(0f, 0f, 0.52f);
            strip.transform.localScale = new Vector3(0.22f, 0.88f, 0.08f);
            Renderer sr = strip.GetComponent<Renderer>();
            if (sr != null && unlitShader != null)
            {
                Material gm = new Material(unlitShader);
                gm.color = glowColor;
                if (gm.HasProperty("_BaseColor"))
                    gm.SetColor("_BaseColor", glowColor);
                sr.sharedMaterial = gm;
            }
        }

        private static void EnsureLobbyArtAssets(out Sprite logoSprite, out Texture2D skyBackdropTex)
        {
            DirectoryEnsure("Assets/6Arena/Art");
            DirectoryEnsure(UiArtFolder);

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string logoFullPath = Path.Combine(projectRoot, LogoSpritePath.Replace('/', Path.DirectorySeparatorChar));
            string bgFullPath = Path.Combine(projectRoot, BackdropTexturePath.Replace('/', Path.DirectorySeparatorChar));

            // 1. Preserve custom 6-ARENA brand logo if present; generate cyber cyan/violet emblem only as fallback
            if (!File.Exists(logoFullPath))
            {
                Texture2D logoTex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
                for (int y = 0; y < 256; y++)
                {
                    for (int x = 0; x < 256; x++)
                    {
                        float nx = (x - 127.5f) / 110f;
                        float ny = (y - 127.5f) / 110f;
                        float hexDist = Mathf.Max(Mathf.Abs(nx) * 0.866f + Mathf.Abs(ny) * 0.5f, Mathf.Abs(ny));
                        float rad = Mathf.Sqrt(nx * nx + ny * ny);
                        Color col = new Color(0f, 0f, 0f, 0f);

                        if (hexDist <= 0.96f)
                        {
                            if (hexDist >= 0.83f)
                                col = nx < 0f ? new Color(0.61f, 0.24f, 1f, 1f) : new Color(0.11f, 0.83f, 1f, 1f);
                            else
                                col = new Color(0.035f, 0.05f, 0.11f, 0.96f);

                            if (Mathf.Abs(rad - 0.44f) < 0.055f)
                                col = new Color(0.14f, 0.86f, 1f, 1f);
                            if ((Mathf.Abs(nx) < 0.055f && Mathf.Abs(ny) > 0.18f && Mathf.Abs(ny) < 0.62f)
                                || (Mathf.Abs(ny) < 0.055f && Mathf.Abs(nx) > 0.18f && Mathf.Abs(nx) < 0.62f))
                                col = new Color(0.28f, 0.92f, 1f, 1f);
                            if (rad <= 0.10f)
                                col = Color.white;
                        }
                        logoTex.SetPixel(x, y, col);
                    }
                }
                logoTex.Apply();
                File.WriteAllBytes(logoFullPath, logoTex.EncodeToPNG());
                Object.DestroyImmediate(logoTex);
            }

            // 2. Preserve custom cyber-hex backdrop if present; fallback matches dark navy + cyan/violet theme
            if (!File.Exists(bgFullPath))
            {
                const int w = 1024;
                const int h = 512;
                Texture2D bgTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                {
                    float v = y / (float)(h - 1);
                    for (int x = 0; x < w; x++)
                    {
                        float u = x / (float)(w - 1);
                        Color sky = Color.Lerp(new Color(0.04f, 0.055f, 0.12f), new Color(0.025f, 0.032f, 0.075f), Mathf.Pow(v, 0.7f));
                        float leftCyan = Mathf.Exp(-(Mathf.Pow((u - 0.20f) / 0.25f, 2f) + Mathf.Pow((v - 0.45f) / 0.35f, 2f)));
                        float rightViolet = Mathf.Exp(-(Mathf.Pow((u - 0.80f) / 0.25f, 2f) + Mathf.Pow((v - 0.50f) / 0.35f, 2f)));
                        sky += new Color(0.02f, 0.16f, 0.24f, 0f) * leftCyan;
                        sky += new Color(0.14f, 0.04f, 0.26f, 0f) * rightViolet;
                        sky.a = 1f;
                        bgTex.SetPixel(x, y, sky);
                    }
                }
                bgTex.Apply();
                File.WriteAllBytes(bgFullPath, bgTex.EncodeToPNG());
                Object.DestroyImmediate(bgTex);
            }

            AssetDatabase.ImportAsset(LogoSpritePath, ImportAssetOptions.ForceUpdate);
            TextureImporter logoImp = AssetImporter.GetAtPath(LogoSpritePath) as TextureImporter;
            if (logoImp != null && (logoImp.textureType != TextureImporterType.Sprite
                || logoImp.spriteImportMode != SpriteImportMode.Single
                || !logoImp.alphaIsTransparency
                || logoImp.mipmapEnabled))
            {
                logoImp.textureType = TextureImporterType.Sprite;
                logoImp.spriteImportMode = SpriteImportMode.Single;
                logoImp.alphaIsTransparency = true;
                logoImp.mipmapEnabled = false;
                logoImp.SaveAndReimport();
            }

            AssetDatabase.ImportAsset(BackdropTexturePath, ImportAssetOptions.ForceUpdate);
            TextureImporter bgImp = AssetImporter.GetAtPath(BackdropTexturePath) as TextureImporter;
            if (bgImp != null && (bgImp.wrapMode != TextureWrapMode.Clamp
                || bgImp.npotScale != TextureImporterNPOTScale.None
                || bgImp.mipmapEnabled))
            {
                bgImp.wrapMode = TextureWrapMode.Clamp;
                bgImp.npotScale = TextureImporterNPOTScale.None;
                bgImp.mipmapEnabled = false;
                bgImp.SaveAndReimport();
            }

            logoSprite = AssetDatabase.LoadAssetAtPath<Sprite>(LogoSpritePath);
            skyBackdropTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BackdropTexturePath);
        }

        private static void WireArrayProperty<T>(Component target, string propertyName, T[] items) where T : Object
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null && items != null)
            {
                prop.arraySize = items.Length;
                for (int i = 0; i < items.Length; i++)
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void AssignObject(Component target, string propertyName, Object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void EnsureBuildSettingsOrder()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(BattlefieldScenePath, true)
            };
        }

        private static void DirectoryEnsure(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            int sep = path.LastIndexOf('/');
            DirectoryEnsure(path.Substring(0, sep));
            AssetDatabase.CreateFolder(path.Substring(0, sep), path.Substring(sep + 1));
        }
    }
}
