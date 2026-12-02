using UnityEngine;
using UnityEngine.InputSystem;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterInputSource : MonoBehaviour
    {
        [SerializeField] private InputActionAsset controls;

        private InputActionAsset runtimeControls;
        private InputActionMap gameplay;
        private InputAction move;
        private InputAction look;
        private InputAction walk;
        private InputAction sprint;
        private InputAction jump;
        private InputAction crouch;
        private InputAction prone;
        private InputAction slide;
        private InputAction aim;
        private InputAction pause;
        private InputAction fire;
        private InputAction reload;
        private InputAction primaryWeapon;
        private InputAction secondaryWeapon;
        private InputAction meleeWeapon;
        private InputAction grenadeWeapon;
        private InputAction melee;
        private InputAction grenade;
        private InputAction interact;
        private InputAction heal;
        private InputAction cameraToggle;
        private InputAction inventory;
        private InputAction fireMode;
        private InputAction inspect;
        private InputAction holsterWeapon;
        private InputAction scopeToggle;

        private Vector2 moveValue;
        private Vector2 lookDelta;
        private bool walkHeld;
        private bool sprintHeld;
        private bool jumpPressed;
        private bool crouchHeld;
        private bool crouchPressed;
        private bool pronePressed;
        private bool slidePressed;
        private bool aimHeld;
        private bool pausePressed;
        private bool firePressed;
        private bool fireHeld;
        private bool reloadPressed;
        private bool primaryWeaponPressed;
        private bool secondaryWeaponPressed;
        private bool meleeWeaponPressed;
        private bool grenadeWeaponPressed;
        private bool meleePressed;
        private bool grenadePressed;
        private bool interactPressed;
        private bool interactHeld;
        private bool healPressed;
        private bool cameraTogglePressed;
        private bool inventoryPressed;
        private bool fireModePressed;
        private bool inspectPressed;
        private bool holsterTogglePressed;
        private bool scopeTogglePressed;

        public bool IsReady { get; private set; }

        private void OnEnable()
        {
            if (controls == null)
            {
                Debug.LogError("[6Arena] CharacterInputSource has no InputActionAsset assigned.", this);
                return;
            }

            runtimeControls = Instantiate(controls);
            gameplay = runtimeControls.FindActionMap("Gameplay", false);
            if (gameplay == null)
            {
                Debug.LogError("[6Arena] The assigned InputActionAsset has no Gameplay map.", this);
                ReleaseRuntimeControls();
                return;
            }

            move = gameplay.FindAction("Move", false);
            look = gameplay.FindAction("Look", false);
            walk = gameplay.FindAction("Walk", false);
            sprint = gameplay.FindAction("Sprint", false);
            jump = gameplay.FindAction("Jump", false);
            crouch = gameplay.FindAction("Crouch", false);
            prone = gameplay.FindAction("Prone", false);
            slide = gameplay.FindAction("Slide", false);
            aim = gameplay.FindAction("Aim", false);
            pause = gameplay.FindAction("Pause", false);
            fire = gameplay.FindAction("Fire", false);
            reload = gameplay.FindAction("Reload", false);
            primaryWeapon = gameplay.FindAction("PrimaryWeapon", false);
            secondaryWeapon = gameplay.FindAction("SecondaryWeapon", false);
            meleeWeapon = gameplay.FindAction("MeleeWeapon", false);
            grenadeWeapon = gameplay.FindAction("GrenadeWeapon", false);
            melee = gameplay.FindAction("Melee", false);
            grenade = gameplay.FindAction("Grenade", false);
            interact = gameplay.FindAction("Interact", false);
            heal = gameplay.FindAction("Heal", false);
            cameraToggle = gameplay.FindAction("CameraToggle", false);
            inventory = gameplay.FindAction("Inventory", false);
            fireMode = gameplay.FindAction("FireMode", false);
            inspect = gameplay.FindAction("Inspect", false);
            holsterWeapon = gameplay.FindAction("HolsterWeapon", false);
            scopeToggle = gameplay.FindAction("ScopeToggle", false);

            if (move == null || look == null || walk == null || sprint == null || jump == null
                || crouch == null || slide == null || aim == null || pause == null || fire == null || reload == null)
            {
                Debug.LogError("[6Arena] Gameplay input is missing one or more required character actions.", this);
                ReleaseRuntimeControls();
                return;
            }

            move.performed += OnMove;
            move.canceled += OnMove;
            look.performed += OnLook;
            walk.performed += OnWalk;
            walk.canceled += OnWalk;
            sprint.performed += OnSprint;
            sprint.canceled += OnSprint;
            jump.started += OnJump;
            crouch.started += OnCrouchStarted;
            crouch.performed += OnCrouch;
            crouch.canceled += OnCrouch;
            slide.started += OnSlide;
            aim.performed += OnAim;
            aim.canceled += OnAim;
            pause.started += OnPause;
            fire.started += OnFireStarted;
            fire.performed += OnFireHeld;
            fire.canceled += OnFireHeld;
            reload.started += OnReload;

            if (prone != null) prone.started += OnProne;
            if (primaryWeapon != null) primaryWeapon.started += OnPrimaryWeapon;
            if (secondaryWeapon != null) secondaryWeapon.started += OnSecondaryWeapon;
            if (meleeWeapon != null) meleeWeapon.started += OnMeleeWeapon;
            if (grenadeWeapon != null) grenadeWeapon.started += OnGrenadeWeapon;
            if (melee != null) melee.started += OnMelee;
            if (grenade != null) grenade.started += OnGrenade;
            if (interact != null)
            {
                interact.started += OnInteractStarted;
                interact.performed += OnInteractHeld;
                interact.canceled += OnInteractHeld;
            }
            if (heal != null) heal.started += OnHeal;
            if (cameraToggle != null) cameraToggle.started += OnCameraToggle;
            if (inventory != null) inventory.started += OnInventory;
            if (fireMode != null) fireMode.started += OnFireMode;
            if (inspect != null) inspect.started += OnInspect;
            if (holsterWeapon != null) holsterWeapon.started += OnHolsterWeapon;
            if (scopeToggle != null) scopeToggle.started += OnScopeToggle;

            gameplay.Enable();
            IsReady = true;
        }

        private void OnDisable()
        {
            IsReady = false;
            if (gameplay != null)
            {
                move.performed -= OnMove;
                move.canceled -= OnMove;
                look.performed -= OnLook;
                walk.performed -= OnWalk;
                walk.canceled -= OnWalk;
                sprint.performed -= OnSprint;
                sprint.canceled -= OnSprint;
                jump.started -= OnJump;
                crouch.started -= OnCrouchStarted;
                crouch.performed -= OnCrouch;
                crouch.canceled -= OnCrouch;
                slide.started -= OnSlide;
                aim.performed -= OnAim;
                aim.canceled -= OnAim;
                pause.started -= OnPause;
                fire.started -= OnFireStarted;
                fire.performed -= OnFireHeld;
                fire.canceled -= OnFireHeld;
                reload.started -= OnReload;

                if (prone != null) prone.started -= OnProne;
                if (primaryWeapon != null) primaryWeapon.started -= OnPrimaryWeapon;
                if (secondaryWeapon != null) secondaryWeapon.started -= OnSecondaryWeapon;
                if (meleeWeapon != null) meleeWeapon.started -= OnMeleeWeapon;
                if (grenadeWeapon != null) grenadeWeapon.started -= OnGrenadeWeapon;
                if (melee != null) melee.started -= OnMelee;
                if (grenade != null) grenade.started -= OnGrenade;
                if (interact != null)
                {
                    interact.started -= OnInteractStarted;
                    interact.performed -= OnInteractHeld;
                    interact.canceled -= OnInteractHeld;
                }
                if (heal != null) heal.started -= OnHeal;
                if (cameraToggle != null) cameraToggle.started -= OnCameraToggle;
                if (inventory != null) inventory.started -= OnInventory;
                if (fireMode != null) fireMode.started -= OnFireMode;
                if (inspect != null) inspect.started -= OnInspect;
                if (holsterWeapon != null) holsterWeapon.started -= OnHolsterWeapon;
                if (scopeToggle != null) scopeToggle.started -= OnScopeToggle;

                gameplay.Disable();
            }

            ReleaseRuntimeControls();
            ResetCachedInputs();
        }

        public CharacterCommand ConsumeCommand()
        {
            var command = new CharacterCommand
            {
                Move = moveValue,
                Look = lookDelta,
                WalkHeld = walkHeld,
                SprintHeld = sprintHeld,
                JumpPressed = jumpPressed,
                CrouchHeld = crouchHeld,
                CrouchPressed = crouchPressed,
                PronePressed = pronePressed,
                SlidePressed = slidePressed,
                AimHeld = aimHeld,
                PausePressed = pausePressed,
                FirePressed = firePressed,
                FireHeld = fireHeld,
                ReloadPressed = reloadPressed,
                PrimaryWeaponPressed = primaryWeaponPressed,
                SecondaryWeaponPressed = secondaryWeaponPressed,
                MeleeWeaponPressed = meleeWeaponPressed,
                GrenadeWeaponPressed = grenadeWeaponPressed,
                MeleePressed = meleePressed,
                GrenadePressed = grenadePressed,
                InteractPressed = interactPressed,
                InteractHeld = interactHeld,
                HealPressed = healPressed,
                CameraTogglePressed = cameraTogglePressed,
                InventoryPressed = inventoryPressed,
                FireModePressed = fireModePressed,
                InspectPressed = inspectPressed,
                HolsterTogglePressed = holsterTogglePressed,
                ScopeTogglePressed = scopeTogglePressed
            };

            lookDelta = Vector2.zero;
            jumpPressed = false;
            crouchPressed = false;
            pronePressed = false;
            slidePressed = false;
            pausePressed = false;
            firePressed = false;
            reloadPressed = false;
            primaryWeaponPressed = false;
            secondaryWeaponPressed = false;
            meleeWeaponPressed = false;
            grenadeWeaponPressed = false;
            meleePressed = false;
            grenadePressed = false;
            interactPressed = false;
            healPressed = false;
            cameraTogglePressed = false;
            inventoryPressed = false;
            fireModePressed = false;
            inspectPressed = false;
            holsterTogglePressed = false;
            scopeTogglePressed = false;
            return command;
        }

        private void OnMove(InputAction.CallbackContext context) => moveValue = context.ReadValue<Vector2>();
        private void OnLook(InputAction.CallbackContext context) => lookDelta += context.ReadValue<Vector2>();
        private void OnWalk(InputAction.CallbackContext context) => walkHeld = context.ReadValueAsButton();
        private void OnSprint(InputAction.CallbackContext context) => sprintHeld = context.ReadValueAsButton();
        private void OnJump(InputAction.CallbackContext context) => jumpPressed = true;
        private void OnCrouchStarted(InputAction.CallbackContext context) => crouchPressed = true;
        private void OnCrouch(InputAction.CallbackContext context) => crouchHeld = context.ReadValueAsButton();
        private void OnProne(InputAction.CallbackContext context) => pronePressed = true;
        private void OnSlide(InputAction.CallbackContext context) => slidePressed = true;
        private void OnAim(InputAction.CallbackContext context) => aimHeld = context.ReadValueAsButton();
        private void OnPause(InputAction.CallbackContext context) => pausePressed = true;
        private void OnFireStarted(InputAction.CallbackContext context) => firePressed = true;
        private void OnFireHeld(InputAction.CallbackContext context) => fireHeld = context.ReadValueAsButton();
        private void OnReload(InputAction.CallbackContext context) => reloadPressed = true;
        private void OnPrimaryWeapon(InputAction.CallbackContext context) => primaryWeaponPressed = true;
        private void OnSecondaryWeapon(InputAction.CallbackContext context) => secondaryWeaponPressed = true;
        private void OnMeleeWeapon(InputAction.CallbackContext context) => meleeWeaponPressed = true;
        private void OnGrenadeWeapon(InputAction.CallbackContext context) => grenadeWeaponPressed = true;
        private void OnMelee(InputAction.CallbackContext context) => meleePressed = true;
        private void OnGrenade(InputAction.CallbackContext context) => grenadePressed = true;
        private void OnInteractStarted(InputAction.CallbackContext context) => interactPressed = true;
        private void OnInteractHeld(InputAction.CallbackContext context) => interactHeld = context.ReadValueAsButton();
        private void OnHeal(InputAction.CallbackContext context) => healPressed = true;
        private void OnCameraToggle(InputAction.CallbackContext context) => cameraTogglePressed = true;
        private void OnInventory(InputAction.CallbackContext context) => inventoryPressed = true;
        private void OnFireMode(InputAction.CallbackContext context) => fireModePressed = true;
        private void OnInspect(InputAction.CallbackContext context) => inspectPressed = true;
        private void OnHolsterWeapon(InputAction.CallbackContext context) => holsterTogglePressed = true;
        private void OnScopeToggle(InputAction.CallbackContext context) => scopeTogglePressed = true;

        private void ResetCachedInputs()
        {
            moveValue = Vector2.zero;
            lookDelta = Vector2.zero;
            walkHeld = false;
            sprintHeld = false;
            jumpPressed = false;
            crouchHeld = false;
            crouchPressed = false;
            pronePressed = false;
            slidePressed = false;
            aimHeld = false;
            pausePressed = false;
            firePressed = false;
            fireHeld = false;
            reloadPressed = false;
            primaryWeaponPressed = false;
            secondaryWeaponPressed = false;
            meleeWeaponPressed = false;
            grenadeWeaponPressed = false;
            meleePressed = false;
            grenadePressed = false;
            interactPressed = false;
            interactHeld = false;
            healPressed = false;
            cameraTogglePressed = false;
            inventoryPressed = false;
            fireModePressed = false;
            inspectPressed = false;
            holsterTogglePressed = false;
            scopeTogglePressed = false;
        }

        private void ReleaseRuntimeControls()
        {
            if (runtimeControls == null)
                return;

            if (Application.isPlaying)
                Destroy(runtimeControls);
            else
                DestroyImmediate(runtimeControls);

            runtimeControls = null;
            gameplay = null;
            move = null;
            look = null;
            walk = null;
            sprint = null;
            jump = null;
            crouch = null;
            prone = null;
            slide = null;
            aim = null;
            pause = null;
            fire = null;
            reload = null;
            primaryWeapon = null;
            secondaryWeapon = null;
            meleeWeapon = null;
            grenadeWeapon = null;
            melee = null;
            grenade = null;
            interact = null;
            heal = null;
            cameraToggle = null;
            inventory = null;
            fireMode = null;
            inspect = null;
            holsterWeapon = null;
            scopeToggle = null;
        }
    }
}
