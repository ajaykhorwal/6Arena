using System;
using System.Collections.Generic;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Player;
using SixArena.Settings;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Server-authoritative Free-For-All / Battle Royale match manager handling player spawning
    /// across the 6 Battlefield spawn points, elimination placement, live kill feed with names,
    /// disconnect handling, spectator continuation when the Host dies, winner detection, and
    /// synchronized return to Lobby across all 6 PCs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchManager : NetworkBehaviour
    {
        [SerializeField] private PlayerNetworkController[] characterPrefabs;
        [SerializeField] private float matchEndReturnDelay = 8f;

        private readonly List<ulong> eliminationOrder = new List<ulong>();
        private float matchStartTime;
        private bool matchEnded;
        private bool matchStarted;

        public readonly NetworkVariable<int> NetAlivePlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> NetTotalPlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> NetMatchOver = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<ulong> NetWinnerClientId = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<NetworkPlayerNameData> NetWinnerName = new NetworkVariable<NetworkPlayerNameData>(
            new NetworkPlayerNameData("Winner"));

        public static MatchManager Instance { get; private set; }
        public event Action<string> KillFeedReceived;
        public event Action<int, int, float> LocalEliminatedSpectating;
        public event Action<ulong, int, int, float> LocalMatchEnded;

        private void Awake()
        {
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                PlayerNetworkController.ServerKillConfirmed += OnServerKillConfirmed;
                ZoneManager.ServerZoneEliminated += OnServerZoneEliminated;
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientDisconnectCallback += OnServerClientDisconnected;
                    if (NetworkManager.SceneManager != null)
                        NetworkManager.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoaded;
                }

                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameConstants.SceneBattlefield)
                    BeginBattlefieldMatchServer();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                PlayerNetworkController.ServerKillConfirmed -= OnServerKillConfirmed;
                ZoneManager.ServerZoneEliminated -= OnServerZoneEliminated;
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientDisconnectCallback -= OnServerClientDisconnected;
                    if (NetworkManager.SceneManager != null)
                        NetworkManager.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoaded;
                }
            }
            CancelInvoke(nameof(ReturnAllToLobbyServer));
            base.OnNetworkDespawn();
        }

        private void OnNetworkSceneLoaded(
            string sceneName,
            UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
            List<ulong> clientsCompleted,
            List<ulong> clientsTimedOut)
        {
            if (IsServer && sceneName == GameConstants.SceneBattlefield)
                BeginBattlefieldMatchServer();
        }

        private void BeginBattlefieldMatchServer()
        {
            if (matchStarted)
                return;
            matchStarted = true;
            matchStartTime = Time.time;
            matchEnded = false;
            eliminationOrder.Clear();
            NetMatchOver.Value = false;
            NetWinnerClientId.Value = ulong.MaxValue;

            SpawnConnectedPlayers();
            LootManager.Instance?.SpawnMatchLootServer();
            ZoneManager.Instance?.InitializeZone();
        }

        private void SpawnConnectedPlayers()
        {
            if (!IsServer || NetworkManager == null)
                return;

            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawns != null && spawns.Length > 1)
                Array.Sort(spawns, (a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));

            int spawnIdx = 0;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject != null)
                    continue;

                Vector3 pos = (spawns != null && spawns.Length > 0)
                    ? spawns[spawnIdx % spawns.Length].transform.position + Vector3.up * 0.25f
                    : new Vector3(110f + spawnIdx * 5f, 15f, 110f);
                Quaternion rot = (spawns != null && spawns.Length > 0)
                    ? spawns[spawnIdx % spawns.Length].transform.rotation
                    : Quaternion.identity;
                spawnIdx++;

                byte charIdx = 0;
                string pName = $"Operator_{client.ClientId}";
                WeaponId primaryWeapon = WeaponId.AssaultRifle;
                WeaponId secondaryWeapon = WeaponId.SMG;
                if (NetworkSessionManager.Instance != null &&
                    NetworkSessionManager.Instance.ActiveSessions.TryGetValue(client.ClientId, out ConnectedPlayerSession session))
                {
                    charIdx = session.characterIndex;
                    pName = session.playerName;
                    primaryWeapon = session.primaryWeaponId;
                    secondaryWeapon = session.secondaryWeaponId;
                }

                PlayerNetworkController[] pool = (characterPrefabs != null && characterPrefabs.Length > 0)
                    ? characterPrefabs
                    : (GameManager.Instance != null ? GameManager.Instance.RegisteredCharacterPrefabs : null);

                if (pool != null && pool.Length > 0)
                {
                    PlayerNetworkController prefab = pool[Mathf.Clamp(charIdx, 0, pool.Length - 1)];
                    if (prefab != null)
                    {
                        PlayerNetworkController spawned = Instantiate(prefab, pos, rot);
                        spawned.NetworkObject.SpawnAsPlayerObject(client.ClientId, true);
                        spawned.NetPlayerName.Value = new NetworkPlayerNameData(pName);
                        spawned.NetCharacterIndex.Value = charIdx;
                        spawned.NetLoadoutPrimaryWeapon.Value = (byte)primaryWeapon;
                        spawned.NetLoadoutSecondaryWeapon.Value = (byte)secondaryWeapon;
                        spawned.NetActiveWeaponId.Value = (byte)primaryWeapon;
                        spawned.NetActiveSlot.Value = (byte)WeaponSlot.Primary;

                        WeaponController wc = spawned.GetComponent<WeaponController>();
                        if (wc != null)
                            wc.ConfigureMatchLoadout(primaryWeapon, secondaryWeapon, notifyNetwork: false);
                    }
                }
            }

            RefreshAliveCounts();
        }

        private void OnServerKillConfirmed(ulong killerClientId, ulong victimClientId, WeaponId weaponId)
        {
            if (!IsServer || matchEnded)
                return;

            string killerName = ResolvePlayerName(killerClientId);
            string victimName = ResolvePlayerName(victimClientId);
            string weaponName = GameManager.GetWeaponDisplayName(weaponId);

            RegisterEliminationServer(victimClientId, $"{killerName} [{weaponName}] {victimName}");
        }

        private void OnServerZoneEliminated(ulong victimClientId)
        {
            if (!IsServer || matchEnded)
                return;

            string victimName = ResolvePlayerName(victimClientId);
            RegisterEliminationServer(victimClientId, $"{victimName} [SAFE ZONE]");
        }

        private void OnServerClientDisconnected(ulong clientId)
        {
            if (!IsServer || !matchStarted || matchEnded)
                return;

            string name = ResolvePlayerName(clientId);
            if (!eliminationOrder.Contains(clientId))
                eliminationOrder.Add(clientId);
            BroadcastKillFeedRpc($"{name} disconnected");
            RefreshAliveCounts(excludingClientId: clientId);
        }

        private void RegisterEliminationServer(ulong victimClientId, string killFeedLine)
        {
            if (!eliminationOrder.Contains(victimClientId))
                eliminationOrder.Add(victimClientId);

            int total = Mathf.Max(NetTotalPlayers.Value, NetworkManager != null ? NetworkManager.ConnectedClientsList.Count : 1);
            int placement = Mathf.Max(1, total - eliminationOrder.Count + 1);
            BroadcastKillFeedRpc(killFeedLine);

            int aliveAfter = CountAlivePlayers(ulong.MaxValue);
            // Only enter spectator notification if 2+ players are still fighting; otherwise RefreshAliveCounts crowns the winner
            if (aliveAfter > 1 && NetworkManager != null && NetworkManager.ConnectedClients.ContainsKey(victimClientId))
                NotifyClientEliminatedRpc(placement, total, Time.time - matchStartTime, RpcTarget.Single(victimClientId, RpcTargetUse.Temp));

            RefreshAliveCounts();
        }

        private string ResolvePlayerName(ulong clientId)
        {
            if (NetworkManager != null && NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) && client.PlayerObject != null)
            {
                PlayerNetworkController pnc = client.PlayerObject.GetComponent<PlayerNetworkController>();
                if (pnc != null)
                    return pnc.NetPlayerName.Value.ToString();
            }
            if (NetworkSessionManager.Instance != null &&
                NetworkSessionManager.Instance.ActiveSessions.TryGetValue(clientId, out ConnectedPlayerSession session) &&
                !string.IsNullOrWhiteSpace(session.playerName))
            {
                return session.playerName;
            }
            return $"Operator_{clientId}";
        }

        private int CountAlivePlayers(ulong excludingClientId)
        {
            if (NetworkManager == null)
                return 0;

            int alive = 0;
            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.ClientId == excludingClientId || client.PlayerObject == null)
                    continue;
                CharacterHealth h = client.PlayerObject.GetComponent<CharacterHealth>();
                if (h != null && !h.IsDead)
                    alive++;
            }
            return alive;
        }

        private void RefreshAliveCounts(ulong excludingClientId = ulong.MaxValue)
        {
            if (!IsServer || NetworkManager == null)
                return;

            int total = Mathf.Max(NetTotalPlayers.Value, NetworkManager.ConnectedClientsList.Count);
            int alive = 0;
            ulong lastAliveId = ulong.MaxValue;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.ClientId == excludingClientId || client.PlayerObject == null)
                    continue;
                CharacterHealth h = client.PlayerObject.GetComponent<CharacterHealth>();
                if (h != null && !h.IsDead)
                {
                    alive++;
                    lastAliveId = client.ClientId;
                }
            }

            NetTotalPlayers.Value = total;
            NetAlivePlayers.Value = alive;

            if (total > 1 && alive <= 1 && !matchEnded)
            {
                matchEnded = true;
                NetMatchOver.Value = true;
                NetWinnerClientId.Value = lastAliveId;
                string winnerName = lastAliveId != ulong.MaxValue ? ResolvePlayerName(lastAliveId) : "Draw";
                NetWinnerName.Value = new NetworkPlayerNameData(winnerName);
                BroadcastMatchWinnerRpc(lastAliveId, winnerName, total, Time.time - matchStartTime);
                Invoke(nameof(ReturnAllToLobbyServer), matchEndReturnDelay);
            }
        }

        public void HostForceCloseMatchServer()
        {
            if (!IsServer)
                return;
            CancelInvoke(nameof(ReturnAllToLobbyServer));
            LobbyManager.BroadcastLanCloseStatic(NetworkSessionManager.Instance != null ? NetworkSessionManager.Instance.CurrentPort : GameConstants.DefaultGamePort);
            ReturnAllToLobbyServer();
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastKillFeedRpc(string line)
        {
            KillFeedReceived?.Invoke(line);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyClientEliminatedRpc(int placement, int totalPlayers, float survivalSeconds, RpcParams rpcParams = default)
        {
            RecordLocalResult(placement, totalPlayers, survivalSeconds);
            LocalEliminatedSpectating?.Invoke(placement, totalPlayers, survivalSeconds);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastMatchWinnerRpc(ulong winnerClientId, string winnerName, int totalPlayers, float survivalSeconds)
        {
            bool isLocalWinner = NetworkManager != null && NetworkManager.LocalClientId == winnerClientId;
            if (isLocalWinner)
                RecordLocalResult(1, totalPlayers, survivalSeconds);

            LocalMatchEnded?.Invoke(winnerClientId, isLocalWinner ? 1 : 2, totalPlayers, survivalSeconds);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ReturnAllToLobbyClientRpc()
        {
            if (IsServer && !IsHost)
                return;

            GameManager.Instance?.ReturnToLobby();
        }

        private void RecordLocalResult(int placement, int totalPlayers, float survivalSeconds)
        {
            int kills = 0;
            float dmg = 0f;
            if (NetworkManager != null && NetworkManager.LocalClient != null && NetworkManager.LocalClient.PlayerObject != null)
            {
                PlayerNetworkController pnc = NetworkManager.LocalClient.PlayerObject.GetComponent<PlayerNetworkController>();
                if (pnc != null)
                {
                    kills = pnc.NetKills.Value;
                    dmg = pnc.NetDamageDealt.Value;
                }
            }

            PlayerProfileService.RecordMatch(new MatchHistoryEntry
            {
                timestampUtc = DateTime.UtcNow.ToString("u"),
                mapName = GameConstants.SceneBattlefield,
                placement = placement,
                totalPlayers = totalPlayers,
                kills = kills,
                damageDealt = dmg,
                survivalSeconds = survivalSeconds
            });
        }

        private void ReturnAllToLobbyServer()
        {
            if (!IsServer)
                return;

            ReturnAllToLobbyClientRpc();

            if (!IsHost)
            {
                matchStarted = false;
                GameManager.Instance?.SetMatchPhase(MatchPhase.Lobby);
                GameManager.Instance?.LoadSceneAuthoritative(GameConstants.SceneMainMenu);
            }
        }
    }
}
