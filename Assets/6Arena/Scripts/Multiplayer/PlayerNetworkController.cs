using System;
using System.Collections.Generic;
using SixArena.Audio;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SixArena.Multiplayer
{
    public struct NetworkPlayerNameData : INetworkSerializable, IEquatable<NetworkPlayerNameData>
    {
        public string Value;

        public NetworkPlayerNameData(string value)
        {
            Value = string.IsNullOrEmpty(value) ? "Operator" : value;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            string s = Value ?? string.Empty;
            serializer.SerializeValue(ref s);
            Value = s;
        }

        public bool Equals(NetworkPlayerNameData other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is NetworkPlayerNameData other && Equals(other);
        public override int GetHashCode() => Value != null ? Value.GetHashCode() : 0;
        public override string ToString() => Value ?? "Operator";
    }

    /// <summary>
    /// Server-authoritative player NetworkBehaviour coordinating 60 Hz WebSocket real-time state sync,
    /// snapshot interpolation, lag-compensated server hit registration, remote animation sync,
    /// and instant shot/hit/damage feedback across all 6 players.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerNetworkController : NetworkBehaviour
    {
        private struct PoseHistorySample
        {
            public float ServerTime;
            public Vector3 Position;
            public float Yaw;
        }

        private struct RemoteSnapshot
        {
            public float ServerTime;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Yaw;
            public float AimPitch;
            public Vector2 MoveInput;
            public byte StanceFlags;
            public bool JumpTriggered;
        }

        private sealed class VictimHitAccum
        {
            public CharacterHealth Health;
            public PlayerNetworkController NetController;
            public float TotalDamage;
            public HitZone BestZone;
            public Vector3 BestHitPoint;
        }

        public static readonly List<PlayerNetworkController> ActivePlayers = new List<PlayerNetworkController>();

        [Header("Player Components")]
        [SerializeField] private CharacterOwnership ownership;
        [SerializeField] private CharacterInputSource inputSource;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private CharacterAnimationDriver animationDriver;
        [SerializeField] private CharacterHealth health;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private LocalCharacterDriver localDriver;
        [SerializeField] private FirstPersonViewRig firstPersonRig;
        private ParachuteVisual parachuteVisual;

        [Header("Realtime Sync & Lag Compensation")]
        [SerializeField, Range(15f, 60f)] private float networkSendRateHz = 30f;
        [SerializeField, Range(0.015f, 0.12f)] private float remoteInterpolationDelay = 0.045f;
        [SerializeField] private LayerMask serverHitMask = ~0;

        public readonly NetworkVariable<NetworkPlayerNameData> NetPlayerName = new NetworkVariable<NetworkPlayerNameData>(
            new NetworkPlayerNameData("Operator"),
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetCharacterIndex = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetTeamId = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetHealth = new NetworkVariable<float>(
            200f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetArmor = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> NetIsDead = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> NetIsKnockedDown = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> NetIsParachuting = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> NetKills = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetDamageDealt = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetActiveSlot = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetActiveWeaponId = new NetworkVariable<byte>(
            (byte)WeaponId.AssaultRifle, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetLoadoutPrimaryWeapon = new NetworkVariable<byte>(
            (byte)WeaponId.AssaultRifle, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetLoadoutSecondaryWeapon = new NetworkVariable<byte>(
            (byte)WeaponId.SMG, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<Vector3> NetPosition = new NetworkVariable<Vector3>(
            Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetYaw = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<Vector2> NetMoveInput = new NetworkVariable<Vector2>(
            Vector2.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetStanceFlags = new NetworkVariable<byte>(
            1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private const int PoseHistoryCapacity = 72;
        private const int RemoteSnapshotCapacity = 24;

        private readonly RaycastHit[] serverHits = new RaycastHit[16];
        private readonly PoseHistorySample[] poseHistory = new PoseHistorySample[PoseHistoryCapacity];
        private int poseHistoryHead;
        private int poseHistoryCount;

        private readonly List<RemoteSnapshot> remoteSnapshots = new List<RemoteSnapshot>(RemoteSnapshotCapacity);
        private readonly Dictionary<ulong, VictimHitAccum> pelletVictims = new Dictionary<ulong, VictimHitAccum>(6);

        private float nextSyncTime;
        private float lastHeartbeatTime;
        private float lastNetVarFallbackTime;
        private float lastServerFireTime;
        private float lastServerSampleTime;
        private Vector3 lastServerAuthoritativePos;
        private bool hasServerPose;
        private Vector3 lastSentPosition;
        private float lastSentYaw;
        private float lastSentAimPitch;
        private Vector2 lastSentMove;
        private byte lastSentFlags;
        private bool pendingJumpFlag;

        private float remoteRenderClock;
        private float remoteLastArrivalUnscaled;
        private float remotePrevYaw;
        private bool remoteClockInitialized;
        private bool remoteJumpQueued;
        private bool parachuteLandingRequested;
        private float ignoreReplicatedDeathUntilUnscaled;

        public static event Action<ulong, ulong, WeaponId> ServerKillConfirmed;
        public static event Action<ulong, ulong> ServerKnockConfirmed;
        public static event Action<ulong, ulong, WeaponId, bool> ServerKillDetailedConfirmed;
        public static event Action<HitZone, float, bool> LocalHitMarkerConfirmed;

        private void Awake()
        {
            if (ownership == null) ownership = GetComponent<CharacterOwnership>();
            if (inputSource == null) inputSource = GetComponent<CharacterInputSource>();
            if (motor == null) motor = GetComponent<CharacterMotor>();
            if (cameraController == null) cameraController = GetComponent<ThirdPersonCameraController>();
            if (animationDriver == null) animationDriver = GetComponent<CharacterAnimationDriver>();
            if (health == null) health = GetComponent<CharacterHealth>();
            if (weaponController == null) weaponController = GetComponent<WeaponController>();
            if (localDriver == null) localDriver = GetComponent<LocalCharacterDriver>();
            if (firstPersonRig == null) firstPersonRig = GetComponentInChildren<FirstPersonViewRig>(true);
            parachuteVisual = GetComponent<ParachuteVisual>();
            if (parachuteVisual == null)
                parachuteVisual = gameObject.AddComponent<ParachuteVisual>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!ActivePlayers.Contains(this))
                ActivePlayers.Add(this);

            bool isLocalOwner = IsOwner;
            if (ownership != null)
                ownership.SetOwnership(OwnerClientId, isLocalOwner);

            if (localDriver != null)
                localDriver.enabled = isLocalOwner;
            if (inputSource != null)
                inputSource.enabled = isLocalOwner;
            if (cameraController != null)
            {
                cameraController.enabled = isLocalOwner;
                cameraController.SetCursorOwnership(isLocalOwner);
                if (isLocalOwner)
                {
                    cameraController.SetYaw(transform.eulerAngles.y);
                    if (cameraController.PlayerCamera != null)
                        cameraController.PlayerCamera.gameObject.tag = "MainCamera";
                }
            }
            if (motor != null)
            {
                motor.enabled = isLocalOwner;
                if (isLocalOwner)
                {
                    motor.ResetMotion(transform.position, transform.rotation);
                    motor.SetParachuteMode(NetIsParachuting.Value);
                }
            }

            if (weaponController != null)
            {
                weaponController.SetExternalNetworkAuthority(true);
                if (isLocalOwner)
                {
                    weaponController.ExternalNetworkFireBatchHandler = HandleLocalWeaponFireBatch;
                    weaponController.ExternalNetworkFireHandler = HandleLocalWeaponFire;
                    weaponController.ExternalNetworkMeleeHandler = HandleLocalMelee;
                    weaponController.ExternalNetworkGrenadeHandler = HandleLocalGrenade;
                    weaponController.ExternalNetworkSlotSwitchHandler = HandleLocalSlotSwitch;
                    weaponController.ExternalNetworkReloadHandler = HandleLocalReload;
                }
            }

            if (IsServer)
            {
                GrenadeProjectile.VictimDamaged -= OnServerGrenadeVictimDamaged;
                GrenadeProjectile.VictimDamaged += OnServerGrenadeVictimDamaged;
                hasServerPose = true;
                lastServerAuthoritativePos = transform.position;
                NetPosition.Value = transform.position;
                NetYaw.Value = transform.eulerAngles.y;
                RecordServerPoseSample(GetServerNow(), transform.position, transform.eulerAngles.y);
                if (health != null)
                {
                    NetHealth.Value = health.CurrentHealth;
                    NetArmor.Value = health.CurrentArmor;
                    NetIsDead.Value = health.IsDead;
                    NetIsKnockedDown.Value = health.IsKnockedDown;
                    health.HealthChanged += OnServerHealthChanged;
                    health.ArmorChanged += OnServerArmorChanged;
                    health.Died += OnServerDied;
                    health.KnockedDown += OnServerKnockedDown;
                    health.Revived += OnServerRevived;
                    health.Respawned += OnServerRespawned;
                }
            }

            NetHealth.OnValueChanged += OnReplicatedHealthChanged;
            NetArmor.OnValueChanged += OnReplicatedArmorChanged;
            NetIsDead.OnValueChanged += OnReplicatedDeathChanged;
            NetIsKnockedDown.OnValueChanged += OnReplicatedKnockdownChanged;
            NetIsParachuting.OnValueChanged += OnParachutingChanged;
            NetActiveSlot.OnValueChanged += OnReplicatedWeaponSlotChanged;
            NetLoadoutPrimaryWeapon.OnValueChanged += OnReplicatedLoadoutChanged;
            NetLoadoutSecondaryWeapon.OnValueChanged += OnReplicatedLoadoutChanged;

            ApplyReplicatedLoadout();
            parachuteVisual?.SetDeployed(NetIsParachuting.Value);

            if (!isLocalOwner)
            {
                if (firstPersonRig != null)
                {
                    firstPersonRig.SetFirstPersonActive(false);
                    firstPersonRig.gameObject.SetActive(false);
                }
                ApplyRemoteVisualLayer();
                remotePrevYaw = NetYaw.Value;
                if (NetPosition.Value != Vector3.zero && Vector3.Distance(transform.position, NetPosition.Value) > 0.1f)
                    transform.SetPositionAndRotation(NetPosition.Value, Quaternion.Euler(0f, NetYaw.Value, 0f));
                if (animationDriver != null)
                    animationDriver.SetDead(NetIsDead.Value);
                if (weaponController != null)
                    weaponController.SetDeadState(NetIsDead.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            ActivePlayers.Remove(this);

            if (IsServer && health != null)
            {
                GrenadeProjectile.VictimDamaged -= OnServerGrenadeVictimDamaged;
                health.HealthChanged -= OnServerHealthChanged;
                health.ArmorChanged -= OnServerArmorChanged;
                health.Died -= OnServerDied;
                health.KnockedDown -= OnServerKnockedDown;
                health.Revived -= OnServerRevived;
                health.Respawned -= OnServerRespawned;
            }

            NetHealth.OnValueChanged -= OnReplicatedHealthChanged;
            NetArmor.OnValueChanged -= OnReplicatedArmorChanged;
            NetIsDead.OnValueChanged -= OnReplicatedDeathChanged;
            NetIsKnockedDown.OnValueChanged -= OnReplicatedKnockdownChanged;
            NetIsParachuting.OnValueChanged -= OnParachutingChanged;
            NetActiveSlot.OnValueChanged -= OnReplicatedWeaponSlotChanged;
            NetLoadoutPrimaryWeapon.OnValueChanged -= OnReplicatedLoadoutChanged;
            NetLoadoutSecondaryWeapon.OnValueChanged -= OnReplicatedLoadoutChanged;
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (!IsSpawned)
                return;

            if (IsOwner)
            {
                if (NetIsParachuting.Value && motor != null && !motor.IsParachuting && !parachuteLandingRequested)
                {
                    parachuteLandingRequested = true;
                    ReportParachuteLandedRpc();
                }
                if (motor != null && motor.JumpStartedThisFrame)
                    pendingJumpFlag = true;
                SyncOwnerMovementToServer();
            }
            else
            {
                InterpolateRemotePlayer();
            }
        }

        private float GetServerNow()
        {
            return NetworkManager != null ? NetworkManager.ServerTime.TimeAsFloat : Time.unscaledTime;
        }

        private void SyncOwnerMovementToServer()
        {
            float now = Time.unscaledTime;
            if (now < nextSyncTime)
                return;

            nextSyncTime = now + (1f / Mathf.Clamp(networkSendRateHz, 15f, 35f));
            Vector3 pos = transform.position;
            float yaw = transform.eulerAngles.y;
            float aimPitch = cameraController != null ? cameraController.Pitch : 0f;
            Vector3 vel = motor != null ? motor.Velocity : Vector3.zero;
            Vector2 move = motor != null ? motor.LocalMoveInput : Vector2.zero;
            byte flags = BuildStanceFlags();
            bool jump = pendingJumpFlag;

            bool heartbeatDue = now - lastHeartbeatTime >= 0.25f;
            bool changed = jump
                || heartbeatDue
                || Vector3.SqrMagnitude(pos - lastSentPosition) > 0.0001f
                || Mathf.Abs(Mathf.DeltaAngle(yaw, lastSentYaw)) > 0.4f
                || Mathf.Abs(aimPitch - lastSentAimPitch) > 0.8f
                || Vector2.SqrMagnitude(move - lastSentMove) > 0.001f
                || flags != lastSentFlags;

            if (!changed)
                return;

            lastSentPosition = pos;
            lastSentYaw = yaw;
            lastSentAimPitch = aimPitch;
            lastSentMove = move;
            lastSentFlags = flags;
            lastHeartbeatTime = now;
            pendingJumpFlag = false;

            SubmitRealtimeStateRpc(pos, yaw, aimPitch, vel, move, flags, jump);
        }

        private void InterpolateRemotePlayer()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            Vector3 targetPos;
            Vector3 targetVel;
            float targetYaw;
            float targetPitch;
            Vector2 targetMove;
            byte flags;
            bool jumpThisFrame = remoteJumpQueued;
            remoteJumpQueued = false;

            if (remoteSnapshots.Count > 0)
            {
                RemoteSnapshot latest = remoteSnapshots[remoteSnapshots.Count - 1];
                if (!remoteClockInitialized)
                {
                    remoteRenderClock = latest.ServerTime - remoteInterpolationDelay;
                    remoteClockInitialized = true;
                }
                else
                {
                    remoteRenderClock += dt;
                    float desiredClock = latest.ServerTime - remoteInterpolationDelay;
                    float drift = desiredClock - remoteRenderClock;
                    if (Mathf.Abs(drift) > 0.22f)
                        remoteRenderClock = desiredClock;
                    else
                        remoteRenderClock += drift * Mathf.Clamp01(dt * 8f);
                }

                SampleRemoteSnapshots(remoteRenderClock, out targetPos, out targetVel, out targetYaw, out targetPitch, out targetMove, out flags);
            }
            else
            {
                targetPos = NetPosition.Value;
                targetVel = Vector3.zero;
                targetYaw = NetYaw.Value;
                targetPitch = 0f;
                targetMove = NetMoveInput.Value;
                flags = NetStanceFlags.Value;
            }

            if (Vector3.SqrMagnitude(transform.position - targetPos) > 36f)
                transform.position = targetPos;
            else
                transform.position = Vector3.Lerp(transform.position, targetPos, 1f - Mathf.Exp(-28f * dt));

            float yawSmooth = Mathf.LerpAngle(transform.eulerAngles.y, targetYaw, 1f - Mathf.Exp(-26f * dt));
            transform.rotation = Quaternion.Euler(0f, yawSmooth, 0f);

            float turnRate = Mathf.DeltaAngle(remotePrevYaw, yawSmooth) / Mathf.Max(0.001f, dt);
            remotePrevYaw = yawSmooth;

            if (animationDriver != null)
            {
                bool grounded = (flags & (1 << 0)) != 0;
                bool crouched = (flags & (1 << 1)) != 0;
                bool proneState = (flags & (1 << 2)) != 0;
                bool sprinting = (flags & (1 << 3)) != 0;
                bool aiming = (flags & (1 << 4)) != 0;
                bool sliding = (flags & (1 << 5)) != 0;
                bool vaulting = (flags & (1 << 6)) != 0;
                bool climbing = (flags & (1 << 7)) != 0;

                animationDriver.SynchronizeRemote(
                    targetVel,
                    targetMove,
                    turnRate,
                    grounded,
                    sprinting,
                    aiming,
                    sliding,
                    crouched,
                    proneState,
                    vaulting,
                    climbing,
                    jumpThisFrame,
                    targetPitch,
                    dt);

                if (weaponController != null)
                {
                    Vector3 remoteAimDir = Quaternion.Euler(Mathf.Clamp(targetPitch, -75f, 75f), yawSmooth, 0f) * Vector3.forward;
                    weaponController.SetRemoteAimState(aiming, remoteAimDir);
                    animationDriver.SetWeaponState(
                        weaponController.GetAnimationWeaponType(),
                        weaponController.HasWeaponEquipped,
                        weaponController.LeftHandIkTarget,
                        weaponController.RightHandIkTarget);
                }
            }
        }

        private void SampleRemoteSnapshots(
            float renderTime,
            out Vector3 pos,
            out Vector3 vel,
            out float yaw,
            out float aimPitch,
            out Vector2 moveInput,
            out byte flags)
        {
            int count = remoteSnapshots.Count;
            if (count == 1)
            {
                RemoteSnapshot only = remoteSnapshots[0];
                float extrap = Mathf.Clamp(renderTime - only.ServerTime, 0f, 0.08f);
                pos = only.Position + only.Velocity * extrap;
                vel = only.Velocity;
                yaw = only.Yaw;
                aimPitch = only.AimPitch;
                moveInput = only.MoveInput;
                flags = only.StanceFlags;
                return;
            }

            if (renderTime <= remoteSnapshots[0].ServerTime)
            {
                RemoteSnapshot first = remoteSnapshots[0];
                pos = first.Position;
                vel = first.Velocity;
                yaw = first.Yaw;
                aimPitch = first.AimPitch;
                moveInput = first.MoveInput;
                flags = first.StanceFlags;
                return;
            }

            for (int i = 0; i < count - 1; i++)
            {
                RemoteSnapshot a = remoteSnapshots[i];
                RemoteSnapshot b = remoteSnapshots[i + 1];
                if (renderTime >= a.ServerTime && renderTime <= b.ServerTime)
                {
                    float span = Mathf.Max(0.0001f, b.ServerTime - a.ServerTime);
                    float t = Mathf.Clamp01((renderTime - a.ServerTime) / span);
                    pos = Vector3.Lerp(a.Position, b.Position, t);
                    vel = Vector3.Lerp(a.Velocity, b.Velocity, t);
                    yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
                    aimPitch = Mathf.Lerp(a.AimPitch, b.AimPitch, t);
                    moveInput = Vector2.Lerp(a.MoveInput, b.MoveInput, t);
                    flags = t < 0.5f ? a.StanceFlags : b.StanceFlags;
                    return;
                }
            }

            RemoteSnapshot last = remoteSnapshots[count - 1];
            float extra = Mathf.Clamp(renderTime - last.ServerTime, 0f, 0.08f);
            pos = last.Position + last.Velocity * extra;
            vel = last.Velocity;
            yaw = last.Yaw;
            aimPitch = last.AimPitch;
            moveInput = last.MoveInput;
            flags = last.StanceFlags;
        }

        private byte BuildStanceFlags()
        {
            byte flags = 0;
            if (motor == null) return 1;
            if (motor.IsGrounded) flags |= 1 << 0;
            if (motor.IsCrouched) flags |= 1 << 1;
            if (motor.IsProne) flags |= 1 << 2;
            if (motor.HorizontalSpeed > 4.6f) flags |= 1 << 3;
            if (weaponController != null && weaponController.IsAiming) flags |= 1 << 4;
            if (motor.IsSliding) flags |= 1 << 5;
            if (motor.IsVaulting) flags |= 1 << 6;
            if (motor.IsClimbing) flags |= 1 << 7;
            return flags;
        }

        private void HandleLocalWeaponFire(Vector3 origin, Vector3 direction, WeaponId weaponId)
        {
            if (IsOwner)
                HandleLocalWeaponFireBatch(origin, new[] { direction.normalized }, weaponId, transform.position + Vector3.up * 1.4f);
        }

        private void HandleLocalWeaponFireBatch(Vector3 origin, Vector3[] directions, WeaponId weaponId, Vector3 visualMuzzle)
        {
            if (!IsOwner || NetIsParachuting.Value || directions == null || directions.Length == 0)
                return;

            float shotTime = GetServerNow();
            SubmitWeaponFireBatchRpc(origin, directions, (byte)weaponId, visualMuzzle, shotTime);
        }

        private void HandleLocalMelee(Vector3 eyeOrigin, Vector3 aimDir, WeaponId weaponId)
        {
            if (IsOwner)
                SubmitMeleeAttackRpc(eyeOrigin, aimDir, (byte)weaponId, GetServerNow());
        }

        private void HandleLocalGrenade(Vector3 spawnPos, Vector3 launchVelocity, WeaponId weaponId)
        {
            if (IsOwner)
                SubmitGrenadeThrowRpc(spawnPos, launchVelocity, (byte)weaponId);
        }

        private void HandleLocalSlotSwitch(WeaponSlot slot)
        {
            if (IsOwner)
                SubmitSlotSwitchRpc((byte)slot);
        }

        private void HandleLocalReload()
        {
            if (IsOwner)
                SubmitReloadRpc();
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void SubmitRealtimeStateRpc(Vector3 position, float yaw, float aimPitch, Vector3 velocity, Vector2 moveInput, byte stanceFlags, bool jumpTriggered)
        {
            float now = GetServerNow();
            float dt = hasServerPose ? Mathf.Clamp(now - lastServerSampleTime, 0.005f, 0.5f) : 0.1f;

            Vector3 referencePos = hasServerPose ? lastServerAuthoritativePos : transform.position;
            float maxAllowedStep = 18f * dt + 2.5f;
            bool withinIslandBounds = !string.Equals(SceneManager.GetActiveScene().name, GameConstants.SceneBRIsland, StringComparison.OrdinalIgnoreCase)
                || IsWithinBRIslandPlayableBounds(position, NetIsParachuting.Value);
            if (withinIslandBounds && (!hasServerPose || Vector3.Distance(referencePos, position) <= maxAllowedStep))
            {
                hasServerPose = true;
                lastServerSampleTime = now;
                lastServerAuthoritativePos = position;
                Vector2 clampedMove = Vector2.ClampMagnitude(moveInput, 1f);

                if (IsOwner)
                    transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                else
                    PushRemoteSnapshot(now, position, yaw, aimPitch, velocity, clampedMove, stanceFlags, jumpTriggered);

                RecordServerPoseSample(now, position, yaw);

                if (Time.unscaledTime - lastNetVarFallbackTime >= 0.35f)
                {
                    lastNetVarFallbackTime = Time.unscaledTime;
                    NetPosition.Value = position;
                    NetYaw.Value = yaw;
                    NetMoveInput.Value = clampedMove;
                    NetStanceFlags.Value = stanceFlags;
                }

                BroadcastRealtimeSnapshotRpc(now, position, yaw, aimPitch, velocity, clampedMove, stanceFlags, jumpTriggered);
            }
            else
            {
                // Anti-cheat / desync correction back to authoritative server position
                TeleportOwnerRpc(lastServerAuthoritativePos, transform.eulerAngles.y, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
            }
        }

        private static bool IsWithinBRIslandPlayableBounds(Vector3 pos, bool parachuting)
        {
            float maxHeight = parachuting ? 215f : 42f;
            if (pos.y < 3.5f || pos.y > maxHeight) return false;
            float dx = pos.x - 125f;
            float dz = pos.z - 125f;
            return (dx * dx + dz * dz) <= 112f * 112f;
        }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
        private void BroadcastRealtimeSnapshotRpc(float serverTime, Vector3 position, float yaw, float aimPitch, Vector3 velocity, Vector2 moveInput, byte stanceFlags, bool jumpTriggered)
        {
            if (IsServer)
                return;

            PushRemoteSnapshot(serverTime, position, yaw, aimPitch, velocity, moveInput, stanceFlags, jumpTriggered);
        }

        private void PushRemoteSnapshot(float serverTime, Vector3 position, float yaw, float aimPitch, Vector3 velocity, Vector2 moveInput, byte stanceFlags, bool jumpTriggered)
        {
            if (jumpTriggered)
                remoteJumpQueued = true;

            if (remoteSnapshots.Count > 0 && serverTime <= remoteSnapshots[remoteSnapshots.Count - 1].ServerTime)
                return;

            remoteSnapshots.Add(new RemoteSnapshot
            {
                ServerTime = serverTime,
                Position = position,
                Velocity = velocity,
                Yaw = yaw,
                AimPitch = aimPitch,
                MoveInput = moveInput,
                StanceFlags = stanceFlags,
                JumpTriggered = jumpTriggered
            });

            if (remoteSnapshots.Count > RemoteSnapshotCapacity)
                remoteSnapshots.RemoveAt(0);
            remoteLastArrivalUnscaled = Time.unscaledTime;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void TeleportOwnerRpc(Vector3 position, float yaw, RpcParams rpcParams = default)
        {
            if (motor != null)
                motor.ResetMotion(position, Quaternion.Euler(0f, yaw, 0f));
            else
                transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            if (cameraController != null)
                cameraController.SetYaw(yaw);
        }

        public void ServerRespawnAt(Vector3 position, float yaw, float armor = 0f)
        {
            if (!IsServer)
                return;

            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            transform.SetPositionAndRotation(position, rot);
            hasServerPose = true;
            lastServerSampleTime = GetServerNow();
            lastServerAuthoritativePos = position;
            NetPosition.Value = position;
            NetYaw.Value = yaw;
            RecordServerPoseSample(lastServerSampleTime, position, yaw);

            if (health != null)
            {
                health.Respawn();
                if (armor > 0f)
                    health.ApplyArmor(armor);
            }
            if (weaponController != null)
            {
                weaponController.SetDeadState(false);
                weaponController.InitializeAmmo();
            }

            ApplyRespawnClientRpc(position, yaw, armor);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ApplyRespawnClientRpc(Vector3 position, float yaw, float armor)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            remoteSnapshots.Clear();
            remoteClockInitialized = false;
            remotePrevYaw = yaw;
            ignoreReplicatedDeathUntilUnscaled = Time.unscaledTime + 1.25f;

            if (IsOwner)
            {
                if (motor != null)
                    motor.ResetMotion(position, rot);
                else
                    transform.SetPositionAndRotation(position, rot);

                if (cameraController != null)
                    cameraController.SetYaw(yaw);
            }
            else if (!IsServer)
            {
                transform.SetPositionAndRotation(position, rot);
            }

            if (!IsServer && health != null)
                health.ApplyReplicatedState(health.MaximumHealth, armor, false, false);

            if (!IsServer && weaponController != null)
            {
                weaponController.SetDeadState(false);
                weaponController.InitializeAmmo();
            }

            if (animationDriver != null)
                animationDriver.SetDead(false);
            if (!IsOwner && weaponController != null)
                weaponController.SetDeadState(false);

            if (IsOwner && localDriver != null)
                localDriver.SetUiOverlayOpen(false);

            Physics.SyncTransforms();
        }

        [Rpc(SendTo.Server)]
        private void SubmitSlotSwitchRpc(byte slotByte)
        {
            if (health != null && health.IsDead)
                return;

            NetActiveSlot.Value = slotByte;
            if (weaponController != null && Enum.IsDefined(typeof(WeaponSlot), slotByte))
            {
                WeaponSlot targetSlot = (WeaponSlot)slotByte;
                if (weaponController.ActiveSlot != targetSlot)
                    weaponController.SelectSlot(targetSlot, notifyNetwork: false);
            }
            BroadcastSlotSwitchRpc(slotByte);
        }

        [Rpc(SendTo.Server)]
        private void SubmitReloadRpc()
        {
            if (NetIsParachuting.Value || (health != null && (health.IsDead || health.IsKnockedDown)))
                return;

            BroadcastReloadRpc();
        }

        [Rpc(SendTo.Server)]
        private void SubmitMeleeAttackRpc(Vector3 eyeOrigin, Vector3 aimDirection, byte weaponIdByte, float clientShotServerTime, RpcParams rpcParams = default)
        {
            if (health != null && (health.IsDead || health.IsKnockedDown))
                return;

            if (Time.unscaledTime - lastServerFireTime < 0.35f)
                return;
            lastServerFireTime = Time.unscaledTime;

            Vector3 expectedOrigin = transform.position + Vector3.up * 1.45f;
            if (Vector3.Distance(eyeOrigin, expectedOrigin) > 3.5f)
                eyeOrigin = expectedOrigin;

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : transform.forward;
            WeaponId weaponId = (WeaponId)weaponIdByte;
            WeaponStatsSO stats = ResolveServerWeaponStats(weaponId);
            float reach = stats != null ? Mathf.Max(2.6f, stats.meleeRangeMeters) : 2.6f;
            float baseDmg = stats != null ? Mathf.Max(70f, stats.baseDamage) : 70f;

            float rewindTime = Mathf.Clamp(clientShotServerTime, GetServerNow() - GameConstants.MaxLagCompensationSeconds, GetServerNow());
            List<(PlayerNetworkController player, Vector3 origPos, Quaternion origRot)> rewound = ApplyLagCompensationRewind(rewindTime);
            var hitPlayers = new HashSet<CharacterHealth>();
            CharacterHealth bestVictim = null;
            PlayerNetworkController bestVictimNet = null;
            HitZone bestZone = HitZone.Body;
            Vector3 bestPoint = transform.position + dir * 1.2f + Vector3.up * 1.2f;
            float bestDamage = 0f;

            try
            {
                if (Physics.SphereCast(eyeOrigin, 0.28f, dir, out RaycastHit directHit, reach + 0.8f, serverHitMask, QueryTriggerInteraction.Ignore) &&
                    directHit.transform != transform && !directHit.transform.IsChildOf(transform))
                {
                    HitboxZone hz = directHit.collider.GetComponent<HitboxZone>() ?? directHit.collider.GetComponentInParent<HitboxZone>();
                    CharacterHealth vh = hz != null ? hz.OwnerHealth : directHit.collider.GetComponentInParent<CharacterHealth>();
                    if (vh != null && vh != health && !vh.IsDead)
                    {
                        PlayerNetworkController vNet = vh.GetComponent<PlayerNetworkController>();
                        bool friendly = MatchManager.Instance != null && MatchManager.Instance.IsTeamBasedMode && vNet != null && vNet.NetTeamId.Value == NetTeamId.Value;
                        if (!friendly)
                        {
                            bestVictim = vh;
                            bestVictimNet = vNet;
                            bestZone = hz != null ? hz.Zone : HitZone.Body;
                            bestPoint = directHit.point;
                            bestDamage = baseDmg;
                        }
                    }
                }

                if (bestVictim == null)
                {
                    Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
                    flatFwd = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : transform.forward;
                    Collider[] buf = new Collider[24];
                    int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 1.15f + flatFwd * 1.05f, 1.65f, buf, serverHitMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                    {
                        Collider c = buf[i];
                        if (c == null || c.transform == transform || c.transform.IsChildOf(transform))
                            continue;
                        CharacterHealth vh = c.GetComponentInParent<CharacterHealth>();
                        if (vh == null || vh == health || vh.IsDead || hitPlayers.Contains(vh))
                            continue;
                        hitPlayers.Add(vh);
                        PlayerNetworkController vNet = vh.GetComponent<PlayerNetworkController>();
                        bool friendly = MatchManager.Instance != null && MatchManager.Instance.IsTeamBasedMode && vNet != null && vNet.NetTeamId.Value == NetTeamId.Value;
                        if (friendly)
                            continue;

                        bestVictim = vh;
                        bestVictimNet = vNet;
                        bestZone = HitZone.Body;
                        bestPoint = c.bounds.center;
                        bestDamage = baseDmg;
                        break;
                    }
                }
            }
            finally
            {
                RestoreLagCompensationRewind(rewound);
            }

            BroadcastMeleeVisualsRpc(transform.position + Vector3.up * 1.35f, dir);

            if (bestVictim != null && bestDamage > 0f && bestVictim.ApplyDamage(bestDamage, 1.0f, OwnerClientId, transform.position, bestZone))
            {
                NetDamageDealt.Value += bestDamage;
                bool killed = bestVictim.IsDead;
                if (killed)
                {
                    ulong killCreditId = ResolveKillCreditClientId(bestVictim, OwnerClientId);
                    AwardKillToClient(killCreditId);
                    ulong victimId = bestVictimNet != null ? bestVictimNet.OwnerClientId : 0;
                    ServerKillConfirmed?.Invoke(killCreditId, victimId, weaponId);
                    ServerKillDetailedConfirmed?.Invoke(killCreditId, victimId, weaponId, bestZone == HitZone.Head);
                }

                NotifyHitMarkerRpc(bestPoint, (byte)bestZone, bestDamage, killed, RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
                if (bestVictimNet != null && bestVictimNet.OwnerClientId != rpcParams.Receive.SenderClientId)
                    NotifyVictimDamagedRpc(bestDamage, transform.position, (byte)bestZone, RpcTarget.Single(bestVictimNet.OwnerClientId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.NotOwner)]
        private void BroadcastMeleeVisualsRpc(Vector3 slashOrigin, Vector3 slashDir)
        {
            if (animationDriver != null)
                animationDriver.TriggerFire();
            weaponController?.PlayMeleeSlashEffects(slashOrigin, slashDir);
        }

        [Rpc(SendTo.Server)]
        private void SubmitGrenadeThrowRpc(Vector3 spawnPos, Vector3 launchVelocity, byte weaponIdByte, RpcParams rpcParams = default)
        {
            if (health != null && (health.IsDead || health.IsKnockedDown))
                return;

            if (Time.unscaledTime - lastServerFireTime < 0.45f)
                return;
            lastServerFireTime = Time.unscaledTime;

            Vector3 expectedOrigin = transform.position + Vector3.up * 1.52f;
            if (Vector3.Distance(spawnPos, expectedOrigin) > 2.6f)
                spawnPos = expectedOrigin + transform.forward * 0.6f;

            launchVelocity = Vector3.ClampMagnitude(launchVelocity, 26f);
            WeaponStatsSO stats = ResolveServerWeaponStats((WeaponId)weaponIdByte);
            float fuse = stats != null ? Mathf.Max(0.8f, stats.fuseSeconds) : 3.2f;
            float radius = stats != null ? Mathf.Max(7.5f, stats.explosionRadiusMeters) : 7.5f;
            float dmg = stats != null ? Mathf.Max(135f, stats.baseDamage) : 135f;

            WeaponController.SpawnGrenadeProjectileInstance(spawnPos, launchVelocity, OwnerClientId, fuse, radius, dmg, authoritativeDamage: true, gameObject);
            BroadcastGrenadeVisualsRpc(spawnPos, launchVelocity, fuse, radius);
        }

        [Rpc(SendTo.NotServer)]
        private void BroadcastGrenadeVisualsRpc(Vector3 spawnPos, Vector3 launchVelocity, float fuse, float radius)
        {
            WeaponController.SpawnGrenadeProjectileInstance(spawnPos, launchVelocity, OwnerClientId, fuse, radius, 0f, authoritativeDamage: false, gameObject);
        }

        private void OnServerGrenadeVictimDamaged(ulong attackerId, CharacterHealth victimHealth, float damage, bool killed)
        {
            if (!IsServer || attackerId != OwnerClientId || victimHealth == null)
                return;

            PlayerNetworkController victimNet = victimHealth.GetComponent<PlayerNetworkController>();
            bool isSelf = victimHealth == health;
            bool isTeammate = !isSelf && MatchManager.Instance != null && MatchManager.Instance.IsTeamBasedMode
                && victimNet != null && victimNet.NetTeamId.Value == NetTeamId.Value;

            if (!isSelf && !isTeammate)
            {
                NetDamageDealt.Value += damage;
                NotifyHitMarkerRpc(victimHealth.transform.position + Vector3.up * 1.1f, (byte)HitZone.Body, damage, killed,
                    RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
            }

            if (victimNet != null)
            {
                NotifyVictimDamagedRpc(damage, transform.position, (byte)HitZone.Body,
                    RpcTarget.Single(victimNet.OwnerClientId, RpcTargetUse.Temp));
            }

            if (killed)
            {
                ulong victimId = victimNet != null ? victimNet.OwnerClientId : 0;
                ulong killCreditId = ResolveKillCreditClientId(victimHealth, OwnerClientId);
                if (!isSelf && !isTeammate)
                {
                    AwardKillToClient(killCreditId);
                    ServerKillDetailedConfirmed?.Invoke(killCreditId, victimId, WeaponId.FragGrenade, false);
                }
                ServerKillConfirmed?.Invoke(killCreditId, victimId, WeaponId.FragGrenade);
            }
        }

        [Rpc(SendTo.Server)]
        private void SubmitWeaponFireBatchRpc(
            Vector3 origin,
            Vector3[] directions,
            byte weaponIdByte,
            Vector3 visualMuzzle,
            float clientShotServerTime,
            RpcParams rpcParams = default)
        {
            if (NetIsParachuting.Value || (health != null && (health.IsDead || health.IsKnockedDown)))
                return;
            if (directions == null || directions.Length == 0 || directions.Length > 16)
                return;

            Vector3 expectedCenter = transform.position + Vector3.up * 1.55f;
            if (Vector3.Distance(origin, expectedCenter) > 4.2f)
                origin = expectedCenter;

            WeaponId weaponId = (WeaponId)weaponIdByte;
            WeaponStatsSO stats = ResolveServerWeaponStats(weaponId);
            float minInterval = stats != null ? stats.SecondsBetweenShots * 0.80f : 0.06f;
            if (Time.unscaledTime - lastServerFireTime < minInterval)
                return;
            lastServerFireTime = Time.unscaledTime;

            float maxRange = stats != null ? stats.maxRangeMeters : 200f;
            float armorPen = stats != null ? stats.armorPenetrationRatio : 0.5f;

            float serverNow = GetServerNow();
            float rewindTime = Mathf.Clamp(clientShotServerTime, serverNow - GameConstants.MaxLagCompensationSeconds, serverNow);

            int count = directions.Length;
            Vector3[] endPoints = new Vector3[count];
            byte[] hitKinds = new byte[count];
            Vector3[] hitNormals = new Vector3[count];
            pelletVictims.Clear();

            List<(PlayerNetworkController player, Vector3 origPos, Quaternion origRot)> rewound = ApplyLagCompensationRewind(rewindTime);
            try
            {
                for (int p = 0; p < count; p++)
                {
                    Vector3 dir = directions[p].sqrMagnitude > 0.0001f ? directions[p].normalized : transform.forward;
                    int hitCount = Physics.RaycastNonAlloc(origin, dir, serverHits, maxRange, serverHitMask, QueryTriggerInteraction.Ignore);

                    float bestDist = float.MaxValue;
                    RaycastHit bestHit = default;
                    bool hitAny = false;
                    for (int i = 0; i < hitCount; i++)
                    {
                        Transform t = serverHits[i].transform;
                        if (t == transform || t.IsChildOf(transform))
                            continue;
                        if (serverHits[i].distance < bestDist)
                        {
                            bestDist = serverHits[i].distance;
                            bestHit = serverHits[i];
                            hitAny = true;
                        }
                    }

                    endPoints[p] = hitAny ? bestHit.point : origin + dir * Mathf.Min(95f, maxRange);
                    hitNormals[p] = hitAny ? bestHit.normal : Vector3.up;

                    if (!hitAny)
                    {
                        hitKinds[p] = 0;
                        continue;
                    }

                    HitZone zone = HitboxZone.ResolveZone(bestHit.collider);
                    HitboxZone hitbox = HitboxZone.Find(bestHit.collider);

                    CharacterHealth victimHealth = hitbox != null ? hitbox.OwnerHealth : bestHit.collider.GetComponentInParent<CharacterHealth>();
                    if (victimHealth != null && victimHealth != health && !victimHealth.IsDead)
                    {
                        PlayerNetworkController victimNet = victimHealth.GetComponent<PlayerNetworkController>();
                        if (MatchManager.Instance != null && MatchManager.Instance.IsTeamBasedMode &&
                            victimNet != null && victimNet.NetTeamId.Value == NetTeamId.Value)
                        {
                            hitKinds[p] = 0;
                            continue;
                        }

                        hitKinds[p] = zone == HitZone.Head ? (byte)3 : (byte)2;
                        float dmg = stats != null ? stats.EvaluateDamage(bestHit.distance, zone) : 25f;
                        ulong victimKey = victimNet != null ? victimNet.OwnerClientId : (ulong)victimHealth.GetInstanceID();

                        if (!pelletVictims.TryGetValue(victimKey, out VictimHitAccum accum))
                        {
                            accum = new VictimHitAccum
                            {
                                Health = victimHealth,
                                NetController = victimNet,
                                TotalDamage = 0f,
                                BestZone = zone,
                                BestHitPoint = bestHit.point
                            };
                            pelletVictims[victimKey] = accum;
                        }

                        accum.TotalDamage += dmg;
                        if (zone == HitZone.Head || (zone == HitZone.Body && accum.BestZone == HitZone.Limb))
                        {
                            accum.BestZone = zone;
                            accum.BestHitPoint = bestHit.point;
                        }
                    }
                    else
                    {
                        hitKinds[p] = 1;
                    }
                }
            }
            finally
            {
                RestoreLagCompensationRewind(rewound);
            }

            Vector3 remoteMuzzle = Vector3.Distance(visualMuzzle, transform.position) < 3.5f
                ? visualMuzzle
                : transform.position + Vector3.up * 1.42f + transform.forward * 0.55f;

            BroadcastShotBatchVisualsRpc(remoteMuzzle, endPoints, weaponIdByte, hitKinds, hitNormals);

            foreach (VictimHitAccum accum in pelletVictims.Values)
            {
                if (accum.TotalDamage <= 0f || accum.Health == null || accum.Health.IsDead)
                    continue;

                bool applied = accum.Health.ApplyDamage(accum.TotalDamage, armorPen, OwnerClientId, transform.position, accum.BestZone);
                if (!applied)
                    continue;

                NetDamageDealt.Value += accum.TotalDamage;
                bool killed = accum.Health.IsDead;
                if (killed)
                {
                    ulong killCreditId = ResolveKillCreditClientId(accum.Health, OwnerClientId);
                    AwardKillToClient(killCreditId);
                    ulong victimId = accum.NetController != null ? accum.NetController.OwnerClientId : 0;
                    ServerKillConfirmed?.Invoke(killCreditId, victimId, weaponId);
                    ServerKillDetailedConfirmed?.Invoke(killCreditId, victimId, weaponId, accum.BestZone == HitZone.Head);
                }

                NotifyHitMarkerRpc(
                    accum.BestHitPoint,
                    (byte)accum.BestZone,
                    accum.TotalDamage,
                    killed,
                    RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));

                if (accum.NetController != null && accum.NetController.OwnerClientId != rpcParams.Receive.SenderClientId)
                {
                    NotifyVictimDamagedRpc(
                        accum.TotalDamage,
                        transform.position,
                        (byte)accum.BestZone,
                        RpcTarget.Single(accum.NetController.OwnerClientId, RpcTargetUse.Temp));
                }
            }
        }

        private WeaponStatsSO ResolveServerWeaponStats(WeaponId weaponId)
        {
            if (WeaponManager.Instance != null)
            {
                WeaponStatsSO fromMgr = WeaponManager.Instance.GetWeapon(weaponId);
                if (fromMgr != null)
                    return fromMgr;
            }
            return weaponController != null ? weaponController.ResolveWeaponStatsById(weaponId) : null;
        }

        private void RecordServerPoseSample(float serverTime, Vector3 pos, float yaw)
        {
            poseHistory[poseHistoryHead] = new PoseHistorySample
            {
                ServerTime = serverTime,
                Position = pos,
                Yaw = yaw
            };
            poseHistoryHead = (poseHistoryHead + 1) % PoseHistoryCapacity;
            if (poseHistoryCount < PoseHistoryCapacity)
                poseHistoryCount++;
        }

        private bool TrySamplePoseAtTime(float targetTime, out Vector3 pos, out float yaw)
        {
            pos = transform.position;
            yaw = transform.eulerAngles.y;
            if (poseHistoryCount == 0)
                return false;

            int oldestIdx = (poseHistoryHead - poseHistoryCount + PoseHistoryCapacity) % PoseHistoryCapacity;
            PoseHistorySample prev = poseHistory[oldestIdx];
            if (targetTime <= prev.ServerTime || poseHistoryCount == 1)
            {
                pos = prev.Position;
                yaw = prev.Yaw;
                return true;
            }

            for (int i = 1; i < poseHistoryCount; i++)
            {
                int idx = (oldestIdx + i) % PoseHistoryCapacity;
                PoseHistorySample curr = poseHistory[idx];
                if (targetTime <= curr.ServerTime)
                {
                    float span = Mathf.Max(0.0001f, curr.ServerTime - prev.ServerTime);
                    float t = Mathf.Clamp01((targetTime - prev.ServerTime) / span);
                    pos = Vector3.Lerp(prev.Position, curr.Position, t);
                    yaw = Mathf.LerpAngle(prev.Yaw, curr.Yaw, t);
                    return true;
                }
                prev = curr;
            }

            pos = prev.Position;
            yaw = prev.Yaw;
            return true;
        }

        private List<(PlayerNetworkController player, Vector3 origPos, Quaternion origRot)> ApplyLagCompensationRewind(float rewindTime)
        {
            var rewound = new List<(PlayerNetworkController, Vector3, Quaternion)>(ActivePlayers.Count);
            for (int i = 0; i < ActivePlayers.Count; i++)
            {
                PlayerNetworkController other = ActivePlayers[i];
                if (other == null || other == this || other.health == null || other.health.IsDead)
                    continue;

                if (other.TrySamplePoseAtTime(rewindTime, out Vector3 pastPos, out float pastYaw))
                {
                    rewound.Add((other, other.transform.position, other.transform.rotation));
                    other.transform.SetPositionAndRotation(pastPos, Quaternion.Euler(0f, pastYaw, 0f));
                }
            }

            if (rewound.Count > 0)
                Physics.SyncTransforms();

            return rewound;
        }

        private static void RestoreLagCompensationRewind(List<(PlayerNetworkController player, Vector3 origPos, Quaternion origRot)> rewound)
        {
            if (rewound == null || rewound.Count == 0)
                return;

            for (int i = 0; i < rewound.Count; i++)
            {
                if (rewound[i].player != null)
                    rewound[i].player.transform.SetPositionAndRotation(rewound[i].origPos, rewound[i].origRot);
            }
            Physics.SyncTransforms();
        }

        [Rpc(SendTo.NotOwner)]
        private void BroadcastShotBatchVisualsRpc(Vector3 muzzlePos, Vector3[] endPoints, byte weaponIdByte, byte[] hitKinds, Vector3[] hitNormals)
        {
            if (animationDriver != null)
                animationDriver.TriggerFire();

            WeaponId weaponId = (WeaponId)weaponIdByte;
            Vector3 firstDir = (endPoints != null && endPoints.Length > 0)
                ? (endPoints[0] - muzzlePos).normalized
                : transform.forward;
            if (firstDir.sqrMagnitude < 0.001f)
                firstDir = transform.forward;

            weaponController?.NotifyRemoteShotAimHold(firstDir);
            CombatEffectsService.Instance.SpawnMuzzleBlast(muzzlePos, firstDir, weaponId);
            AudioClip shotClip = CombatEffectsService.GetGunshotClip(weaponId);
            if (shotClip != null && AudioManager.Instance != null)
                AudioManager.Instance.PlayClipAtPosition(shotClip, muzzlePos, 0.78f);

            if (endPoints == null)
                return;

            bool isHeavy = weaponId == WeaponId.SniperRifle || weaponId == WeaponId.Shotgun;
            for (int i = 0; i < endPoints.Length; i++)
            {
                Vector3 end = endPoints[i];
                CombatEffectsService.Instance.SpawnBulletTracer(muzzlePos, end, isHeavy, isEnemyShot: true);

                byte kind = (hitKinds != null && i < hitKinds.Length) ? hitKinds[i] : (byte)0;
                Vector3 normal = (hitNormals != null && i < hitNormals.Length) ? hitNormals[i] : Vector3.up;
                Vector3 dir = (end - muzzlePos).normalized;

                if (kind == 2 || kind == 3)
                    CombatEffectsService.Instance.SpawnBloodSplatter(end, normal, dir, isHeadshot: kind == 3);
                else if (kind == 1)
                    CombatEffectsService.Instance.SpawnSurfaceImpact(end, normal);
            }
        }

        [Rpc(SendTo.NotOwner)]
        private void BroadcastReloadRpc()
        {
            if (animationDriver != null)
                animationDriver.TriggerReload();
        }

        [Rpc(SendTo.NotOwner)]
        private void BroadcastSlotSwitchRpc(byte slotByte)
        {
            if (animationDriver != null)
                animationDriver.TriggerWeaponSwitch();
            if (weaponController != null && Enum.IsDefined(typeof(WeaponSlot), slotByte))
                weaponController.SelectSlot((WeaponSlot)slotByte, notifyNetwork: false);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyHitMarkerRpc(Vector3 hitPoint, byte zoneByte, float damage, bool killed, RpcParams rpcParams = default)
        {
            HitZone zone = (HitZone)zoneByte;
            LocalHitMarkerConfirmed?.Invoke(zone, damage, killed);
            CombatEffectsService.Instance.SpawnBloodSplatter(hitPoint, Vector3.up, (hitPoint - transform.position).normalized, zone == HitZone.Head);
            CombatEffectsService.Instance.RegisterFloatingDamage(hitPoint + Vector3.up * 0.14f, damage, zone == HitZone.Head);

            AudioClip fleshClip = CombatEffectsService.GetFleshHitClip();
            if (fleshClip != null && AudioManager.Instance != null)
                AudioManager.Instance.PlayClipAtPosition(fleshClip, transform.position, 0.75f, 0f);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyVictimDamagedRpc(float damage, Vector3 attackerPosition, byte zoneByte, RpcParams rpcParams = default)
        {
            if (health != null)
                health.TriggerReplicatedHitFeedback(damage, attackerPosition, (HitZone)zoneByte);
        }

        private void ApplyRemoteVisualLayer()
        {
            int remoteLayer = LayerMask.NameToLayer(GameConstants.LayerRemotePlayerModel);
            int hitboxLayer = LayerMask.NameToLayer(GameConstants.LayerHitbox);
            if (remoteLayer < 0)
                return;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (firstPersonRig != null && r.transform.IsChildOf(firstPersonRig.transform))
                    continue;
                if (hitboxLayer >= 0 && r.gameObject.layer == hitboxLayer)
                    continue;
                r.gameObject.layer = remoteLayer;
            }
        }

        private void OnServerHealthChanged(float current, float max) => NetHealth.Value = current;

        private ulong ResolveKillCreditClientId(CharacterHealth victimHealth, ulong finisherClientId)
        {
            if (victimHealth == null || MatchManager.Instance == null
                || (MatchManager.Instance.CurrentMatchMode != MatchMode.BattleRoyaleDuo
                    && MatchManager.Instance.CurrentMatchMode != MatchMode.BattleRoyaleSquad))
                return finisherClientId;

            ulong originalKnocker = victimHealth.LastKnockAttackerClientId;
            if (originalKnocker == ulong.MaxValue || originalKnocker == finisherClientId)
                return finisherClientId;

            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null
                || !manager.ConnectedClients.TryGetValue(originalKnocker, out NetworkClient knockerClient)
                || knockerClient.PlayerObject == null
                || !manager.ConnectedClients.TryGetValue(finisherClientId, out NetworkClient finisherClient)
                || finisherClient.PlayerObject == null)
                return finisherClientId;

            PlayerNetworkController knocker = knockerClient.PlayerObject.GetComponent<PlayerNetworkController>();
            PlayerNetworkController finisher = finisherClient.PlayerObject.GetComponent<PlayerNetworkController>();
            return knocker != null && finisher != null && knocker.NetTeamId.Value == finisher.NetTeamId.Value
                ? originalKnocker
                : finisherClientId;
        }

        private void AwardKillToClient(ulong clientId)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
                && client.PlayerObject != null
                && client.PlayerObject.GetComponent<PlayerNetworkController>() is PlayerNetworkController creditedPlayer)
                creditedPlayer.NetKills.Value += 1;
            else if (clientId == OwnerClientId)
                NetKills.Value += 1;
        }

        private void OnServerArmorChanged(float current, float max) => NetArmor.Value = current;
        private void OnServerKnockedDown()
        {
            NetIsKnockedDown.Value = true;
            if (health != null && health.LastAttackerClientId != ulong.MaxValue)
                ServerKnockConfirmed?.Invoke(health.LastAttackerClientId, OwnerClientId);
        }
        private void OnServerRevived() => NetIsKnockedDown.Value = false;
        private void OnServerDied()
        {
            NetIsDead.Value = true;
            NetIsKnockedDown.Value = false;
        }

        private void OnServerRespawned()
        {
            NetIsDead.Value = false;
            NetIsKnockedDown.Value = false;
            NetHealth.Value = health != null ? health.CurrentHealth : 100f;
            NetArmor.Value = 0f;
        }

        private void OnReplicatedHealthChanged(float prev, float next)
        {
            if (!IsServer && health != null)
            {
                bool dead = Time.unscaledTime >= ignoreReplicatedDeathUntilUnscaled && NetIsDead.Value;
                health.ApplyReplicatedState(next, NetArmor.Value, NetIsKnockedDown.Value, dead);
            }
        }

        private void OnReplicatedArmorChanged(float prev, float next)
        {
            if (!IsServer && health != null)
            {
                bool dead = Time.unscaledTime >= ignoreReplicatedDeathUntilUnscaled && NetIsDead.Value;
                health.ApplyReplicatedState(NetHealth.Value, next, NetIsKnockedDown.Value, dead);
            }
        }

        private void OnReplicatedDeathChanged(bool prev, bool next)
        {
            if (Time.unscaledTime < ignoreReplicatedDeathUntilUnscaled && next)
                return;
            if (!IsServer && health != null)
                health.ApplyReplicatedState(NetHealth.Value, NetArmor.Value, NetIsKnockedDown.Value, next);
            if (!IsOwner && weaponController != null)
                weaponController.SetDeadState(next);
            if (animationDriver != null)
                animationDriver.SetDead(next);
        }

        private void OnReplicatedKnockdownChanged(bool prev, bool next)
        {
            if (!IsServer && health != null)
            {
                bool dead = Time.unscaledTime >= ignoreReplicatedDeathUntilUnscaled && NetIsDead.Value;
                health.ApplyReplicatedState(NetHealth.Value, NetArmor.Value, next, dead);
            }
        }

        private void OnParachutingChanged(bool previous, bool current)
        {
            if (motor != null && IsOwner)
                motor.SetParachuteMode(current);
            parachuteVisual?.SetDeployed(current);
            if (!current)
                parachuteLandingRequested = false;
        }

        [Rpc(SendTo.Server)]
        private void ReportParachuteLandedRpc()
        {
            if (!IsServer || !NetIsParachuting.Value)
                return;
            NetIsParachuting.Value = false;
        }

        private void OnReplicatedWeaponSlotChanged(byte prev, byte next)
        {
            if (!IsOwner && weaponController != null && Enum.IsDefined(typeof(WeaponSlot), next))
                weaponController.SelectSlot((WeaponSlot)next, notifyNetwork: false);
        }

        private void OnReplicatedLoadoutChanged(byte prev, byte next) => ApplyReplicatedLoadout();

        private void ApplyReplicatedLoadout()
        {
            if (weaponController == null)
                return;

            WeaponId primary = Enum.IsDefined(typeof(WeaponId), NetLoadoutPrimaryWeapon.Value)
                ? (WeaponId)NetLoadoutPrimaryWeapon.Value
                : WeaponId.AssaultRifle;
            WeaponId secondary = Enum.IsDefined(typeof(WeaponId), NetLoadoutSecondaryWeapon.Value)
                ? (WeaponId)NetLoadoutSecondaryWeapon.Value
                : WeaponId.SMG;

            weaponController.ConfigureMatchLoadout(primary, secondary, notifyNetwork: false);
            if (!IsOwner && Enum.IsDefined(typeof(WeaponSlot), NetActiveSlot.Value))
                weaponController.SelectSlot((WeaponSlot)NetActiveSlot.Value, notifyNetwork: false);
            if (!IsOwner)
                ApplyRemoteVisualLayer();
        }
    }
}
