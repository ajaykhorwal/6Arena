using System;
using System.Collections.Generic;
using System.Text;
using SixArena.Audio;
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
        MatchHistory = 4,
        Settings = 5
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
        [SerializeField] private GameObject settingsPanel;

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
        [SerializeField] private Text lobbyHeroCardLabel;
        [SerializeField] private Text lobbyLoadoutBanner;
        [SerializeField] private Text lobbyPlayersLabel;
        [SerializeField] private Text lobbyStatusLabel;
        [SerializeField] private Text lanInfoBannerLabel;
        [SerializeField] private Text readyButtonLabel;
        [SerializeField] private Image readyButtonBackground;
        [SerializeField] private Button leaveRoomButton;
        [SerializeField] private Text leaveRoomButtonLabel;
        [SerializeField] private Button startMatchButton;
        [SerializeField] private Text startMatchButtonLabel;
        [SerializeField] private Dropdown hostedGamesDropdown;
        [SerializeField] private Button joinSelectedHostButton;
        [SerializeField] private Button refreshHostsButton;
        [SerializeField] private Button discoveredServerButton;
        [SerializeField] private Text discoveredServerButtonLabel;
        [SerializeField] private Text matchHistoryLabel;
        [SerializeField] private InputField joinIpInput;
        [SerializeField] private InputField playerNameInput;
        [SerializeField] private Button modeButton;
        [SerializeField] private Text modeButtonLabel;
        [SerializeField] private Button switchTeamButton;
        private Button roomCapacityButton;

        [Header("Settings UI")]
        [SerializeField] private Slider mouseSensSlider;
        [SerializeField] private Slider adsSensSlider;
        [SerializeField] private Slider masterVolSlider;
        [SerializeField] private Slider musicVolSlider;
        [SerializeField] private Text sensValueLabel;
        [SerializeField] private Text adsSensValueLabel;
        [SerializeField] private Text masterVolValueLabel;
        [SerializeField] private Text musicVolValueLabel;
        [SerializeField] private Text defaultViewBtnLabel;
        [SerializeField] private Text invertYBtnLabel;
        [SerializeField] private Text qualityBtnLabel;
        private GameObject activePreviewModel;
        private MenuPreviewPoseRig activePreviewPoseRig;
        private GameObject activeWeaponPreview;
        private int inspectedWeaponIndex;
        private float nextLanBannerRefreshTime;
        private string selectedDiscoveredEndpoint = string.Empty;
        private bool suppressDropdownCallback;
        private bool suppressSettingsCallbacks;
        private bool preserveStatusMessage;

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
            "High-altitude sealed ranger built for harsh outer-zone holds."
        };

        private void Awake()
        {
            ApplyModernUiFont();
            BuildCustomRoomControls();
            ShowScreen(MainMenuScreen.CharacterSelect);
        }

        private void BuildCustomRoomControls()
        {
            if (lobbyPanel == null)
                return;
            Transform card = lobbyPanel.transform.Find("LobbyRightCard");
            if (card == null)
                return;

            if (lobbyStatusLabel != null)
            {
                RectTransform statusRect = lobbyStatusLabel.GetComponent<RectTransform>();
                statusRect.anchorMin = new Vector2(0.67f, 0.395f);
                statusRect.anchorMax = new Vector2(0.97f, 0.44f);
                statusRect.offsetMin = Vector2.zero;
                statusRect.offsetMax = Vector2.zero;
                lobbyStatusLabel.fontSize = 12;
            }

            roomCapacityButton = CreateRoomSetupButton(card, "RoomCapacityButton", "ROOM SIZE: 6  |  CLASSIC MAP",
                new Vector2(0.03f, 0.395f), new Vector2(0.32f, 0.44f));
            roomCapacityButton.onClick.AddListener(OnCycleRoomCapacityClicked);

            Text[] labels = card.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] != null && labels[i].text.StartsWith("6-PLAYER LAN MATCH LOBBY", StringComparison.OrdinalIgnoreCase))
                {
                    labels[i].text = "CUSTOM ROOM  •  6-PLAYER CLASSIC / 12-PLAYER BR ISLAND";
                    break;
                }
            }
        }

        private static Button CreateRoomSetupButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax)
        {
            Transform existing = parent.Find(name);
            GameObject buttonObject = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            if (existing == null)
                buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.09f, 0.19f, 0.34f, 0.98f);
            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;

            Transform existingLabel = buttonObject.transform.Find("Label");
            GameObject labelObject = existingLabel != null ? existingLabel.gameObject : new GameObject("Label", typeof(RectTransform), typeof(Text));
            if (existingLabel == null)
                labelObject.transform.SetParent(buttonObject.transform, false);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0.03f, 0.04f);
            labelRect.anchorMax = new Vector2(0.97f, 0.96f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            Text text = labelObject.GetComponent<Text>();
            text.text = label;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 13;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.resizeTextForBestFit = true;
            return button;
        }

        private void ApplyModernUiFont()
        {
            Font runtimeFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Bahnschrift", "Segoe UI Semibold", "Arial Black", "Trebuchet MS", "Arial" },
                24);
            if (runtimeFont == null)
                return;

            foreach (Text txt in GetComponentsInChildren<Text>(true))
            {
                txt.font = runtimeFont;
                if (txt.fontSize >= 18)
                    txt.fontStyle = FontStyle.Bold;
            }
        }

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

            if (joinIpInput != null)
                joinIpInput.text = string.IsNullOrWhiteSpace(PlayerProfileService.Settings.lastServerIp)
                    ? "127.0.0.1"
                    : PlayerProfileService.Settings.lastServerIp;

            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated += RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged += SetStatus;
                LobbyManager.Instance.DiscoveredServersChanged += RefreshLanBannerAndDiscovery;
                LobbyManager.Instance.StartLanDiscoveryListener();
            }

            if (hostedGamesDropdown != null)
                hostedGamesDropdown.onValueChanged.AddListener(OnHostedGameSelected);

            if (mouseSensSlider != null) mouseSensSlider.onValueChanged.AddListener(OnSettingsSliderChanged);
            if (adsSensSlider != null) adsSensSlider.onValueChanged.AddListener(OnSettingsSliderChanged);
            if (masterVolSlider != null) masterVolSlider.onValueChanged.AddListener(OnSettingsSliderChanged);
            if (musicVolSlider != null) musicVolSlider.onValueChanged.AddListener(OnSettingsSliderChanged);

            if (LobbyMusicPlayer.Instance == null)
            {
                var musicGo = new GameObject("LobbyMusicPlayer_Runtime");
                musicGo.AddComponent<LobbyMusicPlayer>();
            }

            RefreshSettingsUi();
            RefreshLanBannerAndDiscovery();
        }

        private void Update()
        {
            if (previewStagePivot != null && previewStagePivot.gameObject.activeInHierarchy)
                previewStagePivot.Rotate(Vector3.up, 20f * Time.deltaTime, Space.World);

            if (weaponShowcasePivot != null && weaponShowcasePivot.gameObject.activeInHierarchy)
                weaponShowcasePivot.Rotate(Vector3.up, 28f * Time.deltaTime, Space.World);

            if (LobbyManager.Instance != null && LobbyManager.Instance.CountdownActive.Value && lobbyStatusLabel != null)
            {
                string map = LobbyManager.Instance.RoomCapacity.Value >= GameConstants.MaxPlayers ? "BR ISLAND" : "CLASSIC BATTLEFIELD";
                lobbyStatusLabel.text = $"ALL {LobbyManager.Instance.Players.Count} PLAYERS READY! DROPPING INTO {map} IN {LobbyManager.Instance.CountdownRemaining.Value:0.0}s...";
            }

            if (lobbyPanel != null && lobbyPanel.activeInHierarchy && Time.unscaledTime >= nextLanBannerRefreshTime)
            {
                nextLanBannerRefreshTime = Time.unscaledTime + 0.5f;
                RefreshLanBannerAndDiscovery();
            }
        }

        private void OnDestroy()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated -= RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged -= SetStatus;
                LobbyManager.Instance.DiscoveredServersChanged -= RefreshLanBannerAndDiscovery;
            }
            if (hostedGamesDropdown != null)
                hostedGamesDropdown.onValueChanged.RemoveListener(OnHostedGameSelected);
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

        public void OnSettingsClicked()
        {
            RefreshSettingsUi();
            ShowScreen(MainMenuScreen.Settings);
        }

        public void OnSaveAndCloseSettingsClicked()
        {
            PlayerProfileService.SaveSettings(PlayerProfileService.Settings);
            PlayerProfileService.ApplyRuntimeSettings(PlayerProfileService.Settings);
            ShowScreen(MainMenuScreen.CharacterSelect);
        }

        public void OnSettingsSliderChanged(float _)
        {
            if (suppressSettingsCallbacks)
                return;

            PlayerUserSettings s = PlayerProfileService.Settings;
            if (mouseSensSlider != null) s.mouseSensitivity = mouseSensSlider.value;
            if (adsSensSlider != null) s.adsSensitivityMultiplier = adsSensSlider.value;
            if (masterVolSlider != null) s.masterVolume = masterVolSlider.value;
            if (musicVolSlider != null) s.musicVolume = musicVolSlider.value;

            PlayerProfileService.SaveSettings(s);
            PlayerProfileService.ApplyRuntimeSettings(s);
            RefreshSettingsUi();
        }

        public void OnToggleDefaultViewClicked()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.defaultFirstPerson = !s.defaultFirstPerson;
            PlayerProfileService.SaveSettings(s);
            RefreshSettingsUi();
        }

        public void OnToggleInvertYClicked()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.invertY = !s.invertY;
            PlayerProfileService.SaveSettings(s);
            RefreshSettingsUi();
        }

        public void OnCycleQualityClicked()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            int next = ((int)s.graphicsPreset + 1) % 4;
            s.graphicsPreset = (GraphicsQualityPreset)next;
            PlayerProfileService.SaveSettings(s);
            PlayerProfileService.ApplyRuntimeSettings(s);
            RefreshSettingsUi();
        }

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
            preserveStatusMessage = false;
            OnSaveProfileName();
            LobbyManager.Instance?.CreateRoom(GameConstants.DefaultGamePort);
        }

        public void OnJoinRoomClicked()
        {
            preserveStatusMessage = false;
            OnSaveProfileName();
            string ip = joinIpInput != null && !string.IsNullOrWhiteSpace(joinIpInput.text)
                ? joinIpInput.text.Trim()
                : "127.0.0.1";
            LobbyManager.Instance?.JoinRoom(ip, GameConstants.DefaultGamePort);
        }

        public void OnQuickMatchClicked()
        {
            OnSaveProfileName();
            if (LobbyManager.Instance != null && LobbyManager.Instance.DiscoveredLanServers.Count > 0 && joinIpInput != null)
                joinIpInput.text = LobbyManager.Instance.DiscoveredLanServers[0].IpAddress;
            LobbyManager.Instance?.QuickMatch();
        }

        public void OnJoinDiscoveredLanClicked()
        {
            OnJoinSelectedHostClicked();
        }

        public void OnRefreshHostsClicked()
        {
            LobbyManager.Instance?.RefreshLanDiscovery();
            RefreshLanBannerAndDiscovery();
        }

        public void OnHostedGameSelected(int index)
        {
            if (suppressDropdownCallback || LobbyManager.Instance == null)
                return;

            var servers = LobbyManager.Instance.DiscoveredLanServers;
            if (index < 0 || index >= servers.Count)
                return;

            DiscoveredLanServer srv = servers[index];
            selectedDiscoveredEndpoint = srv.Endpoint;
            if (joinIpInput != null)
                joinIpInput.text = srv.Port == GameConstants.DefaultGamePort ? srv.IpAddress : srv.Endpoint;
        }

        public void OnJoinSelectedHostClicked()
        {
            preserveStatusMessage = false;
            OnSaveProfileName();
            if (LobbyManager.Instance == null)
                return;

            var servers = LobbyManager.Instance.DiscoveredLanServers;
            if (servers.Count > 0 && hostedGamesDropdown != null && hostedGamesDropdown.value >= 0 && hostedGamesDropdown.value < servers.Count)
            {
                DiscoveredLanServer srv = servers[hostedGamesDropdown.value];
                selectedDiscoveredEndpoint = srv.Endpoint;
                if (joinIpInput != null)
                    joinIpInput.text = srv.Port == GameConstants.DefaultGamePort ? srv.IpAddress : srv.Endpoint;
                LobbyManager.Instance.JoinRoom(srv.IpAddress, srv.Port);
                return;
            }

            if (servers.Count > 0)
            {
                DiscoveredLanServer srv = servers[0];
                if (joinIpInput != null)
                    joinIpInput.text = srv.Port == GameConstants.DefaultGamePort ? srv.IpAddress : srv.Endpoint;
                LobbyManager.Instance.JoinRoom(srv.IpAddress, srv.Port);
                return;
            }

            OnJoinRoomClicked();
        }

        public void OnLeaveRoomClicked()
        {
            if (LobbyManager.Instance == null)
                return;

            if (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsServer)
                LobbyManager.Instance.CloseServer();
            else
                LobbyManager.Instance.LeaveRoom();
        }

        public void OnToggleReadyClicked() => LobbyManager.Instance?.ToggleReady();
        public void OnStartMatchClicked() => LobbyManager.Instance?.HostStartMatch();
        public void OnToggleMatchModeClicked() => LobbyManager.Instance?.ToggleMatchMode();
        public void OnSwitchTeamClicked() => LobbyManager.Instance?.SwitchTeam();

        public void OnCycleRoomCapacityClicked()
        {
            LobbyManager lobby = LobbyManager.Instance;
            if (lobby == null)
                return;
            int nextCapacity = lobby.SelectedRoomCapacity >= GameConstants.MaxPlayers
                ? GameConstants.ClassicRoomPlayers
                : GameConstants.MaxPlayers;
            lobby.SelectRoomCapacity(nextCapacity);
            RefreshLobbyUi();
        }

        private void SetRoomCapacityButtonText(int roomSize)
        {
            if (roomCapacityButton == null)
                return;
            Text label = roomCapacityButton.GetComponentInChildren<Text>(true);
            if (label != null)
                label.text = roomSize >= GameConstants.MaxPlayers
                    ? "ROOM SIZE: 12  |  BR ISLAND"
                    : "ROOM SIZE: 6  |  CLASSIC MAP";
        }

        public void OnTrainingClicked()
        {
            OnSaveProfileName();
            PlayerUserSettings s = PlayerProfileService.Settings;
#if UNITY_EDITOR
            int idx = Mathf.Clamp(s.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1);
            UnityEditor.EditorPrefs.SetString("SixArena_SelectedRealisticCharacter", GameManager.CharacterNames[idx]);
#endif
            if (GameManager.Instance != null)
            {
                GameManager.Instance.StartTrainingBattlefield();
            }
            else
            {
                NetworkSessionManager.Instance?.ShutdownSession();
                UnityEngine.SceneManagement.SceneManager.LoadScene(GameConstants.SceneBattlefield, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
        }

        public void ShowScreen(MainMenuScreen screen)
        {
            SetActiveSafe(characterSelectPanel, screen == MainMenuScreen.CharacterSelect);
            SetActiveSafe(weaponLoadoutPanel, screen == MainMenuScreen.WeaponLoadout);
            SetActiveSafe(lobbyPanel, screen == MainMenuScreen.Lobby);
            SetActiveSafe(profilePanel, screen == MainMenuScreen.Profile);
            SetActiveSafe(matchHistoryPanel, screen == MainMenuScreen.MatchHistory);
            SetActiveSafe(settingsPanel, screen == MainMenuScreen.Settings);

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
                selectedCharacterLabel.text = $"{fighterName}  •  {fighterTitle.ToUpperInvariant()}   [{idx + 1} / {GameManager.CharacterNames.Length}]";
            if (characterRoleLabel != null && idx < CharacterBios.Length)
                characterRoleLabel.text = CharacterBios[idx];

            if (characterButtons != null)
            {
                for (int i = 0; i < characterButtons.Length; i++)
                {
                    if (characterButtons[i] == null) continue;
                    Image img = characterButtons[i].GetComponent<Image>();
                    if (img != null)
                        img.color = (i == idx) ? new Color(0.11f, 0.68f, 0.92f, 1f) : new Color(0.07f, 0.10f, 0.19f, 0.94f);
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
                    eqImg.color = isEquipped ? new Color(0.10f, 0.66f, 0.88f, 1f) : new Color(0.45f, 0.18f, 0.82f, 1f);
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
                img.color = new Color(0.10f, 0.72f, 0.94f, 1f);
            else if (equipped)
                img.color = new Color(0.08f, 0.48f, 0.68f, 0.96f);
            else if (viewing)
                img.color = new Color(0.48f, 0.20f, 0.84f, 1f);
            else
                img.color = new Color(0.07f, 0.10f, 0.19f, 0.94f);
        }

        private void RefreshLobbyUi()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            string fighter = GameManager.GetCharacterDisplayName(s.selectedCharacterIndex);
            string pName = GameManager.GetWeaponDisplayName(s.selectedPrimaryWeaponId);
            string sName = GameManager.GetWeaponDisplayName(s.selectedSecondaryWeaponId);

            if (lobbyHeroCardLabel != null)
                lobbyHeroCardLabel.text = $"{fighter}   •   {pName}  +  {sName}";

            if (lobbyLoadoutBanner != null)
                lobbyLoadoutBanner.text = $"ACTIVE SETUP  ->  {fighter}   |   [1] {pName}   +   [2] {sName}";

            if (lobbyPlayersLabel == null)
                return;

            LobbyManager lobby = LobbyManager.Instance;
            bool isHostOrServer = NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsServer;
            bool sessionActive = NetworkSessionManager.Instance != null &&
                (NetworkSessionManager.Instance.IsRunning || NetworkSessionManager.Instance.IsConnecting);
            if (leaveRoomButton != null)
                leaveRoomButton.interactable = sessionActive;
            if (leaveRoomButtonLabel != null)
                leaveRoomButtonLabel.text = isHostOrServer ? "CLOSE SERVER" : (sessionActive ? "LEAVE ROOM" : "CLOSE / LEAVE");

            bool isTdm = lobby != null && lobby.IsSpawned && lobby.SelectedMatchMode == MatchMode.TeamDeathmatch;
            if (modeButton != null)
                modeButton.interactable = isHostOrServer && lobby != null && lobby.IsSpawned;
            if (modeButtonLabel != null)
                modeButtonLabel.text = lobby != null && lobby.IsSpawned
                    ? $"MODE: {LobbyManager.GetMatchModeDisplayName(lobby.SelectedMatchMode)}"
                    : "MODE: BR SOLO";
            if (switchTeamButton != null)
                switchTeamButton.interactable = isTdm;
            if (roomCapacityButton != null)
            {
                int roomSize = lobby != null ? lobby.SelectedRoomCapacity : GameConstants.ClassicRoomPlayers;
                SetRoomCapacityButtonText(roomSize);
                roomCapacityButton.interactable = lobby == null || !lobby.IsSpawned || isHostOrServer;
            }

            if (lobby == null || !lobby.IsSpawned || lobby.Players == null)
            {
                lobbyPlayersLabel.text =
                    "1. [Click HOST 6P ROOM (PC 1) or enter Host IP & click JOIN ROOM (PCs 2-6)]\n" +
                    "2. [Empty Slot — Waiting for player...]\n3. [Empty Slot — Waiting for player...]\n" +
                    "4. [Empty Slot — Waiting for player...]\n5. [Empty Slot — Waiting for player...]\n6. [Empty Slot — Waiting for player...]";
                int setupRoomSize = lobby != null ? lobby.SelectedRoomCapacity : GameConstants.ClassicRoomPlayers;
                lobbyPlayersLabel.text = $"CUSTOM ROOM SETUP  |  {setupRoomSize} PLAYERS  |  {(setupRoomSize >= GameConstants.MaxPlayers ? "BR ISLAND" : "CLASSIC BATTLEFIELD")}\n" +
                    "Choose room size, then HOST or JOIN. The roster shows names, fighter, guns, squad and ready status.\n" +
                    "Host selects BR Solo / Duo / Squad or TDM after creating the room.";
                UpdateReadyButtonVisual(false);
                if (startMatchButton != null)
                    startMatchButton.interactable = false;
                if (startMatchButtonLabel != null)
                    startMatchButtonLabel.text = "START MATCH (HOST)";
                if (lobbyStatusLabel != null && !sessionActive && !preserveStatusMessage)
                lobbyStatusLabel.text = "Host a room or select a Hosted Game / enter the host IP (up to 12 players).";
                RefreshLanBannerAndDiscovery();
                return;
            }

            var sb = new StringBuilder();
            bool localReady = false;
            int count = lobby.Players.Count;
            int required = lobby.RequiredPlayersToStart;
            int capacity = lobby.RoomCapacity.Value;
            sb.AppendLine($"[{LobbyManager.GetMatchModeDisplayName(lobby.SelectedMatchMode)}  |  {count}/{capacity}  |  {(capacity >= GameConstants.MaxPlayers ? "BR ISLAND" : "CLASSIC BATTLEFIELD")}] ");

            if (isTdm)
            {
                int blueCount = 0;
                int redCount = 0;
                for (int i = 0; i < count; i++)
                {
                    if (lobby.Players[i].TeamId == 0) blueCount++;
                    else redCount++;
                }
                sb.AppendLine($"[TDM 3v3  •  3:00]   TEAM BLUE: {blueCount}/3   vs   TEAM RED: {redCount}/3");
            }

            for (int i = 0; i < required; i++)
            {
                if (i < count)
                {
                    LobbyPlayerState p = lobby.Players[i];
                    string charName = GameManager.GetCharacterDisplayName(p.CharacterIndex);
                    string g1 = GameManager.GetWeaponDisplayName((WeaponId)p.PrimaryWeaponId);
                    string g2 = GameManager.GetWeaponDisplayName((WeaponId)p.SecondaryWeaponId);
                    string roleTag = i == 0 ? " [HOST]" : string.Empty;
                    bool squadMode = lobby.SelectedMatchMode == MatchMode.BattleRoyaleDuo || lobby.SelectedMatchMode == MatchMode.BattleRoyaleSquad;
                    string teamTag = isTdm ? (p.TeamId == 0 ? " [BLUE]" : " [RED]") : (squadMode ? $" [SQUAD {p.TeamId + 1}]" : string.Empty);
                    string state = p.IsReady ? "READY" : "NOT READY";
                    sb.AppendLine($"{i + 1}. {p.PlayerName}{roleTag}{teamTag}  |  {charName}  |  {g1} + {g2}  |  [{state}]");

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

            int readyCount = lobby.GetReadyCount();
            bool canStart = lobby.CanLocalPlayerStartMatch();
            if (startMatchButton != null)
                startMatchButton.interactable = canStart;
            if (startMatchButtonLabel != null)
                startMatchButtonLabel.text = count >= required
                    ? $"START MATCH ({readyCount}/{required})"
                    : $"START MATCH ({count}/{required} JOINED)";

            if (lobbyStatusLabel != null && !lobby.CountdownActive.Value)
            {
                lobbyStatusLabel.text = count < required
                    ? $"CONNECTED: {count}/{required}  |  {readyCount}/{count} READY (Host can start at 2+)"
                    : $"LOBBY FULL ({capacity}/{capacity}) — {readyCount}/{required} READY (Click READY to deploy!)";
            }

            RefreshLanBannerAndDiscovery();
        }

        private void RefreshLanBannerAndDiscovery()
        {
            NetworkSessionManager net = NetworkSessionManager.Instance;
            string localIp = NetworkSessionManager.GetBestLanIPv4Address();

            if (lanInfoBannerLabel != null)
            {
                if (net != null && net.IsServer)
                {
                    string proto = net.UsingWebSockets ? "WS" : "UDP";
                    lanInfoBannerLabel.text = $"HOSTING {proto} 60Hz  |  SERVER IP FOR PLAYERS:  {localIp}:{net.CurrentPort}";
                }
                else if (net != null && net.IsConnectedClient)
                {
                    string proto = net.UsingWebSockets ? "WS" : "UDP";
                    ulong ping = net.GetLocalRttMs();
                    lanInfoBannerLabel.text = $"CONNECTED ({proto} 60Hz) -> {net.CurrentServerAddress}:{net.CurrentPort}  |  PING: {ping}ms";
                }
                else if (net != null && net.IsConnecting)
                {
                    lanInfoBannerLabel.text = $"CONNECTING VIA WEBSOCKET TO {net.CurrentServerAddress}:{net.CurrentPort}...";
                }
                else
                {
                    lanInfoBannerLabel.text = $"THIS PC LAN IP: {localIp}:{GameConstants.DefaultGamePort}  |  WEBSOCKET 60Hz READY";
                }
            }

            RefreshHostedGamesDropdown();

            if (discoveredServerButton != null && discoveredServerButtonLabel != null)
            {
                LobbyManager lobby = LobbyManager.Instance;
                bool isConnected = net != null && (net.IsRunning || net.IsConnecting);
                if (!isConnected && lobby != null && lobby.DiscoveredLanServers.Count > 0 && hostedGamesDropdown == null)
                {
                    DiscoveredLanServer srv = lobby.DiscoveredLanServers[0];
                    discoveredServerButton.gameObject.SetActive(true);
                    string proto = srv.UseWebSockets ? "WS" : "UDP";
                    discoveredServerButtonLabel.text = $"LAN ROOM FOUND: {srv.ServerName} ({srv.Endpoint}) [{srv.CurrentPlayers}/{srv.MaxPlayers} {proto}] — CLICK TO JOIN";
                }
                else
                {
                    discoveredServerButton.gameObject.SetActive(false);
                }
            }
        }

        private void RefreshHostedGamesDropdown()
        {
            if (hostedGamesDropdown == null)
                return;

            LobbyManager lobby = LobbyManager.Instance;
            NetworkSessionManager net = NetworkSessionManager.Instance;
            bool isConnected = net != null && (net.IsRunning || net.IsConnecting);
            var servers = lobby != null ? lobby.DiscoveredLanServers : null;

            suppressDropdownCallback = true;
            try
            {
                var options = new List<Dropdown.OptionData>();
                int selectedIdx = 0;

                if (servers == null || servers.Count == 0)
                {
                    options.Add(new Dropdown.OptionData("No hosted games found on LAN (Click REFRESH or HOST ROOM)"));
                    hostedGamesDropdown.options = options;
                    hostedGamesDropdown.value = 0;
                    hostedGamesDropdown.RefreshShownValue();
                    if (joinSelectedHostButton != null)
                        joinSelectedHostButton.interactable = false;
                    return;
                }

                for (int i = 0; i < servers.Count; i++)
                {
                    DiscoveredLanServer srv = servers[i];
                    string proto = srv.UseWebSockets ? "WS" : "UDP";
                    options.Add(new Dropdown.OptionData($"{i + 1}. {srv.ServerName}  ({srv.Endpoint})  [{srv.CurrentPlayers}/{srv.MaxPlayers} {proto}]"));
                    if (!string.IsNullOrEmpty(selectedDiscoveredEndpoint) && srv.Endpoint == selectedDiscoveredEndpoint)
                        selectedIdx = i;
                }

                hostedGamesDropdown.options = options;
                hostedGamesDropdown.value = selectedIdx;
                hostedGamesDropdown.RefreshShownValue();
                selectedDiscoveredEndpoint = servers[selectedIdx].Endpoint;

                if (joinSelectedHostButton != null)
                    joinSelectedHostButton.interactable = !isConnected;
            }
            finally
            {
                suppressDropdownCallback = false;
            }
        }

        private void UpdateReadyButtonVisual(bool isReady)
        {
            if (readyButtonLabel != null)
                readyButtonLabel.text = isReady ? "READY! (CLICK TO CANCEL)" : "CLICK READY";
            if (readyButtonBackground != null)
                readyButtonBackground.color = isReady ? new Color(0.10f, 0.68f, 0.88f, 1f) : new Color(0.48f, 0.18f, 0.86f, 1f);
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

        private void RefreshSettingsUi()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            suppressSettingsCallbacks = true;
            try
            {
                if (mouseSensSlider != null) mouseSensSlider.value = s.mouseSensitivity;
                if (adsSensSlider != null) adsSensSlider.value = s.adsSensitivityMultiplier;
                if (masterVolSlider != null) masterVolSlider.value = s.masterVolume;
                if (musicVolSlider != null) musicVolSlider.value = s.musicVolume;
            }
            finally
            {
                suppressSettingsCallbacks = false;
            }

            if (sensValueLabel != null) sensValueLabel.text = $"{s.mouseSensitivity:0.00}";
            if (adsSensValueLabel != null) adsSensValueLabel.text = $"{s.adsSensitivityMultiplier:0.00}";
            if (masterVolValueLabel != null) masterVolValueLabel.text = $"{Mathf.RoundToInt(s.masterVolume * 100f)}%";
            if (musicVolValueLabel != null) musicVolValueLabel.text = $"{Mathf.RoundToInt(s.musicVolume * 100f)}%";
            if (defaultViewBtnLabel != null) defaultViewBtnLabel.text = s.defaultFirstPerson ? "VIEW: FIRST-PERSON (FPS)" : "VIEW: THIRD-PERSON (TPS)";
            if (invertYBtnLabel != null) invertYBtnLabel.text = $"INVERT Y: {(s.invertY ? "ON" : "OFF")}";
            if (qualityBtnLabel != null) qualityBtnLabel.text = $"QUALITY: {s.graphicsPreset.ToString().ToUpperInvariant()}";
        }

        private void SetStatus(string msg)
        {
            preserveStatusMessage = !string.IsNullOrEmpty(msg);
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
