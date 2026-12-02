using System;
using SixArena.Combat;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Player;
using Unity.Netcode;
using UnityEngine;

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
    /// Server-authoritative player NetworkBehaviour coordinating NGO ownership,
    /// compressed state sync, server-validated hit registration, and remote player interpolation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerNetworkController : NetworkBehaviour
    {
        [Header("Player Components")]
        [SerializeField] private CharacterOwnership ownership;
        [SerializeField] private CharacterInputSource inputSource;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private CharacterAnimationDriver animationDriver;
        [SerializeField] private CharacterHealth health;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private LocalCharacterDriver localDriver;

        [Header("Network Sync Settings")]
        [SerializeField, Range(5f, 30f)] private float networkSendRateHz = 20f;
        [SerializeField, Min(1f)] private float remotePositionLerpSpeed = 16f;
        [SerializeField, Min(1f)] private float remoteRotationLerpSpeed = 18f;
        [SerializeField] private LayerMask serverHitMask = ~0;

        public readonly NetworkVariable<NetworkPlayerNameData> NetPlayerName = new NetworkVariable<NetworkPlayerNameData>(
            new NetworkPlayerNameData("Operator"),
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetCharacterIndex = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetHealth = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> NetArmor = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> NetIsDead = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> NetIsKnockedDown = new NetworkVariable<bool>(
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

        private readonly RaycastHit[] serverHits = new RaycastHit[16];
        private float nextSyncTime;
        private float lastServerFireTime;
        private Vector3 lastSentPosition;
        private float lastSentYaw;
        private Vector2 lastSentMove;
        private byte lastSentFlags;

        public static event Action<ulong, ulong, WeaponId> ServerKillConfirmed;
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
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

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
            }
            if (motor != null)
                motor.enabled = isLocalOwner;

            if (weaponController != null)
            {
                weaponController.SetExternalNetworkAuthority(true);
                if (isLocalOwner)
                {
                    weaponController.ExternalNetworkFireHandler = HandleLocalWeaponFire;
                    weaponController.ExternalNetworkSlotSwitchHandler = HandleLocalSlotSwitch;
                    weaponController.ExternalNetworkReloadHandler = HandleLocalReload;
                }
            }

            if (IsServer)
            {
                NetPosition.Value = transform.position;
                NetYaw.Value = transform.eulerAngles.y;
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
            NetActiveSlot.OnValueChanged += OnReplicatedWeaponSlotChanged;
            NetLoadoutPrimaryWeapon.OnValueChanged += OnReplicatedLoadoutChanged;
            NetLoadoutSecondaryWeapon.OnValueChanged += OnReplicatedLoadoutChanged;

            ApplyReplicatedLoadout();

            if (!isLocalOwner)
                ApplyRemoteVisualLayer();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && health != null)
            {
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
                SyncOwnerMovementToServer();
            else
                InterpolateRemotePlayer();
        }

        private void SyncOwnerMovementToServer()
        {
            if (Time.time < nextSyncTime)
                return;

            nextSyncTime = Time.time + (1f / Mathf.Max(5f, networkSendRateHz));
            Vector3 pos = transform.position;
            float yaw = transform.eulerAngles.y;
            Vector2 move = motor != null ? motor.LocalMoveInput : Vector2.zero;
            byte flags = BuildStanceFlags();

            bool changed = Vector3.SqrMagnitude(pos - lastSentPosition) > 0.0004f
                || Mathf.Abs(Mathf.DeltaAngle(yaw, lastSentYaw)) > 1.2f
                || Vector2.SqrMagnitude(move - lastSentMove) > 0.002f
                || flags != lastSentFlags;

            if (!changed)
                return;

            lastSentPosition = pos;
            lastSentYaw = yaw;
            lastSentMove = move;
            lastSentFlags = flags;
            SubmitMovementStateRpc(pos, yaw, move, flags);
        }

        private void InterpolateRemotePlayer()
        {
            float dt = Time.deltaTime;
            transform.position = Vector3.Lerp(transform.position, NetPosition.Value, remotePositionLerpSpeed * dt);
            Quaternion targetRot = Quaternion.Euler(0f, NetYaw.Value, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, remoteRotationLerpSpeed * dt);

            if (animationDriver != null && animationDriver.Animator != null)
            {
                byte flags = NetStanceFlags.Value;
                var fakeCmd = new CharacterCommand
                {
                    Move = NetMoveInput.Value,
                    SprintHeld = (flags & (1 << 3)) != 0,
                    AimHeld = (flags & (1 << 4)) != 0,
                    CrouchHeld = (flags & (1 << 1)) != 0
                };
                if (motor != null)
                    animationDriver.Synchronize(fakeCmd, motor, dt);
                if (weaponController != null)
                    animationDriver.SetWeaponState(
                        weaponController.GetAnimationWeaponType(),
                        weaponController.HasWeaponEquipped,
                        weaponController.LeftHandIkTarget,
                        weaponController.RightHandIkTarget);
            }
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
                SubmitWeaponFireRpc(origin, direction.normalized, (byte)weaponId);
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

        [Rpc(SendTo.Server)]
        private void SubmitMovementStateRpc(Vector3 position, float yaw, Vector2 moveInput, byte stanceFlags)
        {
            // Basic server-side anti-teleport speed validation
            float maxAllowedStep = 14f * (1f / Mathf.Max(5f, networkSendRateHz) + 0.25f);
            if (Vector3.Distance(NetPosition.Value, position) <= maxAllowedStep || NetPosition.Value == Vector3.zero)
            {
                NetPosition.Value = position;
                transform.position = position;
            }

            NetYaw.Value = yaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            NetMoveInput.Value = Vector2.ClampMagnitude(moveInput, 1f);
            NetStanceFlags.Value = stanceFlags;
        }

        [Rpc(SendTo.Server)]
        private void SubmitSlotSwitchRpc(byte slotByte)
        {
            if (health != null && health.IsDead)
                return;

            NetActiveSlot.Value = slotByte;
            if (weaponController != null && Enum.IsDefined(typeof(WeaponSlot), slotByte))
                weaponController.SelectSlot((WeaponSlot)slotByte);
            BroadcastSlotSwitchRpc(slotByte);
        }

        [Rpc(SendTo.Server)]
        private void SubmitReloadRpc()
        {
            if (health != null && (health.IsDead || health.IsKnockedDown))
                return;

            BroadcastReloadRpc();
        }

        [Rpc(SendTo.Server)]
        private void SubmitWeaponFireRpc(Vector3 origin, Vector3 direction, byte weaponIdByte, RpcParams rpcParams = default)
        {
            if (health != null && (health.IsDead || health.IsKnockedDown))
                return;

            // Server anti-cheat: origin proximity + fire rate gate
            Vector3 expectedCenter = transform.position + Vector3.up * 1.55f;
            if (Vector3.Distance(origin, expectedCenter) > 4.0f)
                origin = expectedCenter;

            WeaponId weaponId = (WeaponId)weaponIdByte;
            WeaponStatsSO stats = WeaponManager.Instance != null ? WeaponManager.Instance.GetWeapon(weaponId) : null;
            float minInterval = stats != null ? stats.SecondsBetweenShots * 0.85f : 0.06f;
            if (Time.time - lastServerFireTime < minInterval)
                return;
            lastServerFireTime = Time.time;

            float maxRange = stats != null ? stats.maxRangeMeters : 200f;
            int hitCount = Physics.RaycastNonAlloc(origin, direction.normalized, serverHits, maxRange, serverHitMask, QueryTriggerInteraction.Ignore);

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

            Vector3 endPoint = hitAny ? bestHit.point : origin + direction.normalized * maxRange;
            BroadcastShotVisualsRpc(origin, endPoint, hitAny);

            if (!hitAny)
                return;

            HitZone zone = HitZone.Body;
            HitboxZone hitbox = bestHit.collider.GetComponent<HitboxZone>();
            if (hitbox != null)
                zone = hitbox.Zone;
            else if (bestHit.collider.CompareTag(GameConstants.TagHitboxHead))
                zone = HitZone.Head;
            else if (bestHit.collider.CompareTag(GameConstants.TagHitboxLimb))
                zone = HitZone.Limb;

            float dmg = stats != null ? stats.EvaluateDamage(bestHit.distance, zone) : 25f;
            float armorPen = stats != null ? stats.armorPenetrationRatio : 0.5f;

            CharacterHealth victimHealth = hitbox != null ? hitbox.OwnerHealth : bestHit.collider.GetComponentInParent<CharacterHealth>();
            if (victimHealth != null && victimHealth != health)
            {
                bool applied = victimHealth.ApplyDamage(dmg, armorPen, OwnerClientId);
                if (applied)
                {
                    NetDamageDealt.Value += dmg;
                    bool killed = victimHealth.IsDead;
                    if (killed)
                    {
                        NetKills.Value += 1;
                        PlayerNetworkController victimNet = victimHealth.GetComponent<PlayerNetworkController>();
                        ulong victimId = victimNet != null ? victimNet.OwnerClientId : 0;
                        ServerKillConfirmed?.Invoke(OwnerClientId, victimId, weaponId);
                    }

                    NotifyHitMarkerRpc((byte)zone, dmg, killed, RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
                }
            }
        }

        [Rpc(SendTo.NotOwner)]
        private void BroadcastShotVisualsRpc(Vector3 origin, Vector3 endPoint, bool hitAny)
        {
            if (animationDriver != null)
                animationDriver.TriggerFire();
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
                weaponController.SelectSlot((WeaponSlot)slotByte);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyHitMarkerRpc(byte zoneByte, float damage, bool killed, RpcParams rpcParams = default)
        {
            LocalHitMarkerConfirmed?.Invoke((HitZone)zoneByte, damage, killed);
        }

        private void ApplyRemoteVisualLayer()
        {
            int remoteLayer = LayerMask.NameToLayer(GameConstants.LayerRemotePlayerModel);
            if (remoteLayer < 0)
                return;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                r.gameObject.layer = remoteLayer;
        }

        private void OnServerHealthChanged(float current, float max) => NetHealth.Value = current;
        private void OnServerArmorChanged(float current, float max) => NetArmor.Value = current;
        private void OnServerKnockedDown() => NetIsKnockedDown.Value = true;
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
                health.ApplyReplicatedState(next, NetArmor.Value, NetIsKnockedDown.Value, NetIsDead.Value);
        }

        private void OnReplicatedArmorChanged(float prev, float next)
        {
            if (!IsServer && health != null)
                health.ApplyReplicatedState(NetHealth.Value, next, NetIsKnockedDown.Value, NetIsDead.Value);
        }

        private void OnReplicatedDeathChanged(bool prev, bool next)
        {
            if (!IsServer && health != null)
                health.ApplyReplicatedState(NetHealth.Value, NetArmor.Value, NetIsKnockedDown.Value, next);
            if (animationDriver != null)
                animationDriver.SetDead(next);
        }

        private void OnReplicatedKnockdownChanged(bool prev, bool next)
        {
            if (!IsServer && health != null)
                health.ApplyReplicatedState(NetHealth.Value, NetArmor.Value, next, NetIsDead.Value);
        }

        private void OnReplicatedWeaponSlotChanged(byte prev, byte next)
        {
            if (!IsOwner && weaponController != null && Enum.IsDefined(typeof(WeaponSlot), next))
                weaponController.SelectSlot((WeaponSlot)next);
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
                weaponController.SelectSlot((WeaponSlot)NetActiveSlot.Value);
            if (!IsOwner)
                ApplyRemoteVisualLayer();
        }
    }
}
