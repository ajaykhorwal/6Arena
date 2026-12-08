using System;
using System.Collections.Generic;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Player;
using SixArena.Settings;
using UnityEngine;

namespace SixArena.Combat
{
    public struct WeaponShotReport
    {
        public Vector3 Origin;
        public Vector3 Direction;
        public WeaponId WeaponId;
        public HitZone HitZone;
        public float Damage;
        public bool HitConfirmed;
        public bool TargetKilled;
    }

    [DisallowMultipleComponent]
    public sealed class WeaponController : MonoBehaviour
    {
        [Header("Legacy Prototype Fallback")]
        [SerializeField] private WeaponData weaponData;

        [Header("Modular BR Loadout")]
        [SerializeField] private WeaponStatsSO defaultPrimaryWeapon;
        [SerializeField] private WeaponStatsSO defaultSecondaryWeapon;
        [SerializeField] private WeaponStatsSO defaultMeleeWeapon;
        [SerializeField] private WeaponStatsSO defaultThrowableWeapon;

        [Header("Pre-Match 4-Gun Catalog")]
        [SerializeField] private WeaponStatsSO ak47Stats;
        [SerializeField] private WeaponStatsSO awmStats;
        [SerializeField] private WeaponStatsSO umpStats;
        [SerializeField] private WeaponStatsSO kattaShotgunStats;

        [Header("References & FX")]
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private CharacterMotor motor;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform tpsWeaponMount;
        [SerializeField] private Transform tpsBackPrimaryMount;
        [SerializeField] private Transform tpsBackSecondaryMount;
        [SerializeField] private Transform fpsWeaponAnchor;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private ParticleSystem impactEffect;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip fireClip;
        [SerializeField] private AudioClip reloadClip;
        [SerializeField] private AudioClip emptyClip;
        [SerializeField] private GrenadeProjectile grenadePrefab;
        [SerializeField] private LayerMask hitMask = ~0;
        private readonly Dictionary<WeaponSlot, EquippedWeaponInstance> slots = new Dictionary<WeaponSlot, EquippedWeaponInstance>();
        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private readonly Collider[] meleeBuffer = new Collider[16];
        private readonly List<Vector3> grenadePreviewPoints = new List<Vector3>(26);

        private WeaponSlot activeSlot = WeaponSlot.Primary;
        private WeaponSlot lastArmedSlot = WeaponSlot.Primary;
        private GameObject activeWorldVisual;
        private GameObject backPrimaryVisual;
        private GameObject backSecondaryVisual;
        private WeaponVisualRig activeVisualRig;
        private float nextFireTime;
        private float reloadTimeRemaining;
        private float equipLockRemaining;
        private float totalEquipDuration = 0.35f;
        private float inspectTimeRemaining;
        private float scopeBlend;
        private int burstShotsRemaining;
        private int legacyMagazineAmmo;
        private int legacyReserveAmmo;
        private bool isReloading;
        private bool isAiming;
        private bool serverAuthorityHandledExternally;
        private Vector3 tpsMountBaseLocalPos;
        private Quaternion tpsMountBaseLocalRot = Quaternion.identity;
        private bool tpsMountBaseCaptured;
        private float tpsRecoilKick;
        private float tpsAimPoseBlend;
        private float tpsReloadPoseBlend;
        private float tpsFireAimHoldTimer;
        private float tpsMeleeSwingTimer;
        private bool isHoldingGrenadeAim;
        private LineRenderer grenadePreviewLine;
        private Material grenadePreviewMat;
        private Animator ownerAnimator;
        private bool cachedTpsCanAim;
        private bool cachedTpsReloading;
        private bool cachedTpsSwitching;
        private Vector3 externalRemoteAimDir;
        private bool hasExternalRemoteAimDir;
        private bool isDead;

        public WeaponData WeaponData => weaponData;
        public WeaponSlot ActiveSlot => activeSlot;
        public EquippedWeaponInstance ActiveWeapon => activeSlot == WeaponSlot.Unarmed ? null : (slots.TryGetValue(activeSlot, out EquippedWeaponInstance inst) ? inst : null);
        public WeaponStatsSO ActiveStats => ActiveWeapon?.stats;
        public EquippedWeaponInstance PrimarySlotWeapon => slots.TryGetValue(WeaponSlot.Primary, out EquippedWeaponInstance inst) ? inst : null;
        public EquippedWeaponInstance SecondarySlotWeapon => slots.TryGetValue(WeaponSlot.Secondary, out EquippedWeaponInstance inst) ? inst : null;
        public EquippedWeaponInstance MeleeSlotWeapon => slots.TryGetValue(WeaponSlot.Melee, out EquippedWeaponInstance inst) ? inst : null;
        public EquippedWeaponInstance ThrowableSlotWeapon => slots.TryGetValue(WeaponSlot.Throwable, out EquippedWeaponInstance inst) ? inst : null;
        public int GrenadeCount => ThrowableSlotWeapon != null ? ThrowableSlotWeapon.magazineAmmo : 0;
        public int MaxGrenadeCount => ThrowableSlotWeapon != null ? ResolveGrenadeCapacity(ThrowableSlotWeapon) : 2;
        public bool HasUnlimitedAmmo => true;
        public int MagazineAmmo => ActiveWeapon != null ? ActiveWeapon.magazineAmmo : legacyMagazineAmmo;
        public int ReserveAmmo => HasUnlimitedAmmo ? 999 : (ActiveWeapon != null ? ActiveWeapon.reserveAmmo : legacyReserveAmmo);
        public bool IsReloading => isReloading;
        public bool IsAiming => isAiming;
        public bool IsUnarmed => activeSlot == WeaponSlot.Unarmed;
        public bool IsSwitchingWeapon => equipLockRemaining > 0f;
        public bool IsInspecting => inspectTimeRemaining > 0f;
        public bool HasWeaponEquipped => activeSlot != WeaponSlot.Unarmed && ((ActiveWeapon != null && ActiveWeapon.IsValid) || weaponData != null);
        public bool IsScopedWeapon => ActiveStats != null && ActiveStats.usesMagnifiedScope;
        public float ScopeBlend => scopeBlend;
        public WeaponVisualRig ActiveVisualRig => activeVisualRig;
        public bool IsHoldingGrenadeAim => isHoldingGrenadeAim;
        private bool UseFpsViewmodel => cameraController != null && (cameraController.ShouldUseFirstPersonViewmodel || cameraController.IsFirstPerson);
        public Transform LeftHandIkTarget => (!UseFpsViewmodel && HasWeaponEquipped && !isReloading && !IsSwitchingWeapon) ? activeVisualRig?.LeftHandGripTarget : null;
        public Transform RightHandIkTarget => (!UseFpsViewmodel && HasWeaponEquipped && !IsSwitchingWeapon) ? activeVisualRig?.RightHandGripTarget : null;
        public float SwitchProgress => totalEquipDuration > 0.01f ? Mathf.Clamp01(1f - equipLockRemaining / totalEquipDuration) : 1f;

        public void SetFpsWeaponAnchor(Transform anchor)
        {
            fpsWeaponAnchor = anchor;
            RefreshActiveVisual();
        }

        public float ReloadProgress
        {
            get
            {
                if (!isReloading) return 0f;
                float duration = ActiveWeapon != null ? ActiveWeapon.EffectiveReloadDuration : (weaponData != null ? weaponData.ReloadDuration : 1f);
                return Mathf.Clamp01(1f - reloadTimeRemaining / Mathf.Max(0.1f, duration));
            }
        }

        public event Action<WeaponSlot, EquippedWeaponInstance> ActiveWeaponChanged;
        public event Action<HitZone, float, bool> HitConfirmed;
        public event Action<WeaponShotReport> ShotExecuted;
        public event Action ReloadStarted;
        public event Action<WeaponId> WeaponDropped;
        public Action<Vector3, Vector3, WeaponId> ExternalNetworkFireHandler;
        public Action<Vector3, Vector3[], WeaponId, Vector3> ExternalNetworkFireBatchHandler;
        public Action<Vector3, Vector3, WeaponId> ExternalNetworkMeleeHandler;
        public Action<Vector3, Vector3, WeaponId> ExternalNetworkGrenadeHandler;
        public Action<WeaponSlot> ExternalNetworkSlotSwitchHandler;
        public Action ExternalNetworkReloadHandler;

        private void Awake()
        {
            if (cameraController == null)
                cameraController = GetComponent<ThirdPersonCameraController>();
            if (motor == null)
                motor = GetComponent<CharacterMotor>();
            ownerAnimator = GetComponent<Animator>();

            CaptureTpsMountBasePose();
            InitializeLoadout();
        }

        private void OnEnable()
        {
            if (cameraController != null)
            {
                cameraController.PerspectiveChanged += OnPerspectiveChanged;
                cameraController.ViewmodelModeChanged += OnViewmodelModeChanged;
            }
        }

        private void OnDisable()
        {
            if (cameraController != null)
            {
                cameraController.PerspectiveChanged -= OnPerspectiveChanged;
                cameraController.ViewmodelModeChanged -= OnViewmodelModeChanged;
            }
            SetGrenadePreviewVisible(false);
        }

        private void OnDestroy()
        {
            if (grenadePreviewLine != null)
                Destroy(grenadePreviewLine.gameObject);
            if (grenadePreviewMat != null)
                Destroy(grenadePreviewMat);
        }

        private void OnPerspectiveChanged(CameraPerspectiveMode _) => RefreshActiveVisual();
        private void OnViewmodelModeChanged(bool _) => RefreshActiveVisual();

        public void SetExternalNetworkAuthority(bool handledByNetworkServer)
        {
            serverAuthorityHandledExternally = handledByNetworkServer;
        }

        public void SetDeadState(bool dead)
        {
            isDead = dead;
            if (dead)
            {
                isReloading = false;
                isAiming = false;
                isHoldingGrenadeAim = false;
                SetGrenadePreviewVisible(false);
                burstShotsRemaining = 0;
                equipLockRemaining = 0f;
                scopeBlend = 0f;
                DestroyVisual(ref activeWorldVisual);
                activeVisualRig = null;
            }
            else
            {
                RefreshActiveVisual();
            }
        }

        public void InitializeLoadout()
        {
            PlayerUserSettings s = PlayerProfileService.Settings;
            ConfigureMatchLoadout(s.selectedPrimaryWeaponId, s.selectedSecondaryWeaponId, notifyNetwork: false);
        }

        public void ConfigureMatchLoadout(WeaponId primaryId, WeaponId secondaryId, bool notifyNetwork = false)
        {
            WeaponStatsSO primaryStats = ResolveLoadoutWeapon(primaryId, WeaponSlot.Primary) ?? defaultPrimaryWeapon;
            WeaponStatsSO secondaryStats = ResolveLoadoutWeapon(secondaryId, WeaponSlot.Secondary) ?? defaultSecondaryWeapon;

            slots.Clear();
            if (primaryStats != null) slots[WeaponSlot.Primary] = new EquippedWeaponInstance(primaryStats);
            if (secondaryStats != null) slots[WeaponSlot.Secondary] = new EquippedWeaponInstance(secondaryStats);
            WeaponStatsSO meleeStats = defaultMeleeWeapon != null ? defaultMeleeWeapon : (WeaponManager.Instance != null ? WeaponManager.Instance.GetWeapon(WeaponId.CombatKnife) : null);
            WeaponStatsSO throwStats = defaultThrowableWeapon != null ? defaultThrowableWeapon : (WeaponManager.Instance != null ? WeaponManager.Instance.GetWeapon(WeaponId.FragGrenade) : null);
            if (meleeStats != null) slots[WeaponSlot.Melee] = new EquippedWeaponInstance(meleeStats);
            if (throwStats != null) slots[WeaponSlot.Throwable] = new EquippedWeaponInstance(throwStats);

            if (slots.ContainsKey(WeaponSlot.Primary))
                activeSlot = WeaponSlot.Primary;
            else if (slots.ContainsKey(WeaponSlot.Secondary))
                activeSlot = WeaponSlot.Secondary;
            else if (slots.ContainsKey(WeaponSlot.Melee))
                activeSlot = WeaponSlot.Melee;
            else
                activeSlot = WeaponSlot.Unarmed;

            lastArmedSlot = activeSlot == WeaponSlot.Unarmed ? WeaponSlot.Primary : activeSlot;
            scopeBlend = 0f;
            equipLockRemaining = 0f;

            InitializeAmmo();
            RefreshActiveVisual();
            if (notifyNetwork)
                ExternalNetworkSlotSwitchHandler?.Invoke(activeSlot);
            ActiveWeaponChanged?.Invoke(activeSlot, ActiveWeapon);
        }

        private WeaponStatsSO ResolveLoadoutWeapon(WeaponId id, WeaponSlot targetSlot)
        {
            WeaponStatsSO matched = id switch
            {
                WeaponId.AssaultRifle => ak47Stats,
                WeaponId.SniperRifle => awmStats,
                WeaponId.SMG => umpStats,
                WeaponId.Shotgun => kattaShotgunStats,
                _ => null
            };

            if (matched == null && WeaponManager.Instance != null)
                matched = WeaponManager.Instance.GetWeapon(id);

            if (matched == null)
                matched = targetSlot == WeaponSlot.Primary ? defaultPrimaryWeapon : defaultSecondaryWeapon;

            return matched;
        }

        public WeaponStatsSO ResolveWeaponStatsById(WeaponId id)
        {
            if (ActiveStats != null && ActiveStats.weaponId == id)
                return ActiveStats;
            if (PrimarySlotWeapon?.stats != null && PrimarySlotWeapon.stats.weaponId == id)
                return PrimarySlotWeapon.stats;
            if (SecondarySlotWeapon?.stats != null && SecondarySlotWeapon.stats.weaponId == id)
                return SecondarySlotWeapon.stats;
            return id switch
            {
                WeaponId.AssaultRifle => ak47Stats != null ? ak47Stats : defaultPrimaryWeapon,
                WeaponId.SniperRifle => awmStats != null ? awmStats : defaultPrimaryWeapon,
                WeaponId.SMG => umpStats != null ? umpStats : defaultSecondaryWeapon,
                WeaponId.Shotgun => kattaShotgunStats != null ? kattaShotgunStats : defaultSecondaryWeapon,
                WeaponId.CombatKnife => defaultMeleeWeapon,
                WeaponId.FragGrenade => defaultThrowableWeapon,
                _ => WeaponManager.Instance != null ? WeaponManager.Instance.GetWeapon(id) : null
            };
        }

        public void InitializeAmmo()
        {
            foreach (EquippedWeaponInstance inst in slots.Values)
            {
                if (inst?.stats == null) continue;
                if (inst.stats.category == WeaponCategory.Grenade)
                {
                    inst.magazineAmmo = ResolveGrenadeCapacity(inst);
                    inst.reserveAmmo = 0;
                }
                else
                {
                    inst.magazineAmmo = inst.EffectiveMagazineCapacity;
                    inst.reserveAmmo = inst.stats.startingReserveAmmo;
                }
            }

            if (weaponData != null)
            {
                legacyMagazineAmmo = weaponData.MagazineSize;
                legacyReserveAmmo = weaponData.StartingReserve;
            }
            else
            {
                legacyMagazineAmmo = 0;
                legacyReserveAmmo = 0;
            }

            nextFireTime = 0f;
            reloadTimeRemaining = 0f;
            burstShotsRemaining = 0;
            isReloading = false;
        }

        private static int ResolveGrenadeCapacity(EquippedWeaponInstance nadeInst)
        {
            if ((SixArena.Multiplayer.MatchManager.Instance != null && SixArena.Multiplayer.MatchManager.Instance.IsTeamDeathmatch) ||
                (SixArena.Multiplayer.LobbyManager.Instance != null && SixArena.Multiplayer.LobbyManager.Instance.SelectedMatchMode == MatchMode.TeamDeathmatch))
                return 1;
            int cap = nadeInst?.stats != null ? nadeInst.stats.magazineCapacity : 2;
            return Mathf.Clamp(cap, 1, 2);
        }

        public bool EquipWeapon(WeaponStatsSO stats, int? magazineOverride = null, int? reserveOverride = null, bool switchToSlot = true)
        {
            if (stats == null)
                return false;

            var instance = new EquippedWeaponInstance(stats, magazineOverride, reserveOverride);
            slots[stats.slot] = instance;
            if (switchToSlot)
                SelectSlot(stats.slot);
            else if (stats.slot == activeSlot)
            {
                RefreshActiveVisual();
                ActiveWeaponChanged?.Invoke(activeSlot, instance);
            }

            return true;
        }

        public bool AddAmmo(WeaponSlot slot, int amount)
        {
            if (amount <= 0 || !slots.TryGetValue(slot, out EquippedWeaponInstance inst) || inst == null)
                return false;

            inst.reserveAmmo += amount;
            return true;
        }

        public WeaponAttachmentSO EquipAttachment(WeaponAttachmentSO attachment)
        {
            if (attachment == null || ActiveWeapon == null)
                return null;

            WeaponAttachmentSO previous = ActiveWeapon.EquipAttachment(attachment);
            ActiveWeapon.magazineAmmo = Mathf.Min(ActiveWeapon.magazineAmmo, ActiveWeapon.EffectiveMagazineCapacity);
            ActiveWeaponChanged?.Invoke(activeSlot, ActiveWeapon);
            return previous;
        }

        public EquippedWeaponInstance DropActiveWeapon()
        {
            if (!slots.TryGetValue(activeSlot, out EquippedWeaponInstance dropped) || dropped == null)
                return null;

            slots.Remove(activeSlot);
            WeaponDropped?.Invoke(dropped.stats != null ? dropped.stats.weaponId : WeaponId.None);
            isReloading = false;
            burstShotsRemaining = 0;

            if (slots.ContainsKey(WeaponSlot.Primary)) SelectSlot(WeaponSlot.Primary);
            else if (slots.ContainsKey(WeaponSlot.Secondary)) SelectSlot(WeaponSlot.Secondary);
            else if (slots.ContainsKey(WeaponSlot.Melee)) SelectSlot(WeaponSlot.Melee);
            else RefreshActiveVisual();

            return dropped;
        }

        public void ToggleHolster()
        {
            if (activeSlot != WeaponSlot.Unarmed)
            {
                lastArmedSlot = activeSlot;
                SelectSlot(WeaponSlot.Unarmed);
                return;
            }

            if (slots.ContainsKey(lastArmedSlot))
                SelectSlot(lastArmedSlot);
            else if (slots.ContainsKey(WeaponSlot.Primary))
                SelectSlot(WeaponSlot.Primary);
            else if (slots.ContainsKey(WeaponSlot.Secondary))
                SelectSlot(WeaponSlot.Secondary);
        }

        public bool SelectSlot(WeaponSlot slot)
        {
            return SelectSlot(slot, notifyNetwork: true);
        }

        public bool SelectSlot(WeaponSlot slot, bool notifyNetwork)
        {
            if (slot == WeaponSlot.Unarmed)
            {
                if (activeSlot == WeaponSlot.Unarmed)
                    return true;

                lastArmedSlot = activeSlot;
                activeSlot = WeaponSlot.Unarmed;
                isReloading = false;
                isAiming = false;
                scopeBlend = 0f;
                burstShotsRemaining = 0;
                totalEquipDuration = 0.30f;
                equipLockRemaining = totalEquipDuration;
                inspectTimeRemaining = 0f;

                RefreshActiveVisual();
                UpdateCameraFov(null);
                if (notifyNetwork)
                    ExternalNetworkSlotSwitchHandler?.Invoke(slot);
                ActiveWeaponChanged?.Invoke(activeSlot, null);
                return true;
            }

            if (!slots.TryGetValue(slot, out EquippedWeaponInstance target) || target == null || !target.IsValid)
                return false;

            if (slot == WeaponSlot.Throwable && target.magazineAmmo <= 0)
            {
                PlayEffect(emptyClip);
                return false;
            }

            if (activeSlot == slot && (!notifyNetwork || equipLockRemaining <= 0f))
                return true;

            isHoldingGrenadeAim = false;
            SetGrenadePreviewVisible(false);
            activeSlot = slot;
            lastArmedSlot = slot;
            isReloading = false;
            burstShotsRemaining = 0;
            totalEquipDuration = Mathf.Max(0.22f, target.stats.equipDurationSeconds);
            equipLockRemaining = totalEquipDuration;
            inspectTimeRemaining = 0f;

            if (target.stats.equipClip != null)
                PlayEffect(target.stats.equipClip);

            RefreshActiveVisual();
            if (notifyNetwork)
                ExternalNetworkSlotSwitchHandler?.Invoke(slot);
            ActiveWeaponChanged?.Invoke(activeSlot, target);
            return true;
        }

        public void Simulate(CharacterCommand command)
        {
            if (!enabled)
                return;

            if (command.HolsterTogglePressed) ToggleHolster();
            else if (command.PrimaryWeaponPressed) SelectSlot(WeaponSlot.Primary);
            else if (command.SecondaryWeaponPressed) SelectSlot(WeaponSlot.Secondary);
            else if (command.MeleeWeaponPressed) SelectSlot(WeaponSlot.Melee);
            else if (command.GrenadeWeaponPressed) SelectSlot(WeaponSlot.Throwable);

            if (equipLockRemaining > 0f)
                equipLockRemaining = Mathf.Max(0f, equipLockRemaining - Time.deltaTime);
            if (inspectTimeRemaining > 0f)
                inspectTimeRemaining = Mathf.Max(0f, inspectTimeRemaining - Time.deltaTime);
            if (tpsFireAimHoldTimer > 0f)
                tpsFireAimHoldTimer = Mathf.Max(0f, tpsFireAimHoldTimer - Time.deltaTime);
            if (tpsMeleeSwingTimer > 0f)
                tpsMeleeSwingTimer = Mathf.Max(0f, tpsMeleeSwingTimer - Time.deltaTime);

            EquippedWeaponInstance active = ActiveWeapon;
            if (activeSlot == WeaponSlot.Unarmed || (active == null && weaponData == null))
            {
                isAiming = false;
                isHoldingGrenadeAim = false;
                SetGrenadePreviewVisible(false);
                tpsFireAimHoldTimer = 0f;
                scopeBlend = Mathf.MoveTowards(scopeBlend, 0f, Time.deltaTime * 8f);
                UpdateCameraFov(null);
                SetTpsMountTargetState(false, false, IsSwitchingWeapon);
                return;
            }

            if (active == null || active.stats == null || active.stats.category != WeaponCategory.Grenade)
            {
                isHoldingGrenadeAim = false;
                SetGrenadePreviewVisible(false);
            }

            if (command.FireModePressed && active != null)
                active.CycleFireMode();

            if (command.InspectPressed && !isReloading && !command.AimHeld)
                inspectTimeRemaining = 1.6f;

            isAiming = !isReloading && !IsSwitchingWeapon && command.AimHeld && (active == null || active.stats.category != WeaponCategory.Melee);
            float targetScope = (isAiming && active != null && active.stats != null && active.stats.usesMagnifiedScope) ? 1f : 0f;
            scopeBlend = Mathf.MoveTowards(scopeBlend, targetScope, Time.deltaTime * (targetScope > scopeBlend ? 5.5f : 8f));
            UpdateCameraFov(active);
            bool alignGunToAim = !isReloading && !IsSwitchingWeapon && (isAiming || tpsFireAimHoldTimer > 0f || command.FirePressed || command.FireHeld);
            SetTpsMountTargetState(alignGunToAim, isReloading, IsSwitchingWeapon);

            if (isReloading)
            {
                reloadTimeRemaining -= Time.deltaTime;
                if (reloadTimeRemaining <= 0f)
                    CompleteReload(active);
                return;
            }

            if (command.ReloadPressed)
            {
                BeginReload(active);
                return;
            }

            if (equipLockRemaining > 0f)
                return;

            if (command.MeleePressed && (active == null || active.stats.category != WeaponCategory.Melee))
            {
                if (Time.time >= nextFireTime && slots.TryGetValue(WeaponSlot.Melee, out EquippedWeaponInstance meleeInst) && meleeInst.IsValid)
                {
                    nextFireTime = Time.time + Mathf.Max(0.45f, meleeInst.stats.SecondsBetweenShots);
                    ExecuteMeleeAttack(meleeInst.stats);
                }
                return;
            }

            if (command.GrenadePressed && (active == null || active.stats.category != WeaponCategory.Grenade))
            {
                if (slots.TryGetValue(WeaponSlot.Throwable, out EquippedWeaponInstance nadeInst) && nadeInst.IsValid && nadeInst.magazineAmmo > 0)
                {
                    SelectSlot(WeaponSlot.Throwable);
                }
                else
                {
                    PlayEffect(emptyClip);
                }
                return;
            }

            if (active != null && active.stats != null)
            {
                if (active.stats.category != WeaponCategory.Melee
                    && active.stats.category != WeaponCategory.Grenade
                    && active.magazineAmmo <= 0
                    && (HasUnlimitedAmmo || active.reserveAmmo > 0))
                {
                    burstShotsRemaining = 0;
                    BeginReload(active);
                    return;
                }

                SimulateModularWeapon(command, active);
            }
            else if (weaponData != null)
            {
                if (legacyMagazineAmmo <= 0 && (HasUnlimitedAmmo || legacyReserveAmmo > 0))
                {
                    BeginReload(null);
                    return;
                }

                SimulateLegacyWeapon(command);
            }
        }

        public float GetMovementSpeedMultiplier()
        {
            if (activeSlot == WeaponSlot.Unarmed || ActiveStats == null)
                return 1.18f;

            return ActiveStats.category switch
            {
                WeaponCategory.Melee => 1.12f,
                WeaponCategory.Grenade => 1.08f,
                WeaponCategory.Pistol => 1.04f,
                WeaponCategory.SMG => 1.00f,
                WeaponCategory.Shotgun => 0.98f,
                WeaponCategory.AssaultRifle => 0.92f,
                WeaponCategory.SniperRifle => 0.86f,
                _ => 1.00f
            };
        }

        public int GetAnimationWeaponType()
        {
            if (ActiveStats == null)
                return weaponData != null ? 1 : 0;

            return ActiveStats.category switch
            {
                WeaponCategory.Pistol => 2,
                WeaponCategory.Melee => 3,
                WeaponCategory.Grenade => 4,
                _ => 1
            };
        }

        private void SimulateModularWeapon(CharacterCommand command, EquippedWeaponInstance active)
        {
            WeaponStatsSO stats = active.stats;
            if (stats.category == WeaponCategory.Melee)
            {
                if (command.FirePressed && Time.time >= nextFireTime)
                {
                    nextFireTime = Time.time + stats.SecondsBetweenShots;
                    ExecuteMeleeAttack(stats);
                }
                return;
            }

            if (stats.category == WeaponCategory.Grenade)
            {
                if (active.magazineAmmo <= 0)
                {
                    isHoldingGrenadeAim = false;
                    SetGrenadePreviewVisible(false);
                    SwitchAwayFromEmptyGrenade();
                    return;
                }

                // Hold grenade in hands while LMB is held; throw the instant LMB is released!
                bool holdingLmb = command.FirePressed || command.FireHeld;
                if (holdingLmb)
                {
                    isHoldingGrenadeAim = true;
                    UpdateGrenadePreviewLine(stats);
                    return;
                }

                bool lmbReleased = isHoldingGrenadeAim && !holdingLmb;
                bool quickThrow = command.GrenadePressed;

                if ((lmbReleased || quickThrow) && Time.time >= nextFireTime)
                {
                    isHoldingGrenadeAim = false;
                    SetGrenadePreviewVisible(false);
                    nextFireTime = Time.time + 0.65f;
                    ExecuteGrenadeThrow(active);
                    if (active.magazineAmmo <= 0)
                        SwitchAwayFromEmptyGrenade();
                }
                else
                {
                    isHoldingGrenadeAim = false;
                    SetGrenadePreviewVisible(false);
                }
                return;
            }

            bool wantsFire = active.activeFireMode == FireMode.FullAuto
                ? (command.FirePressed || command.FireHeld)
                : command.FirePressed;

            if (active.activeFireMode == FireMode.Burst)
            {
                if (command.FirePressed && burstShotsRemaining <= 0)
                    burstShotsRemaining = Mathf.Max(2, stats.burstCount);
                wantsFire = burstShotsRemaining > 0;
            }

            if (!wantsFire || Time.time < nextFireTime)
                return;

            if (active.magazineAmmo <= 0)
            {
                burstShotsRemaining = 0;
                if (HasUnlimitedAmmo || active.reserveAmmo > 0)
                {
                    BeginReload(active);
                    return;
                }

                PlayEffect(stats.dryFireClip != null ? stats.dryFireClip : emptyClip);
                nextFireTime = Time.time + 0.25f;
                return;
            }

            nextFireTime = Time.time + stats.SecondsBetweenShots;
            if (burstShotsRemaining > 0)
                burstShotsRemaining--;

            active.magazineAmmo--;
            inspectTimeRemaining = 0f;
            FireModularWeapon(active);

            if (active.magazineAmmo <= 0 && (HasUnlimitedAmmo || active.reserveAmmo > 0))
            {
                burstShotsRemaining = 0;
                BeginReload(active);
            }
        }

        private void SimulateLegacyWeapon(CharacterCommand command)
        {
            if (!command.FirePressed || Time.time < nextFireTime)
                return;

            if (legacyMagazineAmmo <= 0)
            {
                if (HasUnlimitedAmmo || legacyReserveAmmo > 0)
                {
                    BeginReload(null);
                    return;
                }

                PlayEffect(emptyClip);
                nextFireTime = Time.time + 0.25f;
                return;
            }

            nextFireTime = Time.time + weaponData.FireInterval;
            legacyMagazineAmmo--;
            FireLegacy();

            if (legacyMagazineAmmo <= 0 && (HasUnlimitedAmmo || legacyReserveAmmo > 0))
                BeginReload(null);
        }

        private void UpdateCameraFov(EquippedWeaponInstance active)
        {
            if (cameraController == null)
                return;

            if (active != null && active.stats != null)
            {
                float targetFov = active.stats.category == WeaponCategory.Grenade ? 50f : active.EffectiveAdsFov;
                cameraController.SetAimFovOverride(isAiming ? targetFov : -1f);
            }
            else if (weaponData != null)
                cameraController.SetAimFovOverride(isAiming ? weaponData.AimFov : -1f);
            else
                cameraController.SetAimFovOverride(-1f);
        }

        private void BeginReload(EquippedWeaponInstance active)
        {
            if (isReloading)
                return;

            if (active != null && active.stats != null)
            {
                if (active.stats.category == WeaponCategory.Melee || active.stats.category == WeaponCategory.Grenade)
                    return;
                if (active.magazineAmmo >= active.EffectiveMagazineCapacity || (!HasUnlimitedAmmo && active.reserveAmmo <= 0))
                    return;

                isReloading = true;
                reloadTimeRemaining = active.EffectiveReloadDuration;
                PlayEffect(active.stats.reloadClip != null ? active.stats.reloadClip : reloadClip);
                ExternalNetworkReloadHandler?.Invoke();
                ReloadStarted?.Invoke();
                return;
            }

            if (weaponData == null || legacyMagazineAmmo >= weaponData.MagazineSize || (!HasUnlimitedAmmo && legacyReserveAmmo <= 0))
                return;

            isReloading = true;
            reloadTimeRemaining = weaponData.ReloadDuration;
            PlayEffect(reloadClip);
            ReloadStarted?.Invoke();
        }

        private void CompleteReload(EquippedWeaponInstance active)
        {
            if (active != null && active.stats != null)
            {
                int missing = active.EffectiveMagazineCapacity - active.magazineAmmo;
                if (HasUnlimitedAmmo)
                {
                    active.magazineAmmo += missing;
                    active.reserveAmmo = Mathf.Max(active.reserveAmmo, 999);
                }
                else
                {
                    int transferred = Mathf.Min(missing, active.reserveAmmo);
                    active.magazineAmmo += transferred;
                    active.reserveAmmo -= transferred;
                }
            }
            else if (weaponData != null)
            {
                int missing = weaponData.MagazineSize - legacyMagazineAmmo;
                if (HasUnlimitedAmmo)
                {
                    legacyMagazineAmmo += missing;
                    legacyReserveAmmo = Mathf.Max(legacyReserveAmmo, 999);
                }
                else
                {
                    int transferred = Mathf.Min(missing, legacyReserveAmmo);
                    legacyMagazineAmmo += transferred;
                    legacyReserveAmmo -= transferred;
                }
            }

            isReloading = false;
        }

        private void FireModularWeapon(EquippedWeaponInstance active)
        {
            if (isDead)
                return;

            WeaponStatsSO stats = active.stats;
            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            Vector3 visualMuzzle = ResolveVisualMuzzlePosition(cam);

            if (!active.IsSuppressed)
            {
                if (muzzleFlash != null)
                {
                    muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    muzzleFlash.Play(true);
                }

                Vector3 flashDir = cam != null ? cam.transform.forward : transform.forward;
                CombatEffectsService.Instance.SpawnMuzzleBlast(visualMuzzle, flashDir, stats.weaponId);
            }

            AudioClip shotClip = stats.fireClip != null
                ? stats.fireClip
                : (fireClip != null ? fireClip : CombatEffectsService.GetGunshotClip(stats.weaponId));
            if (shotClip != null)
                PlayEffect(shotClip, active.IsSuppressed ? 0.35f : 0.85f);

            activeVisualRig?.TriggerBoltKick();
            tpsRecoilKick = 1f;
            tpsFireAimHoldTimer = 0.42f;

            if (cam == null)
                return;

            float baseSpread = isAiming ? stats.adsSpreadDegrees : stats.hipFireSpreadDegrees;
            if (motor != null && motor.HorizontalSpeed > 0.25f)
                baseSpread += stats.movementSpreadPenalty * motor.NormalizedSpeed;
            baseSpread *= active.EffectiveSpreadScale;
            if (stats.category == WeaponCategory.SniperRifle ||
                (stats.category == WeaponCategory.AssaultRifle && stats.effectiveRangeMeters >= 60f))
                baseSpread *= 0.95f;

            Vector3 rayOrigin = cam.transform.position;
            Vector3 assistedAimDirection = cam.transform.forward;
            int pellets = Mathf.Max(1, stats.pelletsPerShot);
            Vector3[] pelletDirs = new Vector3[pellets];

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = assistedAimDirection;
                if (baseSpread > 0f)
                {
                    dir = Quaternion.Euler(
                        UnityEngine.Random.Range(-baseSpread, baseSpread),
                        UnityEngine.Random.Range(-baseSpread, baseSpread),
                        0f) * dir;
                }
                pelletDirs[p] = dir.normalized;

                if (serverAuthorityHandledExternally)
                    ResolveShotVisualPrediction(rayOrigin, pelletDirs[p], stats, visualMuzzle);
                else
                    ResolveShotRaycast(rayOrigin, pelletDirs[p], stats, visualMuzzle);
            }

            if (ExternalNetworkFireBatchHandler != null)
            {
                ExternalNetworkFireBatchHandler.Invoke(rayOrigin, pelletDirs, stats.weaponId, visualMuzzle);
            }
            else if (ExternalNetworkFireHandler != null)
            {
                for (int p = 0; p < pelletDirs.Length; p++)
                    ExternalNetworkFireHandler.Invoke(rayOrigin, pelletDirs[p], stats.weaponId);
            }

            if (cameraController != null)
            {
                float recoilMult = active.EffectiveRecoilScale * 0.82f * (isAiming ? 0.78f : 1f);
                cameraController.AddRecoil(
                    stats.verticalRecoilPerShot * recoilMult,
                    UnityEngine.Random.Range(-stats.horizontalRecoilJitter, stats.horizontalRecoilJitter) * recoilMult);
            }
        }

        private Vector3 ResolveVisualMuzzlePosition(Camera cam)
        {
            bool isFps = UseFpsViewmodel;
            if (!isFps)
            {
                if (activeVisualRig != null && activeVisualRig.MuzzlePoint != null)
                    return activeVisualRig.MuzzlePoint.position;
                if (muzzle != null)
                    return muzzle.position;
                return transform.position + Vector3.up * 1.42f + transform.forward * 0.65f;
            }

            if (cam != null)
                return cam.transform.position + cam.transform.forward * 0.62f + cam.transform.right * 0.16f - cam.transform.up * 0.08f;

            return transform.position + Vector3.up * 1.52f + transform.forward * 0.55f;
        }

        private void ResolveShotVisualPrediction(Vector3 origin, Vector3 direction, WeaponStatsSO stats, Vector3 visualMuzzle)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, direction, rayHits, stats.maxRangeMeters, hitMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            RaycastHit bestHit = default;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                Transform t = rayHits[i].transform;
                if (t == transform || t.IsChildOf(transform))
                    continue;
                if (rayHits[i].distance < bestDist)
                {
                    bestDist = rayHits[i].distance;
                    bestHit = rayHits[i];
                    found = true;
                }
            }

            bool isHeavyTracer = stats.category == WeaponCategory.SniperRifle || stats.category == WeaponCategory.Shotgun;
            Vector3 tracerEnd = found ? bestHit.point : origin + direction * Mathf.Min(90f, stats.maxRangeMeters);
            CombatEffectsService.Instance.SpawnBulletTracer(visualMuzzle, tracerEnd, isHeavyTracer, isEnemyShot: false);

            if (found && bestHit.collider.GetComponentInParent<CharacterHealth>() == null)
            {
                SpawnImpact(bestHit);
                CombatEffectsService.Instance.SpawnSurfaceImpact(bestHit.point, bestHit.normal);
            }
        }

        private void ResolveShotRaycast(Vector3 origin, Vector3 direction, WeaponStatsSO stats, Vector3 visualMuzzle)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, direction, rayHits, stats.maxRangeMeters, hitMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            RaycastHit bestHit = default;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                Transform t = rayHits[i].transform;
                if (t == transform || t.IsChildOf(transform))
                    continue;
                if (rayHits[i].distance < bestDist)
                {
                    bestDist = rayHits[i].distance;
                    bestHit = rayHits[i];
                    found = true;
                }
            }

            bool isHeavyTracer = stats.category == WeaponCategory.SniperRifle || stats.category == WeaponCategory.Shotgun;
            Vector3 tracerEnd = found ? bestHit.point : origin + direction * Mathf.Min(90f, stats.maxRangeMeters);
            CombatEffectsService.Instance.SpawnBulletTracer(visualMuzzle, tracerEnd, isHeavyTracer, isEnemyShot: false);

            if (!found)
            {
                ShotExecuted?.Invoke(new WeaponShotReport { Origin = origin, Direction = direction, WeaponId = stats.weaponId });
                return;
            }

            HitZone zone = HitboxZone.ResolveZone(bestHit.collider);
            HitboxZone hitbox = HitboxZone.Find(bestHit.collider);

            float dmg = stats.EvaluateDamage(bestHit.distance, zone);
            bool hitTarget = false;
            bool killed = false;

            CharacterHealth health = hitbox != null ? hitbox.OwnerHealth : bestHit.collider.GetComponentInParent<CharacterHealth>();
            if (health != null && health.gameObject != gameObject)
            {
                hitTarget = health.ApplyDamage(dmg, stats.armorPenetrationRatio, 0, transform.position, zone);
                killed = hitTarget && health.IsDead;
                if (hitTarget)
                {
                    CombatEffectsService.Instance.SpawnBloodSplatter(bestHit.point, bestHit.normal, direction, zone == HitZone.Head);
                    CombatEffectsService.Instance.RegisterFloatingDamage(bestHit.point + Vector3.up * 0.12f, dmg, zone == HitZone.Head);
                    PlayEffect(CombatEffectsService.GetFleshHitClip(), 0.72f);
                }
            }

            DamageableTarget target = bestHit.collider.GetComponentInParent<DamageableTarget>();
            if (target != null)
            {
                hitTarget = target.ApplyDamage(dmg);
                killed = hitTarget && target.IsDead;
                if (hitTarget)
                {
                    CombatEffectsService.Instance.SpawnSurfaceImpact(bestHit.point, bestHit.normal);
                    CombatEffectsService.Instance.RegisterFloatingDamage(bestHit.point + Vector3.up * 0.12f, dmg, zone == HitZone.Head);
                }
            }

            if (!hitTarget)
            {
                SpawnImpact(bestHit);
                CombatEffectsService.Instance.SpawnSurfaceImpact(bestHit.point, bestHit.normal);
            }

            if (hitTarget)
                HitConfirmed?.Invoke(zone, dmg, killed);

            ShotExecuted?.Invoke(new WeaponShotReport
            {
                Origin = origin,
                Direction = direction,
                WeaponId = stats.weaponId,
                HitZone = zone,
                Damage = dmg,
                HitConfirmed = hitTarget,
                TargetKilled = killed
            });
        }

        private void SwitchAwayFromEmptyGrenade()
        {
            if (slots.ContainsKey(WeaponSlot.Primary)) SelectSlot(WeaponSlot.Primary);
            else if (slots.ContainsKey(WeaponSlot.Secondary)) SelectSlot(WeaponSlot.Secondary);
            else if (slots.ContainsKey(WeaponSlot.Melee)) SelectSlot(WeaponSlot.Melee);
            else SelectSlot(WeaponSlot.Unarmed);
        }

        private void ComputeGrenadeLaunchParams(WeaponStatsSO stats, out Vector3 spawnPos, out Vector3 launchVelocity)
        {
            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            Vector3 aimOrigin = cam != null ? cam.transform.position : (transform.position + Vector3.up * 1.55f);
            Vector3 aimDir = cam != null ? cam.transform.forward.normalized : transform.forward;
            Vector3 flatFwd = new Vector3(aimDir.x, 0f, aimDir.z);
            flatFwd = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : transform.forward;
            Vector3 flatRight = new Vector3(flatFwd.z, 0f, -flatFwd.x);

            Vector3 shoulderCenter = transform.position + Vector3.up * 1.55f;
            Vector3 desiredSpawnOffset = flatFwd * 0.72f + flatRight * 0.14f;
            if (Physics.Raycast(shoulderCenter, desiredSpawnOffset.normalized, out RaycastHit wallHit, desiredSpawnOffset.magnitude, hitMask, QueryTriggerInteraction.Ignore) &&
                wallHit.transform != transform && !wallHit.transform.IsChildOf(transform))
            {
                spawnPos = wallHit.point - desiredSpawnOffset.normalized * 0.16f;
            }
            else
            {
                spawnPos = shoulderCenter + desiredSpawnOffset;
            }

            // Default point 45m straight down the crosshair ray
            Vector3 targetPoint = aimOrigin + aimDir * 45f;
            int hitCount = Physics.RaycastNonAlloc(aimOrigin, aimDir, rayHits, 85f, hitMask, QueryTriggerInteraction.Ignore);
            float closestFrontDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = rayHits[i];
                if (h.transform == transform || h.transform.IsChildOf(transform))
                    continue;
                // CRITICAL: only consider hits strictly IN FRONT of spawnPos so TPS over-shoulder camera geometry never pulls aim sideways/backwards
                float forwardProj = Vector3.Dot(h.point - spawnPos, aimDir);
                if (forwardProj < 1.2f)
                    continue;
                if (h.distance < closestFrontDist)
                {
                    closestFrontDist = h.distance;
                    targetPoint = h.point;
                }
            }

            Vector3 directDir = (targetPoint - spawnPos).normalized;
            float distToAim = Vector3.Distance(spawnPos, targetPoint);
            float arcLift = Mathf.Clamp(distToAim * 0.006f, 0.03f, 0.20f) * (1f - Mathf.Abs(directDir.y) * 0.65f);
            Vector3 launchDir = (directDir + Vector3.up * arcLift).normalized;
            float throwSpeed = Mathf.Max(16f, stats != null ? stats.throwForce : 18f);
            launchVelocity = launchDir * throwSpeed;
        }

        private void UpdateGrenadePreviewLine(WeaponStatsSO stats)
        {
            if (grenadePreviewLine == null)
            {
                var lineGo = new GameObject("GrenadeTrajectoryPreview");
                grenadePreviewLine = lineGo.AddComponent<LineRenderer>();
                grenadePreviewLine.useWorldSpace = true;
                grenadePreviewLine.numCapVertices = 2;
                grenadePreviewLine.startWidth = 0.045f;
                grenadePreviewLine.endWidth = 0.025f;
                grenadePreviewLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                grenadePreviewLine.receiveShadows = false;
                Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (s != null)
                {
                    grenadePreviewMat = new Material(s) { color = new Color(1f, 0.45f, 0.15f, 0.9f) };
                    grenadePreviewLine.sharedMaterial = grenadePreviewMat;
                }
            }

            ComputeGrenadeLaunchParams(stats, out Vector3 p0, out Vector3 v0);
            const int maxSteps = 26;
            const float stepDt = 0.06f;
            grenadePreviewPoints.Clear();
            Vector3 prev = p0;
            grenadePreviewPoints.Add(prev);

            for (int i = 1; i < maxSteps; i++)
            {
                float t = i * stepDt;
                Vector3 next = p0 + v0 * t + 0.5f * Physics.gravity * (t * t);
                Vector3 seg = next - prev;
                if (Physics.Raycast(prev, seg.normalized, out RaycastHit hit, seg.magnitude, hitMask, QueryTriggerInteraction.Ignore) &&
                    hit.transform != transform && !hit.transform.IsChildOf(transform))
                {
                    grenadePreviewPoints.Add(hit.point);
                    break;
                }
                grenadePreviewPoints.Add(next);
                prev = next;
            }

            grenadePreviewLine.positionCount = grenadePreviewPoints.Count;
            for (int i = 0; i < grenadePreviewPoints.Count; i++)
                grenadePreviewLine.SetPosition(i, grenadePreviewPoints[i]);
            grenadePreviewLine.enabled = true;
        }

        private void SetGrenadePreviewVisible(bool visible)
        {
            if (grenadePreviewLine != null)
                grenadePreviewLine.enabled = visible;
        }

        public void PlayMeleeSlashEffects(Vector3 origin, Vector3 direction)
        {
            tpsMeleeSwingTimer = 0.36f;
            AudioClip slashSfx = CombatEffectsService.GetKnifeSlashClip();
            if (slashSfx != null)
                PlayEffect(slashSfx, 0.78f);
            CombatEffectsService.Instance.SpawnKnifeSlash(origin, direction);
        }

        private void ExecuteMeleeAttack(WeaponStatsSO stats)
        {
            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            Vector3 eyeOrigin = cam != null ? cam.transform.position : (transform.position + Vector3.up * 1.45f);
            Vector3 aimDir = cam != null ? cam.transform.forward : transform.forward;
            Vector3 visualOrigin = transform.position + Vector3.up * 1.32f;

            PlayMeleeSlashEffects(visualOrigin, aimDir);
            if (stats.fireClip != null)
                PlayEffect(stats.fireClip);

            if (serverAuthorityHandledExternally && ExternalNetworkMeleeHandler != null)
            {
                ExternalNetworkMeleeHandler.Invoke(eyeOrigin, aimDir, stats.weaponId);
                return;
            }

            float reach = Mathf.Max(2.6f, stats.meleeRangeMeters);
            float baseDmg = Mathf.Max(70f, stats.baseDamage);
            bool hitConfirmedAny = false;
            var hitHealthSet = new HashSet<CharacterHealth>();

            // 1. Direct crosshair thrust sphere-cast check (accurate FPS & TPS aim)
            if (Physics.SphereCast(eyeOrigin, 0.26f, aimDir, out RaycastHit directHit, reach + 0.8f, hitMask, QueryTriggerInteraction.Ignore) &&
                directHit.transform != transform && !directHit.transform.IsChildOf(transform))
            {
                HitboxZone hz = HitboxZone.Find(directHit.collider);
                CharacterHealth ch = hz != null ? hz.OwnerHealth : directHit.collider.GetComponentInParent<CharacterHealth>();
                if (ch != null && ch.gameObject != gameObject && !ch.IsDead)
                {
                    HitZone zone = HitboxZone.ResolveZone(directHit.collider);
                    float dmg = baseDmg;
                    if (ch.ApplyDamage(dmg, 1.0f, 0, transform.position, zone))
                    {
                        hitHealthSet.Add(ch);
                        hitConfirmedAny = true;
                        CombatEffectsService.Instance.SpawnBloodSplatter(directHit.point, directHit.normal, aimDir, zone == HitZone.Head);
                        CombatEffectsService.Instance.RegisterFloatingDamage(directHit.point + Vector3.up * 0.14f, dmg, zone == HitZone.Head);
                        PlayEffect(CombatEffectsService.GetFleshHitClip(), 0.80f);
                        HitConfirmed?.Invoke(zone, dmg, ch.IsDead);
                    }
                }
            }

            // 2. Wide frontal slash sweep around player torso
            Vector3 flatFwd = new Vector3(aimDir.x, 0f, aimDir.z);
            flatFwd = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : transform.forward;
            Vector3 sweepCenter = transform.position + Vector3.up * 1.15f + flatFwd * 1.05f;
            int count = Physics.OverlapSphereNonAlloc(sweepCenter, Mathf.Max(1.6f, reach * 0.75f), meleeBuffer, hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = meleeBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                    continue;

                Vector3 toTarget = col.bounds.center - transform.position;
                toTarget.y = 0f;
                if (toTarget.magnitude > 1.15f && Vector3.Angle(flatFwd, toTarget) > Mathf.Max(75f, stats.meleeArcDegrees))
                    continue;

                CharacterHealth ch = col.GetComponentInParent<CharacterHealth>();
                if (ch != null && ch.gameObject != gameObject && !ch.IsDead && !hitHealthSet.Contains(ch))
                {
                    if (ch.ApplyDamage(baseDmg, 1.0f, 0, transform.position, HitZone.Body))
                    {
                        hitHealthSet.Add(ch);
                        hitConfirmedAny = true;
                        Vector3 hitPt = col.bounds.center;
                        CombatEffectsService.Instance.SpawnBloodSplatter(hitPt, -flatFwd, flatFwd, false);
                        CombatEffectsService.Instance.RegisterFloatingDamage(hitPt + Vector3.up * 0.25f, baseDmg, false);
                        PlayEffect(CombatEffectsService.GetFleshHitClip(), 0.80f);
                        HitConfirmed?.Invoke(HitZone.Body, baseDmg, ch.IsDead);
                    }
                    continue;
                }

                DamageableTarget dt = col.GetComponentInParent<DamageableTarget>();
                if (dt != null && dt.ApplyDamage(baseDmg))
                {
                    hitConfirmedAny = true;
                    HitConfirmed?.Invoke(HitZone.Body, baseDmg, dt.IsDead);
                }
            }

            if (!hitConfirmedAny && Physics.Raycast(eyeOrigin, aimDir, out RaycastHit envHit, reach + 0.5f, hitMask, QueryTriggerInteraction.Ignore) &&
                envHit.transform != transform && !envHit.transform.IsChildOf(transform))
            {
                CombatEffectsService.Instance.SpawnSurfaceImpact(envHit.point, envHit.normal);
            }
        }

        private void ExecuteGrenadeThrow(EquippedWeaponInstance nadeSlot)
        {
            WeaponStatsSO stats = nadeSlot.stats;
            // Strict grenade cap: 2 in BR/Training, 1 per spawn in TDM (even with unlimited training gun ammo)
            nadeSlot.magazineAmmo = Mathf.Max(0, nadeSlot.magazineAmmo - 1);

            tpsMeleeSwingTimer = 0.24f;
            AudioClip throwClip = CombatEffectsService.GetKnifeSlashClip();
            if (throwClip != null)
                PlayEffect(throwClip, 0.50f);

            ComputeGrenadeLaunchParams(stats, out Vector3 spawnPos, out Vector3 launchVelocity);

            if (serverAuthorityHandledExternally && ExternalNetworkGrenadeHandler != null)
            {
                ExternalNetworkGrenadeHandler.Invoke(spawnPos, launchVelocity, stats.weaponId);
                return;
            }

            SpawnGrenadeProjectileInstance(
                spawnPos,
                launchVelocity,
                ownerId: 0,
                fuseSeconds: stats.fuseSeconds,
                radius: Mathf.Max(7.5f, stats.explosionRadiusMeters),
                damage: Mathf.Max(135f, stats.baseDamage),
                authoritativeDamage: true,
                throwerRoot: gameObject);
        }

        public static GrenadeProjectile SpawnGrenadeProjectileInstance(
            Vector3 spawnPos,
            Vector3 launchVelocity,
            ulong ownerId,
            float fuseSeconds,
            float radius,
            float damage,
            bool authoritativeDamage,
            GameObject throwerRoot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "M67_FragGrenade";
            go.transform.position = spawnPos;
            go.transform.localScale = new Vector3(0.18f, 0.22f, 0.18f);
            go.AddComponent<Rigidbody>();
            GrenadeProjectile proj = go.AddComponent<GrenadeProjectile>();
            Rigidbody rb = proj.GetComponent<Rigidbody>();
            if (rb != null)
                rb.linearVelocity = launchVelocity;
            proj.Initialize(ownerId, fuseSeconds, radius, damage, authoritativeDamage, throwerRoot);
            return proj;
        }

        private void FireLegacy()
        {
            if (muzzleFlash != null)
            {
                muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                muzzleFlash.Play(true);
            }

            PlayEffect(fireClip);
            tpsRecoilKick = 1f;
            tpsFireAimHoldTimer = 0.42f;

            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            if (cam == null)
                return;

            Vector3 direction = cam.transform.forward;
            if (weaponData.SpreadDegrees > 0f)
            {
                float spread = weaponData.SpreadDegrees;
                direction = Quaternion.Euler(
                    UnityEngine.Random.Range(-spread, spread),
                    UnityEngine.Random.Range(-spread, spread),
                    0f) * direction;
            }

            Vector3 origin = muzzle != null ? muzzle.position : cam.transform.position;
            if (Physics.Raycast(origin, direction, out RaycastHit hit, weaponData.Range, hitMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform == transform)
                    return;

                SpawnImpact(hit);

                CharacterHealth characterHealth = hit.collider.GetComponentInParent<CharacterHealth>();
                if (characterHealth != null && characterHealth.ApplyDamage(weaponData.Damage))
                    HitConfirmed?.Invoke(HitZone.Body, weaponData.Damage, characterHealth.IsDead);

                DamageableTarget target = hit.collider.GetComponentInParent<DamageableTarget>();
                if (target != null && target.ApplyDamage(weaponData.Damage))
                    HitConfirmed?.Invoke(HitZone.Body, weaponData.Damage, target.IsDead);
            }
        }

        private void SpawnImpact(RaycastHit hit)
        {
            if (impactEffect == null)
                return;
            impactEffect.transform.SetPositionAndRotation(hit.point, Quaternion.LookRotation(hit.normal));
            impactEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            impactEffect.Play(true);
        }

        public void SetRemoteAimState(bool aiming, Vector3 aimDirection)
        {
            if (aimDirection.sqrMagnitude > 0.001f)
            {
                externalRemoteAimDir = aimDirection.normalized;
                hasExternalRemoteAimDir = true;
            }
            if (tpsFireAimHoldTimer > 0f)
                tpsFireAimHoldTimer = Mathf.Max(0f, tpsFireAimHoldTimer - Time.deltaTime);
            if (tpsMeleeSwingTimer > 0f)
                tpsMeleeSwingTimer = Mathf.Max(0f, tpsMeleeSwingTimer - Time.deltaTime);

            SetTpsMountTargetState(aiming || tpsFireAimHoldTimer > 0f, isReloading, IsSwitchingWeapon);
        }

        public void NotifyRemoteShotAimHold(Vector3 shotDirection)
        {
            tpsFireAimHoldTimer = 0.42f;
            tpsRecoilKick = 1f;
            if (shotDirection.sqrMagnitude > 0.001f)
            {
                externalRemoteAimDir = shotDirection.normalized;
                hasExternalRemoteAimDir = true;
            }
        }

        private void SetTpsMountTargetState(bool canAim, bool reloading, bool switching)
        {
            cachedTpsCanAim = canAim;
            cachedTpsReloading = reloading;
            cachedTpsSwitching = switching;
        }

        private void LateUpdate()
        {
            UpdateTpsMountPose(cachedTpsCanAim, cachedTpsReloading, cachedTpsSwitching);
            if (activeVisualRig != null)
                activeVisualRig.UpdateProceduralParts(isReloading, ReloadProgress, Time.deltaTime);
        }

        private void RefreshActiveVisual()
        {
            DestroyVisual(ref activeWorldVisual);
            DestroyVisual(ref backPrimaryVisual);
            DestroyVisual(ref backSecondaryVisual);
            activeVisualRig = null;

            if (fpsWeaponAnchor == null && cameraController != null)
                fpsWeaponAnchor = cameraController.EnsureFirstPersonRig();

            bool isFps = UseFpsViewmodel;
            int bodyLayer = ResolveTpsBodyLayer();

            // 1. Active Weapon in Hand (hidden cleanly when Unarmed)
            if (activeSlot != WeaponSlot.Unarmed && ActiveStats != null)
            {
                GameObject prefab = isFps && ActiveStats.viewModelPrefab != null
                    ? ActiveStats.viewModelPrefab
                    : ActiveStats.worldModelPrefab;

                Transform parent = isFps && fpsWeaponAnchor != null
                    ? fpsWeaponAnchor
                    : (tpsWeaponMount != null ? tpsWeaponMount : transform);

                if (prefab != null)
                {
                    activeWorldVisual = Instantiate(prefab, parent, false);
                }
                else
                {
                    activeVisualRig = WeaponVisualBuilder.BuildWeaponVisual(ActiveStats, parent, isHolsteredOnBack: false);
                    activeWorldVisual = activeVisualRig != null ? activeVisualRig.gameObject : null;
                }

                if (activeWorldVisual != null)
                {
                    int targetLayer = isFps ? LayerMask.NameToLayer(GameConstants.LayerWeaponPreview) : bodyLayer;
                    if (targetLayer >= 0)
                        SetLayerRecursive(activeWorldVisual, targetLayer);
                }
            }

            // 2. Back Holster Slots (Primary + Secondary visible on character's back when not held!)
            if (tpsBackPrimaryMount != null && activeSlot != WeaponSlot.Primary && slots.TryGetValue(WeaponSlot.Primary, out EquippedWeaponInstance pInst) && pInst?.stats != null)
            {
                WeaponVisualRig pRig = WeaponVisualBuilder.BuildWeaponVisual(pInst.stats, tpsBackPrimaryMount, isHolsteredOnBack: true);
                if (pRig != null)
                {
                    backPrimaryVisual = pRig.gameObject;
                    if (bodyLayer >= 0)
                        SetLayerRecursive(backPrimaryVisual, bodyLayer);
                }
            }

            if (tpsBackSecondaryMount != null && activeSlot != WeaponSlot.Secondary && slots.TryGetValue(WeaponSlot.Secondary, out EquippedWeaponInstance sInst) && sInst?.stats != null)
            {
                WeaponVisualRig sRig = WeaponVisualBuilder.BuildWeaponVisual(sInst.stats, tpsBackSecondaryMount, isHolsteredOnBack: true);
                if (sRig != null)
                {
                    backSecondaryVisual = sRig.gameObject;
                    if (bodyLayer >= 0)
                        SetLayerRecursive(backSecondaryVisual, bodyLayer);
                }
            }

            cameraController?.NotifyBodyRenderersChanged();
        }

        private void CaptureTpsMountBasePose()
        {
            if (tpsWeaponMount == null || tpsMountBaseCaptured)
                return;

            tpsMountBaseLocalPos = tpsWeaponMount.localPosition;
            tpsMountBaseLocalRot = tpsWeaponMount.localRotation;
            tpsMountBaseCaptured = true;
        }

        private void UpdateTpsMountPose(bool canAim, bool reloading, bool switching)
        {
            if (tpsWeaponMount == null)
                return;
            if (!tpsMountBaseCaptured)
                CaptureTpsMountBasePose();

            bool isFps = UseFpsViewmodel;
            if (isFps)
            {
                tpsWeaponMount.localPosition = tpsMountBaseLocalPos;
                tpsWeaponMount.localRotation = tpsMountBaseLocalRot;
                tpsRecoilKick = 0f;
                return;
            }

            float dt = Time.deltaTime;
            tpsAimPoseBlend = Mathf.MoveTowards(tpsAimPoseBlend, canAim ? 1f : 0f, dt * 10f);
            tpsReloadPoseBlend = Mathf.MoveTowards(tpsReloadPoseBlend, reloading ? 1f : 0f, dt * 8f);
            tpsRecoilKick = Mathf.MoveTowards(tpsRecoilKick, 0f, dt * 7f);

            // Base chest-carry pose matches BGMI / Free Fire tactical rifle hold:
            // aiming brings the stock up toward the shoulder and aligns forward,
            // reloading tilts the magazine port toward the left hand, and firing kicks back.
            Vector3 offset = Vector3.Lerp(Vector3.zero, new Vector3(0.02f, 0.075f, 0.06f), tpsAimPoseBlend);
            offset = Vector3.Lerp(offset, new Vector3(-0.035f, -0.04f, 0.025f), tpsReloadPoseBlend);
            if (switching)
                offset += new Vector3(0f, -0.08f, -0.03f);
            offset += new Vector3(0f, 0.01f * tpsRecoilKick, -0.045f * tpsRecoilKick);

            if (isHoldingGrenadeAim)
                offset += new Vector3(0.06f, 0.16f, 0.08f);

            Quaternion rotDelta = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(14f, -10f, 22f), tpsReloadPoseBlend);
            rotDelta *= Quaternion.Euler(-4.5f * tpsRecoilKick, 0f, 0f);
            if (isHoldingGrenadeAim)
                rotDelta *= Quaternion.Euler(-24f, 10f, -14f);

            // Diagonal top-left to bottom-right knife slash animation (hand + knife)
            if (tpsMeleeSwingTimer > 0f)
            {
                float p = 1f - Mathf.Clamp01(tpsMeleeSwingTimer / 0.36f);
                Vector3 topLeftOff = new Vector3(-0.20f, 0.24f, 0.08f);
                Vector3 botRightOff = new Vector3(0.28f, -0.20f, 0.32f);
                Quaternion topLeftRot = Quaternion.Euler(-42f, -45f, 38f);
                Quaternion botRightRot = Quaternion.Euler(52f, 58f, -54f);

                if (p < 0.25f)
                {
                    float k = p / 0.25f;
                    offset += Vector3.Lerp(Vector3.zero, topLeftOff, k);
                    rotDelta *= Quaternion.Slerp(Quaternion.identity, topLeftRot, k);
                }
                else if (p < 0.72f)
                {
                    float k = (p - 0.25f) / 0.47f;
                    float smoothK = k * k * (3f - 2f * k);
                    offset += Vector3.Lerp(topLeftOff, botRightOff, smoothK);
                    rotDelta *= Quaternion.Slerp(topLeftRot, botRightRot, smoothK);
                }
                else
                {
                    float k = (p - 0.72f) / 0.28f;
                    offset += Vector3.Lerp(botRightOff, Vector3.zero, k);
                    rotDelta *= Quaternion.Slerp(botRightRot, Quaternion.identity, k);
                }

                // Drive TPS humanoid right shoulder/forearm bones across top-left -> bottom-right as well
                if (ownerAnimator != null && ownerAnimator.isHuman)
                {
                    Transform upperArm = ownerAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    Transform lowerArm = ownerAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                    float slashBlend = Mathf.Clamp01((p - 0.20f) / 0.55f);
                    float activeWeight = p < 0.75f ? 1f : (1f - (p - 0.75f) / 0.25f);
                    if (upperArm != null)
                        upperArm.localRotation *= Quaternion.Slerp(Quaternion.identity, Quaternion.Lerp(Quaternion.Euler(-48f, -34f, 26f), Quaternion.Euler(42f, 44f, -38f), slashBlend), activeWeight);
                    if (lowerArm != null)
                        lowerArm.localRotation *= Quaternion.Slerp(Quaternion.identity, Quaternion.Lerp(Quaternion.Euler(-22f, -18f, 14f), Quaternion.Euler(26f, 24f, -20f), slashBlend), activeWeight);
                }
            }

            // Normalize offset against parent bone scale (handles both 1x rigs and 100x Blender Armatures cleanly)
            Vector3 pScale = tpsWeaponMount.parent != null ? tpsWeaponMount.parent.lossyScale : Vector3.one;
            Vector3 scaledOffset = new Vector3(
                Mathf.Abs(pScale.x) > 0.001f ? offset.x / pScale.x : offset.x,
                Mathf.Abs(pScale.y) > 0.001f ? offset.y / pScale.y : offset.y,
                Mathf.Abs(pScale.z) > 0.001f ? offset.z / pScale.z : offset.z);

            tpsWeaponMount.localPosition = tpsMountBaseLocalPos + scaledOffset;
            tpsWeaponMount.localRotation = tpsMountBaseLocalRot * rotDelta;

            // While firing or opening scope, smoothly align barrel directly toward the aim target
            if (tpsAimPoseBlend > 0.01f && !reloading && !switching)
            {
                Vector3 aimDir = transform.forward;
                Camera cam = cameraController != null && cameraController.enabled ? cameraController.PlayerCamera : null;
                if (cam != null)
                {
                    Vector3 aimTarget = cam.transform.position + cam.transform.forward * 45f;
                    if (Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit camHit, 120f, hitMask, QueryTriggerInteraction.Ignore) &&
                        camHit.transform != transform && !camHit.transform.IsChildOf(transform) && camHit.distance > 2.2f)
                    {
                        aimTarget = camHit.point;
                    }
                    aimDir = (aimTarget - tpsWeaponMount.position).normalized;
                }
                else if (hasExternalRemoteAimDir)
                {
                    aimDir = externalRemoteAimDir;
                }

                if (aimDir.sqrMagnitude > 0.001f)
                {
                    Quaternion aimWorldRot = Quaternion.LookRotation(aimDir, Vector3.up) * Quaternion.Euler(-4.5f * tpsRecoilKick, 0f, 0f);
                    tpsWeaponMount.rotation = Quaternion.Slerp(tpsWeaponMount.rotation, aimWorldRot, tpsAimPoseBlend);
                }
            }
        }

        private int ResolveTpsBodyLayer()
        {
            Renderer bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (bodyRenderer != null)
                return bodyRenderer.gameObject.layer;

            int localLayer = LayerMask.NameToLayer(GameConstants.LayerLocalPlayerModel);
            return localLayer >= 0 ? localLayer : LayerMask.NameToLayer("Default");
        }

        private static void DestroyVisual(ref GameObject go)
        {
            if (go != null)
            {
                Destroy(go);
                go = null;
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private void PlayEffect(AudioClip clip, float volume = 1f)
        {
            if (clip == null)
                return;

            if (audioSource != null)
                audioSource.PlayOneShot(clip, volume);
            else if (SixArena.Audio.AudioManager.Instance != null)
                SixArena.Audio.AudioManager.Instance.PlayClipAtPosition(clip, transform.position, volume);
        }
    }
}
