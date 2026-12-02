using System;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterHealth : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maximumHealth = 100f;
        [SerializeField, Min(0f)] private float maximumArmor = 100f;
        [SerializeField] private bool startAtMaximumHealth = true;
        [SerializeField] private bool supportsKnockdown = false;

        public float MaximumHealth => maximumHealth;
        public float MaximumArmor => maximumArmor;
        public float CurrentHealth { get; private set; }
        public float CurrentArmor { get; private set; }
        public bool IsKnockedDown { get; private set; }
        public bool IsDead { get; private set; }
        public ulong LastAttackerClientId { get; private set; }

        public event Action<float, float> HealthChanged;
        public event Action<float, float> ArmorChanged;
        public event Action<float> Damaged;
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
        }

        public void SetKnockdownEnabled(bool enabledKnockdown)
        {
            supportsKnockdown = enabledKnockdown;
        }

        public bool ApplyDamage(float amount)
        {
            return ApplyDamage(amount, 0f, ulong.MaxValue);
        }

        public bool ApplyDamage(float amount, float armorPenetrationRatio, ulong attackerClientId)
        {
            if (amount <= 0f)
            {
                Debug.LogWarning("[6Arena] CharacterHealth.ApplyDamage ignored a non-positive amount.", this);
                return false;
            }

            if (IsDead)
                return false;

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

            if (CurrentHealth <= 0f)
            {
                if (supportsKnockdown && !IsKnockedDown)
                {
                    IsKnockedDown = true;
                    CurrentHealth = maximumHealth * 0.5f;
                    HealthChanged?.Invoke(CurrentHealth, maximumHealth);
                    KnockedDown?.Invoke();
                }
                else
                {
                    IsKnockedDown = false;
                    IsDead = true;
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
            CurrentHealth = Mathf.Max(25f, maximumHealth * 0.35f);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Revived?.Invoke();
            return true;
        }

        public void Respawn()
        {
            CurrentHealth = maximumHealth;
            CurrentArmor = 0f;
            IsKnockedDown = false;
            IsDead = false;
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
