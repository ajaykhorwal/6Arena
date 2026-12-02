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
    /// Controls shrinking safe-zone phases and outside-zone damage on the server or in offline play.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZoneManager : NetworkBehaviour
    {
        [SerializeField] private Vector3 initialCenter = new Vector3(512f, 0f, 512f);
        [SerializeField] private float initialRadius = 520f;
        [SerializeField] private SafeZonePhaseConfig[] phases =
        {
            new SafeZonePhaseConfig { waitSeconds = 45f, shrinkSeconds = 30f, targetRadius = 340f, damagePerSecond = 2f },
            new SafeZonePhaseConfig { waitSeconds = 35f, shrinkSeconds = 25f, targetRadius = 190f, damagePerSecond = 5f },
            new SafeZonePhaseConfig { waitSeconds = 25f, shrinkSeconds = 20f, targetRadius = 90f, damagePerSecond = 10f },
            new SafeZonePhaseConfig { waitSeconds = 20f, shrinkSeconds = 18f, targetRadius = 28f, damagePerSecond = 18f },
            new SafeZonePhaseConfig { waitSeconds = 15f, shrinkSeconds = 15f, targetRadius = 6f, damagePerSecond = 30f }
        };

        public readonly NetworkVariable<Vector3> NetCurrentCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetCurrentRadius = new NetworkVariable<float>(520f);
        public readonly NetworkVariable<Vector3> NetNextCenter = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> NetNextRadius = new NetworkVariable<float>(340f);
        public readonly NetworkVariable<int> NetPhaseIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> NetPhaseTimer = new NetworkVariable<float>(45f);
        public readonly NetworkVariable<bool> NetIsShrinking = new NetworkVariable<bool>(false);

        private Vector3 shrinkStartCenter;
        private float shrinkStartRadius;
        private float damageTickAccumulator;
        private bool zoneActive;
        private bool hasTerrainBounds;
        private Vector2 terrainMinimum;
        private Vector2 terrainMaximum;

        public static ZoneManager Instance { get; private set; }
        public event Action<int, bool> ZonePhaseChanged;

        private bool HasAuthority
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                return manager == null || !manager.IsListening ? !IsSpawned : IsServer && IsSpawned;
            }
        }

        private void Awake()
        {
            Instance = this;
            CacheTerrainBounds();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (!zoneActive && (manager == null || !manager.IsListening))
                InitializeZone();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
                InitializeZone();
        }

        public void InitializeZone()
        {
            if (phases == null || phases.Length == 0)
                return;

            Vector3 center = ConstrainCircle(initialCenter, initialRadius, out float radius);
            NetCurrentCenter.Value = center;
            NetCurrentRadius.Value = radius;
            NetPhaseIndex.Value = 0;
            NetIsShrinking.Value = false;
            NetPhaseTimer.Value = phases[0].waitSeconds;
            ChooseNextCenter(center, radius, phases[0].targetRadius);
            zoneActive = true;
            ZonePhaseChanged?.Invoke(0, false);
        }

        private void Update()
        {
            if (!HasAuthority || !zoneActive || phases == null || phases.Length == 0)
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

            Vector3 center = NetCurrentCenter.Value;
            float radius = NetCurrentRadius.Value;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening)
            {
                foreach (NetworkClient client in manager.ConnectedClientsList)
                {
                    if (client.PlayerObject == null)
                        continue;
                    ApplyOutsideDamage(client.PlayerObject.GetComponent<CharacterHealth>(), center, radius, dps);
                }
                return;
            }

            CharacterHealth[] characters = FindObjectsByType<CharacterHealth>(FindObjectsSortMode.None);
            foreach (CharacterHealth health in characters)
                ApplyOutsideDamage(health, center, radius, dps);
        }

        private void ChooseNextCenter(Vector3 currentCenter, float currentRadius, float nextRadius)
        {
            float maxOffset = Mathf.Max(0f, currentRadius - nextRadius);
            Vector2 offset = UnityEngine.Random.insideUnitCircle * (maxOffset * 0.75f);
            Vector3 proposedCenter = new Vector3(currentCenter.x + offset.x, currentCenter.y, currentCenter.z + offset.y);
            NetNextCenter.Value = ConstrainCircle(proposedCenter, nextRadius, out float boundedRadius);
            NetNextRadius.Value = boundedRadius;
        }

        private void CacheTerrainBounds()
        {
            Terrain[] terrains = Terrain.activeTerrains;
            if (terrains == null || terrains.Length == 0)
                return;

            float minX = float.PositiveInfinity;
            float minZ = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxZ = float.NegativeInfinity;

            foreach (Terrain terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null)
                    continue;

                Vector3 position = terrain.transform.position;
                Vector3 scale = terrain.transform.lossyScale;
                Vector3 size = terrain.terrainData.size;
                float x1 = position.x + size.x * scale.x;
                float z1 = position.z + size.z * scale.z;
                minX = Mathf.Min(minX, position.x, x1);
                minZ = Mathf.Min(minZ, position.z, z1);
                maxX = Mathf.Max(maxX, position.x, x1);
                maxZ = Mathf.Max(maxZ, position.z, z1);
            }

            if (float.IsInfinity(minX) || float.IsInfinity(minZ))
                return;

            terrainMinimum = new Vector2(minX, minZ);
            terrainMaximum = new Vector2(maxX, maxZ);
            hasTerrainBounds = true;
        }

        private Vector3 ConstrainCircle(Vector3 center, float radius, out float boundedRadius)
        {
            if (!hasTerrainBounds)
            {
                boundedRadius = Mathf.Max(0.1f, radius);
                return center;
            }

            float width = terrainMaximum.x - terrainMinimum.x;
            float depth = terrainMaximum.y - terrainMinimum.y;
            float maximumRadius = Mathf.Max(0.1f, Mathf.Min(width, depth) * 0.5f);
            boundedRadius = Mathf.Clamp(radius, 0.1f, maximumRadius);

            float minX = terrainMinimum.x + boundedRadius;
            float maxX = terrainMaximum.x - boundedRadius;
            float minZ = terrainMinimum.y + boundedRadius;
            float maxZ = terrainMaximum.y - boundedRadius;
            center.x = minX <= maxX ? Mathf.Clamp(center.x, minX, maxX) : (terrainMinimum.x + terrainMaximum.x) * 0.5f;
            center.z = minZ <= maxZ ? Mathf.Clamp(center.z, minZ, maxZ) : (terrainMinimum.y + terrainMaximum.y) * 0.5f;
            return center;
        }

        private static void ApplyOutsideDamage(CharacterHealth health, Vector3 center, float radius, float dps)
        {
            if (health == null || health.IsDead)
                return;

            Vector3 position = health.transform.position;
            float dx = position.x - center.x;
            float dz = position.z - center.z;
            if (dx * dx + dz * dz > radius * radius)
                health.ApplyDamage(dps, 1.0f, ulong.MaxValue);
        }

        public bool IsPositionInSafeZone(Vector3 worldPos)
        {
            Vector3 c = NetCurrentCenter.Value;
            float dx = worldPos.x - c.x;
            float dz = worldPos.z - c.z;
            return dx * dx + dz * dz <= NetCurrentRadius.Value * NetCurrentRadius.Value;
        }

        public float GetDistanceOutsideSafeZone(Vector3 worldPos)
        {
            Vector3 center = NetCurrentCenter.Value;
            float dx = worldPos.x - center.x;
            float dz = worldPos.z - center.z;
            return Mathf.Max(0f, Mathf.Sqrt(dx * dx + dz * dz) - NetCurrentRadius.Value);
        }
    }
}
