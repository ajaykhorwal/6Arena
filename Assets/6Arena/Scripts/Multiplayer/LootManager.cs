using System.Collections.Generic;
using SixArena.Core;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Authoritative server loot spawner distributing rarity-tiered weapons, ammo, armor,
    /// healing items, and attachments across map loot markers.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LootManager : NetworkBehaviour
    {
        [SerializeField] private LootItemSO[] lootTable;
        [SerializeField] private WorldLootPickup defaultLootPrefab;
        [SerializeField] private Transform[] explicitSpawnPoints;

        private readonly List<WorldLootPickup> activePickups = new List<WorldLootPickup>();

        public static LootManager Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        public int GetLootIndex(LootItemSO item)
        {
            if (item == null || lootTable == null)
                return -1;
            for (int i = 0; i < lootTable.Length; i++)
            {
                if (lootTable[i] == item)
                    return i;
            }
            return -1;
        }

        public LootItemSO GetLootByIndex(int index)
        {
            if (lootTable == null || index < 0 || index >= lootTable.Length)
                return null;
            return lootTable[index];
        }

        public void SpawnMatchLootServer()
        {
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
                return;

            if (lootTable == null || lootTable.Length == 0 || defaultLootPrefab == null)
                return;

            Transform[] points = ResolveSpawnPoints();
            foreach (Transform point in points)
            {
                if (point == null) continue;
                LootItemSO chosen = PickWeightedLoot();
                if (chosen == null) continue;

                int lootIdx = GetLootIndex(chosen);
                WorldLootPickup pickup = Instantiate(defaultLootPrefab, point.position + Vector3.up * 0.25f, Quaternion.identity);
                pickup.Configure(chosen, chosen.defaultQuantity, lootIdx);
                if (pickup.NetworkObject != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    pickup.NetworkObject.Spawn(true);
                pickup.SyncNetworkMetadataServer(lootIdx, chosen.defaultQuantity);
                activePickups.Add(pickup);
            }
        }

        private Transform[] ResolveSpawnPoints()
        {
            if (explicitSpawnPoints != null && explicitSpawnPoints.Length > 0)
                return explicitSpawnPoints;

            GameObject[] tagged = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            Transform[] result = new Transform[tagged.Length];
            for (int i = 0; i < tagged.Length; i++)
                result[i] = tagged[i].transform;
            return result;
        }

        private LootItemSO PickWeightedLoot()
        {
            float totalWeight = 0f;
            foreach (LootItemSO item in lootTable)
            {
                if (item != null)
                    totalWeight += GetRarityWeight(item.rarity);
            }

            if (totalWeight <= 0f)
                return null;

            float roll = Random.Range(0f, totalWeight);
            float accum = 0f;
            foreach (LootItemSO item in lootTable)
            {
                if (item == null) continue;
                accum += GetRarityWeight(item.rarity);
                if (roll <= accum)
                    return item;
            }
            return lootTable[0];
        }

        private static float GetRarityWeight(LootRarity rarity)
        {
            return rarity switch
            {
                LootRarity.Common => 45f,
                LootRarity.Uncommon => 28f,
                LootRarity.Rare => 16f,
                LootRarity.Epic => 8f,
                LootRarity.Legendary => 3f,
                _ => 20f
            };
        }
    }
}
