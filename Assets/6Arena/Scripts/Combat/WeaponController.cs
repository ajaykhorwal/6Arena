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
        private bool isDead;

        public WeaponData WeaponData => weaponData;
        public WeaponSlot ActiveSlot => activeSlot;
        public EquippedWeaponInstance ActiveWeapon => activeSlot == WeaponSlot.Unarmed ? null : (slots.TryGetValue(activeSlot, out EquippedWeaponInstance inst) ? inst : null);
        public WeaponStatsSO ActiveStats => ActiveWeapon?.stats;
        public EquippedWeaponInstance PrimarySlotWeapon => slots.TryGetValue(WeaponSlot.Primary, out EquippedWeaponInstance inst) ? inst : null;
        public EquippedWeaponInstance SecondarySlotWeapon => slots.TryGetValue(WeaponSlot.Secondary, out EquippedWeaponInstance inst) ? inst : null;
        public int MagazineAmmo => ActiveWeapon != null ? ActiveWeapon.magazineAmmo : legacyMagazineAmmo;
        public int ReserveAmmo => ActiveWeapon != null ? ActiveWeapon.reserveAmmo : legacyReserveAmmo;
        public bool IsReloading => isReloading;
        public bool IsAiming => isAiming;
        public bool IsUnarmed => activeSlot == WeaponSlot.Unarmed;
        public bool IsSwitchingWeapon => equipLockRemaining > 0f;
        public bool IsInspecting => inspectTimeRemaining > 0f;
        public bool HasWeaponEquipped => activeSlot != WeaponSlot.Unarmed && ((ActiveWeapon != null && ActiveWeapon.IsValid) || weaponData != null);
        public bool IsScopedWeapon => ActiveStats != null && ActiveStats.usesMagnifiedScope;
        public float ScopeBlend => scopeBlend;
        public Transform LeftHandIkTarget => (HasWeaponEquipped && !isReloading && !IsSwitchingWeapon) ? activeVisualRig?.LeftHandGripTarget : null;
        public Transform RightHandIkTarget => (HasWeaponEquipped && !IsSwitchingWeapon) ? activeVisualRig?.RightHandGripTarget : null;
        public float SwitchProgress => totalEquipDuration > 0.01f ? Mathf.Clamp01(1f - equipLockRemaining / totalEquipDuration) : 1f;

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
        public Action<WeaponSlot> ExternalNetworkSlotSwitchHandler;
        public Action ExternalNetworkReloadHandler;

        private void Awake()
        {
            if (cameraController == null)
                cameraController = GetComponent<ThirdPersonCameraController>();
            if (motor == null)
                motor = GetComponent<CharacterMotor>();

            CaptureTpsMountBasePose();
            InitializeLoadout();
        }

        private void OnEnable()
        {
            if (cameraController != null)
                cameraController.PerspectiveChanged += OnPerspectiveChanged;
        }

        private void OnDisable()
        {
            if (cameraController != null)
                cameraController.PerspectiveChanged -= OnPerspectiveChanged;
        }

        private void OnPerspectiveChanged(CameraPerspectiveMode _) => RefreshActiveVisual();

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
            if (defaultMeleeWeapon != null) slots[WeaponSlot.Melee] = new EquippedWeaponInstance(defaultMeleeWeapon);
            if (defaultThrowableWeapon != null) slots[WeaponSlot.Throwable] = new EquippedWeaponInstance(defaultThrowableWeapon);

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
                inst.magazineAmmo = inst.EffectiveMagazineCapacity;
                inst.reserveAmmo = inst.stats.startingReserveAmmo;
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
            if (slot == WeaponSlot.Unarmed)
            {
                if (activeSlot != WeaponSlot.Unarmed)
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
                ExternalNetworkSlotSwitchHandler?.Invoke(slot);
                ActiveWeaponChanged?.Invoke(activeSlot, null);
                return true;
            }

            if (!slots.TryGetValue(slot, out EquippedWeaponInstance target) || target == null || !target.IsValid)
                return false;

            if (activeSlot == slot && equipLockRemaining <= 0f)
                return true;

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

            EquippedWeaponInstance active = ActiveWeapon;
            if (activeSlot == WeaponSlot.Unarmed || (active == null && weaponData == null))
            {
                isAiming = false;
                scopeBlend = Mathf.MoveTowards(scopeBlend, 0f, Time.deltaTime * 8f);
                UpdateCameraFov(null);
                UpdateTpsMountPose(false, false, IsSwitchingWeapon);
                return;
            }

            if (command.FireModePressed && active != null)
                active.CycleFireMode();

            if (command.InspectPressed && !isReloading && !command.AimHeld)
                inspectTimeRemaining = 1.6f;

            isAiming = !isReloading && !IsSwitchingWeapon && command.AimHeld && (active == null || (active.stats.category != WeaponCategory.Melee && active.stats.category != WeaponCategory.Grenade));
            float targetScope = (isAiming && active != null && active.stats != null && active.stats.usesMagnifiedScope) ? 1f : 0f;
            scopeBlend = Mathf.MoveTowards(scopeBlend, targetScope, Time.deltaTime * (targetScope > scopeBlend ? 5.5f : 8f));
            UpdateCameraFov(active);
            UpdateTpsMountPose(isAiming, isReloading, IsSwitchingWeapon);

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

            if (command.MeleePressed && active != null && active.stats.category != WeaponCategory.Melee)
            {
                if (slots.TryGetValue(WeaponSlot.Melee, out EquippedWeaponInstance meleeInst) && meleeInst.IsValid)
                    ExecuteMeleeAttack(meleeInst.stats);
                return;
            }

            if (command.GrenadePressed && active != null && active.stats.category != WeaponCategory.Grenade)
            {
                if (slots.TryGetValue(WeaponSlot.Throwable, out EquippedWeaponInstance nadeInst) && nadeInst.IsValid && nadeInst.magazineAmmo > 0)
                    ExecuteGrenadeThrow(nadeInst);
                return;
            }

            if (active != null && active.stats != null)
            {
                if (active.stats.category != WeaponCategory.Melee
                    && active.stats.category != WeaponCategory.Grenade
                    && active.magazineAmmo <= 0
                    && active.reserveAmmo > 0)
                {
                    burstShotsRemaining = 0;
                    BeginReload(active);
                    return;
                }

                SimulateModularWeapon(command, active);
            }
            else if (weaponData != null)
            {
                if (legacyMagazineAmmo <= 0 && legacyReserveAmmo > 0)
                {
                    BeginReload(null);
                    return;
                }

                SimulateLegacyWeapon(command);
            }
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
                if (command.FirePressed && Time.time >= nextFireTime && active.magazineAmmo > 0)
                {
                    nextFireTime = Time.time + stats.SecondsBetweenShots;
                    ExecuteGrenadeThrow(active);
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
                if (active.reserveAmmo > 0)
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

            if (active.magazineAmmo <= 0 && active.reserveAmmo > 0)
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
                if (legacyReserveAmmo > 0)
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

            if (legacyMagazineAmmo <= 0 && legacyReserveAmmo > 0)
                BeginReload(null);
        }

        private void UpdateCameraFov(EquippedWeaponInstance active)
        {
            if (cameraController == null)
                return;

            if (active != null && active.stats != null)
                cameraController.SetAimFovOverride(isAiming ? active.EffectiveAdsFov : -1f);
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
                if (active.magazineAmmo >= active.EffectiveMagazineCapacity || active.reserveAmmo <= 0)
                    return;

                isReloading = true;
                reloadTimeRemaining = active.EffectiveReloadDuration;
                PlayEffect(active.stats.reloadClip != null ? active.stats.reloadClip : reloadClip);
                ExternalNetworkReloadHandler?.Invoke();
                ReloadStarted?.Invoke();
                return;
            }

            if (weaponData == null || legacyMagazineAmmo >= weaponData.MagazineSize || legacyReserveAmmo <= 0)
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
                int transferred = Mathf.Min(missing, active.reserveAmmo);
                active.magazineAmmo += transferred;
                active.reserveAmmo -= transferred;
            }
            else if (weaponData != null)
            {
                int missing = weaponData.MagazineSize - legacyMagazineAmmo;
                int transferred = Mathf.Min(missing, legacyReserveAmmo);
                legacyMagazineAmmo += transferred;
                legacyReserveAmmo -= transferred;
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

            if (cam == null)
                return;

            float baseSpread = isAiming ? stats.adsSpreadDegrees : stats.hipFireSpreadDegrees;
            if (motor != null && motor.HorizontalSpeed > 0.25f)
                baseSpread += stats.movementSpreadPenalty * motor.NormalizedSpeed;
            baseSpread *= active.EffectiveSpreadScale;

            Vector3 rayOrigin = cam.transform.position;
            int pellets = Mathf.Max(1, stats.pelletsPerShot);
            Vector3[] pelletDirs = new Vector3[pellets];

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = cam.transform.forward;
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
                float recoilMult = active.EffectiveRecoilScale * (isAiming ? 0.78f : 1f);
                cameraController.AddRecoil(
                    stats.verticalRecoilPerShot * recoilMult,
                    UnityEngine.Random.Range(-stats.horizontalRecoilJitter, stats.horizontalRecoilJitter) * recoilMult);
            }
        }

        private Vector3 ResolveVisualMuzzlePosition(Camera cam)
        {
            bool isFps = cameraController != null && cameraController.IsFirstPerson;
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

            HitZone zone = HitZone.Body;
            HitboxZone hitbox = bestHit.collider.GetComponent<HitboxZone>();
            if (hitbox != null)
                zone = hitbox.Zone;
            else if (bestHit.collider.CompareTag(GameConstants.TagHitboxHead))
                zone = HitZone.Head;
            else if (bestHit.collider.CompareTag(GameConstants.TagHitboxLimb))
                zone = HitZone.Limb;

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

        private void ExecuteMeleeAttack(WeaponStatsSO stats)
        {
            if (stats.fireClip != null)
                PlayEffect(stats.fireClip);

            if (serverAuthorityHandledExternally && (ExternalNetworkFireBatchHandler != null || ExternalNetworkFireHandler != null))
            {
                Camera c = cameraController != null ? cameraController.PlayerCamera : Camera.main;
                if (c != null)
                {
                    if (ExternalNetworkFireBatchHandler != null)
                        ExternalNetworkFireBatchHandler.Invoke(c.transform.position, new[] { c.transform.forward }, stats.weaponId, transform.position + Vector3.up * 1.3f);
                    else
                        ExternalNetworkFireHandler.Invoke(c.transform.position, c.transform.forward, stats.weaponId);
                }
                return;
            }

            Vector3 origin = transform.position + Vector3.up * 1.25f + transform.forward * 0.4f;
            int count = Physics.OverlapSphereNonAlloc(origin, stats.meleeRangeMeters, meleeBuffer, hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = meleeBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                    continue;

                Vector3 toTarget = (col.bounds.center - transform.position);
                toTarget.y = 0f;
                if (Vector3.Angle(transform.forward, toTarget) > stats.meleeArcDegrees)
                    continue;

                CharacterHealth ch = col.GetComponentInParent<CharacterHealth>();
                if (ch != null && ch.ApplyDamage(stats.baseDamage))
                {
                    HitConfirmed?.Invoke(HitZone.Body, stats.baseDamage, ch.IsDead);
                    break;
                }

                DamageableTarget dt = col.GetComponentInParent<DamageableTarget>();
                if (dt != null && dt.ApplyDamage(stats.baseDamage))
                {
                    HitConfirmed?.Invoke(HitZone.Body, stats.baseDamage, dt.IsDead);
                    break;
                }
            }
        }

        private void ExecuteGrenadeThrow(EquippedWeaponInstance nadeSlot)
        {
            WeaponStatsSO stats = nadeSlot.stats;
            nadeSlot.magazineAmmo = Mathf.Max(0, nadeSlot.magazineAmmo - 1);

            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            Vector3 spawnPos = muzzle != null ? muzzle.position : (transform.position + Vector3.up * 1.5f + transform.forward * 0.6f);
            Vector3 throwDir = cam != null ? (cam.transform.forward + Vector3.up * 0.18f).normalized : transform.forward;

            if (ExternalNetworkFireHandler != null)
                ExternalNetworkFireHandler.Invoke(spawnPos, throwDir, stats.weaponId);

            if (serverAuthorityHandledExternally)
                return;

            GrenadeProjectile proj;
            if (grenadePrefab != null)
            {
                proj = Instantiate(grenadePrefab, spawnPos, Quaternion.identity);
            }
            else
            {
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fallback.name = stats.displayName;
                fallback.transform.position = spawnPos;
                fallback.transform.localScale = Vector3.one * 0.18f;
                fallback.AddComponent<Rigidbody>();
                proj = fallback.AddComponent<GrenadeProjectile>();
            }

            Rigidbody rb = proj.GetComponent<Rigidbody>();
            rb.linearVelocity = throwDir * stats.throwForce;
            proj.Initialize(0, stats.fuseSeconds, stats.explosionRadiusMeters, stats.baseDamage, true);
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

        private void LateUpdate()
        {
            if (activeVisualRig != null)
                activeVisualRig.UpdateProceduralParts(isReloading, ReloadProgress, Time.deltaTime);
        }

        private void RefreshActiveVisual()
        {
            DestroyVisual(ref activeWorldVisual);
            DestroyVisual(ref backPrimaryVisual);
            DestroyVisual(ref backSecondaryVisual);
            activeVisualRig = null;

            bool isFps = cameraController != null && cameraController.IsFirstPerson;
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

            bool isFps = cameraController != null && cameraController.IsFirstPerson;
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
            Vector3 offset = Vector3.Lerp(Vector3.zero, new Vector3(0.015f, 0.065f, 0.045f), tpsAimPoseBlend);
            offset = Vector3.Lerp(offset, new Vector3(-0.035f, -0.04f, 0.025f), tpsReloadPoseBlend);
            if (switching)
                offset += new Vector3(0f, -0.08f, -0.03f);
            offset += new Vector3(0f, 0.01f * tpsRecoilKick, -0.045f * tpsRecoilKick);

            Quaternion rotDelta = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-3f, 22f, 2f), tpsAimPoseBlend);
            rotDelta = Quaternion.Slerp(rotDelta, Quaternion.Euler(14f, -10f, 22f), tpsReloadPoseBlend);
            rotDelta *= Quaternion.Euler(-4.5f * tpsRecoilKick, 0f, 0f);

            // Normalize offset against parent bone scale (handles both 1x rigs and 100x Blender Armatures cleanly)
            Vector3 pScale = tpsWeaponMount.parent != null ? tpsWeaponMount.parent.lossyScale : Vector3.one;
            Vector3 scaledOffset = new Vector3(
                Mathf.Abs(pScale.x) > 0.001f ? offset.x / pScale.x : offset.x,
                Mathf.Abs(pScale.y) > 0.001f ? offset.y / pScale.y : offset.y,
                Mathf.Abs(pScale.z) > 0.001f ? offset.z / pScale.z : offset.z);

            tpsWeaponMount.localPosition = tpsMountBaseLocalPos + scaledOffset;
            tpsWeaponMount.localRotation = tpsMountBaseLocalRot * rotDelta;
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
