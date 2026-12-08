using NUnit.Framework;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Multiplayer;
using SixArena.Player;
using SixArena.Settings;
using UnityEngine;

namespace SixArena.Tests.EditMode
{
    public sealed class SixArenaCoreAndCombatTests
    {
        [Test]
        public void ParachuteVisual_DeploysReadyMadeCanopyAsset()
        {
            var player = new GameObject("TestParachutePlayer");
            ParachuteVisual parachute = player.AddComponent<ParachuteVisual>();

            parachute.SetDeployed(true);
            MeshRenderer canopy = player.GetComponentInChildren<MeshRenderer>(true);
            Assert.IsNotNull(canopy, "The imported canopy model should be loaded from Resources.");
            Assert.IsTrue(canopy.gameObject.activeInHierarchy);
            Assert.IsTrue(canopy.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0);

            parachute.SetDeployed(false);
            Assert.IsFalse(canopy.gameObject.activeInHierarchy);
            Object.DestroyImmediate(player);
        }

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

        [Test]
        public void CharacterHealth_AutoRegenConfig_And_DamageDelayReset_Work()
        {
            var go = new GameObject("TestRegenHealth");
            CharacterHealth health = go.AddComponent<CharacterHealth>();
            health.Respawn();

            Assert.AreEqual(4.0f, health.AutoRegenDelaySeconds, 0.01f);
            Assert.GreaterOrEqual(health.AutoRegenRatePerSecond, 5.0f);
            Assert.LessOrEqual(health.AutoRegenRatePerSecond, 7.0f);

            Assert.AreEqual(200f, health.MaximumHealth, 0.01f);
            Assert.IsTrue(health.ApplyDamage(30f, 1.0f, 10, new Vector3(10f, 0f, 5f), HitZone.Body));
            Assert.AreEqual(170f, health.CurrentHealth, 0.01f);
            Assert.AreEqual(0f, health.TimeSinceLastDamage, 0.001f);
            Assert.IsFalse(health.IsAutoHealing);
            Assert.IsTrue(health.HasLastDamageOrigin);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void CharacterMotor_CrouchAndProneAreDisabled()
        {
            var go = new GameObject("TestMotorStance");
            go.AddComponent<CharacterController>();
            CharacterMotor motor = go.AddComponent<CharacterMotor>();
            var settings = ScriptableObject.CreateInstance<CharacterMovementSettings>();
            typeof(CharacterMotor)
                .GetField("settings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.SetValue(motor, settings);

            var cmd = new CharacterCommand
            {
                CrouchPressed = true,
                CrouchHeld = true,
                PronePressed = true
            };
            motor.Simulate(cmd, 0f, 0.02f);

            Assert.IsFalse(motor.IsCrouched);
            Assert.IsFalse(motor.IsProne);
            Assert.AreEqual(CharacterStance.Standing, motor.Stance);

            Object.DestroyImmediate(settings);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void NetworkSessionManager_TryParseAddressAndPort_ParsesLanInputs()
        {
            Assert.IsTrue(NetworkSessionManager.TryParseAddressAndPort("192.168.1.42", 7777, out string ip1, out ushort port1));
            Assert.AreEqual("192.168.1.42", ip1);
            Assert.AreEqual(7777, port1);

            Assert.IsTrue(NetworkSessionManager.TryParseAddressAndPort("ws://192.168.1.50:8888/6arena", 7777, out string ip2, out ushort port2));
            Assert.AreEqual("192.168.1.50", ip2);
            Assert.AreEqual(8888, port2);

            Assert.IsTrue(NetworkSessionManager.TryParseAddressAndPort("localhost", 7777, out string ip3, out ushort port3));
            Assert.AreEqual("127.0.0.1", ip3);
            Assert.AreEqual(7777, port3);

            Assert.AreEqual(60, GameConstants.ServerSimulationTickRate);
            Assert.AreEqual(60, GameConstants.ServerSnapshotSendRate);
            Assert.AreEqual("/6arena", GameConstants.WebSocketPath);
        }

        [Test]
        public void LobbyPlayerState_NameAndLoadoutRoundTrip_Works()
        {
            var state = new LobbyPlayerState
            {
                ClientId = 3,
                CharacterIndex = 4,
                PrimaryWeaponId = (byte)WeaponId.SniperRifle,
                SecondaryWeaponId = (byte)WeaponId.Shotgun,
                IsReady = true
            };
            state.PlayerName = "LanFighter_03";

            Assert.AreEqual("LanFighter_03", state.PlayerName);
            Assert.AreEqual(4, state.CharacterIndex);
            Assert.IsTrue(state.IsReady);

            var settings = new PlayerUserSettings { lastServerIp = "  192.168.0.105  ", lastServerPort = 99999 };
            settings.Validate();
            Assert.AreEqual("192.168.0.105", settings.lastServerIp);
            Assert.AreEqual(GameConstants.DefaultGamePort, settings.lastServerPort);
            Assert.IsTrue(settings.useWebSockets);
        }

        [Test]
        public void Tdm3v3ConstantsAndTeamIdRoundTrip_AreValid()
        {
            Assert.AreEqual(180f, GameConstants.TdmMatchDurationSeconds, 0.01f);
            Assert.AreEqual(3.0f, GameConstants.TdmRespawnDelaySeconds, 0.01f);
            Assert.AreEqual((byte)0, (byte)MatchMode.BattleRoyale);
            Assert.AreEqual((byte)1, (byte)MatchMode.TeamDeathmatch);

            var p = new LobbyPlayerState
            {
                ClientId = 5,
                TeamId = 1,
                IsReady = true
            };
            Assert.AreEqual(1, p.TeamId);
        }

        [Test]
        public void ThirdPersonCameraController_FpsAndScope_HideNestedLocalBodyAndShowFpsRig()
        {
            var root = new GameObject("TestCharacterRoot");
            var bodyObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyObj.name = "CharacterBody";
            bodyObj.transform.SetParent(root.transform, false);
            var hatObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hatObj.name = "PirateHatAccessory";
            hatObj.transform.SetParent(bodyObj.transform, false);

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            var camObj = new GameObject("PlayerCamera");
            camObj.transform.SetParent(pivot.transform, false);
            Camera cam = camObj.AddComponent<Camera>();
            cam.cullingMask = -1; // Matches Unity prefab Everything mask (0xFFFFFFFF)

            ThirdPersonCameraController camCtrl = root.AddComponent<ThirdPersonCameraController>();
            camCtrl.Configure(root.transform, pivot.transform, cam, null);
            camCtrl.SetCursorOwnership(true);

            camCtrl.SetPerspective(CameraPerspectiveMode.ThirdPerson);
            camCtrl.SetScopeBlend(0f);
            Assert.IsFalse(camCtrl.ShouldHideLocalBody);
            Assert.IsFalse(camCtrl.ShouldUseFirstPersonViewmodel);

            camCtrl.SetScopeBlend(0.5f);
            Assert.IsTrue(camCtrl.ShouldHideLocalBody);
            Assert.IsTrue(camCtrl.ShouldUseFirstPersonViewmodel);

            camCtrl.SetScopeBlend(0f);
            camCtrl.SetPerspective(CameraPerspectiveMode.FirstPerson);
            Assert.IsTrue(camCtrl.ShouldHideLocalBody);
            Assert.IsTrue(camCtrl.ShouldUseFirstPersonViewmodel);
            Assert.IsNotNull(camCtrl.FirstPersonRig);
            Assert.IsTrue(camCtrl.FirstPersonRig.WeaponAnchor.gameObject.activeSelf);

            int localBodyLayer = LayerMask.NameToLayer(GameConstants.LayerLocalPlayerModel);
            if (localBodyLayer >= 0)
            {
                Assert.AreEqual(localBodyLayer, hatObj.layer);
                Assert.AreEqual(0, cam.cullingMask & (1 << localBodyLayer));
            }
            else
            {
                Assert.IsFalse(hatObj.GetComponent<Renderer>().enabled);
            }

            Object.DestroyImmediate(root);
        }

        [Test]
        public void WeaponController_And_FirstPersonRig_AlignScopeAndSuspendTpsHandIk()
        {
            WeaponStatsSO ak47 = ScriptableObject.CreateInstance<WeaponStatsSO>();
            ak47.weaponId = WeaponId.AssaultRifle;
            ak47.category = WeaponCategory.AssaultRifle;
            ak47.slot = WeaponSlot.Primary;
            ak47.usesMagnifiedScope = true;

            WeaponStatsSO awm = ScriptableObject.CreateInstance<WeaponStatsSO>();
            awm.weaponId = WeaponId.SniperRifle;
            awm.category = WeaponCategory.SniperRifle;
            awm.slot = WeaponSlot.Primary;
            awm.usesMagnifiedScope = true;

            var root = new GameObject("TestScopedOperator");
            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            var camObj = new GameObject("PlayerCamera");
            camObj.transform.SetParent(pivot.transform, false);
            Camera cam = camObj.AddComponent<Camera>();

            ThirdPersonCameraController camCtrl = root.AddComponent<ThirdPersonCameraController>();
            camCtrl.Configure(root.transform, pivot.transform, cam, null);
            camCtrl.SetCursorOwnership(true);
            Transform anchor = camCtrl.EnsureFirstPersonRig();

            WeaponController wc = root.AddComponent<WeaponController>();
            typeof(WeaponController)
                .GetField("cameraController", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.SetValue(wc, camCtrl);
            wc.SetFpsWeaponAnchor(anchor);

            camCtrl.SetPerspective(CameraPerspectiveMode.FirstPerson);
            var cmd = new CharacterCommand { AimHeld = true };

            // 1. AKM stays visible with open optic when scoped
            wc.EquipWeapon(ak47, switchToSlot: true);
            Assert.IsNull(wc.LeftHandIkTarget);
            Assert.IsNull(wc.RightHandIkTarget);
            camCtrl.FirstPersonRig.UpdateRig(cmd, null, false, 0.02f, false, 1.0f, 0f, ak47.weaponId, ak47.category, wc.ActiveVisualRig?.RightHandGripTarget, wc.ActiveVisualRig?.LeftHandGripTarget);
            foreach (Renderer r in anchor.GetComponentsInChildren<Renderer>(true))
                Assert.IsTrue(r.enabled, $"AKM viewmodel renderer '{r.name}' must remain visible when scoped.");

            // 2. AWM stays visible during scope-in alignment, then clears at 8x eye-relief (>= 0.72)
            wc.EquipWeapon(awm, switchToSlot: true);
            camCtrl.FirstPersonRig.UpdateRig(cmd, null, false, 0.02f, false, 0.4f, 0f, awm.weaponId, awm.category, wc.ActiveVisualRig?.RightHandGripTarget, wc.ActiveVisualRig?.LeftHandGripTarget);
            foreach (Renderer r in anchor.GetComponentsInChildren<Renderer>(true))
                Assert.IsTrue(r.enabled, $"AWM viewmodel renderer '{r.name}' must remain visible while raising to eye.");

            camCtrl.FirstPersonRig.UpdateRig(cmd, null, false, 0.02f, false, 1.0f, 0f, awm.weaponId, awm.category, wc.ActiveVisualRig?.RightHandGripTarget, wc.ActiveVisualRig?.LeftHandGripTarget);
            foreach (Renderer r in anchor.GetComponentsInChildren<Renderer>(true))
                Assert.IsFalse(r.enabled, $"AWM physical viewmodel '{r.name}' must hide cleanly inside full 8x scope.");

            Object.DestroyImmediate(ak47);
            Object.DestroyImmediate(awm);
            Object.DestroyImmediate(root);
        }

        [Test]
        public void ZoneManager_DisableZoneServer_ClearsActiveZoneAndStopsDamage()
        {
            var go = new GameObject("TestZoneManager");
            ZoneManager zm = go.AddComponent<ZoneManager>();

            zm.InitializeOfflineZone();
            Assert.IsTrue(zm.IsZoneActive);
            Assert.IsFalse(zm.IsPositionInSafeZone(new Vector3(999f, 0f, 999f)));

            zm.DisableZoneServer();
            Assert.IsFalse(zm.IsZoneActive);
            Assert.IsFalse(zm.IsShrinking);
            Assert.IsTrue(zm.IsPositionInSafeZone(new Vector3(999f, 0f, 999f)));

            Object.DestroyImmediate(go);
        }

        [Test]
        public void CharacterHealth_TdmRespawn_RestoresFullHealthAndClearsDeath()
        {
            var go = new GameObject("TestTdmHealth");
            CharacterHealth health = go.AddComponent<CharacterHealth>();
            health.SetKnockdownEnabled(false);
            health.Respawn();

            Assert.IsTrue(health.ApplyDamage(500f, 1f, 3));
            Assert.IsTrue(health.IsDead);
            Assert.IsFalse(health.IsKnockedDown);

            health.Respawn();
            health.ApplyArmor(75f);
            Assert.IsFalse(health.IsDead);
            Assert.IsFalse(health.IsKnockedDown);
            Assert.AreEqual(health.MaximumHealth, health.CurrentHealth, 0.01f);
            Assert.AreEqual(75f, health.CurrentArmor, 0.01f);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void WeaponController_HostSlotSwitchAndHolster_NeverRecurses()
        {
            var go = new GameObject("TestHostSlotSwitch");
            WeaponController wc = go.AddComponent<WeaponController>();
            WeaponStatsSO ak = ScriptableObject.CreateInstance<WeaponStatsSO>();
            ak.weaponId = WeaponId.AssaultRifle;
            ak.slot = WeaponSlot.Primary;
            ak.category = WeaponCategory.AssaultRifle;
            ak.magazineCapacity = 30;
            wc.EquipWeapon(ak, switchToSlot: true);

            int rpcCount = 0;
            wc.ExternalNetworkSlotSwitchHandler = slot =>
            {
                rpcCount++;
                Assert.LessOrEqual(rpcCount, 4, "Slot switch handler must never recurse.");
                wc.SelectSlot(slot, notifyNetwork: false);
            };

            wc.ToggleHolster();
            Assert.AreEqual(WeaponSlot.Unarmed, wc.ActiveSlot);
            wc.ToggleHolster();
            Assert.AreEqual(WeaponSlot.Primary, wc.ActiveSlot);
            Assert.AreEqual(2, rpcCount);

            Object.DestroyImmediate(ak);
            Object.DestroyImmediate(go);
        }
    }
}
