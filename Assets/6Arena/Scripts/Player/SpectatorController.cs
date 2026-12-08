using System.Collections.Generic;
using SixArena.Multiplayer;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SixArena.Player
{
    /// <summary>
    /// Activates when the local player (including the Host) is eliminated while other players
    /// remain alive, allowing smooth third-person spectating of all active players
    /// (Left Click / Space to cycle targets).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpectatorController : MonoBehaviour
    {
        [SerializeField] private CharacterHealth health;
        [SerializeField] private CharacterOwnership ownership;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private float followDistance = 4.6f;
        [SerializeField] private float followHeight = 1.65f;

        private readonly List<PlayerNetworkController> aliveNetworkTargets = new List<PlayerNetworkController>();
        private readonly List<Transform> aliveFallbackTargets = new List<Transform>();
        private int targetIndex;
        private float yaw;
        private float pitch = 15f;
        private bool spectating;

        public bool IsSpectating => spectating;
        public string CurrentTargetName { get; private set; } = string.Empty;

        private void Awake()
        {
            if (health == null) health = GetComponent<CharacterHealth>();
            if (ownership == null) ownership = GetComponent<CharacterOwnership>();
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
            if (ownership != null && !ownership.IsLocallyOwned)
                return;
            if (cameraController == null || cameraController.PlayerCamera == null || !cameraController.PlayerCamera.enabled)
                return;

            spectating = true;
            yaw = cameraController.Yaw;
            RefreshTargets();
        }

        private void StopSpectating()
        {
            spectating = false;
            CurrentTargetName = string.Empty;
        }

        private void LateUpdate()
        {
            if (health != null && !health.IsDead && spectating)
                StopSpectating();
            if (!spectating || cameraController == null || cameraController.PlayerCamera == null)
                return;

            if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                yaw += delta.x * 0.14f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.14f, -30f, 65f);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                    CycleNextTarget();
            }

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                CycleNextTarget();

            Transform target = ResolveCurrentTargetTransform();
            if (target == null)
                return;

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 focus = target.position + Vector3.up * followHeight;
            Vector3 desiredCamPos = focus - rot * Vector3.forward * followDistance;

            if (Physics.Linecast(focus, desiredCamPos, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != target && !hit.transform.IsChildOf(target))
                    desiredCamPos = hit.point + rot * Vector3.forward * 0.25f;
            }

            cameraController.PlayerCamera.transform.SetPositionAndRotation(desiredCamPos, rot);
        }

        public void CycleNextTarget()
        {
            RefreshTargets();
            int count = aliveNetworkTargets.Count > 0 ? aliveNetworkTargets.Count : aliveFallbackTargets.Count;
            if (count == 0)
            {
                CurrentTargetName = string.Empty;
                return;
            }
            targetIndex = (targetIndex + 1) % count;
            UpdateCurrentTargetName();
        }

        private Transform ResolveCurrentTargetTransform()
        {
            if (aliveNetworkTargets.Count > 0)
            {
                if (targetIndex >= aliveNetworkTargets.Count ||
                    aliveNetworkTargets[targetIndex] == null ||
                    aliveNetworkTargets[targetIndex].NetIsDead.Value)
                {
                    RefreshTargets();
                }

                if (aliveNetworkTargets.Count > 0)
                {
                    targetIndex = Mathf.Clamp(targetIndex, 0, aliveNetworkTargets.Count - 1);
                    UpdateCurrentTargetName();
                    return aliveNetworkTargets[targetIndex].transform;
                }
            }

            RefreshTargets();
            if (aliveNetworkTargets.Count > 0)
            {
                targetIndex = Mathf.Clamp(targetIndex, 0, aliveNetworkTargets.Count - 1);
                UpdateCurrentTargetName();
                return aliveNetworkTargets[targetIndex].transform;
            }

            if (aliveFallbackTargets.Count > 0)
            {
                targetIndex = Mathf.Clamp(targetIndex, 0, aliveFallbackTargets.Count - 1);
                if (aliveFallbackTargets[targetIndex] != null)
                    return aliveFallbackTargets[targetIndex];
            }

            return null;
        }

        private void UpdateCurrentTargetName()
        {
            if (aliveNetworkTargets.Count > 0 && targetIndex >= 0 && targetIndex < aliveNetworkTargets.Count && aliveNetworkTargets[targetIndex] != null)
                CurrentTargetName = aliveNetworkTargets[targetIndex].NetPlayerName.Value.ToString();
            else
                CurrentTargetName = string.Empty;
        }

        private void RefreshTargets()
        {
            aliveNetworkTargets.Clear();
            aliveFallbackTargets.Clear();

            var players = PlayerNetworkController.ActivePlayers;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerNetworkController p = players[i];
                if (p == null || p.IsOwner || p.NetIsDead.Value)
                    continue;
                aliveNetworkTargets.Add(p);
            }

            if (aliveNetworkTargets.Count == 0 && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening))
            {
                foreach (CharacterHealth ch in FindObjectsByType<CharacterHealth>(FindObjectsSortMode.None))
                {
                    if (!ch.IsDead && ch != health)
                        aliveFallbackTargets.Add(ch.transform);
                }
            }

            UpdateCurrentTargetName();
        }
    }
}
