using SixArena.Core;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Ground loot or supply crate item that replicates its item definition to all clients
    /// and prevents duplicate collection via server authority.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldLootPickup : NetworkBehaviour
    {
        [SerializeField] private LootItemSO lootItem;
        [SerializeField, Min(1)] private int quantity = 1;
        [SerializeField, Min(0.5f)] private float pickupRadius = 3.5f;

        public readonly NetworkVariable<bool> NetCollected = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> NetLootIndex = new NetworkVariable<int>(
            -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> NetQuantity = new NetworkVariable<int>(
            1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public LootItemSO LootItem => ResolveLootItem();
        public int Quantity => IsSpawned ? Mathf.Max(1, NetQuantity.Value) : quantity;

        public void Configure(LootItemSO item, int amount, int lootIndex = -1)
        {
            lootItem = item;
            quantity = Mathf.Max(1, amount);
            if (IsServer)
            {
                NetLootIndex.Value = lootIndex >= 0 ? lootIndex : (LootManager.Instance != null ? LootManager.Instance.GetLootIndex(item) : -1);
                NetQuantity.Value = quantity;
            }
        }

        public void SyncNetworkMetadataServer(int lootIndex, int amount)
        {
            if (!IsServer)
                return;
            NetLootIndex.Value = lootIndex;
            NetQuantity.Value = Mathf.Max(1, amount);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ResolveLootItem();
        }

        private LootItemSO ResolveLootItem()
        {
            if (lootItem != null)
                return lootItem;
            if (IsSpawned && NetLootIndex.Value >= 0 && LootManager.Instance != null)
                lootItem = LootManager.Instance.GetLootByIndex(NetLootIndex.Value);
            return lootItem;
        }

        [Rpc(SendTo.Server)]
        public void RequestCollectRpc(NetworkObjectReference collectorRef)
        {
            LootItemSO item = ResolveLootItem();
            if (NetCollected.Value || item == null)
                return;

            if (!collectorRef.TryGet(out NetworkObject collectorObj))
                return;

            if (Vector3.Distance(collectorObj.transform.position, transform.position) > pickupRadius)
                return;

            PlayerInventoryController inv = collectorObj.GetComponent<PlayerInventoryController>();
            if (inv == null)
                return;

            if (!inv.TryAddItemServer(item, Quantity))
                return;

            NetCollected.Value = true;
            if (NetworkObject != null && NetworkObject.IsSpawned)
                NetworkObject.Despawn(true);
            else
                Destroy(gameObject);
        }
    }
}
