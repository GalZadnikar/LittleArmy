using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The tank and the helicopter are not simply there: they are a side mission. Every now and then one of them drops on a random
    /// spot in the middle of the map, locked. Whoever stands in its circle claims it; the other team is alerted at once and can come
    /// and fight for it, or let them have it and use the time to take the flag. With both teams in the circle nothing moves.
    /// The team that fills the circle can climb in. When the vehicle is wrecked (or nobody wants it) the next one comes after a pause.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class VehicleMission : MonoBehaviour
    {
        public static VehicleMission I { get; private set; }

        public enum Phase
        {
            /// <summary>Nothing on the map; the next drop is on its way.</summary>
            Waiting,
            /// <summary>The spot is marked, the vehicle is about to fall out of the sky.</summary>
            Incoming,
            /// <summary>It stands there locked and can be claimed.</summary>
            Open,
            /// <summary>Claimed: that team can use it.</summary>
            Claimed
        }

        [Tooltip("What can drop. One of these, never the same twice in a row when there is a choice.")]
        public Vehicle[] prefabs = new Vehicle[0];
        [Tooltip("Where it can drop. A tank needs flat ground, a helicopter does not care.")]
        public Transform[] spots = new Transform[0];
        [Tooltip("The circle on the ground.")]
        public ZoneRing ring;
        [Tooltip("Marks the spot while the vehicle is still falling.")]
        public Transform shadow;

        [Header("When")]
        [Tooltip("Seconds from the start of the match to the first drop: at least this long...")]
        public float firstDelay = 40f;
        [Tooltip("...plus up to this many.")]
        public float delayJitter = 15f;
        [Tooltip("Seconds from the end of one vehicle to the next drop.")]
        public float nextDelay = 45f;
        [Tooltip("Seconds between the announcement and the landing.")]
        public float warning = 4f;

        [Header("Claiming")]
        public float radius = 5f;
        [Tooltip("Seconds one fighter needs. Two are half as fast again, three twice as fast.")]
        public float claimTime = 11f;
        [Tooltip("Seconds the vehicle belongs to the team that claimed it; after that anybody can take it when it stands empty.")]
        public float ownTime = 25f;
        [Tooltip("A claimed vehicle nobody climbs into is taken away after this many seconds.")]
        public float unusedTime = 45f;
        [Tooltip("Height it falls from.")]
        public float dropHeight = 15f;

        public Phase Now { get; private set; }
        public Vehicle Current { get; private set; }
        public Vector3 Spot { get; private set; }
        /// <summary>0..1, for the team in <see cref="ClaimTeam"/>.</summary>
        public float Progress { get; private set; }
        /// <summary>Whose progress it is (Teams.Neutral = nobody has any).</summary>
        public int ClaimTeam { get; private set; }
        /// <summary>Both teams stand in the circle: nothing moves.</summary>
        public bool Contested { get; private set; }
        /// <summary>Somebody is standing in the circle and it is filling up for his team.</summary>
        public bool Claiming { get; private set; }
        /// <summary>"TANK" or "HELICOPTER".</summary>
        public string Name { get { return next != null ? next.displayName : ""; } }
        public bool Flies { get { return next is HelicopterController; } }
        /// <summary>There is something to go for: marker, minimap and bots look at this.</summary>
        public bool Active { get { return Now == Phase.Open || Now == Phase.Incoming || (Now == Phase.Claimed && Current != null && !Current.IsOccupied && !Current.IsWreck); } }

        /// <summary>There is a vehicle the player's team can be sent to: on its way, up for grabs, or theirs and empty.</summary>
        public bool CanBeOrdered
        {
            get
            {
                if (Now == Phase.Incoming || Now == Phase.Open) return true;
                return Now == Phase.Claimed && Current != null && !Current.IsOccupied && !Current.IsWreck && (Current.OwnerTeam == MyTeam || Time.time >= Current.OwnedUntil);
            }
        }

        Vehicle next, last;
        int lastSpot = -1;
        float phaseAt;
        bool landed, crushed;
        static readonly Collider[] under = new Collider[64];
        int alertedFor = Teams.Neutral;
        float nextAlert, nextAssign, emptySince, nextReveal;
        readonly int[] inside = new int[2];

        // bots with an order to go there
        readonly List<Soldier> sent = new List<Soldier>();
        readonly List<Soldier> pool = new List<Soldier>();

        static readonly Color Blue = new Color(0.35f, 0.72f, 1f, 1f), Red = new Color(1f, 0.32f, 0.26f, 1f), Gold = new Color(1f, 0.82f, 0.28f, 1f);
        // the same on the ground: the floor is nearly white, only deep colors hold on it
        static readonly Color GroundBlue = new Color(0f, 0.36f, 1f, 1f), GroundRed = new Color(1f, 0.05f, 0.02f, 1f), GroundGold = new Color(1f, 0.56f, 0f, 1f);

        static Color GroundColor(int team)
        {
            return team == Teams.Neutral ? GroundGold : team == MyTeam ? GroundBlue : GroundRed;
        }

        void Awake()
        {
            I = this;
            ClaimTeam = Teams.Neutral;
            if (ring != null) ring.transform.SetParent(null, true);
            if (shadow != null)
            {
                shadow.SetParent(null, true);
                shadow.gameObject.SetActive(false);
            }
        }

        void OnDestroy()
        {
            if (I == this) I = null;
        }

        void Start()
        {
            if (ring != null) ring.Hide();
            Wait(firstDelay + Random.value * delayJitter);
        }

        void Wait(float seconds)
        {
            Now = Phase.Waiting;
            phaseAt = Time.time + seconds;
            Progress = 0f;
            ClaimTeam = Teams.Neutral;
            Contested = false;
            Claiming = false;
            Current = null;
            sent.Clear();
            if (ring != null) ring.Hide();
            if (shadow != null) shadow.gameObject.SetActive(false);
        }

        static int MyTeam { get { return GameManager.I != null && GameManager.I.player != null ? GameManager.I.player.team : Teams.Player; } }

        /// <summary>The color of a team as the person playing sees it.</summary>
        public static Color TeamColor(int team)
        {
            return team == Teams.Neutral ? Gold : team == MyTeam ? Blue : Red;
        }

        static void Say(string text, Color color)
        {
            if (Hud.I != null) Hud.I.Toast(text, color);
        }

        /// <summary>Start the next drop now (debug panel, playtests). <paramref name="which"/>: index into <see cref="prefabs"/>, -1 = random.</summary>
        public void DropNow(int which = -1)
        {
            if (Now != Phase.Waiting) return;
            Announce(which);
        }

        // ------------------------------------------------------------------ the drop

        void Announce(int which = -1)
        {
            if (prefabs.Length == 0 || spots.Length == 0) return;
            next = which >= 0 && which < prefabs.Length ? prefabs[which] : prefabs[Random.Range(0, prefabs.Length)];
            if (which < 0 && next == last && prefabs.Length > 1) next = prefabs[(System.Array.IndexOf(prefabs, next) + 1) % prefabs.Length];
            last = next;
            int pick = PickSpot(!(next is HelicopterController));
            if (pick < 0)
            {
                Wait(10f);
                return;
            }
            lastSpot = pick;
            Vector3 p = spots[pick].position;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p);
            Spot = p;
            Now = Phase.Incoming;
            phaseAt = Time.time + warning;
            landed = false;
            crushed = false;
            Say(next.displayName + " INCOMING!", Gold);
            Sfx.Play(SfxId.Alert, Listener(), 0.7f, 1.15f);
        }

        /// <summary>A free spot, not the one from last time, with nobody standing on it; a tank gets one on low, fairly flat ground.</summary>
        int PickSpot(bool needsGround)
        {
            int best = -1;
            float bestScore = float.MinValue;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            for (int i = 0; i < spots.Length; i++)
            {
                if (spots[i] == null) continue;
                Vector3 p = spots[i].position;
                if (terrain != null)
                {
                    p.y = terrain.SampleHeight(p);
                    if (needsGround && p.y - terrain.transform.position.y > 0.9f) continue;
                }
                float score = Random.value * 10f - (i == lastSpot && spots.Length > 1 ? 20f : 0f);
                GameManager gm = GameManager.I;
                for (int k = 0; gm != null && k < gm.FighterCount; k++)
                {
                    Soldier s = gm.Fighter(k);
                    if (s != null && s.IsAlive && MathUtil.Flat(s.transform.position - p).sqrMagnitude < 36f) score -= 6f;
                }
                if (score <= bestScore) continue;
                bestScore = score;
                best = i;
            }
            return best;
        }

        void Drop()
        {
            Now = Phase.Open;
            phaseAt = Time.time;
            GameManager gm = GameManager.I;
            Current = Instantiate(next, Spot + Vector3.up * dropHeight, Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f), gm != null ? gm.dynamicRoot : null);
            Current.Locked = true;
            Current.respawns = false;
            Current.health.invulnerable = true;
        }

        /// <summary>It touches down: dust, a thump, and whoever stands under it is pushed aside.</summary>
        void Land()
        {
            landed = true;
            if (shadow != null) shadow.gameObject.SetActive(false);
            Vfx.Spawn(VfxId.DustPoof, Spot + Vector3.up * 0.2f, Quaternion.identity, 3f);
            Vfx.Spawn(VfxId.ShockRing, Spot + Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.up), 2.2f);
            Sfx.Play(SfxId.ImpactHard, Spot, 1.4f, 0.5f);
            Sfx.Play(SfxId.ExplosionSmall, Spot, 0.6f, 0.6f);
            GameCamera.ShakeAt(Spot, 0.5f, 24f);
        }

        static Vector3 Listener()
        {
            return GameCamera.I != null ? GameCamera.I.Focus : Vector3.zero;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (GameMode.I != null && GameMode.I.Over) return;
            switch (Now)
            {
                case Phase.Waiting:
                    if (Time.time >= phaseAt) Announce();
                    break;
                case Phase.Incoming:
                    ShowShadow();
                    if (ring != null) ring.Show(Spot, radius * Mathf.SmoothStep(0f, 1f, 1f - (phaseAt - Time.time) / Mathf.Max(0.1f, warning)), 0f, Faded(GroundGold, 0.9f), GroundGold);
                    if (Time.time >= phaseAt) Drop();
                    break;
                case Phase.Open:
                    UpdateOpen();
                    break;
                case Phase.Claimed:
                    UpdateClaimed();
                    break;
            }
            // the order to get it is done, one way or the other
            if (TeamOrders.Current == TeamOrder.Vehicle && !CanBeOrdered) TeamOrders.Clear();
            if (Time.time >= nextAssign)
            {
                nextAssign = Time.time + 1.2f;
                Assign();
            }
        }

        static Color Faded(Color c, float a)
        {
            c.a = a;
            return c;
        }

        void ShowShadow()
        {
            if (shadow == null) return;
            if (!shadow.gameObject.activeSelf) shadow.gameObject.SetActive(true);
            float k = 1f - Mathf.Clamp01((phaseAt - Time.time) / Mathf.Max(0.1f, warning));
            shadow.position = Spot + Vector3.up * 0.13f;
            shadow.localScale = Vector3.one * Mathf.Lerp(0.8f, 4.4f, k);
        }

        void UpdateOpen()
        {
            if (Current == null)
            {
                Wait(nextDelay);
                return;
            }
            Vector3 v = Current.transform.position;
            if (!landed)
            {
                PushAside(v);
                if (!crushed && v.y - Spot.y < 3f) Crush();
                if (v.y - Spot.y < 0.5f || Time.time > phaseAt + 6f) Land();
                return;
            }
            Spot = new Vector3(v.x, Spot.y, v.z);
            CountInside();
            int one = inside[0] > 0 && inside[1] > 0 ? -2 : inside[0] > 0 ? 0 : inside[1] > 0 ? 1 : -1;
            Contested = one == -2;
            Claiming = one >= 0;
            float dt = Time.deltaTime;
            if (one >= 0)
            {
                float speed = (1f + 0.5f * (inside[one] - 1)) / Mathf.Max(0.5f, claimTime);
                if (ClaimTeam == one || ClaimTeam == Teams.Neutral || Progress <= 0f)
                {
                    ClaimTeam = one;
                    Progress = Mathf.Min(1f, Progress + speed * dt);
                }
                else Progress = Mathf.Max(0f, Progress - speed * 2f * dt); // first undo what the others did
                Alert(one);
            }
            else if (one == -1)
            {
                Progress = Mathf.Max(0f, Progress - dt / 25f);
                if (Progress <= 0f) ClaimTeam = Teams.Neutral;
                alertedFor = Teams.Neutral;
            }
            // whoever fights for it is seen by everybody
            if ((Claiming || Contested) && Time.time >= nextReveal)
            {
                nextReveal = Time.time + 0.4f;
                FogOfWar.Open(Spot, radius + 1.5f, 1.2f);
            }
            if (ring != null)
            {
                Color fill = GroundColor(ClaimTeam);
                bool blink = Contested && Mathf.Repeat(Time.time * 4f, 1f) < 0.5f;
                Color rim = blink ? Color.white : Contested ? GroundGold : Claiming ? Faded(GroundColor(one), 0.5f) : Faded(GroundGold, 0.9f);
                ring.Show(Spot, radius, Progress, rim, fill);
            }
            if (Progress >= 1f) Claimed(ClaimTeam);
        }

        void PushAside(Vector3 vehicle)
        {
            GameManager gm = GameManager.I;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.CanAct) continue;
                Vector3 off = s.transform.position - Spot;
                if (vehicle.y - s.transform.position.y > 5f || MathUtil.Flat(off).sqrMagnitude > 6.5f) continue;
                Vector3 away = MathUtil.Flat(off).sqrMagnitude > 0.01f ? MathUtil.Flat(off).normalized : Vector3.right;
                s.motor.AddKnockback(away * 9f);
            }
        }

        /// <summary>Crates, barrels and trees under it do not survive the landing.</summary>
        void Crush()
        {
            crushed = true;
            int n = Physics.OverlapSphereNonAlloc(Spot + Vector3.up * 0.8f, 2.6f, under, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Health h = null;
                DestructibleProp prop = under[i].GetComponentInParent<DestructibleProp>();
                DestructibleTree tree = prop == null ? under[i].GetComponentInParent<DestructibleTree>() : null;
                if (prop != null) h = prop.GetComponent<Health>();
                else if (tree != null) h = tree.health;
                if (h == null || !h.IsAlive) continue;
                var hit = new DamageInfo();
                hit.amount = 99999f;
                hit.team = Teams.Neutral;
                hit.explosive = true;
                hit.point = under[i].bounds.center;
                hit.direction = MathUtil.Flat(under[i].bounds.center - Spot).normalized;
                h.TakeDamage(hit);
            }
        }

        void CountInside()
        {
            inside[0] = inside[1] = 0;
            GameManager gm = GameManager.I;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.CanAct || s.team < 0 || s.team > 1) continue;
                if (MathUtil.Flat(s.transform.position - Spot).sqrMagnitude <= radius * radius) inside[s.team]++;
            }
        }

        /// <summary>A team starts to claim: the other one hears about it, again and again while it goes on.</summary>
        void Alert(int team)
        {
            bool mine = team == MyTeam;
            if (alertedFor != team)
            {
                alertedFor = team;
                nextAlert = Time.time + 3.5f;
                if (mine) Say("CLAIMING THE " + Name + ": HOLD THE CIRCLE", Blue);
                else Say("THEY ARE CLAIMING THE " + Name + "!", Red);
                Sfx.Play(SfxId.Alert, mine ? Spot : Listener(), mine ? 0.5f : 1f);
            }
            else if (!mine && Time.time >= nextAlert)
            {
                nextAlert = Time.time + 3.5f;
                Sfx.Play(SfxId.Alert, Listener(), 0.6f);
            }
        }

        void Claimed(int team)
        {
            Now = Phase.Claimed;
            phaseAt = Time.time;
            emptySince = Time.time;
            Current.Locked = false;
            Current.OwnerTeam = team;
            Current.OwnedUntil = Time.time + ownTime;
            Current.health.invulnerable = false;
            bool mine = team == MyTeam;
            Say(mine ? "THE " + Name + " IS YOURS!" : "THEY GOT THE " + Name + "!", mine ? Gold : Red);
            Sfx.Play(SfxId.Claimed, mine ? Listener() : Spot, 1f, mine ? 1f : 0.7f);
            Vfx.SpawnTinted(VfxId.FlagBurst, Spot + Vector3.up * 1.5f, Quaternion.identity, 1.8f, TeamColor(team));
            if (ring != null) ring.Hide();
            sent.Clear();
            nextAssign = 0f;
        }

        void UpdateClaimed()
        {
            if (Current == null || Current.IsWreck)
            {
                Wait(nextDelay + Random.value * delayJitter);
                return;
            }
            if (Current.IsOccupied)
            {
                emptySince = Time.time;
                return;
            }
            Spot = Current.transform.position;
            Board();
            if (Time.time - emptySince > unusedTime)
            {
                // nobody wants it
                Vfx.Spawn(VfxId.SmokeBurst, Current.transform.position + Vector3.up, Quaternion.identity, 2f);
                Destroy(Current.gameObject);
                Wait(nextDelay);
            }
        }

        // ------------------------------------------------------------------ bots

        /// <summary>
        /// Which bots go for it. The other side always sends one to claim it and up to two when somebody else does; the player's side
        /// leaves it to him: an ally comes to help in the circle he stands in, or to stop the others.
        /// </summary>
        void Assign()
        {
            GameManager gm = GameManager.I;
            bool ordered = TeamOrders.Current == TeamOrder.Vehicle;
            if (gm == null || (Now != Phase.Open && Now != Phase.Claimed && !(Now == Phase.Incoming && ordered)))
            {
                sent.Clear();
                return;
            }
            var keep = new HashSet<Soldier>(sent);
            sent.Clear();
            for (int team = 0; team < 2; team++)
            {
                int want = Wanted(team);
                if (want <= 0) continue;
                pool.Clear();
                for (int i = 0; i < gm.bots.Length; i++)
                {
                    Soldier s = gm.bots[i];
                    if (s == null || s.team != team) continue;
                    // an order from the person playing: whoever can walk goes, flags or not
                    if (ordered && team == MyTeam ? s.CanAct && !s.CarryingFlag : Available(s)) pool.Add(s);
                }
                pool.Sort((a, b) => Cost(a, keep).CompareTo(Cost(b, keep)));
                for (int i = 0; i < pool.Count && i < want; i++) sent.Add(pool[i]);
            }
        }

        float Cost(Soldier s, HashSet<Soldier> keep)
        {
            // whoever is on the way stays on it
            return MathUtil.Flat(s.transform.position - Spot).magnitude - (keep.Contains(s) ? 8f : 0f);
        }

        static bool Available(Soldier s)
        {
            if (!s.CanAct || s.CarryingFlag || s.health.Normalized < 0.35f) return false;
            CtfMatch match = CtfMatch.I;
            if (match == null) return true;
            Flag own = match.FlagOf(s.team), theirs = match.EnemyFlagOf(s.team);
            // a stolen flag comes first, and a carrier needs his cover
            if (own != null && own.Current != Flag.State.Home) return false;
            return theirs == null || theirs.Current != Flag.State.Carried;
        }

        int Wanted(int team)
        {
            bool mine = team == MyTeam;
            int other = 1 - team;
            Soldier player = GameManager.I != null ? GameManager.I.player : null;
            bool near = player != null && player.CanAct && MathUtil.Flat(player.transform.position - Spot).magnitude < radius + 4f;
            if (mine && TeamOrders.Current != TeamOrder.Free)
            {
                // his team does what he said, nothing else; with him beside an empty vehicle he gets the first go at the wheel
                if (TeamOrders.Current != TeamOrder.Vehicle || !CanBeOrdered) return 0;
                if (Now != Phase.Claimed) return 3;
                return Time.time - emptySince > (near ? 6f : 0.5f) ? 1 : 0;
            }
            if (Now == Phase.Incoming) return 0;
            if (Now == Phase.Open)
            {
                if (!landed) return 0;
                bool threat = inside[other] > 0 || (ClaimTeam == other && Progress > 0.05f);
                if (mine)
                {
                    bool playerThere = player != null && player.CanAct && MathUtil.Flat(player.transform.position - Spot).magnitude < radius + 6f;
                    return threat || playerThere ? 1 : 0;
                }
                if (threat) return 2;
                // give the player a head start before they come for it on their own
                return Time.time - phaseAt > 7f ? 1 : 0;
            }
            // claimed and empty: its team sends a driver, the player's team only when he does not want it
            if (Current == null || Current.IsOccupied || Current.IsWreck) return 0;
            if (Current.OwnerTeam != team && Time.time < Current.OwnedUntil) return 0;
            return Time.time - emptySince > (mine ? 12f : 1f) ? 1 : 0;
        }

        /// <summary>Is this bot to go there? A bot with an order goes to the circle, or to the vehicle to climb in.</summary>
        public bool Order(Soldier s, out Vector3 goal, out float stopDistance)
        {
            goal = Spot;
            stopDistance = 0.5f;
            if (!sent.Contains(s)) return false;
            if (Now == Phase.Open || Now == Phase.Incoming)
            {
                // each to his own side of the vehicle, well inside the circle
                float a = sent.IndexOf(s) * 2.4f + (s.team == Teams.Player ? Mathf.PI : 0f);
                goal = Spot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius * 0.6f);
                stopDistance = 0.8f;
                return true;
            }
            return Now == Phase.Claimed;
        }

        /// <summary>A bot that was sent to drive and got there climbs in.</summary>
        void Board()
        {
            for (int i = 0; i < sent.Count; i++)
            {
                Soldier s = sent[i];
                if (s == null || !s.CanAct || !Current.CanInteract(s)) continue;
                if (MathUtil.Flat(s.transform.position - Current.transform.position).magnitude > Current.enterRange) continue;
                Current.Enter(s);
                sent.Clear();
                return;
            }
        }
    }
}
