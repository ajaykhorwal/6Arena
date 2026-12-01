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
        private InputAction slide;
        private InputAction aim;
        private InputAction pause;
        private InputAction fire;
        private InputAction reload;

        private Vector2 moveValue;
        private Vector2 lookDelta;
        private bool walkHeld;
        private bool sprintHeld;
        private bool jumpPressed;
        private bool crouchHeld;
        private bool crouchPressed;
        private bool slidePressed;
        private bool aimHeld;
        private bool pausePressed;
        private bool firePressed;
        private bool reloadPressed;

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
            slide = gameplay.FindAction("Slide", false);
            aim = gameplay.FindAction("Aim", false);
            pause = gameplay.FindAction("Pause", false);
            fire = gameplay.FindAction("Fire", false);
            reload = gameplay.FindAction("Reload", false);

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
            fire.started += OnFire;
            reload.started += OnReload;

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
                fire.started -= OnFire;
                reload.started -= OnReload;
                gameplay.Disable();
            }

            ReleaseRuntimeControls();
            moveValue = Vector2.zero;
            lookDelta = Vector2.zero;
            walkHeld = false;
            sprintHeld = false;
            jumpPressed = false;
            crouchHeld = false;
            crouchPressed = false;
            slidePressed = false;
            aimHeld = false;
            pausePressed = false;
            firePressed = false;
            reloadPressed = false;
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
                SlidePressed = slidePressed,
                AimHeld = aimHeld,
                PausePressed = pausePressed,
                FirePressed = firePressed,
                ReloadPressed = reloadPressed,
            };

            lookDelta = Vector2.zero;
            jumpPressed = false;
            crouchPressed = false;
            slidePressed = false;
            pausePressed = false;
            firePressed = false;
            reloadPressed = false;
            return command;
        }

        private void OnMove(InputAction.CallbackContext context) => moveValue = context.ReadValue<Vector2>();
        private void OnLook(InputAction.CallbackContext context) => lookDelta += context.ReadValue<Vector2>();
        private void OnWalk(InputAction.CallbackContext context) => walkHeld = context.ReadValueAsButton();
        private void OnSprint(InputAction.CallbackContext context) => sprintHeld = context.ReadValueAsButton();
        private void OnJump(InputAction.CallbackContext context) => jumpPressed = true;
        private void OnCrouchStarted(InputAction.CallbackContext context) => crouchPressed = true;
        private void OnCrouch(InputAction.CallbackContext context) => crouchHeld = context.ReadValueAsButton();
        private void OnSlide(InputAction.CallbackContext context) => slidePressed = true;
        private void OnAim(InputAction.CallbackContext context) => aimHeld = context.ReadValueAsButton();
        private void OnPause(InputAction.CallbackContext context) => pausePressed = true;
        private void OnFire(InputAction.CallbackContext context) => firePressed = true;
        private void OnReload(InputAction.CallbackContext context) => reloadPressed = true;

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
            slide = null;
            aim = null;
            pause = null;
            fire = null;
        }
    }
}
