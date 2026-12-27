using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Crates and barrels: a Health with a break effect, optional loot and an optional explosion (with a lit fuse when badly damaged).</summary>
    [RequireComponent(typeof(Health))]
    public class DestructibleProp : MonoBehaviour
    {
        public VfxId breakVfx = VfxId.GibsWood;
        public SfxId breakSfx = SfxId.CrateBreak;
        public float breakVfxScale = 1f;
        public HitFlash flash;

        [Header("Explosive")]
        public bool explodes;
        public ExplosionSpec explosion = new ExplosionSpec();
        [Tooltip("Below this health fraction the fuse lights and it blows up on its own.")]
        [Range(0f, 1f)] public float fuseHealth = 0.6f;
        public float fuseTime = 1.3f;

        [Header("Loot")]
        public bool dropsLoot;
        [Tooltip("May leave an ammo box (chance set on the GameManager).")]
        public bool dropsAmmo;
        [Tooltip("Empty = random from the GameManager loot table.")]
        public WeaponDefinition fixedLoot;

        /// <summary>Every loot crate that stands somewhere right now (bots break the ones they pass).</summary>
        public static readonly System.Collections.Generic.List<DestructibleProp> LootCrates = new System.Collections.Generic.List<DestructibleProp>();

        /// <summary>Every crate and barrel there is.</summary>
        public static readonly System.Collections.Generic.List<DestructibleProp> All = new System.Collections.Generic.List<DestructibleProp>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            LootCrates.Clear();
        }

        /// <summary>What a bullet hits.</summary>
        public Collider Box { get; private set; }

        /// <summary>
        /// The crate or barrel this step of a level shot passes over by less than an arm's length: on its side a barrel is lower than the
        /// muzzle of a gun, and without this nobody could hit it any more by aiming at it by hand.
        /// </summary>
        public static DestructibleProp Below(Vector3 from, Vector3 dir, float step, float radius, out Vector3 at)
        {
            const float Over = 0.95f;
            at = from;
            DestructibleProp best = null;
            float bestT = float.MaxValue;
            for (int i = 0; i < All.Count; i++)
            {
                DestructibleProp p = All[i];
                if (p == null || p.Box == null || p.opening || p.done) continue;
                Bounds b = p.Box.bounds;
                float y = from.y;
                if (y < b.max.y || y > b.max.y + Over) continue;
                // where the way crosses the box as seen from above (a little smaller than it: its corners are mostly air)
                float grow = radius - 0.06f, t0 = 0f, t1 = step;
                if (!Clip(from.x, dir.x, b.min.x - grow, b.max.x + grow, ref t0, ref t1)) continue;
                if (!Clip(from.z, dir.z, b.min.z - grow, b.max.z + grow, ref t0, ref t1)) continue;
                if (t0 >= bestT) continue;
                bestT = t0;
                best = p;
                at = new Vector3(from.x + dir.x * t0, b.max.y, from.z + dir.z * t0);
            }
            return best;
        }

        static bool Clip(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 0.0001f) return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b)
            {
                float c = a;
                a = b;
                b = c;
            }
            t0 = Mathf.Max(t0, a);
            t1 = Mathf.Min(t1, b);
            return t0 <= t1;
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (dropsLoot && !LootCrates.Contains(this)) LootCrates.Add(this);
        }

        void OnDisable()
        {
            LootCrates.Remove(this);
            All.Remove(this);
        }

        Health health;
        Rigidbody body;
        bool fuseLit;
        bool done;
        Vector3 baseScale;
        float punch, punchVel;
        bool opening;
        Renderer ground;
        float nextCheck;
        static readonly System.Collections.Generic.List<GameManager.Loot> rolled = new System.Collections.Generic.List<GameManager.Loot>();

        void Awake()
        {
            health = GetComponent<Health>();
            body = GetComponent<Rigidbody>();
            baseScale = transform.localScale;
            Box = GetComponent<Collider>();
            // auto-aim goes for the middle of the box, however it lies
            Targetable t = GetComponent<Targetable>();
            if (t != null) t.body = Box;
            Transform ring = transform.Find("Ring");
            if (ring != null) ground = ring.GetComponent<Renderer>();
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash();
            punchVel = dropsLoot ? -3.6f : -2.2f;
            if (dropsLoot && health.IsAlive)
            {
                // every hit knocks splinters off, and the closer it is to bursting the more light comes out of the cracks
                float open = 1f - health.Normalized;
                Vfx.Spawn(VfxId.GibsWood, info.point, Quaternion.identity, 0.35f + open * 0.35f);
                Vfx.Spawn(VfxId.Sparkle, transform.position + Vector3.up * 0.6f, Quaternion.identity, 0.35f + open * 0.5f);
                Sfx.Play(SfxId.BrickBreak, transform.position, 0.7f, 0.9f + open * 0.5f);
                GameFeel.Flash(transform.position + Vector3.up * 0.5f, new Color(1f, 0.8f, 0.35f), 1.5f + open * 3f, 3.5f, 0.12f);
            }
            if (body != null && !info.explosive) body.AddForceAtPosition(info.direction * (1.5f + info.impulse) * body.mass * 0.5f, info.point, ForceMode.Impulse);
            if (explodes && !fuseLit && health.IsAlive && health.Normalized <= fuseHealth)
            {
                fuseLit = true;
                StartCoroutine(Fuse());
            }
        }

        IEnumerator Fuse()
        {
            float end = Time.time + fuseTime;
            float rate = 0.22f;
            while (Time.time < end && !done)
            {
                if (flash != null) flash.Flash(new Color(1f, 0.25f, 0.1f), 1.6f, rate * 0.5f);
                punchVel = 1.6f;
                yield return new WaitForSeconds(rate);
                rate = Mathf.Max(0.07f, rate * 0.8f);
            }
            if (!done) Break(null);
        }

        void OnDied(DamageInfo info)
        {
            if (done || opening) return;
            if (dropsLoot && GameManager.I != null) StartCoroutine(Open(info));
            else if (explodes) StartCoroutine(DelayedBreak(info.source, Random.Range(0.06f, 0.16f)));
            else Break(info.source);
        }

        IEnumerator DelayedBreak(GameObject source, float delay)
        {
            yield return new WaitForSeconds(delay);
            Break(source);
        }

        /// <summary>
        /// A loot crate does not just fall apart: for a blink it swells and shakes and the light comes out, then it bursts, and what was in
        /// it flies up high, turns in the air and lands with a thump. The rarer it is, the louder.
        /// </summary>
        IEnumerator Open(DamageInfo info)
        {
            opening = true;
            GameManager gm = GameManager.I;
            gm.RollLoot(fixedLoot, rolled);
            var loot = rolled.ToArray();
            int tier = 0;
            Color color = new Color(1f, 0.85f, 0.5f);
            for (int i = 0; i < loot.Length; i++)
            {
                if (loot[i].Tier <= tier) continue;
                tier = loot[i].Tier;
                color = loot[i].Color;
            }
            Targetable t = GetComponent<Targetable>();
            if (t != null) t.enabled = false;
            Soldier who = GameManager.Killer(info);
            bool mine = who != null && who.isPlayer;
            bool seen = !FogOfWar.HiddenFromPlayer(transform.position);

            // ---- it is about to go
            float swell = loot.Length == 0 ? 0.08f : 0.16f + tier * 0.05f, start = Time.time;
            Vector3 foot = transform.position;
            Quaternion turn = transform.rotation;
            if (body != null) body.isKinematic = true;
            int tick = 0;
            while (Time.time - start < swell)
            {
                float k = (Time.time - start) / swell;
                transform.localScale = baseScale * (1f + 0.22f * k);
                transform.position = foot + Vector3.up * (0.25f * k) + Random.insideUnitSphere * (0.05f + 0.05f * k);
                transform.rotation = turn * Quaternion.Euler(Random.Range(-5f, 5f) * k, Random.Range(-5f, 5f) * k, Random.Range(-5f, 5f) * k);
                if (k * 3f >= tick)
                {
                    tick++;
                    if (flash != null) flash.Flash(color, 0.9f + k, 0.05f);
                    if (seen) Sfx.Play(SfxId.FuseTick, foot, 0.7f, 1f + k * 0.8f);
                }
                yield return null;
            }

            // ---- and it goes
            done = true;
            Vector3 p = foot + Vector3.up * 0.5f;
            if (seen)
            {
                Vfx.Spawn(VfxId.GibsWood, p, Quaternion.identity, breakVfxScale * 1.2f);
                Vfx.Spawn(VfxId.DustPoof, foot + Vector3.up * 0.15f, Quaternion.identity, 1.4f);
                Planks.Burst(p, gm.plankMaterial, 8, 4.4f, 5.2f);
                Sfx.Play(breakSfx, p, 1.2f, 0.85f);
                Sfx.Play(SfxId.TreeFall, p, 0.6f, 1.5f);
                if (loot.Length > 0)
                {
                    Vfx.SpawnTinted(VfxId.FlagBurst, p + Vector3.up * 0.2f, Quaternion.identity, 0.75f + tier * 0.16f, color);
                    if (tier >= 3) Vfx.Spawn(VfxId.Capture, foot + Vector3.up * 0.1f, Quaternion.identity, 0.6f + (tier - 3) * 0.25f);
                    GameFeel.Flash(p, Color.Lerp(color, Color.white, 0.4f), 7f + tier * 2f, 9f, 0.35f);
                    Sfx.Play(tier >= 4 ? SfxId.LootEpic : tier >= 3 ? SfxId.LootRare : SfxId.LootCommon, p);
                }
                if (mine)
                {
                    GameFeel.HitStop(0.045f + tier * 0.012f);
                    GameCamera.Shake(0.2f + tier * 0.05f);
                    GameCamera.FovPunch(-0.8f - tier * 0.4f);
                }
            }
            if (loot.Length == 0) DamageNumbers.ShowText(foot + Vector3.up * 1.4f, "EMPTY", DamageNumbers.Style.Normal, 0.9f);
            float yaw = Random.Range(0f, 360f);
            if (mine && who != null)
            {
                // toward whoever opened it, a little to the side
                Vector3 to = who.transform.position - foot;
                yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + Random.Range(-25f, 25f);
            }
            for (int i = 0; i < loot.Length; i++)
            {
                float a = loot.Length == 1 ? yaw : yaw + (i == 0 ? -55f : 55f);
                Vector3 land = foot + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 1.15f;
                if (loot[i].isGear) gm.SpawnGear(loot[i].kind, loot[i].level, -1f, land, p);
                else
                {
                    WeaponPickup w = gm.SpawnPickup(loot[i].gun, land, p);
                    if (w != null) w.Fling(2.6f + 0.35f * loot[i].Tier, 0.62f + 0.05f * loot[i].Tier);
                }
            }
            Destroy(gameObject);
        }

        void Break(GameObject source)
        {
            if (done) return;
            done = true;
            Vector3 p = transform.position + Vector3.up * 0.4f;
            Vfx.Spawn(breakVfx, p, Quaternion.identity, breakVfxScale);
            Sfx.Play(breakSfx, p);
            if (explodes) Explosion.Detonate(p, explosion, source != null ? source : gameObject, Teams.Neutral, null);
            if (dropsLoot && GameManager.I != null) GameManager.I.DropLoot(fixedLoot, transform.position);
            else if (dropsAmmo && GameManager.I != null) GameManager.I.DropCrateAmmo(transform.position);
            Destroy(gameObject);
        }

        void Update()
        {
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + 0.4f;
                Settle();
            }
            if (opening) return;
            if (punch == 0f && punchVel == 0f) return;
            punch = MathUtil.Spring(punch, 0f, ref punchVel, 380f, 20f, Time.deltaTime);
            if (Mathf.Abs(punch) < 0.001f && Mathf.Abs(punchVel) < 0.01f)
            {
                punch = 0f;
                punchVel = 0f;
            }
            transform.localScale = baseScale * (1f + punch * 0.12f);
        }

        /// <summary>
        /// Keeps it where it can be shot: a blast can knock it through ground that is being dug away at that moment. And the circle on the
        /// ground makes no sense once the crate lies on its side.
        /// </summary>
        void Settle()
        {
            if (ground != null) ground.enabled = transform.up.y > 0.9f;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null || Box == null || body == null || body.isKinematic) return;
            Vector3 c = Box.bounds.center;
            float floor = terrain.SampleHeight(c);
            if (c.y >= floor - 0.15f) return;
            transform.position += Vector3.up * (floor - Box.bounds.min.y + 0.15f);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}
