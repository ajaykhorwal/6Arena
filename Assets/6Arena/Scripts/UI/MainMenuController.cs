using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Settings;
using UnityEngine;
using UnityEngine.UI;

namespace SixArena.UI
{
    public enum MainMenuScreen : byte
    {
        Home = 0,
        Lobby = 1,
        CharacterSelect = 2,
        Inventory = 3,
        Settings = 4,
        Profile = 5,
        MatchHistory = 6
    }

    /// <summary>
    /// Controls Main Menu navigation, Character Selection (10 realistic characters),
    /// Settings/Profile persistence, Match History display, and NGO Lobby actions.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [Header("Screen Panels")]
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private GameObject characterSelectPanel;
        [SerializeField] private GameObject inventoryPanel;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private GameObject profilePanel;
        [SerializeField] private GameObject matchHistoryPanel;

        [Header("Optional Text Readouts")]
        [SerializeField] private Text selectedCharacterLabel;
        [SerializeField] private Text lobbyPlayersLabel;
        [SerializeField] private Text lobbyStatusLabel;
        [SerializeField] private Text matchHistoryLabel;
        [SerializeField] private InputField joinIpInput;
        [SerializeField] private InputField playerNameInput;

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ShowScreen(MainMenuScreen.Home);
            RefreshCharacterLabel();
            if (playerNameInput != null)
                playerNameInput.text = PlayerProfileService.Settings.playerName;
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated += RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged += SetStatus;
                LobbyManager.Instance.StartLanDiscoveryListener();
            }
        }

        private void OnDestroy()
        {
            if (LobbyManager.Instance != null)
            {
                LobbyManager.Instance.LobbyUpdated -= RefreshLobbyUi;
                LobbyManager.Instance.StatusMessageChanged -= SetStatus;
            }
        }

        public void OnPlayClicked() => ShowScreen(MainMenuScreen.Lobby);
        public void OnCharacterSelectClicked() => ShowScreen(MainMenuScreen.CharacterSelect);
        public void OnInventoryClicked() => ShowScreen(MainMenuScreen.Inventory);
        public void OnSettingsClicked() => ShowScreen(MainMenuScreen.Settings);
        public void OnProfileClicked() => ShowScreen(MainMenuScreen.Profile);
        public void OnMatchHistoryClicked()
        {
            ShowScreen(MainMenuScreen.MatchHistory);
            RefreshMatchHistoryUi();
        }
        public void OnBackHomeClicked() => ShowScreen(MainMenuScreen.Home);

        public void OnExitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OnSelectCharacter(int index)
        {
            if (LobbyManager.Instance != null)
                LobbyManager.Instance.SelectCharacterInLobby((byte)index);
            else if (GameManager.Instance != null)
                GameManager.Instance.SetSelectedCharacter(index);
            RefreshCharacterLabel();
        }

        public void OnSaveProfileName()
        {
            if (playerNameInput == null)
                return;
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.playerName = playerNameInput.text;
            PlayerProfileService.SaveSettings(s);
        }

        public void OnCreateRoomClicked() => LobbyManager.Instance?.CreateRoom(GameConstants.DefaultGamePort);

        public void OnJoinRoomClicked()
        {
            string ip = joinIpInput != null && !string.IsNullOrWhiteSpace(joinIpInput.text)
                ? joinIpInput.text.Trim()
                : "127.0.0.1";
            LobbyManager.Instance?.JoinRoom(ip, GameConstants.DefaultGamePort);
        }

        public void OnQuickMatchClicked() => LobbyManager.Instance?.QuickMatch();
        public void OnToggleReadyClicked() => LobbyManager.Instance?.ToggleReady();
        public void OnStartMatchClicked() => LobbyManager.Instance?.HostStartMatch();

        public void ShowScreen(MainMenuScreen screen)
        {
            SetActiveSafe(homePanel, screen == MainMenuScreen.Home);
            SetActiveSafe(lobbyPanel, screen == MainMenuScreen.Lobby);
            SetActiveSafe(characterSelectPanel, screen == MainMenuScreen.CharacterSelect);
            SetActiveSafe(inventoryPanel, screen == MainMenuScreen.Inventory);
            SetActiveSafe(settingsPanel, screen == MainMenuScreen.Settings);
            SetActiveSafe(profilePanel, screen == MainMenuScreen.Profile);
            SetActiveSafe(matchHistoryPanel, screen == MainMenuScreen.MatchHistory);
        }

        private void RefreshCharacterLabel()
        {
            if (selectedCharacterLabel == null)
                return;
            int idx = Mathf.Clamp(PlayerProfileService.Settings.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1);
            selectedCharacterLabel.text = $"Selected Character: {GameManager.CharacterNames[idx]} (#{idx + 1}/10)";
        }

        private void RefreshLobbyUi()
        {
            if (lobbyPlayersLabel == null || LobbyManager.Instance == null || LobbyManager.Instance.Players == null)
                return;

            var sb = new System.Text.StringBuilder();
            foreach (LobbyPlayerState p in LobbyManager.Instance.Players)
            {
                string charName = p.CharacterIndex < GameManager.CharacterNames.Length
                    ? GameManager.CharacterNames[p.CharacterIndex]
                    : "Soldier";
                sb.AppendLine($"{p.PlayerName} | {charName} | {(p.IsReady ? "READY" : "WAITING")}");
            }
            lobbyPlayersLabel.text = sb.ToString();
        }

        private void RefreshMatchHistoryUi()
        {
            if (matchHistoryLabel == null)
                return;
            var sb = new System.Text.StringBuilder();
            foreach (MatchHistoryEntry e in PlayerProfileService.MatchHistory)
                sb.AppendLine($"#{e.placement}/{e.totalPlayers} | Kills: {e.kills} | Dmg: {e.damageDealt:0} | {e.survivalSeconds:0}s");
            matchHistoryLabel.text = sb.Length > 0 ? sb.ToString() : "No matches played yet.";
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
    }
}
