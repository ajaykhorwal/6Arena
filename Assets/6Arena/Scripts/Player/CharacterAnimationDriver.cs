using System.Collections.Generic;
using SixArena.Movement;
using UnityEngine;

namespace SixArena.Player
{
    public enum CharacterAnimAction : byte
    {
        None = 0,
        Revive = 1,
        Heal = 2,
        LootPickup = 3
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimationDriver : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private Animator animator;
        [SerializeField] private LayerMask footIkGroundMask = ~0;

        [Header("IK Settings")]
        [SerializeField] private bool enableLookIK = true;
        [SerializeField] private bool enableHandIK = true;
        [SerializeField] private bool enableFootIK = true;
        [SerializeField, Range(0f, 0.45f)] private float footIkOffset = 0.06f;
        [SerializeField, Range(0.1f, 0.8f)] private float footIkRayDistance = 0.45f;
        [SerializeField, Min(1f)] private float ikSmoothSpeed = 12f;

        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashMoveX = Animator.StringToHash("MoveX");
        private static readonly int HashMoveY = Animator.StringToHash("MoveY");
        private static readonly int HashTurnRate = Animator.StringToHash("TurnRate");
        private static readonly int HashVerticalVelocity = Animator.StringToHash("VerticalVelocity");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashIsProne = Animator.StringToHash("IsProne");
        private static readonly int StateProne = Animator.StringToHash("Prone");
        private static readonly int HashIsSliding = Animator.StringToHash("IsSliding");
        private static readonly int HashIsAiming = Animator.StringToHash("IsAiming");
        private static readonly int HashIsVaulting = Animator.StringToHash("IsVaulting");
        private static readonly int HashIsClimbing = Animator.StringToHash("IsClimbing");
        private static readonly int HashIsDead = Animator.StringToHash("IsDead");
        private static readonly int HashWeaponType = Animator.StringToHash("WeaponType");

        private static readonly int HashFire = Animator.StringToHash("Fire");
        private static readonly int HashJump = Animator.StringToHash("Jump");
        private static readonly int HashReload = Animator.StringToHash("Reload");
        private static readonly int HashWeaponSwitch = Animator.StringToHash("WeaponSwitch");
        private static readonly int HashMelee = Animator.StringToHash("Melee");
        private static readonly int HashGrenade = Animator.StringToHash("Grenade");
        private static readonly int HashHitReact = Animator.StringToHash("HitReact");
        private static readonly int HashRevive = Animator.StringToHash("Revive");
        private static readonly int HashHeal = Animator.StringToHash("Heal");
        private static readonly int HashLootPickup = Animator.StringToHash("LootPickup");

        private static readonly int StateLocomotion = Animator.StringToHash("Locomotion");
        private static readonly int StateIdle = Animator.StringToHash("Idle");
        private static readonly int StateDeath = Animator.StringToHash("Death");
        private static readonly int StateEmpty = Animator.StringToHash("Empty");

        private readonly HashSet<int> availableParameters = new HashSet<int>();
        private readonly RaycastHit[] footIkHits = new RaycastHit[8];
        private RuntimeAnimatorController cachedController;

        private Transform leftHandIkTarget;
        private Transform rightHandIkTarget;
        private Vector3 aimLookWorldPoint;
        private Vector2 smoothedMove;
        private float smoothedSpeed;
        private float smoothedTurn;
        private float upperBodyWeight;
        private float leftHandIkWeight;
        private float rightHandIkWeight;
        private float lookIkWeight;
        private float leftFootIkWeight;
        private float rightFootIkWeight;
        private int weaponType;
        private bool weaponReady;
        private bool isDead;
        private bool isProne;
        private bool wasProne;
        private bool isSliding;
        private bool isVaulting;
        private bool isClimbing;
        private bool isGrounded = true;
        private bool hasAimPoint;
        private string currentFallbackState = "Idle";

        public Animator Animator => animator;

        private void Awake()
        {
            if (animator == null)
                animator = GetComponent<Animator>();
            CacheAnimatorParameters();
        }

        private void CacheAnimatorParameters()
        {
            availableParameters.Clear();
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                cachedController = null;
                return;
            }

            cachedController = animator.runtimeAnimatorController;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
                availableParameters.Add(parameter.nameHash);
        }

        public void Synchronize(CharacterCommand command, CharacterMotor motor, float deltaTime)
        {
            if (animator == null || motor == null || deltaTime <= 0f)
                return;

            if (animator.runtimeAnimatorController != cachedController)
                CacheAnimatorParameters();

            isGrounded = motor.IsGrounded;
            isProne = motor.IsProne;
            ApplyPronePoseOnEntry();
            isSliding = motor.IsSliding;
            isVaulting = motor.IsVaulting;
            isClimbing = motor.IsClimbing;

            float damp = 1f - Mathf.Exp(-14f * deltaTime);
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, motor.NormalizedSpeed, damp);
            smoothedMove = Vector2.Lerp(smoothedMove, motor.LocalMoveInput, damp);
            smoothedTurn = Mathf.Lerp(smoothedTurn, Mathf.Clamp(motor.TurnRateDegrees / 360f, -1f, 1f), damp);

            SetFloatIfExists(HashSpeed, smoothedSpeed);
            SetFloatIfExists(HashMoveX, smoothedMove.x);
            SetFloatIfExists(HashMoveY, smoothedMove.y);
            SetFloatIfExists(HashTurnRate, smoothedTurn);
            SetFloatIfExists(HashVerticalVelocity, motor.Velocity.y);

            SetBoolIfExists(HashIsGrounded, motor.IsGrounded);
            if (motor.JumpStartedThisFrame)
                SetTriggerIfExists(HashJump);
            SetBoolIfExists(HashIsSprinting, command.SprintHeld && motor.HorizontalSpeed > 4f && !motor.IsProne && !motor.IsCrouched);
            SetBoolIfExists(HashIsCrouching, motor.IsCrouched);
            SetBoolIfExists(HashIsProne, motor.IsProne);
            SetBoolIfExists(HashIsSliding, motor.IsSliding);
            SetBoolIfExists(HashIsAiming, command.AimHeld);
            SetBoolIfExists(HashIsVaulting, motor.IsVaulting);
            SetBoolIfExists(HashIsClimbing, motor.IsClimbing);
            SetBoolIfExists(HashIsDead, isDead);
            SetIntIfExists(HashWeaponType, weaponReady ? weaponType : 0);

            UpdateUpperBodyLayer(command, deltaTime);
            UpdateFallbackCrossfade(command, motor);
            EnsureNotStuckInDeathState();

            animator.speed = isDead || isVaulting || isClimbing
                ? 1f
                : Mathf.Clamp(0.95f + motor.NormalizedSpeed * 0.12f, 0.9f, 1.2f);
        }

        /// <summary>
        /// Drives full locomotion, sprint, jump, upper-body aim IK, and animator parameters
        /// on remote networked player proxies where CharacterMotor is disabled.
        /// </summary>
        public void SynchronizeRemote(
            Vector3 worldVelocity,
            Vector2 localMoveInput,
            float turnRateDegrees,
            bool grounded,
            bool sprinting,
            bool aiming,
            bool sliding,
            bool crouched,
            bool proneState,
            bool vaulting,
            bool climbing,
            bool jumpTriggered,
            float aimPitchDegrees,
            float deltaTime)
        {
            if (animator == null || deltaTime <= 0f)
                return;

            if (animator.runtimeAnimatorController != cachedController)
                CacheAnimatorParameters();

            isGrounded = grounded;
            isProne = proneState;
            ApplyPronePoseOnEntry();
            isSliding = sliding;
            isVaulting = vaulting;
            isClimbing = climbing;

            float horizSpeed = new Vector2(worldVelocity.x, worldVelocity.z).magnitude;
            float normSpeed = Mathf.Clamp01(horizSpeed / 7.5f);
            float damp = 1f - Mathf.Exp(-14f * deltaTime);

            smoothedSpeed = Mathf.Lerp(smoothedSpeed, normSpeed, damp);
            smoothedMove = Vector2.Lerp(smoothedMove, Vector2.ClampMagnitude(localMoveInput, 1f), damp);
            smoothedTurn = Mathf.Lerp(smoothedTurn, Mathf.Clamp(turnRateDegrees / 360f, -1f, 1f), damp);

            SetFloatIfExists(HashSpeed, smoothedSpeed);
            SetFloatIfExists(HashMoveX, smoothedMove.x);
            SetFloatIfExists(HashMoveY, smoothedMove.y);
            SetFloatIfExists(HashTurnRate, smoothedTurn);
            SetFloatIfExists(HashVerticalVelocity, worldVelocity.y);

            SetBoolIfExists(HashIsGrounded, grounded);
            if (jumpTriggered)
                SetTriggerIfExists(HashJump);
            SetBoolIfExists(HashIsSprinting, sprinting && horizSpeed > 4f && !proneState && !crouched);
            SetBoolIfExists(HashIsCrouching, crouched);
            SetBoolIfExists(HashIsProne, proneState);
            SetBoolIfExists(HashIsSliding, sliding);
            SetBoolIfExists(HashIsAiming, aiming);
            SetBoolIfExists(HashIsVaulting, vaulting);
            SetBoolIfExists(HashIsClimbing, climbing);
            SetBoolIfExists(HashIsDead, isDead);
            SetIntIfExists(HashWeaponType, weaponReady ? weaponType : 0);

            Quaternion aimRot = Quaternion.Euler(Mathf.Clamp(aimPitchDegrees, -75f, 75f), transform.eulerAngles.y, 0f);
            SetAimDirection(transform.position + Vector3.up * 1.55f + (aimRot * Vector3.forward) * 25f);

            var remoteCmd = new CharacterCommand
            {
                Move = localMoveInput,
                SprintHeld = sprinting,
                AimHeld = aiming,
                CrouchHeld = crouched
            };
            UpdateUpperBodyLayer(remoteCmd, deltaTime);
            EnsureNotStuckInDeathState();

            animator.speed = isDead || isVaulting || isClimbing
                ? 1f
                : Mathf.Clamp(0.95f + normSpeed * 0.12f, 0.9f, 1.2f);
        }

        public void SetWeaponState(int type, bool holdingWeapon, Transform leftHandTarget = null, Transform rightHandTarget = null)
        {
            weaponType = type;
            weaponReady = holdingWeapon;
            leftHandIkTarget = leftHandTarget;
            rightHandIkTarget = rightHandTarget;
            SetIntIfExists(HashWeaponType, weaponReady ? weaponType : 0);
            if (!weaponReady)
                SetBoolIfExists(HashIsAiming, false);
        }

        public void SetHandIkSuspended(bool suspended)
        {
            if (suspended)
            {
                leftHandIkTarget = null;
                rightHandIkTarget = null;
            }
        }

        public void SetWeaponReady(bool ready)
        {
            weaponReady = ready;
            SetIntIfExists(HashWeaponType, weaponReady ? weaponType : 0);
            if (!weaponReady)
                SetBoolIfExists(HashIsAiming, false);
        }

        public void SetAimDirection(Vector3 worldPoint)
        {
            aimLookWorldPoint = worldPoint;
            hasAimPoint = true;
        }

        public void TriggerFire() => SetTriggerIfExists(HashFire);
        public void TriggerReload() => SetTriggerIfExists(HashReload);
        public void TriggerWeaponSwitch() => SetTriggerIfExists(HashWeaponSwitch);
        public void TriggerMelee() => SetTriggerIfExists(HashMelee);
        public void TriggerGrenade() => SetTriggerIfExists(HashGrenade);

        public void TriggerAction(CharacterAnimAction action)
        {
            switch (action)
            {
                case CharacterAnimAction.Revive:
                    SetTriggerIfExists(HashRevive);
                    break;
                case CharacterAnimAction.Heal:
                    SetTriggerIfExists(HashHeal);
                    break;
                case CharacterAnimAction.LootPickup:
                    SetTriggerIfExists(HashLootPickup);
                    break;
            }
        }

        public void PlayDamageReaction()
        {
            SetTriggerIfExists(HashHitReact);
        }

        public void SetDead(bool dead)
        {
            isDead = dead;
            SetBoolIfExists(HashIsDead, dead);
            if (dead)
            {
                upperBodyWeight = 0f;
                leftHandIkWeight = 0f;
                rightHandIkWeight = 0f;
                lookIkWeight = 0f;
                leftFootIkWeight = 0f;
                rightFootIkWeight = 0f;
                if (animator != null && animator.layerCount > 1)
                    animator.SetLayerWeight(1, 0f);
                if (animator != null && animator.HasState(0, StateDeath))
                {
                    animator.CrossFadeInFixedTime(StateDeath, 0.08f, 0);
                    currentFallbackState = "Death";
                }
            }
            else
            {
                smoothedSpeed = 0f;
                smoothedMove = Vector2.zero;
                smoothedTurn = 0f;
                upperBodyWeight = 0f;
                leftHandIkWeight = 0f;
                rightHandIkWeight = 0f;
                lookIkWeight = 0f;
                ResetTriggerIfExists(HashFire);
                ResetTriggerIfExists(HashHitReact);
                ResetTriggerIfExists(HashJump);
                ResetTriggerIfExists(HashReload);
                ResetTriggerIfExists(HashMelee);
                ResetTriggerIfExists(HashGrenade);
                currentFallbackState = "Idle";
                ForceExitDeathState(immediateUpdate: true);
            }
        }

        private void ApplyPronePoseOnEntry()
        {
            if (isProne && !wasProne && !isDead && animator != null && animator.HasState(0, StateProne))
                animator.CrossFadeInFixedTime(StateProne, 0.12f, 0);

            wasProne = isProne;
        }

        private void EnsureNotStuckInDeathState()
        {
            if (isDead || animator == null || animator.runtimeAnimatorController == null)
                return;

            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash == StateDeath && !animator.IsInTransition(0))
                ForceExitDeathState(immediateUpdate: false);
        }

        private void ForceExitDeathState(bool immediateUpdate)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            if (animator.HasState(0, StateLocomotion))
                animator.Play(StateLocomotion, 0, 0f);
            else if (animator.HasState(0, StateIdle))
                animator.Play(StateIdle, 0, 0f);

            if (animator.layerCount > 1 && animator.HasState(1, StateEmpty))
                animator.Play(StateEmpty, 1, 0f);

            if (immediateUpdate && animator.isActiveAndEnabled)
                animator.Update(0f);
        }

        private void ResetTriggerIfExists(int hash)
        {
            if (animator != null && availableParameters.Contains(hash))
                animator.ResetTrigger(hash);
        }

        private void UpdateUpperBodyLayer(CharacterCommand command, float deltaTime)
        {
            if (animator == null || animator.layerCount <= 1)
                return;

            if (isDead)
            {
                upperBodyWeight = 0f;
                leftHandIkWeight = 0f;
                rightHandIkWeight = 0f;
                lookIkWeight = 0f;
                animator.SetLayerWeight(1, 0f);
                return;
            }

            bool allowUpper = !isVaulting && !isClimbing && !isSliding && !isProne && weaponReady;
            float targetWeight = allowUpper ? 1f : 0f;
            upperBodyWeight = Mathf.MoveTowards(upperBodyWeight, targetWeight, ikSmoothSpeed * deltaTime);
            animator.SetLayerWeight(1, upperBodyWeight);

            float targetLeftIk = allowUpper && enableHandIK && leftHandIkTarget != null ? 1f : 0f;
            float targetRightIk = allowUpper && enableHandIK && rightHandIkTarget != null ? 1f : 0f;
            leftHandIkWeight = Mathf.MoveTowards(leftHandIkWeight, targetLeftIk, ikSmoothSpeed * deltaTime);
            rightHandIkWeight = Mathf.MoveTowards(rightHandIkWeight, targetRightIk, ikSmoothSpeed * deltaTime);

            float targetLookIk = !isDead && !isProne && !isClimbing && enableLookIK && hasAimPoint ? (command.AimHeld ? 0.85f : 0.45f) : 0f;
            lookIkWeight = Mathf.MoveTowards(lookIkWeight, targetLookIk, ikSmoothSpeed * deltaTime);
        }

        private void UpdateFallbackCrossfade(CharacterCommand command, CharacterMotor motor)
        {
            if (availableParameters.Contains(HashMoveX) && availableParameters.Contains(HashMoveY))
                return;

            string targetState = ResolveFallbackState(command, motor);
            if (targetState != currentFallbackState)
            {
                int stateHash = Animator.StringToHash(targetState);
                if (animator.HasState(0, stateHash))
                {
                    animator.CrossFadeInFixedTime(stateHash, 0.12f, 0);
                    currentFallbackState = targetState;
                }
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null || !animator.isHuman || isDead)
                return;

            if (layerIndex == 0 && enableFootIK)
                ApplyFootIK();

            if (layerIndex == 0 && enableLookIK && lookIkWeight > 0.01f && hasAimPoint)
            {
                animator.SetLookAtWeight(lookIkWeight, 0.25f, 0.7f, 0.9f, 0.5f);
                animator.SetLookAtPosition(aimLookWorldPoint);
            }

            if (enableHandIK && leftHandIkWeight > 0.01f && leftHandIkTarget != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, leftHandIkWeight);
                animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandIkTarget.position);

                Vector3 leftElbowHint = transform.position + transform.up * 1.04f - transform.right * 0.44f - transform.forward * 0.12f;
                animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, leftHandIkWeight * 0.75f);
                animator.SetIKHintPosition(AvatarIKHint.LeftElbow, leftElbowHint);
            }
            else
            {
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
            }

            if (enableHandIK && rightHandIkWeight > 0.01f && rightHandIkTarget != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, rightHandIkWeight);
                animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.RightHand, rightHandIkTarget.position);

                Vector3 rightElbowHint = transform.position + transform.up * 1.02f + transform.right * 0.48f - transform.forward * 0.16f;
                animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, rightHandIkWeight * 0.75f);
                animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightElbowHint);
            }
            else
            {
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
                animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
            }
        }

        private void ApplyFootIK()
        {
            bool allowFeet = isGrounded && !isProne && !isSliding && !isVaulting && !isClimbing && smoothedSpeed < 0.35f;
            float target = allowFeet ? 1f : 0f;
            float step = ikSmoothSpeed * 2.5f * Time.deltaTime;
            leftFootIkWeight = Mathf.MoveTowards(leftFootIkWeight, target, step);
            rightFootIkWeight = Mathf.MoveTowards(rightFootIkWeight, target, step);

            ApplySingleFootIK(AvatarIKGoal.LeftFoot, leftFootIkWeight);
            ApplySingleFootIK(AvatarIKGoal.RightFoot, rightFootIkWeight);
        }

        private void ApplySingleFootIK(AvatarIKGoal goal, float weight)
        {
            if (weight <= 0.01f)
            {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
                return;
            }

            Vector3 footPos = animator.GetIKPosition(goal);
            Ray ray = new Ray(footPos + Vector3.up * 0.4f, Vector3.down);
            int hitCount = Physics.RaycastNonAlloc(ray, footIkHits, footIkRayDistance + 0.4f, footIkGroundMask, QueryTriggerInteraction.Ignore);

            bool foundGround = false;
            RaycastHit closestHit = default;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = footIkHits[i];
                if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    closestHit = candidate;
                    foundGround = true;
                }
            }

            if (foundGround)
            {
                float currentAnkleHeight = Mathf.Clamp(footPos.y - transform.position.y, footIkOffset, 0.24f);
                float targetY = Mathf.Clamp(closestHit.point.y + currentAnkleHeight, transform.position.y - 0.16f, transform.position.y + 0.30f);
                Vector3 targetPos = new Vector3(footPos.x, targetY, footPos.z);
                float slopeAngle = Vector3.Angle(Vector3.up, closestHit.normal);
                Quaternion baseFootRot = animator.GetIKRotation(goal);
                Quaternion footRot = slopeAngle > 2.5f && slopeAngle < 45f
                    ? Quaternion.FromToRotation(Vector3.up, closestHit.normal) * baseFootRot
                    : baseFootRot;
                animator.SetIKPositionWeight(goal, weight);
                animator.SetIKRotationWeight(goal, slopeAngle > 2.5f ? weight * 0.7f : 0f);
                animator.SetIKPosition(goal, targetPos);
                animator.SetIKRotation(goal, footRot);
            }
            else
            {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
            }
        }

        private void SetFloatIfExists(int hash, float value)
        {
            if (availableParameters.Contains(hash))
                animator.SetFloat(hash, value);
        }

        private void SetBoolIfExists(int hash, bool value)
        {
            if (availableParameters.Contains(hash))
                animator.SetBool(hash, value);
        }

        private void SetIntIfExists(int hash, int value)
        {
            if (availableParameters.Contains(hash))
                animator.SetInteger(hash, value);
        }

        private void SetTriggerIfExists(int hash)
        {
            if (animator != null && availableParameters.Contains(hash))
                animator.SetTrigger(hash);
        }

        private static string ResolveFallbackState(CharacterCommand command, CharacterMotor motor)
        {
            if (motor.IsVaulting)
                return "Vault";
            if (motor.IsClimbing)
                return "Climb";
            if (!motor.IsGrounded)
                return motor.Velocity.y > 0.5f ? "Jump" : "Fall";
            if (motor.IsProne)
                return motor.HorizontalSpeed > 0.15f ? "ProneCrawl" : "Prone";
            if (motor.IsSliding)
                return "Slide";
            if (motor.IsCrouched)
                return motor.HorizontalSpeed > 0.2f ? "CrouchWalk" : "Crouch";
            if (command.AimHeld)
                return "Aim";
            if (command.SprintHeld && motor.HorizontalSpeed > 4f)
                return "Sprint";
            if (motor.HorizontalSpeed > 2.5f)
                return "Run";
            if (motor.HorizontalSpeed > 0.15f)
                return "Walk";
            return "Idle";
        }
    }
}
