using SixArena.Player;
using UnityEngine;

namespace SixArena.Combat
{
    [DisallowMultipleComponent]
    public sealed class WeaponController : MonoBehaviour
    {
        [SerializeField] private WeaponData weaponData;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private Transform muzzle;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private ParticleSystem impactEffect;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip fireClip;
        [SerializeField] private AudioClip reloadClip;
        [SerializeField] private AudioClip emptyClip;

        private float nextFireTime;
        private float reloadTimeRemaining;
        private int magazineAmmo;
        private int reserveAmmo;
        private bool isReloading;
        private bool isAiming;

        public WeaponData WeaponData => weaponData;
        public int MagazineAmmo => magazineAmmo;
        public int ReserveAmmo => reserveAmmo;
        public bool IsReloading => isReloading;
        public bool IsAiming => isAiming;
        public float ReloadProgress => weaponData == null || !isReloading
            ? 0f
            : Mathf.Clamp01(1f - reloadTimeRemaining / weaponData.ReloadDuration);

        private void Awake()
        {
            if (cameraController == null)
                cameraController = GetComponent<ThirdPersonCameraController>();
            InitializeAmmo();
        }

        public void InitializeAmmo()
        {
            if (weaponData == null)
            {
                magazineAmmo = 0;
                reserveAmmo = 0;
                return;
            }

            magazineAmmo = weaponData.MagazineSize;
            reserveAmmo = weaponData.StartingReserve;
            nextFireTime = 0f;
            reloadTimeRemaining = 0f;
            isReloading = false;
        }

        public void Simulate(CharacterCommand command)
        {
            if (!enabled || weaponData == null)
                return;

            isAiming = command.AimHeld;
            if (cameraController != null && cameraController.PlayerCamera != null)
            {
                float targetFov = isAiming ? weaponData.AimFov : weaponData.NormalFov;
                cameraController.PlayerCamera.fieldOfView = Mathf.MoveTowards(
                    cameraController.PlayerCamera.fieldOfView,
                    targetFov,
                    Time.deltaTime * 180f);
            }

            if (isReloading)
            {
                reloadTimeRemaining -= Time.deltaTime;
                if (reloadTimeRemaining <= 0f)
                {
                    int missing = weaponData.MagazineSize - magazineAmmo;
                    int transferred = Mathf.Min(missing, reserveAmmo);
                    magazineAmmo += transferred;
                    reserveAmmo -= transferred;
                    isReloading = false;
                }
                return;
            }

            if (command.ReloadPressed)
                BeginReload();

            if (!command.FirePressed)
                return;

            if (Time.time < nextFireTime)
                return;

            if (magazineAmmo <= 0)
            {
                PlayEffect(emptyClip);
                nextFireTime = Time.time + 0.25f;
                return;
            }

            nextFireTime = Time.time + weaponData.FireInterval;
            magazineAmmo--;
            Fire();
        }

        private void BeginReload()
        {
            if (isReloading)
                return;
            if (magazineAmmo >= weaponData.MagazineSize)
                return;
            if (reserveAmmo <= 0)
                return;

            isReloading = true;
            reloadTimeRemaining = weaponData.ReloadDuration;
            PlayEffect(reloadClip);
        }

        private void Fire()
        {
            if (muzzleFlash != null)
            {
                muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                muzzleFlash.Play(true);
            }

            PlayEffect(fireClip);

            Camera camera = cameraController != null ? cameraController.PlayerCamera : Camera.main;
            if (camera == null)
                return;

            Vector3 direction = camera.transform.forward;
            if (weaponData.SpreadDegrees > 0f)
            {
                float spread = weaponData.SpreadDegrees;
                direction = Quaternion.Euler(
                    Random.Range(-spread, spread),
                    Random.Range(-spread, spread),
                    0f) * direction;
            }

            Vector3 origin = muzzle != null ? muzzle.position : camera.transform.position;
            if (Physics.Raycast(origin, direction, out RaycastHit hit, weaponData.Range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (impactEffect != null)
                {
                    impactEffect.transform.SetPositionAndRotation(hit.point, Quaternion.LookRotation(hit.normal));
                    impactEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    impactEffect.Play(true);
                }

                CharacterHealth characterHealth = hit.collider.GetComponentInParent<CharacterHealth>();
                if (characterHealth != null)
                    characterHealth.ApplyDamage(weaponData.Damage);

                DamageableTarget target = hit.collider.GetComponentInParent<DamageableTarget>();
                if (target != null)
                    target.ApplyDamage(weaponData.Damage);
            }
        }

        private void PlayEffect(AudioClip clip)
        {
            if (audioSource != null && clip != null)
                audioSource.PlayOneShot(clip);
        }
    }
}
