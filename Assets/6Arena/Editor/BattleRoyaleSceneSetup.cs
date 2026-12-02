using System.Collections.Generic;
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
        private const string AutoMenuSessionKey = "SixArena_MainMenu_Auto_v4";
        private const string AutoMenuDonePrefKey = "SixArena_MainMenu_Done_v4";
        private const string MainMenuScenePath = "Assets/6Arena/Scenes/MainMenu/MainMenu.unity";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string CharacterTestScenePath = "Assets/6Arena/Scenes/Training/CharacterTest.unity";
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
                    mainCam.backgroundColor = new Color(0.14f, 0.21f, 0.32f, 1f);
                    mainCam.clearFlags = CameraClearFlags.SolidColor;
                }

                // Studio Showcase Stage + Lit Arena Floor + Gold Ring Pedestal + Key/Rim Lights
                GameObject stage = new GameObject("ShowcaseStage");
                Shader urp = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "ArenaStageFloor";
                floor.transform.SetParent(stage.transform, false);
                floor.transform.position = new Vector3(0f, -0.14f, 0f);
                floor.transform.localScale = new Vector3(14f, 0.1f, 14f);
                Renderer floorRenderer = floor.GetComponent<Renderer>();
                if (floorRenderer != null)
                    floorRenderer.sharedMaterial = new Material(urp) { color = new Color(0.16f, 0.22f, 0.30f, 1f) };

                GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pedestal.name = "Pedestal";
                pedestal.transform.SetParent(stage.transform, false);
                pedestal.transform.position = new Vector3(0f, -0.05f, 0f);
                pedestal.transform.localScale = new Vector3(1.45f, 0.05f, 1.45f);
                Renderer pedRenderer = pedestal.GetComponent<Renderer>();
                if (pedRenderer != null)
                    pedRenderer.sharedMaterial = new Material(urp) { color = new Color(0.11f, 0.15f, 0.22f, 1f) };

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "PedestalGoldRing";
                ring.transform.SetParent(pedestal.transform, false);
                ring.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                ring.transform.localScale = new Vector3(1.12f, 0.35f, 1.12f);
                Renderer ringRenderer = ring.GetComponent<Renderer>();
                if (ringRenderer != null)
                    ringRenderer.sharedMaterial = new Material(urp) { color = new Color(0.90f, 0.64f, 0.14f, 1f) };

                GameObject fillLightGo = new GameObject("ShowcaseFrontFillLight");
                fillLightGo.transform.SetParent(stage.transform, false);
                fillLightGo.transform.position = new Vector3(1.4f, 2.0f, 2.8f);
                Light fill = fillLightGo.AddComponent<Light>();
                fill.type = LightType.Point;
                fill.range = 12f;
                fill.intensity = 14f;
                fill.color = new Color(1f, 0.96f, 0.90f, 1f);

                GameObject rimLightGo = new GameObject("ShowcaseRimLight");
                rimLightGo.transform.SetParent(stage.transform, false);
                rimLightGo.transform.position = new Vector3(-1.5f, 2.3f, -1.6f);
                Light rim = rimLightGo.AddComponent<Light>();
                rim.type = LightType.Point;
                rim.range = 10f;
                rim.intensity = 16f;
                rim.color = new Color(0.35f, 0.80f, 1f, 1f);

                GameObject previewPivot = new GameObject("PreviewStagePivot");
                previewPivot.transform.SetParent(stage.transform, false);
                previewPivot.transform.localPosition = Vector3.zero;
                previewPivot.transform.localRotation = Quaternion.Euler(0f, 165f, 0f);

                GameObject weaponPivot = new GameObject("WeaponShowcasePivot");
                weaponPivot.transform.SetParent(stage.transform, false);
                weaponPivot.transform.localPosition = new Vector3(0f, 1.04f, 0.35f);
                weaponPivot.transform.localRotation = Quaternion.Euler(5f, 70f, 0f);

                // Core Systems (NetworkManager + Session + GameManager + Audio + Pool)
                GameObject coreRoot = new GameObject("SixArena_CoreSystems");
                NetworkManager nm = coreRoot.AddComponent<NetworkManager>();
                UnityTransport utp = coreRoot.AddComponent<UnityTransport>();
                nm.NetworkConfig.NetworkTransport = utp;
                nm.NetworkConfig.EnableSceneManagement = true;

                RegisterNetworkPrefabs(nm, charPrefabs, lootPickup != null ? lootPickup.gameObject : null, matchSystemsPrefab != null ? matchSystemsPrefab.gameObject : null);

                NetworkSessionManager sessionMgr = coreRoot.AddComponent<NetworkSessionManager>();
                GameManager gameMgr = coreRoot.AddComponent<GameManager>();
                coreRoot.AddComponent<AudioManager>();
                coreRoot.AddComponent<ObjectPoolService>();

                GameObject lobbyObj = new GameObject("SixArena_LobbyManager");
                lobbyObj.AddComponent<NetworkObject>();
                lobbyObj.AddComponent<LobbyManager>();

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
                    weaponCatalog);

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
            WeaponStatsSO[] weaponCatalog)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // ─── SCREEN 1: FREE FIRE / BGMI 3D CHARACTER SHOWCASE (10 FIGHTERS) ───────
            GameObject charPanel = CreatePanel(canvasRoot, "CharacterSelectPanel", new Color(0f, 0f, 0f, 0f));

            GameObject charTopBar = CreateAnchoredBox(charPanel.transform, "CharTopBar", new Vector2(0f, 0.85f), new Vector2(1f, 1f), new Color(0.04f, 0.07f, 0.11f, 0.88f));
            Text brandTag = CreateAnchoredLabel(charTopBar.transform, font, "6ARENA • FIGHTER LOBBY", new Vector2(0.02f, 0.15f), new Vector2(0.24f, 0.85f), 22, TextAnchor.MiddleLeft);
            brandTag.color = new Color(0.95f, 0.72f, 0.18f);

            Text selectedLabel = CreateAnchoredLabel(charTopBar.transform, font, "VIKRAM • TACTICAL COMMANDO [1 / 10]", new Vector2(0.24f, 0.45f), new Vector2(0.76f, 0.94f), 28, TextAnchor.MiddleCenter);
            selectedLabel.color = new Color(0.96f, 0.78f, 0.22f);
            Text roleLabel = CreateAnchoredLabel(charTopBar.transform, font, "Balanced frontline operative.", new Vector2(0.22f, 0.05f), new Vector2(0.78f, 0.45f), 17, TextAnchor.MiddleCenter);
            roleLabel.color = new Color(0.78f, 0.90f, 0.98f);

            CreateAnchoredButton(charTopBar.transform, font, "PROFILE", new Vector2(0.79f, 0.20f), new Vector2(0.88f, 0.80f), menu.OnProfileClicked, new Color(0.14f, 0.21f, 0.30f, 0.96f), 17);
            CreateAnchoredButton(charTopBar.transform, font, "HISTORY", new Vector2(0.89f, 0.20f), new Vector2(0.98f, 0.80f), menu.OnMatchHistoryClicked, new Color(0.14f, 0.21f, 0.30f, 0.96f), 17);

            // Big Left / Right Next-Prev Arrows around center 3D character
            CreateAnchoredButton(charPanel.transform, font, "<  PREV", new Vector2(0.03f, 0.44f), new Vector2(0.12f, 0.56f), menu.OnPrevCharacterClicked, new Color(0.10f, 0.15f, 0.23f, 0.88f), 22);
            CreateAnchoredButton(charPanel.transform, font, "NEXT  >", new Vector2(0.88f, 0.44f), new Vector2(0.97f, 0.56f), menu.OnNextCharacterClicked, new Color(0.10f, 0.15f, 0.23f, 0.88f), 22);

            // Bottom Strip showing ALL 10 characters cleanly + Confirm CTA
            GameObject charBottomStrip = CreateAnchoredBox(charPanel.transform, "CharBottomStrip", new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.24f), new Color(0.04f, 0.06f, 0.10f, 0.86f));
            var charBtns = new Button[GameManager.CharacterNames.Length];
            for (int i = 0; i < GameManager.CharacterNames.Length; i++)
            {
                float x0 = 0.01f + i * 0.098f;
                float x1 = x0 + 0.092f;
                string label = $"#{i + 1}\n{GameManager.GetCharacterDisplayName(i)}";
                Button btn = CreateAnchoredButton(charBottomStrip.transform, font, label, new Vector2(x0, 0.44f), new Vector2(x1, 0.92f), null, new Color(0.11f, 0.16f, 0.24f, 0.94f), 16);
                UnityEventTools.AddIntPersistentListener(btn.onClick, menu.OnSelectCharacter, i);
                charBtns[i] = btn;
            }
            CreateAnchoredButton(charBottomStrip.transform, font, "SELECT FIGHTER & CHOOSE 2 GUNS  ->", new Vector2(0.32f, 0.06f), new Vector2(0.68f, 0.38f), menu.OnGoToWeaponLoadout, new Color(0.14f, 0.58f, 0.30f, 1f), 21);

            // ─── SCREEN 2: FREE FIRE / BGMI 3D GUN ARMORY (2 GUNS OUT OF 4) ─────────────
            GameObject loadoutPanel = CreatePanel(canvasRoot, "WeaponLoadoutPanel", new Color(0f, 0f, 0f, 0f));

            GameObject gunTopBar = CreateAnchoredBox(loadoutPanel.transform, "GunTopBar", new Vector2(0f, 0.82f), new Vector2(1f, 1f), new Color(0.04f, 0.07f, 0.11f, 0.90f));
            Text inspectedTitle = CreateAnchoredLabel(gunTopBar.transform, font, "AKM  [1 / 4]  •  SLOT 1: PRIMARY", new Vector2(0.08f, 0.54f), new Vector2(0.92f, 0.95f), 29, TextAnchor.MiddleCenter);
            inspectedTitle.color = new Color(0.96f, 0.78f, 0.22f);
            Text inspectedStats = CreateAnchoredLabel(gunTopBar.transform, font, "7.62mm Assault Rifle | DMG: 36 | MAG: 30 | OPTIC: 2x Red-Dot", new Vector2(0.08f, 0.27f), new Vector2(0.92f, 0.54f), 18, TextAnchor.MiddleCenter);
            inspectedStats.color = new Color(0.75f, 0.92f, 1f);
            Text loadoutSummary = CreateAnchoredLabel(gunTopBar.transform, font, "FIGHTER: VIKRAM  |  EQUIPPED (2/2):  [SLOT 1] AKM  +  [SLOT 2] UMP45", new Vector2(0.08f, 0.02f), new Vector2(0.92f, 0.27f), 19, TextAnchor.MiddleCenter);
            loadoutSummary.color = new Color(0.48f, 0.96f, 0.62f);

            // Left / Right Gun Carousel Arrows around center 3D rotating gun
            CreateAnchoredButton(loadoutPanel.transform, font, "<  PREV", new Vector2(0.03f, 0.44f), new Vector2(0.12f, 0.56f), menu.OnPrevWeaponClicked, new Color(0.10f, 0.15f, 0.23f, 0.88f), 22);
            CreateAnchoredButton(loadoutPanel.transform, font, "NEXT  >", new Vector2(0.88f, 0.44f), new Vector2(0.97f, 0.56f), menu.OnNextWeaponClicked, new Color(0.10f, 0.15f, 0.23f, 0.88f), 22);

            // Bottom Armory Strip showing ALL 4 guns + Equip + Next Lobby
            GameObject gunBottomStrip = CreateAnchoredBox(loadoutPanel.transform, "GunBottomStrip", new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.27f), new Color(0.04f, 0.06f, 0.10f, 0.88f));
            Button ak47Btn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 1]  AKM (AK-47)\n36 DMG | 2x Red-Dot", new Vector2(0.01f, 0.44f), new Vector2(0.245f, 0.92f), menu.OnSelectPrimaryAk47, new Color(0.12f, 0.17f, 0.25f, 0.94f), 18);
            Button awmBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 1]  AWM\n105 DMG | 8x Sniper Scope", new Vector2(0.255f, 0.44f), new Vector2(0.495f, 0.92f), menu.OnSelectPrimaryAwm, new Color(0.12f, 0.17f, 0.25f, 0.94f), 18);
            Button umpBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 2]  UMP45\n26 DMG | Holo Tactical SMG", new Vector2(0.505f, 0.44f), new Vector2(0.745f, 0.92f), menu.OnSelectSecondaryUmp, new Color(0.12f, 0.17f, 0.25f, 0.94f), 18);
            Button kattaBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "[SLOT 2]  M1887 KATTA\nDouble-Barrel Heavy Shotgun", new Vector2(0.755f, 0.44f), new Vector2(0.99f, 0.92f), menu.OnSelectSecondaryKatta, new Color(0.12f, 0.17f, 0.25f, 0.94f), 18);

            CreateAnchoredButton(gunBottomStrip.transform, font, "<- CHANGE FIGHTER", new Vector2(0.01f, 0.06f), new Vector2(0.25f, 0.37f), menu.OnGoToCharacterSelect, new Color(0.16f, 0.22f, 0.32f, 0.96f), 19);
            Button equipBtn = CreateAnchoredButton(gunBottomStrip.transform, font, "EQUIP TO SLOT 1", new Vector2(0.30f, 0.06f), new Vector2(0.70f, 0.37f), menu.OnEquipInspectedWeaponClicked, new Color(0.90f, 0.58f, 0.12f, 1f), 20);
            Text equipBtnTxt = equipBtn.GetComponentInChildren<Text>();
            CreateAnchoredButton(gunBottomStrip.transform, font, "NEXT: 6-PLAYER LOBBY  ->", new Vector2(0.75f, 0.06f), new Vector2(0.99f, 0.37f), menu.OnGoToLobby, new Color(0.14f, 0.58f, 0.30f, 1f), 19);

            // ─── SCREEN 3: 6-PLAYER READY LOBBY (3D FIGHTER ON LEFT, SQUAD ON RIGHT) ────
            GameObject lobbyPanel = CreatePanel(canvasRoot, "LobbyPanel", new Color(0f, 0f, 0f, 0f));
            GameObject lobbyCard = CreateAnchoredBox(lobbyPanel.transform, "LobbyRightCard", new Vector2(0.46f, 0.05f), new Vector2(0.98f, 0.95f), new Color(0.04f, 0.07f, 0.11f, 0.92f));

            Text lobbyHeader = CreateAnchoredLabel(lobbyCard.transform, font, "STEP 3/3 • 6-PLAYER MATCH LOBBY (6/6 READY REQUIRED)", new Vector2(0.03f, 0.90f), new Vector2(0.97f, 0.98f), 24, TextAnchor.MiddleCenter);
            lobbyHeader.color = new Color(0.96f, 0.78f, 0.22f);
            Text lobbyLoadoutBanner = CreateAnchoredLabel(lobbyCard.transform, font, "YOUR SQUAD SETUP...", new Vector2(0.03f, 0.83f), new Vector2(0.97f, 0.90f), 19, TextAnchor.MiddleCenter);
            lobbyLoadoutBanner.color = new Color(0.55f, 0.92f, 1f);

            GameObject rosterBox = CreateAnchoredBox(lobbyCard.transform, "RosterBox", new Vector2(0.03f, 0.42f), new Vector2(0.97f, 0.82f), new Color(0.07f, 0.10f, 0.16f, 0.96f));
            Text lobbyPlayers = CreateAnchoredLabel(rosterBox.transform, font, "1. Host / Join to connect...", new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.96f), 19, TextAnchor.MiddleLeft);

            Text lobbyStatus = CreateAnchoredLabel(lobbyCard.transform, font, "Waiting for all 6/6 Players Ready...", new Vector2(0.03f, 0.34f), new Vector2(0.97f, 0.41f), 19, TextAnchor.MiddleCenter);
            lobbyStatus.color = new Color(1f, 0.85f, 0.35f);

            InputField ipInput = CreateAnchoredInputField(lobbyCard.transform, font, "127.0.0.1", new Vector2(0.03f, 0.25f), new Vector2(0.45f, 0.33f));
            Button readyBtn = CreateAnchoredButton(lobbyCard.transform, font, "CLICK READY", new Vector2(0.48f, 0.25f), new Vector2(0.97f, 0.33f), menu.OnToggleReadyClicked, new Color(0.90f, 0.52f, 0.10f, 1f), 21);
            Text readyBtnTxt = readyBtn.GetComponentInChildren<Text>();
            Image readyBtnImg = readyBtn.GetComponent<Image>();

            CreateAnchoredButton(lobbyCard.transform, font, "HOST 6P ROOM", new Vector2(0.03f, 0.14f), new Vector2(0.33f, 0.23f), menu.OnCreateRoomClicked, new Color(0.16f, 0.26f, 0.38f, 0.96f), 18);
            CreateAnchoredButton(lobbyCard.transform, font, "JOIN ROOM (IP)", new Vector2(0.35f, 0.14f), new Vector2(0.65f, 0.23f), menu.OnJoinRoomClicked, new Color(0.16f, 0.26f, 0.38f, 0.96f), 18);
            CreateAnchoredButton(lobbyCard.transform, font, "QUICK LAN", new Vector2(0.67f, 0.14f), new Vector2(0.97f, 0.23f), menu.OnQuickMatchClicked, new Color(0.16f, 0.26f, 0.38f, 0.96f), 18);

            CreateAnchoredButton(lobbyCard.transform, font, "<- FIGHTER", new Vector2(0.03f, 0.03f), new Vector2(0.28f, 0.11f), menu.OnGoToCharacterSelect, new Color(0.14f, 0.20f, 0.29f, 0.96f), 17);
            CreateAnchoredButton(lobbyCard.transform, font, "<- GUNS", new Vector2(0.30f, 0.03f), new Vector2(0.55f, 0.11f), menu.OnGoToWeaponLoadout, new Color(0.14f, 0.20f, 0.29f, 0.96f), 17);
            CreateAnchoredButton(lobbyCard.transform, font, "START MATCH (6/6)", new Vector2(0.57f, 0.03f), new Vector2(0.97f, 0.11f), menu.OnStartMatchClicked, new Color(0.14f, 0.56f, 0.30f, 1f), 18);

            // ─── PROFILE & MATCH HISTORY ────────────────────────────────────────────────
            GameObject profilePanel = CreatePanel(canvasRoot, "ProfilePanel", new Color(0.04f, 0.06f, 0.10f, 0.95f));
            CreateAnchoredLabel(profilePanel.transform, font, "PLAYER PROFILE", new Vector2(0.25f, 0.65f), new Vector2(0.75f, 0.78f), 32, TextAnchor.MiddleCenter);
            InputField nameInput = CreateAnchoredInputField(profilePanel.transform, font, "Operator", new Vector2(0.35f, 0.50f), new Vector2(0.65f, 0.58f));
            CreateAnchoredButton(profilePanel.transform, font, "SAVE NAME", new Vector2(0.38f, 0.38f), new Vector2(0.62f, 0.46f), menu.OnSaveProfileName, new Color(0.14f, 0.56f, 0.30f, 1f), 20);
            CreateAnchoredButton(profilePanel.transform, font, "<- BACK TO LOBBY", new Vector2(0.38f, 0.26f), new Vector2(0.62f, 0.34f), menu.OnGoToCharacterSelect, new Color(0.16f, 0.25f, 0.36f, 0.96f), 20);

            GameObject historyPanel = CreatePanel(canvasRoot, "MatchHistoryPanel", new Color(0.04f, 0.06f, 0.10f, 0.95f));
            CreateAnchoredLabel(historyPanel.transform, font, "MATCH HISTORY", new Vector2(0.20f, 0.72f), new Vector2(0.80f, 0.84f), 32, TextAnchor.MiddleCenter);
            Text historyText = CreateAnchoredLabel(historyPanel.transform, font, "No matches played yet.", new Vector2(0.15f, 0.30f), new Vector2(0.85f, 0.68f), 20, TextAnchor.MiddleCenter);
            CreateAnchoredButton(historyPanel.transform, font, "<- BACK", new Vector2(0.38f, 0.14f), new Vector2(0.62f, 0.22f), menu.OnGoToCharacterSelect, new Color(0.16f, 0.25f, 0.36f, 0.96f), 20);

            // Bind Serialized References cleanly
            SerializedObject so = new SerializedObject(menu);
            so.FindProperty("characterSelectPanel").objectReferenceValue = charPanel;
            so.FindProperty("weaponLoadoutPanel").objectReferenceValue = loadoutPanel;
            so.FindProperty("lobbyPanel").objectReferenceValue = lobbyPanel;
            so.FindProperty("profilePanel").objectReferenceValue = profilePanel;
            so.FindProperty("matchHistoryPanel").objectReferenceValue = historyPanel;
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
            so.FindProperty("lobbyLoadoutBanner").objectReferenceValue = lobbyLoadoutBanner;
            so.FindProperty("lobbyPlayersLabel").objectReferenceValue = lobbyPlayers;
            so.FindProperty("lobbyStatusLabel").objectReferenceValue = lobbyStatus;
            so.FindProperty("readyButtonLabel").objectReferenceValue = readyBtnTxt;
            so.FindProperty("readyButtonBackground").objectReferenceValue = readyBtnImg;
            so.FindProperty("matchHistoryLabel").objectReferenceValue = historyText;
            so.FindProperty("joinIpInput").objectReferenceValue = ipInput;
            so.FindProperty("playerNameInput").objectReferenceValue = nameInput;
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

        private static Button CreateAnchoredButton(Transform parent, Font font, string label, Vector2 anchorMin, Vector2 anchorMax, UnityAction onClick, Color color, int fontSize = 18)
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
            Button btn = go.AddComponent<Button>();
            if (onClick != null)
                UnityEventTools.AddPersistentListener(btn.onClick, onClick);

            Text txt = CreateAnchoredLabel(go.transform, font, label, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), fontSize, TextAnchor.MiddleCenter);
            txt.color = Color.white;
            return btn;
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
            bg.color = new Color(0.13f, 0.17f, 0.24f, 1f);
            InputField field = go.AddComponent<InputField>();

            Text text = CreateAnchoredLabel(go.transform, font, placeholder, new Vector2(0.06f, 0.1f), new Vector2(0.94f, 0.9f), 20, TextAnchor.MiddleCenter);
            field.textComponent = text;
            field.text = placeholder;
            return field;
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
                new EditorBuildSettingsScene(BattlefieldScenePath, true),
                new EditorBuildSettingsScene(CharacterTestScenePath, true)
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
