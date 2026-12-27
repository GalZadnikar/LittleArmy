using System;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum BrickKind { Concrete, Wood, Sandbag, Metal }

    /// <summary>
    /// One block of a destructible structure. Attached bricks are plain static colliders;
    /// when shot out or blasted they become rigid bodies (debris) and the structure re-checks what is still supported.
    /// </summary>
    public class Brick : MonoBehaviour, IDamageable
    {
        public float maxHp = 140f;
        public float mass = 10f;
        public BrickKind kind = BrickKind.Concrete;
        [Tooltip("Swapped in below 55% hp.")]
        public Material damagedMaterial;

        [NonSerialized] public BrickStructure structure;
        [NonSerialized] public List<Brick> neighbors = new List<Brick>(6);
        [NonSerialized] public bool grounded;
        [NonSerialized] public int visitStamp;

        public bool Attached { get; private set; }
        public bool IsAlive { get { return Attached; } }
        public int Team { get { return Teams.Neutral; } }
        public Bounds WorldBounds { get { return col != null ? col.bounds : new Bounds(transform.position, Vector3.one * 0.5f); } }

        float hp;
        Renderer rend;
        Collider col;
        Rigidbody rb;
        Vector3 baseScale;
        float punch, punchVel;

        static int gibFrame;
        static int gibCount;

        void Awake()
        {
            Attached = true;
            hp = maxHp;
            rend = GetComponentInChildren<Renderer>();
            col = GetComponent<Collider>();
            baseScale = transform.localScale;
        }

        void Update()
        {
            if (punch == 0f && punchVel == 0f) return;
            punch = MathUtil.Spring(punch, 0f, ref punchVel, 420f, 22f, Time.deltaTime);
            if (Mathf.Abs(punch) < 0.001f && Mathf.Abs(punchVel) < 0.01f)
            {
                punch = 0f;
                punchVel = 0f;
            }
            if (Attached) transform.localScale = baseScale * (1f + punch);
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!Attached)
            {
                if (rb != null) rb.AddForceAtPosition(info.direction * (2f + info.impulse) * rb.mass * 0.3f, info.point, ForceMode.Impulse);
                return;
            }
            if (info.explosive) return; // blasts are handled in OnExplosion so the whole wall reacts in one go

            float mul = info.weapon != null ? info.weapon.structureDamageMul : 1f;
            hp -= info.amount * mul;
            punchVel = -1.6f;
            if (hp <= 0f)
            {
                Vector3 v = info.direction * (3.5f + info.impulse) + Vector3.up * 2f;
                Detach(v, true);
                Vfx.Spawn(VfxId.BrickDust, info.point, Quaternion.identity, 0.8f);
                Sfx.Play(SfxId.BrickBreak, transform.position);
            }
            else if (hp < maxHp * 0.55f && damagedMaterial != null && rend != null)
            {
                rend.sharedMaterial = damagedMaterial;
            }
        }

        /// <summary>t01 = 0 at the blast center, 1 at its edge.</summary>
        public void OnExplosion(Vector3 center, ExplosionSpec spec, float t01)
        {
            if (!Attached) return;
            // only the bricks right at the blast are gone; the rest of the wall flies apart and lies around for a while
            // (26 Dec, the user: "fun when you hit it with explosive that they scatter around for time"; it was 42% and 5-8 s)
            if (t01 < 0.22f)
            {
                Shatter();
                return;
            }
            // A small kick only: the blast pushes every loose body right after this (Explosion.Detonate, second pass).
            // Measured 26 Dec with 1.15-0.55 here on top of that push: the bricks of a 4 m wall landed 8 to 19 m away, out of sight.
            Vector3 dir = transform.position - center;
            dir.y = Mathf.Abs(dir.y) + 0.8f;
            Detach(dir.normalized * spec.force * Mathf.Lerp(0.3f, 0.12f, t01), false);
        }

        /// <summary>Turn into a loose rigid body.</summary>
        public void Detach(Vector3 velocity, bool crumble)
        {
            if (!Attached) return;
            Attached = false;
            transform.localScale = baseScale;
            gameObject.layer = GameLayers.Debris;
            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.15f;
            rb.angularDamping = 0.6f;
            rb.linearVelocity = velocity;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 7f;
            if (damagedMaterial != null && rend != null) rend.sharedMaterial = damagedMaterial;
            if (structure != null) structure.NotifyRemoved(this);
            DebrisManager.Register(gameObject, crumble ? 1.8f : UnityEngine.Random.Range(14f, 20f));
        }

        /// <summary>Blown to bits: no body left, just dust and chunks.</summary>
        public void Shatter()
        {
            if (!Attached) return;
            Attached = false;
            if (structure != null) structure.NotifyRemoved(this);

            if (gibFrame != Time.frameCount)
            {
                gibFrame = Time.frameCount;
                gibCount = 0;
            }
            if (gibCount < 4)
            {
                gibCount++;
                VfxId gibs = kind == BrickKind.Wood ? VfxId.GibsWood : kind == BrickKind.Metal ? VfxId.GibsMetal : VfxId.GibsStone;
                Vfx.Spawn(gibs, transform.position, Quaternion.identity, 1f);
            }
            Destroy(gameObject);
        }
    }
}
