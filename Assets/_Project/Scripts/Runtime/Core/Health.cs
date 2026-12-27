using System;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public class Health : MonoBehaviour, IDamageable
    {
        public float maxHealth = 1000f;
        public int team = Teams.Neutral;
        [Tooltip("Multiplier for bullet damage (armor).")]
        public float bulletDamageMul = 1f;
        [Tooltip("Multiplier for explosive damage.")]
        public float explosiveDamageMul = 1f;
        [Tooltip("Seconds without being hit before the health comes back by itself.")]
        public float regenDelay = 0f;
        public float regenPerSecond = 0f;
        public bool invulnerable;

        public float Current { get; private set; }
        public bool IsAlive { get { return Current > 0f; } }
        public int Team { get { return team; } }
        public float Normalized { get { return maxHealth > 0f ? Current / maxHealth : 0f; } }
        public float LastCombatTime { get; private set; }
        /// <summary>The health is coming back by itself right now.</summary>
        public bool Regenerating { get; private set; }
        float lastHurt = -999f;

        /// <summary>
        /// Asked right before a hit would kill. Returning true means "I survive this" (the owner sets the health itself,
        /// with <see cref="Set"/>): used for the downed state.
        /// </summary>
        public Func<DamageInfo, bool> BeforeDeath;

        /// <summary>What he wears: takes its part of a hit before the health does (see Soldier.WearArmor).</summary>
        public Func<DamageInfo, DamageInfo> Armor;

        public event Action<DamageInfo> Damaged;
        public event Action<DamageInfo> Died;
        public event Action Changed;

        void Awake()
        {
            Current = maxHealth;
            LastCombatTime = -999f;
        }

        public void ResetHealth()
        {
            Current = maxHealth;
            LastCombatTime = -999f;
            lastHurt = -999f;
            if (Changed != null) Changed();
        }

        /// <summary>No healing by itself for now (the wait starts again from this moment).</summary>
        public void HoldRegen()
        {
            lastHurt = Time.time;
        }

        /// <summary>Call when this unit attacks (healing by itself does not wait for this: only for being hit).</summary>
        public void NotifyCombat()
        {
            LastCombatTime = Time.time;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive || invulnerable) return;
            info.amount *= info.explosive ? explosiveDamageMul : bulletDamageMul;
            if (info.amount <= 0f) return;
            if (Armor != null) info = Armor(info);
            lastHurt = Time.time;

            if (info.amount > 0f && Current - info.amount <= 0f && BeforeDeath != null && BeforeDeath(info))
            {
                LastCombatTime = Time.time;
                if (Damaged != null) Damaged(info);
                if (Changed != null) Changed();
                return;
            }

            Current = Mathf.Max(0f, Current - info.amount);
            LastCombatTime = Time.time;
            if (Damaged != null) Damaged(info);
            if (Changed != null) Changed();
            if (Current <= 0f && Died != null) Died(info);
        }

        /// <summary>Put the health at a value (going down, getting back up).</summary>
        public void Set(float value)
        {
            Current = Mathf.Clamp(value, 0f, maxHealth);
            if (Changed != null) Changed();
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            Current = Mathf.Min(maxHealth, Current + amount);
            if (Changed != null) Changed();
        }

        void Update()
        {
            Regenerating = false;
            if (regenPerSecond <= 0f || !IsAlive || Current >= maxHealth) return;
            if (Time.time - lastHurt < regenDelay) return;
            Regenerating = true;
            Current = Mathf.Min(maxHealth, Current + regenPerSecond * Time.deltaTime);
            if (Changed != null) Changed();
        }
    }
}
