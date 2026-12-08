using SixArena.Combat;
using SixArena.Multiplayer;
using SixArena.Player;
using SixArena.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Editor
{
    [InitializeOnLoad]
    internal static class BattlefieldPlayModeBootstrap
    {
        internal const string SelectedCharacterPrefKey = "SixArena_SelectedRealisticCharacter";
        private const string BattlefieldScenePath = "Assets/6Arena/Scenes/Battlefield/Battlefield.unity";
        private const string RealisticPrefabRoot = "Assets/6Arena/Prefabs/Characters/Realistic";
        private const string DefaultRealisticId = "SciFiSoldier";
        private const string FallbackPlayerPrefabPath = "Assets/6Arena/Prefabs/Characters/Realistic/SciFiSoldier.prefab";
        private const string SpawnPointName = "Spawn_SW_OpenValley";
        private const string PreviewCameraName = "BattlefieldPreviewCamera";

        private static bool setupAttempted;

        static BattlefieldPlayModeBootstrap()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                setupAttempted = false;
                return;
            }

            if (state != PlayModeStateChange.EnteredPlayMode || setupAttempted)
                return;

            setupAttempted = true;
            if (SceneManager.GetActiveScene().path != BattlefieldScenePath)
                return;

            DisablePreviewCamera();

            if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
                return;

            foreach (CharacterOwnership ownership in Object.FindObjectsByType<CharacterOwnership>(FindObjectsSortMode.None))
            {
                if (ownership.IsLocallyOwned)
                {
                    Debug.Log("[6Arena] Battlefield already has a locally owned character; skipping player spawn.");
                    return;
                }
            }

            SpawnLocalPlayer();
        }

        private static void DisablePreviewCamera()
        {
            GameObject previewObject = GameObject.Find(PreviewCameraName);
            if (previewObject == null)
                return;

            Camera previewCamera = previewObject.GetComponent<Camera>();
            if (previewCamera != null)
                previewCamera.enabled = false;
            AudioListener previewListener = previewObject.GetComponent<AudioListener>();
            if (previewListener != null)
                previewListener.enabled = false;
            previewObject.tag = "Untagged";
        }

        private static void SpawnLocalPlayer()
        {
            GameObject spawnObject = GameObject.Find(SpawnPointName);
            if (spawnObject == null)
            {
                Debug.LogError($"[6Arena] Cannot spawn Battlefield player: {SpawnPointName} was not found.");
                return;
            }

            GameObject prefab = ResolvePlayerPrefab(out string resolvedPath);
            if (prefab == null)
            {
                Debug.LogError($"[6Arena] Cannot spawn Battlefield player: prefab not found at {resolvedPath}.");
                return;
            }

            CharacterOwnership prefabOwnership = prefab.GetComponent<CharacterOwnership>();
            ThirdPersonCameraController prefabCameraController = prefab.GetComponent<ThirdPersonCameraController>();
            if (prefabOwnership == null || prefabCameraController == null || prefabCameraController.PlayerCamera == null)
            {
                Debug.LogError($"[6Arena] Player prefab '{prefab.name}' is missing its ownership or gameplay camera setup.");
                return;
            }

            Vector3 spawnPosition = spawnObject.transform.position + Vector3.up * 0.08f;
            GameObject player = Object.Instantiate(prefab, spawnPosition, spawnObject.transform.rotation);
            player.name = "LocalCharacter_Battlefield";

            ThirdPersonCameraController cameraController = player.GetComponent<ThirdPersonCameraController>();
            cameraController.PlayerCamera.gameObject.tag = "MainCamera";
            player.GetComponent<CharacterOwnership>().SetOwnership(0, true);

            PlayerUserSettings settings = PlayerProfileService.Settings;
            WeaponController wc = player.GetComponent<WeaponController>();
            if (wc != null)
                wc.ConfigureMatchLoadout(settings.selectedPrimaryWeaponId, settings.selectedSecondaryWeaponId, notifyNetwork: false);

            Debug.Log($"[6Arena] Spawned locally owned '{prefab.name}' at {spawnPosition:F2}.");
        }

        private static GameObject ResolvePlayerPrefab(out string resolvedPath)
        {
            PlayerUserSettings profile = PlayerProfileService.Settings;
            if (profile != null && GameManager.CharacterNames.Length > 0)
            {
                int idx = Mathf.Clamp(profile.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1);
                string profileId = GameManager.CharacterNames[idx];
                resolvedPath = $"{RealisticPrefabRoot}/{profileId}.prefab";
                GameObject fromLobby = AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
                if (fromLobby != null)
                    return fromLobby;
            }

            string selectedId = EditorPrefs.GetString(SelectedCharacterPrefKey, DefaultRealisticId);
            if (!string.IsNullOrWhiteSpace(selectedId))
            {
                resolvedPath = $"{RealisticPrefabRoot}/{selectedId}.prefab";
                GameObject selected = AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
                if (selected != null)
                    return selected;
            }

            resolvedPath = $"{RealisticPrefabRoot}/{DefaultRealisticId}.prefab";
            GameObject defaultRealistic = AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
            if (defaultRealistic != null)
                return defaultRealistic;

            resolvedPath = FallbackPlayerPrefabPath;
            return AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
        }
    }
}
