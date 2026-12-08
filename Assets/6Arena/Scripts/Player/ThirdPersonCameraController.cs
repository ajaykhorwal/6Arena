using System;
using System.Collections.Generic;
using SixArena.Core;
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
        [SerializeField, Min(0f)] private float defaultShoulderOffset = 0.25f;
        [SerializeField, Min(0f)] private float aimShoulderOffset = 0.42f;
        [SerializeField, Min(0f)] private float collisionRadius = 0.22f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.12f;
        [SerializeField, Min(0.01f)] private float positionSmoothTime = 0.06f;
        [SerializeField] private LayerMask collisionMask = ~0;

        [Header("First Person Framing")]
        [SerializeField, Min(0.2f)] private float fpsStandingHeight = 1.62f;
        [SerializeField, Range(50f, 105f)] private float fpsDefaultFov = 72f;
        [SerializeField, Range(40f, 95f)] private float tpsDefaultFov = 62f;
        [SerializeField, Min(0f)] private float sprintFovBoost = 6f;

        private readonly RaycastHit[] cameraHits = new RaycastHit[CameraHitCapacity];
        private readonly List<Renderer> localBodyRenderers = new List<Renderer>();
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
        private float damageRollOffset;
        private bool aimHeld;
        private bool isLocallyOwned;
        private bool hasCapturedOriginalMask;
        private bool viewmodelSuppressed;
        private bool lastAppliedHideBody;
        private bool lastAppliedFpsViewmodel;
        private int lastScannedChildCount = -1;
        private int originalCullingMask = -1;
        private int localBodyLayer = -1;
        private int fpsViewLayer = -1;
        private int hitboxLayer = -1;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Camera PlayerCamera => playerCamera;
        public CameraPerspectiveMode PerspectiveMode => perspectiveMode;
        public bool IsFirstPerson => perspectiveMode == CameraPerspectiveMode.FirstPerson;
        public bool ShouldUseFirstPersonViewmodel => isLocallyOwned && !viewmodelSuppressed && (IsFirstPerson || externalScopeBlend >= 0.18f);
        public bool ShouldHideLocalBody => isLocallyOwned && (IsFirstPerson || fpsBlendFactor > 0.12f || externalScopeBlend > 0.12f || currentDistance < 0.85f);
        public FirstPersonViewRig FirstPersonRig => firstPersonRig;

        public event Action<CameraPerspectiveMode> PerspectiveChanged;
        public event Action<bool> ViewmodelModeChanged;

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
            hitboxLayer = LayerMask.NameToLayer(GameConstants.LayerHitbox);

            if (playerCamera != null)
            {
                if (!hasCapturedOriginalMask)
                {
                    originalCullingMask = playerCamera.cullingMask;
                    hasCapturedOriginalMask = true;
                }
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

        public void SetYaw(float yawDegrees)
        {
            yaw = yawDegrees;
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

        public void TriggerDamageFlinch(float damageAmount)
        {
            float scale = Mathf.Clamp(damageAmount / 20f, 0.35f, 1.4f);
            recoilPitchOffset -= 1.8f * scale;
            recoilYawOffset += UnityEngine.Random.Range(-1.4f, 1.4f) * scale;
            damageRollOffset = (UnityEngine.Random.value > 0.5f ? 1f : -1f) * 3.2f * scale;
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
            if (locallyOwned)
            {
                EnsureFirstPersonRig();
                RefreshLocalBodyRenderers(forceRescan: true);
            }
            ApplyPerspectiveCulling();
        }

        public void SetViewmodelSuppressed(bool suppressed)
        {
            if (viewmodelSuppressed == suppressed)
                return;
            viewmodelSuppressed = suppressed;
            ApplyPerspectiveCulling();
        }

        public void NotifyBodyRenderersChanged()
        {
            if (!isLocallyOwned)
                return;
            RefreshLocalBodyRenderers(forceRescan: true);
            ApplyPerspectiveCulling();
        }

        public Transform EnsureFirstPersonRig()
        {
            if (firstPersonRig == null)
                firstPersonRig = GetComponentInChildren<FirstPersonViewRig>(true);

            if (firstPersonRig == null && playerCamera != null)
            {
                Transform rigTransform = playerCamera.transform.Find("FirstPersonRig");
                if (rigTransform == null)
                {
                    rigTransform = new GameObject("FirstPersonRig").transform;
                    rigTransform.SetParent(playerCamera.transform, false);
                }
                firstPersonRig = rigTransform.gameObject.GetComponent<FirstPersonViewRig>();
                if (firstPersonRig == null)
                    firstPersonRig = rigTransform.gameObject.AddComponent<FirstPersonViewRig>();
            }

            if (firstPersonRig != null && firstPersonRig.WeaponAnchor == null)
            {
                Transform anchor = firstPersonRig.transform.Find("WeaponAnchor");
                if (anchor == null)
                {
                    anchor = new GameObject("WeaponAnchor").transform;
                    anchor.SetParent(firstPersonRig.transform, false);
                }
                if (fpsViewLayer < 0)
                    fpsViewLayer = LayerMask.NameToLayer(fpsViewLayerName);
                if (fpsViewLayer >= 0)
                    anchor.gameObject.layer = fpsViewLayer;
                firstPersonRig.Configure(anchor, null);
            }

            return firstPersonRig != null ? firstPersonRig.WeaponAnchor : null;
        }

        public void Follow()
        {
            if (cameraPivot == null || playerCamera == null || followTarget == null)
                return;

            float dt = Time.deltaTime;
            recoilPitchOffset = Mathf.Lerp(recoilPitchOffset, 0f, 14f * dt);
            recoilYawOffset = Mathf.Lerp(recoilYawOffset, 0f, 14f * dt);
            damageRollOffset = Mathf.Lerp(damageRollOffset, 0f, 12f * dt);

            float targetBlend = Mathf.Max(IsFirstPerson ? 1f : 0f, externalScopeBlend);
            fpsBlendFactor = perspectiveBlendDuration <= 0.001f
                ? targetBlend
                : Mathf.MoveTowards(fpsBlendFactor, targetBlend, dt / perspectiveBlendDuration);

            float targetHeight = ResolveTargetPivotHeight();
            currentPivotHeight = Mathf.SmoothDamp(currentPivotHeight, targetHeight, ref heightVelocity, 0.08f);

            Quaternion lookRotation = Quaternion.Euler(
                Mathf.Clamp(pitch + recoilPitchOffset, -85f, 85f),
                yaw + recoilYawOffset,
                damageRollOffset);

            cameraPivot.position = followTarget.position + Vector3.up * currentPivotHeight;
            cameraPivot.rotation = lookRotation;

            bool sprinting = motor != null && motor.HorizontalSpeed > 4.6f && !aimHeld && !motor.IsCrouched && !motor.IsProne;
            float baseTpsDistance = aimHeld ? aimDistance : (followDistance + (sprinting ? sprintExtraDistance : 0f));
            float requestedDistance = Mathf.Lerp(baseTpsDistance, 0f, fpsBlendFactor);

            float baseShoulder = aimHeld ? aimShoulderOffset : defaultShoulderOffset;
            float targetShoulder = Mathf.Lerp(baseShoulder, 0f, fpsBlendFactor);
            currentShoulderOffset = Mathf.SmoothDamp(currentShoulderOffset, targetShoulder, ref shoulderVelocity, positionSmoothTime);

            Vector3 baseOrigin = cameraPivot.position;
            float safeShoulder = currentShoulderOffset;
            if (Mathf.Abs(currentShoulderOffset) > 0.02f)
            {
                Vector3 sDir = cameraPivot.right * Mathf.Sign(currentShoulderOffset);
                float sDist = Mathf.Abs(currentShoulderOffset);
                int sHits = Physics.SphereCastNonAlloc(baseOrigin, collisionRadius * 0.65f, sDir, cameraHits, sDist, collisionMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < sHits; i++)
                {
                    Transform ht = cameraHits[i].transform;
                    if (ht == transform || ht.IsChildOf(transform))
                        continue;
                    sDist = Mathf.Min(sDist, Mathf.Max(0f, cameraHits[i].distance - collisionPadding * 0.5f));
                }
                safeShoulder = sDist * Mathf.Sign(currentShoulderOffset);
            }

            Vector3 origin = baseOrigin + cameraPivot.right * safeShoulder;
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

            if (ShouldHideLocalBody != lastAppliedHideBody ||
                ShouldUseFirstPersonViewmodel != lastAppliedFpsViewmodel ||
                transform.childCount != lastScannedChildCount)
            {
                ApplyPerspectiveCulling();
            }
        }

        public void Configure(Transform target, Transform pivot, Camera cameraComponent, AudioListener audioListener)
        {
            followTarget = target;
            cameraPivot = pivot;
            playerCamera = cameraComponent;
            playerAudioListener = audioListener;
            if (playerCamera != null && !hasCapturedOriginalMask)
            {
                originalCullingMask = playerCamera.cullingMask;
                hasCapturedOriginalMask = true;
            }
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
            fpsDefaultFov = movementSettings.FpsFieldOfView;
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
        }

        public void SetScopeBlend(float blend)
        {
            float next = Mathf.Clamp01(blend);
            if (Mathf.Approximately(externalScopeBlend, next))
                return;
            externalScopeBlend = next;
            if (ShouldHideLocalBody != lastAppliedHideBody || ShouldUseFirstPersonViewmodel != lastAppliedFpsViewmodel)
                ApplyPerspectiveCulling();
        }

        private float ResolveTargetPivotHeight()
        {
            return Mathf.Lerp(followHeight, fpsStandingHeight, fpsBlendFactor);
        }

        private void RefreshLocalBodyRenderers(bool forceRescan)
        {
            if (!isLocallyOwned)
                return;
            if (!forceRescan && transform.childCount == lastScannedChildCount)
                return;

            lastScannedChildCount = transform.childCount;
            localBodyRenderers.Clear();

            if (localBodyLayer < 0)
                localBodyLayer = LayerMask.NameToLayer(localBodyLayerName);
            if (fpsViewLayer < 0)
                fpsViewLayer = LayerMask.NameToLayer(fpsViewLayerName);
            if (hitboxLayer < 0)
                hitboxLayer = LayerMask.NameToLayer(GameConstants.LayerHitbox);

            Transform fpsRoot = firstPersonRig != null ? firstPersonRig.transform : null;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null)
                    continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer)
                    continue;
                if (fpsRoot != null && r.transform.IsChildOf(fpsRoot))
                    continue;
                if (r.GetComponentInParent<FirstPersonViewRig>(true) != null)
                    continue;
                if (hitboxLayer >= 0 && r.gameObject.layer == hitboxLayer)
                    continue;

                localBodyRenderers.Add(r);
                if (localBodyLayer >= 0 && r.gameObject.layer != localBodyLayer)
                    r.gameObject.layer = localBodyLayer;
            }
        }

        private void ApplyPerspectiveCulling()
        {
            if (isLocallyOwned)
                RefreshLocalBodyRenderers(forceRescan: false);

            bool showFpsViewmodel = ShouldUseFirstPersonViewmodel;
            bool hideLocalBody = ShouldHideLocalBody;
            bool prevFpsViewmodel = lastAppliedFpsViewmodel;
            lastAppliedHideBody = hideLocalBody;
            lastAppliedFpsViewmodel = showFpsViewmodel;

            if (localBodyLayer < 0)
                localBodyLayer = LayerMask.NameToLayer(localBodyLayerName);
            if (fpsViewLayer < 0)
                fpsViewLayer = LayerMask.NameToLayer(fpsViewLayerName);

            if (playerCamera != null && hasCapturedOriginalMask)
            {
                int mask = originalCullingMask;
                if (hideLocalBody && localBodyLayer >= 0)
                    mask &= ~(1 << localBodyLayer);
                else if (localBodyLayer >= 0)
                    mask |= 1 << localBodyLayer;

                if (fpsViewLayer >= 0)
                {
                    if (showFpsViewmodel) mask |= 1 << fpsViewLayer;
                    else mask &= ~(1 << fpsViewLayer);
                }

                playerCamera.cullingMask = mask;
                if (isLocallyOwned)
                    playerCamera.nearClipPlane = showFpsViewmodel ? 0.04f : 0.06f;
            }

            // Fallback visibility guard only when LocalPlayerModel layer does not exist in test/runtime setup
            if (isLocallyOwned && localBodyLayer < 0)
            {
                for (int i = 0; i < localBodyRenderers.Count; i++)
                {
                    if (localBodyRenderers[i] != null)
                        localBodyRenderers[i].enabled = !hideLocalBody;
                }
            }

            if (firstPersonRig != null)
                firstPersonRig.SetFirstPersonActive(showFpsViewmodel);

            if (prevFpsViewmodel != showFpsViewmodel)
                ViewmodelModeChanged?.Invoke(showFpsViewmodel);
        }
    }
}
