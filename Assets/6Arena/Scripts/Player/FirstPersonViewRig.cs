using SixArena.Movement;
using UnityEngine;

namespace SixArena.Player
{
    /// <summary>
    /// Drives first-person viewmodel/weapon positioning, procedural locomotion bob, sprint tilt,
    /// ADS alignment, recoil kickback, reload/switch offsets, and FPS arm visibility.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FirstPersonViewRig : MonoBehaviour
    {
        [Header("Anchors")]
        [SerializeField] private Transform weaponAnchor;
        [SerializeField] private GameObject fpsArmsRoot;

        [Header("Base Offsets")]
        [SerializeField] private Vector3 hipPosition = new Vector3(0.22f, -0.20f, 0.42f);
        [SerializeField] private Vector3 adsPosition = new Vector3(0f, -0.14f, 0.34f);
        [SerializeField] private Vector3 sprintRotationEuler = new Vector3(14f, -26f, 10f);
        [SerializeField] private Vector3 reloadOffset = new Vector3(0.05f, -0.16f, -0.04f);
        [SerializeField] private Vector3 reloadRotationEuler = new Vector3(32f, 18f, -15f);
        [SerializeField] private Vector3 switchOffset = new Vector3(0f, -0.35f, -0.08f);

        [Header("Bob & Sway")]
        [SerializeField, Min(0f)] private float idleSwayAmount = 0.004f;
        [SerializeField, Min(0f)] private float walkBobAmplitude = 0.016f;
        [SerializeField, Min(0f)] private float sprintBobAmplitude = 0.032f;
        [SerializeField, Min(0f)] private float lookSwayAmount = 0.014f;
        [SerializeField, Min(1f)] private float blendSpeed = 14f;

        private Vector3 currentRecoilOffset;
        private Vector3 currentRecoilRotation;
        private Vector3 recoilOffsetVel;
        private Vector3 recoilRotVel;
        private Vector3 lookSway;
        private Vector3 currentPosOffset;
        private Vector3 currentRotOffset;
        private float bobTimer;
        private float jumpDipOffset;
        private float switchTimer;
        private bool isActiveFps;
        private bool wasGrounded = true;

        public Transform WeaponAnchor => weaponAnchor;

        public void Configure(Transform anchor, GameObject armsRoot)
        {
            weaponAnchor = anchor;
            fpsArmsRoot = armsRoot;
        }

        public void SetFirstPersonActive(bool active)
        {
            isActiveFps = active;
            if (fpsArmsRoot != null)
                fpsArmsRoot.SetActive(active);
            if (weaponAnchor != null)
                weaponAnchor.gameObject.SetActive(active);
        }

        public void TriggerFireKick(float kickBack = 0.05f, float pitchKick = 2.2f)
        {
            currentRecoilOffset += new Vector3(0f, 0.005f, -kickBack);
            currentRecoilRotation += new Vector3(-pitchKick, Random.Range(-0.8f, 0.8f), Random.Range(-1.2f, 1.2f));
        }

        public void TriggerWeaponSwitch()
        {
            switchTimer = 0.32f;
        }

        public void UpdateRig(CharacterCommand command, CharacterMotor motor, bool isReloading, float deltaTime)
        {
            if (!isActiveFps || weaponAnchor == null || deltaTime <= 0f)
                return;

            float speed = motor != null ? motor.HorizontalSpeed : 0f;
            bool grounded = motor == null || motor.IsGrounded;
            bool sprinting = command.SprintHeld && speed > 4f && !command.AimHeld && (motor == null || (!motor.IsProne && !motor.IsCrouched));

            if (motor != null)
            {
                if (motor.JumpStartedThisFrame)
                    jumpDipOffset = -0.055f;
                if (!wasGrounded && grounded)
                    jumpDipOffset = -0.075f;
            }
            wasGrounded = grounded;
            jumpDipOffset = Mathf.Lerp(jumpDipOffset, 0f, 10f * deltaTime);

            float bobFreq = sprinting ? 12.5f : (speed > 2.5f ? 9.5f : 6.2f);
            float bobAmp = command.AimHeld ? walkBobAmplitude * 0.2f : (sprinting ? sprintBobAmplitude : (speed > 0.2f ? walkBobAmplitude : idleSwayAmount));
            if (grounded)
                bobTimer += deltaTime * (speed > 0.2f ? bobFreq : 1.8f);

            Vector3 bobVector = new Vector3(
                Mathf.Cos(bobTimer * 0.5f) * bobAmp,
                Mathf.Abs(Mathf.Sin(bobTimer)) * -bobAmp + jumpDipOffset,
                0f);

            Vector3 targetSway = new Vector3(
                Mathf.Clamp(-command.Look.x * 0.0012f, -lookSwayAmount, lookSwayAmount),
                Mathf.Clamp(-command.Look.y * 0.0012f, -lookSwayAmount, lookSwayAmount),
                0f);
            lookSway = Vector3.Lerp(lookSway, targetSway, 10f * deltaTime);

            Vector3 basePos = command.AimHeld ? adsPosition : hipPosition;
            Vector3 targetRot = Vector3.zero;

            if (isReloading)
            {
                basePos += reloadOffset;
                targetRot += reloadRotationEuler;
            }
            else if (sprinting)
            {
                basePos += new Vector3(0.03f, -0.04f, -0.02f);
                targetRot += sprintRotationEuler;
            }

            if (switchTimer > 0f)
            {
                switchTimer = Mathf.Max(0f, switchTimer - deltaTime);
                float t = switchTimer / 0.32f;
                basePos += switchOffset * t;
                targetRot += new Vector3(28f * t, 0f, 0f);
            }

            currentRecoilOffset = Vector3.SmoothDamp(currentRecoilOffset, Vector3.zero, ref recoilOffsetVel, 0.08f);
            currentRecoilRotation = Vector3.SmoothDamp(currentRecoilRotation, Vector3.zero, ref recoilRotVel, 0.09f);

            currentPosOffset = Vector3.Lerp(currentPosOffset, basePos + bobVector + lookSway + currentRecoilOffset, blendSpeed * deltaTime);
            currentRotOffset = Vector3.Lerp(currentRotOffset, targetRot + currentRecoilRotation, blendSpeed * deltaTime);

            weaponAnchor.localPosition = currentPosOffset;
            weaponAnchor.localRotation = Quaternion.Euler(currentRotOffset);
        }
    }
}
