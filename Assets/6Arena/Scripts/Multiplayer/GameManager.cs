using System;
using System.Collections.Generic;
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
            "SciFiSoldier", "Cyborg", "Ninja", "Samurai", "ManBase",
            "WomanBase", "CasualMan", "Pirate", "Astronaut"
        };

        public static readonly string[] CharacterDisplayNames =
        {
            "VECTOR", "KAIRO", "HAYATO", "KENSHIN", "CARLO",
            "SARA", "ALOK", "CORSAIR", "ANDY"
        };

        public static readonly string[] CharacterTitles =
        {
            "Exo Assaulter", "Cyber Vanguard", "Shadow Assassin", "Blade Ronin", "Spec-Ops Merc",
            "Recon Scout", "Street Beat Tactician", "Island Raider", "Orbital Ranger"
        };

        [SerializeField] private MatchConfig activeConfig = default;
        [SerializeField] private PlayerNetworkController[] registeredCharacterPrefabs;
        [SerializeField] private NetworkObject matchSystemsPrefab;

        public static GameManager Instance { get; private set; }
        public MatchConfig ActiveConfig => activeConfig;
        public PlayerNetworkController[] RegisteredCharacterPrefabs => registeredCharacterPrefabs;
        public byte SelectedCharacterIndex => (byte)Mathf.Clamp(PlayerProfileService.Settings.selectedCharacterIndex, 0, CharacterNames.Length - 1);
        public WeaponId SelectedPrimaryWeapon => PlayerProfileService.Settings.selectedPrimaryWeaponId;
        public WeaponId SelectedSecondaryWeapon => PlayerProfileService.Settings.selectedSecondaryWeaponId;

        public event Action<MatchPhase> PhaseChanged;
        public MatchPhase CurrentPhase { get; private set; } = MatchPhase.Lobby;
        public bool IsTrainingLaunch { get; private set; }
        private bool returningToLobby;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (string.IsNullOrEmpty(activeConfig.serverName))
                activeConfig = MatchConfig.CreateDefault();

            PlayerProfileService.ApplyRuntimeSettings(PlayerProfileService.Settings);
            SceneManager.sceneLoaded += OnUnitySceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnUnitySceneLoaded;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkBattlefieldLoaded;
        }

        private void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkBattlefieldLoaded;
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkBattlefieldLoaded;
            }
        }

        private void OnNetworkBattlefieldLoaded(
            string sceneName,
            LoadSceneMode mode,
            List<ulong> clientsCompleted,
            List<ulong> clientsTimedOut)
        {
            if (sceneName != GameConstants.SceneBattlefield && sceneName != GameConstants.SceneBRIsland)
                return;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && MatchManager.Instance == null && matchSystemsPrefab != null)
            {
                NetworkObject spawned = Instantiate(matchSystemsPrefab);
                spawned.Spawn(true);
            }
        }

        public void SetSelectedCharacter(int index)
        {
            PlayerUserSettings settings = PlayerProfileService.Settings;
            settings.selectedCharacterIndex = Mathf.Clamp(index, 0, CharacterNames.Length - 1);
            PlayerProfileService.SaveSettings(settings);
        }

        public void SetSelectedPrimaryWeapon(WeaponId weaponId)
        {
            if (weaponId != WeaponId.AssaultRifle && weaponId != WeaponId.SniperRifle)
                weaponId = WeaponId.AssaultRifle;
            PlayerUserSettings settings = PlayerProfileService.Settings;
            settings.selectedPrimaryWeaponId = weaponId;
            PlayerProfileService.SaveSettings(settings);
        }

        public void SetSelectedSecondaryWeapon(WeaponId weaponId)
        {
            if (weaponId != WeaponId.SMG && weaponId != WeaponId.Shotgun)
                weaponId = WeaponId.SMG;
            PlayerUserSettings settings = PlayerProfileService.Settings;
            settings.selectedSecondaryWeaponId = weaponId;
            PlayerProfileService.SaveSettings(settings);
        }

        public static string GetCharacterDisplayName(int index)
        {
            int clamped = Mathf.Clamp(index, 0, CharacterDisplayNames.Length - 1);
            return CharacterDisplayNames[clamped];
        }

        public static string GetCharacterTitle(int index)
        {
            int clamped = Mathf.Clamp(index, 0, CharacterTitles.Length - 1);
            return CharacterTitles[clamped];
        }

        public static string GetWeaponDisplayName(WeaponId weaponId)
        {
            return weaponId switch
            {
                WeaponId.AssaultRifle => "AKM",
                WeaponId.SniperRifle => "AWM",
                WeaponId.SMG => "UMP45",
                WeaponId.Shotgun => "M1887 Katta",
                WeaponId.CombatKnife => "Combat Knife",
                WeaponId.FragGrenade => "Frag Grenade",
                _ => weaponId.ToString()
            };
        }

        public void SetMatchPhase(MatchPhase phase)
        {
            if (CurrentPhase == phase)
                return;
            CurrentPhase = phase;
            PhaseChanged?.Invoke(phase);
        }

        public void StartTrainingBattlefield()
        {
            if (NetworkSessionManager.Instance != null)
                NetworkSessionManager.Instance.ShutdownSession();

            IsTrainingLaunch = true;
            SetMatchPhase(MatchPhase.InProgress);
            SceneManager.LoadScene(GameConstants.SceneBattlefield, LoadSceneMode.Single);
        }

        public void ClearTrainingLaunchFlag()
        {
            IsTrainingLaunch = false;
        }

        public void LoadSceneAuthoritative(string sceneName)
        {
            IsTrainingLaunch = false;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkBattlefieldLoaded;
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkBattlefieldLoaded;
                NetworkManager.Singleton.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
            else
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
        }

        public void ReturnToLobby()
        {
            if (returningToLobby)
                return;
            returningToLobby = true;
            IsTrainingLaunch = false;
            StartCoroutine(ReturnToLobbyDeferredRoutine());
        }

        private System.Collections.IEnumerator ReturnToLobbyDeferredRoutine()
        {
            // Wait one frame so any calling NGO RPC handler finishes cleanly before Shutdown
            yield return null;

            if (NetworkSessionManager.Instance != null)
            {
                if (NetworkSessionManager.Instance.IsServer)
                    LobbyManager.BroadcastLanCloseStatic(NetworkSessionManager.Instance.CurrentPort);
                NetworkSessionManager.Instance.ShutdownSession();
            }

            float waitElapsed = 0f;
            while (NetworkManager.Singleton != null && NetworkManager.Singleton.ShutdownInProgress && waitElapsed < 0.75f)
            {
                waitElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetMatchPhase(MatchPhase.Lobby);
            returningToLobby = false;
            SceneManager.LoadScene(GameConstants.SceneMainMenu, LoadSceneMode.Single);
        }
    }
}
