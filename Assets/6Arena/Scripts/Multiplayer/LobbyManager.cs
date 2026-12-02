using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SixArena.Core;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    public struct LobbyPlayerState : INetworkSerializable, IEquatable<LobbyPlayerState>
    {
        public ulong ClientId;
        public ulong NameChunk0;
        public ulong NameChunk1;
        public ulong NameChunk2;
        public ulong NameChunk3;
        public byte NameLength;
        public byte CharacterIndex;
        public byte PrimaryWeaponId;
        public byte SecondaryWeaponId;
        public bool IsReady;

        public string PlayerName
        {
            get => GetName();
            set => SetName(value);
        }

        public void SetName(string value)
        {
            byte[] src = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(value) ? "Operator" : value.Trim());
            int len = Mathf.Min(32, src.Length);
            byte[] buf = new byte[32];
            Array.Copy(src, buf, len);
            NameLength = (byte)len;
            NameChunk0 = BitConverter.ToUInt64(buf, 0);
            NameChunk1 = BitConverter.ToUInt64(buf, 8);
            NameChunk2 = BitConverter.ToUInt64(buf, 16);
            NameChunk3 = BitConverter.ToUInt64(buf, 24);
        }

        public string GetName()
        {
            if (NameLength == 0)
                return $"Player_{ClientId}";
            byte[] buf = new byte[32];
            Array.Copy(BitConverter.GetBytes(NameChunk0), 0, buf, 0, 8);
            Array.Copy(BitConverter.GetBytes(NameChunk1), 0, buf, 8, 8);
            Array.Copy(BitConverter.GetBytes(NameChunk2), 0, buf, 16, 8);
            Array.Copy(BitConverter.GetBytes(NameChunk3), 0, buf, 24, 8);
            return Encoding.UTF8.GetString(buf, 0, Mathf.Min(32, NameLength));
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref NameChunk0);
            serializer.SerializeValue(ref NameChunk1);
            serializer.SerializeValue(ref NameChunk2);
            serializer.SerializeValue(ref NameChunk3);
            serializer.SerializeValue(ref NameLength);
            serializer.SerializeValue(ref CharacterIndex);
            serializer.SerializeValue(ref PrimaryWeaponId);
            serializer.SerializeValue(ref SecondaryWeaponId);
            serializer.SerializeValue(ref IsReady);
        }

        public bool Equals(LobbyPlayerState other) =>
            ClientId == other.ClientId &&
            NameChunk0 == other.NameChunk0 &&
            NameChunk1 == other.NameChunk1 &&
            NameChunk2 == other.NameChunk2 &&
            NameChunk3 == other.NameChunk3 &&
            NameLength == other.NameLength &&
            CharacterIndex == other.CharacterIndex &&
            PrimaryWeaponId == other.PrimaryWeaponId &&
            SecondaryWeaponId == other.SecondaryWeaponId &&
            IsReady == other.IsReady;
    }

    /// <summary>
    /// Authoritative NGO lobby controller supporting room creation, joining, LAN quick-match discovery,
    /// character synchronization across all 10 characters, ready-up state, and countdown launch.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyManager : NetworkBehaviour
    {
        [SerializeField] private float countdownSeconds = 5f;
        [SerializeField] private int minPlayersToStart = GameConstants.RequiredReadyPlayers;
        [SerializeField] private int maxRoomCapacity = GameConstants.MaxPlayers;

        public NetworkList<LobbyPlayerState> Players { get; private set; }
        public readonly NetworkVariable<bool> CountdownActive = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<float> CountdownRemaining = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<int> RoomCapacity = new NetworkVariable<int>(GameConstants.MaxPlayers);

        private UdpClient lanBroadcaster;
        private UdpClient lanListener;
        private float nextBroadcastTime;
        private readonly List<string> discoveredEndpoints = new List<string>();

        public static LobbyManager Instance { get; private set; }
        public int RequiredPlayersToStart => Mathf.Max(1, minPlayersToStart);
        public IReadOnlyList<string> DiscoveredServers => discoveredEndpoints;

        public event Action LobbyUpdated;
        public event Action<string> StatusMessageChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);
            Players = new NetworkList<LobbyPlayerState>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Players.OnListChanged += _ => LobbyUpdated?.Invoke();

            if (IsServer)
            {
                RoomCapacity.Value = maxRoomCapacity;
                NetworkManager.OnClientConnectedCallback += OnServerClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnServerClientDisconnected;

                foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
                    AddOrUpdatePlayerOnServer(clientId);

                StartLanBroadcast();
            }
            else
            {
                SyncLocalProfileAndLoadoutToServer();
            }

            LobbyUpdated?.Invoke();
        }

        public int GetReadyCount()
        {
            if (Players == null)
                return 0;
            int ready = 0;
            foreach (LobbyPlayerState p in Players)
            {
                if (p.IsReady)
                    ready++;
            }
            return ready;
        }

        public bool AreAllRequiredPlayersReady()
        {
            return Players != null && Players.Count >= RequiredPlayersToStart && GetReadyCount() == Players.Count;
        }

        public void SyncLocalProfileAndLoadoutToServer()
        {
            if (!IsSpawned)
                return;

            PlayerUserSettings s = PlayerProfileService.Settings;
            SubmitLoadoutRpc(
                s.playerName,
                (byte)Mathf.Clamp(s.selectedCharacterIndex, 0, GameManager.CharacterNames.Length - 1),
                (byte)s.selectedPrimaryWeaponId,
                (byte)s.selectedSecondaryWeaponId);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnServerClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnServerClientDisconnected;
            }
            StopLanDiscovery();
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (IsServer && NetworkManager != null && NetworkManager.IsListening)
            {
                if (Time.time >= nextBroadcastTime)
                {
                    nextBroadcastTime = Time.time + 1.0f;
                    BroadcastLanBeacon();
                }

                if (CountdownActive.Value)
                {
                    CountdownRemaining.Value = Mathf.Max(0f, CountdownRemaining.Value - Time.deltaTime);
                    if (CountdownRemaining.Value <= 0f)
                    {
                        CountdownActive.Value = false;
                        LaunchMatchOnServer();
                    }
                }
            }

            PollLanDiscovery();
        }

        public void CreateRoom(ushort port = GameConstants.DefaultGamePort)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            if (NetworkSessionManager.Instance == null)
            {
                StatusMessageChanged?.Invoke("NetworkSessionManager missing.");
                return;
            }

            bool ok = NetworkSessionManager.Instance.StartHostSession("0.0.0.0", port, s.playerName, (byte)s.selectedCharacterIndex);
            StatusMessageChanged?.Invoke(ok ? $"Room hosted on port {port}." : "Failed to host room.");
        }

        public void JoinRoom(string ipAddress, ushort port = GameConstants.DefaultGamePort)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            if (NetworkSessionManager.Instance == null)
            {
                StatusMessageChanged?.Invoke("NetworkSessionManager missing.");
                return;
            }

            bool ok = NetworkSessionManager.Instance.StartClientSession(ipAddress, port, s.playerName, (byte)s.selectedCharacterIndex);
            StatusMessageChanged?.Invoke(ok ? $"Connecting to {ipAddress}:{port}..." : "Connection failed.");
        }

        public void QuickMatch()
        {
            if (discoveredEndpoints.Count > 0)
            {
                string[] parts = discoveredEndpoints[0].Split(':');
                ushort p = parts.Length > 1 && ushort.TryParse(parts[1], out ushort parsed) ? parsed : GameConstants.DefaultGamePort;
                JoinRoom(parts[0], p);
            }
            else
            {
                CreateRoom(GameConstants.DefaultGamePort);
            }
        }

        public void ToggleReady()
        {
            if (!IsSpawned)
            {
                StatusMessageChanged?.Invoke("First click 'HOST 6P ROOM' (Player 1) or 'JOIN ROOM (IP)' (Players 2-6) before clicking READY.");
                return;
            }

            bool nextReady = true;
            foreach (LobbyPlayerState p in Players)
            {
                if (p.ClientId == NetworkManager.LocalClientId)
                {
                    nextReady = !p.IsReady;
                    break;
                }
            }
            SetReadyRpc(nextReady);
        }

        public void SelectCharacterInLobby(byte characterIndex)
        {
            GameManager.Instance?.SetSelectedCharacter(characterIndex);
            SyncLocalProfileAndLoadoutToServer();
        }

        public void SelectWeaponsInLobby(WeaponId primaryWeaponId, WeaponId secondaryWeaponId)
        {
            GameManager.Instance?.SetSelectedPrimaryWeapon(primaryWeaponId);
            GameManager.Instance?.SetSelectedSecondaryWeapon(secondaryWeaponId);
            SyncLocalProfileAndLoadoutToServer();
        }

        public void HostStartMatch()
        {
            if (!IsSpawned)
            {
                StatusMessageChanged?.Invoke("Host or Join a 6-Player Room first.");
                return;
            }
            if (!IsServer)
            {
                StatusMessageChanged?.Invoke("Only the Host can launch once all 6/6 players are READY.");
                return;
            }

            if (Players.Count < RequiredPlayersToStart)
            {
                StatusMessageChanged?.Invoke($"Waiting for all {RequiredPlayersToStart} players to join ({Players.Count}/{RequiredPlayersToStart}).");
                return;
            }

            int readyCount = GetReadyCount();
            if (readyCount < Players.Count)
            {
                StatusMessageChanged?.Invoke($"Cannot start until all 6 players press READY ({readyCount}/{Players.Count} Ready).");
                return;
            }

            CountdownRemaining.Value = countdownSeconds;
            CountdownActive.Value = true;
            StatusMessageChanged?.Invoke("All 6 players READY! Starting match...");
        }

        public void HostCancelCountdown()
        {
            if (!IsServer)
                return;
            CountdownActive.Value = false;
            CountdownRemaining.Value = 0f;
            StatusMessageChanged?.Invoke("Countdown cancelled.");
        }

        [Rpc(SendTo.Server)]
        private void SubmitLoadoutRpc(string playerName, byte characterIndex, byte primaryWeaponByte, byte secondaryWeaponByte, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            WeaponId primaryWeapon = Enum.IsDefined(typeof(WeaponId), primaryWeaponByte) ? (WeaponId)primaryWeaponByte : WeaponId.AssaultRifle;
            WeaponId secondaryWeapon = Enum.IsDefined(typeof(WeaponId), secondaryWeaponByte) ? (WeaponId)secondaryWeaponByte : WeaponId.SMG;
            if (primaryWeapon != WeaponId.AssaultRifle && primaryWeapon != WeaponId.SniperRifle)
                primaryWeapon = WeaponId.AssaultRifle;
            if (secondaryWeapon != WeaponId.SMG && secondaryWeapon != WeaponId.Shotgun)
                secondaryWeapon = WeaponId.SMG;

            if (NetworkSessionManager.Instance != null &&
                NetworkSessionManager.Instance.ActiveSessions.TryGetValue(sender, out ConnectedPlayerSession session))
            {
                session.playerName = string.IsNullOrWhiteSpace(playerName) ? $"Player_{sender}" : playerName.Trim();
                session.characterIndex = (byte)Mathf.Clamp(characterIndex, 0, GameManager.CharacterNames.Length - 1);
                session.primaryWeaponId = primaryWeapon;
                session.secondaryWeaponId = secondaryWeapon;
            }

            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == sender)
                {
                    LobbyPlayerState updated = Players[i];
                    updated.PlayerName = string.IsNullOrWhiteSpace(playerName) ? $"Player_{sender}" : playerName.Trim();
                    updated.CharacterIndex = (byte)Mathf.Clamp(characterIndex, 0, GameManager.CharacterNames.Length - 1);
                    updated.PrimaryWeaponId = (byte)primaryWeapon;
                    updated.SecondaryWeaponId = (byte)secondaryWeapon;
                    Players[i] = updated;
                    return;
                }
            }
        }

        [Rpc(SendTo.Server)]
        private void SetReadyRpc(bool ready, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == sender)
                {
                    LobbyPlayerState updated = Players[i];
                    updated.IsReady = ready;
                    Players[i] = updated;
                    break;
                }
            }

            EvaluateAutoStartOnServer();
        }

        private void EvaluateAutoStartOnServer()
        {
            if (!IsServer)
                return;

            int readyCount = GetReadyCount();
            if (Players.Count < RequiredPlayersToStart || readyCount < Players.Count)
            {
                if (CountdownActive.Value)
                    HostCancelCountdown();
                StatusMessageChanged?.Invoke($"Waiting for all {RequiredPlayersToStart} players Ready: {readyCount}/{RequiredPlayersToStart} Ready ({Players.Count}/{RequiredPlayersToStart} Joined)");
                return;
            }

            if (!CountdownActive.Value)
            {
                CountdownRemaining.Value = countdownSeconds;
                CountdownActive.Value = true;
                StatusMessageChanged?.Invoke("6/6 Players READY! Match starting...");
            }
        }

        private void OnServerClientConnected(ulong clientId)
        {
            AddOrUpdatePlayerOnServer(clientId);
            EvaluateAutoStartOnServer();
        }

        private void OnServerClientDisconnected(ulong clientId)
        {
            for (int i = Players.Count - 1; i >= 0; i--)
            {
                if (Players[i].ClientId == clientId)
                    Players.RemoveAt(i);
            }

            EvaluateAutoStartOnServer();
        }

        private void AddOrUpdatePlayerOnServer(ulong clientId)
        {
            string pName = $"Operator_{clientId}";
            byte charIdx = 0;
            byte primaryWeapon = (byte)WeaponId.AssaultRifle;
            byte secondaryWeapon = (byte)WeaponId.SMG;
            if (NetworkSessionManager.Instance != null &&
                NetworkSessionManager.Instance.ActiveSessions.TryGetValue(clientId, out ConnectedPlayerSession session))
            {
                pName = session.playerName;
                charIdx = session.characterIndex;
                primaryWeapon = (byte)session.primaryWeaponId;
                secondaryWeapon = (byte)session.secondaryWeaponId;
            }

            var entry = new LobbyPlayerState
            {
                ClientId = clientId,
                PlayerName = pName,
                CharacterIndex = charIdx,
                PrimaryWeaponId = primaryWeapon,
                SecondaryWeaponId = secondaryWeapon,
                IsReady = false
            };

            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == clientId)
                {
                    Players[i] = entry;
                    return;
                }
            }
            Players.Add(entry);
        }

        private void LaunchMatchOnServer()
        {
            StopLanDiscovery();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetMatchPhase(MatchPhase.InProgress);
                GameManager.Instance.LoadSceneAuthoritative(GameConstants.SceneBattlefield);
            }
            else if (NetworkManager != null && NetworkManager.SceneManager != null)
            {
                NetworkManager.SceneManager.LoadScene(GameConstants.SceneBattlefield, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
        }

        public void StartLanDiscoveryListener()
        {
            if (lanListener != null)
                return;
            try
            {
                lanListener = new UdpClient(GameConstants.LanDiscoveryPort) { EnableBroadcast = true };
                lanListener.Client.Blocking = false;
            }
            catch
            {
                lanListener = null;
            }
        }

        private void StartLanBroadcast()
        {
            try
            {
                lanBroadcaster = new UdpClient { EnableBroadcast = true };
            }
            catch
            {
                lanBroadcaster = null;
            }
        }

        private void BroadcastLanBeacon()
        {
            if (lanBroadcaster == null)
                return;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes($"{GameConstants.LanDiscoveryMagic}|{GameConstants.DefaultGamePort}");
                lanBroadcaster.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, GameConstants.LanDiscoveryPort));
            }
            catch
            {
                // Ignore transient UDP socket errors on offline adapters.
            }
        }

        private void PollLanDiscovery()
        {
            if (lanListener == null)
                return;
            try
            {
                while (lanListener.Available > 0)
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] bytes = lanListener.Receive(ref remote);
                    string msg = Encoding.UTF8.GetString(bytes);
                    if (!msg.StartsWith(GameConstants.LanDiscoveryMagic, StringComparison.Ordinal))
                        continue;

                    string[] parts = msg.Split('|');
                    string port = parts.Length > 1 ? parts[1] : GameConstants.DefaultGamePort.ToString();
                    string endpoint = $"{remote.Address}:{port}";
                    if (!discoveredEndpoints.Contains(endpoint))
                        discoveredEndpoints.Add(endpoint);
                }
            }
            catch
            {
                // Non-blocking poll guard.
            }
        }

        private void StopLanDiscovery()
        {
            lanBroadcaster?.Close();
            lanBroadcaster = null;
            lanListener?.Close();
            lanListener = null;
        }
    }
}
