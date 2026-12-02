using UnityEngine;

namespace SixArena.Core
{
    public enum AttachmentSlot : byte
    {
        Optic = 0,
        Muzzle = 1,
        Magazine = 2,
        Grip = 3
    }

    /// <summary>
    /// Modular weapon attachment configuration applied to equipped weapons at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponAttachment", menuName = "6Arena/Combat/Weapon Attachment")]
    public sealed class WeaponAttachmentSO : ScriptableObject
    {
        [Header("Identity")]
        public string attachmentId = "optic_red_dot";
        public string displayName = "Red Dot Sight";
        public AttachmentSlot slot = AttachmentSlot.Optic;
        public LootRarity rarity = LootRarity.Common;

        [Header("Modifiers")]
        [Min(0.1f)] public float spreadMultiplier = 1f;
        [Min(0.1f)] public float recoilMultiplier = 1f;
        [Min(0.1f)] public float reloadDurationMultiplier = 1f;
        [Min(0)] public int extraMagazineCapacity = 0;
        [Range(0f, 80f)] public float adsFovOverride = 0f;
        public bool usesMagnifiedScope = false;
        public bool suppressesMuzzleFlashAndAudio = false;
    }
}
