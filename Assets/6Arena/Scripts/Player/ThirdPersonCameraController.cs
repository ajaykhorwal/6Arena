using UnityEngine;
using SixArena.Movement;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class ThirdPersonCameraController : MonoBehaviour
    {
        private const int CameraHitCapacity = 16;

        [SerializeField] private Transform followTarget;
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener playerAudioListener;
        [SerializeField] private CharacterMovementSettings movementSettings;
        [SerializeField, Min(0.01f)] private float sensitivity = 0.12f;
        [SerializeField] private bool invertVertical;
        [SerializeField, Range(-80f, 0f)] private float minimumPitch = -35f;
        [SerializeField, Range(0f, 89f)] private float maximumPitch = 70f;
        [SerializeField, Min(0.1f)] private float followDistance = 4.1f;
        [SerializeField, Min(0.1f)] private float aimDistance = 2.45f;
        [SerializeField, Min(0f)] private float followHeight = 1.55f;
        [SerializeField, Min(0f)] private float aimShoulderOffset = 0.42f;
        [SerializeField, Min(0f)] private float collisionRadius = 0.22f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.12f;
        [SerializeField, Min(0.01f)] private float positionSmoothTime = 0.06f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private readonly RaycastHit[] cameraHits = new RaycastHit[CameraHitCapacity];
        private float yaw;
        private float pitch = 12f;
        private float currentDistance;
        private float distanceVelocity;
        private bool aimHeld;

        public float Yaw => yaw;
        public Camera PlayerCamera => playerCamera;

        private void Awake()
        {
            ApplyMovementSettings();
            if (followTarget == null)
                followTarget = transform;
            if (playerCamera != null)
                currentDistance = followDistance;
            yaw = transform.eulerAngles.y;
        }

        public void ApplyLook(Vector2 lookDelta, bool aiming)
        {
            aimHeld = aiming;
            yaw += lookDelta.x * sensitivity;
            float verticalDirection = invertVertical ? 1f : -1f;
            pitch += lookDelta.y * sensitivity * verticalDirection;
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
        }

        public void SetCursorOwnership(bool locallyOwned)
        {
            if (playerCamera != null)
                playerCamera.enabled = locallyOwned;
            if (playerAudioListener != null)
                playerAudioListener.enabled = locallyOwned;
        }

        public void Follow()
        {
            if (cameraPivot == null || playerCamera == null || followTarget == null)
                return;

            cameraPivot.position = followTarget.position + Vector3.up * followHeight;
            cameraPivot.rotation = Quaternion.Euler(pitch, yaw, 0f);

            float requestedDistance = aimHeld ? aimDistance : followDistance;
            Vector3 shoulderOffset = aimHeld
                ? cameraPivot.right * aimShoulderOffset
                : Vector3.zero;
            Vector3 origin = cameraPivot.position + shoulderOffset;
            Vector3 castDirection = -cameraPivot.forward;
            float safeDistance = requestedDistance;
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

                safeDistance = Mathf.Min(safeDistance, Mathf.Max(0.2f, cameraHits[i].distance - collisionPadding));
            }

            if (safeDistance < currentDistance)
            {
                currentDistance = safeDistance;
                distanceVelocity = 0f;
            }
            else
            {
                currentDistance = Mathf.SmoothDamp(
                    currentDistance,
                    safeDistance,
                    ref distanceVelocity,
                    positionSmoothTime);
            }

            playerCamera.transform.SetPositionAndRotation(
                origin + castDirection * currentDistance,
                cameraPivot.rotation);
        }

        public void Configure(Transform target, Transform pivot, Camera cameraComponent, AudioListener audioListener)
        {
            followTarget = target;
            cameraPivot = pivot;
            playerCamera = cameraComponent;
            playerAudioListener = audioListener;
            ApplyMovementSettings();
            currentDistance = followDistance;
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
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
        }
    }
}
