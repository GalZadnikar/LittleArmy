using System;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    [Serializable]
    public class ExplosionSpec
    {
        [Header("Damage")]
        public float radius = 3f;
        public float damage = 600f;
        [Range(0f, 1f)] public float edgeDamage = 0.35f;
        [Tooltip("Knockback speed for fighters and blast speed for loose objects.")]
        public float force = 9f;

        [Header("Ground")]
        public float carveRadius = 2.4f;
        [Tooltip("Keep depth / radius at or below ~0.45 so crater walls stay walkable.")]
        public float carveDepth = 1f;

        [Header("Feel")]
        public VfxId vfx = VfxId.ExplosionMedium;
        public float vfxScale = 1f;
        public SfxId sfx = SfxId.ExplosionBig;
        [Range(0f, 1f)] public float shake = 0.5f;
        public float hitStop = 0.03f;
        public float flash = 8f;

        /// <summary>A copy that digs and hurts more or less (the class and upgrades of whoever caused the blast).</summary>
        public ExplosionSpec Scaled(float dig, float damageMul)
        {
            ExplosionSpec s = (ExplosionSpec)MemberwiseClone();
            s.carveRadius = carveRadius * dig;
            s.carveDepth = carveDepth * dig;
            s.damage = damage * damageMul;
            return s;
        }
    }

    /// <summary>One place where a blast happens: bite the ground, hurt and push everything nearby, then light and shake.</summary>
    public static class Explosion
    {
        static readonly Collider[] buffer = new Collider[256];
        static readonly HashSet<IDamageable> hitSet = new HashSet<IDamageable>();
        static readonly HashSet<Rigidbody> bodySet = new HashSet<Rigidbody>();
        static readonly Color FlashColor = new Color(1f, 0.72f, 0.35f);

        /// <summary>Raised for every blast: position, spec, team. Carvable walls and tall grass listen to this.</summary>
        public static event Action<Vector3, ExplosionSpec, int> Detonated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Detonated = null;
        }

        public static void Detonate(Vector3 position, ExplosionSpec spec, GameObject source, int team, WeaponDefinition weapon)
        {
            if (spec == null) return;

            // an engineer digs more, a demolition expert hurts more
            Soldier causer = source != null ? source.GetComponent<Soldier>() : null;
            if (causer != null)
            {
                ClassStats cs = causer.Stats;
                if (!Mathf.Approximately(cs.dig, 1f) || !Mathf.Approximately(cs.explosive, 1f)) spec = spec.Scaled(cs.dig, cs.explosive);
            }
            else if (source != null && weapon != null)
            {
                // a tank driven by a bot: its shell does part of the damage it does in the player's hands
                Vehicle ride = source.GetComponent<Vehicle>();
                if (ride != null && ride.Driver != null && !ride.Driver.isPlayer) spec = spec.Scaled(1f, 0.6f);
            }

            DestructibleTerrain terrain = DestructibleTerrain.I;
            float removed = 0f;
            Color dirt = new Color(0.6f, 0.42f, 0.28f);
            if (terrain != null && spec.carveRadius > 0f)
            {
                dirt = terrain.ParticleColorAt(position);
                removed = terrain.Carve(position, spec.carveRadius, spec.carveDepth, 1f, true);
            }

            if (Detonated != null) Detonated(position, spec, team);

            int n = Physics.OverlapSphereNonAlloc(position, spec.radius, buffer, GameLayers.BlastMask, QueryTriggerInteraction.Ignore);
            hitSet.Clear();
            bodySet.Clear();
            for (int i = 0; i < n; i++)
            {
                Collider c = buffer[i];
                if (c == null) continue;
                Vector3 closest = c.bounds.ClosestPoint(position);
                float t = Mathf.Clamp01(Vector3.Distance(closest, position) / Mathf.Max(0.01f, spec.radius));

                IDamageable d = c.GetComponentInParent<IDamageable>();
                if (d != null && hitSet.Add(d))
                {
                    Brick brick = d as Brick;
                    if (brick != null)
                    {
                        brick.OnExplosion(position, spec, t);
                    }
                    else
                    {
                        bool friendly = team != Teams.Neutral && d.Team == team;
                        if (!friendly)
                        {
                            Vector3 dir = c.bounds.center - position;
                            dir.y = 0f;
                            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
                            DamageInfo info = new DamageInfo();
                            info.amount = spec.damage * Mathf.Lerp(1f, spec.edgeDamage, t);
                            info.point = closest;
                            info.direction = dir;
                            info.source = source;
                            info.team = team;
                            info.explosive = true;
                            info.impulse = spec.force * (1f - t * 0.6f);
                            info.weapon = weapon;
                            d.TakeDamage(info);
                        }
                    }
                }
            }

            // push loose bodies (this second pass also catches bricks that were just knocked off)
            n = Physics.OverlapSphereNonAlloc(position, spec.radius * 1.15f, buffer, GameLayers.BlastMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = buffer[i];
                if (c == null) continue;
                Rigidbody rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic && bodySet.Add(rb))
                {
                    // a dead soldier is thrown about half as hard as a loose brick, and not at all by the blast that just killed him
                    Ragdoll corpse = rb.GetComponentInParent<Ragdoll>();
                    if (corpse != null)
                    {
                        if (!corpse.BornThisFrame) rb.AddExplosionForce(spec.force * rb.mass * 0.6f, position + Vector3.down * 0.4f, spec.radius * 1.4f, 0.5f, ForceMode.Impulse);
                        continue;
                    }
                    rb.AddExplosionForce(spec.force * rb.mass * 1.1f, position + Vector3.down * 0.4f, spec.radius * 1.4f, 0.6f, ForceMode.Impulse);
                    rb.AddTorque(UnityEngine.Random.insideUnitSphere * spec.force * rb.mass * 0.4f, ForceMode.Impulse);
                }
            }

            // feedback
            Vfx.Spawn(spec.vfx, position, Quaternion.identity, spec.vfxScale);
            if (removed > 0.02f)
            {
                float k = Mathf.Clamp(spec.carveRadius / 2.4f, 0.5f, 1.6f);
                Vfx.Spawn(VfxId.GibsDirt, position + Vector3.up * 0.2f, Quaternion.identity, k);
                Vfx.SpawnTinted(VfxId.DirtBurst, position + Vector3.up * 0.1f, Quaternion.identity, k, dirt);
            }
            Sfx.Play(spec.sfx, position);
            GameCamera.ShakeAt(position, spec.shake, 30f);
            GameFeel.Flash(position, FlashColor, spec.flash, spec.radius * 3.5f, 0.25f);
            if (GameCamera.I != null)
            {
                float d = Vector3.Distance(MathUtil.Flat(position), MathUtil.Flat(GameCamera.I.Focus));
                if (d < 16f)
                {
                    GameCamera.FovPunch(spec.shake * 2.2f * (1f - d / 16f));
                    if (spec.hitStop > 0f) GameFeel.HitStop(spec.hitStop);
                }
            }
        }
    }
}
