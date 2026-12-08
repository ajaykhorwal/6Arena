using SixArena.Multiplayer;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Player
{
    /// <summary>
    /// Handles proximity interaction (F key) for server-validated loot pickup,
    /// reviving knocked-down players, and entering/exiting vehicles.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInteractionController : NetworkBehaviour
    {
        private const float ReviveDurationSeconds = 3f;
        [SerializeField, Min(1f)] private float interactRadius = 3.2f;
        [SerializeField] private LayerMask interactMask = ~0;
        [SerializeField] private PlayerInventoryController inventory;
        [SerializeField] private CharacterAnimationDriver animationDriver;

        private readonly Collider[] overlapBuffer = new Collider[24];
        private WorldLootPickup nearestLoot;
        private CharacterHealth nearestKnockedPlayer;
        private VehicleController nearestVehicle;
        private VehicleController occupiedVehicle;
        private float nextScanTime;
        private CharacterHealth revivingTarget;
        private float reviveProgress;

        public string CurrentPrompt { get; private set; } = string.Empty;

        private void Awake()
        {
            if (inventory == null) inventory = GetComponent<PlayerInventoryController>();
            if (animationDriver == null) animationDriver = GetComponent<CharacterAnimationDriver>();
        }

        private void Update()
        {
            if (IsSpawned && !IsOwner)
                return;

            if (Time.time < nextScanTime)
                return;
            nextScanTime = Time.time + 0.12f;

            ScanTargets();
        }

        public void TryInteract()
        {
            if (occupiedVehicle != null)
            {
                if (NetworkObject != null)
                    occupiedVehicle.RequestExitVehicleRpc(NetworkObject);
                occupiedVehicle = null;
                CurrentPrompt = string.Empty;
                return;
            }

            if (nearestKnockedPlayer != null)
            {
                CurrentPrompt = "Hold [F] to revive (3s)";
                return;
            }

            if (nearestLoot != null)
            {
                animationDriver?.TriggerAction(CharacterAnimAction.LootPickup);
                if (IsSpawned && NetworkObject != null)
                    nearestLoot.RequestCollectRpc(NetworkObject);
                else if (inventory != null && nearestLoot.LootItem != null && inventory.TryAddItemServer(nearestLoot.LootItem, nearestLoot.Quantity))
                    Destroy(nearestLoot.gameObject);
                return;
            }

            if (nearestVehicle != null && NetworkObject != null)
            {
                nearestVehicle.RequestEnterVehicleRpc(NetworkObject);
                occupiedVehicle = nearestVehicle;
            }
        }

        public void UpdateRevive(bool interactHeld, float deltaTime)
        {
            if (!interactHeld || nearestKnockedPlayer == null || !CanReviveTarget(nearestKnockedPlayer))
            {
                revivingTarget = null;
                reviveProgress = 0f;
                return;
            }

            if (revivingTarget != nearestKnockedPlayer)
            {
                revivingTarget = nearestKnockedPlayer;
                reviveProgress = 0f;
            }

            reviveProgress += Mathf.Max(0f, deltaTime);
            if (reviveProgress < ReviveDurationSeconds)
            {
                CurrentPrompt = $"Reviving... {Mathf.CeilToInt(ReviveDurationSeconds - reviveProgress)}s";
                return;
            }

            CharacterHealth target = revivingTarget;
            revivingTarget = null;
            reviveProgress = 0f;
            animationDriver?.TriggerAction(CharacterAnimAction.Revive);
            if (IsSpawned)
            {
                NetworkObject targetNet = target != null ? target.GetComponent<NetworkObject>() : null;
                if (targetNet != null)
                    RequestRevivePlayerRpc(targetNet);
            }
            else if (target != null)
            {
                target.Revive();
            }
        }

        [Rpc(SendTo.Server)]
        private void RequestRevivePlayerRpc(NetworkObjectReference targetRef)
        {
            if (!targetRef.TryGet(out NetworkObject targetObj))
                return;

            if (Vector3.Distance(transform.position, targetObj.transform.position) > interactRadius + 1f)
                return;

            CharacterHealth targetHealth = targetObj.GetComponent<CharacterHealth>();
            if (targetHealth != null && targetHealth.IsKnockedDown && !targetHealth.IsDead && CanReviveTarget(targetHealth))
                targetHealth.Revive();
        }

        private bool CanReviveTarget(CharacterHealth targetHealth)
        {
            MatchManager match = MatchManager.Instance;
            if (match == null || (match.CurrentMatchMode != SixArena.Core.MatchMode.BattleRoyaleDuo &&
                                  match.CurrentMatchMode != SixArena.Core.MatchMode.BattleRoyaleSquad))
                return false;

            PlayerNetworkController reviver = GetComponent<PlayerNetworkController>();
            PlayerNetworkController target = targetHealth != null ? targetHealth.GetComponent<PlayerNetworkController>() : null;
            return reviver != null && target != null && reviver.NetTeamId.Value == target.NetTeamId.Value;
        }

        private void ScanTargets()
        {
            if (occupiedVehicle != null)
            {
                CurrentPrompt = "[F] Exit Vehicle";
                return;
            }

            nearestLoot = null;
            nearestKnockedPlayer = null;
            nearestVehicle = null;
            CurrentPrompt = string.Empty;
            if (revivingTarget != null && (!revivingTarget.IsKnockedDown || revivingTarget.IsDead))
            {
                revivingTarget = null;
                reviveProgress = 0f;
            }

            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.9f, interactRadius, overlapBuffer, interactMask, QueryTriggerInteraction.Collide);
            float bestDist = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider col = overlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                    continue;

                float dist = Vector3.Distance(transform.position, col.transform.position);
                if (dist >= bestDist)
                    continue;

                CharacterHealth knocked = col.GetComponentInParent<CharacterHealth>();
                if (knocked != null && knocked.IsKnockedDown && !knocked.IsDead)
                {
                    if (!CanReviveTarget(knocked))
                        continue;
                    bestDist = dist;
                    nearestKnockedPlayer = knocked;
                    nearestLoot = null;
                    nearestVehicle = null;
                    CurrentPrompt = "Hold [F] to revive (3s)";
                    continue;
                }

                WorldLootPickup loot = col.GetComponentInParent<WorldLootPickup>();
                if (loot != null && !loot.NetCollected.Value && loot.LootItem != null)
                {
                    bestDist = dist;
                    nearestLoot = loot;
                    nearestKnockedPlayer = null;
                    nearestVehicle = null;
                    CurrentPrompt = $"[F] Pick up {loot.LootItem.displayName}";
                    continue;
                }

                VehicleController vehicle = col.GetComponentInParent<VehicleController>();
                if (vehicle != null && !vehicle.NetIsDestroyed.Value)
                {
                    bestDist = dist;
                    nearestVehicle = vehicle;
                    nearestLoot = null;
                    nearestKnockedPlayer = null;
                    CurrentPrompt = "[F] Enter Vehicle";
                }
            }
        }
    }
}
