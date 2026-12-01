using System;
using UnityEngine;

namespace SixArena.Combat
{
    [DisallowMultipleComponent]
    public sealed class DamageableTarget : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maximumHealth = 100f;
        [SerializeField] private bool destroyOnDeath;

        public float MaximumHealth => maximumHealth;
        public float CurrentHealth { get; private set; }
        public bool IsDead { get; private set; }

        public event Action<float, float> HealthChanged;
        public event Action<float> Damaged;
        public event Action Died;

        private void Awake()
        {
            CurrentHealth = maximumHealth;
        }

        public bool ApplyDamage(float amount)
        {
            if (amount <= 0f || IsDead)
                return false;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
            Damaged?.Invoke(amount);

            if (CurrentHealth <= 0f)
            {
                IsDead = true;
                Died?.Invoke();
                if (destroyOnDeath)
                    Destroy(gameObject, 1f);
            }

            return true;
        }

        public void Restore()
        {
            IsDead = false;
            CurrentHealth = maximumHealth;
            HealthChanged?.Invoke(CurrentHealth, maximumHealth);
        }

        private void OnValidate()
        {
            maximumHealth = Mathf.Max(1f, maximumHealth);
            if (!Application.isPlaying)
                CurrentHealth = Mathf.Clamp(CurrentHealth, 0f, maximumHealth);
        }
    }
}
