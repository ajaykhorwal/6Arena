using SixArena.Core;
using UnityEditor;
using UnityEngine;

namespace SixArena.Editor
{
    /// <summary>
    /// Generates reusable WeaponStatsSO and WeaponAttachmentSO assets across all 7 weapon categories.
    /// </summary>
    public static class WeaponCatalogAssetGenerator
    {
        private const string WeaponsFolder = "Assets/6Arena/Settings/Weapons";
        private const string AttachmentsFolder = "Assets/6Arena/Settings/Weapons/Attachments";

        [MenuItem("6Arena/Combat/Create 7 Weapon & Attachment Assets")]
        public static void CreateAllWeaponAssets()
        {
            EnsureFolder("Assets/6Arena/Settings");
            EnsureFolder(WeaponsFolder);
            EnsureFolder(AttachmentsFolder);

            CreateWeapon("AssaultRifle_VX17.asset", w =>
            {
                w.weaponId = WeaponId.AssaultRifle;
                w.category = WeaponCategory.AssaultRifle;
                w.slot = WeaponSlot.Primary;
                w.displayName = "AKM";
                w.categoryLabel = "Assault Rifle (7.62mm)";
                w.defaultFireMode = FireMode.FullAuto;
                w.supportsFireModeToggle = true;
                w.roundsPerMinute = 600f;
                w.baseDamage = 36f;
                w.headshotMultiplier = 2.1f;
                w.effectiveRangeMeters = 80f;
                w.maxRangeMeters = 220f;
                w.hipFireSpreadDegrees = 1.9f;
                w.adsSpreadDegrees = 0.22f;
                w.verticalRecoilPerShot = 1.65f;
                w.horizontalRecoilJitter = 0.5f;
                w.magazineCapacity = 30;
                w.startingReserveAmmo = 150;
                w.reloadDurationSeconds = 2.1f;
                w.equipDurationSeconds = 0.42f;
                w.adsFieldOfView = 30f;
                w.usesMagnifiedScope = true;
            });

            CreateWeapon("SMG_Vector9.asset", w =>
            {
                w.weaponId = WeaponId.SMG;
                w.category = WeaponCategory.SMG;
                w.slot = WeaponSlot.Secondary;
                w.displayName = "UMP45";
                w.categoryLabel = "SMG (.45 ACP)";
                w.defaultFireMode = FireMode.FullAuto;
                w.supportsFireModeToggle = true;
                w.roundsPerMinute = 680f;
                w.baseDamage = 26f;
                w.headshotMultiplier = 1.85f;
                w.effectiveRangeMeters = 42f;
                w.maxRangeMeters = 120f;
                w.hipFireSpreadDegrees = 1.4f;
                w.adsSpreadDegrees = 0.35f;
                w.verticalRecoilPerShot = 0.95f;
                w.horizontalRecoilJitter = 0.35f;
                w.magazineCapacity = 25;
                w.startingReserveAmmo = 150;
                w.reloadDurationSeconds = 1.75f;
                w.equipDurationSeconds = 0.35f;
                w.adsFieldOfView = 36f;
                w.usesMagnifiedScope = true;
            });

            CreateWeapon("Shotgun_M870.asset", w =>
            {
                w.weaponId = WeaponId.Shotgun;
                w.category = WeaponCategory.Shotgun;
                w.slot = WeaponSlot.Secondary;
                w.displayName = "M1887 Katta";
                w.categoryLabel = "Double-Barrel Shotgun";
                w.defaultFireMode = FireMode.PumpAction;
                w.supportsFireModeToggle = false;
                w.roundsPerMinute = 110f;
                w.pelletsPerShot = 8;
                w.baseDamage = 22f;
                w.headshotMultiplier = 1.6f;
                w.effectiveRangeMeters = 16f;
                w.maxRangeMeters = 40f;
                w.hipFireSpreadDegrees = 4.6f;
                w.adsSpreadDegrees = 2.9f;
                w.verticalRecoilPerShot = 3.6f;
                w.magazineCapacity = 2;
                w.startingReserveAmmo = 28;
                w.reloadDurationSeconds = 1.85f;
                w.equipDurationSeconds = 0.38f;
                w.adsFieldOfView = 54f;
                w.usesMagnifiedScope = false;
            });

            CreateWeapon("Sniper_AX50.asset", w =>
            {
                w.weaponId = WeaponId.SniperRifle;
                w.category = WeaponCategory.SniperRifle;
                w.slot = WeaponSlot.Primary;
                w.displayName = "AWM";
                w.categoryLabel = "Bolt-Action Sniper (8x Scope)";
                w.defaultFireMode = FireMode.BoltAction;
                w.supportsFireModeToggle = false;
                w.roundsPerMinute = 38f;
                w.baseDamage = 105f;
                w.headshotMultiplier = 2.5f;
                w.effectiveRangeMeters = 200f;
                w.maxRangeMeters = 450f;
                w.hipFireSpreadDegrees = 5.5f;
                w.adsSpreadDegrees = 0.02f;
                w.verticalRecoilPerShot = 4.4f;
                w.magazineCapacity = 5;
                w.startingReserveAmmo = 25;
                w.reloadDurationSeconds = 2.85f;
                w.equipDurationSeconds = 0.5f;
                w.adsFieldOfView = 15f;
                w.usesMagnifiedScope = true;
            });

            CreateWeapon("Pistol_P226.asset", w =>
            {
                w.weaponId = WeaponId.Pistol;
                w.category = WeaponCategory.Pistol;
                w.slot = WeaponSlot.Secondary;
                w.displayName = "P226 Tactical";
                w.categoryLabel = "Pistol";
                w.defaultFireMode = FireMode.SemiAuto;
                w.supportsFireModeToggle = false;
                w.roundsPerMinute = 420f;
                w.baseDamage = 24f;
                w.headshotMultiplier = 2.0f;
                w.effectiveRangeMeters = 28f;
                w.maxRangeMeters = 80f;
                w.magazineCapacity = 15;
                w.startingReserveAmmo = 60;
                w.reloadDurationSeconds = 1.45f;
                w.adsFieldOfView = 55f;
            });

            CreateWeapon("Melee_CombatKnife.asset", w =>
            {
                w.weaponId = WeaponId.CombatKnife;
                w.category = WeaponCategory.Melee;
                w.slot = WeaponSlot.Melee;
                w.displayName = "Combat Knife";
                w.categoryLabel = "Melee";
                w.defaultFireMode = FireMode.SemiAuto;
                w.supportsFireModeToggle = false;
                w.roundsPerMinute = 110f;
                w.baseDamage = 105f;
                w.meleeRangeMeters = 2.2f;
                w.meleeArcDegrees = 65f;
                w.magazineCapacity = 1;
                w.startingReserveAmmo = 0;
            });

            CreateWeapon("Grenade_Frag.asset", w =>
            {
                w.weaponId = WeaponId.FragGrenade;
                w.category = WeaponCategory.Grenade;
                w.slot = WeaponSlot.Throwable;
                w.displayName = "M67 Frag Grenade";
                w.categoryLabel = "Grenade";
                w.defaultFireMode = FireMode.SemiAuto;
                w.supportsFireModeToggle = false;
                w.roundsPerMinute = 60f;
                w.baseDamage = 115f;
                w.throwForce = 18f;
                w.fuseSeconds = 3.2f;
                w.explosionRadiusMeters = 7.5f;
                w.magazineCapacity = 2;
                w.startingReserveAmmo = 0;
            });

            CreateAttachment("Optic_RedDot.asset", a =>
            {
                a.attachmentId = "optic_red_dot";
                a.displayName = "Red Dot Sight";
                a.slot = AttachmentSlot.Optic;
                a.rarity = LootRarity.Common;
                a.spreadMultiplier = 0.88f;
                a.adsFovOverride = 46f;
            });

            CreateAttachment("Optic_4xScope.asset", a =>
            {
                a.attachmentId = "optic_4x";
                a.displayName = "4x Tactical Scope";
                a.slot = AttachmentSlot.Optic;
                a.rarity = LootRarity.Rare;
                a.spreadMultiplier = 0.72f;
                a.adsFovOverride = 24f;
                a.usesMagnifiedScope = true;
            });

            CreateAttachment("Muzzle_Suppressor.asset", a =>
            {
                a.attachmentId = "muzzle_suppressor";
                a.displayName = "Tactical Suppressor";
                a.slot = AttachmentSlot.Muzzle;
                a.rarity = LootRarity.Epic;
                a.recoilMultiplier = 0.85f;
                a.spreadMultiplier = 0.9f;
                a.suppressesMuzzleFlashAndAudio = true;
            });

            CreateAttachment("Mag_Extended.asset", a =>
            {
                a.attachmentId = "mag_extended";
                a.displayName = "Extended Quick Mag";
                a.slot = AttachmentSlot.Magazine;
                a.rarity = LootRarity.Rare;
                a.extraMagazineCapacity = 15;
                a.reloadDurationMultiplier = 0.82f;
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[6Arena] Created 7 weapon categories and 4 attachments in {WeaponsFolder}.");
        }

        private static void CreateWeapon(string fileName, System.Action<WeaponStatsSO> configure)
        {
            string path = $"{WeaponsFolder}/{fileName}";
            WeaponStatsSO asset = AssetDatabase.LoadAssetAtPath<WeaponStatsSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<WeaponStatsSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            configure(asset);
            EditorUtility.SetDirty(asset);
        }

        private static void CreateAttachment(string fileName, System.Action<WeaponAttachmentSO> configure)
        {
            string path = $"{AttachmentsFolder}/{fileName}";
            WeaponAttachmentSO asset = AssetDatabase.LoadAssetAtPath<WeaponAttachmentSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<WeaponAttachmentSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            configure(asset);
            EditorUtility.SetDirty(asset);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            int sep = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, sep));
            AssetDatabase.CreateFolder(path.Substring(0, sep), path.Substring(sep + 1));
        }
    }
}
