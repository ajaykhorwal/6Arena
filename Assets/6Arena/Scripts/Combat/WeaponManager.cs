using System.Collections.Generic;
using SixArena.Core;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Central catalog of WeaponStatsSO definitions across all 7 weapon categories.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponManager : MonoBehaviour
    {
        [SerializeField] private WeaponStatsSO[] weaponCatalog;

        private readonly Dictionary<WeaponId, WeaponStatsSO> byId = new Dictionary<WeaponId, WeaponStatsSO>();

        public static WeaponManager Instance { get; private set; }
        public IReadOnlyList<WeaponStatsSO> Catalog => weaponCatalog;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            RebuildLookup();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void SetCatalog(WeaponStatsSO[] weapons)
        {
            weaponCatalog = weapons;
            RebuildLookup();
        }

        public WeaponStatsSO GetWeapon(WeaponId id)
        {
            if (byId.Count == 0)
                RebuildLookup();
            return byId.TryGetValue(id, out WeaponStatsSO stats) ? stats : null;
        }

        private void RebuildLookup()
        {
            byId.Clear();
            if (weaponCatalog == null)
                return;

            foreach (WeaponStatsSO stats in weaponCatalog)
            {
                if (stats != null && stats.weaponId != WeaponId.None && !byId.ContainsKey(stats.weaponId))
                    byId.Add(stats.weaponId, stats);
            }
        }
    }
}
