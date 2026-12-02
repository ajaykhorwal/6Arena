using SixArena.Movement;
using SixArena.Combat;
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

        private bool cursorLocked;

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
                SetCursorLocked(!cursorLocked);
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
            }

            cameraController.ApplyLook(command.Look, command.AimHeld);
            motor.Simulate(command, cameraController.Yaw, Time.deltaTime);
            animationDriver.Synchronize(command, motor, Time.deltaTime);
            if (weaponController != null)
                weaponController.Simulate(command);
        }

        private void LateUpdate()
        {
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
        }

        private void OnDied()
        {
            if (motor != null)
                motor.SetDead(true);
            if (animationDriver != null)
                animationDriver.SetDead(true);
            if (inputSource != null)
                inputSource.enabled = false;
        }

        private void OnRespawned()
        {
            if (motor != null)
                motor.SetDead(false);
            if (animationDriver != null)
                animationDriver.SetDead(false);
            if (ownership != null && ownership.IsLocallyOwned && inputSource != null)
                inputSource.enabled = true;
        }
    }
}
