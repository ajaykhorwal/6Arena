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
    /// Builds MainMenu.unity with complete interactive uGUI panels, creates default Battle Royale
    /// LootItemSO + WorldLootPickup prefab assets, and equips Battlefield.unity with all managers.
    /// </summary>
    public static class BattleRoyaleSceneSetup
    {
        private const string MainMenuScenePath = "Assets/6Arena/Scenes/MainMenu/MainMenu.unity";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string LootFolder = "Assets/6Arena/Settings/Loot";
        private const string GameplayPrefabsFolder = "Assets/6Arena/Prefabs/Gameplay";
        private const string LootPrefabPath = GameplayPrefabsFolder + "/WorldLootPickup.prefab";

        [MenuItem("6Arena/Setup/3. Build MainMenu & Weapon/Loot Assets")]
        public static void BuildScenesAndManagers()
        {
            WeaponCatalogAssetGenerator.CreateAllWeaponAssets();
            CreateLootAssets();
            CreateOrReuseLootPrefab();

            EnsureMainMenuScene();
            EnsureBuildSettingsOrder();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[6Arena] MainMenu UI and Weapon/Loot assets configured without modifying map scenes.");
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
                CreateLoot("Loot_SMG.asset", l => { l.itemId = "weapon_smg"; l.displayName = "KR-9 SMG"; l.itemType = LootItemType.Weapon; l.rarity = LootRarity.Uncommon; l.weight = 0; l.weaponStats = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/SMG_Vector9.asset"); }),
                CreateLoot("Loot_Sniper.asset", l => { l.itemId = "weapon_sniper"; l.displayName = "AX-50 Sniper"; l.itemType = LootItemType.Weapon; l.rarity = LootRarity.Legendary; l.weight = 0; l.weaponStats = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>("Assets/6Arena/Settings/Weapons/Sniper_AX50.asset"); }),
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
            WorldLootPickup pickup = go.AddComponent<WorldLootPickup>();
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, LootPrefabPath);
            Object.DestroyImmediate(go);
            return saved.GetComponent<WorldLootPickup>();
        }

        private static void EnsureMainMenuScene()
        {
            DirectoryEnsure("Assets/6Arena/Scenes/MainMenu");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            GameObject coreRoot = new GameObject("SixArena_CoreSystems");
            NetworkManager nm = coreRoot.AddComponent<NetworkManager>();
            UnityTransport utp = coreRoot.AddComponent<UnityTransport>();
            nm.NetworkConfig.NetworkTransport = utp;
            coreRoot.AddComponent<NetworkSessionManager>();
            coreRoot.AddComponent<GameManager>();
            coreRoot.AddComponent<AudioManager>();
            coreRoot.AddComponent<ObjectPoolService>();

            GameObject lobbyObj = new GameObject("LobbyManager");
            lobbyObj.AddComponent<NetworkObject>();
            lobbyObj.AddComponent<LobbyManager>();

            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            GameObject canvasObj = new GameObject("MainMenuCanvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasObj.AddComponent<GraphicRaycaster>();

            MainMenuController menu = canvasObj.AddComponent<MainMenuController>();
            BuildMainMenuPanels(canvasObj.transform, menu);

            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        }

        private static void BuildMainMenuPanels(Transform canvasRoot, MainMenuController menu)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject home = CreatePanel(canvasRoot, "HomePanel");
            CreateLabel(home.transform, font, "6ARENA BATTLE ROYALE", new Vector2(0f, 220f), 44);
            Text selectedLabel = CreateLabel(home.transform, font, "Selected Character: Soldier (#1/10)", new Vector2(0f, 150f), 22);
            CreateButton(home.transform, font, "PLAY / LOBBY", new Vector2(0f, 80f), menu.OnPlayClicked);
            CreateButton(home.transform, font, "CHARACTERS (10)", new Vector2(0f, 20f), menu.OnCharacterSelectClicked);
            CreateButton(home.transform, font, "MATCH HISTORY", new Vector2(0f, -40f), menu.OnMatchHistoryClicked);
            CreateButton(home.transform, font, "PROFILE & SETTINGS", new Vector2(0f, -100f), menu.OnProfileClicked);
            CreateButton(home.transform, font, "EXIT", new Vector2(0f, -160f), menu.OnExitClicked);

            GameObject lobby = CreatePanel(canvasRoot, "LobbyPanel");
            CreateLabel(lobby.transform, font, "MULTIPLAYER LOBBY", new Vector2(0f, 240f), 36);
            Text lobbyPlayers = CreateLabel(lobby.transform, font, "Connected Players...", new Vector2(0f, 110f), 20);
            Text lobbyStatus = CreateLabel(lobby.transform, font, "Host or Join a Room", new Vector2(0f, 20f), 18);
            InputField ipInput = CreateInputField(lobby.transform, font, "127.0.0.1", new Vector2(0f, -40f));
            CreateButton(lobby.transform, font, "CREATE ROOM (HOST)", new Vector2(-170f, -110f), menu.OnCreateRoomClicked);
            CreateButton(lobby.transform, font, "JOIN ROOM", new Vector2(170f, -110f), menu.OnJoinRoomClicked);
            CreateButton(lobby.transform, font, "QUICK MATCH (LAN)", new Vector2(-170f, -170f), menu.OnQuickMatchClicked);
            CreateButton(lobby.transform, font, "READY / UNREADY", new Vector2(170f, -170f), menu.OnToggleReadyClicked);
            CreateButton(lobby.transform, font, "START MATCH (HOST)", new Vector2(-170f, -230f), menu.OnStartMatchClicked);
            CreateButton(lobby.transform, font, "BACK", new Vector2(170f, -230f), menu.OnBackHomeClicked);

            GameObject charPanel = CreatePanel(canvasRoot, "CharacterSelectPanel");
            CreateLabel(charPanel.transform, font, "SELECT YOUR FIGHTER (10 REALISTIC CHARACTERS)", new Vector2(0f, 260f), 30);
            for (int i = 0; i < GameManager.CharacterNames.Length; i++)
            {
                float col = (i % 2 == 0) ? -175f : 175f;
                float row = 170f - (i / 2) * 65f;
                Button charBtn = CreateButton(charPanel.transform, font, $"{i + 1}. {GameManager.CharacterNames[i]}", new Vector2(col, row), null);
                UnityEventTools.AddIntPersistentListener(charBtn.onClick, menu.OnSelectCharacter, i);
            }
            CreateButton(charPanel.transform, font, "BACK", new Vector2(0f, -230f), menu.OnBackHomeClicked);

            GameObject profilePanel = CreatePanel(canvasRoot, "ProfilePanel");
            CreateLabel(profilePanel.transform, font, "PLAYER PROFILE", new Vector2(0f, 180f), 34);
            InputField nameInput = CreateInputField(profilePanel.transform, font, "Operator", new Vector2(0f, 60f));
            CreateButton(profilePanel.transform, font, "SAVE NAME", new Vector2(0f, -20f), menu.OnSaveProfileName);
            CreateButton(profilePanel.transform, font, "BACK", new Vector2(0f, -100f), menu.OnBackHomeClicked);

            GameObject historyPanel = CreatePanel(canvasRoot, "MatchHistoryPanel");
            CreateLabel(historyPanel.transform, font, "MATCH HISTORY", new Vector2(0f, 220f), 34);
            Text historyText = CreateLabel(historyPanel.transform, font, "No matches played yet.", new Vector2(0f, 30f), 20);
            CreateButton(historyPanel.transform, font, "BACK", new Vector2(0f, -200f), menu.OnBackHomeClicked);

            SerializedObject so = new SerializedObject(menu);
            so.FindProperty("homePanel").objectReferenceValue = home;
            so.FindProperty("lobbyPanel").objectReferenceValue = lobby;
            so.FindProperty("characterSelectPanel").objectReferenceValue = charPanel;
            so.FindProperty("profilePanel").objectReferenceValue = profilePanel;
            so.FindProperty("matchHistoryPanel").objectReferenceValue = historyPanel;
            so.FindProperty("selectedCharacterLabel").objectReferenceValue = selectedLabel;
            so.FindProperty("lobbyPlayersLabel").objectReferenceValue = lobbyPlayers;
            so.FindProperty("lobbyStatusLabel").objectReferenceValue = lobbyStatus;
            so.FindProperty("matchHistoryLabel").objectReferenceValue = historyText;
            so.FindProperty("joinIpInput").objectReferenceValue = ipInput;
            so.FindProperty("playerNameInput").objectReferenceValue = nameInput;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject CreatePanel(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.06f, 0.08f, 0.11f, 0.92f);
            return go;
        }

        private static Text CreateLabel(Transform parent, Font font, string content, Vector2 anchoredPos, int fontSize)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(900f, 180f);
            Text txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.text = content;
            return txt;
        }

        private static Button CreateButton(Transform parent, Font font, string label, Vector2 anchoredPos, UnityAction onClick)
        {
            var go = new GameObject($"Btn_{label}");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(300f, 48f);

            Image img = go.AddComponent<Image>();
            img.color = new Color(0.18f, 0.36f, 0.56f, 1f);
            Button btn = go.AddComponent<Button>();
            if (onClick != null)
                UnityEventTools.AddPersistentListener(btn.onClick, onClick);

            Text txt = CreateLabel(go.transform, font, label, Vector2.zero, 20);
            txt.rectTransform.sizeDelta = new Vector2(280f, 44f);
            return btn;
        }

        private static InputField CreateInputField(Transform parent, Font font, string placeholder, Vector2 anchoredPos)
        {
            var go = new GameObject("InputField");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(320f, 44f);

            Image bg = go.AddComponent<Image>();
            bg.color = new Color(0.15f, 0.18f, 0.22f, 1f);
            InputField field = go.AddComponent<InputField>();

            Text text = CreateLabel(go.transform, font, placeholder, Vector2.zero, 20);
            text.rectTransform.sizeDelta = new Vector2(300f, 40f);
            field.textComponent = text;
            field.text = placeholder;
            return field;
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
