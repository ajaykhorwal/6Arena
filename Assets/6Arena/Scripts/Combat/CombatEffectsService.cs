using System;
using System.Collections.Generic;
using SixArena.Core;
using UnityEngine;

namespace SixArena.Combat
{
    /// <summary>
    /// Pooled-friendly BGMI / Free Fire runtime VFX & procedural SFX service:
    /// faded glowing bullet tracers, 3D muzzle flashes, crimson blood splatter bursts,
    /// surface spark impacts, floating damage numbers, and procedural weapon/hit audio.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatEffectsService : MonoBehaviour
    {
        public struct FloatingDamagePopup
        {
            public Vector3 WorldPosition;
            public int Damage;
            public bool IsHeadshot;
            public float RemainingTime;
            public float TotalDuration;
        }

        private sealed class ActiveTracer
        {
            public LineRenderer Line;
            public Vector3 Start;
            public Vector3 End;
            public Color HeadColor;
            public Color TailColor;
            public float BaseWidth;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveLightFlash
        {
            public Light PointLight;
            public float PeakIntensity;
            public float Elapsed;
            public float Duration;
        }

        private static CombatEffectsService instance;
        private static Material sharedTracerMaterial;
        private static Material sharedParticleMaterial;
        private static readonly Dictionary<WeaponId, AudioClip> GunshotClips = new Dictionary<WeaponId, AudioClip>();
        private static AudioClip fleshHitClip;
        private static AudioClip playerHurtClip;

        private readonly List<ActiveTracer> activeTracers = new List<ActiveTracer>(64);
        private readonly List<ActiveLightFlash> activeFlashes = new List<ActiveLightFlash>(16);
        private readonly List<FloatingDamagePopup> damagePopups = new List<FloatingDamagePopup>(32);

        public static CombatEffectsService Instance => EnsureInstance();
        public IReadOnlyList<FloatingDamagePopup> ActiveDamagePopups => damagePopups;

        public static CombatEffectsService EnsureInstance()
        {
            if (instance != null)
                return instance;

            instance = FindFirstObjectByType<CombatEffectsService>();
            if (instance != null)
                return instance;

            var go = new GameObject("CombatEffectsService_Runtime");
            instance = go.AddComponent<CombatEffectsService>();
            DontDestroyOnLoad(go);
            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureSharedMaterials();
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            for (int i = activeTracers.Count - 1; i >= 0; i--)
            {
                ActiveTracer t = activeTracers[i];
                t.Elapsed += dt;
                float u = Mathf.Clamp01(t.Elapsed / Mathf.Max(0.01f, t.Duration));
                if (u >= 1f || t.Line == null)
                {
                    if (t.Line != null)
                        Destroy(t.Line.gameObject);
                    activeTracers.RemoveAt(i);
                    continue;
                }

                // Faded Free-Fire line streak: tail races smoothly forward while alpha fades cleanly
                Vector3 tailPos = Vector3.Lerp(t.Start, t.End, u * 0.65f);
                t.Line.SetPosition(0, tailPos);
                t.Line.SetPosition(1, t.End);

                float alpha = (1f - u) * (1f - u);
                float width = Mathf.Lerp(t.BaseWidth, t.BaseWidth * 0.25f, u);
                t.Line.startWidth = width * 0.35f;
                t.Line.endWidth = width;
                ApplyTracerGradient(t.Line, t.TailColor, t.HeadColor, alpha);
            }

            for (int i = activeFlashes.Count - 1; i >= 0; i--)
            {
                ActiveLightFlash f = activeFlashes[i];
                f.Elapsed += dt;
                float u = Mathf.Clamp01(f.Elapsed / Mathf.Max(0.01f, f.Duration));
                if (u >= 1f || f.PointLight == null)
                {
                    if (f.PointLight != null)
                        Destroy(f.PointLight.gameObject);
                    activeFlashes.RemoveAt(i);
                    continue;
                }

                f.PointLight.intensity = f.PeakIntensity * (1f - u);
            }

            for (int i = damagePopups.Count - 1; i >= 0; i--)
            {
                FloatingDamagePopup p = damagePopups[i];
                p.RemainingTime -= dt;
                p.WorldPosition += Vector3.up * (0.95f * dt);
                if (p.RemainingTime <= 0f)
                    damagePopups.RemoveAt(i);
                else
                    damagePopups[i] = p;
            }
        }

        public void SpawnBulletTracer(Vector3 start, Vector3 end, bool isHeavyOrSniper = false, bool isEnemyShot = false)
        {
            EnsureSharedMaterials();
            if ((end - start).sqrMagnitude < 0.05f)
                return;

            var go = new GameObject("FF_BulletTracer");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = sharedTracerMaterial;

            Color headCol = isEnemyShot
                ? new Color(1f, 0.38f, 0.22f, 1f)
                : (isHeavyOrSniper ? new Color(0.75f, 0.96f, 1f, 1f) : new Color(1f, 0.94f, 0.65f, 1f));
            Color tailCol = isEnemyShot
                ? new Color(1f, 0.14f, 0.06f, 0f)
                : (isHeavyOrSniper ? new Color(0.25f, 0.72f, 1f, 0f) : new Color(1f, 0.58f, 0.12f, 0f));

            float baseWidth = isHeavyOrSniper ? 0.048f : (isEnemyShot ? 0.036f : 0.028f);
            float duration = isHeavyOrSniper ? 0.22f : 0.15f;

            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = baseWidth * 0.3f;
            lr.endWidth = baseWidth;
            ApplyTracerGradient(lr, tailCol, headCol, 1f);

            activeTracers.Add(new ActiveTracer
            {
                Line = lr,
                Start = start,
                End = end,
                HeadColor = headCol,
                TailColor = tailCol,
                BaseWidth = baseWidth,
                Elapsed = 0f,
                Duration = duration
            });
        }

        public void SpawnMuzzleBlast(Vector3 position, Vector3 forward, WeaponId weaponId)
        {
            EnsureSharedMaterials();
            Vector3 dir = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;

            // Dynamic muzzle point light flicker
            var lightGo = new GameObject("MuzzleFlashLight");
            lightGo.transform.position = position + dir * 0.08f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.25f);
            l.range = weaponId == WeaponId.SniperRifle || weaponId == WeaponId.Shotgun ? 7f : 4.8f;
            float peak = weaponId == WeaponId.SniperRifle || weaponId == WeaponId.Shotgun ? 4.5f : 3.0f;
            l.intensity = peak;
            activeFlashes.Add(new ActiveLightFlash { PointLight = l, PeakIntensity = peak, Elapsed = 0f, Duration = 0.06f });

            // Fiery muzzle spark & flame puff burst
            var psGo = new GameObject("MuzzleBlastParticles");
            psGo.transform.SetPositionAndRotation(position, Quaternion.LookRotation(dir));
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                ps,
                burstCount: weaponId == WeaponId.Shotgun ? 16 : 10,
                startColorMin: new Color(1f, 0.92f, 0.55f, 0.95f),
                startColorMax: new Color(1f, 0.45f, 0.08f, 0.85f),
                speedMin: 2.5f,
                speedMax: 7.5f,
                sizeMin: 0.04f,
                sizeMax: 0.14f,
                lifeMin: 0.04f,
                lifeMax: 0.09f,
                gravity: 0f,
                coneAngle: 22f);
            Destroy(psGo, 0.35f);
        }

        public void SpawnBloodSplatter(Vector3 hitPoint, Vector3 hitNormal, Vector3 shotDir, bool isHeadshot)
        {
            EnsureSharedMaterials();
            Vector3 sprayDir = Vector3.Lerp(hitNormal.normalized, -shotDir.normalized, 0.35f).normalized;
            if (sprayDir.sqrMagnitude < 0.01f)
                sprayDir = Vector3.up;

            // 1. Arterial crimson blood droplets
            var dropGo = new GameObject("BloodSplatterDroplets");
            dropGo.transform.SetPositionAndRotation(hitPoint, Quaternion.LookRotation(sprayDir));
            ParticleSystem droplets = dropGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                droplets,
                burstCount: isHeadshot ? 30 : 20,
                startColorMin: new Color(0.72f, 0.04f, 0.04f, 1f),
                startColorMax: new Color(0.32f, 0.01f, 0.02f, 1f),
                speedMin: 2.2f,
                speedMax: isHeadshot ? 7.2f : 5.4f,
                sizeMin: 0.035f,
                sizeMax: isHeadshot ? 0.11f : 0.085f,
                lifeMin: 0.22f,
                lifeMax: 0.46f,
                gravity: 1.75f,
                coneAngle: 42f);
            Destroy(dropGo, 0.75f);

            // 2. Crimson blood mist puff
            var mistGo = new GameObject("BloodSplatterMist");
            mistGo.transform.SetPositionAndRotation(hitPoint, Quaternion.LookRotation(sprayDir));
            ParticleSystem mist = mistGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                mist,
                burstCount: isHeadshot ? 10 : 6,
                startColorMin: new Color(0.55f, 0.02f, 0.02f, 0.72f),
                startColorMax: new Color(0.24f, 0.01f, 0.01f, 0.55f),
                speedMin: 0.6f,
                speedMax: 2.1f,
                sizeMin: 0.14f,
                sizeMax: isHeadshot ? 0.34f : 0.24f,
                lifeMin: 0.18f,
                lifeMax: 0.32f,
                gravity: 0.2f,
                coneAngle: 55f);
            Destroy(mistGo, 0.6f);
        }

        public void SpawnSurfaceImpact(Vector3 hitPoint, Vector3 hitNormal)
        {
            EnsureSharedMaterials();
            Vector3 dir = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up;

            var sparkGo = new GameObject("ImpactSparksAndDust");
            sparkGo.transform.SetPositionAndRotation(hitPoint + dir * 0.02f, Quaternion.LookRotation(dir));
            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                ps,
                burstCount: 12,
                startColorMin: new Color(1f, 0.85f, 0.45f, 0.95f),
                startColorMax: new Color(0.75f, 0.68f, 0.54f, 0.75f),
                speedMin: 1.4f,
                speedMax: 4.8f,
                sizeMin: 0.03f,
                sizeMax: 0.10f,
                lifeMin: 0.12f,
                lifeMax: 0.28f,
                gravity: 1.1f,
                coneAngle: 48f);
            Destroy(sparkGo, 0.55f);
        }

        public void RegisterFloatingDamage(Vector3 worldPos, float damage, bool isHeadshot)
        {
            int rounded = Mathf.Max(1, Mathf.RoundToInt(damage));
            damagePopups.Add(new FloatingDamagePopup
            {
                WorldPosition = worldPos + new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f), 0.12f, UnityEngine.Random.Range(-0.18f, 0.18f)),
                Damage = rounded,
                IsHeadshot = isHeadshot,
                RemainingTime = 0.72f,
                TotalDuration = 0.72f
            });
        }

        public static AudioClip GetGunshotClip(WeaponId weaponId)
        {
            if (GunshotClips.TryGetValue(weaponId, out AudioClip cached) && cached != null)
                return cached;

            AudioClip generated = weaponId switch
            {
                WeaponId.SniperRifle => CreateSynthesizedShotClip($"SFX_{weaponId}", 0.48f, 95f, 0.85f, 9f),
                WeaponId.Shotgun => CreateSynthesizedShotClip($"SFX_{weaponId}", 0.36f, 110f, 0.95f, 11f),
                WeaponId.SMG => CreateSynthesizedShotClip($"SFX_{weaponId}", 0.14f, 220f, 0.75f, 24f),
                _ => CreateSynthesizedShotClip($"SFX_{weaponId}", 0.22f, 155f, 0.85f, 16f)
            };

            GunshotClips[weaponId] = generated;
            return generated;
        }

        public static AudioClip GetFleshHitClip()
        {
            if (fleshHitClip == null)
                fleshHitClip = CreateSynthesizedShotClip("SFX_FleshHit", 0.09f, 180f, 0.55f, 38f);
            return fleshHitClip;
        }

        public static AudioClip GetPlayerHurtClip()
        {
            if (playerHurtClip == null)
                playerHurtClip = CreateSynthesizedShotClip("SFX_PlayerHurt", 0.14f, 120f, 0.65f, 22f);
            return playerHurtClip;
        }

        private static AudioClip CreateSynthesizedShotClip(string clipName, float durationSeconds, float bodyHz, float noiseMix, float decayRate)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.Max(256, Mathf.RoundToInt(sampleRate * durationSeconds));
            float[] data = new float[sampleCount];

            uint seed = (uint)clipName.GetHashCode() ^ 0x9E3779B9u;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) & 0xFFFF) / 32768f - 1f;
                float pitchSweep = bodyHz * (1f + 2.2f * Mathf.Exp(-t * 42f));
                float punch = Mathf.Sin(2f * Mathf.PI * pitchSweep * t) * Mathf.Exp(-t * decayRate * 0.85f);
                float crack = white * Mathf.Exp(-t * decayRate) * noiseMix;
                data[i] = Mathf.Clamp((punch * 0.65f + crack) * 0.7f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void ApplyTracerGradient(LineRenderer lr, Color tailCol, Color headCol, float alpha)
        {
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(tailCol, 0f),
                    new GradientColorKey(Color.Lerp(tailCol, headCol, 0.55f), 0.55f),
                    new GradientColorKey(headCol, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.55f * alpha, 0.55f),
                    new GradientAlphaKey(0.95f * alpha, 0.90f),
                    new GradientAlphaKey(0f, 1f)
                });
            lr.colorGradient = grad;
        }

        private static void ConfigureOneShotParticles(
            ParticleSystem ps,
            int burstCount,
            Color startColorMin,
            Color startColorMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            float lifeMin,
            float lifeMax,
            float gravity,
            float coneAngle)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(startColorMin, startColorMax);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = 0.03f;

            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && sharedParticleMaterial != null)
            {
                renderer.sharedMaterial = sharedParticleMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            ps.Play();
        }

        private static void EnsureSharedMaterials()
        {
            if (sharedTracerMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color");
                if (shader != null)
                    sharedTracerMaterial = new Material(shader) { color = Color.white };
            }

            if (sharedParticleMaterial == null)
            {
                Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default")
                    ?? Shader.Find("Particles/Standard Unlit");
                if (pShader != null)
                {
                    sharedParticleMaterial = new Material(pShader) { color = Color.white };
                    if (sharedParticleMaterial.HasProperty("_Surface"))
                        sharedParticleMaterial.SetFloat("_Surface", 1f);
                }
            }
        }
    }
}
