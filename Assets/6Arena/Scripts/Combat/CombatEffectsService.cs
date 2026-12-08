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

        private sealed class ExpandingShockwave
        {
            public Transform SphereTransform;
            public Material MaterialInstance;
            public Color BaseColor;
            public float MaxScale;
            public float Elapsed;
            public float Duration;
        }

        private static CombatEffectsService instance;
        private static Material sharedTracerMaterial;
        private static Material sharedParticleMaterial;
        private static readonly Dictionary<WeaponId, AudioClip> GunshotClips = new Dictionary<WeaponId, AudioClip>();
        private static readonly Dictionary<int, AudioClip> KillStreakClips = new Dictionary<int, AudioClip>();
        private static readonly Dictionary<int, AudioClip> KillVoiceClips = new Dictionary<int, AudioClip>();
        private static AudioClip killHeadshotVoiceClip;
        private static AudioClip matchVictoryVoiceClip;
        private static AudioClip matchDefeatVoiceClip;
        private static AudioClip matchDrawVoiceClip;
        private static AudioClip matchVictoryMusicClip;
        private static AudioClip matchDefeatMusicClip;
        private static AudioClip matchDrawMusicClip;
        private static AudioClip fleshHitClip;
        private static AudioClip playerHurtClip;
        private static AudioClip knifeSlashClip;
        private static AudioClip grenadeExplosionClip;
        private static AudioClip grenadeTickClip;
        private static AudioClip countdownTickClip;
        private static AudioClip countdownDropClip;
        private static AudioClip knockNotificationClip;

        private readonly List<ActiveTracer> activeTracers = new List<ActiveTracer>(64);
        private readonly List<ActiveLightFlash> activeFlashes = new List<ActiveLightFlash>(16);
        private readonly List<ExpandingShockwave> activeShockwaves = new List<ExpandingShockwave>(16);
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

            for (int i = activeShockwaves.Count - 1; i >= 0; i--)
            {
                ExpandingShockwave sw = activeShockwaves[i];
                sw.Elapsed += dt;
                float u = Mathf.Clamp01(sw.Elapsed / Mathf.Max(0.01f, sw.Duration));
                if (u >= 1f || sw.SphereTransform == null)
                {
                    if (sw.SphereTransform != null)
                        Destroy(sw.SphereTransform.gameObject);
                    if (sw.MaterialInstance != null)
                        Destroy(sw.MaterialInstance);
                    activeShockwaves.RemoveAt(i);
                    continue;
                }

                float easeOut = 1f - (1f - u) * (1f - u);
                float scale = Mathf.Lerp(0.4f, sw.MaxScale, easeOut);
                sw.SphereTransform.localScale = Vector3.one * scale;
                if (sw.MaterialInstance != null)
                {
                    Color c = sw.BaseColor;
                    c.a = (1f - u) * 0.55f;
                    sw.MaterialInstance.color = c;
                    if (sw.MaterialInstance.HasProperty("_BaseColor"))
                        sw.MaterialInstance.SetColor("_BaseColor", c);
                }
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
            if ((end - start).sqrMagnitude < 0.05f || activeTracers.Count >= 96)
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
            if (activeFlashes.Count < 20)
            {
                var lightGo = new GameObject("MuzzleFlashLight");
                lightGo.transform.position = position + dir * 0.08f;
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.72f, 0.25f);
                l.range = weaponId == WeaponId.SniperRifle || weaponId == WeaponId.Shotgun ? 7f : 4.8f;
                float peak = weaponId == WeaponId.SniperRifle || weaponId == WeaponId.Shotgun ? 4.5f : 3.0f;
                l.intensity = peak;
                activeFlashes.Add(new ActiveLightFlash { PointLight = l, PeakIntensity = peak, Elapsed = 0f, Duration = 0.06f });
            }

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

        public void SpawnKnifeSlash(Vector3 origin, Vector3 forward)
        {
            EnsureSharedMaterials();
            Vector3 dir = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            if (right.sqrMagnitude < 0.01f)
                right = Vector3.right;

            var slashGo = new GameObject("KnifeSlashArc");
            LineRenderer lr = slashGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 3;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = sharedTracerMaterial;

            Vector3 pStart = origin - right * 0.65f + Vector3.up * 0.48f + dir * 0.65f;
            Vector3 pEnd = origin + right * 0.65f - Vector3.up * 0.38f + dir * 0.90f;
            lr.SetPosition(0, pStart);
            lr.SetPosition(1, pEnd);
            lr.startWidth = 0.025f;
            lr.endWidth = 0.085f;
            Color headCol = new Color(0.85f, 0.96f, 1f, 1f);
            Color tailCol = new Color(0.25f, 0.72f, 1f, 0.25f);
            ApplyTracerGradient(lr, tailCol, headCol, 1f);

            activeTracers.Add(new ActiveTracer
            {
                Line = lr,
                Start = pStart,
                End = pEnd,
                HeadColor = headCol,
                TailColor = tailCol,
                BaseWidth = 0.085f,
                Elapsed = 0f,
                Duration = 0.14f
            });
        }

        public void SpawnGrenadeExplosion(Vector3 center, float radius)
        {
            EnsureSharedMaterials();
            float clampedR = Mathf.Max(2f, radius);

            // 1. Bright fiery explosion flash light
            var lightGo = new GameObject("ExplosionFlashLight");
            lightGo.transform.position = center + Vector3.up * 0.6f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.62f, 0.18f);
            l.range = clampedR * 2.6f;
            l.intensity = 14f;
            activeFlashes.Add(new ActiveLightFlash { PointLight = l, PeakIntensity = 14f, Elapsed = 0f, Duration = 0.32f });

            // 2. Expanding shockwave / fireball dome animation
            GameObject waveSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            waveSphere.name = "ExplosionShockwaveDome";
            waveSphere.transform.position = center + Vector3.up * 0.25f;
            Collider sphereCol = waveSphere.GetComponent<Collider>();
            if (sphereCol != null)
                Destroy(sphereCol);
            Renderer swRend = waveSphere.GetComponent<Renderer>();
            Material swMat = null;
            if (swRend != null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (s != null)
                {
                    swMat = new Material(s);
                    Color swCol = new Color(1f, 0.56f, 0.12f, 0.55f);
                    swMat.color = swCol;
                    if (swMat.HasProperty("_BaseColor")) swMat.SetColor("_BaseColor", swCol);
                    if (swMat.HasProperty("_Surface")) swMat.SetFloat("_Surface", 1f);
                    if (swMat.HasProperty("_SrcBlend")) swMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    if (swMat.HasProperty("_DstBlend")) swMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    if (swMat.HasProperty("_ZWrite")) swMat.SetInt("_ZWrite", 0);
                    swMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    swMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    swRend.sharedMaterial = swMat;
                }
                swRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                swRend.receiveShadows = false;
            }
            activeShockwaves.Add(new ExpandingShockwave
            {
                SphereTransform = waveSphere.transform,
                MaterialInstance = swMat,
                BaseColor = new Color(1f, 0.56f, 0.12f, 0.55f),
                MaxScale = clampedR * 1.45f,
                Elapsed = 0f,
                Duration = 0.36f
            });

            // 3. Fireball burst particles
            var fireGo = new GameObject("ExplosionFireball");
            fireGo.transform.SetPositionAndRotation(center + Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.up));
            ParticleSystem firePs = fireGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                firePs,
                burstCount: 38,
                startColorMin: new Color(1f, 0.94f, 0.50f, 1f),
                startColorMax: new Color(1f, 0.32f, 0.05f, 0.92f),
                speedMin: 4.5f,
                speedMax: 16f,
                sizeMin: 0.22f,
                sizeMax: 0.85f,
                lifeMin: 0.20f,
                lifeMax: 0.55f,
                gravity: -0.35f,
                coneAngle: 88f);
            Destroy(fireGo, 0.9f);

            // 4. Heavy dark smoke + shrapnel debris burst
            var smokeGo = new GameObject("ExplosionSmokePlume");
            smokeGo.transform.SetPositionAndRotation(center + Vector3.up * 0.35f, Quaternion.LookRotation(Vector3.up));
            ParticleSystem smokePs = smokeGo.AddComponent<ParticleSystem>();
            ConfigureOneShotParticles(
                smokePs,
                burstCount: 28,
                startColorMin: new Color(0.24f, 0.24f, 0.26f, 0.88f),
                startColorMax: new Color(0.10f, 0.10f, 0.11f, 0.72f),
                speedMin: 2.0f,
                speedMax: 8.5f,
                sizeMin: 0.55f,
                sizeMax: 1.65f,
                lifeMin: 0.65f,
                lifeMax: 1.45f,
                gravity: -0.15f,
                coneAngle: 75f);
            Destroy(smokeGo, 1.8f);
        }

        public static AudioClip GetKnifeSlashClip()
        {
            if (knifeSlashClip == null)
                knifeSlashClip = CreateSynthesizedShotClip("SFX_KnifeSlash", 0.14f, 420f, 0.85f, 26f);
            return knifeSlashClip;
        }

        public static AudioClip GetGrenadeWarningTickClip()
        {
            if (grenadeTickClip == null)
                grenadeTickClip = CreateCountdownClip("SFX_GrenadeTick", 0.08f, 1520f, 2040f, false);
            return grenadeTickClip;
        }

        public static AudioClip GetExplosionClip()
        {
            if (grenadeExplosionClip != null)
                return grenadeExplosionClip;

            const int sampleRate = 22050;
            const float durationSeconds = 1.35f;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            float[] data = new float[sampleCount];

            uint seed = 0x5EEDB1A5u;
            float lowPass = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) & 0xFFFF) / 32768f - 1f;

                // Deep sub-bass concussion drop + mid punch + filtered rumble tail
                float subFreq = 42f + 135f * Mathf.Exp(-t * 14f);
                float sub = Mathf.Sin(2f * Mathf.PI * subFreq * t) * Mathf.Exp(-t * 3.8f) * 0.75f;
                float crack = white * Mathf.Exp(-t * 18f) * 0.75f;
                lowPass = Mathf.Lerp(lowPass, white, 0.14f);
                float rumble = lowPass * Mathf.Exp(-t * 2.7f) * 0.95f;
                data[i] = Mathf.Clamp((sub + crack + rumble) * 0.92f, -1f, 1f);
            }

            grenadeExplosionClip = AudioClip.Create("SFX_GrenadeExplosion", sampleCount, 1, sampleRate, false);
            grenadeExplosionClip.SetData(data, 0);
            return grenadeExplosionClip;
        }

        public static AudioClip GetKillVoiceClip(int streakCount)
        {
            int tier = Mathf.Clamp(streakCount, 1, 5);
            if (KillVoiceClips.TryGetValue(tier, out AudioClip cached) && cached != null)
                return cached;

            AudioClip loaded = Resources.Load<AudioClip>($"Audio/Kill_{tier}");
            if (loaded != null)
                KillVoiceClips[tier] = loaded;
            return loaded;
        }

        public static AudioClip GetHeadshotVoiceClip()
        {
            if (killHeadshotVoiceClip == null)
                killHeadshotVoiceClip = Resources.Load<AudioClip>("Audio/Kill_Headshot");
            return killHeadshotVoiceClip;
        }

        public static AudioClip GetMatchOutcomeVoiceClip(bool isVictory, bool isDraw)
        {
            if (isDraw)
            {
                if (matchDrawVoiceClip == null) matchDrawVoiceClip = Resources.Load<AudioClip>("Audio/Match_Draw");
                return matchDrawVoiceClip;
            }
            if (isVictory)
            {
                if (matchVictoryVoiceClip == null) matchVictoryVoiceClip = Resources.Load<AudioClip>("Audio/Match_Victory");
                return matchVictoryVoiceClip;
            }
            if (matchDefeatVoiceClip == null) matchDefeatVoiceClip = Resources.Load<AudioClip>("Audio/Match_Defeat");
            return matchDefeatVoiceClip;
        }

        public static AudioClip GetMatchOutcomeMusicClip(bool isVictory, bool isDraw)
        {
            if (isDraw)
            {
                if (matchDrawMusicClip == null)
                    matchDrawMusicClip = CreateMatchOutcomeMusic("SFX_MatchDrawTheme", new[] { 293.66f, 329.63f, 349.23f, 293.66f }, 4.0f, true);
                return matchDrawMusicClip;
            }
            if (isVictory)
            {
                if (matchVictoryMusicClip == null)
                    matchVictoryMusicClip = CreateMatchOutcomeMusic("SFX_MatchVictoryAnthem", new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 4.6f, false);
                return matchVictoryMusicClip;
            }
            if (matchDefeatMusicClip == null)
                matchDefeatMusicClip = CreateMatchOutcomeMusic("SFX_MatchDefeatTheme", new[] { 293.66f, 261.63f, 220.00f, 174.61f }, 4.2f, true);
            return matchDefeatMusicClip;
        }

        private static AudioClip CreateMatchOutcomeMusic(string clipName, float[] progression, float durationSeconds, bool somber)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            float[] data = new float[sampleCount];
            float stepDur = durationSeconds / Mathf.Max(1, progression.Length);

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                int step = Mathf.Min(progression.Length - 1, Mathf.FloorToInt(t / stepDur));
                float localT = t - step * stepDur;
                float root = progression[step];

                float globalEnv = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((durationSeconds - t) / 0.6f);
                float noteEnv = somber
                    ? Mathf.Exp(-localT * 1.4f) * Mathf.Clamp01(localT / 0.04f)
                    : Mathf.Exp(-localT * 1.1f) * Mathf.Clamp01(localT / 0.015f);

                float pad = Mathf.Sin(2f * Mathf.PI * root * t) * 0.45f
                          + Mathf.Sin(2f * Mathf.PI * (root * (somber ? 1.1892f : 1.25f)) * t) * 0.25f
                          + Mathf.Sin(2f * Mathf.PI * (root * 0.5f) * t) * 0.35f;

                if (!somber)
                    pad += Mathf.Sin(2f * Mathf.PI * (root * 1.5f) * t) * 0.22f;

                data[i] = Mathf.Clamp(pad * noteEnv * globalEnv * 0.65f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip GetKillNotificationClip(bool isHeadshot, int streakCount = 1)
        {
            int tier = Mathf.Clamp(streakCount, 1, 5);
            int key = tier + (isHeadshot ? 10 : 0);
            if (KillStreakClips.TryGetValue(key, out AudioClip cached) && cached != null)
                return cached;

            AudioClip created = CreateEscalatingKillClip($"SFX_KillTier{tier}_{(isHeadshot ? "HS" : "Std")}", tier, isHeadshot);
            KillStreakClips[key] = created;
            return created;
        }

        public static AudioClip GetKnockNotificationClip()
        {
            if (knockNotificationClip != null)
                return knockNotificationClip;

            const int sampleRate = 22050;
            const float duration = 0.28f;
            int sampleCount = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Clamp01((duration - t) / 0.09f) * Mathf.Clamp01(t / 0.008f);
                float frequency = t < 0.11f ? Mathf.Lerp(880f, 720f, t / 0.11f) : Mathf.Lerp(720f, 590f, (t - 0.11f) / (duration - 0.11f));
                data[i] = (Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.72f
                    + Mathf.Sin(2f * Mathf.PI * frequency * 2f * t) * 0.18f) * envelope * 0.55f;
            }

            knockNotificationClip = AudioClip.Create("SFX_KnockConfirmed", sampleCount, 1, sampleRate, false);
            knockNotificationClip.SetData(data, 0);
            return knockNotificationClip;
        }

        private static AudioClip CreateEscalatingKillClip(string clipName, int tier, bool isHeadshot)
        {
            const int sampleRate = 22050;
            float durationSeconds = 0.34f + (tier - 1) * 0.11f;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            float[] data = new float[sampleCount];

            // Distinct ascending intervals per kill tier (1st, 2nd, 3rd, 4th, 5th+)
            float[][] tierNotes =
            {
                new[] { 659.25f },                                 // 1st Kill: single decisive E5 punch
                new[] { 659.25f, 880.00f },                        // 2nd Kill: crisp two-step E5 -> A5
                new[] { 659.25f, 830.61f, 987.77f },               // 3rd Kill: major triad fanfare
                new[] { 659.25f, 830.61f, 987.77f, 1318.51f },     // 4th Kill: full 4-note octave rise
                new[] { 659.25f, 830.61f, 987.77f, 1318.51f, 1661.22f } // 5th+ Kill: unstoppable stadium chord
            };

            float[] notes = tierNotes[Mathf.Clamp(tier - 1, 0, tierNotes.Length - 1)];
            float noteGap = 0.068f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;

                // Impact sub-thump on kill confirm
                sum += Mathf.Sin(2f * Mathf.PI * (92f * Mathf.Exp(-t * 15f)) * t) * Mathf.Exp(-t * 17f) * 0.44f;

                // Crisp metallic headshot ping at t=0
                if (isHeadshot)
                    sum += Mathf.Sin(2f * Mathf.PI * 1975.5f * t) * Mathf.Exp(-t * 16f) * 0.35f;

                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * noteGap;
                    if (t < start)
                        continue;
                    float nt = t - start;
                    float env = Mathf.Exp(-nt * 9.5f) * Mathf.Clamp01(nt / 0.004f);
                    float f = notes[n];
                    sum += (Mathf.Sin(2f * Mathf.PI * f * nt) * 0.72f + Mathf.Sin(2f * Mathf.PI * (f * 1.5f) * nt) * 0.22f) * env * 0.36f;
                }

                data[i] = Mathf.Clamp(sum, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip GetCountdownTickClip(bool isFinalDrop)
        {
            if (isFinalDrop)
            {
                if (countdownDropClip == null)
                    countdownDropClip = CreateCountdownClip("SFX_DropLaunch", 0.55f, 523.25f, 1046.5f, true);
                return countdownDropClip;
            }

            if (countdownTickClip == null)
                countdownTickClip = CreateCountdownClip("SFX_CountdownTick", 0.16f, 987.77f, 1318.5f, false);
            return countdownTickClip;
        }

        private static AudioClip CreateKillChimeClip(string clipName, float durationSeconds, float f1, float f2, float f3)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float thump = Mathf.Sin(2f * Mathf.PI * (85f * Mathf.Exp(-t * 16f)) * t) * Mathf.Exp(-t * 18f) * 0.45f;
                float tone1 = Mathf.Sin(2f * Mathf.PI * f1 * t) * Mathf.Exp(-t * 11f) * 0.32f;
                float tone2 = t > 0.055f ? Mathf.Sin(2f * Mathf.PI * f2 * (t - 0.055f)) * Mathf.Exp(-(t - 0.055f) * 9f) * 0.36f : 0f;
                float tone3 = t > 0.11f ? Mathf.Sin(2f * Mathf.PI * f3 * (t - 0.11f)) * Mathf.Exp(-(t - 0.11f) * 8f) * 0.30f : 0f;
                data[i] = Mathf.Clamp(thump + tone1 + tone2 + tone3, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCountdownClip(string clipName, float durationSeconds, float baseHz, float accentHz, bool isLaunch)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                if (!isLaunch)
                {
                    float env = Mathf.Exp(-t * 22f) * Mathf.Clamp01(t / 0.004f);
                    float beep = (Mathf.Sin(2f * Mathf.PI * baseHz * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * accentHz * t) * 0.35f) * env;
                    data[i] = Mathf.Clamp(beep * 0.85f, -1f, 1f);
                }
                else
                {
                    float env = Mathf.Exp(-t * 5.2f) * Mathf.Clamp01(t / 0.01f);
                    float chord = Mathf.Sin(2f * Mathf.PI * baseHz * t) * 0.35f
                                + Mathf.Sin(2f * Mathf.PI * (baseHz * 1.25f) * t) * 0.30f
                                + Mathf.Sin(2f * Mathf.PI * accentHz * t) * 0.35f;
                    float sub = Mathf.Sin(2f * Mathf.PI * (70f + 120f * Mathf.Exp(-t * 8f)) * t) * Mathf.Exp(-t * 7f) * 0.45f;
                    data[i] = Mathf.Clamp((chord * env) + sub, -1f, 1f);
                }
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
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
