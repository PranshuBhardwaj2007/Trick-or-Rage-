using System;
using UnityEngine;

namespace TrickOrRage
{
    public sealed class PlayerHealth : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maxHealth = 3;
        public int CurrentHealth { get; private set; }
        public int MaxHealth => maxHealth;
        public bool IsDead => CurrentHealth <= 0;
        public event Action Died;
        private void Awake() => CurrentHealth = maxHealth;

        public void TakeDamage(int amount)
        {
            if (amount <= 0 || IsDead) return;
            CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
            if (IsDead) Died?.Invoke();
        }

        public void Heal(int amount)
        {
            if (amount > 0 && !IsDead) CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
        }

        public void Kill() => TakeDamage(CurrentHealth);
    }
}
