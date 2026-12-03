using System;
using System.Collections.Generic;
using SixArena.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Optional headless Dedicated Server bootstrapper triggered via CLI flags
    /// (-server / --server, --port 7777, --maxPlayers 6, --udp, --name "6Arena LAN").
    /// Runs slotless (0 player avatars for server) over WebSockets at 60 Hz.
    /// </summary>
    public sealed class DedicatedServerBootstrap : MonoBehaviour
    {
        private static DedicatedServerBootstrap instance;
        private static bool initialized;

        private ushort serverPort = GameConstants.DefaultGamePort;
        private int maxPlayers = GameConstants.MaxPlayers;
        private bool useWebSockets = true;
        private string serverName = "6Arena Dedicated LAN";
        private bool started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CheckLaunchArguments()
        {
            if (initialized)
                return;
            initialized = true;

            if (!HasServerFlag(Environment.GetCommandLineArgs()))
                return;

            var go = new GameObject("DedicatedServerBootstrap");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DedicatedServerBootstrap>();
            instance.ParseArgsAndStart(Environment.GetCommandLineArgs());
        }

        private static bool HasServerFlag(string[] args)
        {
            if (args == null)
                return false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "-server", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--server", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void ParseArgsAndStart(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if ((string.Equals(a, "--port", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-port", StringComparison.OrdinalIgnoreCase)) &&
                    i + 1 < args.Length && ushort.TryParse(args[i + 1], out ushort parsedPort) && parsedPort > 0)
                {
                    serverPort = parsedPort;
                }
                else if ((string.Equals(a, "--maxPlayers", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-maxPlayers", StringComparison.OrdinalIgnoreCase)) &&
                         i + 1 < args.Length && int.TryParse(args[i + 1], out int parsedMax))
                {
                    maxPlayers = Mathf.Clamp(parsedMax, 2, GameConstants.MaxPlayers);
                }
                else if (string.Equals(a, "--name", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    serverName = args[i + 1];
                }
                else if (string.Equals(a, "--udp", StringComparison.OrdinalIgnoreCase))
                {
                    useWebSockets = false;
                }
                else if (string.Equals(a, "--ws", StringComparison.OrdinalIgnoreCase))
                {
                    useWebSockets = true;
                }
            }

            Application.runInBackground = true;
            Application.targetFrameRate = GameConstants.ServerSimulationTickRate;
            AudioListener.volume = 0f;

            SceneManager.sceneLoaded += OnSceneLoaded;
            TryStartDedicatedServer();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode _)
        {
            if (!started)
                TryStartDedicatedServer();
        }

        private void TryStartDedicatedServer()
        {
            if (started || NetworkSessionManager.Instance == null)
                return;

            NetworkSessionManager.Instance.SetUseWebSockets(useWebSockets);
            NetworkSessionManager.Instance.ConfigureMaxPlayers(maxPlayers);
            bool ok = NetworkSessionManager.Instance.StartDedicatedServerSession("0.0.0.0", serverPort);
            if (!ok)
            {
                Debug.LogError("[6ArenaServer] Failed to start Dedicated Server session.");
                return;
            }

            started = true;
            if (LobbyManager.Instance != null)
                LobbyManager.Instance.ConfigureServerMetadata(serverName, serverPort);

            List<string> ips = NetworkSessionManager.GetLocalLanIPv4Addresses();
            string ipList = ips.Count > 0 ? string.Join(", ", ips) : "127.0.0.1";
            Debug.Log($"[6ArenaServer] Dedicated Server '{serverName}' LIVE | Transport={(useWebSockets ? "WebSocket" : "UDP")} | Port={serverPort} | MaxPlayers={maxPlayers} | LAN IPs=[{ipList}]");
        }
    }
}
