using SixArena.Player;
using Unity.Netcode;
using UnityEngine;

namespace SixArena.Multiplayer
{
    /// <summary>
    /// Modular networked vehicle architecture (driver/passenger seats, steering, throttle, braking,
    /// vehicle health & destruction). Attach to any vehicle prefab once 3D vehicle models are added.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleController : NetworkBehaviour
    {
        [Header("Performance")]
        [SerializeField, Min(1f)] private float maxSpeedMetersPerSec = 26f;
        [SerializeField, Min(1f)] private float acceleration = 18f;
        [SerializeField, Min(1f)] private float brakeDeceleration = 28f;
        [SerializeField, Min(1f)] private float turnSpeedDegrees = 85f;
        [SerializeField, Min(10f)] private float maxHealth = 600f;

        [Header("Seats & Audio")]
        [SerializeField] private Transform driverSeat;
        [SerializeField] private Transform[] passengerSeats;
        [SerializeField] private Transform exitPoint;
        [SerializeField] private AudioSource engineAudio;

        public readonly NetworkVariable<float> NetVehicleHealth = new NetworkVariable<float>(600f);
        public readonly NetworkVariable<bool> NetIsDestroyed = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<ulong> NetDriverClientId = new NetworkVariable<ulong>(ulong.MaxValue);

        private Rigidbody rb;
        private Vector2 driveInput;
        private bool braking;

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
                NetVehicleHealth.Value = maxHealth;
        }

        private void FixedUpdate()
        {
            if (!IsServer || NetIsDestroyed.Value || NetDriverClientId.Value == ulong.MaxValue)
                return;

            float targetSpeed = braking ? 0f : driveInput.y * maxSpeedMetersPerSec;
            float rate = braking ? brakeDeceleration : acceleration;
            Vector3 forwardVel = Vector3.Project(rb.linearVelocity, transform.forward);
            Vector3 desiredVel = transform.forward * targetSpeed;
            Vector3 nextVel = Vector3.MoveTowards(forwardVel, desiredVel, rate * Time.fixedDeltaTime);
            rb.linearVelocity = new Vector3(nextVel.x, rb.linearVelocity.y, nextVel.z);

            if (Mathf.Abs(driveInput.x) > 0.05f && nextVel.magnitude > 0.5f)
            {
                float steerSign = driveInput.y >= -0.05f ? 1f : -1f;
                Quaternion deltaRot = Quaternion.Euler(0f, driveInput.x * steerSign * turnSpeedDegrees * Time.fixedDeltaTime, 0f);
                rb.MoveRotation(rb.rotation * deltaRot);
            }
        }

        [Rpc(SendTo.Server)]
        public void RequestEnterVehicleRpc(NetworkObjectReference playerRef, RpcParams rpcParams = default)
        {
            if (NetIsDestroyed.Value || NetDriverClientId.Value != ulong.MaxValue)
                return;
            if (!playerRef.TryGet(out NetworkObject playerObj))
                return;
            if (Vector3.Distance(playerObj.transform.position, transform.position) > 4.5f)
                return;

            NetDriverClientId.Value = rpcParams.Receive.SenderClientId;
            if (driverSeat != null)
                playerObj.transform.SetPositionAndRotation(driverSeat.position, driverSeat.rotation);
        }

        [Rpc(SendTo.Server)]
        public void RequestExitVehicleRpc(NetworkObjectReference playerRef, RpcParams rpcParams = default)
        {
            if (NetDriverClientId.Value != rpcParams.Receive.SenderClientId)
                return;

            NetDriverClientId.Value = ulong.MaxValue;
            driveInput = Vector2.zero;
            braking = true;

            if (playerRef.TryGet(out NetworkObject playerObj) && exitPoint != null)
                playerObj.transform.SetPositionAndRotation(exitPoint.position, exitPoint.rotation);
        }

        [Rpc(SendTo.Server)]
        public void SubmitDriveInputRpc(Vector2 input, bool brake, RpcParams rpcParams = default)
        {
            if (NetDriverClientId.Value != rpcParams.Receive.SenderClientId)
                return;
            driveInput = Vector2.ClampMagnitude(input, 1f);
            braking = brake;
        }

        public void ApplyVehicleDamage(float damage)
        {
            if (!IsServer || NetIsDestroyed.Value || damage <= 0f)
                return;

            NetVehicleHealth.Value = Mathf.Max(0f, NetVehicleHealth.Value - damage);
            if (NetVehicleHealth.Value <= 0f)
            {
                NetIsDestroyed.Value = true;
                NetDriverClientId.Value = ulong.MaxValue;
                driveInput = Vector2.zero;
            }
        }
    }
}
