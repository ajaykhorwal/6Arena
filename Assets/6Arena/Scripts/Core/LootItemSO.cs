using UnityEngine;

namespace SixArena.Core
{
    public enum LootItemType : byte
    {
        Weapon = 0,
        Ammo = 1,
        Medkit = 2,
        Bandage = 3,
        ArmorVest = 4,
        Helmet = 5,
        Backpack = 6,
        Attachment = 7,
        Grenade = 8
    }

    /// <summary>
    /// Data-driven Battle Royale loot item definition with rarity tier, backpack weight, and item payload.
    /// </summary>
    [CreateAssetMenu(fileName = "LootItem", menuName = "6Arena/Loot/Loot Item")]
    public sealed class LootItemSO : ScriptableObject
    {
        public string itemId = "medkit";
        public string displayName = "First Aid Kit";
        public LootItemType itemType = LootItemType.Medkit;
        public LootRarity rarity = LootRarity.Uncommon;
        [Min(0)] public int weight = 8;
        [Min(1)] public int defaultQuantity = 1;
        [Min(0f)] public float restoreAmount = 60f;
        public WeaponSlot ammoTargetSlot = WeaponSlot.Primary;
        public WeaponStatsSO weaponStats;
        public WeaponAttachmentSO attachment;
        public GameObject worldPickupPrefab;
    }
}
