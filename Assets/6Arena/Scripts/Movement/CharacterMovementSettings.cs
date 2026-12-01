using UnityEngine;

namespace SixArena.Movement
{
    [CreateAssetMenu(menuName = "6Arena/Character/Movement Settings", fileName = "CharacterMovementSettings")]
    public sealed class CharacterMovementSettings : ScriptableObject
    {
        [Header("Speeds")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 2.2f;
        [SerializeField, Min(0.1f)] private float runSpeed = 4.2f;
        [SerializeField, Min(0.1f)] private float sprintSpeed = 6.2f;
        [SerializeField, Min(0.1f)] private float aimSpeed = 2.6f;
        [SerializeField, Min(0.1f)] private float crouchSpeed = 1.7f;
        [SerializeField, Min(0.1f)] private float slideSpeed = 7f;

        [Header("Acceleration")]
        [SerializeField, Min(0.1f)] private float groundAcceleration = 24f;
        [SerializeField, Min(0.1f)] private float groundDeceleration = 28f;
        [SerializeField, Min(0f)] private float airAcceleration = 6f;
        [SerializeField, Min(0f)] private float turnSpeedDegrees = 720f;

        [Header("Jump and Grounding")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 1.15f;
        [SerializeField] private float gravity = -24f;
        [SerializeField, Min(0f)] private float terminalVelocity = 45f;
        [SerializeField, Min(0f)] private float groundProbeDistance = 0.22f;

        [Header("Crouch and Slide")]
        [SerializeField, Min(0.5f)] private float standingHeight = 1.8f;
        [SerializeField, Min(0.5f)] private float crouchingHeight = 1.15f;
        [SerializeField, Min(0.1f)] private float stanceChangeSpeed = 7f;
        [SerializeField, Min(0.1f)] private float slideDuration = 0.85f;
        [SerializeField, Min(0f)] private float slideFriction = 4f;

        [Header("Ground and Collision")]
        [SerializeField] private LayerMask groundMask = ~0;

        [Header("Camera")]
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.12f;
        [SerializeField, Range(-80f, 0f)] private float cameraMinimumPitch = -35f;
        [SerializeField, Range(0f, 89f)] private float cameraMaximumPitch = 70f;
        [SerializeField, Min(0.1f)] private float cameraFollowDistance = 4.1f;
        [SerializeField, Min(0.1f)] private float cameraAimDistance = 2.45f;
        [SerializeField, Min(0f)] private float cameraFollowHeight = 1.55f;
        [SerializeField, Min(0f)] private float cameraAimHeight = 1.55f;
        [SerializeField, Min(0f)] private float cameraAimShoulderOffset = 0.42f;

        public float WalkSpeed => walkSpeed;
        public float RunSpeed => runSpeed;
        public float SprintSpeed => sprintSpeed;
        public float AimSpeed => aimSpeed;
        public float CrouchSpeed => crouchSpeed;
        public float SlideSpeed => slideSpeed;
        public float GroundAcceleration => groundAcceleration;
        public float GroundDeceleration => groundDeceleration;
        public float AirAcceleration => airAcceleration;
        public float TurnSpeedDegrees => turnSpeedDegrees;
        public float JumpHeight => jumpHeight;
        public float Gravity => gravity;
        public float TerminalVelocity => terminalVelocity;
        public float GroundProbeDistance => groundProbeDistance;
        public float StandingHeight => standingHeight;
        public float CrouchingHeight => crouchingHeight;
        public float StanceChangeSpeed => stanceChangeSpeed;
        public float SlideDuration => slideDuration;
        public float SlideFriction => slideFriction;
        public LayerMask GroundMask => groundMask;
        public float MouseSensitivity => mouseSensitivity;
        public float CameraMinimumPitch => cameraMinimumPitch;
        public float CameraMaximumPitch => cameraMaximumPitch;
        public float CameraFollowDistance => cameraFollowDistance;
        public float CameraAimDistance => cameraAimDistance;
        public float CameraFollowHeight => cameraFollowHeight;
        public float CameraAimHeight => cameraAimHeight;
        public float CameraAimShoulderOffset => cameraAimShoulderOffset;

        private void OnValidate()
        {
            standingHeight = Mathf.Max(0.5f, standingHeight);
            crouchingHeight = Mathf.Clamp(crouchingHeight, 0.5f, standingHeight - 0.05f);
            gravity = Mathf.Min(-0.1f, gravity);
            terminalVelocity = Mathf.Max(0f, terminalVelocity);
        }
    }
}
