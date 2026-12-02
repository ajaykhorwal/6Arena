using SixArena.Combat;
using SixArena.Core;
using SixArena.Multiplayer;
using SixArena.Movement;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterRespawnController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float respawnDelaySeconds = 5f;
        [SerializeField] private CharacterHealth health;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private WeaponController weaponController;

        private float respawnAt;
        private bool respawnPending;

        private void Awake()
        {
            if (health == null)
                health = GetComponent<CharacterHealth>();
            if (motor == null)
                motor = GetComponent<CharacterMotor>();
            if (weaponController == null)
                weaponController = GetComponent<WeaponController>();
        }

        private void OnEnable()
        {
            if (health != null)
                health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (health != null)
                health.Died -= OnDied;
            respawnPending = false;
        }

        private void Update()
        {
            if (!respawnPending || Time.time < respawnAt)
                return;

            respawnPending = false;
            RespawnAtSpawnPoint();
        }

        private void OnDied()
        {
            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager != null && networkManager.IsListening && !networkManager.IsServer)
                return;

            if (respawnPending)
                return;

            respawnPending = true;
            respawnAt = Time.time + respawnDelaySeconds;
        }

        private void RespawnAtSpawnPoint()
        {
            if (health == null || !health.IsDead)
                return;

            GameObject[] spawnPoints = GameObject.FindGameObjectsWithTag(GameConstants.TagSpawnPoint);
            if (spawnPoints.Length == 0)
            {
                Debug.LogError($"[6Arena] Cannot respawn {name}: no objects tagged {GameConstants.TagSpawnPoint} were found.", this);
                return;
            }

            GameObject spawn = spawnPoints[Random.Range(0, spawnPoints.Length)];
            Vector3 position = spawn.transform.position + Vector3.up * 0.25f;
            Quaternion rotation = spawn.transform.rotation;

            PlayerNetworkController networkController = GetComponent<PlayerNetworkController>();
            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager != null && networkManager.IsListening)
            {
                if (!networkManager.IsServer)
                    return;
                if (networkController != null && networkController.IsSpawned)
                {
                    networkController.NetPosition.Value = position;
                    networkController.NetYaw.Value = rotation.eulerAngles.y;
                }
            }

            if (motor != null)
                motor.ResetMotion(position, rotation);
            else
                transform.SetPositionAndRotation(position, rotation);

            weaponController?.InitializeAmmo();
            health.Respawn();
        }
    }
}
