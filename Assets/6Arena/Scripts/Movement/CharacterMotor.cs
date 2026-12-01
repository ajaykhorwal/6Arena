using SixArena.Player;
using UnityEngine;

namespace SixArena.Movement
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class CharacterMotor : MonoBehaviour
    {
        private const int GroundHitCapacity = 8;
        private const int ObstacleHitCapacity = 16;

        [SerializeField] private CharacterMovementSettings settings;
        [SerializeField] private CharacterController characterController;

        private readonly RaycastHit[] groundHits = new RaycastHit[GroundHitCapacity];
        private readonly Collider[] obstacleHits = new Collider[ObstacleHitCapacity];
        private Vector3 horizontalVelocity;
        private Vector3 slideDirection;
        private float verticalVelocity;
        private float slideTimeRemaining;
        private float currentHeight;
        private bool grounded;
        private bool crouched;
        private bool dead;

        public bool IsGrounded => grounded;
        public bool IsCrouched => crouched;
        public bool IsSliding { get; private set; }
        public bool JumpStartedThisFrame { get; private set; }
        public bool LandedThisFrame { get; private set; }
        public float HorizontalSpeed => horizontalVelocity.magnitude;
        public float NormalizedSpeed => settings == null ? 0f : HorizontalSpeed / Mathf.Max(settings.SprintSpeed, 0.1f);
        public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public CharacterController Controller => characterController;

        private void Awake()
        {
            if (characterController == null)
                characterController = GetComponent<CharacterController>();

            if (settings == null)
                Debug.LogError("[6Arena] CharacterMotor requires CharacterMovementSettings.", this);

            if (characterController != null && settings != null)
            {
                characterController.height = settings.StandingHeight;
                characterController.center = Vector3.up * (settings.StandingHeight * 0.5f);
                currentHeight = settings.StandingHeight;
            }
        }

        public void Simulate(CharacterCommand command, float cameraYaw, float deltaTime)
        {
            JumpStartedThisFrame = false;
            LandedThisFrame = false;
            if (!enabled || characterController == null || settings == null || deltaTime <= 0f)
                return;

            bool wasGrounded = grounded;
            grounded = ProbeGround(out Vector3 groundNormal);
            if (grounded)
                GroundNormal = groundNormal;

            if (dead)
            {
                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, settings.GroundDeceleration * deltaTime);
                verticalVelocity = Mathf.Max(verticalVelocity + settings.Gravity * deltaTime, -settings.TerminalVelocity);
                if (grounded && verticalVelocity < 0f)
                    verticalVelocity = -2f;
                characterController.Move((horizontalVelocity + Vector3.up * verticalVelocity) * deltaTime);
                return;
            }

            Vector2 input = Vector2.ClampMagnitude(command.Move, 1f);
            Quaternion cameraRotation = Quaternion.Euler(0f, cameraYaw, 0f);
            Vector3 forward = cameraRotation * Vector3.forward;
            Vector3 right = cameraRotation * Vector3.right;
            Vector3 wishDirection = forward * input.y + right * input.x;
            if (wishDirection.sqrMagnitude > 1f)
                wishDirection.Normalize();

            if (command.SlidePressed && command.SprintHeld && input.y > 0.15f && grounded && !IsSliding)
            {
                slideTimeRemaining = settings.SlideDuration;
                slideDirection = wishDirection.sqrMagnitude > 0.01f ? wishDirection.normalized : forward;
                horizontalVelocity = slideDirection * Mathf.Max(horizontalVelocity.magnitude, settings.SlideSpeed);
            }

            if (slideTimeRemaining > 0f && grounded)
            {
                IsSliding = true;
                slideTimeRemaining = Mathf.Max(0f, slideTimeRemaining - deltaTime);
                float progress = 1f - slideTimeRemaining / settings.SlideDuration;
                float slideSpeed = Mathf.Lerp(settings.SlideSpeed, settings.CrouchSpeed, progress);
                horizontalVelocity = slideDirection * slideSpeed;
            }
            else
            {
                IsSliding = false;
                slideTimeRemaining = 0f;
                float targetSpeed = GetTargetSpeed(command);
                Vector3 targetVelocity = wishDirection * targetSpeed;
                float acceleration = grounded
                    ? (wishDirection.sqrMagnitude > 0.001f ? settings.GroundAcceleration : settings.GroundDeceleration)
                    : settings.AirAcceleration;

                if (grounded && wishDirection.sqrMagnitude > 0.001f)
                    targetVelocity = Vector3.ProjectOnPlane(targetVelocity, GroundNormal);

                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, acceleration * deltaTime);
            }

            bool wantsCrouch = command.CrouchHeld || IsSliding;
            float requestedHeight = wantsCrouch ? settings.CrouchingHeight : settings.StandingHeight;
            if (requestedHeight > currentHeight && !CanReachHeight(requestedHeight))
                requestedHeight = currentHeight;

            currentHeight = Mathf.MoveTowards(currentHeight, requestedHeight, settings.StanceChangeSpeed * deltaTime);
            characterController.height = currentHeight;
            characterController.center = Vector3.up * (currentHeight * 0.5f);
            crouched = currentHeight < settings.StandingHeight - 0.05f;

            if (command.JumpPressed && grounded && !IsSliding && !crouched)
            {
                verticalVelocity = Mathf.Sqrt(settings.JumpHeight * -2f * settings.Gravity);
                grounded = false;
                JumpStartedThisFrame = true;
            }
            else if (grounded && verticalVelocity < 0f)
            {
                verticalVelocity = -2f;
            }
            else
            {
                verticalVelocity = Mathf.Max(verticalVelocity + settings.Gravity * deltaTime, -settings.TerminalVelocity);
            }

            Vector3 facingDirection = Vector3.zero;
            if (command.AimHeld)
                facingDirection = forward;
            else if (wishDirection.sqrMagnitude > 0.01f)
                facingDirection = wishDirection;

            if (facingDirection.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(facingDirection, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    targetRotation,
                    settings.TurnSpeedDegrees * deltaTime);
            }

            Vector3 move = horizontalVelocity + Vector3.up * verticalVelocity;
            characterController.Move(move * deltaTime);

            bool groundedAfterMove = ProbeGround(out Vector3 normalAfterMove);
            grounded = characterController.isGrounded || groundedAfterMove;
            if (groundedAfterMove)
                GroundNormal = normalAfterMove;

            if (grounded && verticalVelocity < 0f)
                verticalVelocity = -2f;

            LandedThisFrame = !wasGrounded && grounded;
        }

        public void SetDead(bool value)
        {
            dead = value;
            if (dead)
            {
                IsSliding = false;
                slideTimeRemaining = 0f;
            }
        }

        public void ResetMotion(Vector3 position, Quaternion rotation)
        {
            if (characterController != null)
                characterController.enabled = false;

            transform.SetPositionAndRotation(position, rotation);
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            slideTimeRemaining = 0f;
            IsSliding = false;
            dead = false;
            grounded = false;

            if (characterController != null)
                characterController.enabled = true;
        }

        private float GetTargetSpeed(CharacterCommand command)
        {
            if (command.CrouchHeld)
                return settings.CrouchSpeed;
            if (command.AimHeld)
                return settings.AimSpeed;
            if (command.SprintHeld && command.Move.y > 0.15f)
                return settings.SprintSpeed;
            if (command.WalkHeld)
                return settings.WalkSpeed;
            return settings.RunSpeed;
        }

        private bool ProbeGround(out Vector3 normal)
        {
            normal = Vector3.up;
            if (characterController == null)
                return false;

            float radius = Mathf.Max(0.05f, characterController.radius * 0.82f);
            Vector3 origin = transform.position + Vector3.up * (characterController.radius + characterController.skinWidth + 0.08f);
            float distance = settings.GroundProbeDistance + characterController.stepOffset + 0.08f;
            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                radius,
                Vector3.down,
                groundHits,
                distance,
                settings.GroundMask,
                QueryTriggerInteraction.Ignore);

            float nearestDistance = float.MaxValue;
            bool found = false;
            bool sawOtherSurface = false;
            float minimumGroundNormal = Mathf.Cos(characterController.slopeLimit * Mathf.Deg2Rad);
            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = groundHits[i].transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform))
                    continue;

                sawOtherSurface = true;
                if (groundHits[i].normal.y < minimumGroundNormal || groundHits[i].distance >= nearestDistance)
                    continue;

                nearestDistance = groundHits[i].distance;
                normal = groundHits[i].normal;
                found = true;
            }

            return found || (characterController.isGrounded && !sawOtherSurface);
        }

        private bool CanReachHeight(float height)
        {
            float radius = Mathf.Max(0.05f, characterController.radius - characterController.skinWidth);
            Vector3 bottom = transform.position + Vector3.up * characterController.radius;
            Vector3 top = transform.position + Vector3.up * Mathf.Max(characterController.radius, height - characterController.radius);
            int hitCount = Physics.OverlapCapsuleNonAlloc(
                bottom,
                top,
                radius,
                obstacleHits,
                settings.GroundMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = obstacleHits[i];
                if (hit != null && hit != characterController && !hit.transform.IsChildOf(transform))
                {
                    if (hit is TerrainCollider)
                        continue;
                    return false;
                }
            }

            return true;
        }
    }
}
