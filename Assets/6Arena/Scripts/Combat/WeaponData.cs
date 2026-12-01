using UnityEngine;

namespace SixArena.Combat
{
    [CreateAssetMenu(menuName = "6Arena/Combat/Weapon Data", fileName = "AssaultRifle")]
    public sealed class WeaponData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string weaponName = "Assault Rifle";
        [SerializeField] private float damage = 25f;

        [Header("Fire")]
        [SerializeField, Min(1f)] private float fireRate = 600f;
        [SerializeField, Min(0.1f)] private float range = 250f;
        [SerializeField, Range(0f, 10f)] private float spreadDegrees = 0.35f;
        [SerializeField, Range(0f, 5f)] private float recoilDegrees = 0.8f;

        [Header("Ammo")]
        [SerializeField, Min(1)] private int magazineSize = 30;
        [SerializeField, Min(0)] private int startingReserve = 120;
        [SerializeField, Min(0.1f)] private float reloadDuration = 2.1f;

        [Header("Camera")]
        [SerializeField, Range(35f, 90f)] private float normalFov = 62f;
        [SerializeField, Range(20f, 70f)] private float aimFov = 48f;

        public string WeaponName => weaponName;
        public float Damage => damage;
        public float FireInterval => 60f / Mathf.Max(1f, fireRate);
        public float Range => range;
        public float SpreadDegrees => spreadDegrees;
        public float RecoilDegrees => recoilDegrees;
        public int MagazineSize => magazineSize;
        public int StartingReserve => startingReserve;
        public float ReloadDuration => reloadDuration;
        public float NormalFov => normalFov;
        public float AimFov => aimFov;
    }
}
