using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A tree. The trunk stops bullets, a few bursts or one blast fell it: it topples away from the shot, lies there for a moment
    /// and is gone; the stump stays.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DestructibleTree : MonoBehaviour
    {
        [Tooltip("The tree itself, with its foot at the origin: this is what sways and falls.")]
        public Transform visual;
        public GameObject stump;
        public Collider trunk;
        public HitFlash flash;
        public Health health;
        [Tooltip("Height of the tree in meters (where the leaves fly when it lands).")]
        public float height = 3f;
        [Tooltip("Seconds it lies there.")]
        public float lieTime = 4f;

        Vector3 lean, leanVel;
        bool down, landed;
        Vector3 axis;
        float angle, speed, landedAt;
        Quaternion rest;
        float nextGround;

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            health.Damaged += OnDamaged;
            health.Died += OnDied;
            if (visual != null) rest = visual.localRotation;
            if (stump != null) stump.SetActive(false);
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash();
            leanVel += transform.InverseTransformDirection(MathUtil.Flat(info.direction)) * Mathf.Clamp(info.amount * 0.9f, 25f, 130f);
            Vfx.Spawn(VfxId.Leaves, transform.position + Vector3.up * (height * 0.6f), Quaternion.identity, info.explosive ? 1.2f : 0.7f);
        }

        void OnDied(DamageInfo info)
        {
            if (down) return;
            down = true;
            if (trunk != null) trunk.enabled = false;
            if (stump != null) stump.SetActive(true);
            Vector3 way = MathUtil.Flat(info.direction);
            if (way.sqrMagnitude < 0.01f) way = new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f);
            way = transform.InverseTransformDirection(way.normalized);
            axis = Vector3.Cross(Vector3.up, way).normalized;
            speed = info.explosive ? 120f : 45f;
            Sfx.Play(SfxId.TreeFall, transform.position, 0.9f);
            Vfx.Spawn(VfxId.GibsWood, transform.position + Vector3.up * 0.4f, Quaternion.identity, 0.7f);
        }

        void Update()
        {
            if (visual == null) return;
            float dt = Time.deltaTime;
            if (!down)
            {
                if (lean != Vector3.zero || leanVel != Vector3.zero)
                {
                    lean = MathUtil.Spring(lean, Vector3.zero, ref leanVel, 150f, 7f, dt);
                    if (lean.sqrMagnitude < 0.0004f && leanVel.sqrMagnitude < 0.01f) lean = leanVel = Vector3.zero;
                    visual.localRotation = Quaternion.Euler(Mathf.Clamp(lean.z, -16f, 16f), 0f, Mathf.Clamp(-lean.x, -16f, 16f)) * rest;
                }
                if (Time.time >= nextGround && DestructibleTerrain.I != null)
                {
                    // the ground around the roots was blown away: down with it, and over when the hole gets deep
                    nextGround = Time.time + 0.3f;
                    Vector3 p = transform.position;
                    float ground = DestructibleTerrain.I.SampleHeight(p);
                    if (p.y - ground > 0.7f)
                    {
                        DamageInfo fall = new DamageInfo();
                        fall.amount = health.maxHealth * 10f;
                        fall.point = p;
                        fall.team = Teams.Neutral;
                        health.TakeDamage(fall);
                    }
                    else if (p.y - ground > 0.02f)
                    {
                        p.y = ground;
                        transform.position = p;
                    }
                }
                return;
            }
            if (!landed)
            {
                // gravity pulls harder the farther it leans
                speed += Mathf.Sin((angle + 12f) * Mathf.Deg2Rad) * 330f * dt;
                angle += speed * dt;
                if (angle >= 86f)
                {
                    angle = 86f;
                    if (speed > 60f)
                    {
                        // it bounces once
                        Vector3 tip = transform.TransformDirection(Vector3.Cross(axis, Vector3.up)).normalized;
                        Vector3 p = transform.position;
                        Vfx.Spawn(VfxId.Leaves, p + tip * (height * 0.65f) + Vector3.up * 0.4f, Quaternion.identity, 1.8f);
                        Vfx.Spawn(VfxId.DustPoof, p + tip * (height * 0.6f) + Vector3.up * 0.1f, Quaternion.identity, 1.5f);
                        Sfx.Play(SfxId.ImpactDirt, p, 1f, 0.55f);
                        GameCamera.ShakeAt(p, 0.14f, 14f);
                        speed = -speed * 0.16f;
                    }
                    else
                    {
                        landed = true;
                        landedAt = Time.time;
                    }
                }
                visual.localRotation = Quaternion.AngleAxis(angle, axis) * rest;
                return;
            }
            float over = Time.time - landedAt - lieTime;
            if (over < 0f) return;
            float k = 1f - over / 0.6f;
            if (k <= 0f)
            {
                visual.gameObject.SetActive(false);
                enabled = false;
                return;
            }
            visual.localPosition = Vector3.down * (0.5f * (1f - k));
        }
    }
}
