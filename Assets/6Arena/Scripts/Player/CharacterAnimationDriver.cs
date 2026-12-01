using SixArena.Movement;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimationDriver : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        private bool weaponReady;
        private string currentState = "Idle";

        public Animator Animator => animator;

        private void Awake()
        {
            if (animator == null)
                animator = GetComponent<Animator>();
        }

        public void Synchronize(CharacterCommand command, CharacterMotor motor, float deltaTime)
        {
            if (animator == null || motor == null || deltaTime <= 0f)
                return;

            float normalizedSpeed = motor.NormalizedSpeed;
            string targetState = ResolveState(command, motor);
            if (targetState != currentState)
            {
                int stateHash = Animator.StringToHash(targetState);
                if (animator.HasState(0, stateHash))
                {
                    animator.CrossFadeInFixedTime(stateHash, 0.12f, 0);
                    currentState = targetState;
                }
            }

            animator.speed = Mathf.Clamp(0.95f + normalizedSpeed * 0.12f, 0.9f, 1.2f);
        }

        public void PlayDamageReaction()
        {
            // Damage feedback is supplied by health events; no controller parameter is required.
        }

        public void SetDead(bool dead)
        {
            if (animator != null && dead && animator.HasState(0, Animator.StringToHash("Death")))
            {
                animator.CrossFadeInFixedTime("Death", 0.12f, 0);
                currentState = "Death";
            }
        }

        public void SetWeaponReady(bool ready)
        {
            weaponReady = ready;
        }

        private static string ResolveState(CharacterCommand command, CharacterMotor motor)
        {
            if (!motor.IsGrounded)
                return motor.Velocity.y > 0.5f ? "Jump" : "Fall";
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
