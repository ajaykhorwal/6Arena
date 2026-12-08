using SixArena.Core;
using SixArena.Movement;
using UnityEngine;

namespace SixArena.Player
{
    /// <summary>
    /// Drives first-person viewmodel/weapon positioning, procedural FPS forearms/hands,
    /// locomotion bob, sprint tilt, multi-stage reload & gun-exchange motion,
    /// ADS & 8x scope zoom blending, recoil kickback, and unarmed hand motion.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FirstPersonViewRig : MonoBehaviour
    {
        [Header("Anchors")]
        [SerializeField] private Transform weaponAnchor;
        [SerializeField] private GameObject fpsArmsRoot;

        [Header("Base Offsets")]
        [SerializeField] private Vector3 hipPosition = new Vector3(0.22f, -0.20f, 0.42f);
        [SerializeField] private Vector3 adsPosition = new Vector3(0f, -0.105f, 0.32f);
        [SerializeField] private Vector3 unarmedAnchorPos = new Vector3(0f, -0.34f, 0.36f);
        [SerializeField] private Vector3 sprintRotationEuler = new Vector3(14f, -26f, 10f);
        [SerializeField] private Vector3 reloadOffset = new Vector3(0.05f, -0.15f, -0.04f);
        [SerializeField] private Vector3 reloadRotationEuler = new Vector3(26f, 22f, -24f);
        [SerializeField] private Vector3 switchOffset = new Vector3(0f, -0.36f, -0.08f);

        [Header("Bob & Sway")]
        [SerializeField, Min(0f)] private float idleSwayAmount = 0.004f;
        [SerializeField, Min(0f)] private float walkBobAmplitude = 0.016f;
        [SerializeField, Min(0f)] private float sprintBobAmplitude = 0.032f;
        [SerializeField, Min(0f)] private float lookSwayAmount = 0.014f;
        [SerializeField, Min(1f)] private float blendSpeed = 14f;

        private Transform leftForearmTransform;
        private Transform rightForearmTransform;
        private GameObject leftArmObj;
        private GameObject rightArmObj;
        private Vector3 leftArmRestPos;
        private Quaternion leftArmRestRot;
        private Vector3 rightArmRestPos;
        private Quaternion rightArmRestRot;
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
        private float meleeSlashTimer;
        private float meleeSlashDuration = 0.36f;
        private bool isActiveFps;
        private bool wasGrounded = true;
        private bool weaponVisualHiddenForScope;

        public Transform WeaponAnchor => weaponAnchor;

        public void Configure(Transform anchor, GameObject armsRoot)
        {
            weaponAnchor = anchor;
            fpsArmsRoot = armsRoot;
        }

        public void SetFirstPersonActive(bool active)
        {
            isActiveFps = active;
            if (active && fpsArmsRoot == null && weaponAnchor != null)
                CreateProceduralFpsArms();
            if (fpsArmsRoot != null)
                fpsArmsRoot.SetActive(active);
            if (weaponAnchor != null)
                weaponAnchor.gameObject.SetActive(active);
            if (!active)
                SetViewmodelVisible(true);
        }

        public void TriggerFireKick(float kickBack = 0.05f, float pitchKick = 2.2f)
        {
            currentRecoilOffset += new Vector3(0f, 0.005f, -kickBack);
            currentRecoilRotation += new Vector3(-pitchKick, Random.Range(-0.8f, 0.8f), Random.Range(-1.2f, 1.2f));
        }

        public void TriggerWeaponSwitch()
        {
            switchTimer = 0.36f;
        }

        public void TriggerMeleeSlash(float duration = 0.36f)
        {
            meleeSlashDuration = Mathf.Max(0.20f, duration);
            meleeSlashTimer = meleeSlashDuration;
        }

        public void UpdateRig(
            CharacterCommand command,
            CharacterMotor motor,
            bool isReloading,
            float deltaTime,
            bool isUnarmed = false,
            float scopeBlend = 0f,
            float reloadProgress = 0f,
            WeaponId weaponId = WeaponId.None,
            WeaponCategory weaponCategory = WeaponCategory.AssaultRifle,
            Transform rightGripTarget = null,
            Transform leftGripTarget = null,
            bool isGrenadeAiming = false)
        {
            if (!isActiveFps || weaponAnchor == null || deltaTime <= 0f)
                return;

            if (fpsArmsRoot == null)
                CreateProceduralFpsArms();

            // Keep rifle/SMG/shotgun/arms visible while scoped; transition AWM 8x cleanly into through-scope lens at eye relief
            bool hideForAwmScope = !isUnarmed && weaponId == WeaponId.SniperRifle && scopeBlend >= 0.72f;
            SetViewmodelVisible(!hideForAwmScope);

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
            float bobAmp = (command.AimHeld && !isUnarmed)
                ? walkBobAmplitude * (1f - scopeBlend * 0.85f) * 0.2f
                : (sprinting ? sprintBobAmplitude : (speed > 0.2f ? walkBobAmplitude : idleSwayAmount));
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

            ResolveWeaponPose(weaponId, weaponCategory, command.AimHeld, isUnarmed, isGrenadeAiming, out Vector3 basePos, out Vector3 targetRot);

            if (!isUnarmed && isReloading)
            {
                float reloadCurve = Mathf.Sin(Mathf.Clamp01(reloadProgress) * Mathf.PI);
                basePos += reloadOffset * (0.45f + 0.55f * reloadCurve);
                targetRot += reloadRotationEuler * (0.4f + 0.6f * reloadCurve);
            }
            else if (sprinting)
            {
                basePos += isUnarmed ? new Vector3(0f, 0.03f, 0.02f) : new Vector3(0.03f, -0.04f, -0.02f);
                targetRot += isUnarmed ? new Vector3(-8f, 0f, 0f) : sprintRotationEuler;
            }

            if (switchTimer > 0f)
            {
                switchTimer = Mathf.Max(0f, switchTimer - deltaTime);
                float t = switchTimer / 0.36f;
                basePos += switchOffset * t;
                targetRot += new Vector3(34f * t, -12f * t, 0f);
            }

            if (meleeSlashTimer > 0f)
            {
                meleeSlashTimer = Mathf.Max(0f, meleeSlashTimer - deltaTime);
                float p = 1f - Mathf.Clamp01(meleeSlashTimer / meleeSlashDuration);
                Vector3 tlPos = new Vector3(-0.18f, 0.14f, 0.04f);
                Vector3 brPos = new Vector3(0.22f, -0.16f, 0.14f);
                Vector3 tlRot = new Vector3(-34f, -38f, 36f);
                Vector3 brRot = new Vector3(44f, 48f, -52f);

                if (p < 0.25f)
                {
                    float k = p / 0.25f;
                    basePos += Vector3.Lerp(Vector3.zero, tlPos, k);
                    targetRot += Vector3.Lerp(Vector3.zero, tlRot, k);
                }
                else if (p < 0.72f)
                {
                    float k = (p - 0.25f) / 0.47f;
                    float smoothK = k * k * (3f - 2f * k);
                    basePos += Vector3.Lerp(tlPos, brPos, smoothK);
                    targetRot += Vector3.Lerp(tlRot, brRot, smoothK);
                }
                else
                {
                    float k = (p - 0.72f) / 0.28f;
                    basePos += Vector3.Lerp(brPos, Vector3.zero, k);
                    targetRot += Vector3.Lerp(brRot, Vector3.zero, k);
                }
            }

            currentRecoilOffset = Vector3.SmoothDamp(currentRecoilOffset, Vector3.zero, ref recoilOffsetVel, 0.08f);
            currentRecoilRotation = Vector3.SmoothDamp(currentRecoilRotation, Vector3.zero, ref recoilRotVel, 0.09f);

            currentPosOffset = Vector3.Lerp(currentPosOffset, basePos + bobVector + lookSway + currentRecoilOffset, blendSpeed * deltaTime);
            currentRotOffset = Vector3.Lerp(currentRotOffset, targetRot + currentRecoilRotation, blendSpeed * deltaTime);

            weaponAnchor.localPosition = currentPosOffset;
            weaponAnchor.localRotation = Quaternion.Euler(currentRotOffset);
            UpdateFpsArmMotion(isUnarmed, isReloading, reloadProgress, sprinting, speed, deltaTime, weaponCategory, rightGripTarget, leftGripTarget);
        }

        private void ResolveWeaponPose(
            WeaponId weaponId,
            WeaponCategory category,
            bool aiming,
            bool isUnarmed,
            bool isGrenadeAiming,
            out Vector3 basePos,
            out Vector3 targetRot)
        {
            targetRot = Vector3.zero;
            if (isUnarmed)
            {
                basePos = unarmedAnchorPos;
                return;
            }

            if (category == WeaponCategory.Melee || weaponId == WeaponId.CombatKnife)
            {
                basePos = new Vector3(0.23f, -0.22f, 0.38f);
                targetRot = new Vector3(6f, -8f, 4f);
                return;
            }

            if (category == WeaponCategory.Grenade || weaponId == WeaponId.FragGrenade)
            {
                basePos = (aiming || isGrenadeAiming)
                    ? new Vector3(0.14f, -0.15f, 0.36f)
                    : new Vector3(0.22f, -0.21f, 0.40f);
                if (isGrenadeAiming)
                    targetRot = new Vector3(-14f, -6f, -6f);
                return;
            }

            if (!aiming)
            {
                basePos = weaponId switch
                {
                    WeaponId.SniperRifle => new Vector3(0.22f, -0.22f, 0.40f),
                    WeaponId.SMG => new Vector3(0.20f, -0.20f, 0.36f),
                    WeaponId.Shotgun => new Vector3(0.21f, -0.21f, 0.38f),
                    _ => hipPosition
                };
                return;
            }

            basePos = weaponId switch
            {
                WeaponId.AssaultRifle => new Vector3(0f, -0.096f, 0.28f),
                WeaponId.SMG => new Vector3(0f, -0.102f, 0.28f),
                WeaponId.SniperRifle => new Vector3(0f, -0.105f, 0.22f),
                WeaponId.Shotgun => new Vector3(0f, -0.055f, 0.30f),
                _ => adsPosition
            };
        }

        private void UpdateFpsArmMotion(
            bool isUnarmed,
            bool isReloading,
            float reloadProgress,
            bool sprinting,
            float speed,
            float deltaTime,
            WeaponCategory weaponCategory,
            Transform rightGripTarget,
            Transform leftGripTarget)
        {
            if (leftForearmTransform == null || rightForearmTransform == null)
                return;

            if (isUnarmed)
            {
                if (leftArmObj != null && !leftArmObj.activeSelf) leftArmObj.SetActive(true);
                if (rightArmObj != null && !rightArmObj.activeSelf) rightArmObj.SetActive(true);

                float swing = Mathf.Sin(bobTimer) * (sprinting ? 14f : (speed > 0.2f ? 7f : 1.5f));
                leftForearmTransform.localPosition = Vector3.Lerp(leftArmRestPos, new Vector3(-0.22f, 0.14f, -0.02f), 1f);
                leftForearmTransform.localRotation = Quaternion.Euler(-12f + swing, 12f, -6f);
                rightForearmTransform.localPosition = new Vector3(0.22f, 0.14f, -0.02f);
                rightForearmTransform.localRotation = Quaternion.Euler(-12f - swing, -12f, 6f);
                return;
            }

            if (rightArmObj != null && !rightArmObj.activeSelf)
                rightArmObj.SetActive(true);

            bool singleHanded = weaponCategory == WeaponCategory.Melee || weaponCategory == WeaponCategory.Grenade;
            bool showLeftArm = !singleHanded || leftGripTarget != null;
            if (leftArmObj != null && leftArmObj.activeSelf != showLeftArm)
                leftArmObj.SetActive(showLeftArm);

            Vector3 desiredRightPos = rightArmRestPos;
            Quaternion desiredRightRot = rightArmRestRot;
            if (rightGripTarget != null && weaponAnchor != null)
            {
                Vector3 gripLocal = weaponAnchor.InverseTransformPoint(rightGripTarget.position);
                ComputeForearmPoseForGrip(gripLocal, new Vector3(0.055f, -0.045f, -0.18f), out desiredRightPos, out desiredRightRot);
            }
            rightForearmTransform.localPosition = Vector3.Lerp(rightForearmTransform.localPosition, desiredRightPos, 18f * deltaTime);
            rightForearmTransform.localRotation = Quaternion.Slerp(rightForearmTransform.localRotation, desiredRightRot, 18f * deltaTime);

            if (!showLeftArm)
                return;

            Vector3 desiredLeftPos = leftArmRestPos;
            Quaternion desiredLeftRot = leftArmRestRot;
            if (leftGripTarget != null && weaponAnchor != null)
            {
                Vector3 gripLocal = weaponAnchor.InverseTransformPoint(leftGripTarget.position);
                ComputeForearmPoseForGrip(gripLocal, new Vector3(-0.075f, -0.052f, -0.19f), out desiredLeftPos, out desiredLeftRot);
            }

            if (isReloading)
            {
                float dip = Mathf.Sin(Mathf.Clamp01(reloadProgress) * Mathf.PI);
                Vector3 magMotion = reloadProgress < 0.72f
                    ? new Vector3(0.05f * dip, -0.14f * dip, -0.07f * dip)
                    : new Vector3(0.07f * dip, 0.02f * dip, -0.10f * dip);
                leftForearmTransform.localPosition = Vector3.Lerp(leftForearmTransform.localPosition, desiredLeftPos + magMotion, 16f * deltaTime);
                leftForearmTransform.localRotation = Quaternion.Slerp(leftForearmTransform.localRotation, desiredLeftRot * Quaternion.Euler(20f * dip, 24f * dip, 0f), 16f * deltaTime);
            }
            else
            {
                leftForearmTransform.localPosition = Vector3.Lerp(leftForearmTransform.localPosition, desiredLeftPos, 18f * deltaTime);
                leftForearmTransform.localRotation = Quaternion.Slerp(leftForearmTransform.localRotation, desiredLeftRot, 18f * deltaTime);
            }
        }

        private static void ComputeForearmPoseForGrip(Vector3 gripLocal, Vector3 shoulderOffset, out Vector3 pivotPos, out Quaternion pivotRot)
        {
            Vector3 forwardDir = (-shoulderOffset).normalized;
            pivotPos = gripLocal - forwardDir * 0.055f;
            pivotRot = Quaternion.LookRotation(forwardDir, Vector3.up);
        }

        private static Material sharedSleeveMat;
        private static Material sharedGloveMat;

        private void CreateProceduralFpsArms()
        {
            if (weaponAnchor == null)
                return;

            var armsObj = new GameObject("FpsArms");
            armsObj.transform.SetParent(weaponAnchor, false);
            fpsArmsRoot = armsObj;

            if (sharedSleeveMat == null || sharedGloveMat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (sharedSleeveMat == null) sharedSleeveMat = new Material(shader) { color = new Color(0.16f, 0.19f, 0.23f) };
                if (sharedGloveMat == null) sharedGloveMat = new Material(shader) { color = new Color(0.08f, 0.085f, 0.10f) };
            }

            leftArmObj = new GameObject("LeftForearmPivot");
            leftArmObj.transform.SetParent(armsObj.transform, false);
            leftArmObj.transform.localPosition = new Vector3(-0.085f, -0.055f, 0.06f);
            leftArmObj.transform.localRotation = Quaternion.Euler(-16f, 26f, -12f);
            BuildArmSegment(leftArmObj.transform, sharedSleeveMat, sharedGloveMat);
            leftForearmTransform = leftArmObj.transform;
            leftArmRestPos = leftArmObj.transform.localPosition;
            leftArmRestRot = leftArmObj.transform.localRotation;

            rightArmObj = new GameObject("RightForearmPivot");
            rightArmObj.transform.SetParent(armsObj.transform, false);
            rightArmObj.transform.localPosition = new Vector3(0.06f, -0.075f, -0.13f);
            rightArmObj.transform.localRotation = Quaternion.Euler(-14f, -16f, 10f);
            BuildArmSegment(rightArmObj.transform, sharedSleeveMat, sharedGloveMat);
            rightForearmTransform = rightArmObj.transform;
            rightArmRestPos = rightArmObj.transform.localPosition;
            rightArmRestRot = rightArmObj.transform.localRotation;

            int previewLayer = LayerMask.NameToLayer(GameConstants.LayerWeaponPreview);
            if (previewLayer >= 0)
                SetLayerRecursive(armsObj, previewLayer);
        }

        private static void BuildArmSegment(Transform pivot, Material sleeveMat, Material gloveMat)
        {
            CreateArmPart(PrimitiveType.Capsule, pivot, new Vector3(0f, -0.008f, -0.055f), new Vector3(0.056f, 0.11f, 0.056f), Quaternion.Euler(90f, 0f, 0f), sleeveMat);
            CreateArmPart(PrimitiveType.Cube, pivot, new Vector3(0f, 0.002f, 0.055f), new Vector3(0.050f, 0.050f, 0.072f), Quaternion.identity, gloveMat);
        }

        private static void CreateArmPart(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Collider c = go.GetComponent<Collider>();
            if (c != null)
                Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void SetViewmodelVisible(bool visible)
        {
            if (weaponVisualHiddenForScope == !visible || weaponAnchor == null)
                return;
            weaponVisualHiddenForScope = !visible;
            foreach (Renderer r in weaponAnchor.GetComponentsInChildren<Renderer>(true))
                r.enabled = visible;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }
    }
}
