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
    /// across the 10 character prefabs, elimination placement, kill feed, winner detection, and match results.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchManager : NetworkBehaviour
    {
        [SerializeField] private PlayerNetworkController[] characterPrefabs;
        [SerializeField] private float matchEndReturnDelay = 8f;

        private readonly List<ulong> eliminationOrder = new List<ulong>();
        private float matchStartTime;
        private bool matchEnded;

        public readonly NetworkVariable<int> NetAlivePlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> NetTotalPlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> NetMatchOver = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<ulong> NetWinnerClientId = new NetworkVariable<ulong>(ulong.MaxValue);

        public static MatchManager Instance { get; private set; }
        public event Action<string> KillFeedReceived;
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
                if (NetworkManager.SceneManager != null)
                    NetworkManager.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoaded;

                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameConstants.SceneBattlefield)
                    BeginBattlefieldMatchServer();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                PlayerNetworkController.ServerKillConfirmed -= OnServerKillConfirmed;
                if (NetworkManager != null && NetworkManager.SceneManager != null)
                    NetworkManager.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoaded;
            }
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
            int spawnIdx = 0;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                Vector3 pos = spawns.Length > 0 ? spawns[spawnIdx % spawns.Length].transform.position + Vector3.up * 0.25f : new Vector3(512f + spawnIdx * 4f, 20f, 512f);
                Quaternion rot = spawns.Length > 0 ? spawns[spawnIdx % spawns.Length].transform.rotation : Quaternion.identity;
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

            if (!eliminationOrder.Contains(victimClientId))
                eliminationOrder.Add(victimClientId);

            int placement = Mathf.Max(1, NetTotalPlayers.Value - eliminationOrder.Count + 1);
            BroadcastKillFeedRpc($"Player {killerClientId} eliminated Player {victimClientId} [{weaponId}]");
            NotifyClientEliminatedRpc(placement, NetTotalPlayers.Value, Time.time - matchStartTime, RpcTarget.Single(victimClientId, RpcTargetUse.Temp));
            RefreshAliveCounts();
        }

        private void RefreshAliveCounts()
        {
            if (!IsServer || NetworkManager == null)
                return;

            int total = NetworkManager.ConnectedClientsList.Count;
            int alive = 0;
            ulong lastAliveId = ulong.MaxValue;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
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
                BroadcastMatchWinnerRpc(lastAliveId, total, Time.time - matchStartTime);
                Invoke(nameof(ReturnAllToLobbyServer), matchEndReturnDelay);
            }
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
            LocalMatchEnded?.Invoke(ulong.MaxValue, placement, totalPlayers, survivalSeconds);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastMatchWinnerRpc(ulong winnerClientId, int totalPlayers, float survivalSeconds)
        {
            if (NetworkManager != null && NetworkManager.LocalClientId == winnerClientId)
                RecordLocalResult(1, totalPlayers, survivalSeconds);

            LocalMatchEnded?.Invoke(winnerClientId, NetworkManager != null && NetworkManager.LocalClientId == winnerClientId ? 1 : 2, totalPlayers, survivalSeconds);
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
            GameManager.Instance?.ReturnToLobby();
        }
    }
}
