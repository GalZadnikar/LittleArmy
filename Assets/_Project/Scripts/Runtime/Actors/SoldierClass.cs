using System;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Everything a class or an upgrade can change about a soldier.</summary>
    public enum ClassStat
    {
        /// <summary>Max health. Value is added to a multiplier of 1 (0.2 = +20 %).</summary>
        Health,
        /// <summary>Move speed, +fraction.</summary>
        MoveSpeed,
        /// <summary>Bullet damage, +fraction.</summary>
        Damage,
        /// <summary>Explosion damage (launchers, the bomb), +fraction.</summary>
        ExplosiveDamage,
        /// <summary>Reload speed, +fraction (0.3 = bars come back 30 % faster).</summary>
        ReloadSpeed,
        /// <summary>Extra ammo bars on every gun (whole number).</summary>
        AmmoBars,
        /// <summary>Health per second given to teammates standing close (and a third of it to himself).</summary>
        HealAura,
        /// <summary>Size of the heal aura, +fraction of the base 4.5 m.</summary>
        HealRadius,
        /// <summary>Health per second regained when out of combat for a moment.</summary>
        SelfRegen,
        /// <summary>How much his bullets and blasts take out of ground and walls, +fraction.</summary>
        DigPower,
        /// <summary>How fast the bomb charges, +fraction.</summary>
        BombCharge,
        /// <summary>1 = carries the bomb in every game mode, also where the mode has none.</summary>
        CarriesBomb,
        /// <summary>How far he sees through the fog of war, +fraction.</summary>
        FogView,
        /// <summary>Health per second repaired on the vehicle he drives.</summary>
        VehicleRepair,
        /// <summary>How long shooting gives him away in tall grass, +fraction (-0.5 = half as long).</summary>
        GrassReveal,
        /// <summary>Extra fighters his bullets pass through (whole number).</summary>
        Pierce,
        /// <summary>How hard hits push him around, +fraction (-0.5 = half).</summary>
        Knockback,
        /// <summary>1 = big guns do not slow him down.</summary>
        SteadyHeavy
    }

    [Serializable]
    public class StatMod
    {
        public ClassStat stat;
        public float value;

        public StatMod() { }
        public StatMod(ClassStat stat, float value)
        {
            this.stat = stat;
            this.value = value;
        }
    }

    /// <summary>One of the two things you can take at a step of the upgrade tree.</summary>
    [Serializable]
    public class UpgradeOption
    {
        public string name = "Upgrade";
        [Tooltip("Shown on the button: what it does, in a few words.")]
        public string effect = "";
        public StatMod[] mods = new StatMod[0];
    }

    /// <summary>One step of the upgrade tree: a decision between two options (or neither yet).</summary>
    [Serializable]
    public class UpgradeTier
    {
        public UpgradeOption a = new UpgradeOption();
        public UpgradeOption b = new UpgradeOption();

        public UpgradeOption Option(int index) { return index == 0 ? a : (index == 1 ? b : null); }
    }

    /// <summary>The numbers a soldier actually plays with: class base + the upgrades taken.</summary>
    public struct ClassStats
    {
        public const float BaseHealRadius = 4.5f;

        public float health, speed, damage, explosive, reload, healAura, healRadius, selfRegen, dig, bombCharge, fogView, vehicleRepair, grassReveal, knockback;
        public int ammoBars, pierce;
        public bool carriesBomb, steadyHeavy;

        public static ClassStats Default
        {
            get
            {
                ClassStats s = new ClassStats();
                s.health = s.speed = s.damage = s.explosive = s.reload = s.healRadius = s.dig = s.bombCharge = s.fogView = s.grassReveal = s.knockback = 1f;
                return s;
            }
        }

        public void Add(StatMod m)
        {
            if (m == null) return;
            switch (m.stat)
            {
                case ClassStat.Health: health += m.value; break;
                case ClassStat.MoveSpeed: speed += m.value; break;
                case ClassStat.Damage: damage += m.value; break;
                case ClassStat.ExplosiveDamage: explosive += m.value; break;
                case ClassStat.ReloadSpeed: reload += m.value; break;
                case ClassStat.AmmoBars: ammoBars += Mathf.RoundToInt(m.value); break;
                case ClassStat.HealAura: healAura += m.value; break;
                case ClassStat.HealRadius: healRadius += m.value; break;
                case ClassStat.SelfRegen: selfRegen += m.value; break;
                case ClassStat.DigPower: dig += m.value; break;
                case ClassStat.BombCharge: bombCharge += m.value; break;
                case ClassStat.CarriesBomb: carriesBomb |= m.value > 0f; break;
                case ClassStat.FogView: fogView += m.value; break;
                case ClassStat.VehicleRepair: vehicleRepair += m.value; break;
                case ClassStat.GrassReveal: grassReveal += m.value; break;
                case ClassStat.Pierce: pierce += Mathf.RoundToInt(m.value); break;
                case ClassStat.Knockback: knockback += m.value; break;
                case ClassStat.SteadyHeavy: steadyHeavy |= m.value > 0f; break;
            }
        }

        /// <summary>Keep everything in a sane range, whatever the assets say.</summary>
        public void Clamp()
        {
            health = Mathf.Max(0.2f, health);
            speed = Mathf.Clamp(speed, 0.4f, 2f);
            damage = Mathf.Max(0.1f, damage);
            explosive = Mathf.Max(0.1f, explosive);
            reload = Mathf.Max(0.2f, reload);
            healRadius = Mathf.Max(0.2f, healRadius);
            dig = Mathf.Clamp(dig, 0.3f, 3f);
            bombCharge = Mathf.Max(0.1f, bombCharge);
            fogView = Mathf.Clamp(fogView, 0.4f, 3f);
            grassReveal = Mathf.Clamp(grassReveal, 0.05f, 3f);
            knockback = Mathf.Clamp(knockback, 0f, 3f);
            ammoBars = Mathf.Clamp(ammoBars, 0, 2);
            pierce = Mathf.Clamp(pierce, 0, 6);
        }
    }

    /// <summary>
    /// A kind of soldier (assault, medic, engineer, sniper, heavy): its own gun, look, traits, and an upgrade tree
    /// where every step is a choice between two things. Assets live in Assets/_Project/ScriptableObjects/Classes.
    /// </summary>
    [CreateAssetMenu(menuName = "LittleSoilders/Soldier Class", fileName = "Class")]
    public class SoldierClass : ScriptableObject
    {
        [Tooltip("Short key used for saving the upgrade choices. Do not change once players have progress.")]
        public string id = "assault";
        public string displayName = "Assault";
        public Color color = Color.white;
        [TextArea(2, 4)]
        [Tooltip("What makes this class different, in one or two short sentences.")]
        public string trait = "";
        [Tooltip("The gun this class starts with and falls back to. It never runs out of ammo.")]
        public WeaponDefinition weapon;
        [Tooltip("Which outfit of the soldier model to show (SoldierVisual.looks).")]
        public int look;
        [Tooltip("What the class changes compared to a plain soldier.")]
        public StatMod[] stats = new StatMod[0];
        [Tooltip("The upgrade tree: each step is a decision between A and B.")]
        public UpgradeTier[] tree = new UpgradeTier[0];

        /// <summary><paramref name="picks"/>: per step of the tree 0 = A, 1 = B, anything else = nothing taken. May be null.</summary>
        public ClassStats Build(int[] picks)
        {
            ClassStats s = ClassStats.Default;
            for (int i = 0; stats != null && i < stats.Length; i++) s.Add(stats[i]);
            for (int t = 0; tree != null && picks != null && t < tree.Length && t < picks.Length; t++)
            {
                UpgradeOption o = tree[t] != null ? tree[t].Option(picks[t]) : null;
                if (o == null || o.mods == null) continue;
                for (int i = 0; i < o.mods.Length; i++) s.Add(o.mods[i]);
            }
            s.Clamp();
            return s;
        }
    }
}
