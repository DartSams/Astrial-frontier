using UnityEngine;

namespace AstralFrontier
{
    public interface IAstralDamageable
    {
        void TakeDamage(float amount, bool isCrit = false);
        bool IsDead { get; }
        Transform DamageTransform { get; }
        string DisplayName { get; }
    }
}
