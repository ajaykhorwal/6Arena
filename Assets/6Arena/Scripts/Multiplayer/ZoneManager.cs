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
    /// Authoritative server Battle Royale Safe Zone controller handling randomized next circles,
    /// shrinking phases, countdown timers, and outside-zone blue damage ticks.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZoneManager : NetworkBehaviour
    {
        [SerializeField] private Vector3 initialCenter = new Vector3(110f, 0f, 110f);
        [SerializeField] private float initialRadius = 110f;
        [SerializeField] private SafeZonePhaseConfig[] phases =
        {
            new SafeZonePhaseConfig { waitSeconds = 45f, shrinkSeconds = 30f, targetRadius = 80f, damagePerSecond = 2f },
            new SafeZonePhaseConfig { waitSeconds = 35f, shrinkSeconds = 25f, targetRadius = 52f, damagePerSecond = 5f },
            new SafeZonePhaseConfig { waitSeconds = 25f, shrinkSeconds = 20f, targetRadius = 28f, damagePerSecond = 10f },
            new SafeZonePhaseConfig { waitSeconds = 20f, shrinkSeconds = 18f, targetRadius = 12f, damagePerSecond = 18f },
            new SafeZonePhaseConfig { waitSeconds = 15f, shrinkSeconds = 15f, targetRadius = 4f, damagePerSecond = 30f }
        };

        public readonly NetworkVariable<Vector3> NetCurrentCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetCurrentRadius = new NetworkVariable<float>(110f);
        public readonly NetworkVariable<Vector3> NetNextCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetNextRadius = new NetworkVariable<float>(80f);
        public readonly NetworkVariable<int> NetPhaseIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> NetPhaseTimer = new NetworkVariable<float>(45f);
        public readonly NetworkVariable<bool> NetIsShrinking = new NetworkVariable<bool>(false);

        private Vector3 shrinkStartCenter;
        private float shrinkStartRadius;
        private float damageTickAccumulator;
        private bool zoneActive;

        public static ZoneManager Instance { get; private set; }
        public event Action<int, bool> ZonePhaseChanged;

        private void Awake()
        {
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Core.GameConstants.SceneBattlefield)
                InitializeZone();
        }

        public void InitializeZone()
        {
            if (phases == null || phases.Length == 0)
                return;

            NetCurrentCenter.Value = initialCenter;
            NetCurrentRadius.Value = initialRadius;
            NetPhaseIndex.Value = 0;
            NetIsShrinking.Value = false;
            NetPhaseTimer.Value = phases[0].waitSeconds;
            ChooseNextCenter(initialCenter, initialRadius, phases[0].targetRadius);
            zoneActive = true;
            ZonePhaseChanged?.Invoke(0, false);
        }

        private void Update()
        {
            if (!IsServer || !zoneActive || phases == null || phases.Length == 0)
                return;

            int idx = Mathf.Clamp(NetPhaseIndex.Value, 0, phases.Length - 1);
            SafeZonePhaseConfig cfg = phases[idx];

            NetPhaseTimer.Value = Mathf.Max(0f, NetPhaseTimer.Value - Time.deltaTime);

            if (!NetIsShrinking.Value)
            {
                if (NetPhaseTimer.Value <= 0f)
                {
                    NetIsShrinking.Value = true;
                    shrinkStartCenter = NetCurrentCenter.Value;
                    shrinkStartRadius = NetCurrentRadius.Value;
                    NetPhaseTimer.Value = cfg.shrinkSeconds;
                    ZonePhaseChanged?.Invoke(idx, true);
                }
            }
            else
            {
                float progress = 1f - (NetPhaseTimer.Value / Mathf.Max(0.1f, cfg.shrinkSeconds));
                NetCurrentCenter.Value = Vector3.Lerp(shrinkStartCenter, NetNextCenter.Value, progress);
                NetCurrentRadius.Value = Mathf.Lerp(shrinkStartRadius, NetNextRadius.Value, progress);

                if (NetPhaseTimer.Value <= 0f)
                {
                    NetCurrentCenter.Value = NetNextCenter.Value;
                    NetCurrentRadius.Value = NetNextRadius.Value;
                    NetIsShrinking.Value = false;

                    if (idx + 1 < phases.Length)
                    {
                        int nextIdx = idx + 1;
                        NetPhaseIndex.Value = nextIdx;
                        NetPhaseTimer.Value = phases[nextIdx].waitSeconds;
                        ChooseNextCenter(NetCurrentCenter.Value, NetCurrentRadius.Value, phases[nextIdx].targetRadius);
                        ZonePhaseChanged?.Invoke(nextIdx, false);
                    }
                    else
                    {
                        NetPhaseTimer.Value = 0f;
                    }
                }
            }

            ApplyOutsideZoneDamage(cfg.damagePerSecond);
        }

        private void ApplyOutsideZoneDamage(float dps)
        {
            damageTickAccumulator += Time.deltaTime;
            if (damageTickAccumulator < 1.0f)
                return;
            damageTickAccumulator -= 1.0f;

            if (NetworkManager.Singleton == null)
                return;

            Vector3 center = NetCurrentCenter.Value;
            float radius = NetCurrentRadius.Value;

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
                if (dx * dx + dz * dz > radius * radius)
                    health.ApplyDamage(dps, 1.0f, ulong.MaxValue);
            }
        }

        private void ChooseNextCenter(Vector3 currentCenter, float currentRadius, float nextRadius)
        {
            float maxOffset = Mathf.Max(0f, currentRadius - nextRadius);
            Vector2 offset = UnityEngine.Random.insideUnitCircle * (maxOffset * 0.75f);
            NetNextCenter.Value = new Vector3(currentCenter.x + offset.x, currentCenter.y, currentCenter.z + offset.y);
            NetNextRadius.Value = nextRadius;
        }

        public bool IsPositionInSafeZone(Vector3 worldPos)
        {
            Vector3 c = NetCurrentCenter.Value;
            float dx = worldPos.x - c.x;
            float dz = worldPos.z - c.z;
            return dx * dx + dz * dz <= NetCurrentRadius.Value * NetCurrentRadius.Value;
        }
    }
}
