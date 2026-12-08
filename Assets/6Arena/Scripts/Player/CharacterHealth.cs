using System;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterHealth : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maximumHealth = 200f;
        [SerializeField, Min(0f)] private float maximumArmor = 100f;
        [SerializeField] private bool startAtMaximumHealth = true;
        [SerializeField] private bool supportsKnockdown = false;
        [SerializeField, Range(10f, 15f)] private float knockdownBleedoutDuration = 12f;
        private float knockdownBleedoutRemaining;
        private float nextBleedoutHealthUpdate;

        [Header("Passive Healing (Out of Combat)")]
        [SerializeField] private bool enableAutoRegen = true;
        [SerializeField, Min(0f)] private float autoRegenDelaySeconds = 4.0f;
        [SerializeField, Min(0f)] private float autoRegenRatePerSecond = 6.0f;

        public float MaximumHealth => maximumHealth;
        public float MaximumArmor => maximumArmor;
        public float CurrentHealth { get; private set; }
        public float CurrentArmor { get; private set; }
        public bool IsKnockedDown { get; private set; }
        public bool IsDead { get; private set; }
        public ulong LastAttackerClientId { get; private set; }
        public ulong LastKnockAttackerClientId { get; private set; } = ulong.MaxValue;
        public float AutoRegenDelaySeconds => autoRegenDelaySeconds;
        public float AutoRegenRatePerSecond => autoRegenRatePerSecond;
        public float TimeSinceLastDamage { get; private set; }
        public bool IsAutoHealing { get; private set; }
        public Vector3 LastDamageOrigin { get; private set; }
        public bool HasLastDamageOrigin { get; private set; }

        public event Action<float, float> HealthChanged;
        public event Action<float, float> ArmorChanged;
        public event Action<float> Damaged;
        public event Action<float, Vector3, SixArena.Core.HitZone> DetailedDamaged;
        public event Action<float> Healed;
        public event Action KnockedDown;
        public event Action Revived;
        public event Action Died;
        public event Action Respawned;

        private void Awake()
        {
            if (startAtMaximumHealth)
                CurrentHealth = maximumHealth;
            else
                CurrentHealth = Mathf.Clamp(CurrentHealth, 0f, maximumHealth);

            TimeSinceLastDamage = autoRegenDelaySeconds;
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (IsKnockedDown && !IsDead)
            {
                Unity.Netcode.NetworkObject downedNetObj = GetComponent<Unity.Netcode.NetworkObject>();
                if (downedNetObj == null || !downedNetObj.IsSpawned || Unity.Netcode.NetworkManager.Singleton == null || Unity.Netcode.NetworkManager.Singleton.IsServer)
                {
                    knockdownBleedoutRemaining -= Time.deltaTime;
                    float bleedoutHealth = maximumHealth * 0.5f * Mathf.Clamp01(knockdownBleedoutRemaining / Mathf.Max(1f, knockdownBleedoutDuration));
                    if (Mathf.Abs(CurrentHealth - bleedoutHealth) >= 0.1f && Time.time >= nextBleedoutHealthUpdate)
                    {
                        CurrentHealth = bleedoutHealth;
                        HealthChanged?.Invoke(CurrentHealth, maximumHealth);
                        nextBleedoutHealthUpdate = Time.time + 0.25f;
                    }
                    if (knockdownBleedoutRemaining <= 0f)
                    {
                        CurrentHealth = 0f;
                        HealthChanged?.Invoke(CurrentHealth, maximumHealth);
                        IsKnockedDown = false;
                        IsDead = true;
                        IsAutoHealing = false;
                        Died?.Invoke();
                    }
                }
                return;
            }

            TimeSinceLastDamage += Time.deltaTime;

            if (!enableAutoRegen || IsDead || IsKnockedDown || CurrentHealth <= 0f || CurrentHealth >= maximumHealth)
            {
                IsAutoHealing = false;
                return;
            }

            if (TimeSinceLastDamage < autoRegenDelaySeconds)
            {
                IsAutoHealing = false;
                return;
            }

            Unity.Netcode.NetworkObject netObj = GetComponent<Unity.Netcode.NetworkObject>();
            if (netObj != null && netObj.IsSpawned && Unity.Netcode.NetworkManager.Singleton != null && !Unity.Netcode.NetworkManager.Singleton.IsServer)
                return;

            float healStep = autoRegenRatePerSecond * Time.deltaTime;
            if (healStep <= 0f)
            {
                IsAutoHealing = false;
                return;
            }

            IsAutoHealing = true;
            CurrentHealth = Mathf.Min(maximumHealth, CurrentHealth + healStep);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);

            if (CurrentHealth >= maximumHealth)
            {
                CurrentHealth = maximumHealth;
                IsAutoHealing = false;
            }
        }

        public void SetAutoRegenEnabled(bool enabledRegen)
        {
            enableAutoRegen = enabledRegen;
            if (!enabledRegen)
                IsAutoHealing = false;
        }

        public void SetKnockdownEnabled(bool enabledKnockdown)
        {
            supportsKnockdown = enabledKnockdown;
        }

        public bool ApplyDamage(float amount)
        {
            return ApplyDamage(amount, 0f, ulong.MaxValue, Vector3.zero, SixArena.Core.HitZone.Body);
        }

        public bool ApplyDamage(float amount, float armorPenetrationRatio, ulong attackerClientId)
        {
            return ApplyDamage(amount, armorPenetrationRatio, attackerClientId, Vector3.zero, SixArena.Core.HitZone.Body);
        }

        public bool ApplyDamage(float amount, float armorPenetrationRatio, ulong attackerClientId, Vector3 damageSourcePosition, SixArena.Core.HitZone zone = SixArena.Core.HitZone.Body)
        {
            if (amount <= 0f)
            {
                Debug.LogWarning("[6Arena] CharacterHealth.ApplyDamage ignored a non-positive amount.", this);
                return false;
            }

            if (IsDead)
                return false;

            TimeSinceLastDamage = 0f;
            IsAutoHealing = false;
            if (damageSourcePosition != Vector3.zero)
            {
                LastDamageOrigin = damageSourcePosition;
                HasLastDamageOrigin = true;
            }

            LastAttackerClientId = attackerClientId;
            float healthDamage = amount;

            if (CurrentArmor > 0f && !IsKnockedDown)
            {
                float absorbed = Mathf.Min(CurrentArmor, amount * (1f - Mathf.Clamp01(armorPenetrationRatio)));
                CurrentArmor = Mathf.Max(0f, CurrentArmor - absorbed);
                healthDamage = Mathf.Max(1f, amount - absorbed);
                ArmorChanged?.Invoke(CurrentArmor, maximumArmor);
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - healthDamage);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Damaged?.Invoke(healthDamage);
            DetailedDamaged?.Invoke(healthDamage, damageSourcePosition, zone);

            if (CurrentHealth <= 0f)
            {
                if (supportsKnockdown && !IsKnockedDown)
                {
                    IsKnockedDown = true;
                    LastKnockAttackerClientId = attackerClientId;
                    knockdownBleedoutRemaining = Mathf.Max(1f, knockdownBleedoutDuration);
                    nextBleedoutHealthUpdate = 0f;
                    CurrentHealth = maximumHealth * 0.5f;
                    HealthChanged?.Invoke(CurrentHealth, maximumHealth);
                    KnockedDown?.Invoke();
                }
                else
                {
                    IsKnockedDown = false;
                    IsDead = true;
                    IsAutoHealing = false;
                    Died?.Invoke();
                }
            }

            return true;
        }

        public bool ApplyArmor(float amount)
        {
            if (amount <= 0f || IsDead)
                return false;

            float prev = CurrentArmor;
            CurrentArmor = Mathf.Min(maximumArmor, CurrentArmor + amount);
            if (CurrentArmor <= prev)
                return false;

            ArmorChanged?.Invoke(CurrentArmor, maximumArmor);
            return true;
        }

        public bool ApplyHealing(float amount)
        {
            if (amount <= 0f)
            {
                Debug.LogWarning("[6Arena] CharacterHealth.ApplyHealing ignored a non-positive amount.", this);
                return false;
            }

            if (IsDead)
                return false;

            float previousHealth = CurrentHealth;
            CurrentHealth = Mathf.Min(maximumHealth, CurrentHealth + amount);
            float appliedHealing = CurrentHealth - previousHealth;
            if (appliedHealing <= 0f)
                return false;

            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Healed?.Invoke(appliedHealing);
            return true;
        }

        public bool Revive()
        {
            if (!IsKnockedDown || IsDead)
                return false;

            IsKnockedDown = false;
            LastKnockAttackerClientId = ulong.MaxValue;
            knockdownBleedoutRemaining = 0f;
            CurrentHealth = Mathf.Max(25f, maximumHealth * 0.35f);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Revived?.Invoke();
            return true;
        }

        public bool FinishKnockdown()
        {
            if (!IsKnockedDown || IsDead)
                return false;

            IsKnockedDown = false;
            IsDead = true;
            knockdownBleedoutRemaining = 0f;
            CurrentHealth = 0f;
            IsAutoHealing = false;
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Died?.Invoke();
            return true;
        }

        public void Respawn()
        {
            CurrentHealth = maximumHealth;
            CurrentArmor = 0f;
            IsKnockedDown = false;
            LastKnockAttackerClientId = ulong.MaxValue;
            knockdownBleedoutRemaining = 0f;
            IsDead = false;
            IsAutoHealing = false;
            TimeSinceLastDamage = autoRegenDelaySeconds;
            HasLastDamageOrigin = false;
            LastDamageOrigin = Vector3.zero;
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            ArmorChanged?.Invoke(CurrentArmor, maximumArmor);
            Respawned?.Invoke();
        }

        public void ApplyReplicatedState(float health, float armor, bool knockedDown, bool dead)
        {
            bool wasDead = IsDead;
            bool wasKnocked = IsKnockedDown;
            CurrentHealth = Mathf.Clamp(health, 0f, maximumHealth);
            CurrentArmor = Mathf.Clamp(armor, 0f, maximumArmor);
            IsKnockedDown = knockedDown;
            IsDead = dead;

            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            ArmorChanged?.Invoke(CurrentArmor, maximumArmor);
            if (!wasKnocked && knockedDown) KnockedDown?.Invoke();
            if (wasKnocked && !knockedDown && !dead) Revived?.Invoke();
            if (!wasDead && dead) Died?.Invoke();
            if (wasDead && !dead) Respawned?.Invoke();
        }

        public void TriggerReplicatedHitFeedback(float damage, Vector3 sourcePos, SixArena.Core.HitZone zone)
        {
            TimeSinceLastDamage = 0f;
            IsAutoHealing = false;
            if (sourcePos != Vector3.zero)
            {
                LastDamageOrigin = sourcePos;
                HasLastDamageOrigin = true;
            }
            Damaged?.Invoke(damage);
            DetailedDamaged?.Invoke(damage, sourcePos, zone);
        }

        private void OnValidate()
        {
            maximumHealth = Mathf.Max(1f, maximumHealth);
            maximumArmor = Mathf.Max(0f, maximumArmor);
            if (!Application.isPlaying)
            {
                CurrentHealth = Mathf.Clamp(CurrentHealth, 0f, maximumHealth);
                CurrentArmor = Mathf.Clamp(CurrentArmor, 0f, maximumArmor);
            }
        }
    }
}
