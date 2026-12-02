using System;
using SixArena.Core;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Mutable runtime weapon instance stored in a player's weapon slot, combining base WeaponStatsSO
    /// values with installed attachment modifiers and live ammunition counts.
    /// </summary>
    [Serializable]
    public sealed class EquippedWeaponInstance
    {
        public WeaponStatsSO stats;
        public int magazineAmmo;
        public int reserveAmmo;
        public FireMode activeFireMode;
        public WeaponAttachmentSO optic;
        public WeaponAttachmentSO muzzle;
        public WeaponAttachmentSO magazine;
        public WeaponAttachmentSO grip;

        public bool IsValid => stats != null;

        public EquippedWeaponInstance(WeaponStatsSO weaponStats, int? overrideMag = null, int? overrideReserve = null)
        {
            stats = weaponStats;
            if (weaponStats != null)
            {
                activeFireMode = weaponStats.defaultFireMode;
                magazineAmmo = overrideMag ?? weaponStats.magazineCapacity;
                reserveAmmo = overrideReserve ?? weaponStats.startingReserveAmmo;
            }
        }

        public int EffectiveMagazineCapacity
        {
            get
            {
                if (stats == null) return 0;
                int bonus = magazine != null ? magazine.extraMagazineCapacity : 0;
                return Mathf.Max(1, stats.magazineCapacity + bonus);
            }
        }

        public float EffectiveReloadDuration
        {
            get
            {
                if (stats == null) return 1f;
                float mult = magazine != null ? magazine.reloadDurationMultiplier : 1f;
                return Mathf.Max(0.2f, stats.reloadDurationSeconds * mult);
            }
        }

        public float EffectiveRecoilScale
        {
            get
            {
                float scale = 1f;
                if (grip != null) scale *= grip.recoilMultiplier;
                if (muzzle != null) scale *= muzzle.recoilMultiplier;
                return scale;
            }
        }

        public float EffectiveSpreadScale
        {
            get
            {
                float scale = 1f;
                if (grip != null) scale *= grip.spreadMultiplier;
                if (muzzle != null) scale *= muzzle.spreadMultiplier;
                if (optic != null) scale *= optic.spreadMultiplier;
                return scale;
            }
        }

        public float EffectiveAdsFov
        {
            get
            {
                if (optic != null && optic.adsFovOverride > 1f)
                    return optic.adsFovOverride;
                return stats != null ? stats.adsFieldOfView : 48f;
            }
        }

        public bool UsesMagnifiedScope =>
            (optic != null && optic.usesMagnifiedScope) || (stats != null && stats.usesMagnifiedScope);

        public bool IsSuppressed => muzzle != null && muzzle.suppressesMuzzleFlashAndAudio;

        public WeaponAttachmentSO EquipAttachment(WeaponAttachmentSO attachment)
        {
            if (attachment == null)
                return null;

            WeaponAttachmentSO previous;
            switch (attachment.slot)
            {
                case AttachmentSlot.Optic:
                    previous = optic;
                    optic = attachment;
                    return previous;
                case AttachmentSlot.Muzzle:
                    previous = muzzle;
                    muzzle = attachment;
                    return previous;
                case AttachmentSlot.Magazine:
                    previous = magazine;
                    magazine = attachment;
                    return previous;
                case AttachmentSlot.Grip:
                    previous = grip;
                    grip = attachment;
                    return previous;
                default:
                    return null;
            }
        }

        public void CycleFireMode()
        {
            if (stats == null || !stats.supportsFireModeToggle)
                return;

            activeFireMode = activeFireMode switch
            {
                FireMode.FullAuto => FireMode.Burst,
                FireMode.Burst => FireMode.SemiAuto,
                FireMode.SemiAuto => FireMode.FullAuto,
                _ => stats.defaultFireMode
            };
        }
    }
}
