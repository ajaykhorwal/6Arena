using SixArena.Combat;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Movement;
using SixArena.Player;
using SixArena.Settings;
using SixArena.UI;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Editor.BRIsland
{
    /// <summary>
    /// Isolated Editor Play Mode bootstrap for testing 6ARENA BR Island using the actual
    /// Realistic player character prefab, FPS/TPS ThirdPersonCameraController, and CharacterMotor
    /// when pressing Play directly inside BRIsland.unity without disrupting Battlefield or multiplayer.
    /// </summary>
    [InitializeOnLoad]
    internal static class BRIslandPlayModeBootstrap
    {
        private const string RealisticPrefabRoot = "Assets/6Arena/Prefabs/Characters/Realistic";
        private const string DefaultRealisticId = "SciFiSoldier";
        private const string PreviewCameraName = "BRIslandPreviewCamera";
        private const string ParachuteTestPreference = "SixArena_BRIsland_ParachuteTest";
        private static bool setupAttempted;
        private static GameObject parachuteTestPlayer;

        static BRIslandPlayModeBootstrap()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        [MenuItem("6Arena/Maps/Test BR Island With Player", priority = 22)]
        public static void TestBRIslandWithPlayerMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                return;
            }

            if (SceneManager.GetActiveScene().path != BRIslandMapGenerator.ScenePath)
                EditorSceneManager.OpenScene(BRIslandMapGenerator.ScenePath, OpenSceneMode.Single);

            EditorApplication.isPlaying = true;
        }

        [MenuItem("6Arena/Maps/Test Parachute Drop on BR Island", priority = 23)]
        public static void TestParachuteDropMenu()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                return;
            }

            if (SceneManager.GetActiveScene().path != BRIslandMapGenerator.ScenePath)
                EditorSceneManager.OpenScene(BRIslandMapGenerator.ScenePath, OpenSceneMode.Single);

            EditorPrefs.SetBool(ParachuteTestPreference, true);
            EditorApplication.isPlaying = true;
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
            if (SceneManager.GetActiveScene().path != BRIslandMapGenerator.ScenePath)
                return;

            DisablePreviewCamera();

            // Preserve active Host / Client multiplayer sessions if NGO is running
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                return;

            foreach (CharacterOwnership existing in Object.FindObjectsByType<CharacterOwnership>(FindObjectsSortMode.None))
            {
                if (existing.IsLocallyOwned)
                    return;
            }

            bool parachuteTest = EditorPrefs.GetBool(ParachuteTestPreference, false);
            EditorPrefs.SetBool(ParachuteTestPreference, false);
            SpawnActualTestPlayer(parachuteTest);
            EnsureHud();
        }

        private static void DisablePreviewCamera()
        {
            GameObject preview = GameObject.Find(PreviewCameraName);
            if (preview == null) return;

            var cam = preview.GetComponent<Camera>();
            if (cam != null) cam.enabled = false;
            var al = preview.GetComponent<AudioListener>();
            if (al != null) al.enabled = false;
            preview.tag = "Untagged";
        }

        private static void SpawnActualTestPlayer(bool parachuteTest = false)
        {
            GameObject spawnObj = GameObject.Find("SpawnPoint_01") ?? GameObject.FindGameObjectWithTag(GameConstants.TagSpawnPoint);
            Vector3 spawnPos = spawnObj != null ? spawnObj.transform.position + Vector3.up * 0.08f : new Vector3(62f, 10f, 184f);
            if (parachuteTest)
                spawnPos += Vector3.up * 24f;
            Quaternion spawnRot = spawnObj != null ? spawnObj.transform.rotation : Quaternion.identity;

            GameObject prefab = ResolveActualCharacterPrefab(out string resolvedPath);
            if (prefab == null)
            {
                Debug.LogError($"[6Arena] Cannot spawn BRIsland test player: character prefab missing at {resolvedPath}.");
                return;
            }

            GameObject player = Object.Instantiate(prefab, spawnPos, spawnRot);
            player.name = $"TestPlayer_{prefab.name}_BRIsland";

            // Offline Play Mode test: disable NGO components cleanly (mirrors BattlefieldRuntimeInitializer)
            var pnc = player.GetComponent<PlayerNetworkController>();
            if (pnc != null) pnc.enabled = false;
            var netObj = player.GetComponent<NetworkObject>();
            if (netObj != null) netObj.enabled = false;

            var camCtrl = player.GetComponent<ThirdPersonCameraController>();
            if (camCtrl != null && camCtrl.PlayerCamera != null)
                camCtrl.PlayerCamera.gameObject.tag = "MainCamera";

            var ownership = player.GetComponent<CharacterOwnership>();
            if (ownership != null)
                ownership.SetOwnership(0, true);

            CharacterHealth health = player.GetComponent<CharacterHealth>();
            if (health != null)
                health.SetKnockdownEnabled(true);

            if (parachuteTest)
            {
                CharacterMotor motor = player.GetComponent<CharacterMotor>();
                if (motor != null)
                    motor.SetParachuteMode(true);
                ParachuteVisual parachute = player.GetComponent<ParachuteVisual>();
                if (parachute == null)
                    parachute = player.AddComponent<ParachuteVisual>();
                parachute.SetDeployed(true);
                parachuteTestPlayer = player;
                EditorApplication.update -= TickParachuteTest;
                EditorApplication.update += TickParachuteTest;
            }

            PlayerUserSettings settings = PlayerProfileService.Settings;
            var wc = player.GetComponent<WeaponController>();
            if (wc != null && settings != null)
            {
                wc.ConfigureMatchLoadout(settings.selectedPrimaryWeaponId, settings.selectedSecondaryWeaponId, notifyNetwork: false);
            }

            Debug.Log($"[6Arena] Spawned actual character '{prefab.name}' on BRIsland at {spawnPos:F2} (FPS/TPS toggle active via V).");
        }

        private static void TickParachuteTest()
        {
            if (!EditorApplication.isPlaying || parachuteTestPlayer == null)
            {
                EditorApplication.update -= TickParachuteTest;
                parachuteTestPlayer = null;
                return;
            }

            CharacterMotor motor = parachuteTestPlayer.GetComponent<CharacterMotor>();
            if (motor != null && motor.IsParachuting)
                return;

            ParachuteVisual parachute = parachuteTestPlayer.GetComponent<ParachuteVisual>();
            if (parachute != null)
                parachute.SetDeployed(false);
            EditorApplication.update -= TickParachuteTest;
            parachuteTestPlayer = null;
        }

        private static void EnsureHud()
        {
            if (Object.FindFirstObjectByType<BattleRoyaleHudController>() == null)
            {
                var hud = new GameObject("BattleRoyaleHUD_BRIslandTest");
                hud.AddComponent<BattleRoyaleHudController>();
            }
        }

        private static GameObject ResolveActualCharacterPrefab(out string resolvedPath)
        {
            PlayerUserSettings profile = PlayerProfileService.Settings;
            if (profile != null && GameManager.CharacterNames.Length > 0)
            {
                int idx = Mathf.Clamp(profile.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1);
                string profileId = GameManager.CharacterNames[idx];
                resolvedPath = $"{RealisticPrefabRoot}/{profileId}.prefab";
                var fromProfile = AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
                if (fromProfile != null) return fromProfile;
            }

            string editorId = EditorPrefs.GetString(BattlefieldPlayModeBootstrap.SelectedCharacterPrefKey, DefaultRealisticId);
            if (!string.IsNullOrWhiteSpace(editorId))
            {
                resolvedPath = $"{RealisticPrefabRoot}/{editorId}.prefab";
                var fromEditor = AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
                if (fromEditor != null) return fromEditor;
            }

            resolvedPath = $"{RealisticPrefabRoot}/{DefaultRealisticId}.prefab";
            return AssetDatabase.LoadAssetAtPath<GameObject>(resolvedPath);
        }
    }
}
