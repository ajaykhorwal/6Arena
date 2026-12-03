using System;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Settings;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterOwnership))]
    [RequireComponent(typeof(CharacterInputSource))]
    [RequireComponent(typeof(CharacterMotor))]
    [RequireComponent(typeof(ThirdPersonCameraController))]
    [RequireComponent(typeof(CharacterAnimationDriver))]
    [RequireComponent(typeof(CharacterHealth))]
    public sealed class LocalCharacterDriver : MonoBehaviour
    {
        [SerializeField] private CharacterOwnership ownership;
        [SerializeField] private CharacterInputSource inputSource;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private CharacterAnimationDriver animationDriver;
        [SerializeField] private CharacterHealth health;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private FirstPersonViewRig firstPersonRig;
        [SerializeField] private PlayerInventoryController inventoryController;
        [SerializeField] private PlayerInteractionController interactionController;

        private bool cursorLocked;
        private bool scopeToggledOn;
        public event Action InventoryToggleRequested;
        public event Action PauseToggleRequested;

        private void Awake()
        {
            if (ownership == null)
                ownership = GetComponent<CharacterOwnership>();
            if (inputSource == null)
                inputSource = GetComponent<CharacterInputSource>();
            if (motor == null)
                motor = GetComponent<CharacterMotor>();
            if (cameraController == null)
                cameraController = GetComponent<ThirdPersonCameraController>();
            if (animationDriver == null)
                animationDriver = GetComponent<CharacterAnimationDriver>();
            if (health == null)
                health = GetComponent<CharacterHealth>();
            if (weaponController == null)
                weaponController = GetComponent<WeaponController>();
            if (firstPersonRig == null)
                firstPersonRig = GetComponentInChildren<FirstPersonViewRig>(true);
            if (inventoryController == null)
                inventoryController = GetComponent<PlayerInventoryController>();
            if (interactionController == null)
                interactionController = GetComponent<PlayerInteractionController>();

            ApplyUserSettings();
        }

        public void ApplyUserSettings()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            if (cameraController != null)
            {
                cameraController.SetSensitivity(0.12f * s.mouseSensitivity, s.adsSensitivityMultiplier, s.invertY);
                cameraController.SetPerspective(s.defaultFirstPerson ? CameraPerspectiveMode.FirstPerson : CameraPerspectiveMode.ThirdPerson);
            }
        }

        private void OnEnable()
        {
            if (ownership != null)
                ownership.LocalOwnershipChanged += OnLocalOwnershipChanged;
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Died += OnDied;
                health.Respawned += OnRespawned;
            }

            ConfigureLocalControl(ownership != null && ownership.IsLocallyOwned);
        }

        private void OnDisable()
        {
            if (ownership != null)
                ownership.LocalOwnershipChanged -= OnLocalOwnershipChanged;
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.Died -= OnDied;
                health.Respawned -= OnRespawned;
            }

            if (cursorLocked)
                SetCursorLocked(false);
        }

        private void Update()
        {
            if (ownership == null || !ownership.IsLocallyOwned || inputSource == null || !inputSource.IsReady
                || motor == null || cameraController == null || animationDriver == null)
                return;

            CharacterCommand command = inputSource.ConsumeCommand();
            if (command.PausePressed)
            {
                SetCursorLocked(!cursorLocked);
                PauseToggleRequested?.Invoke();
            }
            if (command.InventoryPressed)
            {
                SetCursorLocked(!cursorLocked);
                InventoryToggleRequested?.Invoke();
            }
            if (!cursorLocked && command.FirePressed)
                SetCursorLocked(true);

            if (!cursorLocked)
            {
                command.Move = Vector2.zero;
                command.Look = Vector2.zero;
                command.WalkHeld = false;
                command.SprintHeld = false;
                command.JumpPressed = false;
                command.CrouchHeld = false;
                command.CrouchPressed = false;
                command.SlidePressed = false;
                command.AimHeld = false;
                command.ScopeTogglePressed = false;
                scopeToggledOn = false;
            }

            if (command.SprintHeld || command.HolsterTogglePressed
                || command.PrimaryWeaponPressed || command.SecondaryWeaponPressed
                || command.MeleeWeaponPressed || command.GrenadeWeaponPressed
                || command.ReloadPressed)
            {
                scopeToggledOn = false;
            }
            else if (cursorLocked && command.ScopeTogglePressed && weaponController != null && weaponController.HasWeaponEquipped)
            {
                WeaponCategory activeCat = weaponController.ActiveStats != null ? weaponController.ActiveStats.category : WeaponCategory.AssaultRifle;
                if (activeCat != WeaponCategory.Melee && activeCat != WeaponCategory.Grenade)
                    scopeToggledOn = !scopeToggledOn;
            }

            if (weaponController != null && (weaponController.IsReloading || weaponController.IsSwitchingWeapon || weaponController.IsUnarmed))
                scopeToggledOn = false;

            if (cursorLocked && scopeToggledOn)
                command.AimHeld = true;

            if (command.CameraTogglePressed)
                cameraController.TogglePerspective();

            cameraController.ApplyLook(command.Look, command.AimHeld);
            if (cameraController.PlayerCamera != null)
            {
                Transform camT = cameraController.PlayerCamera.transform;
                animationDriver.SetAimDirection(camT.position + camT.forward * 25f);
            }
            motor.Simulate(command, cameraController.Yaw, Time.deltaTime);
            animationDriver.Synchronize(command, motor, Time.deltaTime);

            bool isDead = health != null && health.IsDead;
            bool isReloading = !isDead && weaponController != null && weaponController.IsReloading;
            bool isSwitching = !isDead && weaponController != null && weaponController.IsSwitchingWeapon;
            bool isUnarmed = weaponController == null || weaponController.IsUnarmed;
            if (weaponController != null && !isDead)
            {
                weaponController.Simulate(command);
                isReloading = weaponController.IsReloading;
                isSwitching = weaponController.IsSwitchingWeapon;
                isUnarmed = weaponController.IsUnarmed;

                animationDriver.SetWeaponState(
                    weaponController.GetAnimationWeaponType(),
                    weaponController.HasWeaponEquipped,
                    (isReloading || isSwitching) ? null : weaponController.LeftHandIkTarget,
                    isSwitching ? null : weaponController.RightHandIkTarget);
                cameraController.SetScopeBlend(weaponController.ScopeBlend);
                if (command.FirePressed && !isUnarmed && !isReloading && !isSwitching)
                {
                    animationDriver.TriggerFire();
                    if (firstPersonRig != null)
                        firstPersonRig.TriggerFireKick();
                    if (cameraController.IsFirstPerson)
                        cameraController.AddRecoil(0.9f, UnityEngine.Random.Range(-0.25f, 0.25f));
                }
                if (command.ReloadPressed && isReloading)
                    animationDriver.TriggerReload();
                if (command.HolsterTogglePressed || command.PrimaryWeaponPressed || command.SecondaryWeaponPressed || command.MeleeWeaponPressed || command.GrenadeWeaponPressed)
                {
                    animationDriver.TriggerWeaponSwitch();
                    if (firstPersonRig != null)
                        firstPersonRig.TriggerWeaponSwitch();
                }
            }
            if (firstPersonRig != null)
            {
                firstPersonRig.UpdateRig(
                    command,
                    motor,
                    isReloading,
                    Time.deltaTime,
                    isUnarmed,
                    weaponController != null ? weaponController.ScopeBlend : 0f,
                    weaponController != null ? weaponController.ReloadProgress : 0f);
            }
            if (command.MeleePressed)
                animationDriver.TriggerMelee();
            if (command.GrenadePressed)
                animationDriver.TriggerGrenade();
            if (command.HealPressed)
            {
                if (inventoryController != null)
                    inventoryController.RequestUseHealing();
                else
                    animationDriver.TriggerAction(CharacterAnimAction.Heal);
            }
            if (command.InteractPressed)
            {
                if (interactionController != null)
                    interactionController.TryInteract();
                else
                    animationDriver.TriggerAction(CharacterAnimAction.LootPickup);
            }
        }

        private void LateUpdate()
        {
            if (health != null && health.IsDead)
                return;
            if (ownership != null && ownership.IsLocallyOwned && cameraController != null && cameraController.enabled)
                cameraController.Follow();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (ownership != null && ownership.IsLocallyOwned)
                SetCursorLocked(hasFocus);
        }

        private void OnLocalOwnershipChanged(bool locallyOwned) => ConfigureLocalControl(locallyOwned);

        private void ConfigureLocalControl(bool locallyOwned)
        {
            if (inputSource != null)
                inputSource.enabled = locallyOwned;
            if (cameraController != null)
            {
                cameraController.enabled = locallyOwned;
                cameraController.SetCursorOwnership(locallyOwned);
            }

            if (locallyOwned && Application.isPlaying)
                SetCursorLocked(true);
            else if (!locallyOwned && cursorLocked)
                SetCursorLocked(false);
        }

        private void SetCursorLocked(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnDamaged(float amount)
        {
            if (animationDriver != null)
                animationDriver.PlayDamageReaction();
            if (cameraController != null)
                cameraController.TriggerDamageFlinch(amount);
            AudioClip hurtClip = SixArena.Combat.CombatEffectsService.GetPlayerHurtClip();
            if (hurtClip != null && SixArena.Audio.AudioManager.Instance != null)
                SixArena.Audio.AudioManager.Instance.PlayClipAtPosition(hurtClip, transform.position, 0.7f, 0f);
        }

        private void OnDied()
        {
            scopeToggledOn = false;
            if (motor != null)
                motor.SetDead(true);
            if (animationDriver != null)
                animationDriver.SetDead(true);
            if (cameraController != null)
            {
                cameraController.SetScopeBlend(0f);
                cameraController.SetPerspective(CameraPerspectiveMode.ThirdPerson);
            }
            if (weaponController != null)
                weaponController.SetDeadState(true);
            if (inputSource != null)
                inputSource.enabled = false;
        }

        private void OnRespawned()
        {
            if (motor != null)
                motor.SetDead(false);
            if (animationDriver != null)
                animationDriver.SetDead(false);
            if (weaponController != null)
                weaponController.SetDeadState(false);
            if (ownership != null && ownership.IsLocallyOwned && inputSource != null)
                inputSource.enabled = true;
            ApplyUserSettings();
        }
    }
}
