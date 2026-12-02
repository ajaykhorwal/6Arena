using System;
using System.Collections.Generic;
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
        public bool isConnected;
    }

    /// <summary>
    /// Manages Netcode for GameObjects (NGO) Host/Server/Client transport connections,
    /// player connection approval, unique IDs, disconnect/reconnect tracking, and spawn routing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkSessionManager : MonoBehaviour
    {
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private UnityTransport transport;
        [SerializeField] private GameObject[] characterNetworkPrefabs;
        [SerializeField] private int maxConnectedPlayers = GameConstants.MaxPlayers;

        private readonly Dictionary<ulong, ConnectedPlayerSession> activeSessions = new Dictionary<ulong, ConnectedPlayerSession>();
        private readonly Dictionary<string, ConnectedPlayerSession> sessionsByGuid = new Dictionary<string, ConnectedPlayerSession>();

        public static NetworkSessionManager Instance { get; private set; }
        public IReadOnlyDictionary<ulong, ConnectedPlayerSession> ActiveSessions => activeSessions;
        public bool IsRunning => networkManager != null && (networkManager.IsListening || networkManager.IsConnectedClient);

        public event Action<ConnectedPlayerSession> PlayerJoined;
        public event Action<ulong> PlayerLeft;
        public event Action<string> ConnectionFailed;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (networkManager == null)
            {
                networkManager = GetComponent<NetworkManager>();
                if (networkManager == null)
                    networkManager = NetworkManager.Singleton;
            }
            if (transport == null && networkManager != null)
                transport = networkManager.GetComponent<UnityTransport>();
        }

        private void OnEnable()
        {
            if (networkManager == null)
                return;

            networkManager.ConnectionApprovalCallback += HandleConnectionApproval;
            networkManager.OnClientConnectedCallback += HandleClientConnected;
            networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            networkManager.OnTransportFailure += HandleTransportFailure;
        }

        private void OnDisable()
        {
            if (networkManager == null)
                return;

            networkManager.ConnectionApprovalCallback -= HandleConnectionApproval;
            networkManager.OnClientConnectedCallback -= HandleClientConnected;
            networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            networkManager.OnTransportFailure -= HandleTransportFailure;
        }

        public bool StartHostSession(string bindAddress, ushort port, string playerName, byte characterIndex, string playerGuid = null)
        {
            if (!PrepareTransport(bindAddress, port, true))
                return false;

            PrepareConnectionPayload(playerName, characterIndex, playerGuid);
            return networkManager.StartHost();
        }

        public bool StartDedicatedServerSession(string bindAddress, ushort port)
        {
            if (!PrepareTransport(bindAddress, port, true))
                return false;

            return networkManager.StartServer();
        }

        public bool StartClientSession(string serverAddress, ushort port, string playerName, byte characterIndex, string playerGuid = null)
        {
            if (!PrepareTransport(serverAddress, port, false))
                return false;

            PrepareConnectionPayload(playerName, characterIndex, playerGuid);
            return networkManager.StartClient();
        }

        public void ShutdownSession()
        {
            if (networkManager != null && networkManager.IsListening)
                networkManager.Shutdown();

            activeSessions.Clear();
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
            {
                ConnectionFailed?.Invoke("UnityTransport component is missing.");
                return false;
            }

            string targetIp = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            ushort targetPort = port == 0 ? GameConstants.DefaultGamePort : port;
            if (isServer)
                transport.SetConnectionData("0.0.0.0", targetPort, "0.0.0.0");
            else
                transport.SetConnectionData(targetIp, targetPort);

            networkManager.NetworkConfig.ConnectionApproval = true;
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
            if (activeSessions.Count >= maxConnectedPlayers)
            {
                response.Approved = false;
                response.Reason = "Room is full (6/6 players).";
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

        private void HandleClientConnected(ulong clientId)
        {
            if (activeSessions.TryGetValue(clientId, out ConnectedPlayerSession session))
                PlayerJoined?.Invoke(session);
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
                ConnectionFailed?.Invoke("Disconnected from server.");
        }

        private void HandleTransportFailure()
        {
            ConnectionFailed?.Invoke("Network transport failure.");
        }
    }
}
