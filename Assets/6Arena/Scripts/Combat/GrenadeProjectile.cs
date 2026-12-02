using System;
using SixArena.Player;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Physics throwable projectile for Frag, Smoke, and Flash grenades with fuse detonation
    /// and radial damage falloff.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class GrenadeProjectile : MonoBehaviour
    {
        [SerializeField] private float fuseSeconds = 3.2f;
        [SerializeField] private float explosionRadius = 7.5f;
        [SerializeField] private float maxDamage = 110f;
        [SerializeField] private LayerMask damageMask = ~0;
        [SerializeField] private ParticleSystem explosionVfxPrefab;
        [SerializeField] private AudioClip explosionClip;

        private readonly Collider[] hitBuffer = new Collider[32];
        private ulong ownerClientId;
        private bool authoritativeDamage = true;
        private bool detonated;

        public static event Action<Vector3, float, ulong> Exploded;

        public void Initialize(ulong ownerId, float fuse, float radius, float damage, bool applyDamage)
        {
            ownerClientId = ownerId;
            fuseSeconds = Mathf.Max(0.2f, fuse);
            explosionRadius = Mathf.Max(0.5f, radius);
            maxDamage = Mathf.Max(0f, damage);
            authoritativeDamage = applyDamage;
            Invoke(nameof(Detonate), fuseSeconds);
        }

        public void Detonate()
        {
            if (detonated)
                return;
            detonated = true;

            Vector3 center = transform.position;
            if (explosionVfxPrefab != null)
            {
                ParticleSystem vfx = Instantiate(explosionVfxPrefab, center, Quaternion.identity);
                Destroy(vfx.gameObject, 4f);
            }

            if (explosionClip != null)
                AudioSource.PlayClipAtPoint(explosionClip, center, 1f);

            if (authoritativeDamage && maxDamage > 0f)
            {
                int count = Physics.OverlapSphereNonAlloc(center, explosionRadius, hitBuffer, damageMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider col = hitBuffer[i];
                    if (col == null)
                        continue;

                    Vector3 closest = col.ClosestPoint(center);
                    float dist = Vector3.Distance(center, closest);
                    float falloff = Mathf.Clamp01(1f - dist / explosionRadius);
                    if (falloff <= 0f)
                        continue;

                    float dmg = maxDamage * falloff;
                    CharacterHealth ch = col.GetComponentInParent<CharacterHealth>();
                    if (ch != null)
                        ch.ApplyDamage(dmg);

                    DamageableTarget dt = col.GetComponentInParent<DamageableTarget>();
                    if (dt != null)
                        dt.ApplyDamage(dmg);
                }
            }

            Exploded?.Invoke(center, explosionRadius, ownerClientId);
            Destroy(gameObject);
        }
    }
}
