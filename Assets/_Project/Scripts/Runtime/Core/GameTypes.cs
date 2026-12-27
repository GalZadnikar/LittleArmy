using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Layer indices (created by the builder in Tags & Layers) and the masks built from them.</summary>
    public static class GameLayers
    {
        public const int Ground = 6;
        public const int Structure = 7;
        public const int Character = 8;
        public const int Vehicle = 9;
        public const int Debris = 10;
        public const int Pickup = 11;

        public const int GroundMask = 1 << Ground;
        public const int StructureMask = 1 << Structure;
        public const int CharacterMask = 1 << Character;
        public const int VehicleMask = 1 << Vehicle;
        public const int DebrisMask = 1 << Debris;

        /// <summary>Things that block movement and line of sight.</summary>
        public const int SolidMask = GroundMask | StructureMask;
        /// <summary>Things a projectile can hit.</summary>
        public const int HitMask = GroundMask | StructureMask | CharacterMask | VehicleMask;
        /// <summary>Things an explosion can hurt or push.</summary>
        public const int BlastMask = StructureMask | CharacterMask | VehicleMask | DebrisMask;
    }

    public static class Teams
    {
        public const int Neutral = -1;
        public const int Player = 0;
        public const int Enemy = 1;

        public static bool Hostile(int a, int b)
        {
            return a == Neutral || b == Neutral || a != b;
        }
    }

    public struct DamageInfo
    {
        public float amount;
        public Vector3 point;
        public Vector3 direction;
        public GameObject source;
        public int team;
        public bool explosive;
        public float impulse;
        public WeaponDefinition weapon;
        /// <summary>How much more (or less) than normal this hit takes out of walls. 0 = not set = normal.</summary>
        public float dig;
        /// <summary>A critical hit: the amount is already multiplied, this is for the show.</summary>
        public bool crit;
        /// <summary>What a vest took of it; <see cref="amount"/> is what got through.</summary>
        public float absorbed;
        /// <summary>Nothing he wears helps against this (the storm of the battle royale).</summary>
        public bool pure;
    }

    public interface IDamageable
    {
        bool IsAlive { get; }
        int Team { get; }
        void TakeDamage(DamageInfo info);
    }

    /// <summary>Something the player can use with the action button.</summary>
    public interface IInteractable
    {
        string Prompt { get; }
        Vector3 Position { get; }
        float Range { get; }
        bool CanInteract(Soldier who);
        void Interact(Soldier who);
    }

    public static class MathUtil
    {
        public static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        const float MaxSpringStep = 1f / 40f;

        /// <summary>Damped spring, good for squash, recoil and kicks.</summary>
        public static float Spring(float current, float target, ref float velocity, float stiffness, float damping, float dt)
        {
            dt = Mathf.Min(dt, MaxSpringStep); // big frame hitches would blow the spring up
            float accel = (target - current) * stiffness - velocity * damping;
            velocity += accel * dt;
            return current + velocity * dt;
        }

        public static Vector3 Spring(Vector3 current, Vector3 target, ref Vector3 velocity, float stiffness, float damping, float dt)
        {
            dt = Mathf.Min(dt, MaxSpringStep);
            Vector3 accel = (target - current) * stiffness - velocity * damping;
            velocity += accel * dt;
            return current + velocity * dt;
        }
    }
}
