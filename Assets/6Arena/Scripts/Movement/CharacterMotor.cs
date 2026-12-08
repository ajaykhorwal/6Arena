using SixArena.Player;
using UnityEngine;

namespace SixArena.Movement
{
    public enum CharacterStance : byte
    {
        Standing = 0,
        Crouching = 1,
        Prone = 2
    }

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
        private Vector3 traversalStart;
        private Vector3 traversalPeak;
        private Vector3 traversalEnd;
        private float verticalVelocity;
        private float slideTimeRemaining;
        private float traversalElapsed;
        private float traversalDuration;
        private float currentHeight;
        private float previousYaw;
        private float fireFacingHoldTimer;
        private float weaponSpeedMultiplier = 1f;
        private bool grounded;
        private bool crouched;
        private bool prone;
        private bool dead;
        private bool knockedDown;
        private bool traversalClimbing;
        private bool parachuting;

        public bool IsGrounded => grounded;
        public bool IsCrouched => crouched;
        public bool IsProne => prone;
        public bool IsSliding { get; private set; }
        public bool IsVaulting { get; private set; }
        public bool IsClimbing { get; private set; }
        public bool IsParachuting => parachuting;
        public bool JumpStartedThisFrame { get; private set; }
        public bool LandedThisFrame { get; private set; }
        public float HorizontalSpeed => horizontalVelocity.magnitude;
        public float NormalizedSpeed => settings == null ? 0f : HorizontalSpeed / Mathf.Max(settings.SprintSpeed, 0.1f);
        public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;
        public Vector2 LocalMoveInput { get; private set; }
        public float TurnRateDegrees { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public CharacterController Controller => characterController;

        public CharacterStance Stance => prone
            ? CharacterStance.Prone
            : (crouched ? CharacterStance.Crouching : CharacterStance.Standing);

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

            previousYaw = transform.eulerAngles.y;
        }

        public void Simulate(CharacterCommand command, float cameraYaw, float deltaTime)
        {
            JumpStartedThisFrame = false;
            LandedThisFrame = false;
            if (!enabled || characterController == null || settings == null || deltaTime <= 0f)
                return;

            float currentYaw = transform.eulerAngles.y;
            TurnRateDegrees = Mathf.DeltaAngle(previousYaw, currentYaw) / deltaTime;
            previousYaw = currentYaw;

            if (dead)
            {
                SimulateDead(deltaTime);
                return;
            }

            if (IsVaulting || IsClimbing)
            {
                SimulateTraversal(deltaTime);
                return;
            }

            bool wasGrounded = grounded;
            Vector3 groundNormal = Vector3.up;
            grounded = verticalVelocity <= 0.1f && ProbeGround(!wasGrounded, out groundNormal);
            if (grounded)
                GroundNormal = groundNormal;
            if (parachuting && grounded)
                SetParachuteMode(false);

            Vector2 input = Vector2.ClampMagnitude(command.Move, 1f);
            Quaternion cameraRotation = Quaternion.Euler(0f, cameraYaw, 0f);
            Vector3 forward = cameraRotation * Vector3.forward;
            Vector3 right = cameraRotation * Vector3.right;
            Vector3 wishDirection = forward * input.y + right * input.x;
            if (wishDirection.sqrMagnitude > 1f)
                wishDirection.Normalize();

            UpdateStanceRequests(command);

            if (command.SlidePressed && command.SprintHeld && !prone && input.y > 0.15f && grounded && !IsSliding)
            {
                slideTimeRemaining = settings.SlideDuration;
                slideDirection = wishDirection.sqrMagnitude > 0.01f ? wishDirection.normalized : forward;
                horizontalVelocity = slideDirection * Mathf.Max(horizontalVelocity.magnitude, settings.SlideSpeed);
            }

            if (slideTimeRemaining > 0f && grounded && !prone)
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
                float targetSpeed = knockedDown
                    ? 1.15f
                    : parachuting
                    ? (command.SprintHeld ? 11f : 7.5f)
                    : GetTargetSpeed(command);
                Vector3 targetVelocity = wishDirection * targetSpeed;
                float acceleration = parachuting
                    ? 10f
                    : grounded
                    ? (wishDirection.sqrMagnitude > 0.001f ? settings.GroundAcceleration : settings.GroundDeceleration)
                    : settings.AirAcceleration;

                if (grounded && wishDirection.sqrMagnitude > 0.001f)
                    targetVelocity = Vector3.ProjectOnPlane(targetVelocity, GroundNormal);

                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, acceleration * deltaTime);
            }

            ApplyCapsuleHeight(command, deltaTime);

            bool triggeredTraversal = false;
            if (!knockedDown && command.JumpPressed && grounded && !IsSliding && !prone && !crouched && input.y > 0.25f)
                triggeredTraversal = TryStartVaultOrClimb(forward);

            if (triggeredTraversal)
                return;

            if (!knockedDown && command.JumpPressed && grounded && !IsSliding && !crouched && !prone)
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
                float terminalVelocity = parachuting ? 8f : settings.TerminalVelocity;
                verticalVelocity = Mathf.Max(verticalVelocity + settings.Gravity * deltaTime, -terminalVelocity);
            }

            if (command.FirePressed || command.FireHeld)
                fireFacingHoldTimer = 0.35f;
            else
                fireFacingHoldTimer = Mathf.Max(0f, fireFacingHoldTimer - deltaTime);

            bool faceFiringDirection = command.AimHeld || command.FirePressed || command.FireHeld || fireFacingHoldTimer > 0f;

            Vector3 facingDirection = Vector3.zero;
            if (faceFiringDirection || prone)
                facingDirection = forward;
            else if (wishDirection.sqrMagnitude > 0.01f)
                facingDirection = wishDirection;

            if (facingDirection.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(facingDirection, Vector3.up);
                float turnSpeed = faceFiringDirection
                    ? Mathf.Max(settings.TurnSpeedDegrees * 2.5f, 1800f)
                    : settings.TurnSpeedDegrees;
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    targetRotation,
                    turnSpeed * deltaTime);
            }

            Vector3 move = horizontalVelocity + Vector3.up * verticalVelocity;
            characterController.Move(move * deltaTime);

            if (verticalVelocity > 0.1f)
            {
                grounded = false;
            }
            else
            {
                bool groundedAfterMove = ProbeGround(!wasGrounded, out Vector3 normalAfterMove);
                grounded = characterController.isGrounded || groundedAfterMove;
                if (groundedAfterMove)
                    GroundNormal = normalAfterMove;
            }

            if (grounded && verticalVelocity < 0f)
                verticalVelocity = -2f;

            if (parachuting && grounded)
                SetParachuteMode(false);

            LandedThisFrame = !wasGrounded && grounded;

            Vector3 localVel = transform.InverseTransformDirection(horizontalVelocity);
            float denom = Mathf.Max(settings.SprintSpeed, 0.1f);
            LocalMoveInput = new Vector2(
                Mathf.Clamp(localVel.x / denom, -1f, 1f),
                Mathf.Clamp(localVel.z / denom, -1f, 1f));
        }

        public void SetDead(bool value)
        {
            dead = value;
            if (dead)
            {
                IsSliding = false;
                IsVaulting = false;
                IsClimbing = false;
                slideTimeRemaining = 0f;
                LocalMoveInput = Vector2.zero;
            }
        }

        public void SetKnockedDown(bool value)
        {
            knockedDown = value;
            if (knockedDown)
            {
                IsSliding = false;
                slideTimeRemaining = 0f;
                crouched = false;
                prone = true;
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
            IsVaulting = false;
            IsClimbing = false;
            prone = false;
            crouched = false;
            dead = false;
            knockedDown = false;
            grounded = false;
            LocalMoveInput = Vector2.zero;
            previousYaw = rotation.eulerAngles.y;

            if (characterController != null)
            {
                if (settings != null)
                {
                    currentHeight = settings.StandingHeight;
                    characterController.height = currentHeight;
                    characterController.center = Vector3.up * (currentHeight * 0.5f);
                }
                characterController.enabled = true;
            }
        }

        private void SimulateDead(float deltaTime)
        {
            grounded = ProbeGround(true, out Vector3 groundNormal);
            if (grounded)
                GroundNormal = groundNormal;

            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, settings.GroundDeceleration * deltaTime);
            verticalVelocity = Mathf.Max(verticalVelocity + settings.Gravity * deltaTime, -settings.TerminalVelocity);
            if (grounded && verticalVelocity < 0f)
                verticalVelocity = -2f;
            characterController.Move((horizontalVelocity + Vector3.up * verticalVelocity) * deltaTime);
            LocalMoveInput = Vector2.zero;
        }

        private void UpdateStanceRequests(CharacterCommand command)
        {
            if (knockedDown)
            {
                prone = true;
                crouched = false;
                return;
            }
            // Crouch and Prone disabled: fighter stays upright in BGMI/Free Fire combat stance
            crouched = false;
            prone = false;
        }

        private void ApplyCapsuleHeight(CharacterCommand command, float deltaTime)
        {
            float requestedHeight = knockedDown ? settings.StandingHeight * 0.48f : settings.StandingHeight;
            currentHeight = Mathf.MoveTowards(currentHeight, requestedHeight, settings.StanceChangeSpeed * deltaTime);
            characterController.height = currentHeight;
            characterController.center = Vector3.up * (currentHeight * 0.5f);
            crouched = false;
            prone = knockedDown;
            crouched = false;
        }

        private bool TryStartVaultOrClimb(Vector3 forward)
        {
            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z).normalized;
            if (flatForward.sqrMagnitude < 0.01f)
                return false;

            Vector3 chestOrigin = transform.position + Vector3.up * settings.VaultMinHeight;
            if (!Physics.Raycast(chestOrigin, flatForward, out RaycastHit frontHit, settings.VaultCheckDistance, settings.GroundMask, QueryTriggerInteraction.Ignore))
                return false;

            if (frontHit.collider is TerrainCollider)
                return false;

            Vector3 topProbeStart = frontHit.point + flatForward * 0.35f + Vector3.up * (settings.ClimbMaxHeight + 0.35f);
            if (!Physics.Raycast(topProbeStart, Vector3.down, out RaycastHit topHit, settings.ClimbMaxHeight + 0.5f, settings.GroundMask, QueryTriggerInteraction.Ignore))
                return false;

            float ledgeHeight = topHit.point.y - transform.position.y;
            if (ledgeHeight < settings.VaultMinHeight || ledgeHeight > settings.ClimbMaxHeight)
                return false;

            Vector3 landing = topHit.point + flatForward * 0.35f + Vector3.up * 0.04f;
            if (!CanFitStandingAt(landing))
                return false;

            traversalStart = transform.position;
            traversalEnd = landing;
            traversalClimbing = ledgeHeight > settings.VaultMaxHeight;
            traversalPeak = traversalClimbing
                ? new Vector3(traversalStart.x, topHit.point.y + 0.25f, traversalStart.z)
                : Vector3.Lerp(traversalStart, traversalEnd, 0.5f) + Vector3.up * 0.35f;
            traversalElapsed = 0f;
            traversalDuration = traversalClimbing ? settings.ClimbDuration : settings.VaultDuration;

            IsVaulting = !traversalClimbing;
            IsClimbing = traversalClimbing;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            grounded = false;
            characterController.enabled = false;
            return true;
        }

        private void SimulateTraversal(float deltaTime)
        {
            traversalElapsed += deltaTime;
            float t = Mathf.Clamp01(traversalElapsed / Mathf.Max(0.05f, traversalDuration));
            Vector3 a = Vector3.Lerp(traversalStart, traversalPeak, t);
            Vector3 b = Vector3.Lerp(traversalPeak, traversalEnd, t);
            transform.position = Vector3.Lerp(a, b, t);
            LocalMoveInput = new Vector2(0f, 1f);

            if (t >= 1f)
            {
                transform.position = traversalEnd;
                characterController.enabled = true;
                IsVaulting = false;
                IsClimbing = false;
                grounded = true;
                verticalVelocity = -2f;
            }
        }

        public void SetWeaponSpeedMultiplier(float multiplier)
        {
            weaponSpeedMultiplier = Mathf.Clamp(multiplier, 0.55f, 1.45f);
        }

        public void SetParachuteMode(bool enabledParachute)
        {
            parachuting = enabledParachute;
            if (parachuting)
            {
                IsSliding = false;
                slideTimeRemaining = 0f;
                crouched = false;
                prone = false;
            }
        }

        private float GetTargetSpeed(CharacterCommand command)
        {
            if (prone)
                return settings.ProneSpeed;
            if (command.CrouchHeld || crouched)
                return settings.CrouchSpeed;
            if (command.AimHeld)
                return settings.AimSpeed * Mathf.Min(1f, weaponSpeedMultiplier);
            if (command.SprintHeld && command.Move.y > 0.15f)
                return settings.SprintSpeed * weaponSpeedMultiplier;
            if (command.WalkHeld)
                return settings.WalkSpeed * weaponSpeedMultiplier;
            return settings.RunSpeed * weaponSpeedMultiplier;
        }

        private bool ProbeGround(bool strictAirborne, out Vector3 normal)
        {
            normal = Vector3.up;
            if (characterController == null)
                return false;

            float radius = Mathf.Max(0.05f, characterController.radius * 0.82f);
            float originOffset = radius + characterController.skinWidth + (strictAirborne ? 0.05f : 0.10f);
            Vector3 origin = transform.position + Vector3.up * originOffset;
            float bottomClearance = originOffset - radius;
            float reachBelowFeet = strictAirborne
                ? characterController.skinWidth + 0.055f
                : Mathf.Max(0.12f, settings.GroundProbeDistance);
            float distance = bottomClearance + reachBelowFeet;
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
            return CanFitCapsuleAt(transform.position, height);
        }

        private bool CanFitStandingAt(Vector3 position)
        {
            return CanFitCapsuleAt(position, settings.StandingHeight);
        }

        private bool CanFitCapsuleAt(Vector3 position, float height)
        {
            float radius = Mathf.Max(0.05f, characterController.radius - characterController.skinWidth);
            Vector3 bottom = position + Vector3.up * characterController.radius;
            Vector3 top = position + Vector3.up * Mathf.Max(characterController.radius, height - characterController.radius);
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
