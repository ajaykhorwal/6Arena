using System;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    [Serializable]
    public struct SafeZonePhaseConfig
    {
        public float waitSeconds;
        public float shrinkSeconds;
        public float targetRadius;
        public float damagePerSecond;
    }

    /// <summary>
    /// Safe Zone controller supporting both authoritative NGO matches and offline solo Training launches:
    /// randomized next circles, shrinking phases, countdown timers, and outside-zone damage ticks.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZoneManager : NetworkBehaviour
    {
        [SerializeField] private Vector3 initialCenter = new Vector3(110f, 0f, 110f);
        [SerializeField] private float initialRadius = 110f;
        [SerializeField] private SafeZonePhaseConfig[] phases =
        {
            new SafeZonePhaseConfig { waitSeconds = 40f, shrinkSeconds = 28f, targetRadius = 78f, damagePerSecond = 2f },
            new SafeZonePhaseConfig { waitSeconds = 30f, shrinkSeconds = 24f, targetRadius = 50f, damagePerSecond = 5f },
            new SafeZonePhaseConfig { waitSeconds = 25f, shrinkSeconds = 20f, targetRadius = 28f, damagePerSecond = 10f },
            new SafeZonePhaseConfig { waitSeconds = 20f, shrinkSeconds = 18f, targetRadius = 12f, damagePerSecond = 18f },
            new SafeZonePhaseConfig { waitSeconds = 15f, shrinkSeconds = 15f, targetRadius = 0f, damagePerSecond = 30f }
        };

        public readonly NetworkVariable<Vector3> NetCurrentCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetCurrentRadius = new NetworkVariable<float>(110f);
        public readonly NetworkVariable<Vector3> NetNextCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetNextRadius = new NetworkVariable<float>(78f);
        public readonly NetworkVariable<int> NetPhaseIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> NetPhaseTimer = new NetworkVariable<float>(40f);
        public readonly NetworkVariable<bool> NetIsShrinking = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<bool> NetZoneEnabled = new NetworkVariable<bool>(false);

        private Vector3 localCurrentCenter = new Vector3(110f, 0f, 110f);
        private float localCurrentRadius = 110f;
        private Vector3 localNextCenter = new Vector3(110f, 0f, 110f);
        private float localNextRadius = 78f;
        private int localPhaseIndex;
        private float localPhaseTimer = 40f;
        private bool localIsShrinking;
        private bool offlineMode;

        private Vector3 shrinkStartCenter;
        private float shrinkStartRadius;
        private float damageTickAccumulator;
        private bool zoneActive;
        private CharacterHealth cachedOfflineLocalHealth;

        public static ZoneManager Instance { get; private set; }
        public event Action<int, bool> ZonePhaseChanged;
        public static event Action<ulong> ServerZoneEliminated;

        public Vector3 CurrentCenter => (!offlineMode && IsSpawned) ? NetCurrentCenter.Value : localCurrentCenter;
        public float CurrentRadius => (!offlineMode && IsSpawned) ? NetCurrentRadius.Value : localCurrentRadius;
        public Vector3 NextCenter => (!offlineMode && IsSpawned) ? NetNextCenter.Value : localNextCenter;
        public float NextRadius => (!offlineMode && IsSpawned) ? NetNextRadius.Value : localNextRadius;
        public int PhaseIndex => (!offlineMode && IsSpawned) ? NetPhaseIndex.Value : localPhaseIndex;
        public float PhaseTimer => (!offlineMode && IsSpawned) ? NetPhaseTimer.Value : localPhaseTimer;
        public bool IsShrinking => (!offlineMode && IsSpawned) ? NetIsShrinking.Value : localIsShrinking;
        public float CurrentDamagePerSecond => (phases != null && phases.Length > 0)
            ? phases[Mathf.Clamp(PhaseIndex, 0, phases.Length - 1)].damagePerSecond
            : 0f;
        public bool IsZoneActive => offlineMode ? zoneActive : (IsSpawned && NetZoneEnabled.Value);

        private void Awake()
        {
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            offlineMode = false;
            if (IsServer)
            {
                bool isTdm = (MatchManager.Instance != null && MatchManager.Instance.IsTeamDeathmatch) ||
                    (NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.ActiveMatchMode == Core.MatchMode.TeamDeathmatch);
                if (isTdm)
                    DisableZoneServer();
                else if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Core.GameConstants.SceneBattlefield)
                    InitializeZone();
            }
        }

        public void DisableZoneServer()
        {
            offlineMode = false;
            zoneActive = false;
            localIsShrinking = false;
            localCurrentRadius = 0f;
            if (IsServer && IsSpawned)
            {
                NetZoneEnabled.Value = false;
                NetIsShrinking.Value = false;
            }
        }

        public void InitializeZone()
        {
            if (phases == null || phases.Length == 0)
                return;

            offlineMode = false;
            localCurrentCenter = initialCenter;
            localCurrentRadius = initialRadius;
            localPhaseIndex = 0;
            localIsShrinking = false;
            localPhaseTimer = phases[0].waitSeconds;

            if (IsSpawned)
            {
                NetZoneEnabled.Value = true;
                NetCurrentCenter.Value = initialCenter;
                NetCurrentRadius.Value = initialRadius;
                NetPhaseIndex.Value = 0;
                NetIsShrinking.Value = false;
                NetPhaseTimer.Value = phases[0].waitSeconds;
            }
            ChooseNextCenter(initialCenter, initialRadius, phases[0].targetRadius);
            zoneActive = true;
            ZonePhaseChanged?.Invoke(0, false);
        }

        public void InitializeOfflineZone()
        {
            if (phases == null || phases.Length == 0)
                return;

            offlineMode = true;
            localCurrentCenter = initialCenter;
            localCurrentRadius = initialRadius;
            localPhaseIndex = 0;
            localIsShrinking = false;
            localPhaseTimer = phases[0].waitSeconds;
            ChooseNextCenter(initialCenter, initialRadius, phases[0].targetRadius);
            zoneActive = true;
            ZonePhaseChanged?.Invoke(0, false);
        }

        private void Update()
        {
            bool runSimulation = offlineMode || IsServer;
            if (!runSimulation || !zoneActive || phases == null || phases.Length == 0)
                return;
            if (MatchManager.Instance != null && MatchManager.Instance.IsTeamDeathmatch)
                return;
            if (!offlineMode && IsSpawned && !NetZoneEnabled.Value)
                return;

            int idx = Mathf.Clamp(localPhaseIndex, 0, phases.Length - 1);
            SafeZonePhaseConfig cfg = phases[idx];

            localPhaseTimer = Mathf.Max(0f, localPhaseTimer - Time.deltaTime);

            if (!localIsShrinking)
            {
                if (localPhaseTimer <= 0f)
                {
                    localIsShrinking = true;
                    shrinkStartCenter = localCurrentCenter;
                    shrinkStartRadius = localCurrentRadius;
                    localPhaseTimer = cfg.shrinkSeconds;
                    ZonePhaseChanged?.Invoke(idx, true);
                }
            }
            else
            {
                float progress = 1f - (localPhaseTimer / Mathf.Max(0.1f, cfg.shrinkSeconds));
                localCurrentCenter = Vector3.Lerp(shrinkStartCenter, localNextCenter, progress);
                localCurrentRadius = Mathf.Lerp(shrinkStartRadius, localNextRadius, progress);

                if (localPhaseTimer <= 0f)
                {
                    localCurrentCenter = localNextCenter;
                    localCurrentRadius = localNextRadius;
                    localIsShrinking = false;

                    if (idx + 1 < phases.Length)
                    {
                        localPhaseIndex = idx + 1;
                        localPhaseTimer = phases[localPhaseIndex].waitSeconds;
                        ChooseNextCenter(localCurrentCenter, localCurrentRadius, phases[localPhaseIndex].targetRadius);
                        ZonePhaseChanged?.Invoke(localPhaseIndex, false);
                    }
                    else
                    {
                        localPhaseTimer = 0f;
                    }
                }
            }

            if (!offlineMode && IsServer)
            {
                NetCurrentCenter.Value = localCurrentCenter;
                NetCurrentRadius.Value = localCurrentRadius;
                NetNextCenter.Value = localNextCenter;
                NetNextRadius.Value = localNextRadius;
                NetPhaseIndex.Value = localPhaseIndex;
                NetPhaseTimer.Value = localPhaseTimer;
                NetIsShrinking.Value = localIsShrinking;
            }

            ApplyOutsideZoneDamage(cfg.damagePerSecond);
        }

        private void ApplyOutsideZoneDamage(float dps)
        {
            damageTickAccumulator += Time.deltaTime;
            if (damageTickAccumulator < 1.0f)
                return;
            damageTickAccumulator -= 1.0f;

            Vector3 center = CurrentCenter;
            float radius = CurrentRadius;

            if (offlineMode)
            {
                if (cachedOfflineLocalHealth == null)
                {
                    CharacterOwnership[] allPlayers = FindObjectsByType<CharacterOwnership>(FindObjectsSortMode.None);
                    foreach (CharacterOwnership player in allPlayers)
                    {
                        if (player.IsLocallyOwned)
                        {
                            cachedOfflineLocalHealth = player.GetComponent<CharacterHealth>();
                            break;
                        }
                    }
                }

                if (cachedOfflineLocalHealth != null && !cachedOfflineLocalHealth.IsDead)
                {
                    Vector3 p = cachedOfflineLocalHealth.transform.position;
                    float dx = p.x - center.x;
                    float dz = p.z - center.z;
                    if (radius <= 0.01f || dx * dx + dz * dz > radius * radius)
                        cachedOfflineLocalHealth.ApplyDamage(dps, 1.0f, ulong.MaxValue);
                }
                return;
            }

            if (NetworkManager.Singleton == null)
                return;

            foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject == null)
                    continue;

                CharacterHealth health = client.PlayerObject.GetComponent<CharacterHealth>();
                if (health == null || health.IsDead)
                    continue;

                    Vector3 p = client.PlayerObject.transform.position;
                    float dx = p.x - center.x;
                    float dz = p.z - center.z;
                    if (radius <= 0.01f || dx * dx + dz * dz > radius * radius)
                    {
                        if (health.ApplyDamage(dps, 1.0f, ulong.MaxValue) && health.IsDead)
                            ServerZoneEliminated?.Invoke(client.ClientId);
                    }
            }
        }

        private void ChooseNextCenter(Vector3 currentCenter, float currentRadius, float nextRadius)
        {
            float maxOffset = Mathf.Max(0f, currentRadius - nextRadius);
            Vector2 offset = UnityEngine.Random.insideUnitCircle * (maxOffset * 0.65f);
            localNextCenter = new Vector3(currentCenter.x + offset.x, currentCenter.y, currentCenter.z + offset.y);
            localNextRadius = nextRadius;

            if (!offlineMode && IsServer)
            {
                NetNextCenter.Value = localNextCenter;
                NetNextRadius.Value = localNextRadius;
            }
        }

        public bool IsPositionInSafeZone(Vector3 worldPos)
        {
            if (!IsZoneActive)
                return true;
            Vector3 c = CurrentCenter;
            float r = CurrentRadius;
            if (r <= 0.01f)
                return false;
            float dx = worldPos.x - c.x;
            float dz = worldPos.z - c.z;
            return dx * dx + dz * dz <= r * r;
        }
    }
}
