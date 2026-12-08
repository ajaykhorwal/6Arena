using SixArena.Combat;
using SixArena.Core;
using SixArena.Player;
using SixArena.Settings;
using SixArena.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Integrates Lobby / Training launches into Battlefield.unity:
    /// disables static preview cameras, ensures BattleRoyaleHudController is active,
    /// and spawns the selected fighter + 2-gun loadout when entering solo Training from Lobby.
    /// </summary>
    public static class BattlefieldRuntimeInitializer
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            HandleActiveScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode _) => HandleActiveScene(scene);

        private static void HandleActiveScene(Scene scene)
        {
            if (!scene.IsValid())
                return;

            bool isBattlefield = scene.name == GameConstants.SceneBattlefield;
            bool isBrIsland = scene.name == GameConstants.SceneBRIsland;
            bool isGameplayScene = isBattlefield || isBrIsland || scene.name == "CharacterTest";
            if (!isGameplayScene)
                return;

            bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool isTrainingLaunch = GameManager.Instance != null && GameManager.Instance.IsTrainingLaunch;

            if (isBattlefield || isBrIsland)
                DisablePreviewCameras();

            if (isBattlefield && !isNetworked && isTrainingLaunch)
                SpawnTrainingPlayerFromLobby();

            if (!isNetworked && (isBattlefield || isBrIsland || scene.name == "CharacterTest"))
            {
                ResolveSpawnPoint(out Vector3 playerPos, out _);
                SmartTrainingBot.SpawnSmartBotSquad(playerPos, GameManager.Instance != null ? GameManager.Instance.RegisteredCharacterPrefabs : null);
            }

            if ((isBattlefield || isBrIsland) && !isNetworked && ZoneManager.Instance == null)
            {
                var zoneGo = new GameObject("TrainingZoneSystem");
                ZoneManager zm = zoneGo.AddComponent<ZoneManager>();
                zoneGo.AddComponent<SafeZoneVisualizer>();
                zm.InitializeOfflineZone();
            }

            if (Object.FindFirstObjectByType<BattleRoyaleHudController>() == null)
            {
                var hudGo = new GameObject("BattleRoyaleHUD_Runtime");
                hudGo.AddComponent<BattleRoyaleHudController>();
            }
        }

        private static void DisablePreviewCameras()
        {
            DisablePreviewCamera("BattlefieldPreviewCamera");
            DisablePreviewCamera("BRIslandPreviewCamera");
        }

        private static void DisablePreviewCamera(string objectName)
        {
            GameObject preview = GameObject.Find(objectName);
            if (preview == null)
                return;

            Camera cam = preview.GetComponent<Camera>();
            if (cam != null) cam.enabled = false;
            AudioListener al = preview.GetComponent<AudioListener>();
            if (al != null) al.enabled = false;
            preview.tag = "Untagged";
        }

        private static void SpawnTrainingPlayerFromLobby()
        {
            GameManager.Instance?.ClearTrainingLaunchFlag();

            foreach (CharacterOwnership existing in Object.FindObjectsByType<CharacterOwnership>(FindObjectsSortMode.None))
            {
                if (existing.IsLocallyOwned)
                    return;
            }

            PlayerNetworkController[] pool = GameManager.Instance != null ? GameManager.Instance.RegisteredCharacterPrefabs : null;
            if (pool == null || pool.Length == 0)
            {
                Debug.LogWarning("[6Arena] Cannot spawn Training fighter: RegisteredCharacterPrefabs is empty.");
                return;
            }

            PlayerUserSettings settings = PlayerProfileService.Settings;
            int idx = Mathf.Clamp(settings.selectedCharacterIndex, 0, pool.Length - 1);
            PlayerNetworkController prefab = pool[idx];
            if (prefab == null)
                return;

            ResolveSpawnPoint(out Vector3 spawnPos, out Quaternion spawnRot);
            PlayerNetworkController player = Object.Instantiate(prefab, spawnPos, spawnRot);
            player.name = $"Training_{GameManager.GetCharacterDisplayName(idx)}";

            // Training runs offline without an NGO session
            player.enabled = false;
            NetworkObject netObj = player.GetComponent<NetworkObject>();
            if (netObj != null)
                netObj.enabled = false;

            ThirdPersonCameraController camCtrl = player.GetComponent<ThirdPersonCameraController>();
            if (camCtrl != null && camCtrl.PlayerCamera != null)
                camCtrl.PlayerCamera.gameObject.tag = "MainCamera";

            CharacterOwnership ownership = player.GetComponent<CharacterOwnership>();
            if (ownership != null)
                ownership.SetOwnership(0, true);

            WeaponController wc = player.GetComponent<WeaponController>();
            if (wc != null)
            {
                wc.ConfigureMatchLoadout(settings.selectedPrimaryWeaponId, settings.selectedSecondaryWeaponId, notifyNetwork: false);
            }
        }

        private static void ResolveSpawnPoint(out Vector3 pos, out Quaternion rot)
        {
            GameObject namedSpawn = GameObject.Find("Spawn_SW_OpenValley");
            if (namedSpawn != null)
            {
                pos = namedSpawn.transform.position + Vector3.up * 0.08f;
                rot = namedSpawn.transform.rotation;
                return;
            }

            GameObject taggedSpawn = GameObject.FindGameObjectWithTag(GameConstants.TagSpawnPoint);
            if (taggedSpawn != null)
            {
                pos = taggedSpawn.transform.position + Vector3.up * 0.08f;
                rot = taggedSpawn.transform.rotation;
                return;
            }

            pos = new Vector3(110f, 15f, 110f);
            rot = Quaternion.identity;
        }
    }
}
