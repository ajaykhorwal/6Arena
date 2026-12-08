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
        private struct PendingRespawn
        {
            public ulong ClientId;
            public byte TeamId;
            public float RespawnAtUnscaled;
        }

        [SerializeField] private PlayerNetworkController[] characterPrefabs;
        [SerializeField] private float matchEndReturnDelay = 12f;

        private readonly List<ulong> eliminationOrder = new List<ulong>();
        private readonly List<PendingRespawn> pendingTdmRespawns = new List<PendingRespawn>();
        private readonly List<Transform> tdmBlueSpawns = new List<Transform>();
        private readonly List<Transform> tdmRedSpawns = new List<Transform>();
        private int tdmBlueSpawnCursor;
        private int tdmRedSpawnCursor;
        private float matchStartTime;
        private float tdmDropGraceRemaining;
        private bool matchEnded;
        private bool matchStarted;

        public readonly NetworkVariable<int> NetAlivePlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> NetTotalPlayers = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> NetMatchOver = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<ulong> NetWinnerClientId = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<NetworkPlayerNameData> NetWinnerName = new NetworkVariable<NetworkPlayerNameData>(
            new NetworkPlayerNameData("Winner"));
        public readonly NetworkVariable<byte> NetMatchMode = new NetworkVariable<byte>((byte)MatchMode.BattleRoyale);
        public readonly NetworkVariable<int> NetTeamBlueKills = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> NetTeamRedKills = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> NetMatchTimeRemaining = new NetworkVariable<float>(GameConstants.TdmMatchDurationSeconds);

        public static MatchManager Instance { get; private set; }
        public bool IsTeamDeathmatch => NetMatchMode.Value == (byte)MatchMode.TeamDeathmatch;
        public bool IsTeamBasedMode => IsTeamDeathmatch || NetMatchMode.Value == (byte)MatchMode.BattleRoyaleDuo || NetMatchMode.Value == (byte)MatchMode.BattleRoyaleSquad;
        public MatchMode CurrentMatchMode => (MatchMode)NetMatchMode.Value;
        public event Action<string> KillFeedReceived;
        public event Action<string> LocalKnockConfirmed;
        public event Action<int, int, float> LocalEliminatedSpectating;
        public event Action<float> LocalTdmRespawnStarted;
        public event Action<int, int, int, float> LocalTdmMatchEnded;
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
                PlayerNetworkController.ServerKnockConfirmed += OnServerKnockConfirmed;
                ZoneManager.ServerZoneEliminated += OnServerZoneEliminated;
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientDisconnectCallback += OnServerClientDisconnected;
                    if (NetworkManager.SceneManager != null)
                        NetworkManager.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoaded;
                }

                if (IsGameplayMatchScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name))
                    BeginBattlefieldMatchServer();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                PlayerNetworkController.ServerKillConfirmed -= OnServerKillConfirmed;
                PlayerNetworkController.ServerKnockConfirmed -= OnServerKnockConfirmed;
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
            if (IsServer && IsGameplayMatchScene(sceneName))
                BeginBattlefieldMatchServer();
        }

        private static bool IsGameplayMatchScene(string sceneName) =>
            sceneName == GameConstants.SceneBattlefield || sceneName == GameConstants.SceneBRIsland;

        private void BeginBattlefieldMatchServer()
        {
            if (matchStarted)
                return;
            matchStarted = true;
            matchStartTime = Time.time;
            matchEnded = false;
            eliminationOrder.Clear();
            pendingTdmRespawns.Clear();
            NetMatchOver.Value = false;
            NetWinnerClientId.Value = ulong.MaxValue;

            MatchMode mode = NetworkSessionManager.Instance != null
                ? NetworkSessionManager.Instance.ActiveMatchMode
                : MatchMode.BattleRoyale;
            NetMatchMode.Value = (byte)mode;

            if (mode == MatchMode.TeamDeathmatch)
            {
                NetTeamBlueKills.Value = 0;
                NetTeamRedKills.Value = 0;
                NetMatchTimeRemaining.Value = GameConstants.TdmMatchDurationSeconds;
                tdmDropGraceRemaining = GameConstants.PreMatchCountdownSeconds;
                ResolveTdmTeamSpawns();
            }

            SpawnConnectedPlayers();
            LootManager.Instance?.SpawnMatchLootServer();
            if (mode != MatchMode.TeamDeathmatch)
                ZoneManager.Instance?.InitializeZone();
            else
                ZoneManager.Instance?.DisableZoneServer();
        }

        private void Update()
        {
            if (!IsServer || !matchStarted || matchEnded || !IsTeamDeathmatch)
                return;

            ReconcilePendingTdmRespawnsServer();

            float now = Time.unscaledTime;
            for (int i = pendingTdmRespawns.Count - 1; i >= 0; i--)
            {
                PendingRespawn pr = pendingTdmRespawns[i];
                if (now >= pr.RespawnAtUnscaled)
                {
                    pendingTdmRespawns.RemoveAt(i);
                    RespawnTdmPlayerServer(pr.ClientId, pr.TeamId);
                }
            }

            if (tdmDropGraceRemaining > 0f)
            {
                tdmDropGraceRemaining = Mathf.Max(0f, tdmDropGraceRemaining - Time.deltaTime);
                return;
            }

            NetMatchTimeRemaining.Value = Mathf.Max(0f, NetMatchTimeRemaining.Value - Time.deltaTime);
            if (NetMatchTimeRemaining.Value <= 0f)
                ConcludeTdmMatchServer();
        }

        private bool HasPendingRespawn(ulong clientId)
        {
            for (int i = 0; i < pendingTdmRespawns.Count; i++)
            {
                if (pendingTdmRespawns[i].ClientId == clientId)
                    return true;
            }
            return false;
        }

        private void EnqueueTdmRespawnServer(ulong victimClientId, byte victimTeam)
        {
            if (NetworkManager == null || !NetworkManager.ConnectedClients.ContainsKey(victimClientId))
                return;
            if (HasPendingRespawn(victimClientId))
                return;

            NotifyTdmRespawningRpc(GameConstants.TdmRespawnDelaySeconds, RpcTarget.Single(victimClientId, RpcTargetUse.Temp));
            pendingTdmRespawns.Add(new PendingRespawn
            {
                ClientId = victimClientId,
                TeamId = victimTeam,
                RespawnAtUnscaled = Time.unscaledTime + GameConstants.TdmRespawnDelaySeconds
            });
        }

        private void ReconcilePendingTdmRespawnsServer()
        {
            if (NetworkManager == null)
                return;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null)
                    continue;
                CharacterHealth h = client.PlayerObject.GetComponent<CharacterHealth>();
                if (h != null && h.IsDead && !HasPendingRespawn(client.ClientId))
                    EnqueueTdmRespawnServer(client.ClientId, ResolvePlayerTeam(client.ClientId));
            }
        }

        private void ResolveTdmTeamSpawns()
        {
            tdmBlueSpawns.Clear();
            tdmRedSpawns.Clear();
            tdmBlueSpawnCursor = 0;
            tdmRedSpawnCursor = 0;

            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawns != null && spawns.Length > 1)
                Array.Sort(spawns, (a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));

            if (spawns == null || spawns.Length == 0)
                return;

            // Exactly 2 opposite team spawn points: 1 shared spawn for Team Blue (SW) and 1 opposite for Team Red (NE).
            AddNamedOrFallbackSpawn(spawns, "Spawn_SW_OpenValley", 0, tdmBlueSpawns);
            Transform blueAnchor = tdmBlueSpawns.Count > 0 ? tdmBlueSpawns[0] : null;
            int farthestIdx = FindFarthestSpawnIndex(spawns, blueAnchor);
            AddNamedOrFallbackSpawn(spawns, "Spawn_NE_Cliffside", farthestIdx, tdmRedSpawns);
        }

        private static int FindFarthestSpawnIndex(GameObject[] spawns, Transform anchor)
        {
            if (spawns == null || spawns.Length == 0)
                return 0;
            if (anchor == null)
                return spawns.Length - 1;

            int bestIdx = 0;
            float bestDistSqr = -1f;
            for (int i = 0; i < spawns.Length; i++)
            {
                if (spawns[i] == null || spawns[i].transform == anchor)
                    continue;
                float d = (spawns[i].transform.position - anchor.position).sqrMagnitude;
                if (d > bestDistSqr)
                {
                    bestDistSqr = d;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private static void AddNamedOrFallbackSpawn(GameObject[] spawns, string targetName, int fallbackIdx, List<Transform> list)
        {
            for (int i = 0; i < spawns.Length; i++)
            {
                if (spawns[i] != null && spawns[i].name == targetName)
                {
                    list.Add(spawns[i].transform);
                    return;
                }
            }
            if (spawns.Length > 0)
                list.Add(spawns[Mathf.Clamp(fallbackIdx, 0, spawns.Length - 1)].transform);
        }

        private void GetNextTdmSpawnPose(byte teamId, out Vector3 pos, out Quaternion rot)
        {
            if (tdmBlueSpawns.Count == 0 || tdmRedSpawns.Count == 0)
                ResolveTdmTeamSpawns();

            List<Transform> list = teamId == 0 ? tdmBlueSpawns : tdmRedSpawns;
            List<Transform> oppList = teamId == 0 ? tdmRedSpawns : tdmBlueSpawns;
            if (list.Count == 0)
            {
                pos = teamId == 0 ? new Vector3(70f, 12f, 70f) : new Vector3(150f, 12f, 150f);
                rot = Quaternion.LookRotation((new Vector3(110f, pos.y, 110f) - pos).normalized, Vector3.up);
                return;
            }

            int cursor = teamId == 0 ? tdmBlueSpawnCursor++ : tdmRedSpawnCursor++;
            Transform t = list[0];
            Transform opp = oppList.Count > 0 ? oppList[0] : null;
            if (opp != null)
            {
                Vector3 toOpp = opp.position - t.position;
                toOpp.y = 0f;
                rot = toOpp.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toOpp.normalized, Vector3.up) : t.rotation;
            }
            else
            {
                rot = t.rotation;
            }

            Vector3 sideRight = rot * Vector3.right;
            float sideOffset = ((cursor % 3) - 1) * 1.15f;
            pos = t.position + sideRight * sideOffset + Vector3.up * 0.25f;
        }

        private void RespawnTdmPlayerServer(ulong clientId, byte teamId)
        {
            if (NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) || client.PlayerObject == null)
                return;

            PlayerNetworkController pnc = client.PlayerObject.GetComponent<PlayerNetworkController>();
            if (pnc == null)
                return;

            GetNextTdmSpawnPose(teamId, out Vector3 pos, out Quaternion rot);
            pnc.ServerRespawnAt(pos, rot.eulerAngles.y, 75f);
        }

        private void ConcludeTdmMatchServer()
        {
            if (matchEnded)
                return;
            matchEnded = true;
            NetMatchOver.Value = true;

            int blue = NetTeamBlueKills.Value;
            int red = NetTeamRedKills.Value;
            int winningTeam = blue > red ? 0 : (red > blue ? 1 : 2); // 2 = Tie
            string winnerText = winningTeam == 0 ? "TEAM BLUE" : (winningTeam == 1 ? "TEAM RED" : "TIE MATCH");
            NetWinnerName.Value = new NetworkPlayerNameData(winnerText);

            int total = NetworkManager != null ? NetworkManager.ConnectedClientsList.Count : 0;
            BroadcastTdmMatchResultRpc(winningTeam, blue, red, total, GameConstants.TdmMatchDurationSeconds);
            Invoke(nameof(ReturnAllToLobbyServer), matchEndReturnDelay);
        }

        private void SpawnConnectedPlayers()
        {
            if (!IsServer || NetworkManager == null)
                return;

            GameObject[] spawns = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawns != null && spawns.Length > 1)
                Array.Sort(spawns, (a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));

            int spawnIdx = 0;
            bool largeBrDrop = !IsTeamDeathmatch &&
                (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.ActiveRoomCapacity >= GameConstants.MaxPlayers ||
                 UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameConstants.SceneBRIsland);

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
                byte teamId = (byte)(spawnIdx % 2);
                string pName = $"Operator_{client.ClientId}";
                WeaponId primaryWeapon = WeaponId.AssaultRifle;
                WeaponId secondaryWeapon = WeaponId.SMG;
                if (NetworkSessionManager.Instance != null &&
                    NetworkSessionManager.Instance.ActiveSessions.TryGetValue(client.ClientId, out ConnectedPlayerSession session))
                {
                    charIdx = session.characterIndex;
                    teamId = session.teamId;
                    pName = session.playerName;
                    primaryWeapon = session.primaryWeaponId;
                    secondaryWeapon = session.secondaryWeaponId;
                }

                if (IsTeamDeathmatch)
                    GetNextTdmSpawnPose(teamId, out pos, out rot);
                else if (largeBrDrop)
                    pos += Vector3.up * 165f;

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
                        spawned.NetTeamId.Value = teamId;
                        spawned.NetIsParachuting.Value = largeBrDrop;
                        spawned.NetLoadoutPrimaryWeapon.Value = (byte)primaryWeapon;
                        spawned.NetLoadoutSecondaryWeapon.Value = (byte)secondaryWeapon;
                        spawned.NetActiveWeaponId.Value = (byte)primaryWeapon;
                        spawned.NetActiveSlot.Value = (byte)WeaponSlot.Primary;

                        CharacterHealth spawnedHealth = spawned.GetComponent<CharacterHealth>();
                        if (IsTeamDeathmatch)
                            spawned.GetComponent<CharacterHealth>()?.ApplyArmor(75f);
                        spawnedHealth?.SetKnockdownEnabled(largeBrDrop && IsTeamBasedMode);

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

            if (IsTeamDeathmatch)
            {
                byte killerTeam = ResolvePlayerTeam(killerClientId);
                byte victimTeam = ResolvePlayerTeam(victimClientId);
                if (killerTeam != victimTeam)
                {
                    if (killerTeam == 0) NetTeamBlueKills.Value += 1;
                    else NetTeamRedKills.Value += 1;
                }

                BroadcastKillFeedRpc($"{killerName} [{weaponName}] {victimName}");
                EnqueueTdmRespawnServer(victimClientId, victimTeam);
                return;
            }

            RegisterEliminationServer(victimClientId, $"{killerName} [{weaponName}] {victimName}");
        }

        private void OnServerKnockConfirmed(ulong attackerClientId, ulong victimClientId)
        {
            if (!IsServer || matchEnded || attackerClientId == victimClientId)
                return;

            string attackerName = ResolvePlayerName(attackerClientId);
            string victimName = ResolvePlayerName(victimClientId);
            BroadcastKillFeedRpc($"{attackerName} [KNOCKED] {victimName}");
            NotifyClientKnockRpc(victimName, RpcTarget.Single(attackerClientId, RpcTargetUse.Temp));

            if (CurrentMatchMode != MatchMode.BattleRoyaleDuo && CurrentMatchMode != MatchMode.BattleRoyaleSquad)
                return;

            byte victimTeam = ResolvePlayerTeam(victimClientId);
            bool hasStandingTeammate = false;
            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null || ResolvePlayerTeam(client.ClientId) != victimTeam)
                    continue;

                CharacterHealth teammateHealth = client.PlayerObject.GetComponent<CharacterHealth>();
                if (teammateHealth != null && !teammateHealth.IsDead && !teammateHealth.IsKnockedDown)
                {
                    hasStandingTeammate = true;
                    break;
                }
            }

            if (hasStandingTeammate)
                return;

            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null || ResolvePlayerTeam(client.ClientId) != victimTeam)
                    continue;

                CharacterHealth teammateHealth = client.PlayerObject.GetComponent<CharacterHealth>();
                if (teammateHealth != null && teammateHealth.FinishKnockdown())
                {
                    if (!eliminationOrder.Contains(client.ClientId))
                        eliminationOrder.Add(client.ClientId);
                }
            }

            BroadcastKillFeedRpc($"Team {victimTeam + 1} wiped");
        }

        private byte ResolvePlayerTeam(ulong clientId)
        {
            if (NetworkManager != null && NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) && client.PlayerObject != null)
            {
                PlayerNetworkController pnc = client.PlayerObject.GetComponent<PlayerNetworkController>();
                if (pnc != null)
                    return pnc.NetTeamId.Value;
            }
            if (NetworkSessionManager.Instance != null &&
                NetworkSessionManager.Instance.ActiveSessions.TryGetValue(clientId, out ConnectedPlayerSession session))
            {
                return session.teamId;
            }
            return 0;
        }

        private void OnServerZoneEliminated(ulong victimClientId)
        {
            if (!IsServer || matchEnded)
                return;

            string victimName = ResolvePlayerName(victimClientId);
            if (IsTeamDeathmatch)
            {
                BroadcastKillFeedRpc($"{victimName} [OUT OF BOUNDS]");
                EnqueueTdmRespawnServer(victimClientId, ResolvePlayerTeam(victimClientId));
                return;
            }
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

            bool squadMode = CurrentMatchMode == MatchMode.BattleRoyaleDuo || CurrentMatchMode == MatchMode.BattleRoyaleSquad;
            int aliveTeams = 0;
            byte winningTeam = byte.MaxValue;
            if (squadMode && NetworkManager != null)
            {
                HashSet<byte> teams = new HashSet<byte>();
                foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
                {
                    if (client.ClientId == excludingClientId || client.PlayerObject == null)
                        continue;
                    CharacterHealth h = client.PlayerObject.GetComponent<CharacterHealth>();
                    PlayerNetworkController p = client.PlayerObject.GetComponent<PlayerNetworkController>();
                    if (h != null && !h.IsDead && p != null)
                        teams.Add(p.NetTeamId.Value);
                }
                aliveTeams = teams.Count;
                if (aliveTeams == 1)
                {
                    foreach (byte team in teams) winningTeam = team;
                }
            }

            if (total > 1 && !matchEnded && !IsTeamDeathmatch &&
                (squadMode ? aliveTeams <= 1 : alive <= 1))
            {
                matchEnded = true;
                NetMatchOver.Value = true;
                if (squadMode && winningTeam != byte.MaxValue && NetworkManager != null)
                {
                    foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
                    {
                        PlayerNetworkController player = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerNetworkController>() : null;
                        CharacterHealth health = client.PlayerObject != null ? client.PlayerObject.GetComponent<CharacterHealth>() : null;
                        if (player != null && health != null && !health.IsDead && player.NetTeamId.Value == winningTeam)
                        {
                            lastAliveId = client.ClientId;
                            break;
                        }
                    }
                }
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
        private void NotifyClientKnockRpc(string victimName, RpcParams rpcParams = default)
        {
            LocalKnockConfirmed?.Invoke(victimName);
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

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyTdmRespawningRpc(float respawnSeconds, RpcParams rpcParams = default)
        {
            LocalTdmRespawnStarted?.Invoke(respawnSeconds);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastTdmMatchResultRpc(int winningTeam, int blueKills, int redKills, int totalPlayers, float durationSeconds)
        {
            int localTeam = 0;
            if (NetworkManager != null && NetworkManager.LocalClient != null && NetworkManager.LocalClient.PlayerObject != null)
            {
                PlayerNetworkController pnc = NetworkManager.LocalClient.PlayerObject.GetComponent<PlayerNetworkController>();
                if (pnc != null)
                    localTeam = pnc.NetTeamId.Value;
            }

            int placement = winningTeam == 2 ? 1 : (localTeam == winningTeam ? 1 : 2);
            RecordLocalResult(placement, totalPlayers, durationSeconds);
            LocalTdmMatchEnded?.Invoke(winningTeam, blueKills, redKills, durationSeconds);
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
                mapName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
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
