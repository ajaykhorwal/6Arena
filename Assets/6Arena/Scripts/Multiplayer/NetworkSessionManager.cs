using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SixArena.Core;
using SixArena.Settings;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace SixArena.Multiplayer
{
    [Serializable]
    public sealed class ConnectedPlayerSession
    {
        public ulong clientId;
        public string playerGuid;
        public string playerName;
        public byte characterIndex;
        public WeaponId primaryWeaponId = WeaponId.AssaultRifle;
        public WeaponId secondaryWeaponId = WeaponId.SMG;
        public byte teamId;
        public bool isConnected;
    }

    /// <summary>
    /// Manages Netcode for GameObjects (NGO) Host/Dedicated Server/Client transport connections
    /// over WebSockets (default) or UDP at 60 Hz, connection approval, LAN IP resolution,
    /// reconnect/disconnect tracking, and RTT telemetry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkSessionManager : MonoBehaviour
    {
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private UnityTransport transport;
        [SerializeField] private GameObject[] characterNetworkPrefabs;
        [SerializeField] private int maxConnectedPlayers = GameConstants.ClassicRoomPlayers;
        [SerializeField] private bool useWebSockets = true;

        private readonly Dictionary<ulong, ConnectedPlayerSession> activeSessions = new Dictionary<ulong, ConnectedPlayerSession>();
        private readonly Dictionary<string, ConnectedPlayerSession> sessionsByGuid = new Dictionary<string, ConnectedPlayerSession>();

        private bool isConnecting;
        private string currentTargetAddress = "127.0.0.1";
        private ushort currentPort = GameConstants.DefaultGamePort;
        private string localPersistentGuid;

        public static NetworkSessionManager Instance { get; private set; }
        public IReadOnlyDictionary<ulong, ConnectedPlayerSession> ActiveSessions => activeSessions;
        public bool IsRunning => networkManager != null && (networkManager.IsListening || networkManager.IsConnectedClient);
        public bool IsServer => networkManager != null && networkManager.IsServer;
        public bool IsHost => networkManager != null && networkManager.IsHost;
        public bool IsClient => networkManager != null && networkManager.IsClient;
        public bool IsConnectedClient => networkManager != null && networkManager.IsConnectedClient;
        public bool IsConnecting => isConnecting && !IsConnectedClient;
        public bool UsingWebSockets => transport != null ? transport.UseWebSockets : useWebSockets;
        public string CurrentServerAddress => currentTargetAddress;
        public ushort CurrentPort => currentPort;
        public int MaxConnectedPlayers => maxConnectedPlayers;
        public MatchMode ActiveMatchMode { get; set; } = MatchMode.BattleRoyale;
        public int ActiveRoomCapacity { get; set; } = GameConstants.ClassicRoomPlayers;

        public event Action<ConnectedPlayerSession> PlayerJoined;
        public event Action<ulong> PlayerLeft;
        public event Action ConnectedToServer;
        public event Action<string> ConnectionFailed;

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
            localPersistentGuid = Guid.NewGuid().ToString("N");

            if (networkManager == null)
            {
                networkManager = GetComponent<NetworkManager>();
                if (networkManager == null)
                    networkManager = NetworkManager.Singleton;
            }
            if (transport == null && networkManager != null)
                transport = networkManager.GetComponent<UnityTransport>();

            useWebSockets = PlayerProfileService.Settings.useWebSockets;
        }

        private void OnEnable()
        {
            if (networkManager == null)
                return;

            networkManager.ConnectionApprovalCallback += HandleConnectionApproval;
            networkManager.OnClientConnectedCallback += HandleClientConnected;
            networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            networkManager.OnTransportFailure += HandleTransportFailure;
            networkManager.OnServerStarted += HandleServerStarted;
        }

        private void OnDisable()
        {
            if (networkManager == null)
                return;

            networkManager.ConnectionApprovalCallback -= HandleConnectionApproval;
            networkManager.OnClientConnectedCallback -= HandleClientConnected;
            networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            networkManager.OnTransportFailure -= HandleTransportFailure;
            networkManager.OnServerStarted -= HandleServerStarted;
        }

        public void SetUseWebSockets(bool enabled)
        {
            useWebSockets = enabled;
            PlayerUserSettings s = PlayerProfileService.Settings;
            s.useWebSockets = enabled;
            PlayerProfileService.SaveSettings(s);
        }

        public void ConfigureMaxPlayers(int maxPlayers)
        {
            maxConnectedPlayers = maxPlayers >= GameConstants.MaxPlayers
                ? GameConstants.MaxPlayers
                : GameConstants.ClassicRoomPlayers;
            ActiveRoomCapacity = maxConnectedPlayers;
        }

        public bool StartHostSession(string bindAddress, ushort port, string playerName, byte characterIndex, string playerGuid = null)
        {
            if (IsRunning)
                ShutdownSession();

            if (!PrepareTransport(bindAddress, port, isServer: true))
                return false;

            PrepareConnectionPayload(playerName, characterIndex, playerGuid ?? localPersistentGuid);
            isConnecting = false;
            bool ok = networkManager.StartHost();
            if (!ok)
                ConnectionFailed?.Invoke($"Failed to start WebSocket Host on port {currentPort}.");
            else
                RegisterLocalHostSession(playerName, characterIndex, playerGuid ?? localPersistentGuid);
            return ok;
        }

        private void RegisterLocalHostSession(string playerName, byte characterIndex, string playerGuid)
        {
            if (networkManager == null || !networkManager.IsHost)
                return;

            string guid = string.IsNullOrWhiteSpace(playerGuid) ? localPersistentGuid : playerGuid;
            PlayerUserSettings settings = PlayerProfileService.Settings;
            var session = new ConnectedPlayerSession
            {
                clientId = networkManager.LocalClientId,
                playerGuid = guid,
                playerName = string.IsNullOrWhiteSpace(playerName) ? "Operator" : playerName.Trim(),
                characterIndex = characterIndex,
                primaryWeaponId = settings.selectedPrimaryWeaponId,
                secondaryWeaponId = settings.selectedSecondaryWeaponId,
                teamId = 0,
                isConnected = true
            };

            activeSessions[session.clientId] = session;
            sessionsByGuid[guid] = session;
        }

        public bool StartDedicatedServerSession(string bindAddress, ushort port)
        {
            if (IsRunning)
                ShutdownSession();

            if (!PrepareTransport(bindAddress, port, isServer: true))
                return false;

            isConnecting = false;
            bool ok = networkManager.StartServer();
            if (!ok)
                ConnectionFailed?.Invoke($"Failed to start Dedicated Server on port {currentPort}.");
            return ok;
        }

        public bool StartClientSession(string serverAddress, ushort port, string playerName, byte characterIndex, string playerGuid = null)
        {
            if (IsRunning)
                ShutdownSession();

            if (!TryParseAddressAndPort(serverAddress, port, out string resolvedIp, out ushort resolvedPort))
            {
                ConnectionFailed?.Invoke($"Invalid server address '{serverAddress}'. Enter a valid LAN IPv4 (e.g. 192.168.1.42).");
                return false;
            }

            if (!PrepareTransport(resolvedIp, resolvedPort, isServer: false))
                return false;

            PrepareConnectionPayload(playerName, characterIndex, playerGuid ?? localPersistentGuid);
            isConnecting = true;
            bool ok = networkManager.StartClient();
            if (!ok)
            {
                isConnecting = false;
                ConnectionFailed?.Invoke($"Could not initiate connection to {resolvedIp}:{resolvedPort}.");
            }
            return ok;
        }

        public void ShutdownSession()
        {
            isConnecting = false;
            if (networkManager != null && networkManager.IsListening && !networkManager.ShutdownInProgress)
                networkManager.Shutdown();

            activeSessions.Clear();
            sessionsByGuid.Clear();
        }

        public ulong GetLocalRttMs()
        {
            if (transport == null || networkManager == null || !networkManager.IsConnectedClient)
                return 0;
            if (networkManager.IsHost && networkManager.IsServer)
                return 0;
            return transport.GetCurrentRtt(NetworkManager.ServerClientId);
        }

        public static string GetBestLanIPv4Address()
        {
            List<string> ips = GetLocalLanIPv4Addresses();
            return ips.Count > 0 ? ips[0] : "127.0.0.1";
        }

        public static List<string> GetLocalLanIPv4Addresses()
        {
            var preferred = new List<string>();
            var fallback = new List<string>();

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up)
                        continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("hyper-v") || desc.Contains("wsl") || desc.Contains("vmware") || desc.Contains("vbox"))
                        continue;

                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                            continue;

                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal))
                            continue;

                        if (ip.StartsWith("192.168.", StringComparison.Ordinal) ||
                            ip.StartsWith("10.", StringComparison.Ordinal) ||
                            IsPrivate172(ip))
                        {
                            if (!preferred.Contains(ip))
                                preferred.Add(ip);
                        }
                        else if (!fallback.Contains(ip))
                        {
                            fallback.Add(ip);
                        }
                    }
                }
            }
            catch
            {
                // Ignore adapter query errors in restricted environments.
            }

            preferred.AddRange(fallback);
            return preferred;
        }

        private static bool IsPrivate172(string ip)
        {
            if (!ip.StartsWith("172.", StringComparison.Ordinal))
                return false;
            string[] parts = ip.Split('.');
            return parts.Length == 4 && int.TryParse(parts[1], out int second) && second >= 16 && second <= 31;
        }

        public static bool TryParseAddressAndPort(string rawInput, ushort fallbackPort, out string resolvedIp, out ushort resolvedPort)
        {
            resolvedPort = fallbackPort == 0 ? GameConstants.DefaultGamePort : fallbackPort;
            resolvedIp = "127.0.0.1";

            if (string.IsNullOrWhiteSpace(rawInput))
                return true;

            string trimmed = rawInput.Trim();
            if (trimmed.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(5);
            else if (trimmed.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(6);

            int slashIdx = trimmed.IndexOf('/');
            if (slashIdx >= 0)
                trimmed = trimmed.Substring(0, slashIdx);

            int colonIdx = trimmed.LastIndexOf(':');
            if (colonIdx > 0 && colonIdx < trimmed.Length - 1 && ushort.TryParse(trimmed.Substring(colonIdx + 1), out ushort parsedPort))
            {
                resolvedPort = parsedPort;
                trimmed = trimmed.Substring(0, colonIdx).Trim();
            }

            if (string.Equals(trimmed, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                resolvedIp = "127.0.0.1";
                return true;
            }

            if (IPAddress.TryParse(trimmed, out IPAddress parsedIp) && parsedIp.AddressFamily == AddressFamily.InterNetwork)
            {
                resolvedIp = parsedIp.ToString();
                return true;
            }

            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(trimmed);
                foreach (IPAddress addr in addrs)
                {
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        resolvedIp = addr.ToString();
                        return true;
                    }
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private bool PrepareTransport(string address, ushort port, bool isServer)
        {
            if (networkManager == null)
                networkManager = NetworkManager.Singleton;
            if (networkManager == null)
            {
                ConnectionFailed?.Invoke("NetworkManager is missing in scene.");
                return false;
            }

            if (transport == null)
                transport = networkManager.GetComponent<UnityTransport>();
            if (transport == null)
                transport = networkManager.NetworkConfig.NetworkTransport as UnityTransport;
            if (transport == null)
            {
                ConnectionFailed?.Invoke("UnityTransport component is missing.");
                return false;
            }

            string targetIp = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            ushort targetPort = port == 0 ? GameConstants.DefaultGamePort : port;

            currentTargetAddress = isServer ? GetBestLanIPv4Address() : targetIp;
            currentPort = targetPort;

            transport.UseWebSockets = useWebSockets;
            transport.HeartbeatTimeoutMS = 4000;
            transport.ConnectTimeoutMS = 3000;
            transport.MaxConnectAttempts = 10;
            transport.DisconnectTimeoutMS = Mathf.RoundToInt(Mathf.Max(20f, GameConstants.DisconnectTimeoutSeconds) * 1000f);
            transport.MaxPacketQueueSize = 4096;
            transport.MaxPayloadSize = 16384;

            if (isServer)
                transport.SetConnectionData(forceOverrideCommandLineArgs: true, ipv4Address: "0.0.0.0", port: targetPort, listenAddress: "0.0.0.0");
            else
                transport.SetConnectionData(forceOverrideCommandLineArgs: true, ipv4Address: targetIp, port: targetPort);

            // Preserve WebSocket path after SetConnectionData (which resets ConnectionAddressData)
            var connData = transport.ConnectionData;
            connData.WebSocketPath = GameConstants.WebSocketPath;
            transport.ConnectionData = connData;

            networkManager.NetworkConfig.ConnectionApproval = true;
            networkManager.NetworkConfig.TickRate = GameConstants.ServerSimulationTickRate;
            networkManager.NetworkConfig.ClientConnectionBufferTimeout = 15;
            return true;
        }

        private void PrepareConnectionPayload(string playerName, byte characterIndex, string playerGuid)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            string guid = string.IsNullOrWhiteSpace(playerGuid) ? Guid.NewGuid().ToString("N") : playerGuid;
            string safeName = string.IsNullOrWhiteSpace(playerName) ? "Operator" : playerName.Trim();
            byte pWeapon = (byte)s.selectedPrimaryWeaponId;
            byte sWeapon = (byte)s.selectedSecondaryWeaponId;
            string payload = $"{guid}|{characterIndex}|{pWeapon}|{sWeapon}|{safeName}";
            networkManager.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(payload);
        }

        private void HandleConnectionApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int connectedPlayers = networkManager != null ? networkManager.ConnectedClientsList.Count : 0;
            int currentPlayerCount = Mathf.Max(activeSessions.Count, connectedPlayers);
            if (currentPlayerCount >= maxConnectedPlayers)
            {
                response.Approved = false;
                response.Reason = $"Room is full ({currentPlayerCount}/{maxConnectedPlayers} players).";
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.CurrentPhase == MatchPhase.InProgress &&
                (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameConstants.SceneBattlefield ||
                 UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameConstants.SceneBRIsland))
            {
                response.Approved = false;
                response.Reason = "Match is already in progress on Battlefield.";
                return;
            }

            string payloadText = request.Payload != null && request.Payload.Length > 0
                ? System.Text.Encoding.UTF8.GetString(request.Payload)
                : string.Empty;
            string[] parts = payloadText.Split('|');
            string guid = parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]) ? parts[0] : request.ClientNetworkId.ToString();
            byte charIdx = parts.Length > 1 && byte.TryParse(parts[1], out byte parsedChar) ? parsedChar : (byte)0;

            WeaponId primaryWeapon = WeaponId.AssaultRifle;
            WeaponId secondaryWeapon = WeaponId.SMG;
            string pName = $"Player_{request.ClientNetworkId}";

            if (parts.Length >= 5)
            {
                if (byte.TryParse(parts[2], out byte pByte) && Enum.IsDefined(typeof(WeaponId), pByte))
                {
                    WeaponId candidate = (WeaponId)pByte;
                    if (candidate == WeaponId.AssaultRifle || candidate == WeaponId.SniperRifle)
                        primaryWeapon = candidate;
                }
                if (byte.TryParse(parts[3], out byte sByte) && Enum.IsDefined(typeof(WeaponId), sByte))
                {
                    WeaponId candidate = (WeaponId)sByte;
                    if (candidate == WeaponId.SMG || candidate == WeaponId.Shotgun)
                        secondaryWeapon = candidate;
                }
                if (!string.IsNullOrWhiteSpace(parts[4]))
                    pName = parts[4];
            }
            else if (parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]))
            {
                pName = parts[2];
            }

            if (sessionsByGuid.TryGetValue(guid, out ConnectedPlayerSession existing))
            {
                if (existing.isConnected && existing.clientId != request.ClientNetworkId)
                {
                    response.Approved = false;
                    response.Reason = "This player is already connected to the room.";
                    return;
                }

                if (existing.clientId != request.ClientNetworkId)
                    activeSessions.Remove(existing.clientId);
                existing.clientId = request.ClientNetworkId;
                existing.characterIndex = charIdx;
                existing.primaryWeaponId = primaryWeapon;
                existing.secondaryWeaponId = secondaryWeapon;
                existing.playerName = pName;
                existing.isConnected = true;
                activeSessions[request.ClientNetworkId] = existing;
            }
            else
            {
                var session = new ConnectedPlayerSession
                {
                    clientId = request.ClientNetworkId,
                    playerGuid = guid,
                    playerName = pName,
                    characterIndex = charIdx,
                    primaryWeaponId = primaryWeapon,
                    secondaryWeaponId = secondaryWeapon,
                    isConnected = true
                };
                activeSessions[request.ClientNetworkId] = session;
                sessionsByGuid[guid] = session;
            }

            response.Approved = true;
            response.CreatePlayerObject = characterNetworkPrefabs == null || characterNetworkPrefabs.Length == 0;
            response.Position = Vector3.up * 2f;
            response.Rotation = Quaternion.identity;
        }

        private void HandleServerStarted()
        {
            isConnecting = false;
            string proto = UsingWebSockets ? "WebSocket" : "UDP";
            Debug.Log($"[6Arena] Server started ({proto} 60Hz) on {currentTargetAddress}:{currentPort}");
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (activeSessions.TryGetValue(clientId, out ConnectedPlayerSession session))
                PlayerJoined?.Invoke(session);

            if (networkManager != null && clientId == networkManager.LocalClientId)
            {
                isConnecting = false;
                ConnectedToServer?.Invoke();
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (activeSessions.TryGetValue(clientId, out ConnectedPlayerSession session))
            {
                session.isConnected = false;
                activeSessions.Remove(clientId);
            }

            PlayerLeft?.Invoke(clientId);
            if (networkManager != null && !networkManager.IsServer && clientId == networkManager.LocalClientId)
            {
                isConnecting = false;
                string reason = !string.IsNullOrWhiteSpace(networkManager.DisconnectReason)
                    ? networkManager.DisconnectReason
                    : $"Disconnected from {currentTargetAddress}:{currentPort}. Check server IP & firewall.";
                ConnectionFailed?.Invoke(reason);
            }
        }

        private void HandleTransportFailure()
        {
            isConnecting = false;
            ConnectionFailed?.Invoke($"WebSocket/Transport failure connecting to {currentTargetAddress}:{currentPort}.");
        }
    }
}
