using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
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
        public byte TeamId;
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
            serializer.SerializeValue(ref TeamId);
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
            TeamId == other.TeamId &&
            IsReady == other.IsReady;
    }

    public sealed class DiscoveredLanServer
    {
        public string IpAddress;
        public ushort Port;
        public bool UseWebSockets;
        public int CurrentPlayers;
        public int MaxPlayers;
        public string ServerName;
        public float LastSeenUnscaledTime;

        public string Endpoint => $"{IpAddress}:{Port}";
    }

    /// <summary>
    /// Authoritative NGO lobby controller supporting 6-player LAN room creation, direct IP joining,
    /// multi-subnet UDP LAN discovery, character & 2-gun loadout sync, ready-up state, and countdown launch.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyManager : NetworkBehaviour
    {
        [SerializeField] private float countdownSeconds = 5f;
        [SerializeField] private int maxRoomCapacity = GameConstants.ClassicRoomPlayers;

        public NetworkList<LobbyPlayerState> Players { get; private set; } = new NetworkList<LobbyPlayerState>();
        public readonly NetworkVariable<bool> CountdownActive = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<float> CountdownRemaining = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<int> RoomCapacity = new NetworkVariable<int>(GameConstants.ClassicRoomPlayers);
        public readonly NetworkVariable<byte> NetMatchMode = new NetworkVariable<byte>((byte)MatchMode.BattleRoyale);

        public MatchMode SelectedMatchMode => (MatchMode)NetMatchMode.Value;

        private UdpClient lanBroadcaster;
        private UdpClient lanListener;
        private float nextBroadcastTime;
        private string serverDisplayName = "6Arena LAN";
        private ushort serverListenPort = GameConstants.DefaultGamePort;
        private readonly List<string> discoveredEndpoints = new List<string>();
        private readonly List<DiscoveredLanServer> discoveredServers = new List<DiscoveredLanServer>();
        private readonly List<IPEndPoint> cachedBroadcastTargets = new List<IPEndPoint>();
        private bool launchingMatch;
        private int selectedRoomCapacity = GameConstants.ClassicRoomPlayers;

        public static LobbyManager Instance { get; private set; }
        public int SelectedRoomCapacity => IsSpawned ? RoomCapacity.Value : selectedRoomCapacity;
        public int RequiredPlayersToStart => IsSpawned ? Mathf.Max(GameConstants.MinPlayers, RoomCapacity.Value) : Mathf.Max(GameConstants.MinPlayers, selectedRoomCapacity);
        public IReadOnlyList<string> DiscoveredServers => discoveredEndpoints;
        public IReadOnlyList<DiscoveredLanServer> DiscoveredLanServers => discoveredServers;

        public event Action LobbyUpdated;
        public event Action<string> StatusMessageChanged;
        public event Action DiscoveredServersChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            if (NetworkSessionManager.Instance != null)
            {
                NetworkSessionManager.Instance.ConnectionFailed += HandleSessionConnectionFailed;
                NetworkSessionManager.Instance.ConnectedToServer += HandleSessionConnectedToServer;
            }
        }

        private void OnDisable()
        {
            if (NetworkSessionManager.Instance != null)
            {
                NetworkSessionManager.Instance.ConnectionFailed -= HandleSessionConnectionFailed;
                NetworkSessionManager.Instance.ConnectedToServer -= HandleSessionConnectedToServer;
            }
        }

        public override void OnDestroy()
        {
            if (IsServer)
                BroadcastLanCloseStatic(serverListenPort);

            StopLanDiscovery();

            if (Instance == this)
                Instance = null;

            base.OnDestroy();
        }

        private void OnApplicationQuit()
        {
            if (IsServer || (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsServer))
                BroadcastLanCloseStatic(serverListenPort);
        }

        public void ConfigureServerMetadata(string roomName, ushort port)
        {
            if (!string.IsNullOrWhiteSpace(roomName))
                serverDisplayName = roomName.Trim();
            if (port > 0)
                serverListenPort = port;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            launchingMatch = false;
            NetMatchMode.OnValueChanged += HandleMatchModeChanged;
            if (Players != null)
                Players.OnListChanged += HandlePlayersListChanged;

            if (IsServer)
            {
                maxRoomCapacity = NetworkSessionManager.Instance != null
                    ? NetworkSessionManager.Instance.MaxConnectedPlayers
                    : selectedRoomCapacity;
                selectedRoomCapacity = maxRoomCapacity;
                RoomCapacity.Value = maxRoomCapacity;
                NetworkSessionManager.Instance?.ConfigureMaxPlayers(maxRoomCapacity);
                NetworkManager.OnClientConnectedCallback += OnServerClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnServerClientDisconnected;

                foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
                    AddOrUpdatePlayerOnServer(clientId);

                StartLanBroadcast();
                if (IsHost)
                {
                    string hostIp = NetworkSessionManager.GetBestLanIPv4Address();
                    StatusMessageChanged?.Invoke($"WebSocket Room LIVE! Share IP: {hostIp}:{serverListenPort}");
                }
            }
            else
            {
                SyncLocalProfileAndLoadoutToServer();
                StatusMessageChanged?.Invoke("Connected via WebSocket! Click READY when your fighter & guns are set.");
            }

            LobbyUpdated?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            NetMatchMode.OnValueChanged -= HandleMatchModeChanged;
            if (Players != null)
                Players.OnListChanged -= HandlePlayersListChanged;

            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnServerClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnServerClientDisconnected;
            }

            StopLanBroadcasterOnly();
            base.OnNetworkDespawn();
        }

        private void HandleMatchModeChanged(byte _, byte __)
        {
            LobbyUpdated?.Invoke();
        }

        private void HandlePlayersListChanged(NetworkListEvent<LobbyPlayerState> _)
        {
            LobbyUpdated?.Invoke();
        }

        private void HandleSessionConnectedToServer()
        {
            LobbyUpdated?.Invoke();
        }

        private void HandleSessionConnectionFailed(string reason)
        {
            StatusMessageChanged?.Invoke(reason);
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

        public bool CanLocalPlayerStartMatch()
        {
            if (!IsSpawned || Players == null || Players.Count < 2)
                return false;
            if (GetReadyCount() < Players.Count)
                return false;
            if (IsServer)
                return true;
            return Players.Count > 0 && NetworkManager != null && Players[0].ClientId == NetworkManager.LocalClientId;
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

        private void Update()
        {
            if (IsServer && NetworkManager != null && NetworkManager.IsListening && !launchingMatch)
            {
                if (Time.unscaledTime >= nextBroadcastTime)
                {
                    nextBroadcastTime = Time.unscaledTime + 1.0f;
                    BroadcastLanBeacon();
                }

                if (CountdownActive.Value)
                {
                    CountdownRemaining.Value = Mathf.Max(0f, CountdownRemaining.Value - Time.unscaledDeltaTime);
                    if (CountdownRemaining.Value <= 0f)
                    {
                        CountdownActive.Value = false;
                        launchingMatch = true;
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

            serverDisplayName = string.IsNullOrWhiteSpace(s.playerName) ? "6Arena Host" : $"{s.playerName.Trim()}'s Room";
            serverListenPort = port == 0 ? GameConstants.DefaultGamePort : port;
            maxRoomCapacity = selectedRoomCapacity;
            NetworkSessionManager.Instance.ConfigureMaxPlayers(maxRoomCapacity);

            bool ok = NetworkSessionManager.Instance.StartHostSession("0.0.0.0", serverListenPort, s.playerName, (byte)s.selectedCharacterIndex);
            if (ok)
            {
                string ip = NetworkSessionManager.GetBestLanIPv4Address();
                StatusMessageChanged?.Invoke($"WebSocket Room LIVE! Share IP: {ip}:{serverListenPort}");
            }
            else
            {
                StatusMessageChanged?.Invoke("Failed to host room.");
            }
            LobbyUpdated?.Invoke();
        }

        public void JoinRoom(string ipAddress, ushort port = GameConstants.DefaultGamePort)
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            if (NetworkSessionManager.Instance == null)
            {
                StatusMessageChanged?.Invoke("NetworkSessionManager missing.");
                return;
            }

            if (!NetworkSessionManager.TryParseAddressAndPort(ipAddress, port, out string resolvedIp, out ushort resolvedPort))
            {
                StatusMessageChanged?.Invoke($"Invalid IP address '{ipAddress}'. Use e.g. 192.168.1.42");
                return;
            }

            s.lastServerIp = resolvedIp;
            s.lastServerPort = resolvedPort;
            PlayerProfileService.SaveSettings(s);

            StatusMessageChanged?.Invoke($"Connecting via WebSocket to {resolvedIp}:{resolvedPort}...");
            bool ok = NetworkSessionManager.Instance.StartClientSession(resolvedIp, resolvedPort, s.playerName, (byte)s.selectedCharacterIndex);
            if (!ok)
                StatusMessageChanged?.Invoke($"Failed to connect to {resolvedIp}:{resolvedPort}.");
            LobbyUpdated?.Invoke();
        }

        public void LeaveRoom()
        {
            if (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsServer)
            {
                CloseServer();
                return;
            }

            StopLanBroadcasterOnly();
            NetworkSessionManager.Instance?.ShutdownSession();
            StatusMessageChanged?.Invoke("Left room. Select a hosted game or enter an IP.");
            LobbyUpdated?.Invoke();
        }

        public void CloseServer()
        {
            BroadcastLanCloseStatic(serverListenPort);
            if (IsServer && CountdownActive.Value)
                CountdownActive.Value = false;

            StopLanBroadcasterOnly();
            NetworkSessionManager.Instance?.ShutdownSession();

            // Remove own closed endpoint across all local IPv4 adapters immediately
            foreach (string ip in NetworkSessionManager.GetLocalLanIPv4Addresses())
                RemoveDiscoveredServer(ip, serverListenPort);
            RemoveDiscoveredServer("127.0.0.1", serverListenPort);

            StatusMessageChanged?.Invoke("Server closed and removed from network list.");
            DiscoveredServersChanged?.Invoke();
            LobbyUpdated?.Invoke();
        }

        public void RefreshLanDiscovery()
        {
            StartLanDiscoveryListener();
            float now = Time.unscaledTime;
            bool changed = false;
            for (int i = discoveredServers.Count - 1; i >= 0; i--)
            {
                if (now - discoveredServers[i].LastSeenUnscaledTime > 2.5f)
                {
                    discoveredEndpoints.Remove(discoveredServers[i].Endpoint);
                    discoveredServers.RemoveAt(i);
                    changed = true;
                }
            }
            SendLanProbe();
            if (changed)
                DiscoveredServersChanged?.Invoke();
        }

        public void QuickMatch()
        {
            if (discoveredServers.Count > 0)
            {
                DiscoveredLanServer target = discoveredServers[0];
                JoinRoom(target.IpAddress, target.Port);
            }
            else if (discoveredEndpoints.Count > 0)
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
                StatusMessageChanged?.Invoke("Create or join a custom room before clicking READY.");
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

        public void ToggleMatchMode()
        {
            if (!IsSpawned || !IsServer)
            {
                StatusMessageChanged?.Invoke("Only the Host can switch between Battle Royale and TDM 3v3.");
                return;
            }

            MatchMode next;
            if (RoomCapacity.Value >= GameConstants.MaxPlayers)
            {
                next = SelectedMatchMode switch
                {
                    MatchMode.BattleRoyale => MatchMode.BattleRoyaleDuo,
                    MatchMode.BattleRoyaleDuo => MatchMode.BattleRoyaleSquad,
                    _ => MatchMode.BattleRoyale
                };
            }
            else
            {
                next = SelectedMatchMode == MatchMode.TeamDeathmatch
                    ? MatchMode.BattleRoyale
                    : MatchMode.TeamDeathmatch;
            }
            NetMatchMode.Value = (byte)next;
            AssignTeamsForCurrentMode();
            StatusMessageChanged?.Invoke($"Room mode: {GetMatchModeDisplayName(next)} | Map: {(RoomCapacity.Value >= GameConstants.MaxPlayers ? "BR Island" : "Classic Battlefield")}");
            LobbyUpdated?.Invoke();
        }

        public bool SelectRoomCapacity(int requestedCapacity)
        {
            if (IsSpawned && !IsServer)
                return false;

            int capacity = requestedCapacity >= GameConstants.MaxPlayers
                ? GameConstants.MaxPlayers
                : GameConstants.ClassicRoomPlayers;
            if (IsSpawned && Players != null && Players.Count > capacity)
            {
                StatusMessageChanged?.Invoke($"Cannot reduce room to {capacity}; {Players.Count} players are already connected.");
                return false;
            }

            selectedRoomCapacity = capacity;
            maxRoomCapacity = capacity;
            NetworkSessionManager.Instance?.ConfigureMaxPlayers(capacity);
            if (SelectedMatchMode == MatchMode.TeamDeathmatch && capacity >= GameConstants.MaxPlayers ||
                capacity == GameConstants.ClassicRoomPlayers &&
                (SelectedMatchMode == MatchMode.BattleRoyaleDuo || SelectedMatchMode == MatchMode.BattleRoyaleSquad))
                NetMatchMode.Value = (byte)MatchMode.BattleRoyale;
            if (IsSpawned && IsServer)
            {
                RoomCapacity.Value = capacity;
                AssignTeamsForCurrentMode();
            }
            StatusMessageChanged?.Invoke($"Custom room set to {capacity} players on {(capacity == GameConstants.MaxPlayers ? "BR Island" : "Classic Battlefield")}.");
            LobbyUpdated?.Invoke();
            return true;
        }

        public static string GetMatchModeDisplayName(MatchMode mode) => mode switch
        {
            MatchMode.TeamDeathmatch => "TDM 3v3",
            MatchMode.BattleRoyaleDuo => "BR DUO",
            MatchMode.BattleRoyaleSquad => "BR SQUAD",
            _ => "BR SOLO"
        };

        private void AssignTeamsForCurrentMode()
        {
            if (!IsServer || Players == null)
                return;
            int teamSize = SelectedMatchMode switch
            {
                MatchMode.TeamDeathmatch => 3,
                MatchMode.BattleRoyaleDuo => 2,
                MatchMode.BattleRoyaleSquad => 4,
                _ => 1
            };
            for (int i = 0; i < Players.Count; i++)
            {
                LobbyPlayerState updated = Players[i];
                updated.TeamId = SelectedMatchMode == MatchMode.TeamDeathmatch
                    ? (byte)(i % 2)
                    : (byte)(i / teamSize);
                Players[i] = updated;
                if (NetworkSessionManager.Instance != null &&
                    NetworkSessionManager.Instance.ActiveSessions.TryGetValue(updated.ClientId, out ConnectedPlayerSession session))
                    session.teamId = updated.TeamId;
            }
        }

        public void SwitchTeam()
        {
            if (!IsSpawned || SelectedMatchMode != MatchMode.TeamDeathmatch)
                return;
            SwitchTeamRpc();
        }

        [Rpc(SendTo.Server)]
        private void SwitchTeamRpc(RpcParams rpcParams = default)
        {
            if (SelectedMatchMode != MatchMode.TeamDeathmatch || Players == null)
                return;

            ulong sender = rpcParams.Receive.SenderClientId;
            int senderIdx = -1;
            int team0Count = 0;
            int team1Count = 0;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == sender)
                    senderIdx = i;
                if (Players[i].TeamId == 0) team0Count++;
                else team1Count++;
            }

            if (senderIdx < 0)
                return;

            LobbyPlayerState cur = Players[senderIdx];
            byte targetTeam = cur.TeamId == 0 ? (byte)1 : (byte)0;
            int targetCount = targetTeam == 0 ? team0Count : team1Count;
            if (targetCount >= 3)
            {
                StatusMessageChanged?.Invoke("Target team already has 3/3 players.");
                return;
            }

            cur.TeamId = targetTeam;
            Players[senderIdx] = cur;
        }

        public void HostStartMatch()
        {
            if (!IsSpawned)
            {
                StatusMessageChanged?.Invoke("Host or join a custom room first.");
                return;
            }

            if (IsServer)
            {
                TryBeginCountdownOnServer(allowPartialSquad: true);
            }
            else
            {
                RequestLeaderStartMatchRpc();
            }
        }

        public void HostCancelCountdown()
        {
            if (!IsServer)
                return;
            CountdownActive.Value = false;
            CountdownRemaining.Value = 0f;
            StatusMessageChanged?.Invoke("Countdown cancelled.");
            LobbyUpdated?.Invoke();
        }

        [Rpc(SendTo.Server)]
        private void RequestLeaderStartMatchRpc(RpcParams rpcParams = default)
        {
            if (Players == null || Players.Count == 0 || Players[0].ClientId != rpcParams.Receive.SenderClientId)
                return;

            TryBeginCountdownOnServer(allowPartialSquad: true);
        }

        private void TryBeginCountdownOnServer(bool allowPartialSquad)
        {
            if (!IsServer || Players == null)
                return;

            int minRequired = allowPartialSquad ? 2 : RequiredPlayersToStart;
            if (Players.Count < minRequired)
            {
                StatusMessageChanged?.Invoke($"Need at least {minRequired} players in room to start ({Players.Count}/{RequiredPlayersToStart}).");
                return;
            }

            int readyCount = GetReadyCount();
            if (readyCount < Players.Count)
            {
                StatusMessageChanged?.Invoke($"Waiting for all connected players to press READY ({readyCount}/{Players.Count} Ready).");
                return;
            }

            CountdownRemaining.Value = countdownSeconds;
            CountdownActive.Value = true;
            StatusMessageChanged?.Invoke($"All {Players.Count} players READY! Deploying to {(RoomCapacity.Value >= GameConstants.MaxPlayers ? "BR Island" : "Classic Battlefield")}...");
            LobbyUpdated?.Invoke();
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
            if (!IsServer || Players == null)
                return;

            int readyCount = GetReadyCount();
            if (Players.Count < 2 || readyCount < Players.Count)
            {
                if (CountdownActive.Value)
                    HostCancelCountdown();
                StatusMessageChanged?.Invoke($"Waiting for Ready: {readyCount}/{Players.Count} Ready ({Players.Count}/{RequiredPlayersToStart} Joined)");
                return;
            }

            if (Players.Count >= RequiredPlayersToStart && readyCount == Players.Count && !CountdownActive.Value)
            {
                CountdownRemaining.Value = countdownSeconds;
                CountdownActive.Value = true;
                StatusMessageChanged?.Invoke($"{Players.Count}/{RequiredPlayersToStart} Players READY! Match starting...");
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

            int slotIndex = Players != null ? Players.Count : 0;
            byte assignedTeam = (byte)slotIndex;
            bool alreadyInRoom = false;
            if (Players != null)
            {
                for (int i = 0; i < Players.Count; i++)
                {
                    if (Players[i].ClientId == clientId)
                    {
                        assignedTeam = Players[i].TeamId;
                        slotIndex = i;
                        alreadyInRoom = true;
                        break;
                    }
                }
            }
            int teamSize = SelectedMatchMode switch
            {
                MatchMode.TeamDeathmatch => 2,
                MatchMode.BattleRoyaleDuo => 2,
                MatchMode.BattleRoyaleSquad => 4,
                _ => 1
            };
            if (!alreadyInRoom)
                assignedTeam = SelectedMatchMode == MatchMode.TeamDeathmatch
                    ? (byte)(slotIndex % 2)
                    : (byte)(slotIndex / teamSize);

            var entry = new LobbyPlayerState
            {
                ClientId = clientId,
                PlayerName = pName,
                CharacterIndex = charIdx,
                PrimaryWeaponId = primaryWeapon,
                SecondaryWeaponId = secondaryWeapon,
                TeamId = assignedTeam,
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
            BroadcastLanCloseStatic(serverListenPort);
            StopLanDiscovery();

            if (NetworkSessionManager.Instance != null)
            {
                NetworkSessionManager.Instance.ActiveMatchMode = SelectedMatchMode;
                NetworkSessionManager.Instance.ActiveRoomCapacity = RoomCapacity.Value;
                if (Players != null)
                {
                    for (int i = 0; i < Players.Count; i++)
                    {
                        if (NetworkSessionManager.Instance.ActiveSessions.TryGetValue(Players[i].ClientId, out ConnectedPlayerSession s))
                            s.teamId = Players[i].TeamId;
                    }
                }
            }

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetMatchPhase(MatchPhase.InProgress);
                GameManager.Instance.LoadSceneAuthoritative(RoomCapacity.Value >= GameConstants.MaxPlayers
                    ? GameConstants.SceneBRIsland
                    : GameConstants.SceneBattlefield);
            }
            else if (NetworkManager != null && NetworkManager.SceneManager != null)
            {
                NetworkManager.SceneManager.LoadScene(RoomCapacity.Value >= GameConstants.MaxPlayers
                    ? GameConstants.SceneBRIsland
                    : GameConstants.SceneBattlefield, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
        }

        public void StartLanDiscoveryListener()
        {
            if (lanListener == null)
            {
                try
                {
                    lanListener = new UdpClient { ExclusiveAddressUse = false, EnableBroadcast = true };
                    lanListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    lanListener.Client.Bind(new IPEndPoint(IPAddress.Any, GameConstants.LanDiscoveryPort));
                    lanListener.Client.Blocking = false;
                }
                catch
                {
                    lanListener?.Close();
                    lanListener = null;
                }
            }

            SendLanProbe();
        }

        private void SendLanProbe()
        {
            try
            {
                RefreshBroadcastTargets();
                using var probeClient = new UdpClient { EnableBroadcast = true };
                byte[] data = Encoding.UTF8.GetBytes(GameConstants.LanDiscoveryProbeMagic);
                for (int i = 0; i < cachedBroadcastTargets.Count; i++)
                    probeClient.Send(data, data.Length, cachedBroadcastTargets[i]);
            }
            catch
            {
                // Ignore transient probe send failures.
            }
        }

        public static void BroadcastLanCloseStatic(ushort port)
        {
            try
            {
                ushort targetPort = port == 0 ? GameConstants.DefaultGamePort : port;
                byte[] data = Encoding.UTF8.GetBytes($"{GameConstants.LanDiscoveryCloseMagic}|{targetPort}");
                var targets = new List<IPEndPoint> { new IPEndPoint(IPAddress.Broadcast, GameConstants.LanDiscoveryPort) };

                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
                            continue;
                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
                        byte[] broadcastBytes = new byte[4];
                        for (int i = 0; i < 4; i++)
                            broadcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
                        var ep = new IPEndPoint(new IPAddress(broadcastBytes), GameConstants.LanDiscoveryPort);
                        if (!targets.Contains(ep))
                            targets.Add(ep);
                    }
                }

                using var closeClient = new UdpClient { EnableBroadcast = true };
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    for (int i = 0; i < targets.Count; i++)
                        closeClient.Send(data, data.Length, targets[i]);
                }
            }
            catch
            {
                // Ignore UDP errors during teardown.
            }
        }

        private void StartLanBroadcast()
        {
            try
            {
                lanBroadcaster?.Close();
                lanBroadcaster = new UdpClient { EnableBroadcast = true };
                RefreshBroadcastTargets();
            }
            catch
            {
                lanBroadcaster = null;
            }
        }

        private void RefreshBroadcastTargets()
        {
            cachedBroadcastTargets.Clear();
            cachedBroadcastTargets.Add(new IPEndPoint(IPAddress.Broadcast, GameConstants.LanDiscoveryPort));

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
                            continue;

                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
                        byte[] broadcastBytes = new byte[4];
                        for (int i = 0; i < 4; i++)
                            broadcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);

                        var bcastAddr = new IPAddress(broadcastBytes);
                        var ep = new IPEndPoint(bcastAddr, GameConstants.LanDiscoveryPort);
                        if (!cachedBroadcastTargets.Contains(ep))
                            cachedBroadcastTargets.Add(ep);
                    }
                }
            }
            catch
            {
                // Keep global broadcast fallback.
            }
        }

        private void BroadcastLanBeacon()
        {
            if (lanBroadcaster == null)
                return;
            try
            {
                int currentCount = Players != null ? Players.Count : 0;
            int maxCount = Mathf.Max(GameConstants.ClassicRoomPlayers, IsServer && IsSpawned ? RoomCapacity.Value : maxRoomCapacity);
                int wsFlag = (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.UsingWebSockets) ? 1 : 0;
                string safeName = serverDisplayName.Replace('|', ' ');
                string payload = $"{GameConstants.LanDiscoveryResponseMagic}|{serverListenPort}|{wsFlag}|{currentCount}|{maxCount}|{safeName}";
                byte[] data = Encoding.UTF8.GetBytes(payload);

                for (int i = 0; i < cachedBroadcastTargets.Count; i++)
                    lanBroadcaster.Send(data, data.Length, cachedBroadcastTargets[i]);
            }
            catch
            {
                // Ignore transient UDP socket errors on offline adapters.
            }
        }

        private void PollLanDiscovery()
        {
            bool changed = false;
            float now = Time.unscaledTime;

            if (lanListener != null)
            {
                try
                {
                    int packetBudget = 0;
                    while (lanListener.Available > 0 && packetBudget++ < 64)
                    {
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] bytes = lanListener.Receive(ref remote);
                        string msg = Encoding.UTF8.GetString(bytes);

                        if (msg.StartsWith(GameConstants.LanDiscoveryResponseMagic, StringComparison.Ordinal))
                        {
                            string[] parts = msg.Split('|');
                            ushort port = parts.Length > 1 && ushort.TryParse(parts[1], out ushort p) ? p : GameConstants.DefaultGamePort;
                            bool ws = parts.Length <= 2 || parts[2] == "1";
                            int curPlayers = parts.Length > 3 && int.TryParse(parts[3], out int cp) ? cp : 1;
                            int maxPlayers = parts.Length > 4 && int.TryParse(parts[4], out int mp) ? mp : GameConstants.MaxPlayers;
                            string sName = parts.Length > 5 ? parts[5] : "6Arena LAN";

                            if (UpsertDiscoveredServer(remote.Address.ToString(), port, ws, curPlayers, maxPlayers, sName, now))
                                changed = true;
                        }
                        else if (msg.StartsWith(GameConstants.LanDiscoveryCloseMagic, StringComparison.Ordinal))
                        {
                            string[] parts = msg.Split('|');
                            ushort port = parts.Length > 1 && ushort.TryParse(parts[1], out ushort p) ? p : GameConstants.DefaultGamePort;
                            if (RemoveDiscoveredServer(remote.Address.ToString(), port))
                                changed = true;
                        }
                        else if (msg.StartsWith(GameConstants.LanDiscoveryProbeMagic, StringComparison.Ordinal))
                        {
                            if (IsServer && !launchingMatch && NetworkManager != null && NetworkManager.IsListening)
                                BroadcastLanBeacon();
                        }
                        else if (msg.StartsWith(GameConstants.LanDiscoveryMagic, StringComparison.Ordinal))
                        {
                            string[] parts = msg.Split('|');
                            ushort port = parts.Length > 1 && ushort.TryParse(parts[1], out ushort p) ? p : GameConstants.DefaultGamePort;
                            if (UpsertDiscoveredServer(remote.Address.ToString(), port, true, 1, GameConstants.MaxPlayers, "6Arena LAN", now))
                                changed = true;
                        }
                    }
                }
                catch
                {
                    // Non-blocking poll guard.
                }
            }

            for (int i = discoveredServers.Count - 1; i >= 0; i--)
            {
                if (now - discoveredServers[i].LastSeenUnscaledTime > 4.5f)
                {
                    discoveredEndpoints.Remove(discoveredServers[i].Endpoint);
                    discoveredServers.RemoveAt(i);
                    changed = true;
                }
            }

            if (changed)
                DiscoveredServersChanged?.Invoke();
        }

        private bool UpsertDiscoveredServer(string ip, ushort port, bool ws, int curPlayers, int maxPlayers, string serverName, float now)
        {
            string ep = $"{ip}:{port}";
            if (!discoveredEndpoints.Contains(ep))
                discoveredEndpoints.Add(ep);

            for (int i = 0; i < discoveredServers.Count; i++)
            {
                DiscoveredLanServer existing = discoveredServers[i];
                if (existing.IpAddress == ip && existing.Port == port)
                {
                    bool metadataChanged = existing.CurrentPlayers != curPlayers || existing.ServerName != serverName || existing.UseWebSockets != ws;
                    existing.UseWebSockets = ws;
                    existing.CurrentPlayers = curPlayers;
                    existing.MaxPlayers = maxPlayers;
                    existing.ServerName = serverName;
                    existing.LastSeenUnscaledTime = now;
                    return metadataChanged;
                }
            }

            discoveredServers.Add(new DiscoveredLanServer
            {
                IpAddress = ip,
                Port = port,
                UseWebSockets = ws,
                CurrentPlayers = curPlayers,
                MaxPlayers = maxPlayers,
                ServerName = serverName,
                LastSeenUnscaledTime = now
            });
            return true;
        }

        private bool RemoveDiscoveredServer(string ip, ushort port)
        {
            string ep = $"{ip}:{port}";
            bool removed = discoveredEndpoints.Remove(ep);
            for (int i = discoveredServers.Count - 1; i >= 0; i--)
            {
                if (discoveredServers[i].IpAddress == ip && discoveredServers[i].Port == port)
                {
                    discoveredServers.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        private void StopLanBroadcasterOnly()
        {
            lanBroadcaster?.Close();
            lanBroadcaster = null;
        }

        private void StopLanDiscovery()
        {
            StopLanBroadcasterOnly();
            lanListener?.Close();
            lanListener = null;
        }
    }
}
