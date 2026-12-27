using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// High ground for one: a tiny wooden deck on four posts with a ladder. Whoever is up there sees and shoots farther and over
    /// the walls, but has no cover at all. Walk into the ladder to climb; push in one direction for a moment to jump down.
    /// While somebody is up there nobody else can climb. Enough damage brings the tower down (with him); it is rebuilt after a while.
    /// The ladder is on the local -Z side.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class Watchtower : MonoBehaviour
    {
        public static readonly List<Watchtower> All = new List<Watchtower>();

        [Tooltip("Everything that disappears when the tower falls: model and colliders.")]
        public GameObject intact;
        [Tooltip("What is left standing until it is rebuilt.")]
        public GameObject ruin;
        [Tooltip("Shakes when the tower is hit.")]
        public Transform sway;
        public HitFlash flash;
        public Health health;
        [Tooltip("Height of the deck above the ground, in meters.")]
        public float deckHeight = 3f;
        [Tooltip("How far from the middle of the deck a fighter can move before he stands on the edge.")]
        public float deckRadius = 0.5f;
        [Tooltip("Distance of the foot of the ladder from the middle of the tower.")]
        public float footDistance = 1.5f;
        public float climbSpeed = 4.4f;
        public float useRadius = 0.85f;
        [Tooltip("Seconds he has to push toward one side to jump down.")]
        public float jumpHold = 0.07f;
        [Tooltip("Seconds until a fallen tower stands again.")]
        public float rebuildTime = 45f;
        [Tooltip("Planks that fly around when it falls.")]
        public Material plankMaterial;

        /// <summary>Whoever is up there or on the ladder.</summary>
        public Soldier Occupant { get; private set; }
        public bool Standing { get; private set; }
        /// <summary>Somebody could climb it right now.</summary>
        public bool Free { get { return Standing && Occupant == null; } }
        public Vector3 Foot { get { return transform.position - Forward * footDistance; } }
        public Vector3 Deck { get { return transform.position + Vector3.up * deckHeight; } }
        Vector3 Forward { get { return MathUtil.Flat(transform.forward).normalized; } }

        float pushTime;
        Soldier leaving;
        float leavingUntil;
        float rebuildAt;
        float grow = 1f;
        Vector3 lean, leanVel;
        float nextGround;
        float nextHint;
        static bool hintShown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            hintShown = false;
        }

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            health.Damaged += OnDamaged;
            health.Died += info => Fall(info);
            Stand();
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void Stand()
        {
            Standing = true;
            if (intact != null) intact.SetActive(true);
            if (ruin != null) ruin.SetActive(false);
        }

        // ------------------------------------------------------------------ climbing

        /// <summary>Start climbing if the fighter stands at the foot of the ladder and nobody is up there.</summary>
        public bool TryUse(Soldier s, bool force)
        {
            if (!Free || s == null || !s.CanAct || s.motor.OnRail || s.CarryingFlag) return false;
            Vector3 p = s.transform.position;
            if (Mathf.Abs(p.y - transform.position.y) > 0.9f) return false;
            float reach = force ? 1.5f : useRadius;
            if (MathUtil.Flat(p - Foot).sqrMagnitude > reach * reach) return false;
            Vector3 fwd = Forward;
            Vector3 a = transform.position - fwd * (footDistance - 0.28f) + Vector3.up * 0.05f;
            Vector3 b = Deck - fwd * 0.98f + Vector3.up * 0.15f;
            Vector3 c = Deck + Vector3.up * 0.06f;
            s.motor.BeginRail(a, b, c, climbSpeed, fwd);
            Occupant = s;
            pushTime = 0f;
            Sfx.Play(SfxId.EnterVehicle, Foot, 0.5f, 1.6f);
            if (s.isPlayer && !hintShown && Hud.I != null)
            {
                hintShown = true;
                Hud.I.Toast("WALK OFF ANY SIDE TO JUMP", new Color(1f, 1f, 1f));
            }
            return true;
        }

        /// <summary>Jump down that way (bots).</summary>
        public void Leave(Soldier s, Vector3 way)
        {
            if (s == null || s != Occupant || s.motor.OnRail) return;
            way = MathUtil.Flat(way);
            way = way.sqrMagnitude > 0.01f ? way.normalized : -Forward;
            leaving = s;
            leavingUntil = Time.time + 1f;
            s.motor.AddKnockback(way * 5.5f + Vector3.up * 3.2f);
            Occupant = null;
        }

        void Update()
        {
            if (!Standing)
            {
                TryRebuild();
                return;
            }
            // a tower that was just rebuilt comes up out of the ground
            if (grow < 1f)
            {
                grow = Mathf.Min(1f, grow + Time.deltaTime / 0.7f);
                float k = 1f - (1f - grow) * (1f - grow);
                if (intact != null) intact.transform.localScale = new Vector3(1f, Mathf.Max(0.05f, k), 1f);
            }
            lean = MathUtil.Spring(lean, Vector3.zero, ref leanVel, 170f, 9f, Time.deltaTime);
            if (sway != null) sway.localRotation = Quaternion.Euler(lean.z, 0f, -lean.x);
            KeepOnGround();
            UpdateOccupant();

            GameManager gm = GameManager.I;
            if (gm == null) return;
            Vector3 fwd = Forward;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == Occupant || !s.CanAct || s.motor.OnRail) continue;
                // (bots call TryUse themselves when they want to go up)
                if (!s.isPlayer || Vector3.Dot(s.motor.Desired, fwd) < 0.35f) continue;
                if (Occupant == null) TryUse(s, false);
                else if (Time.time >= nextHint && MathUtil.Flat(s.transform.position - Foot).sqrMagnitude < useRadius * useRadius)
                {
                    nextHint = Time.time + 1.5f;
                    DamageNumbers.ShowText(s.transform.position + Vector3.up * 2.3f, "TAKEN", DamageNumbers.Style.Normal, 0.9f);
                }
            }
        }

        void UpdateOccupant()
        {
            Soldier s = Occupant;
            if (s == null) return;
            if (!s.IsAlive || s.InVehicle)
            {
                Occupant = null;
                return;
            }
            if (s.motor.OnRail) return;
            Vector3 p = s.transform.position, deck = Deck;
            if (p.y < deck.y - 0.7f || MathUtil.Flat(p - deck).sqrMagnitude > 1.7f)
            {
                // blown off, shot off or jumped
                Occupant = null;
                return;
            }
            if (leaving == s && Time.time < leavingUntil) return;
            Vector3 want = s.motor.Desired;
            Vector3 off = MathUtil.Flat(p - deck);
            // (27 Dec: no fence, down on any side.) A small push is a step on the deck; a real one that leads over the edge is a jump
            bool pushing = want.magnitude > 0.45f && off.magnitude > deckRadius * 0.75f && Vector3.Dot(off.normalized, want.normalized) > 0.15f;
            if (!pushing) s.motor.Leash(deck, deckRadius);
            pushTime = pushing ? pushTime + Time.deltaTime : 0f;
            if (pushTime >= jumpHold && s.isPlayer) Leave(s, want);
        }

        /// <summary>Explosions dig the ground away under it: the tower comes down with the ground, and falls when the hole gets deep.</summary>
        void KeepOnGround()
        {
            if (Time.time < nextGround || DestructibleTerrain.I == null) return;
            nextGround = Time.time + 0.25f;
            Vector3 p = transform.position;
            float ground = DestructibleTerrain.I.SampleHeight(p);
            if (p.y - ground > 0.9f)
            {
                DamageInfo info = new DamageInfo();
                info.amount = health.maxHealth * 10f;
                info.point = p;
                info.team = Teams.Neutral;
                health.TakeDamage(info);
                return;
            }
            if (Mathf.Abs(p.y - ground) > 0.02f && Occupant == null)
            {
                p.y = ground;
                transform.position = p;
            }
        }

        // ------------------------------------------------------------------ coming down

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash();
            Vector3 d = transform.InverseTransformDirection(MathUtil.Flat(info.direction));
            leanVel += d * Mathf.Clamp(info.amount * 0.35f, 12f, 70f);
            Vfx.Spawn(VfxId.GibsWood, info.point, Quaternion.identity, info.explosive ? 0.9f : 0.35f);
        }

        void Fall(DamageInfo info)
        {
            if (!Standing) return;
            Standing = false;
            rebuildAt = Time.time + rebuildTime;
            Soldier rider = Occupant;
            Occupant = null;
            Vector3 way = MathUtil.Flat(info.direction);
            way = way.sqrMagnitude > 0.01f ? way.normalized : new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f).normalized;
            if (rider != null && rider.CanAct)
            {
                rider.motor.CancelRail();
                rider.motor.AddKnockback(way * 5f + Vector3.up * 3f);
            }
            if (intact != null) intact.SetActive(false);
            if (ruin != null) ruin.SetActive(true);
            Vector3 mid = transform.position + Vector3.up * (deckHeight * 0.6f);
            Vfx.Spawn(VfxId.GibsWood, mid, Quaternion.identity, 1.8f);
            Vfx.Spawn(VfxId.GibsWood, transform.position + Vector3.up * 0.5f, Quaternion.identity, 1.4f);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.2f, Quaternion.identity, 2.4f);
            Sfx.Play(SfxId.TreeFall, mid);
            Sfx.Play(SfxId.CrateBreak, mid);
            GameCamera.ShakeAt(mid, 0.35f, 20f);
            if (plankMaterial != null)
            {
                for (int i = 0; i < 9; i++)
                {
                    bool post = i < 4;
                    Vector3 size = post ? new Vector3(0.16f, 1.3f, 0.16f) : new Vector3(0.3f, 0.08f, 1.5f);
                    Vector3 at = transform.position + new Vector3(Random.Range(-0.6f, 0.6f), post ? Random.Range(0.8f, 2f) : deckHeight - 0.1f + i * 0.06f, Random.Range(-0.6f, 0.6f));
                    Plank(at, size, way);
                }
            }
        }

        void Plank(Vector3 at, Vector3 size, Vector3 way)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Plank";
            go.layer = GameLayers.Debris;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f)));
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = plankMaterial;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            rb.angularDamping = 0.6f;
            rb.linearVelocity = way * Random.Range(1f, 4.5f) + Random.insideUnitSphere * 2.2f + Vector3.up * Random.Range(0.5f, 3f);
            rb.angularVelocity = Random.insideUnitSphere * 7f;
            DebrisManager.Register(go, Random.Range(5f, 8f));
        }

        void TryRebuild()
        {
            if (Time.time < rebuildAt) return;
            GameManager gm = GameManager.I;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s != null && s.IsAlive && MathUtil.Flat(s.transform.position - transform.position).sqrMagnitude < 4.5f) return;
            }
            if (DestructibleTerrain.I != null)
            {
                Vector3 p = transform.position;
                p.y = DestructibleTerrain.I.SampleHeight(p);
                transform.position = p;
            }
            health.ResetHealth();
            grow = 0f;
            lean = leanVel = Vector3.zero;
            Stand();
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.2f, Quaternion.identity, 2f);
            Sfx.Play(SfxId.CrateBreak, transform.position, 0.5f, 1.4f);
        }
    }
}
