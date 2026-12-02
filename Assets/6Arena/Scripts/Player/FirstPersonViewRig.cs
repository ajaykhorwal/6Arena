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

        public void UpdateRig(
            CharacterCommand command,
            CharacterMotor motor,
            bool isReloading,
            float deltaTime,
            bool isUnarmed = false,
            float scopeBlend = 0f,
            float reloadProgress = 0f)
        {
            if (!isActiveFps || weaponAnchor == null || deltaTime <= 0f)
                return;

            if (fpsArmsRoot == null)
                CreateProceduralFpsArms();

            bool hideForScope = !isUnarmed && scopeBlend >= 0.78f;
            SetViewmodelVisible(!hideForScope);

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

            Vector3 basePos = isUnarmed
                ? unarmedAnchorPos
                : (command.AimHeld ? adsPosition : hipPosition);
            Vector3 targetRot = Vector3.zero;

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

            currentRecoilOffset = Vector3.SmoothDamp(currentRecoilOffset, Vector3.zero, ref recoilOffsetVel, 0.08f);
            currentRecoilRotation = Vector3.SmoothDamp(currentRecoilRotation, Vector3.zero, ref recoilRotVel, 0.09f);

            currentPosOffset = Vector3.Lerp(currentPosOffset, basePos + bobVector + lookSway + currentRecoilOffset, blendSpeed * deltaTime);
            currentRotOffset = Vector3.Lerp(currentRotOffset, targetRot + currentRecoilRotation, blendSpeed * deltaTime);

            weaponAnchor.localPosition = currentPosOffset;
            weaponAnchor.localRotation = Quaternion.Euler(currentRotOffset);
            UpdateFpsArmMotion(isUnarmed, isReloading, reloadProgress, sprinting, speed, deltaTime);
        }

        private void UpdateFpsArmMotion(bool isUnarmed, bool isReloading, float reloadProgress, bool sprinting, float speed, float deltaTime)
        {
            if (leftForearmTransform == null || rightForearmTransform == null)
                return;

            if (isUnarmed)
            {
                float swing = Mathf.Sin(bobTimer) * (sprinting ? 14f : (speed > 0.2f ? 7f : 1.5f));
                leftForearmTransform.localPosition = Vector3.Lerp(leftArmRestPos, new Vector3(-0.22f, 0.14f, -0.02f), 1f);
                leftForearmTransform.localRotation = Quaternion.Euler(-12f + swing, 12f, -6f);
                rightForearmTransform.localPosition = new Vector3(0.22f, 0.14f, -0.02f);
                rightForearmTransform.localRotation = Quaternion.Euler(-12f - swing, -12f, 6f);
                return;
            }

            if (isReloading)
            {
                float dip = Mathf.Sin(Mathf.Clamp01(reloadProgress) * Mathf.PI);
                Vector3 magMotion = reloadProgress < 0.72f
                    ? new Vector3(0.06f * dip, -0.15f * dip, -0.08f * dip)
                    : new Vector3(0.08f * dip, 0.03f * dip, -0.11f * dip);
                leftForearmTransform.localPosition = Vector3.Lerp(leftForearmTransform.localPosition, leftArmRestPos + magMotion, 16f * deltaTime);
                leftForearmTransform.localRotation = Quaternion.Slerp(leftForearmTransform.localRotation, leftArmRestRot * Quaternion.Euler(22f * dip, 28f * dip, 0f), 16f * deltaTime);
            }
            else
            {
                leftForearmTransform.localPosition = Vector3.Lerp(leftForearmTransform.localPosition, leftArmRestPos, 14f * deltaTime);
                leftForearmTransform.localRotation = Quaternion.Slerp(leftForearmTransform.localRotation, leftArmRestRot, 14f * deltaTime);
            }

            rightForearmTransform.localPosition = Vector3.Lerp(rightForearmTransform.localPosition, rightArmRestPos, 14f * deltaTime);
            rightForearmTransform.localRotation = Quaternion.Slerp(rightForearmTransform.localRotation, rightArmRestRot, 14f * deltaTime);
        }

        private void CreateProceduralFpsArms()
        {
            if (weaponAnchor == null)
                return;

            var armsObj = new GameObject("FpsArms");
            armsObj.transform.SetParent(weaponAnchor, false);
            fpsArmsRoot = armsObj;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material sleeveMat = new Material(shader) { color = new Color(0.16f, 0.19f, 0.23f) };
            Material gloveMat = new Material(shader) { color = new Color(0.08f, 0.085f, 0.10f) };

            var leftArm = new GameObject("LeftForearmPivot");
            leftArm.transform.SetParent(armsObj.transform, false);
            leftArm.transform.localPosition = new Vector3(-0.085f, -0.055f, 0.06f);
            leftArm.transform.localRotation = Quaternion.Euler(-16f, 26f, -12f);
            BuildArmSegment(leftArm.transform, sleeveMat, gloveMat);
            leftForearmTransform = leftArm.transform;
            leftArmRestPos = leftArm.transform.localPosition;
            leftArmRestRot = leftArm.transform.localRotation;

            var rightArm = new GameObject("RightForearmPivot");
            rightArm.transform.SetParent(armsObj.transform, false);
            rightArm.transform.localPosition = new Vector3(0.06f, -0.075f, -0.13f);
            rightArm.transform.localRotation = Quaternion.Euler(-14f, -16f, 10f);
            BuildArmSegment(rightArm.transform, sleeveMat, gloveMat);
            rightForearmTransform = rightArm.transform;
            rightArmRestPos = rightArm.transform.localPosition;
            rightArmRestRot = rightArm.transform.localRotation;

            int previewLayer = LayerMask.NameToLayer(GameConstants.LayerWeaponPreview);
            if (previewLayer >= 0)
                SetLayerRecursive(armsObj, previewLayer);
        }

        private static void BuildArmSegment(Transform pivot, Material sleeveMat, Material gloveMat)
        {
            CreateArmPart(PrimitiveType.Capsule, pivot, new Vector3(0f, -0.01f, -0.08f), new Vector3(0.068f, 0.14f, 0.068f), Quaternion.Euler(90f, 0f, 0f), sleeveMat);
            CreateArmPart(PrimitiveType.Cube, pivot, new Vector3(0f, 0.005f, 0.065f), new Vector3(0.056f, 0.056f, 0.078f), Quaternion.identity, gloveMat);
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
