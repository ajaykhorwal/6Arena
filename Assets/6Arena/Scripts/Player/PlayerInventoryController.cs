using System;
using System.Collections.Generic;
using SixArena.Combat;
using SixArena.Core;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Player
{
    [Serializable]
    public sealed class InventorySlotEntry
    {
        public LootItemSO item;
        public int quantity;
    }

    /// <summary>
    /// Server-validated player inventory managing backpack capacity, healing items, armor/helmets,
    /// attachments, and ground loot pickup/drop requests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInventoryController : NetworkBehaviour
    {
        [SerializeField, Min(20)] private int baseBackpackCapacity = 60;
        [SerializeField] private CharacterHealth health;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private CharacterAnimationDriver animationDriver;

        private readonly List<InventorySlotEntry> items = new List<InventorySlotEntry>();

        public readonly NetworkVariable<int> NetBackpackCapacity = new NetworkVariable<int>(
            60, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> NetCurrentWeight = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetHelmetLevel = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetVestLevel = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public IReadOnlyList<InventorySlotEntry> Items => items;

        public event Action InventoryChanged;

        private void Awake()
        {
            if (health == null) health = GetComponent<CharacterHealth>();
            if (weaponController == null) weaponController = GetComponent<WeaponController>();
            if (animationDriver == null) animationDriver = GetComponent<CharacterAnimationDriver>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
                NetBackpackCapacity.Value = baseBackpackCapacity;
        }

        public bool TryAddItemServer(LootItemSO item, int quantity)
        {
            if (item == null || quantity <= 0)
                return false;

            if (item.itemType == LootItemType.Weapon && item.weaponStats != null && weaponController != null)
            {
                weaponController.EquipWeapon(item.weaponStats);
                if (IsServer && IsSpawned && !IsOwner)
                    OwnerEquipWeaponByIdRpc((byte)item.weaponStats.weaponId);
                return true;
            }

            if (item.itemType == LootItemType.Ammo && weaponController != null)
            {
                weaponController.AddAmmo(item.ammoTargetSlot, quantity);
                if (IsServer && IsSpawned && !IsOwner)
                    OwnerAddAmmoRpc((byte)item.ammoTargetSlot, quantity);
                InventoryChanged?.Invoke();
                return true;
            }

            if (item.itemType == LootItemType.Attachment && item.attachment != null && weaponController != null)
            {
                weaponController.EquipAttachment(item.attachment);
                InventoryChanged?.Invoke();
                return true;
            }

            if (item.itemType == LootItemType.ArmorVest && health != null)
            {
                health.ApplyArmor(item.restoreAmount > 0f ? item.restoreAmount : 50f);
                if (IsServer)
                    NetVestLevel.Value = (byte)Mathf.Max(NetVestLevel.Value, (int)item.rarity + 1);
                InventoryChanged?.Invoke();
                return true;
            }

            if (item.itemType == LootItemType.Helmet)
            {
                if (IsServer)
                    NetHelmetLevel.Value = (byte)Mathf.Max(NetHelmetLevel.Value, (int)item.rarity + 1);
                InventoryChanged?.Invoke();
                return true;
            }

            if (item.itemType == LootItemType.Backpack)
            {
                int bonus = ((int)item.rarity + 1) * 25;
                if (IsServer)
                    NetBackpackCapacity.Value = Mathf.Max(NetBackpackCapacity.Value, baseBackpackCapacity + bonus);
                InventoryChanged?.Invoke();
                return true;
            }

            int addedWeight = item.weight * quantity;
            int cap = IsSpawned ? NetBackpackCapacity.Value : baseBackpackCapacity;
            if (CalculateWeight() + addedWeight > cap)
                return false;

            foreach (InventorySlotEntry existing in items)
            {
                if (existing.item == item)
                {
                    existing.quantity += quantity;
                    RecalculateWeight();
                    InventoryChanged?.Invoke();
                    return true;
                }
            }

            items.Add(new InventorySlotEntry { item = item, quantity = quantity });
            RecalculateWeight();
            InventoryChanged?.Invoke();
            return true;
        }

        public void SortInventory()
        {
            items.Sort((a, b) =>
            {
                int rarityCmp = b.item.rarity.CompareTo(a.item.rarity);
                return rarityCmp != 0 ? rarityCmp : a.item.itemType.CompareTo(b.item.itemType);
            });
            InventoryChanged?.Invoke();
        }

        public void RequestUseHealing()
        {
            if (IsSpawned)
                UseHealingRpc();
            else
                ExecuteUseHealing();
        }

        [Rpc(SendTo.Server)]
        private void UseHealingRpc()
        {
            ExecuteUseHealing();
        }

        private void ExecuteUseHealing()
        {
            if (health == null || health.IsDead || health.CurrentHealth >= health.MaximumHealth)
                return;

            for (int i = 0; i < items.Count; i++)
            {
                LootItemSO item = items[i].item;
                if (item != null && (item.itemType == LootItemType.Medkit || item.itemType == LootItemType.Bandage))
                {
                    if (health.ApplyHealing(item.restoreAmount > 0f ? item.restoreAmount : 35f))
                    {
                        items[i].quantity--;
                        if (items[i].quantity <= 0)
                            items.RemoveAt(i);
                        RecalculateWeight();
                        InventoryChanged?.Invoke();
                        animationDriver?.TriggerAction(CharacterAnimAction.Heal);
                    }
                    return;
                }
            }
        }

        [Rpc(SendTo.Owner)]
        private void OwnerEquipWeaponByIdRpc(byte weaponIdByte)
        {
            if (weaponController == null || !Enum.IsDefined(typeof(WeaponId), weaponIdByte))
                return;
            WeaponStatsSO stats = weaponController.ResolveWeaponStatsById((WeaponId)weaponIdByte);
            if (stats != null)
                weaponController.EquipWeapon(stats);
        }

        [Rpc(SendTo.Owner)]
        private void OwnerAddAmmoRpc(byte slotByte, int amount)
        {
            if (weaponController != null && Enum.IsDefined(typeof(WeaponSlot), slotByte))
                weaponController.AddAmmo((WeaponSlot)slotByte, amount);
        }

        [Rpc(SendTo.Server)]
        public void RequestDropItemRpc(int index)
        {
            if (index < 0 || index >= items.Count)
                return;
            items.RemoveAt(index);
            RecalculateWeight();
            InventoryChanged?.Invoke();
        }

        private int CalculateWeight()
        {
            int total = 0;
            foreach (InventorySlotEntry e in items)
            {
                if (e.item != null)
                    total += e.item.weight * e.quantity;
            }
            return total;
        }

        private void RecalculateWeight()
        {
            if (IsServer)
                NetCurrentWeight.Value = CalculateWeight();
        }
    }
}
