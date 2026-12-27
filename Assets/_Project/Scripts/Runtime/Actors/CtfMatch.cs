using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Capture the flag: grab the enemy flag, carry it to your own base, first to the score limit wins.
    /// Team 0 (blue) is the player's side, team 1 (red) the enemy.
    /// </summary>
    [DefaultExecutionOrder(-75)]
    public class CtfMatch : GameMode
    {
        public static new CtfMatch I { get; private set; }

        [Tooltip("Index = team: 0 blue (player), 1 red (enemy).")]
        public Flag[] flags = new Flag[2];
        [Tooltip("Index = team. A carrier scores by reaching the base of their own team.")]
        public Transform[] bases = new Transform[2];
        public float captureRadius = 2.6f;
        public int scoreToWin = 3;

        [Header("Rules of this stage")]
        [Tooltip("Shown when the match starts.")]
        public string stageName = "";
        [Tooltip("How fast whoever carries a flag runs (1 = as everyone else).")]
        [Range(0.4f, 1f)] public float carrierSpeed = 0.8f;
        [Tooltip("The enemy flag gets its marker (screen and minimap) only once somebody of the team has seen it.")]
        public bool flagHidden = true;
        [Tooltip("How close a fighter has to come to a flag to see it, in meters. 0 = as far as the fog lets him see.")]
        public float seeRadius = 0f;
        [Tooltip("Places the blue flag can stand. More than one = a random one at the start and a new one after every capture.")]
        public Transform[] blueSpots = new Transform[0];
        public Transform[] redSpots = new Transform[0];
        [Tooltip("Index = team: where its defenders stand guard. Empty = around their own flag.")]
        public Transform[] guardPosts = new Transform[0];
        [Tooltip("Walls around the blue flag that are put back up after the flag was captured (the keep).")]
        public CarvableBlock[] blueKeep = new CarvableBlock[0];
        public CarvableBlock[] redKeep = new CarvableBlock[0];

        [Header("Coming back after a death")]
        [Tooltip("Places blue fighters come back at: on their own half, toward the middle, never beside the flag. Empty = every fighter at his own spawn point.")]
        public Transform[] blueSpawns = new Transform[0];
        public Transform[] redSpawns = new Transform[0];
        [Tooltip("Nobody comes back closer than this to a living enemy when there is another place (meters).")]
        public float spawnFromEnemies = 12f;
        [Tooltip("...nor closer than this to his own flag, so a thief who made it there does not have its defenders pop up beside him.")]
        public float spawnFromFlag = 14f;

        // index = team: does this team know where the flag it is after stands?
        readonly bool[] known = new bool[2];
        // which spot a bot that is searching goes to next
        readonly Dictionary<BotController, int> searching = new Dictionary<BotController, int>();

        public int[] Score { get; private set; }
        public int Winner { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            I = this;
            Score = new int[2];
            Winner = -1;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (I == this) I = null;
        }

        readonly Transform[] zones = new Transform[2];
        readonly Vector3[] zoneScale = new Vector3[2];

        void Start()
        {
            for (int team = 0; team < 2 && team < bases.Length; team++)
            {
                zones[team] = bases[team] != null ? bases[team].Find("Zone") : null;
                if (zones[team] != null) zoneScale[team] = zones[team].localScale;
            }
            // flags that hide: each starts at one of its spots (this runs before the flags' own Start)
            for (int team = 0; team < 2; team++) Hide(FlagOf(team), false);
            if (!string.IsNullOrEmpty(stageName)) Say(stageName, Gold);
        }

        Transform[] SpotsOf(int flagTeam)
        {
            return flagTeam == Teams.Player ? blueSpots : redSpots;
        }

        /// <summary>Put a flag on one of its spots (another one than now, when there is a choice). The team after it has to find it again.</summary>
        void Hide(Flag flag, bool reset)
        {
            if (flag == null) return;
            Transform[] spots = SpotsOf(flag.team);
            if (spots == null || spots.Length == 0) return;
            Transform pick = spots[Random.Range(0, spots.Length)];
            for (int tries = 0; tries < 6 && spots.Length > 1 && (pick == null || pick == flag.stand); tries++) pick = spots[Random.Range(0, spots.Length)];
            if (pick == null) return;
            flag.stand = pick;
            if (reset) flag.ResetFlag();
            if (spots.Length > 1)
            {
                known[flag.team == Teams.Player ? Teams.Enemy : Teams.Player] = false;
                searching.Clear();
            }
        }

        /// <summary>Does this team know where the flag it is after stands? (Always, in a stage that does not hide flags.)</summary>
        public bool Knows(int team)
        {
            return !flagHidden || (team >= 0 && team < 2 && known[team]);
        }

        /// <summary>A fighter of each team close enough to the other flag has found it, for everyone on his side.</summary>
        void Look()
        {
            GameManager gm = GameManager.I;
            if (gm == null) return;
            for (int team = 0; team < 2; team++)
            {
                if (known[team]) continue;
                Flag flag = EnemyFlagOf(team);
                if (flag == null) continue;
                if (flag.Current != Flag.State.Home)
                {
                    known[team] = true;
                    continue;
                }
                Soldier finder = Sees(gm.player, team, flag);
                for (int i = 0; finder == null && i < gm.bots.Length; i++) finder = Sees(gm.bots[i], team, flag);
                if (finder == null) continue;
                known[team] = true;
                if (IsPlayers(team))
                {
                    Say(finder.isPlayer ? "YOU FOUND THEIR FLAG!" : finder.displayName + " FOUND THEIR FLAG!", Gold);
                    Sfx.Play(SfxId.Pickup, finder.transform.position, 1f, 1.2f);
                }
            }
        }

        Soldier Sees(Soldier s, int team, Flag flag)
        {
            if (s == null || s.team != team || !s.IsAlive) return null;
            float r = seeRadius > 0f ? seeRadius : (FogRules.on ? FogRules.viewRadius * s.FogViewMul : 14f);
            return Vector3.Distance(MathUtil.Flat(s.transform.position), MathUtil.Flat(flag.transform.position)) <= r ? s : null;
        }

        /// <summary>Where a bot goes to look for a flag nobody of his side has seen yet: the spots it can stand on, one after the other.</summary>
        Vector3 SearchSpot(BotController bot, Soldier s, Flag flag)
        {
            Transform[] spots = SpotsOf(flag.team);
            if (spots == null || spots.Length < 2) return flag.HomePosition;
            int index;
            if (!searching.TryGetValue(bot, out index))
            {
                index = Random.Range(0, spots.Length);
                searching[bot] = index;
            }
            Transform spot = spots[index % spots.Length];
            if (spot == null) return flag.HomePosition;
            // been there, nothing there: on to the next one
            if (Vector3.Distance(MathUtil.Flat(s.transform.position), MathUtil.Flat(spot.position)) < 3f)
            {
                index = (index + 1) % spots.Length;
                searching[bot] = index;
                spot = spots[index] != null ? spots[index] : spot;
            }
            return spot.position;
        }

        // ------------------------------------------------------------------ coming back

        /// <summary>
        /// The best of the team's places to come back at: away from living enemies, away from the own flag, not beside a vehicle
        /// that is being fought for, not on top of a teammate, and among good ones a different one each time.
        /// </summary>
        public override Transform PickSpawn(Soldier s)
        {
            Transform[] places = s.team == Teams.Player ? blueSpawns : redSpawns;
            if (places == null || places.Length == 0) return null;
            GameManager gm = GameManager.I;
            Flag own = FlagOf(s.team);
            Transform best = null;
            float bestScore = float.MinValue;
            for (int i = 0; i < places.Length; i++)
            {
                if (places[i] == null) continue;
                Vector3 p = MathUtil.Flat(places[i].position);
                float enemy = 40f, crowd = 0f;
                for (int k = 0; gm != null && k < gm.FighterCount; k++)
                {
                    Soldier other = gm.Fighter(k);
                    if (other == null || other == s || !other.IsAlive) continue;
                    float d = Vector3.Distance(MathUtil.Flat(other.transform.position), p);
                    if (other.team != s.team) enemy = Mathf.Min(enemy, d);
                    else if (d < 3f) crowd += 1.5f;
                }
                float score = Random.value * 5f - crowd - Mathf.Max(0f, spawnFromEnemies - enemy) * 3f;
                // a flag that is being carried away needs no distance: the thief is an enemy and counts as one above
                if (own != null && own.Current != Flag.State.Carried)
                    score -= Mathf.Max(0f, spawnFromFlag - Vector3.Distance(MathUtil.Flat(own.transform.position), p)) * 3f;
                // nor beside a vehicle that is up for grabs: whoever dies in that fight is not back in it at once
                VehicleMission mission = VehicleMission.I;
                if (mission != null && mission.Now == VehicleMission.Phase.Open)
                    score -= Mathf.Max(0f, 10f - Vector3.Distance(MathUtil.Flat(mission.Spot), p)) * 2f;
                if (score <= bestScore) continue;
                bestScore = score;
                best = places[i];
            }
            return best;
        }

        /// <summary>Badly hurt: back to the base, not to wherever he last came back.</summary>
        public override bool Refuge(Soldier s, out Vector3 point)
        {
            point = BasePosition(s.team);
            return s.team >= 0 && s.team < bases.Length && bases[s.team] != null;
        }

        void Update()
        {
            if (!Over) Look();
            // the ring of a base beats while one of its team is on the way home with the flag: "bring it here"
            for (int team = 0; team < 2; team++)
            {
                if (zones[team] == null) continue;
                Flag theirs = EnemyFlagOf(team);
                bool coming = !Over && theirs != null && theirs.Current == Flag.State.Carried;
                float k = coming ? 1f + Mathf.Abs(Mathf.Sin(Time.time * 4.5f)) * 0.2f : 1f;
                zones[team].localScale = Vector3.Lerp(zones[team].localScale, zoneScale[team] * k, 1f - Mathf.Exp(-14f * Time.deltaTime));
            }
        }

        /// <summary>Attackers go for the enemy flag and bring it home; defenders guard ours and chase whoever takes it.</summary>
        public override bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 0.4f;
            urgent = false;
            BotRole job = bot.Role;
            if (Over || job == BotRole.Free || job == BotRole.Hunter) return false;
            Flag enemyFlag = EnemyFlagOf(s.team), ownFlag = FlagOf(s.team);
            if (enemyFlag == null || ownFlag == null) return false;

            if (s.CarryingFlag)
            {
                goal = BasePosition(s.team);
                urgent = true;
                return true;
            }

            if (job == BotRole.Attacker)
            {
                if (ownFlag.Current == Flag.State.Dropped && Vector3.Distance(MathUtil.Flat(s.transform.position), MathUtil.Flat(ownFlag.transform.position)) < 9f)
                {
                    goal = ownFlag.transform.position;
                    urgent = true;
                    return true;
                }
                if (enemyFlag.Current == Flag.State.Carried && enemyFlag.Carrier != null)
                {
                    // a teammate has it: stay close and cover
                    goal = enemyFlag.Carrier.transform.position;
                    stopDistance = 3.5f;
                    return true;
                }
                goal = Knows(s.team) ? enemyFlag.transform.position : SearchSpot(bot, s, enemyFlag);
                return true;
            }

            // defender
            if (ownFlag.Current == Flag.State.Dropped)
            {
                goal = ownFlag.transform.position;
                urgent = true;
                return true;
            }
            if (ownFlag.Current == Flag.State.Carried && ownFlag.Carrier != null)
            {
                Soldier thief = ownFlag.Carrier;
                goal = thief.transform.position;
                stopDistance = 4f;
                if (thief.targetable != null && thief.targetable.IsValid) forcedTarget = thief.targetable;
                return true;
            }
            Transform post = guardPosts != null && s.team >= 0 && s.team < guardPosts.Length ? guardPosts[s.team] : null;
            goal = bot.GuardPoint(post != null ? post.position : ownFlag.HomePosition);
            stopDistance = 0.9f;
            return true;
        }

        public Flag FlagOf(int team)
        {
            return team >= 0 && team < flags.Length ? flags[team] : null;
        }

        /// <summary>The flag a fighter of this team is trying to steal.</summary>
        public Flag EnemyFlagOf(int team)
        {
            return FlagOf(team == Teams.Player ? Teams.Enemy : Teams.Player);
        }

        public Vector3 BasePosition(int team)
        {
            return team >= 0 && team < bases.Length && bases[team] != null ? bases[team].position : Vector3.zero;
        }

        public void OnTaken(Flag flag, Soldier by)
        {
            if (by.isPlayer) Say("YOU HAVE THE FLAG!", Gold);
            else if (IsPlayers(flag.team)) Say("THEY HAVE OUR FLAG!", Red);
            else Say("WE HAVE THEIR FLAG!", Blue);
            if (by.isPlayer)
            {
                // taking the flag is a moment: the game holds for a blink and the view opens up
                GameCamera.Shake(0.22f);
                GameCamera.FovPunch(2.4f);
                GameFeel.HitStop(0.05f);
            }
        }

        public void OnDropped(Flag flag, Soldier by)
        {
            Say(IsPlayers(flag.team) ? "OUR FLAG IS DOWN - TOUCH IT!" : "THEIR FLAG DROPPED", IsPlayers(flag.team) ? Blue : Red);
        }

        public void OnReturned(Flag flag, Soldier by)
        {
            Say(IsPlayers(flag.team) ? "OUR FLAG IS BACK" : "THEIR FLAG IS BACK", IsPlayers(flag.team) ? Blue : Red);
            Sfx.Play(SfxId.Respawn, flag.transform.position);
        }

        public void OnCaptured(Flag flag, Soldier by)
        {
            if (Over) return;
            int team = by.team;
            Score[team]++;
            if (GameManager.I != null) GameManager.I.CountFlag(by);
            bool ours = IsPlayers(team);
            Vector3 p = BasePosition(team);
            Vfx.Spawn(VfxId.Capture, p + Vector3.up * 0.5f, Quaternion.identity, 1.4f);
            Vfx.SpawnTinted(VfxId.FlagBurst, p + Vector3.up * 1.2f, Quaternion.identity, 1.6f, ours ? Blue : Red);
            Vfx.Spawn(VfxId.Sparkle, p + Vector3.up * 1.5f, Quaternion.identity, 1.6f);
            Sfx.Play(SfxId.Kill, p);
            GameCamera.Shake(0.35f);
            GameCamera.FovPunch(ours ? 3f : 1.5f);
            GameFeel.HitStop(0.08f);
            if (Score[team] >= scoreToWin)
            {
                Over = true;
                Winner = team;
                Say(ours ? "VICTORY!" : "DEFEAT", ours ? Gold : Red);
                GameFeel.SlowMotion(0.3f, 1.6f);
                StartCoroutine(RestartAfter(restartDelay));
            }
            else
            {
                Say(ours ? (by.isPlayer ? "YOU SCORED!" : "BLUE SCORES!") : "RED SCORES!", ours ? Gold : Red);
                // the next one is not a walk to the same place: a hiding flag moves, a keep is closed again
                Hide(flag, true);
                CarvableBlock[] keep = flag.team == Teams.Player ? blueKeep : redKeep;
                for (int i = 0; keep != null && i < keep.Length; i++)
                {
                    if (keep[i] != null) keep[i].Rebuild();
                }
            }
        }
    }
}
