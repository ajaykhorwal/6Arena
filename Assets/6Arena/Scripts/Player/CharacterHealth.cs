using System;
using UnityEngine;

namespace SixArena.Player
{
    [DisallowMultipleComponent]
    public sealed class CharacterHealth : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maximumHealth = 100f;
        [SerializeField] private bool startAtMaximumHealth = true;

        public float MaximumHealth => maximumHealth;
        public float CurrentHealth { get; private set; }
        public bool IsDead { get; private set; }

        public event Action<float, float> HealthChanged;
        public event Action<float> Damaged;
        public event Action<float> Healed;
        public event Action Died;
        public event Action Respawned;

        private void Awake()
        {
            if (startAtMaximumHealth)
                CurrentHealth = maximumHealth;
            else
                CurrentHealth = Mathf.Clamp(CurrentHealth, 0f, maximumHealth);
        }

        public bool ApplyDamage(float amount)
        {
            if (amount <= 0f)
            {
                Debug.LogWarning("[6Arena] CharacterHealth.ApplyDamage ignored a non-positive amount.", this);
                return false;
            }

            if (IsDead)
                return false;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Damaged?.Invoke(amount);
            if (CurrentHealth <= 0f)
            {
                IsDead = true;
                Died?.Invoke();
            }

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

        public void Respawn()
        {
            CurrentHealth = maximumHealth;
            IsDead = false;
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Respawned?.Invoke();
        }

        private void OnValidate()
        {
            maximumHealth = Mathf.Max(1f, maximumHealth);
            if (!Application.isPlaying)
                CurrentHealth = Mathf.Clamp(CurrentHealth, 0f, maximumHealth);
        }
    }
}
