using NUnit.Framework;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Player;
using SixArena.Settings;
using UnityEngine;

namespace SixArena.Tests.EditMode
{
    public sealed class SixArenaCoreAndCombatTests
    {
        [Test]
        public void WeaponStats_EvaluateDamage_AppliesHeadshotLimbAndFalloff()
        {
            WeaponStatsSO stats = ScriptableObject.CreateInstance<WeaponStatsSO>();
            stats.baseDamage = 40f;
            stats.headshotMultiplier = 2.0f;
            stats.limbMultiplier = 0.75f;
            stats.effectiveRangeMeters = 50f;
            stats.maxRangeMeters = 100f;
            stats.minDamageFalloffFactor = 0.5f;

            Assert.AreEqual(40f, stats.EvaluateDamage(20f, HitZone.Body), 0.01f);
            Assert.AreEqual(80f, stats.EvaluateDamage(20f, HitZone.Head), 0.01f);
            Assert.AreEqual(30f, stats.EvaluateDamage(20f, HitZone.Limb), 0.01f);
            Assert.AreEqual(20f, stats.EvaluateDamage(100f, HitZone.Body), 0.01f);
            Assert.AreEqual(0f, stats.EvaluateDamage(101f, HitZone.Body), 0.01f);

            Object.DestroyImmediate(stats);
        }

        [Test]
        public void EquippedWeaponInstance_AppliesAttachmentModifiersAndFireModeCycle()
        {
            WeaponStatsSO stats = ScriptableObject.CreateInstance<WeaponStatsSO>();
            stats.defaultFireMode = FireMode.FullAuto;
            stats.supportsFireModeToggle = true;
            stats.magazineCapacity = 30;
            stats.reloadDurationSeconds = 2.0f;

            WeaponAttachmentSO extMag = ScriptableObject.CreateInstance<WeaponAttachmentSO>();
            extMag.slot = AttachmentSlot.Magazine;
            extMag.extraMagazineCapacity = 15;
            extMag.reloadDurationMultiplier = 0.8f;

            var inst = new EquippedWeaponInstance(stats);
            Assert.AreEqual(30, inst.EffectiveMagazineCapacity);

            inst.EquipAttachment(extMag);
            Assert.AreEqual(45, inst.EffectiveMagazineCapacity);
            Assert.AreEqual(1.6f, inst.EffectiveReloadDuration, 0.01f);

            inst.CycleFireMode();
            Assert.AreEqual(FireMode.Burst, inst.activeFireMode);
            inst.CycleFireMode();
            Assert.AreEqual(FireMode.SemiAuto, inst.activeFireMode);

            Object.DestroyImmediate(extMag);
            Object.DestroyImmediate(stats);
        }

        [Test]
        public void CharacterHealth_ArmorKnockdownReviveAndDeath_TransitionsProperly()
        {
            var go = new GameObject("TestPlayerHealth");
            CharacterHealth health = go.AddComponent<CharacterHealth>();
            health.SetKnockdownEnabled(true);
            health.Respawn();
            health.ApplyArmor(50f);

            Assert.IsTrue(health.ApplyDamage(40f, 0.5f, 2));
            Assert.Less(health.CurrentArmor, 50f);
            Assert.IsFalse(health.IsKnockedDown);

            Assert.IsTrue(health.ApplyDamage(200f, 1.0f, 2));
            Assert.IsTrue(health.IsKnockedDown);
            Assert.IsFalse(health.IsDead);

            Assert.IsTrue(health.Revive());
            Assert.IsFalse(health.IsKnockedDown);
            Assert.Greater(health.CurrentHealth, 0f);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void PlayerUserSettings_Validate_ClampsAndSanitizes()
        {
            var settings = new PlayerUserSettings
            {
                playerName = "   ",
                mouseSensitivity = 99f,
                masterVolume = 3f,
                resolutionWidth = 100
            };

            settings.Validate();
            Assert.AreEqual("Operator", settings.playerName);
            Assert.AreEqual(10f, settings.mouseSensitivity, 0.01f);
            Assert.AreEqual(1f, settings.masterVolume, 0.01f);
            Assert.AreEqual(640, settings.resolutionWidth);
        }

        [Test]
        public void PlayerInventory_AddSortAndWeightCap_Works()
        {
            var go = new GameObject("TestInv");
            go.AddComponent<CharacterHealth>();
            PlayerInventoryController inv = go.AddComponent<PlayerInventoryController>();

            LootItemSO medkit = ScriptableObject.CreateInstance<LootItemSO>();
            medkit.itemType = LootItemType.Medkit;
            medkit.rarity = LootRarity.Rare;
            medkit.weight = 10;

            LootItemSO bandage = ScriptableObject.CreateInstance<LootItemSO>();
            bandage.itemType = LootItemType.Bandage;
            bandage.rarity = LootRarity.Common;
            bandage.weight = 5;

            Assert.IsTrue(inv.TryAddItemServer(bandage, 2));
            Assert.IsTrue(inv.TryAddItemServer(medkit, 1));
            inv.SortInventory();
            Assert.AreEqual(LootRarity.Rare, inv.Items[0].item.rarity);

            Object.DestroyImmediate(medkit);
            Object.DestroyImmediate(bandage);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void PlayerUserSettings_TwoGunLoadout_ValidatesFourSelectableGuns()
        {
            var settings = new PlayerUserSettings
            {
                selectedPrimaryWeaponId = WeaponId.Pistol,
                selectedSecondaryWeaponId = WeaponId.SniperRifle
            };
            settings.Validate();
            Assert.AreEqual(WeaponId.AssaultRifle, settings.selectedPrimaryWeaponId);
            Assert.AreEqual(WeaponId.SMG, settings.selectedSecondaryWeaponId);

            settings.selectedPrimaryWeaponId = WeaponId.SniperRifle;
            settings.selectedSecondaryWeaponId = WeaponId.Shotgun;
            settings.Validate();
            Assert.AreEqual(WeaponId.SniperRifle, settings.selectedPrimaryWeaponId);
            Assert.AreEqual(WeaponId.Shotgun, settings.selectedSecondaryWeaponId);
        }

        [Test]
        public void WeaponController_UnarmedHolsterToggle_SwitchesBetweenArmedAndUnarmed()
        {
            WeaponStatsSO ak47 = ScriptableObject.CreateInstance<WeaponStatsSO>();
            ak47.weaponId = WeaponId.AssaultRifle;
            ak47.category = WeaponCategory.AssaultRifle;
            ak47.slot = WeaponSlot.Primary;

            WeaponStatsSO ump = ScriptableObject.CreateInstance<WeaponStatsSO>();
            ump.weaponId = WeaponId.SMG;
            ump.category = WeaponCategory.SMG;
            ump.slot = WeaponSlot.Secondary;

            var go = new GameObject("TestWeaponController");
            WeaponController wc = go.AddComponent<WeaponController>();
            wc.EquipWeapon(ak47, switchToSlot: true);
            wc.EquipWeapon(ump, switchToSlot: false);
            Assert.AreEqual(WeaponSlot.Primary, wc.ActiveSlot);
            Assert.IsFalse(wc.IsUnarmed);

            wc.ToggleHolster();
            Assert.AreEqual(WeaponSlot.Unarmed, wc.ActiveSlot);
            Assert.IsTrue(wc.IsUnarmed);
            Assert.IsFalse(wc.HasWeaponEquipped);

            wc.ToggleHolster();
            Assert.AreEqual(WeaponSlot.Primary, wc.ActiveSlot);
            Assert.IsTrue(wc.HasWeaponEquipped);

            Assert.AreEqual(6, GameConstants.RequiredReadyPlayers);

            Object.DestroyImmediate(ak47);
            Object.DestroyImmediate(ump);
            Object.DestroyImmediate(go);
        }
    }
}
