using SixArena.Core;
using SixArena.Player;
using SixArena.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Ensures gameplay scenes (Battlefield, CharacterTest) always have the BattleRoyaleHudController active
    /// and disables static preview cameras when launched through the networked lobby.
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

            bool isGameplayScene = scene.name == GameConstants.SceneBattlefield || scene.name == "CharacterTest";
            if (!isGameplayScene)
                return;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && scene.name == GameConstants.SceneBattlefield)
            {
                GameObject preview = GameObject.Find("BattlefieldPreviewCamera");
                if (preview != null)
                {
                    Camera cam = preview.GetComponent<Camera>();
                    if (cam != null) cam.enabled = false;
                    AudioListener al = preview.GetComponent<AudioListener>();
                    if (al != null) al.enabled = false;
                    preview.tag = "Untagged";
                }
            }

            if (Object.FindFirstObjectByType<BattleRoyaleHudController>() == null)
            {
                var hudGo = new GameObject("BattleRoyaleHUD_Runtime");
                hudGo.AddComponent<BattleRoyaleHudController>();
            }
        }
    }
}
