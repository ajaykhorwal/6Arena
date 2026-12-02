using SixArena.Core;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Ground loot or supply crate item that prevents duplicate collection via server authority.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldLootPickup : NetworkBehaviour
    {
        [SerializeField] private LootItemSO lootItem;
        [SerializeField, Min(1)] private int quantity = 1;
        [SerializeField, Min(0.5f)] private float pickupRadius = 3.5f;

        public readonly NetworkVariable<bool> NetCollected = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public LootItemSO LootItem => lootItem;
        public int Quantity => quantity;

        public void Configure(LootItemSO item, int amount)
        {
            lootItem = item;
            quantity = Mathf.Max(1, amount);
        }

        [Rpc(SendTo.Server)]
        public void RequestCollectRpc(NetworkObjectReference collectorRef)
        {
            if (NetCollected.Value || lootItem == null)
                return;

            if (!collectorRef.TryGet(out NetworkObject collectorObj))
                return;

            if (Vector3.Distance(collectorObj.transform.position, transform.position) > pickupRadius)
                return;

            PlayerInventoryController inv = collectorObj.GetComponent<PlayerInventoryController>();
            if (inv == null)
                return;

            if (!inv.TryAddItemServer(lootItem, quantity))
                return;

            NetCollected.Value = true;
            if (NetworkObject != null && NetworkObject.IsSpawned)
                NetworkObject.Despawn(true);
            else
                Destroy(gameObject);
        }
    }
}
