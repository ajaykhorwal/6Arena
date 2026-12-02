using System.Text;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Multiplayer;
using SixArena.Player;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace SixArena.UI
{
    public enum MainMenuScreen : byte
    {
        CharacterSelect = 0,
        WeaponLoadout = 1,
        Lobby = 2,
        Profile = 3,
        MatchHistory = 4
    }

    /// <summary>
    /// BGMI / Free Fire style 3-step Pre-Match Lobby controller:
    /// 1) 10 Realistic Fighters with full-body 3D showcase, Next/Prev carousel + 10-card tray
    /// 2) 4-Gun 3D Armory Showcase (AKM/AWM + UMP45/M1887 Katta) with Next/Prev + Equip & 4-card strip
    /// 3) 6-Player Ready Lobby (strictly waits until all 6/6 connected players click READY)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [Header("Screen Panels")]
        [SerializeField] private GameObject characterSelectPanel;
        [SerializeField] private GameObject weaponLoadoutPanel;
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private GameObject profilePanel;
        [SerializeField] private GameObject matchHistoryPanel;

        [Header("3D Showcase Stage")]
        [SerializeField] private Transform showcaseStageTransform;
        [SerializeField] private GameObject characterPedestalObject;
        [SerializeField] private Transform previewStagePivot;
        [SerializeField] private Transform weaponShowcasePivot;
        [SerializeField] private GameObject[] previewCharacterPrefabs;
        [SerializeField] private WeaponStatsSO[] previewWeaponStats;

        [Header("Character Select UI")]
        [SerializeField] private Text selectedCharacterLabel;
        [SerializeField] private Text characterRoleLabel;
        [SerializeField] private Button[] characterButtons;

        [Header("Weapon Armory UI")]
        [SerializeField] private Text inspectedWeaponTitleLabel;
        [SerializeField] private Text inspectedWeaponStatsLabel;
        [SerializeField] private Text loadoutSummaryLabel;
        [SerializeField] private Button equipWeaponButton;
        [SerializeField] private Text equipWeaponButtonLabel;
        [SerializeField] private Button ak47Button;
        [SerializeField] private Button awmButton;
        [SerializeField] private Button umpButton;
        [SerializeField] private Button kattaButton;

        [Header("Lobby UI")]
        [SerializeField] private Text lobbyLoadoutBanner;
        [SerializeField] private Text lobbyPlayersLabel;
        [SerializeField] private Text lobbyStatusLabel;
        [SerializeField] private Text readyButtonLabel;
        [SerializeField] private Image readyButtonBackground;
        [SerializeField] private Text matchHistoryLabel;
        [SerializeField] private InputField joinIpInput;
        [SerializeField] private InputField playerNameInput;

        private GameObject activePreviewModel;
        private MenuPreviewPoseRig activePreviewPoseRig;
        private GameObject activeWeaponPreview;
        private int inspectedWeaponIndex;

        private static readonly string[] CharacterBios =
        {
            "Armored exo-trooper built for sustained suppression under fire.",
            "Cybernetic vanguard engineered for rapid telemetry & breach speed.",
            "Silent close-quarters assassin trained for agile flanking runs.",
            "Disciplined armored duelist dominating tight cover battles.",
            "Seasoned special-ops mercenary trusted across high-risk drop zones.",
            "Precision recon scout tuned for sniper positioning & fast rotations.",
            "Resilient street tactician adapted for survival & squad support.",
            "Fearless coastal island raider mastering close-range shotguns.",
            "High-altitude sealed ranger built for harsh outer-zone holds.",
            "Balanced frontline operative built for mid-range rifle firefights."
        };

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            inspectedWeaponIndex = ResolveWeaponIndex(PlayerProfileService.Settings.selectedPrimaryWeaponId);

            ShowScreen(MainMenuScreen.CharacterSelect);
            RefreshCharacterUi();
            RefreshWeaponLoadoutUi();
            RefreshLobbyUi();

            if (playerNameInput != null)
                playerNameInput.text = PlayerProfileService.Settings.playerName;

            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated += RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged += SetStatus;
                LobbyManager.Instance.StartLanDiscoveryListener();
            }
        }

        private void Update()
        {
            if (previewStagePivot != null && previewStagePivot.gameObject.activeInHierarchy)
                previewStagePivot.Rotate(Vector3.up, 20f * Time.deltaTime, Space.World);

            if (weaponShowcasePivot != null && weaponShowcasePivot.gameObject.activeInHierarchy)
                weaponShowcasePivot.Rotate(Vector3.up, 28f * Time.deltaTime, Space.World);

            if (LobbyManager.Instance != null && LobbyManager.Instance.CountdownActive.Value && lobbyStatusLabel != null)
                lobbyStatusLabel.text = $"ALL 6 PLAYERS READY! DROPPING INTO BATTLEFIELD IN {LobbyManager.Instance.CountdownRemaining.Value:0.0}s...";
        }

        private void OnDestroy()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated -= RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged -= SetStatus;
            }
        }

        public void OnGoToCharacterSelect() => ShowScreen(MainMenuScreen.CharacterSelect);

        public void OnGoToWeaponLoadout()
        {
            ShowScreen(MainMenuScreen.WeaponLoadout);
            RefreshWeaponLoadoutUi();
        }

        public void OnGoToLobby()
        {
            ShowScreen(MainMenuScreen.Lobby);
            RefreshLobbyUi();
        }

        public void OnProfileClicked() => ShowScreen(MainMenuScreen.Profile);

        public void OnMatchHistoryClicked()
        {
            ShowScreen(MainMenuScreen.MatchHistory);
            RefreshMatchHistoryUi();
        }

        public void OnExitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OnPrevCharacterClicked()
        {
            int count = GameManager.CharacterNames.Length;
            int idx = (PlayerProfileService.Settings.selectedCharacterIndex - 1 + count) % count;
            OnSelectCharacter(idx);
        }

        public void OnNextCharacterClicked()
        {
            int count = GameManager.CharacterNames.Length;
            int idx = (PlayerProfileService.Settings.selectedCharacterIndex + 1) % count;
            OnSelectCharacter(idx);
        }

        public void OnSelectCharacter(int index)
        {
            int clamped = Mathf.Clamp(index, 0, GameManager.CharacterNames.Length - 1);
            if (LobbyManager.Instance != null)
                LobbyManager.Instance.SelectCharacterInLobby((byte)clamped);
            else if (GameManager.Instance != null)
                GameManager.Instance.SetSelectedCharacter(clamped);
            else
            {
                PlayerUserSettings s = PlayerProfileService.Settings;
                s.selectedCharacterIndex = clamped;
                PlayerProfileService.SaveSettings(s);
            }

            RefreshCharacterUi();
            RefreshWeaponLoadoutUi();
            RefreshLobbyUi();
        }

        public void OnPrevWeaponClicked()
        {
            int count = GetPreviewWeaponCount();
            inspectedWeaponIndex = (inspectedWeaponIndex - 1 + count) % count;
            RefreshWeaponLoadoutUi();
        }

        public void OnNextWeaponClicked()
        {
            int count = GetPreviewWeaponCount();
            inspectedWeaponIndex = (inspectedWeaponIndex + 1) % count;
            RefreshWeaponLoadoutUi();
        }

        public void OnInspectAndEquipWeapon(int index)
        {
            inspectedWeaponIndex = Mathf.Clamp(index, 0, GetPreviewWeaponCount() - 1);
            EquipWeaponByCatalogIndex(inspectedWeaponIndex);
        }

        public void OnEquipInspectedWeaponClicked()
        {
            EquipWeaponByCatalogIndex(inspectedWeaponIndex);
        }

        public void OnSelectPrimaryAk47() => OnInspectAndEquipWeapon(0);
        public void OnSelectPrimaryAwm() => OnInspectAndEquipWeapon(1);
        public void OnSelectSecondaryUmp() => OnInspectAndEquipWeapon(2);
        public void OnSelectSecondaryKatta() => OnInspectAndEquipWeapon(3);

        private void EquipWeaponByCatalogIndex(int index)
        {
            switch (index)
            {
                case 0: SelectPrimaryWeapon(WeaponId.AssaultRifle); break;
                case 1: SelectPrimaryWeapon(WeaponId.SniperRifle); break;
                case 2: SelectSecondaryWeapon(WeaponId.SMG); break;
                case 3: SelectSecondaryWeapon(WeaponId.Shotgun); break;
            }
        }

        private void SelectPrimaryWeapon(WeaponId weaponId)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.selectedPrimaryWeaponId = weaponId;
            PlayerProfileService.SaveSettings(s);
            LobbyManager.Instance?.SelectWeaponsInLobby(s.selectedPrimaryWeaponId, s.selectedSecondaryWeaponId);
            UpdateCharacterPreviewWeapons();
            RefreshWeaponLoadoutUi();
            RefreshLobbyUi();
        }

        private void SelectSecondaryWeapon(WeaponId weaponId)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.selectedSecondaryWeaponId = weaponId;
            PlayerProfileService.SaveSettings(s);
            LobbyManager.Instance?.SelectWeaponsInLobby(s.selectedPrimaryWeaponId, s.selectedSecondaryWeaponId);
            UpdateCharacterPreviewWeapons();
            RefreshWeaponLoadoutUi();
            RefreshLobbyUi();
        }

        public void OnSaveProfileName()
        {
            if (playerNameInput == null)
                return;
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.playerName = playerNameInput.text;
            PlayerProfileService.SaveSettings(s);
            LobbyManager.Instance?.SyncLocalProfileAndLoadoutToServer();
            RefreshLobbyUi();
        }

        public void OnCreateRoomClicked()
        {
            OnSaveProfileName();
            LobbyManager.Instance?.CreateRoom(GameConstants.DefaultGamePort);
        }

        public void OnJoinRoomClicked()
        {
            OnSaveProfileName();
            string ip = joinIpInput != null && !string.IsNullOrWhiteSpace(joinIpInput.text)
                ? joinIpInput.text.Trim()
                : "127.0.0.1";
            LobbyManager.Instance?.JoinRoom(ip, GameConstants.DefaultGamePort);
        }

        public void OnQuickMatchClicked()
        {
            OnSaveProfileName();
            LobbyManager.Instance?.QuickMatch();
        }

        public void OnToggleReadyClicked() => LobbyManager.Instance?.ToggleReady();
        public void OnStartMatchClicked() => LobbyManager.Instance?.HostStartMatch();

        public void ShowScreen(MainMenuScreen screen)
        {
            SetActiveSafe(characterSelectPanel, screen == MainMenuScreen.CharacterSelect);
            SetActiveSafe(weaponLoadoutPanel, screen == MainMenuScreen.WeaponLoadout);
            SetActiveSafe(lobbyPanel, screen == MainMenuScreen.Lobby);
            SetActiveSafe(profilePanel, screen == MainMenuScreen.Profile);
            SetActiveSafe(matchHistoryPanel, screen == MainMenuScreen.MatchHistory);

            bool showCharacter = screen == MainMenuScreen.CharacterSelect || screen == MainMenuScreen.Lobby;
            bool showWeapon = screen == MainMenuScreen.WeaponLoadout;

            if (showcaseStageTransform != null)
                showcaseStageTransform.position = screen == MainMenuScreen.Lobby ? new Vector3(0.95f, 0f, 0f) : Vector3.zero;

            SetActiveSafe(characterPedestalObject, showCharacter);
            if (previewStagePivot != null)
                previewStagePivot.gameObject.SetActive(showCharacter);
            if (weaponShowcasePivot != null)
                weaponShowcasePivot.gameObject.SetActive(showWeapon);
        }

        private void RefreshCharacterUi()
        {
            int idx = Mathf.Clamp(PlayerProfileService.Settings.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1);
            string fighterName = GameManager.GetCharacterDisplayName(idx);
            string fighterTitle = GameManager.GetCharacterTitle(idx);

            if (selectedCharacterLabel != null)
                selectedCharacterLabel.text = $"{fighterName}  •  {fighterTitle.ToUpperInvariant()}   [{idx + 1} / 10]";
            if (characterRoleLabel != null && idx < CharacterBios.Length)
                characterRoleLabel.text = CharacterBios[idx];

            if (characterButtons != null)
            {
                for (int i = 0; i < characterButtons.Length; i++)
                {
                    if (characterButtons[i] == null) continue;
                    Image img = characterButtons[i].GetComponent<Image>();
                    if (img != null)
                        img.color = (i == idx) ? new Color(0.92f, 0.62f, 0.12f, 1f) : new Color(0.11f, 0.16f, 0.24f, 0.92f);
                }
            }

            SpawnCharacterPreview(idx);
        }

        private void SpawnCharacterPreview(int idx)
        {
            if (previewStagePivot == null || previewCharacterPrefabs == null || idx < 0 || idx >= previewCharacterPrefabs.Length)
                return;

            GameObject prefab = previewCharacterPrefabs[idx];
            if (prefab == null)
                return;

            if (activePreviewModel != null)
                Destroy(activePreviewModel);

            activePreviewModel = Instantiate(prefab, previewStagePivot, false);
            activePreviewModel.transform.localPosition = Vector3.zero;
            activePreviewModel.transform.localRotation = Quaternion.identity;

            foreach (FirstPersonViewRig fpsRig in activePreviewModel.GetComponentsInChildren<FirstPersonViewRig>(true))
                Destroy(fpsRig.gameObject);

            DisableAndDestroy<LocalCharacterDriver>(activePreviewModel);
            DisableAndDestroy<PlayerInteractionController>(activePreviewModel);
            DisableAndDestroy<PlayerInventoryController>(activePreviewModel);
            DisableAndDestroy<SpectatorController>(activePreviewModel);
            DisableAndDestroy<PlayerNetworkController>(activePreviewModel);
            DisableAndDestroy<WeaponController>(activePreviewModel);
            DisableAndDestroy<ThirdPersonCameraController>(activePreviewModel);
            DisableAndDestroy<CharacterInputSource>(activePreviewModel);
            DisableAndDestroy<CharacterMotor>(activePreviewModel);
            DisableAndDestroy<CharacterAnimationDriver>(activePreviewModel);
            DisableAndDestroy<CharacterHealth>(activePreviewModel);
            DisableAndDestroy<CharacterOwnership>(activePreviewModel);
            DisableAndDestroy<NetworkObject>(activePreviewModel);
            DisableAndDestroy<CharacterController>(activePreviewModel);

            // Destroy any orphaned weapon visual spawned inside WeaponController.Awake() during Instantiate
            ClearMountChildren(activePreviewModel.transform, "WeaponMount");
            ClearMountChildren(activePreviewModel.transform, "BackPrimaryMount");
            ClearMountChildren(activePreviewModel.transform, "BackSecondaryMount");

            Animator anim = activePreviewModel.GetComponent<Animator>();
            if (anim != null && (anim.avatar == null || !anim.avatar.isHuman))
                anim.enabled = false;

            foreach (Collider col in activePreviewModel.GetComponentsInChildren<Collider>(true))
                col.enabled = false;
            foreach (Camera c in activePreviewModel.GetComponentsInChildren<Camera>(true))
                c.enabled = false;
            foreach (AudioListener al in activePreviewModel.GetComponentsInChildren<AudioListener>(true))
                al.enabled = false;
            foreach (Renderer r in activePreviewModel.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                if (r is SkinnedMeshRenderer smr)
                    smr.updateWhenOffscreen = true;
            }

            SetLayerRecursive(activePreviewModel, 0);
            activePreviewPoseRig = activePreviewModel.AddComponent<MenuPreviewPoseRig>();
            UpdateCharacterPreviewWeapons();
        }

        private static void ClearMountChildren(Transform root, string mountName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != mountName)
                    continue;
                for (int i = t.childCount - 1; i >= 0; i--)
                {
                    Transform child = t.GetChild(i);
                    if (child.name == "LeftHandIKTarget")
                        continue;
                    Destroy(child.gameObject);
                }
            }
        }

        private void UpdateCharacterPreviewWeapons()
        {
            if (activePreviewPoseRig == null)
                return;

            PlayerUserSettings s = PlayerProfileService.Settings;
            WeaponStatsSO primary = GetStatsForWeaponId(s.selectedPrimaryWeaponId);
            WeaponStatsSO secondary = GetStatsForWeaponId(s.selectedSecondaryWeaponId);
            activePreviewPoseRig.ApplyLoadoutPreview(primary, secondary);
        }

        private void RefreshWeaponLoadoutUi()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            bool isAk = s.selectedPrimaryWeaponId == WeaponId.AssaultRifle;
            bool isUmp = s.selectedSecondaryWeaponId == WeaponId.SMG;

            HighlightWeaponCard(ak47Button, isAk, inspectedWeaponIndex == 0);
            HighlightWeaponCard(awmButton, !isAk, inspectedWeaponIndex == 1);
            HighlightWeaponCard(umpButton, isUmp, inspectedWeaponIndex == 2);
            HighlightWeaponCard(kattaButton, !isUmp, inspectedWeaponIndex == 3);

            string fighter = GameManager.GetCharacterDisplayName(s.selectedCharacterIndex);
            string pName = GameManager.GetWeaponDisplayName(s.selectedPrimaryWeaponId);
            string sName = GameManager.GetWeaponDisplayName(s.selectedSecondaryWeaponId);

            if (loadoutSummaryLabel != null)
                loadoutSummaryLabel.text = $"FIGHTER: {fighter}   |   EQUIPPED (2/2):  [SLOT 1] {pName}   +   [SLOT 2] {sName}";

            WeaponStatsSO inspectedStats = previewWeaponStats != null && inspectedWeaponIndex < previewWeaponStats.Length
                ? previewWeaponStats[inspectedWeaponIndex]
                : null;

            string inspectedSlotTag = inspectedWeaponIndex <= 1 ? "SLOT 1: PRIMARY" : "SLOT 2: CLOSE-RANGE";
            bool isEquipped = (inspectedWeaponIndex == 0 && isAk)
                || (inspectedWeaponIndex == 1 && !isAk)
                || (inspectedWeaponIndex == 2 && isUmp)
                || (inspectedWeaponIndex == 3 && !isUmp);

            if (inspectedWeaponTitleLabel != null)
            {
                string gunTitle = inspectedStats != null ? inspectedStats.displayName : GameManager.GetWeaponDisplayName(GetWeaponIdByIndex(inspectedWeaponIndex));
                inspectedWeaponTitleLabel.text = $"{gunTitle.ToUpperInvariant()}   [{inspectedWeaponIndex + 1} / 4]   •   {inspectedSlotTag}";
            }

            if (inspectedWeaponStatsLabel != null && inspectedStats != null)
            {
                string opticName = inspectedStats.weaponId == WeaponId.SniperRifle
                    ? "8x Scope"
                    : (inspectedStats.weaponId == WeaponId.AssaultRifle ? "2x Red-Dot" : (inspectedStats.weaponId == WeaponId.SMG ? "Holo Sight" : "Tight CQC"));
                inspectedWeaponStatsLabel.text =
                    $"{inspectedStats.categoryLabel}  |  DMG: {inspectedStats.baseDamage:0}  |  MAG: {inspectedStats.magazineCapacity}  |  RANGE: {inspectedStats.effectiveRangeMeters:0}m  |  OPTIC: {opticName}";
            }

            if (equipWeaponButtonLabel != null)
            {
                string slotLabel = inspectedWeaponIndex <= 1 ? "SLOT 1 (PRIMARY)" : "SLOT 2 (CLOSE-RANGE)";
                equipWeaponButtonLabel.text = isEquipped ? $"EQUIPPED IN {slotLabel}" : $"SELECT FOR {slotLabel}";
            }

            if (equipWeaponButton != null)
            {
                Image eqImg = equipWeaponButton.GetComponent<Image>();
                if (eqImg != null)
                    eqImg.color = isEquipped ? new Color(0.14f, 0.56f, 0.30f, 1f) : new Color(0.90f, 0.58f, 0.12f, 1f);
            }

            SpawnWeaponShowcase(inspectedStats);
        }

        private void SpawnWeaponShowcase(WeaponStatsSO stats)
        {
            if (weaponShowcasePivot == null || stats == null)
                return;

            if (activeWeaponPreview != null)
                Destroy(activeWeaponPreview);

            WeaponVisualRig rig = WeaponVisualBuilder.BuildWeaponVisual(stats, weaponShowcasePivot, isHolsteredOnBack: false);
            if (rig != null)
            {
                activeWeaponPreview = rig.gameObject;
                float scale = stats.weaponId == WeaponId.SniperRifle ? 1.85f : 2.35f;
                activeWeaponPreview.transform.localScale = Vector3.one * scale;
                activeWeaponPreview.transform.localPosition = new Vector3(0f, 0f, -0.18f * scale);
                SetLayerRecursive(activeWeaponPreview, 0);
            }
        }

        private static void HighlightWeaponCard(Button btn, bool equipped, bool viewing)
        {
            if (btn == null)
                return;
            Image img = btn.GetComponent<Image>();
            if (img == null)
                return;

            if (equipped && viewing)
                img.color = new Color(0.16f, 0.62f, 0.34f, 1f);
            else if (equipped)
                img.color = new Color(0.12f, 0.44f, 0.25f, 0.96f);
            else if (viewing)
                img.color = new Color(0.88f, 0.56f, 0.12f, 1f);
            else
                img.color = new Color(0.12f, 0.17f, 0.25f, 0.92f);
        }

        private void RefreshLobbyUi()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            string fighter = GameManager.GetCharacterDisplayName(s.selectedCharacterIndex);
            string pName = GameManager.GetWeaponDisplayName(s.selectedPrimaryWeaponId);
            string sName = GameManager.GetWeaponDisplayName(s.selectedSecondaryWeaponId);

            if (lobbyLoadoutBanner != null)
                lobbyLoadoutBanner.text = $"YOUR SQUAD SETUP ->  {fighter}   |   [1] {pName}  +  [2] {sName}";

            if (lobbyPlayersLabel == null)
                return;

            LobbyManager lobby = LobbyManager.Instance;
            if (lobby == null || !lobby.IsSpawned || lobby.Players == null)
            {
                lobbyPlayersLabel.text =
                    "1. [Click HOST 6P ROOM or JOIN ROOM (IP) to enter 6-Player Match Lobby]\n" +
                    "2. [Empty Slot — Waiting for player...]\n3. [Empty Slot — Waiting for player...]\n" +
                    "4. [Empty Slot — Waiting for player...]\n5. [Empty Slot — Waiting for player...]\n6. [Empty Slot — Waiting for player...]";
                UpdateReadyButtonVisual(false);
                if (lobbyStatusLabel != null)
                    lobbyStatusLabel.text = "Host (Player 1) or Join IP (Players 2-6). Game starts strictly when all 6/6 click READY.";
                return;
            }

            var sb = new StringBuilder();
            bool localReady = false;
            int count = lobby.Players.Count;
            int required = lobby.RequiredPlayersToStart;

            for (int i = 0; i < required; i++)
            {
                if (i < count)
                {
                    LobbyPlayerState p = lobby.Players[i];
                    string charName = GameManager.GetCharacterDisplayName(p.CharacterIndex);
                    string g1 = GameManager.GetWeaponDisplayName((WeaponId)p.PrimaryWeaponId);
                    string g2 = GameManager.GetWeaponDisplayName((WeaponId)p.SecondaryWeaponId);
                    string state = p.IsReady ? "READY" : "NOT READY";
                    sb.AppendLine($"{i + 1}. {p.PlayerName}  |  {charName}  |  {g1} + {g2}  |  [{state}]");

                    if (NetworkManager.Singleton != null && p.ClientId == NetworkManager.Singleton.LocalClientId)
                        localReady = p.IsReady;
                }
                else
                {
                    sb.AppendLine($"{i + 1}. [Empty Slot — Waiting for player...]");
                }
            }

            lobbyPlayersLabel.text = sb.ToString();
            UpdateReadyButtonVisual(localReady);

            if (lobbyStatusLabel != null && !lobby.CountdownActive.Value)
            {
                int readyCount = lobby.GetReadyCount();
                lobbyStatusLabel.text = count < required
                    ? $"WAITING FOR PLAYERS: {count}/{required} Joined  |  {readyCount}/{required} Ready (Starts strictly at 6/6)"
                    : $"LOBBY FULL (6/6) — {readyCount}/{required} READY (Click READY to deploy!)";
            }
        }

        private void UpdateReadyButtonVisual(bool isReady)
        {
            if (readyButtonLabel != null)
                readyButtonLabel.text = isReady ? "READY! (CLICK TO CANCEL)" : "CLICK READY";
            if (readyButtonBackground != null)
                readyButtonBackground.color = isReady ? new Color(0.14f, 0.58f, 0.28f, 1f) : new Color(0.90f, 0.52f, 0.10f, 1f);
        }

        private void RefreshMatchHistoryUi()
        {
            if (matchHistoryLabel == null)
                return;
            var sb = new StringBuilder();
            foreach (MatchHistoryEntry e in PlayerProfileService.MatchHistory)
                sb.AppendLine($"#{e.placement}/{e.totalPlayers} | Kills: {e.kills} | Dmg: {e.damageDealt:0} | {e.survivalSeconds:0}s");
            matchHistoryLabel.text = sb.Length > 0 ? sb.ToString() : "No matches played yet.";
        }

        private int GetPreviewWeaponCount() => previewWeaponStats != null && previewWeaponStats.Length > 0 ? previewWeaponStats.Length : 4;

        private WeaponStatsSO GetStatsForWeaponId(WeaponId id)
        {
            if (previewWeaponStats == null)
                return null;
            foreach (WeaponStatsSO s in previewWeaponStats)
            {
                if (s != null && s.weaponId == id)
                    return s;
            }
            return null;
        }

        private static WeaponId GetWeaponIdByIndex(int index)
        {
            return index switch
            {
                0 => WeaponId.AssaultRifle,
                1 => WeaponId.SniperRifle,
                2 => WeaponId.SMG,
                _ => WeaponId.Shotgun
            };
        }

        private static int ResolveWeaponIndex(WeaponId id)
        {
            return id switch
            {
                WeaponId.SniperRifle => 1,
                WeaponId.SMG => 2,
                WeaponId.Shotgun => 3,
                _ => 0
            };
        }

        private void SetStatus(string msg)
        {
            if (lobbyStatusLabel != null)
                lobbyStatusLabel.text = msg;
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null)
                go.SetActive(active);
        }

        private static void DisableAndDestroy<T>(GameObject target) where T : Component
        {
            T comp = target.GetComponent<T>();
            if (comp == null)
                return;
            if (comp is Behaviour b)
                b.enabled = false;
            Destroy(comp);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }
    }
}
