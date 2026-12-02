using UnityEngine;

namespace SixArena.Core
{
    /// <summary>
    /// Data-driven configuration for each 6Arena weapon, shared across server validation and client presentation.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponStats", menuName = "6Arena/Weapon Stats")]
    public class WeaponStatsSO : ScriptableObject
    {
        [Header("Identity")]
        public WeaponId weaponId = WeaponId.AssaultRifle;
        public WeaponCategory category = WeaponCategory.AssaultRifle;
        public WeaponSlot slot = WeaponSlot.Primary;
        public string displayName = "VX-17 Tactical Carbine";
        public string categoryLabel = "Assault Rifle";
        [TextArea(2, 4)]
        public string description = "Balanced mid-to-long range tactical rifle.";

        [Header("Firing & Ballistics")]
        public FireMode defaultFireMode = FireMode.FullAuto;
        public bool supportsFireModeToggle = true;
        public int burstCount = 3;
        public float roundsPerMinute = 680f;
        public int pelletsPerShot = 1;
        public float projectileSpeedMetersPerSec = 0f;
        public float baseDamage = 28f;
        public float headshotMultiplier = 2.0f;
        public float limbMultiplier = 0.78f;
        public float effectiveRangeMeters = 65f;
        public float maxRangeMeters = 180f;
        public float minDamageFalloffFactor = 0.45f;
        public float armorPenetrationRatio = 0.65f;
        public float materialPenetrationPower = 1.0f;

        [Header("Accuracy & Handling")]
        [Range(0f, 100f)]
        public float uiAccuracyRating = 78f;
        public float hipFireSpreadDegrees = 2.2f;
        public float adsSpreadDegrees = 0.25f;
        public float movementSpreadPenalty = 1.6f;
        public float verticalRecoilPerShot = 1.35f;
        public float horizontalRecoilJitter = 0.55f;
        public float recoilRecoverySpeed = 9.0f;

        [Header("Ammunition & Reload")]
        public int magazineCapacity = 30;
        public int startingReserveAmmo = 150;
        public float reloadDurationSeconds = 2.15f;
        public float equipDurationSeconds = 0.45f;

        [Header("ADS & Optics")]
        public float adsFieldOfView = 48f;
        public float adsTransitionSpeed = 12f;
        public bool usesMagnifiedScope = false;
        public float adsMovementSpeedMultiplier = 0.72f;

        [Header("Melee & Grenades")]
        public float meleeRangeMeters = 2.2f;
        public float meleeArcDegrees = 65f;
        public float throwForce = 18f;
        public float fuseSeconds = 3.2f;
        public float explosionRadiusMeters = 7.5f;

        [Header("Presentation Prefabs & Audio")]
        public GameObject viewModelPrefab;
        public GameObject worldModelPrefab;
        public AudioClip fireClip;
        public AudioClip fireDistantClip;
        public AudioClip reloadClip;
        public AudioClip dryFireClip;
        public AudioClip equipClip;

        /// <summary>
        /// Minimum time in seconds between shots enforced by the authoritative server.
        /// </summary>
        public float SecondsBetweenShots => 60f / Mathf.Max(1f, roundsPerMinute);

        private void OnValidate()
        {
            roundsPerMinute = Mathf.Max(1f, roundsPerMinute);
            pelletsPerShot = Mathf.Max(1, pelletsPerShot);
            baseDamage = Mathf.Max(0f, baseDamage);
            headshotMultiplier = Mathf.Max(1f, headshotMultiplier);
            limbMultiplier = Mathf.Clamp(limbMultiplier, 0.1f, 1.5f);
            effectiveRangeMeters = Mathf.Max(1f, effectiveRangeMeters);
            maxRangeMeters = Mathf.Max(effectiveRangeMeters + 1f, maxRangeMeters);
            minDamageFalloffFactor = Mathf.Clamp01(minDamageFalloffFactor);
            armorPenetrationRatio = Mathf.Clamp01(armorPenetrationRatio);
            magazineCapacity = Mathf.Max(1, magazineCapacity);
            startingReserveAmmo = Mathf.Max(0, startingReserveAmmo);
            reloadDurationSeconds = Mathf.Max(0.2f, reloadDurationSeconds);
            equipDurationSeconds = Mathf.Max(0.1f, equipDurationSeconds);
            adsFieldOfView = Mathf.Clamp(adsFieldOfView, 10f, 85f);
            adsMovementSpeedMultiplier = Mathf.Clamp(adsMovementSpeedMultiplier, 0.2f, 1.0f);
        }

        /// <summary>
        /// Evaluates distance-attenuated damage before armor mitigation. Returns 0 beyond maxRangeMeters.
        /// </summary>
        public float EvaluateDamage(float distanceMeters, HitZone zone)
        {
            if (distanceMeters < 0f || distanceMeters > maxRangeMeters)
            {
                return 0f;
            }

            float zoneMult = zone switch
            {
                HitZone.Head => headshotMultiplier,
                HitZone.Limb => limbMultiplier,
                _ => 1.0f
            };

            float falloff = 1.0f;
            if (distanceMeters > effectiveRangeMeters && maxRangeMeters > effectiveRangeMeters)
            {
                float t = Mathf.InverseLerp(effectiveRangeMeters, maxRangeMeters, distanceMeters);
                falloff = Mathf.Lerp(1.0f, minDamageFalloffFactor, t);
            }

            return baseDamage * zoneMult * falloff;
        }
    }
}
