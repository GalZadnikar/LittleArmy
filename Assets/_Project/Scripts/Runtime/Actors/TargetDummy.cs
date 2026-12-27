using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Practice target: wobbles when hit, shows damage per second, falls over at zero health and pops back up.</summary>
    [RequireComponent(typeof(Health))]
    public class TargetDummy : MonoBehaviour
    {
        public HitFlash flash;
        [Tooltip("Rotated for the wobble.")]
        public Transform pivot;
        public Targetable targetable;
        public TMPro.TextMeshPro dpsLabel;
        public float respawnTime = 2.2f;
        public float wobbleStrength = 22f;
        [Tooltip("Seconds without a hit before the DPS meter resets.")]
        public float meterWindow = 2.5f;

        public Health Health { get; private set; }

        Vector3 wobble, wobbleVel;
        float fall, fallTarget;
        float punch, punchVel;
        float firstHit, lastHit, total;
        bool counting;
        Collider[] colliders;

        void Awake()
        {
            Health = GetComponent<Health>();
            if (targetable == null) targetable = GetComponent<Targetable>();
            colliders = GetComponentsInChildren<Collider>();
            Health.Damaged += OnDamaged;
            Health.Died += OnDied;
        }

        void Start()
        {
            if (WorldBars.I != null) WorldBars.I.Register(this);
            if (dpsLabel != null) dpsLabel.text = "";
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash(1f);
            Vector3 d = MathUtil.Flat(info.direction);
            if (d.sqrMagnitude < 0.001f) d = -transform.forward;
            d.Normalize();
            // tip away from the shot: rotate around the axis perpendicular to it
            Vector3 axis = Vector3.Cross(Vector3.up, d);
            float k = Mathf.Clamp(info.amount / 200f, 0.4f, 2.5f);
            wobbleVel += axis * (wobbleStrength * k * 12f);
            punchVel -= 2.5f;

            DamageNumbers.Hit(transform, 2.1f, info.amount, info.explosive ? DamageNumbers.Style.Explosive : DamageNumbers.Style.Normal);
            Sfx.Play(SfxId.HitBody, transform.position, 0.7f, 1.15f);

            if (!counting || Time.time - lastHit > meterWindow)
            {
                counting = true;
                firstHit = Time.time;
                total = 0f;
            }
            total += info.amount;
            lastHit = Time.time;
        }

        void OnDied(DamageInfo info)
        {
            fallTarget = 1f;
            foreach (var c in colliders) c.enabled = false;
            if (targetable != null) targetable.enabled = false;
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.3f, Quaternion.identity, 1f);
            StartCoroutine(StandUp());
        }

        IEnumerator StandUp()
        {
            yield return new WaitForSeconds(respawnTime);
            Health.ResetHealth();
            fallTarget = 0f;
            punchVel = 4f;
            foreach (var c in colliders) c.enabled = true;
            if (targetable != null) targetable.enabled = true;
            Vfx.Spawn(VfxId.Respawn, transform.position + Vector3.up * 0.2f, Quaternion.identity, 0.8f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            wobble = MathUtil.Spring(wobble, Vector3.zero, ref wobbleVel, 140f, 7f, dt);
            wobble = Vector3.ClampMagnitude(wobble, 38f);
            punch = MathUtil.Spring(punch, 0f, ref punchVel, 300f, 16f, dt);
            fall = Mathf.MoveTowards(fall, fallTarget, dt * (fallTarget > fall ? 5f : 3f));

            if (pivot != null)
            {
                Quaternion wob = wobble.sqrMagnitude > 0.0001f ? Quaternion.AngleAxis(wobble.magnitude, transform.InverseTransformDirection(wobble.normalized)) : Quaternion.identity;
                float ease = fall * fall * (3f - 2f * fall);
                pivot.localRotation = Quaternion.Euler(-88f * ease, 0f, 0f) * wob;
                pivot.localScale = new Vector3(1f - punch * 0.1f, 1f + punch * 0.14f, 1f - punch * 0.1f);
            }

            // keep standing on the ground even after it is blown away
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null)
            {
                Vector3 p = transform.position;
                p.y = Mathf.MoveTowards(p.y, terrain.SampleHeight(p), 8f * dt);
                transform.position = p;
            }

            if (dpsLabel != null)
            {
                if (counting && Time.time - lastHit <= meterWindow)
                {
                    float span = Mathf.Max(0.6f, lastHit - firstHit);
                    dpsLabel.text = Mathf.RoundToInt(total / span) + " DPS";
                }
                else if (counting)
                {
                    counting = false;
                    dpsLabel.text = "";
                }
                if (GameCamera.I != null) dpsLabel.transform.rotation = GameCamera.I.transform.rotation;
            }
        }
    }
}
