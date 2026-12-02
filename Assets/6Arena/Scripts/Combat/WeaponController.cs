using System;
using System.Collections.Generic;
using SixArena.Core;
using SixArena.Movement;
using SixArena.Player;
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

        [Header("References & FX")]
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private CharacterMotor motor;
        private CharacterHealth characterHealth;
        private CharacterOwnership characterOwnership;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform tpsWeaponMount;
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
        private GameObject activeWorldVisual;
        private float nextFireTime;
        private float reloadTimeRemaining;
        private float equipLockRemaining;
        private float inspectTimeRemaining;
        private int burstShotsRemaining;
        private int legacyMagazineAmmo;
        private int legacyReserveAmmo;
        private bool isReloading;
        private bool isAiming;
        private bool serverAuthorityHandledExternally;

        public WeaponData WeaponData => weaponData;
        public WeaponSlot ActiveSlot => activeSlot;
        public EquippedWeaponInstance ActiveWeapon => slots.TryGetValue(activeSlot, out EquippedWeaponInstance inst) ? inst : null;
        public WeaponStatsSO ActiveStats => ActiveWeapon?.stats;
        public int MagazineAmmo => ActiveWeapon != null ? ActiveWeapon.magazineAmmo : legacyMagazineAmmo;
        public int ReserveAmmo => ActiveWeapon != null ? ActiveWeapon.reserveAmmo : legacyReserveAmmo;
        public bool IsReloading => isReloading;
        public bool IsAiming => isAiming;
        public bool IsInspecting => inspectTimeRemaining > 0f;
        public bool HasWeaponEquipped => ActiveWeapon != null && ActiveWeapon.IsValid || weaponData != null;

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
        public Action<WeaponSlot> ExternalNetworkSlotSwitchHandler;
        public Action ExternalNetworkReloadHandler;

        private void Awake()
        {
            if (cameraController == null)
                cameraController = GetComponent<ThirdPersonCameraController>();
            if (motor == null)
                motor = GetComponent<CharacterMotor>();
            characterHealth = GetComponent<CharacterHealth>();
            characterOwnership = GetComponent<CharacterOwnership>();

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

        public void InitializeLoadout()
        {
            slots.Clear();
            if (defaultPrimaryWeapon != null) slots[WeaponSlot.Primary] = new EquippedWeaponInstance(defaultPrimaryWeapon);
            if (defaultSecondaryWeapon != null) slots[WeaponSlot.Secondary] = new EquippedWeaponInstance(defaultSecondaryWeapon);
            if (defaultMeleeWeapon != null) slots[WeaponSlot.Melee] = new EquippedWeaponInstance(defaultMeleeWeapon);
            if (defaultThrowableWeapon != null) slots[WeaponSlot.Throwable] = new EquippedWeaponInstance(defaultThrowableWeapon);

            if (slots.ContainsKey(WeaponSlot.Primary))
                activeSlot = WeaponSlot.Primary;
            else if (slots.ContainsKey(WeaponSlot.Secondary))
                activeSlot = WeaponSlot.Secondary;
            else if (slots.ContainsKey(WeaponSlot.Melee))
                activeSlot = WeaponSlot.Melee;

            InitializeAmmo();
            RefreshActiveVisual();
            ActiveWeaponChanged?.Invoke(activeSlot, ActiveWeapon);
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

        public bool SelectSlot(WeaponSlot slot)
        {
            if (!slots.TryGetValue(slot, out EquippedWeaponInstance target) || target == null || !target.IsValid)
                return false;

            activeSlot = slot;
            isReloading = false;
            burstShotsRemaining = 0;
            equipLockRemaining = target.stats.equipDurationSeconds;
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
            if (!enabled || (characterHealth != null && characterHealth.IsDead))
                return;

            if (command.PrimaryWeaponPressed) SelectSlot(WeaponSlot.Primary);
            else if (command.SecondaryWeaponPressed) SelectSlot(WeaponSlot.Secondary);
            else if (command.MeleeWeaponPressed) SelectSlot(WeaponSlot.Melee);
            else if (command.GrenadeWeaponPressed) SelectSlot(WeaponSlot.Throwable);

            if (equipLockRemaining > 0f)
                equipLockRemaining = Mathf.Max(0f, equipLockRemaining - Time.deltaTime);
            if (inspectTimeRemaining > 0f)
                inspectTimeRemaining = Mathf.Max(0f, inspectTimeRemaining - Time.deltaTime);

            EquippedWeaponInstance active = ActiveWeapon;
            if (active == null && weaponData == null)
                return;

            if (command.FireModePressed && active != null)
                active.CycleFireMode();

            if (command.InspectPressed && !isReloading && !command.AimHeld)
                inspectTimeRemaining = 1.6f;

            isAiming = command.AimHeld && (active == null || (active.stats.category != WeaponCategory.Melee && active.stats.category != WeaponCategory.Grenade));
            UpdateCameraFov(active);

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
                SimulateModularWeapon(command, active);
            else if (weaponData != null)
                SimulateLegacyWeapon(command);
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
        }

        private void SimulateLegacyWeapon(CharacterCommand command)
        {
            if (!command.FirePressed || Time.time < nextFireTime)
                return;

            if (legacyMagazineAmmo <= 0)
            {
                PlayEffect(emptyClip);
                nextFireTime = Time.time + 0.25f;
                return;
            }

            nextFireTime = Time.time + weaponData.FireInterval;
            legacyMagazineAmmo--;
            FireLegacy();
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
            WeaponStatsSO stats = active.stats;
            if (!active.IsSuppressed && muzzleFlash != null)
            {
                muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                muzzleFlash.Play(true);
            }

            AudioClip shotClip = stats.fireClip != null ? stats.fireClip : fireClip;
            if (shotClip != null)
                PlayEffect(shotClip, active.IsSuppressed ? 0.35f : 1f);

            Camera cam = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            if (cam == null)
                return;

            float baseSpread = isAiming ? stats.adsSpreadDegrees : stats.hipFireSpreadDegrees;
            if (motor != null && motor.HorizontalSpeed > 0.25f)
                baseSpread += stats.movementSpreadPenalty * motor.NormalizedSpeed;
            baseSpread *= active.EffectiveSpreadScale;

            Vector3 rayOrigin = cam.transform.position;
            int pellets = Mathf.Max(1, stats.pelletsPerShot);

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

                if (ExternalNetworkFireHandler != null)
                    ExternalNetworkFireHandler.Invoke(rayOrigin, dir, stats.weaponId);

                if (!serverAuthorityHandledExternally)
                    ResolveShotRaycast(rayOrigin, dir, stats);
            }

            if (cameraController != null)
            {
                float recoilMult = active.EffectiveRecoilScale * (isAiming ? 0.78f : 1f);
                cameraController.AddRecoil(
                    stats.verticalRecoilPerShot * recoilMult,
                    UnityEngine.Random.Range(-stats.horizontalRecoilJitter, stats.horizontalRecoilJitter) * recoilMult);
            }
        }

        private void ResolveShotRaycast(Vector3 origin, Vector3 direction, WeaponStatsSO stats)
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

            if (!found)
            {
                ShotExecuted?.Invoke(new WeaponShotReport { Origin = origin, Direction = direction, WeaponId = stats.weaponId });
                return;
            }

            SpawnImpact(bestHit);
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
                ulong attackerClientId = characterOwnership != null
                    ? characterOwnership.OwnerClientId
                    : ulong.MaxValue;
                hitTarget = health.ApplyDamage(dmg, stats.armorPenetrationRatio, attackerClientId);
                killed = hitTarget && health.IsDead;
            }

            DamageableTarget target = bestHit.collider.GetComponentInParent<DamageableTarget>();
            if (target != null)
            {
                hitTarget = target.ApplyDamage(dmg);
                killed = hitTarget && target.IsDead;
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

            if (serverAuthorityHandledExternally && ExternalNetworkFireHandler != null)
            {
                Camera c = cameraController != null ? cameraController.PlayerCamera : Camera.main;
                if (c != null)
                    ExternalNetworkFireHandler.Invoke(c.transform.position, c.transform.forward, stats.weaponId);
                return;
            }

            Vector3 origin = transform.position + Vector3.up * 1.25f + transform.forward * 0.4f;
            ulong attackerClientId = characterOwnership != null
                ? characterOwnership.OwnerClientId
                : ulong.MaxValue;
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
                if (ch != null && ch.ApplyDamage(stats.baseDamage, stats.armorPenetrationRatio, attackerClientId))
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

        private void RefreshActiveVisual()
        {
            if (activeWorldVisual != null)
            {
                Destroy(activeWorldVisual);
                activeWorldVisual = null;
            }

            if (ActiveStats == null)
                return;

            bool isFps = cameraController != null && cameraController.IsFirstPerson;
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
                activeWorldVisual = CreateFallbackWeaponVisual(ActiveStats.category, parent);
            }

            if (activeWorldVisual != null)
            {
                int targetLayer = isFps
                    ? LayerMask.NameToLayer("WeaponPreview")
                    : LayerMask.NameToLayer("Default");
                if (targetLayer >= 0)
                    SetLayerRecursive(activeWorldVisual, targetLayer);
            }
        }

        private static GameObject CreateFallbackWeaponVisual(WeaponCategory category, Transform parent)
        {
            GameObject root = new GameObject($"WeaponVisual_{category}");
            root.transform.SetParent(parent, false);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            Material darkMetal = new Material(shader) { color = new Color(0.14f, 0.16f, 0.19f, 1f) };
            Material accent = new Material(shader) { color = category == WeaponCategory.Grenade ? new Color(0.22f, 0.36f, 0.18f, 1f) : new Color(0.32f, 0.28f, 0.22f, 1f) };

            if (category == WeaponCategory.Grenade)
            {
                CreatePart(PrimitiveType.Sphere, root.transform, Vector3.zero, Vector3.one * 0.11f, accent);
                return root;
            }

            if (category == WeaponCategory.Melee)
            {
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, -0.04f, 0f), new Vector3(0.03f, 0.13f, 0.04f), darkMetal);
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.10f, 0.01f), new Vector3(0.014f, 0.18f, 0.045f), accent);
                return root;
            }

            if (category == WeaponCategory.Pistol)
            {
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.03f, 0.06f), new Vector3(0.038f, 0.055f, 0.22f), darkMetal);
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, -0.04f, -0.02f), new Vector3(0.034f, 0.10f, 0.048f), accent);
                return root;
            }

            float length = category == WeaponCategory.SniperRifle ? 0.92f : (category == WeaponCategory.SMG ? 0.46f : 0.68f);
            CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.02f, 0.14f), new Vector3(0.055f, 0.09f, length * 0.55f), darkMetal);
            CreatePart(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.04f, 0.14f + length * 0.38f), new Vector3(0.025f, length * 0.28f, 0.025f), darkMetal).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, -0.05f, 0.06f), new Vector3(0.042f, 0.13f, 0.06f), darkMetal);
            CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, -0.14f), new Vector3(0.048f, 0.085f, 0.22f), accent);
            return root;
        }

        private static GameObject CreatePart(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            Collider col = part.GetComponent<Collider>();
            if (col != null)
                Destroy(col);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            Renderer r = part.GetComponent<Renderer>();
            if (r != null)
                r.sharedMaterial = mat;
            return part;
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
