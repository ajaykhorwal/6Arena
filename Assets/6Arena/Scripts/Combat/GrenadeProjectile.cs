using System;
using System.Collections.Generic;
using SixArena.Audio;
using SixArena.Core;
using SixArena.Player;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Physics throwable frag grenade with bounced trajectory, visible blinking red beacon,
    /// live proximity warning registration, fuse tick audio, multi-stage explosion VFX/SFX,
    /// and deduplicated distance-scaled AoE blast damage to all targets (self, teammates, opponents, bots).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class GrenadeProjectile : MonoBehaviour
    {
        public static readonly List<GrenadeProjectile> ActiveGrenades = new List<GrenadeProjectile>();
        public static event Action<Vector3, float, ulong> Exploded;
        public static event Action<ulong, CharacterHealth, float, bool> VictimDamaged;

        [SerializeField] private float fuseSeconds = 2.8f;
        [SerializeField] private float explosionRadius = 8.0f;
        [SerializeField] private float maxDamage = 135f;
        [SerializeField] private LayerMask damageMask = ~0;
        [SerializeField] private ParticleSystem explosionVfxPrefab;
        [SerializeField] private AudioClip explosionClip;

        private readonly Collider[] hitBuffer = new Collider[64];
        private readonly Dictionary<CharacterHealth, float> uniqueCharMinDist = new Dictionary<CharacterHealth, float>(16);
        private readonly Dictionary<DamageableTarget, float> uniqueTargetMinDist = new Dictionary<DamageableTarget, float>(16);

        private static PhysicsMaterial sharedBouncePhysMat;
        private static Material sharedBodyMat;
        private static Material sharedTrailMat;

        private ulong ownerClientId;
        private bool authoritativeDamage = true;
        private bool detonated;
        private float fuseRemaining;
        private float tickSoundTimer = 0.25f;
        private Light beaconLight;
        private Renderer beaconRenderer;
        private Material beaconMat;
        private bool visualsBuilt;

        public ulong OwnerClientId => ownerClientId;
        public float ExplosionRadius => explosionRadius;
        public float FuseRemaining => Mathf.Max(0f, fuseRemaining);

        private void OnEnable()
        {
            if (!ActiveGrenades.Contains(this))
                ActiveGrenades.Add(this);
        }

        private void OnDisable()
        {
            ActiveGrenades.Remove(this);
        }

        private void OnDestroy()
        {
            ActiveGrenades.Remove(this);
            if (beaconMat != null)
                Destroy(beaconMat);
        }

        public void Initialize(ulong ownerId, float fuse, float radius, float damage, bool applyDamage, GameObject throwerRoot = null)
        {
            ownerClientId = ownerId;
            fuseSeconds = Mathf.Clamp(fuse, 0.3f, 6f);
            fuseRemaining = fuseSeconds;
            explosionRadius = Mathf.Max(1.5f, radius);
            maxDamage = Mathf.Max(10f, damage);
            authoritativeDamage = applyDamage;

            ConfigurePhysicsAndIgnoreThrower(throwerRoot);
            EnsureVisualsAndBeacon();
        }

        private void ConfigurePhysicsAndIgnoreThrower(GameObject throwerRoot)
        {
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.mass = 0.45f;
                rb.angularDamping = 0.6f;
                rb.linearDamping = 0.12f;
                rb.AddTorque(UnityEngine.Random.onUnitSphere * 12f, ForceMode.VelocityChange);
            }

            SphereCollider col = GetComponent<SphereCollider>();
            if (col == null)
                col = gameObject.AddComponent<SphereCollider>();
            col.radius = 0.5f;
            col.isTrigger = false;

            if (col.sharedMaterial == null)
            {
                if (sharedBouncePhysMat == null)
                {
                    sharedBouncePhysMat = new PhysicsMaterial("GrenadeBounce")
                    {
                        bounciness = 0.42f,
                        dynamicFriction = 0.55f,
                        staticFriction = 0.55f,
                        bounceCombine = PhysicsMaterialCombine.Average
                    };
                }
                col.sharedMaterial = sharedBouncePhysMat;
            }

            if (throwerRoot != null)
            {
                foreach (Collider c in throwerRoot.GetComponentsInChildren<Collider>(true))
                {
                    if (c != null && c != col)
                        Physics.IgnoreCollision(col, c, true);
                }
            }
        }

        private void EnsureVisualsAndBeacon()
        {
            if (visualsBuilt)
                return;
            visualsBuilt = true;

            // Hide raw placeholder sphere renderer if we created a bare primitive, then attach distinct grenade parts
            MeshRenderer rootMr = GetComponent<MeshRenderer>();
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");

            if (rootMr != null)
            {
                if (sharedBodyMat == null && litShader != null)
                {
                    Color olive = new Color(0.22f, 0.28f, 0.18f, 1f);
                    sharedBodyMat = new Material(litShader) { color = olive };
                    if (sharedBodyMat.HasProperty("_BaseColor")) sharedBodyMat.SetColor("_BaseColor", olive);
                }
                if (sharedBodyMat != null)
                    rootMr.sharedMaterial = sharedBodyMat;
            }

            // Glowing blinking red warning beacon on top of grenade
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beacon.name = "GrenadeWarningBeacon";
            beacon.transform.SetParent(transform, false);
            beacon.transform.localPosition = new Vector3(0f, 0.62f, 0f);
            beacon.transform.localScale = Vector3.one * 0.55f;
            Collider bCol = beacon.GetComponent<Collider>();
            if (bCol != null)
                DestroyImmediate(bCol);

            beaconRenderer = beacon.GetComponent<Renderer>();
            if (beaconRenderer != null && unlitShader != null)
            {
                beaconMat = new Material(unlitShader) { color = Color.red };
                if (beaconMat.HasProperty("_BaseColor")) beaconMat.SetColor("_BaseColor", Color.red);
                beaconRenderer.sharedMaterial = beaconMat;
            }

            beaconLight = beacon.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1f, 0.15f, 0.08f);
            beaconLight.range = 6.5f;
            beaconLight.intensity = 3.5f;

            // Trail so thrown path is clearly visible to nearby players
            TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 0.08f;
            trail.endWidth = 0.01f;
            if (unlitShader != null)
            {
                if (sharedTrailMat == null)
                    sharedTrailMat = new Material(unlitShader) { color = new Color(1f, 0.35f, 0.15f, 0.85f) };
                trail.sharedMaterial = sharedTrailMat;
            }
        }

        private void Update()
        {
            if (detonated)
                return;

            float dt = Time.deltaTime;
            fuseRemaining -= dt;

            // Blink warning beacon faster as fuse gets low
            float blinkRate = fuseRemaining <= 1.0f ? 16f : 7f;
            bool blinkOn = Mathf.Sin(Time.time * blinkRate) > 0f;
            if (beaconLight != null)
                beaconLight.intensity = blinkOn ? 5.5f : 0.4f;
            if (beaconMat != null)
            {
                Color c = blinkOn ? new Color(1f, 0.18f, 0.12f, 1f) : new Color(0.35f, 0.05f, 0.04f, 1f);
                beaconMat.color = c;
                if (beaconMat.HasProperty("_BaseColor")) beaconMat.SetColor("_BaseColor", c);
            }

            tickSoundTimer -= dt;
            if (tickSoundTimer <= 0f)
            {
                tickSoundTimer = fuseRemaining <= 1.0f ? 0.22f : 0.48f;
                AudioClip tick = CombatEffectsService.GetGrenadeWarningTickClip();
                if (tick != null && AudioManager.Instance != null)
                    AudioManager.Instance.PlayClipAtPosition(tick, transform.position, 0.55f);
            }

            if (fuseRemaining <= 0f)
                Detonate();
        }

        public void Detonate()
        {
            if (detonated)
                return;
            detonated = true;
            ActiveGrenades.Remove(this);

            Vector3 center = transform.position;
            if (explosionVfxPrefab != null)
            {
                ParticleSystem vfx = Instantiate(explosionVfxPrefab, center, Quaternion.identity);
                Destroy(vfx.gameObject, 4f);
            }
            CombatEffectsService.Instance.SpawnGrenadeExplosion(center, explosionRadius);

            AudioClip blastAudio = explosionClip != null ? explosionClip : CombatEffectsService.GetExplosionClip();
            if (blastAudio != null)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayClipAtPosition(blastAudio, center, 1.0f);
                else
                    AudioSource.PlayClipAtPoint(blastAudio, center, 1.0f);
            }

            if (authoritativeDamage && maxDamage > 0f)
            {
                uniqueCharMinDist.Clear();
                uniqueTargetMinDist.Clear();

                int count = Physics.OverlapSphereNonAlloc(center, explosionRadius, hitBuffer, damageMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider col = hitBuffer[i];
                    if (col == null || col.transform == transform || col.transform.IsChildOf(transform))
                        continue;

                    CharacterHealth ch = col.GetComponentInParent<CharacterHealth>();
                    DamageableTarget dt = ch == null ? col.GetComponentInParent<DamageableTarget>() : null;
                    if (ch == null && dt == null)
                        continue;

                    bool supportsClosestPoint = col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex);
                    Vector3 closest = supportsClosestPoint ? col.ClosestPoint(center) : col.bounds.ClosestPoint(center);
                    float dist = Vector3.Distance(center, closest);

                    if (ch != null && !ch.IsDead)
                    {
                        if (!uniqueCharMinDist.TryGetValue(ch, out float existingDist) || dist < existingDist)
                            uniqueCharMinDist[ch] = dist;
                    }

                    if (dt != null && !dt.IsDead)
                    {
                        if (!uniqueTargetMinDist.TryGetValue(dt, out float existingDist) || dist < existingDist)
                            uniqueTargetMinDist[dt] = dist;
                    }
                }

                // Damages ALL targets in blast radius (self, player, teammates, opponents, bots) scaled smoothly by distance
                foreach (KeyValuePair<CharacterHealth, float> kvp in uniqueCharMinDist)
                {
                    CharacterHealth ch = kvp.Key;
                    float distFrac = Mathf.Clamp01(kvp.Value / explosionRadius);
                    float falloff = Mathf.Lerp(1f, 0.18f, distFrac);
                    float dmg = maxDamage * falloff;

                    if (ch.ApplyDamage(dmg, 0.70f, ownerClientId, center, HitZone.Body))
                    {
                        CombatEffectsService.Instance.SpawnBloodSplatter(ch.transform.position + Vector3.up * 1.1f, Vector3.up, (ch.transform.position - center).normalized, false);
                        VictimDamaged?.Invoke(ownerClientId, ch, dmg, ch.IsDead);
                    }
                }

                foreach (KeyValuePair<DamageableTarget, float> kvp in uniqueTargetMinDist)
                {
                    float distFrac = Mathf.Clamp01(kvp.Value / explosionRadius);
                    float falloff = Mathf.Lerp(1f, 0.18f, distFrac);
                    kvp.Key.ApplyDamage(maxDamage * falloff);
                }
            }

            Exploded?.Invoke(center, explosionRadius, ownerClientId);
            Destroy(gameObject);
        }
    }
}
