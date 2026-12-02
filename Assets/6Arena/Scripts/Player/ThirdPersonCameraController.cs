using System;
using SixArena.Movement;
using UnityEngine;

namespace SixArena.Player
{
    public enum CameraPerspectiveMode : byte
    {
        ThirdPerson = 0,
        FirstPerson = 1
    }

    [DisallowMultipleComponent]
    public sealed class ThirdPersonCameraController : MonoBehaviour
    {
        private const int CameraHitCapacity = 16;

        [Header("Core References")]
        [SerializeField] private Transform followTarget;
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener playerAudioListener;
        [SerializeField] private CharacterMovementSettings movementSettings;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private FirstPersonViewRig firstPersonRig;

        [Header("Perspective & Transition")]
        [SerializeField] private CameraPerspectiveMode perspectiveMode = CameraPerspectiveMode.ThirdPerson;
        [SerializeField, Range(0f, 0.5f)] private float perspectiveBlendDuration = 0.16f;
        [SerializeField] private string localBodyLayerName = "LocalPlayerModel";
        [SerializeField] private string fpsViewLayerName = "WeaponPreview";

        [Header("Look & Sensitivity")]
        [SerializeField, Min(0.01f)] private float sensitivity = 0.12f;
        [SerializeField, Range(0.1f, 2f)] private float aimSensitivityMultiplier = 0.65f;
        [SerializeField] private bool invertVertical;
        [SerializeField, Range(-80f, 0f)] private float minimumPitch = -35f;
        [SerializeField, Range(0f, 89f)] private float maximumPitch = 70f;

        [Header("Third Person Framing")]
        [SerializeField, Min(0.1f)] private float followDistance = 4.1f;
        [SerializeField, Min(0.1f)] private float aimDistance = 2.45f;
        [SerializeField, Min(0f)] private float sprintExtraDistance = 0.45f;
        [SerializeField, Min(0f)] private float followHeight = 1.55f;
        [SerializeField, Min(0f)] private float crouchHeight = 1.05f;
        [SerializeField, Min(0f)] private float proneHeight = 0.48f;
        [SerializeField, Min(0f)] private float defaultShoulderOffset = 0.25f;
        [SerializeField, Min(0f)] private float aimShoulderOffset = 0.42f;
        [SerializeField, Min(0f)] private float collisionRadius = 0.22f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.12f;
        [SerializeField, Min(0.01f)] private float positionSmoothTime = 0.06f;
        [SerializeField] private LayerMask collisionMask = ~0;

        [Header("First Person Framing")]
        [SerializeField, Min(0.2f)] private float fpsStandingHeight = 1.62f;
        [SerializeField, Min(0.2f)] private float fpsCrouchHeight = 1.02f;
        [SerializeField, Min(0.15f)] private float fpsProneHeight = 0.44f;
        [SerializeField, Range(50f, 105f)] private float fpsDefaultFov = 72f;
        [SerializeField, Range(40f, 95f)] private float tpsDefaultFov = 62f;
        [SerializeField, Min(0f)] private float sprintFovBoost = 6f;

        private readonly RaycastHit[] cameraHits = new RaycastHit[CameraHitCapacity];
        private float yaw;
        private float pitch = 12f;
        private float recoilPitchOffset;
        private float recoilYawOffset;
        private float currentDistance;
        private float distanceVelocity;
        private float currentShoulderOffset;
        private float shoulderVelocity;
        private float currentPivotHeight;
        private float heightVelocity;
        private float fpsBlendFactor;
        private float externalScopeBlend;
        private float targetAimFovOverride = -1f;
        private float currentFov = 62f;
        private bool aimHeld;
        private bool isLocallyOwned;
        private int originalCullingMask = -1;
        private int localBodyLayer = -1;
        private int fpsViewLayer = -1;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Camera PlayerCamera => playerCamera;
        public CameraPerspectiveMode PerspectiveMode => perspectiveMode;
        public bool IsFirstPerson => perspectiveMode == CameraPerspectiveMode.FirstPerson;
        public FirstPersonViewRig FirstPersonRig => firstPersonRig;

        public event Action<CameraPerspectiveMode> PerspectiveChanged;

        private void Awake()
        {
            if (motor == null)
                motor = GetComponent<CharacterMotor>();
            if (firstPersonRig == null)
                firstPersonRig = GetComponentInChildren<FirstPersonViewRig>(true);

            ApplyMovementSettings();
            if (followTarget == null)
                followTarget = transform;

            localBodyLayer = LayerMask.NameToLayer(localBodyLayerName);
            fpsViewLayer = LayerMask.NameToLayer(fpsViewLayerName);

            if (playerCamera != null)
            {
                originalCullingMask = playerCamera.cullingMask;
                currentFov = IsFirstPerson ? fpsDefaultFov : tpsDefaultFov;
                playerCamera.fieldOfView = currentFov;
            }

            currentDistance = IsFirstPerson ? 0f : followDistance;
            currentPivotHeight = IsFirstPerson ? fpsStandingHeight : followHeight;
            fpsBlendFactor = IsFirstPerson ? 1f : 0f;
            yaw = transform.eulerAngles.y;
            ApplyPerspectiveCulling();
        }

        public void ApplyLook(Vector2 lookDelta, bool aiming)
        {
            aimHeld = aiming;
            float effectiveSensitivity = aiming ? sensitivity * aimSensitivityMultiplier : sensitivity;
            yaw += lookDelta.x * effectiveSensitivity;
            float verticalDirection = invertVertical ? 1f : -1f;
            pitch += lookDelta.y * effectiveSensitivity * verticalDirection;
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
        }

        public void TogglePerspective()
        {
            SetPerspective(IsFirstPerson ? CameraPerspectiveMode.ThirdPerson : CameraPerspectiveMode.FirstPerson);
        }

        public void SetPerspective(CameraPerspectiveMode mode)
        {
            if (perspectiveMode == mode)
                return;

            perspectiveMode = mode;
            ApplyPerspectiveCulling();
            PerspectiveChanged?.Invoke(perspectiveMode);
        }

        public void AddRecoil(float verticalDegrees, float horizontalDegrees)
        {
            recoilPitchOffset -= verticalDegrees;
            recoilYawOffset += horizontalDegrees;
            pitch = Mathf.Clamp(pitch - verticalDegrees * 0.45f, minimumPitch, maximumPitch);
            yaw += horizontalDegrees * 0.45f;
        }

        public void SetAimFovOverride(float fov)
        {
            targetAimFovOverride = fov;
        }

        public void SetSensitivity(float baseSensitivity, float adsMultiplier, bool invertY)
        {
            sensitivity = Mathf.Max(0.01f, baseSensitivity);
            aimSensitivityMultiplier = Mathf.Clamp(adsMultiplier, 0.1f, 2f);
            invertVertical = invertY;
        }

        public void SetCursorOwnership(bool locallyOwned)
        {
            isLocallyOwned = locallyOwned;
            if (playerCamera != null)
                playerCamera.enabled = locallyOwned;
            if (playerAudioListener != null)
                playerAudioListener.enabled = locallyOwned;
            ApplyPerspectiveCulling();
        }

        public void Follow()
        {
            if (cameraPivot == null || playerCamera == null || followTarget == null)
                return;

            float dt = Time.deltaTime;
            recoilPitchOffset = Mathf.Lerp(recoilPitchOffset, 0f, 14f * dt);
            recoilYawOffset = Mathf.Lerp(recoilYawOffset, 0f, 14f * dt);

            float targetBlend = Mathf.Max(IsFirstPerson ? 1f : 0f, externalScopeBlend);
            fpsBlendFactor = perspectiveBlendDuration <= 0.001f
                ? targetBlend
                : Mathf.MoveTowards(fpsBlendFactor, targetBlend, dt / perspectiveBlendDuration);

            float targetHeight = ResolveTargetPivotHeight();
            currentPivotHeight = Mathf.SmoothDamp(currentPivotHeight, targetHeight, ref heightVelocity, 0.08f);

            Quaternion lookRotation = Quaternion.Euler(
                Mathf.Clamp(pitch + recoilPitchOffset, -85f, 85f),
                yaw + recoilYawOffset,
                0f);

            cameraPivot.position = followTarget.position + Vector3.up * currentPivotHeight;
            cameraPivot.rotation = lookRotation;

            bool sprinting = motor != null && motor.HorizontalSpeed > 4.6f && !aimHeld && !motor.IsCrouched && !motor.IsProne;
            float baseTpsDistance = aimHeld ? aimDistance : (followDistance + (sprinting ? sprintExtraDistance : 0f));
            float requestedDistance = Mathf.Lerp(baseTpsDistance, 0f, fpsBlendFactor);

            float baseShoulder = aimHeld ? aimShoulderOffset : defaultShoulderOffset;
            float targetShoulder = Mathf.Lerp(baseShoulder, 0f, fpsBlendFactor);
            currentShoulderOffset = Mathf.SmoothDamp(currentShoulderOffset, targetShoulder, ref shoulderVelocity, positionSmoothTime);

            Vector3 origin = cameraPivot.position + cameraPivot.right * currentShoulderOffset;
            Vector3 castDirection = -cameraPivot.forward;
            float safeDistance = requestedDistance;

            if (requestedDistance > 0.05f)
            {
                int hitCount = Physics.SphereCastNonAlloc(
                    origin,
                    collisionRadius,
                    castDirection,
                    cameraHits,
                    requestedDistance,
                    collisionMask,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hitCount; i++)
                {
                    Transform hitTransform = cameraHits[i].transform;
                    if (hitTransform == transform || hitTransform.IsChildOf(transform))
                        continue;

                    safeDistance = Mathf.Min(safeDistance, Mathf.Max(0.15f, cameraHits[i].distance - collisionPadding));
                }
            }

            if (safeDistance < currentDistance)
            {
                currentDistance = safeDistance;
                distanceVelocity = 0f;
            }
            else
            {
                currentDistance = Mathf.SmoothDamp(currentDistance, safeDistance, ref distanceVelocity, positionSmoothTime);
            }

            Vector3 camPosition = origin + castDirection * currentDistance;
            if (fpsBlendFactor > 0.9f)
                camPosition += cameraPivot.forward * 0.06f;

            playerCamera.transform.SetPositionAndRotation(camPosition, lookRotation);

            float baseFov = IsFirstPerson ? fpsDefaultFov : tpsDefaultFov;
            float desiredFov = aimHeld && targetAimFovOverride > 0f
                ? targetAimFovOverride
                : (aimHeld ? baseFov - 12f : baseFov + (sprinting ? sprintFovBoost : 0f));
            currentFov = Mathf.MoveTowards(currentFov, desiredFov, dt * 160f);
            playerCamera.fieldOfView = currentFov;
        }

        public void Configure(Transform target, Transform pivot, Camera cameraComponent, AudioListener audioListener)
        {
            followTarget = target;
            cameraPivot = pivot;
            playerCamera = cameraComponent;
            playerAudioListener = audioListener;
            if (playerCamera != null)
                originalCullingMask = playerCamera.cullingMask;
            ApplyMovementSettings();
            currentDistance = IsFirstPerson ? 0f : followDistance;
            currentPivotHeight = IsFirstPerson ? fpsStandingHeight : followHeight;
            ApplyPerspectiveCulling();
        }

        public void ApplyMovementSettings()
        {
            if (movementSettings == null)
                return;

            sensitivity = movementSettings.MouseSensitivity;
            minimumPitch = movementSettings.CameraMinimumPitch;
            maximumPitch = movementSettings.CameraMaximumPitch;
            followDistance = movementSettings.CameraFollowDistance;
            aimDistance = movementSettings.CameraAimDistance;
            followHeight = movementSettings.CameraFollowHeight;
            aimShoulderOffset = movementSettings.CameraAimShoulderOffset;
            fpsStandingHeight = movementSettings.FpsCameraHeight;
            fpsCrouchHeight = movementSettings.FpsCrouchCameraHeight;
            fpsProneHeight = movementSettings.FpsProneCameraHeight;
            fpsDefaultFov = movementSettings.FpsFieldOfView;
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
        }

        public void SetScopeBlend(float blend)
        {
            bool wasScoped = externalScopeBlend >= 0.78f;
            externalScopeBlend = Mathf.Clamp01(blend);
            bool isScoped = externalScopeBlend >= 0.78f;
            if (wasScoped != isScoped)
                ApplyPerspectiveCulling();
        }

        private float ResolveTargetPivotHeight()
        {
            if (motor == null)
                return Mathf.Lerp(followHeight, fpsStandingHeight, fpsBlendFactor);

            float tpsH = motor.Stance switch
            {
                CharacterStance.Prone => proneHeight,
                CharacterStance.Crouching => crouchHeight,
                _ => followHeight
            };
            float fpsH = motor.Stance switch
            {
                CharacterStance.Prone => fpsProneHeight,
                CharacterStance.Crouching => fpsCrouchHeight,
                _ => fpsStandingHeight
            };
            return Mathf.Lerp(tpsH, fpsH, fpsBlendFactor);
        }

        private void ApplyPerspectiveCulling()
        {
            if (playerCamera != null && originalCullingMask != -1)
            {
                bool showFpsArms = IsFirstPerson && isLocallyOwned;
                bool hideLocalBody = (IsFirstPerson || externalScopeBlend >= 0.78f) && isLocallyOwned;

                int mask = originalCullingMask;
                if (hideLocalBody && localBodyLayer >= 0)
                    mask &= ~(1 << localBodyLayer);
                else if (localBodyLayer >= 0)
                    mask |= 1 << localBodyLayer;

                if (fpsViewLayer >= 0)
                {
                    if (showFpsArms) mask |= 1 << fpsViewLayer;
                    else mask &= ~(1 << fpsViewLayer);
                }

                playerCamera.cullingMask = mask;
            }

            if (firstPersonRig != null)
                firstPersonRig.SetFirstPersonActive(IsFirstPerson && isLocallyOwned);
        }
    }
}
