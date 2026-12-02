using System;
using SixArena.Core;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Persistent high-level application coordinator for scene routing, match configuration,
    /// and player selection state across MainMenu, Lobby, and Battlefield.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameManager : MonoBehaviour
    {
        public static readonly string[] CharacterNames =
        {
            "Soldier", "Cyborg", "SciFiSoldier", "Ninja", "Samurai",
            "ManBase", "WomanBase", "CasualMan", "Pirate", "Astronaut"
        };

        [SerializeField] private MatchConfig activeConfig = default;

        public static GameManager Instance { get; private set; }
        public MatchConfig ActiveConfig => activeConfig;
        public byte SelectedCharacterIndex => (byte)Mathf.Clamp(PlayerProfileService.Settings.selectedCharacterIndex, 0, CharacterNames.Length - 1);

        public event Action<MatchPhase> PhaseChanged;
        public MatchPhase CurrentPhase { get; private set; } = MatchPhase.Lobby;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (string.IsNullOrEmpty(activeConfig.serverName))
                activeConfig = MatchConfig.CreateDefault();

            PlayerProfileService.ApplyRuntimeSettings(PlayerProfileService.Settings);
        }

        public void SetSelectedCharacter(int index)
        {
            PlayerUserSettings settings = PlayerProfileService.Settings;
            settings.selectedCharacterIndex = Mathf.Clamp(index, 0, CharacterNames.Length - 1);
            PlayerProfileService.SaveSettings(settings);
        }

        public void SetMatchPhase(MatchPhase phase)
        {
            if (CurrentPhase == phase)
                return;
            CurrentPhase = phase;
            PhaseChanged?.Invoke(phase);
        }

        public void LoadSceneAuthoritative(string sceneName)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.SceneManager != null)
                NetworkManager.Singleton.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            else
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }

        public void ReturnToLobby()
        {
            if (NetworkSessionManager.Instance != null)
                NetworkSessionManager.Instance.ShutdownSession();

            SetMatchPhase(MatchPhase.Lobby);
            SceneManager.LoadScene(GameConstants.SceneMainMenu, LoadSceneMode.Single);
        }
    }
}
