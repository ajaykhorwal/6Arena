using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SixArena.Player
{
    /// <summary>
    /// Activates when the local player is eliminated, allowing smooth third-person spectating
    /// of remaining alive players (Left Click / Space to cycle targets).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpectatorController : MonoBehaviour
    {
        [SerializeField] private CharacterHealth health;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private float followDistance = 4.6f;
        [SerializeField] private float followHeight = 1.65f;

        private readonly List<Transform> aliveTargets = new List<Transform>();
        private int targetIndex;
        private float yaw;
        private float pitch = 15f;
        private bool spectating;

        private void Awake()
        {
            if (health == null) health = GetComponent<CharacterHealth>();
            if (cameraController == null) cameraController = GetComponent<ThirdPersonCameraController>();
        }

        private void OnEnable()
        {
            if (health != null)
            {
                health.Died += BeginSpectating;
                health.Respawned += StopSpectating;
            }
        }

        private void OnDisable()
        {
            if (health != null)
            {
                health.Died -= BeginSpectating;
                health.Respawned -= StopSpectating;
            }
        }

        private void BeginSpectating()
        {
            if (cameraController == null || cameraController.PlayerCamera == null || !cameraController.PlayerCamera.enabled)
                return;

            spectating = true;
            RefreshTargets();
        }

        private void StopSpectating()
        {
            spectating = false;
        }

        private void LateUpdate()
        {
            if (!spectating || cameraController == null || cameraController.PlayerCamera == null)
                return;

            if (Mouse.current != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                yaw += delta.x * 0.14f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.14f, -30f, 65f);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                    CycleNextTarget();
            }

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                CycleNextTarget();

            if (aliveTargets.Count == 0 || targetIndex >= aliveTargets.Count || aliveTargets[targetIndex] == null)
            {
                RefreshTargets();
                if (aliveTargets.Count == 0)
                    return;
            }

            Transform target = aliveTargets[targetIndex];
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 focus = target.position + Vector3.up * followHeight;
            cameraController.PlayerCamera.transform.SetPositionAndRotation(focus - rot * Vector3.forward * followDistance, rot);
        }

        public void CycleNextTarget()
        {
            RefreshTargets();
            if (aliveTargets.Count == 0)
                return;
            targetIndex = (targetIndex + 1) % aliveTargets.Count;
        }

        private void RefreshTargets()
        {
            aliveTargets.Clear();
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient)
            {
                foreach (NetworkClient c in NetworkManager.Singleton.ConnectedClientsList)
                {
                    if (c.PlayerObject == null) continue;
                    CharacterHealth ch = c.PlayerObject.GetComponent<CharacterHealth>();
                    if (ch != null && !ch.IsDead)
                        aliveTargets.Add(c.PlayerObject.transform);
                }
            }
            else
            {
                foreach (CharacterHealth ch in FindObjectsByType<CharacterHealth>(FindObjectsSortMode.None))
                {
                    if (!ch.IsDead && ch != health)
                        aliveTargets.Add(ch.transform);
                }
            }
        }
    }
}
