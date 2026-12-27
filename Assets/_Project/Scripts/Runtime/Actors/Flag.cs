using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A team's flag. The other team grabs it by touching it and scores by carrying it home.
    /// A dropped flag goes back when its own team touches it, or by itself after a while.
    /// It also does its own show: the cloth waves, a beam of light marks it from far away, it jumps when it is taken,
    /// hops to the ground when its carrier falls and counts down the seconds until it goes home.
    /// </summary>
    public class Flag : MonoBehaviour
    {
        public enum State { Home, Carried, Dropped }

        [Tooltip("The team this flag belongs to.")]
        public int team = Teams.Player;
        [Tooltip("Where the flag stands at home.")]
        public Transform stand;
        [Tooltip("Flag cloth, flapped by this script (used when there are no strips).")]
        public Transform cloth;
        [Tooltip("The cloth cut into strips from the pole outward: a wave runs through them.")]
        public Transform[] strips = new Transform[0];
        [Tooltip("Glow ring on the ground under a flag that is not at home.")]
        public GameObject groundRing;
        [Tooltip("Tall soft beam of light in the team color: where the flag is, seen from across the map.")]
        public Transform beam;
        [Tooltip("Number over a dropped flag: seconds until it goes home by itself.")]
        public TMPro.TextMeshPro timer;
        [Tooltip("Everything that is drawn; scaled for the jump when the flag is taken.")]
        public Transform visual;
        [Tooltip("The foot the pole stands in. It stays where the flag is at home when somebody takes the flag.")]
        public Transform foot;
        public Color color = new Color(0.27f, 0.71f, 1f);
        public float touchRadius = 1.5f;
        public float autoReturnTime = 12f;

        public State Current { get; private set; }
        public Soldier Carrier { get; private set; }
        /// <summary>Seconds until a dropped flag goes home by itself.</summary>
        public float ReturnIn { get { return Current == State.Dropped ? Mathf.Max(0f, returnAt - Time.time) : 0f; } }
        public Vector3 HomePosition { get { return stand != null ? stand.position : home; } }

        Vector3 home;
        float returnAt;
        float bob;
        Vector3 clothScale = Vector3.one;
        Vector3[] stripPos;
        float punch, punchVel;
        // the hop to the ground after its carrier fell
        bool hopping;
        Vector3 hopFrom, hopTo;
        float hopT;
        int shownSeconds = -1;
        Vector3 ringScale = Vector3.one, beamScale = Vector3.one;
        // on the carrier's back
        static readonly Vector3 CarryPos = new Vector3(-0.15f, 0.55f, -0.38f);

        void Awake()
        {
            home = transform.position;
            if (cloth != null) clothScale = cloth.localScale;
            stripPos = new Vector3[strips.Length];
            for (int i = 0; i < strips.Length; i++) stripPos[i] = strips[i] != null ? strips[i].localPosition : Vector3.zero;
            if (groundRing != null) ringScale = groundRing.transform.localScale;
            if (beam != null) beamScale = beam.localScale;
            if (timer != null) timer.gameObject.SetActive(false);
            // from now on the foot lives on its own: nobody carries it around
            if (foot != null)
            {
                foot.SetParent(null, true);
                foot.name = name + " foot";
            }
        }

        void Start()
        {
            SnapHome();
        }

        void OnDestroy()
        {
            if (foot != null) Destroy(foot.gameObject);
        }

        void SnapHome()
        {
            Vector3 p = HomePosition;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p);
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(p, Quaternion.identity);
            transform.localScale = Vector3.one;
            hopping = false;
            if (groundRing != null) groundRing.SetActive(false);
            if (timer != null) timer.gameObject.SetActive(false);
            if (beam != null) beam.gameObject.SetActive(true);
            if (foot != null) foot.SetPositionAndRotation(p, Quaternion.identity);
        }

        Renderer[] drawn, footDrawn;
        bool covered, footCovered;

        /// <summary>
        /// Under a fog one can look through: a flag nobody of the player's side has found yet is not drawn, and neither is one on
        /// the back of a thief who is out of sight (the marker on the screen still leads to him).
        /// </summary>
        void Cover()
        {
            GameManager gm = GameManager.I;
            CtfMatch match = CtfMatch.I;
            int mine = gm != null && gm.player != null ? gm.player.team : Teams.Player;
            bool secret = FogRules.SeeThrough && match != null && team != mine && !match.Knows(mine);
            bool hide = Current == State.Carried
                ? FogRules.SeeThrough && Carrier != null && Carrier.HiddenFromPlayer
                : secret && FogOfWar.HiddenFromPlayer(transform.position);
            if (drawn == null) drawn = GetComponentsInChildren<Renderer>(true);
            covered = FogOfWar.Cover(drawn, hide, covered);
            if (foot == null) return;
            if (footDrawn == null) footDrawn = foot.GetComponentsInChildren<Renderer>(true);
            footCovered = FogOfWar.Cover(footDrawn, secret && FogOfWar.HiddenFromPlayer(foot.position), footCovered);
        }

        void LateUpdate()
        {
            Cover();
        }

        void Update()
        {
            Animate();
            // the ground under the empty foot can be dug away too
            if (foot != null && Current != State.Home && DestructibleTerrain.I != null)
            {
                Vector3 f = foot.position;
                f.y = Mathf.MoveTowards(f.y, DestructibleTerrain.I.SampleHeight(f), 4f * Time.deltaTime);
                foot.position = f;
            }
            CtfMatch match = CtfMatch.I;
            if (match == null || match.Over) return;

            switch (Current)
            {
                case State.Home:
                {
                    Soldier taker = FindToucher(true);
                    if (taker != null) Take(taker);
                    break;
                }
                case State.Carried:
                {
                    if (Carrier == null || !Carrier.CanAct)
                    {
                        Drop();
                        break;
                    }
                    // it bobs with his steps and leans back when he runs
                    float run = Carrier.motor != null ? Carrier.motor.Speed01 : 0f;
                    transform.localPosition = CarryPos + new Vector3(0f, Mathf.Abs(Mathf.Sin(Time.time * 11f)) * 0.07f * run, 0f);
                    transform.localRotation = Quaternion.Euler(-14f * run, 0f, 0f);
                    Vector3 basePos = match.BasePosition(Carrier.team);
                    if (Vector3.Distance(MathUtil.Flat(Carrier.transform.position), MathUtil.Flat(basePos)) < match.captureRadius)
                    {
                        Soldier scorer = Carrier;
                        Release();
                        Current = State.Home;
                        SnapHome();
                        punchVel += 14f;
                        match.OnCaptured(this, scorer);
                    }
                    break;
                }
                case State.Dropped:
                {
                    Vector3 p = transform.position;
                    DestructibleTerrain terrain = DestructibleTerrain.I;
                    if (hopping)
                    {
                        hopT += Time.deltaTime / 0.38f;
                        float t = Mathf.Clamp01(hopT);
                        if (terrain != null) hopTo.y = terrain.SampleHeight(hopTo);
                        p = Vector3.Lerp(hopFrom, hopTo, t);
                        p.y += 1.3f * 4f * t * (1f - t);
                        if (t >= 1f)
                        {
                            hopping = false;
                            punchVel -= 8f;
                            Vfx.Spawn(VfxId.DustPoof, p + Vector3.up * 0.1f, Quaternion.identity, 0.8f);
                            Sfx.Play(SfxId.ImpactDirt, p, 1f, 0.8f);
                        }
                    }
                    else if (terrain != null) p.y = Mathf.Lerp(p.y, terrain.SampleHeight(p), 1f - Mathf.Exp(-12f * Time.deltaTime));
                    transform.position = p;
                    if (hopping) break;

                    Soldier taker = FindToucher(true);
                    if (taker != null)
                    {
                        Take(taker);
                        break;
                    }
                    Soldier friend = FindToucher(false);
                    if (friend != null || Time.time >= returnAt)
                    {
                        Current = State.Home;
                        Vfx.SpawnTinted(VfxId.FlagBurst, transform.position + Vector3.up, Quaternion.identity, 0.8f, color);
                        SnapHome();
                        Vfx.SpawnTinted(VfxId.FlagBurst, transform.position + Vector3.up, Quaternion.identity, 1f, color);
                        punchVel += 10f;
                        match.OnReturned(this, friend);
                    }
                    break;
                }
            }
        }

        /// <summary>Everything that only moves: cloth, beam, ring, the jump and the countdown.</summary>
        void Animate()
        {
            float dt = Time.deltaTime;
            bool carried = Current == State.Carried;
            bob += dt * (carried ? 13f : 5.5f);

            if (strips.Length > 0)
            {
                // a wave that runs from the pole to the free end and gets bigger on the way
                float amp = carried ? 0.16f : 0.1f;
                for (int i = 0; i < strips.Length; i++)
                {
                    if (strips[i] == null) continue;
                    float k = (i + 1f) / strips.Length;
                    float phase = bob - i * 0.85f;
                    strips[i].localPosition = stripPos[i] + new Vector3(0f, Mathf.Sin(phase * 0.6f) * 0.03f * k, Mathf.Sin(phase) * amp * k);
                    strips[i].localRotation = Quaternion.Euler(0f, -Mathf.Cos(phase) * 34f * k * (carried ? 1.3f : 1f), 0f);
                }
            }
            else if (cloth != null)
            {
                cloth.localScale = new Vector3(clothScale.x * (1f + Mathf.Sin(bob) * 0.06f), clothScale.y * (1f + Mathf.Sin(bob * 1.3f) * 0.04f), clothScale.z);
                cloth.localRotation = Quaternion.Euler(0f, Mathf.Sin(bob * 0.7f) * (carried ? 16f : 9f), 0f);
            }

            // the jump: a spring on the size of everything that is drawn
            punch = MathUtil.Spring(punch, 0f, ref punchVel, 240f, 14f, Mathf.Min(dt, 0.05f));
            if (visual != null) visual.localScale = Vector3.one * Mathf.Max(0.4f, 1f + punch * 0.12f);

            if (beam != null)
            {
                // on a carrier's back the flag is already marked by its ring; the beam is for a flag that stands or lies somewhere
                bool show = !carried;
                if (beam.gameObject.activeSelf != show) beam.gameObject.SetActive(show);
                if (show)
                {
                    float pulse = 1f + Mathf.Sin(Time.time * 3.2f) * 0.12f;
                    beam.localScale = new Vector3(beamScale.x * pulse, beamScale.y, beamScale.z);
                    if (GameCamera.I != null) beam.rotation = Quaternion.Euler(0f, GameCamera.I.yaw, 0f);
                }
            }
            if (groundRing != null && groundRing.activeSelf)
            {
                // under a carrier it stays flat on the ground and does not turn with him
                float pulse = 1f + Mathf.Sin(Time.time * 6f) * 0.08f;
                Transform ring = groundRing.transform;
                ring.rotation = Quaternion.Euler(90f, 0f, 0f);
                Vector3 parentScale = transform.lossyScale;
                ring.localScale = ringScale * pulse / Mathf.Max(0.01f, parentScale.x);
                Vector3 feet = carried && Carrier != null ? Carrier.transform.position : transform.position;
                ring.position = feet + Vector3.up * 0.12f;
            }
            if (timer != null && timer.gameObject.activeSelf)
            {
                int seconds = Mathf.CeilToInt(ReturnIn);
                if (seconds != shownSeconds)
                {
                    shownSeconds = seconds;
                    timer.text = seconds.ToString();
                }
                if (GameCamera.I != null) timer.transform.rotation = GameCamera.I.transform.rotation;
            }
        }

        /// <summary>Nearest living fighter touching the flag: an enemy of the flag (to take it) or a friend (to return it).</summary>
        Soldier FindToucher(bool enemy)
        {
            GameManager gm = GameManager.I;
            if (gm == null) return null;
            Soldier best = Check(gm.player, enemy, null);
            for (int i = 0; i < gm.bots.Length; i++) best = Check(gm.bots[i], enemy, best);
            return best;
        }

        Soldier Check(Soldier s, bool enemy, Soldier best)
        {
            if (s == null || !s.CanAct || s.CarryingFlag) return best;
            if ((s.team != team) != enemy) return best;
            float d = Vector3.Distance(MathUtil.Flat(s.transform.position), MathUtil.Flat(transform.position));
            if (d > touchRadius) return best;
            if (best != null && d >= Vector3.Distance(MathUtil.Flat(best.transform.position), MathUtil.Flat(transform.position))) return best;
            return s;
        }

        void Take(Soldier s)
        {
            Vector3 from = transform.position;
            Carrier = s;
            s.CarryingFlag = true;
            Current = State.Carried;
            hopping = false;
            transform.SetParent(s.transform, false);
            transform.localPosition = CarryPos;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one * 0.85f;
            // the ring goes with the carrier: everyone sees who has it
            if (groundRing != null) groundRing.SetActive(true);
            if (timer != null) timer.gameObject.SetActive(false);
            punchVel += 16f;
            Vfx.SpawnTinted(VfxId.FlagBurst, from + Vector3.up * 1.2f, Quaternion.identity, 1.1f, color);
            Vfx.Spawn(VfxId.PickupCollect, s.transform.position + Vector3.up, Quaternion.identity, 1f);
            Sfx.Play(SfxId.Pickup, s.transform.position, 1f, 0.85f);
            Sfx.Play(SfxId.Kill, s.transform.position, 0.6f, 1.35f);
            if (s.visual != null) s.visual.Punch(0.4f);
            CtfMatch.I.OnTaken(this, s);
        }

        void Release()
        {
            if (Carrier != null) Carrier.CarryingFlag = false;
            Carrier = null;
        }

        void Drop()
        {
            Vector3 p = Carrier != null ? Carrier.transform.position : transform.position;
            Soldier who = Carrier;
            Release();
            Current = State.Dropped;
            returnAt = Time.time + autoReturnTime;
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(p + Vector3.up * 0.6f, Quaternion.identity);
            transform.localScale = Vector3.one;
            // it hops a step away from where he fell, so it never lies under the body
            Vector2 r = Random.insideUnitCircle.normalized * 0.9f;
            hopFrom = transform.position;
            hopTo = p + new Vector3(r.x, 0f, r.y);
            hopT = 0f;
            hopping = true;
            if (groundRing != null) groundRing.SetActive(true);
            if (timer != null)
            {
                shownSeconds = -1;
                timer.gameObject.SetActive(true);
            }
            CtfMatch.I.OnDropped(this, who);
        }

        /// <summary>Back to the stand (match reset).</summary>
        public void ResetFlag()
        {
            Release();
            Current = State.Home;
            SnapHome();
        }
    }
}
