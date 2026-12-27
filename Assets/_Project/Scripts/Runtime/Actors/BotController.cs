using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum BotRole
    {
        /// <summary>Wander near home and fight whoever shows up (the sandbox bots).</summary>
        Free,
        /// <summary>Capture the flag: go for the enemy flag and bring it home.</summary>
        Attacker,
        /// <summary>Capture the flag: guard the own flag, chase whoever takes it.</summary>
        Defender,
        /// <summary>Roam the whole map looking for a fight (free-for-all, deathmatch).</summary>
        Hunter
    }

    /// <summary>
    /// Simple bot brain. It spots targets, closes to a comfortable range, strafes and shoots in bursts.
    /// The game mode can give it a job (attack, defend); it walks there along a NavGrid path, shoots its way through
    /// a wall when there is no way around, runs out of lava, throws its grenade and runs from the ones that land next to it.
    /// Defenders and snipers like to stand on watchtowers; whoever is sent to a vehicle mission claims it and drives.
    /// Close-range steering around walls, mounds and the tank is a short look-ahead; the ground keeps changing, so nothing is baked.
    /// </summary>
    [RequireComponent(typeof(Soldier))]
    public class BotController : MonoBehaviour
    {
        /// <summary>Debug switch: bots stand still and hold fire.</summary>
        public static bool Frozen;

        public BotRole role = BotRole.Free;

        [Header("Senses")]
        public float sightRange = 15f;
        public float loseRange = 22f;
        [Tooltip("Seconds between spotting a target and the first shot.")]
        public float reactionTime = 0.45f;

        [Header("Combat")]
        [Tooltip("Random aim error in degrees. Higher = easier bot.")]
        public float aimErrorDeg = 6f;
        [Range(0.3f, 1f)] public float preferredRange = 0.7f;
        public float attackPauseMin = 0.35f;
        public float attackPauseMax = 1.1f;
        [Range(0f, 1f)] public float leadTarget = 0.5f;

        [Header("Movement")]
        public float wanderRadius = 6f;
        public float wanderSpeed = 0.55f;
        [Tooltip("A defender patrols this far around its base.")]
        public float guardRadius = 4.5f;

        /// <summary>Its job right now: what the person playing ordered his team to do, else its own role.</summary>
        public BotRole Role
        {
            get
            {
                switch (TeamOrders.For(soldier))
                {
                    case TeamOrder.Attack: return CtfMatch.I != null || role == BotRole.Attacker ? BotRole.Attacker : BotRole.Hunter;
                    // stay with something: him, a spot, the flag
                    case TeamOrder.Defend:
                    case TeamOrder.Follow:
                    case TeamOrder.Hold: return BotRole.Defender;
                    default: return role;
                }
            }
        }

        Soldier soldier;
        Targetable target;
        float nextScan;
        float seenAt;
        Vector3 home;
        Vector3 wanderTarget;
        float nextWander;
        int strafeSign = 1;
        float nextStrafeFlip;
        float nextAttack;
        Vector3 avoidDir;
        float avoidUntil;
        Vector3 stuckPos;
        float stuckCheckAt;

        readonly List<Vector3> path = new List<Vector3>(64);
        // per waypoint: the ladder / lift / drop that leads to it, or null
        readonly List<NavLink> pathLinks = new List<NavLink>(64);
        // heading into a ladder, a lift or off an edge: go straight, do not steer around the cliff
        bool linkDrive;
        int pathIndex;
        float nextPath;
        Vector3 pathGoal;
        Vector3 investigate;
        float investigateUntil;
        Vector3 guardPoint;
        float nextGuardPoint;
        Vector3 roamPoint;
        float nextRoam;
        bool pathFailed;
        float nextBreach;
        // loot: a gun on the ground or a crate worth breaking, close by
        // badly hurt: running home to heal
        bool retreating;
        float retreatSince;
        float retreatAgain;
        float nextLootScan, lootSince;
        Object lootWas;
        WeaponPickup lootGun;
        GearPickup lootGear;
        DestructibleProp lootCrate;
        float nextSuper;
        float nextCrate;
        // since when ground is between it and its target (-1 = it is not), and whom it has given up on for a moment
        float shutSince = -1f, ignoredUntil;
        Targetable ignored;
        // a watchtower it is on, or on its way to
        Watchtower post;
        float postUntil, nextPost;
        bool holdStill;
        // the grenade it is running from (or did not notice)
        Projectile fear;
        bool fearful;
        float fearAt;
        // the vehicle it drives
        Vehicle ride;
        // when it last really saw its target, and whom it saw before: a target that flickers at the edge of the fog is not a new one
        float lastSeen;
        Targetable lastTarget;
        float lastTargetAt = -99f, lastHurtFlip;
        float rideSince, burstUntil, nextBurst, rideStuckAt, rideAvoidUntil;
        Vector3 rideStuckPos, rideAvoid;

        static readonly float[] AvoidAngles = { 40f, -40f, 75f, -75f, 115f, -115f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Frozen = false;
        }

        void Awake()
        {
            soldier = GetComponent<Soldier>();
        }

        void Start()
        {
            home = transform.position;
            wanderTarget = home;
            soldier.Respawned += OnRespawned;
            strafeSign = Random.value < 0.5f ? -1 : 1;
            nextPath = Time.time + Random.Range(0f, 0.5f);
            // a bot stands still while a lift carries it
            soldier.motor.holdOnLift = true;
        }

        void OnRespawned(Soldier s)
        {
            home = transform.position;
            wanderTarget = home;
            target = null;
            path.Clear();
            pathLinks.Clear();
            investigateUntil = 0f;
            retreating = false;
            nextAttack = Time.time + 0.8f;
            post = null;
            ride = null;
            fear = null;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        void Update()
        {
            Think();
            Dodge();
        }

        void Think()
        {
            holdStill = false;
            if (soldier.InVehicle)
            {
                Drive();
                return;
            }
            if (soldier.Downed)
            {
                // down: drag himself toward the nearest teammate still standing
                target = null;
                Soldier mate = NearestMate(false, 60f);
                soldier.motor.SetMove(mate != null && !Frozen ? MathUtil.Flat(mate.transform.position - transform.position).normalized : Vector3.zero);
                return;
            }
            if (!soldier.CanAct)
            {
                target = null;
                return;
            }
            if (Frozen || (GameMode.I != null && GameMode.I.Over))
            {
                soldier.motor.SetMove(Vector3.zero);
                return;
            }
            WeaponDefinition weapon = soldier.holder.weapon;
            if (weapon == null) return;

            Vector3 goal;
            float stopDistance;
            bool urgent;
            Targetable forced = null;
            bool hasGoal = Objective(ref forced, out goal, out stopDistance, out urgent);
            BotRole job = Role;
            // follow me, hold this spot: that is where he stays, also in a fight
            TeamOrder order = TeamOrders.For(soldier);
            bool close = !soldier.CarryingFlag && (order == TeamOrder.Follow || order == TeamOrder.Hold);
            // a bot is slower than the person playing: without this it never catches up with him
            soldier.pace = close && urgent ? 1.3f : 1f;

            // a bot that knows when it is beaten: badly hurt, it breaks off toward home (shooting on the way) until nobody has hit
            // it for a while, waits where it stands while the health comes back, then returns. Not with a flag on its back, not on
            // an errand that cannot wait, and not when it is a few steps from what it came for.
            // Kept short, and not again right away: measured 26 Dec with "run all the way home and heal to 80%", three bots
            // against two played 371 s without one capture (39 retreats).
            float retreatAt = BotRules.RetreatAt;
            float hp = soldier.health.Normalized;
            if (urgent || soldier.CarryingFlag || retreatAt <= 0f) retreating = false;
            else if (!retreating)
            {
                bool committed = hasGoal && job == BotRole.Attacker && FlatDistance(transform.position, goal) < 9f;
                if (hp < retreatAt && Time.time >= retreatAgain && !committed)
                {
                    retreating = true;
                    retreatSince = Time.time;
                }
            }
            else if (hp > 0.65f || Time.time - retreatSince > 9f)
            {
                retreating = false;
                retreatAgain = Time.time + 14f;
            }
            if (retreating)
            {
                // told to stay close: that is where he heals, too
                Vector3 refuge = goal;
                hasGoal = true;
                // once the healing has started there is no need to run any farther
                if (close) { }
                else if (GameMode.I == null || !GameMode.I.Refuge(soldier, out refuge)) refuge = home;
                goal = soldier.health.Regenerating ? transform.position : refuge;
                stopDistance = 1.5f;
                urgent = true;
                forced = null;
            }
            if (forced != null && forced != target)
            {
                target = forced;
                seenAt = Time.time - reactionTime * 0.5f;
            }

            holdStill = OnTower(urgent || soldier.CarryingFlag, hasGoal ? goal : home, hp);

            Scan();
            // someone who has gone down is left alone
            if (target != null && target.soldier != null && target.soldier.Downed) target = null;

            // a target that slipped into tall grass or the fog is gone after a moment: go look where it was last seen.
            // (Not at once: at the edge of the fog somebody is seen and not seen from one step to the next, and a bot that forgets
            // him every time never gets to shoot.)
            if (target != null && target.IsValid)
            {
                if (!target.HiddenFrom(soldier.team, transform.position, soldier.FogViewMul)) lastSeen = Time.time;
                else if (Time.time - lastSeen > 0.7f)
                {
                    investigate = target.transform.position;
                    investigateUntil = Time.time + 4f;
                    target = null;
                }
            }
            if (target != null)
            {
                lastTarget = target;
                lastTargetAt = Time.time;
            }

            if (target == null)
            {
                if (holdStill)
                {
                    LookAround();
                    return;
                }
                if (!close && GoToTower(urgent, hasGoal ? goal : home, weapon)) return;
                if (!urgent && Loot(weapon, close ? 4f : 7f)) return;
                if (hasGoal)
                {
                    Travel(goal, stopDistance, 1f);
                    if (job == BotRole.Attacker && !urgent) Breach(goal, weapon);
                }
                else if (Time.time < investigateUntil) Travel(investigate, 1f, 0.9f);
                else Wander();
                return;
            }

            Vector3 to = MathUtil.Flat(target.transform.position - transform.position);
            float dist = to.magnitude;
            if (dist > loseRange || !target.IsValid)
            {
                target = null;
                return;
            }
            Vector3 dirTo = dist > 0.01f ? to / dist : transform.forward;
            Vector3 eye = soldier.Center;
            bool los = !Physics.Linecast(eye, target.AimPoint, GameLayers.SolidMask, QueryTriggerInteraction.Ignore);
            // ground or steel between the two: no bullet ever gets through that, so it does not try
            bool shut = weapon.kind != FireKind.Lob && Shut(eye, target.AimPoint);
            if (!shut) shutSince = -1f;
            else
            {
                if (shutSince < 0f) shutSince = Time.time;
                if (soldier.holder.Bursting) soldier.holder.CancelBurst();
                if (Time.time - shutSince > 7f)
                {
                    // no way to get at him: something else for a while
                    ignored = target;
                    ignoredUntil = Time.time + 4f;
                    target = null;
                    shutSince = -1f;
                    return;
                }
            }
            bool onLink = false;
            float reach = weapon.range * soldier.RangeMul;
            bool inRange = dist <= reach + 0.3f;

            if (Time.time >= nextStrafeFlip)
            {
                nextStrafeFlip = Time.time + Random.Range(1.2f, 2.8f) * BotRules.Strafe;
                if (Random.value < 0.6f) strafeSign = -strafeSign;
            }
            // hit: break the rhythm, whoever is shooting aims ahead
            if (BotRules.Level != BotLevel.Easy && soldier.LastHurt > lastHurtFlip + 0.45f)
            {
                lastHurtFlip = soldier.LastHurt;
                if (Random.value < 0.55f) strafeSign = -strafeSign;
            }
            Vector3 strafe = new Vector3(dirTo.z, 0f, -dirTo.x) * strafeSign;
            // out of rounds: a step back while it reloads, then in again
            bool dry = !soldier.holder.HasAmmo && soldier.holder.ReloadRemaining > 0.35f && BotRules.Level != BotLevel.Easy;
            float pref = dry ? reach * 0.98f : reach * preferredRange;
            Vector3 move;
            if (shut)
            {
                float above = target.transform.position.y - transform.position.y;
                if (Time.time - shutSince < 1.1f && Mathf.Abs(above) > 0.5f)
                    // he is up there: step back until he shows over the edge. He is down there: go to the edge
                    // (not so far that the fog closes between them)
                    move = above <= 0f ? dirTo : dist < Mathf.Min(reach * 0.95f, FogRules.on ? FogRules.viewRadius - 1f : 99f) ? -dirTo * 0.85f + strafe * 0.4f : strafe;
                else
                {
                    // that did not help: walk to him, up the ladder or around the hill
                    move = PathDirection(target.transform.position);
                    onLink = linkDrive;
                }
            }
            else if (!los) move = dirTo;
            else if (dist > pref) move = dirTo * 0.9f + strafe * 0.35f;
            else if (dist < pref * 0.55f) move = -dirTo * 0.7f + strafe * 0.6f;
            else move = strafe * 0.75f;

            if (hasGoal && job == BotRole.Hunter && !urgent) hasGoal = false; // a hunter with a target just fights
            if (hasGoal)
            {
                float toGoal = FlatDistance(transform.position, goal);
                if (urgent)
                {
                    // carrying the flag (or rushing to pick ours up): keep running, shoot on the way
                    move = toGoal > stopDistance ? PathDirection(goal) : Vector3.zero;
                }
                else if (job == BotRole.Attacker)
                {
                    // push on while fighting; ignore targets that are out of reach
                    Vector3 along = toGoal > stopDistance ? PathDirection(goal) : Vector3.zero;
                    move = inRange && los ? along * 0.6f + strafe * 0.55f : along;
                }
                else if (toGoal > (close ? 5f : guardRadius + 6f))
                {
                    // defender dragged too far from its post
                    move = PathDirection(goal);
                }
            }
            else if (soldier.health.Normalized < 0.3f && dist < pref)
            {
                // low health: back off
                move = -dirTo * 0.9f + strafe * 0.4f;
            }

            soldier.motor.SetMove(holdStill ? Vector3.zero : onLink ? move : Steer(Vector3.ClampMagnitude(move, 1f)));
            soldier.motor.Face(dirTo, 0.2f);

            bool canHit = !shut && (los || weapon.kind == FireKind.Lob || dist < reach * 0.75f); // will chew through cover when close
            if (inRange && canHit && Time.time >= nextAttack && Time.time - seenAt >= reactionTime * BotRules.Reaction && soldier.holder.CanFire)
            {
                Vector3 aimPoint = target.AimPoint;
                Vector3 ground = target.transform.position;
                CharacterMotor tm = target.GetComponent<CharacterMotor>();
                if (tm != null && weapon.projectileSpeed > 0.1f)
                {
                    Vector3 lead = tm.Velocity * (dist / weapon.projectileSpeed) * BotRules.Lead;
                    aimPoint += lead;
                    ground += lead;
                }
                // aim error: swing the aim point around the shooter
                // half your health with one round (sniper): it may not be as sure as a burst, and there has to be time to get behind something
                bool heavyRound = weapon.kind == FireKind.Bullet && weapon.pellets <= 1 && weapon.damage >= 300f;
                float error = aimErrorDeg * BotRules.AimError * (heavyRound ? 2f : 1f);
                float yaw = Random.Range(-error, error);
                Vector3 aim = Quaternion.AngleAxis(yaw, Vector3.up) * (aimPoint - eye);
                Vector2 miss = Random.insideUnitCircle * (error * 0.18f);
                Vector3 land = ground + new Vector3(miss.x, 0f, miss.y);
                // a burst stays on whoever it was fired at, as fast as this bot can swing its gun
                bool follows = BotRules.FollowTurn > 0f && weapon.kind == FireKind.Bullet && target.soldier != null;
                if (follows ? soldier.FireBurstAt(target, eye + aim, land, yaw) : soldier.FireAt(eye + aim, land))
                    nextAttack = Time.time + weapon.cooldown + weapon.BurstDuration + Random.Range(attackPauseMin, attackPauseMax) * BotRules.Pause
                        + (heavyRound ? 1.1f : 0f);
            }

            // the bomb: throw it at whoever we are fighting once it is charged
            if (soldier.SuperReady && Time.time >= nextSuper && dist < soldier.SuperRange && Time.time - seenAt > 0.8f)
            {
                nextSuper = Time.time + Random.Range(1.5f, 4f);
                // a grenade needs a moment to go off: a little ahead of somebody who runs
                soldier.UseSuper(target.transform.position + MathUtil.Flat(target.Velocity) * (0.8f * BotRules.Lead));
            }
        }

        /// <summary>Is there ground or steel between these two points? (Other walls can be shot to pieces.)</summary>
        static bool Shut(Vector3 from, Vector3 to)
        {
            Vector3 line = to - from;
            float length = line.magnitude;
            if (length < 0.6f) return false;
            RaycastHit hit;
            if (Physics.Raycast(from, line / length, out hit, length, GameLayers.SolidMask, QueryTriggerInteraction.Ignore)
                && (hit.collider.gameObject.layer == GameLayers.Ground || hit.collider.GetComponentInParent<SolidWall>() != null)) return true;
            // a little wider than a line: a round that scrapes over the edge of a cliff hits the edge
            return Physics.SphereCast(from, 0.13f, line / length, out hit, Mathf.Max(0.1f, length - 0.35f), GameLayers.GroundMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// No way around: shoot the wall that stands between the bot and where it has to go (and bomb it when the bomb is ready).
        /// </summary>
        void Breach(Vector3 goal, WeaponDefinition weapon)
        {
            if (!pathFailed || Time.time < nextBreach) return;
            Vector3 eye = soldier.Center;
            Vector3 to = goal + Vector3.up - eye;
            RaycastHit hit;
            float reach = Mathf.Min(to.magnitude, weapon.range * 0.9f);
            if (!Physics.Raycast(eye, to.normalized, out hit, reach, GameLayers.StructureMask, QueryTriggerInteraction.Ignore)) return;
            if (soldier.SuperReady && hit.distance < soldier.SuperRange)
            {
                soldier.UseSuper(hit.point);
                nextBreach = Time.time + 0.6f;
                return;
            }
            if (!soldier.holder.CanFire) return;
            if (soldier.FireAt(hit.point, hit.point))
                nextBreach = Time.time + weapon.cooldown + weapon.BurstDuration + Random.Range(0.2f, 0.6f);
        }

        /// <summary>
        /// With only his own gun in the hands, a bot breaks a loot crate it comes past and takes the gun that falls out.
        /// True = busy with that right now.
        /// </summary>
        bool Loot(WeaponDefinition weapon, float range)
        {
            GameMode mode = GameMode.I;
            // battle royale: a better gun, a better vest or a crate is worth a walk whatever it carries
            bool royale = mode != null && mode.LootRange > 0f;
            if (royale) range = mode.LootRange;
            if ((!royale && !soldier.holder.Unlimited) || soldier.CarryingFlag) return false;
            if (Time.time >= nextLootScan)
            {
                nextLootScan = Time.time + 0.6f;
                lootGun = null;
                lootCrate = null;
                lootGear = null;
                Vector3 me = transform.position;
                float best = range;
                List<IInteractable> things = WeaponPickup.Interactables;
                for (int i = 0; i < things.Count; i++)
                {
                    GearPickup gear = things[i] as GearPickup;
                    if (gear != null)
                    {
                        float gd = FlatDistance(me, gear.transform.position);
                        if (gd >= best || (royale && Taken(gear.transform.position, gd)) || !gear.Improves(soldier) || (mode != null && !mode.LootHere(gear.transform.position))) continue;
                        best = gd;
                        lootGear = gear;
                        lootGun = null;
                        continue;
                    }
                    WeaponPickup p = things[i] as WeaponPickup;
                    if (p == null || p.weapon == null || p.weapon.consumable) continue;
                    if (royale && !soldier.holder.Unlimited && p.weapon.tier <= weapon.tier) continue;
                    if (mode != null && !mode.LootHere(p.transform.position)) continue;
                    float d = FlatDistance(me, p.transform.position);
                    if (d >= best || (royale && Taken(p.transform.position, d))) continue;
                    best = d;
                    lootGun = p;
                    lootGear = null;
                }
                // a bot that has what it needs leaves the crates to others, and nobody runs from one straight to the next
                bool needs = !royale || soldier.holder.Unlimited || (soldier.VestLevel == 0 && soldier.HelmetLevel == 0);
                if (lootGun == null && lootGear == null && needs)
                {
                    best = range;
                    List<DestructibleProp> crates = DestructibleProp.LootCrates;
                    for (int i = 0; i < crates.Count; i++)
                    {
                        if (crates[i] == null || (mode != null && !mode.LootHere(crates[i].transform.position))) continue;
                        // the one it is busy with is always fine
                        if (royale && Time.time < nextCrate && crates[i] != lootWas) continue;
                        float d = FlatDistance(me, crates[i].transform.position);
                        if (d >= best || (royale && Taken(crates[i].transform.position, d))) continue;
                        best = d;
                        lootCrate = crates[i];
                    }
                }
            }
            // the same gun or crate for too long (it cannot be reached, or cannot be taken): leave it be for a while
            Object now = lootGun != null ? (Object)lootGun : lootGear != null ? (Object)lootGear : lootCrate;
            if (now != lootWas)
            {
                lootWas = now;
                lootSince = Time.time;
            }
            else if (now != null && Time.time - lootSince > (royale ? 16f : 7f))
            {
                lootGun = null;
                lootGear = null;
                lootCrate = null;
                lootWas = null;
                nextLootScan = Time.time + 12f;
                return false;
            }
            if (lootGun != null)
            {
                Travel(lootGun.transform.position, 0.1f, 1f);
                return true;
            }
            if (lootGear != null)
            {
                Travel(lootGear.transform.position, 0.1f, 1f);
                return true;
            }
            if (lootCrate == null) return false;
            nextCrate = Time.time + 6f;
            Vector3 at = lootCrate.transform.position + Vector3.up * 0.5f;
            float reach = Mathf.Min(weapon.range * 0.8f, 4.5f);
            // it stands higher or lower and the edge is in the way: closer
            if (weapon.kind != FireKind.Lob && Shut(soldier.Center, at)) reach = 0.9f;
            if (FlatDistance(transform.position, at) > reach)
            {
                Travel(at, reach * 0.8f, 1f);
                return true;
            }
            soldier.motor.SetMove(Vector3.zero);
            if (Time.time >= nextAttack && soldier.holder.CanFire && soldier.FireAt(at, at))
                nextAttack = Time.time + weapon.cooldown + weapon.BurstDuration + Random.Range(0.1f, 0.3f);
            return true;
        }

        /// <summary>Somebody else is clearly closer to it: leave it to him and go somewhere else, or everybody meets at the first crate.</summary>
        bool Taken(Vector3 spot, float mine)
        {
            GameManager gm = GameManager.I;
            if (gm == null || mine < 3f) return false;
            float limit = Mathf.Min(mine * 0.8f, 12f);
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier o = gm.Fighter(i);
                if (o == null || o == soldier || !o.IsAlive || o.team == soldier.team) continue;
                if (FlatDistance(o.transform.position, spot) < limit) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ grenades

        /// <summary>An enemy grenade is about to go off next to it: run, unless it did not notice (Bot difficulty).</summary>
        void Dodge()
        {
            if (Frozen || !soldier.CanAct || soldier.motor.OnRail || Projectile.Grenades.Count == 0) return;
            Projectile worst = null;
            float worstGap = 0f;
            for (int i = 0; i < Projectile.Grenades.Count; i++)
            {
                Projectile g = Projectile.Grenades[i];
                if (g == null || g.Team == soldier.team) continue;
                float gap = g.DangerRadius + 0.7f - FlatDistance(g.DangerPoint, transform.position);
                if (gap <= worstGap) continue;
                worstGap = gap;
                worst = g;
            }
            if (worst == null)
            {
                fear = null;
                return;
            }
            if (worst != fear)
            {
                fear = worst;
                fearful = Random.value < BotRules.GrenadeSense;
                fearAt = Time.time + Random.Range(0.2f, 0.45f) * BotRules.Reaction;
            }
            if (!fearful || Time.time < fearAt) return;
            Vector3 away = MathUtil.Flat(transform.position - worst.DangerPoint);
            away = away.sqrMagnitude > 0.04f ? away.normalized : transform.right * strafeSign;
            if (post != null && post.Occupant == soldier)
            {
                post.Leave(soldier, away);
                post = null;
                nextPost = Time.time + 15f;
                return;
            }
            soldier.motor.SetMove(Steer(away));
        }

        // ------------------------------------------------------------------ watchtowers

        /// <summary>Standing on a watchtower (or on its ladder)? Then it does not walk. It comes down when there is something urgent to do.</summary>
        bool OnTower(bool urgent, Vector3 goal, float hp)
        {
            if (post == null || post.Occupant != soldier) return false;
            if (soldier.motor.OnRail) return true;
            TeamOrder order = TeamOrders.For(soldier);
            bool stays = order == TeamOrder.Free || order == TeamOrder.Defend;
            if (stays && !urgent && hp > 0.4f && Time.time < postUntil) return true;
            post.Leave(soldier, goal - transform.position);
            post = null;
            nextPost = Time.time + Random.Range(18f, 30f);
            return false;
        }

        /// <summary>
        /// Defenders and whoever has a long gun climb a free watchtower close to where they are wanted, now and then.
        /// True = on the way there.
        /// </summary>
        bool GoToTower(bool urgent, Vector3 wanted, WeaponDefinition weapon)
        {
            if (urgent || soldier.CarryingFlag || Watchtower.All.Count == 0) return false;
            if (post == null)
            {
                if (Time.time < nextPost) return false;
                nextPost = Time.time + Random.Range(4f, 8f);
                if (Role != BotRole.Defender && weapon.range < 12f) return false;
                if (Random.value > 0.6f) return false;
                float best = 15f;
                for (int i = 0; i < Watchtower.All.Count; i++)
                {
                    Watchtower t = Watchtower.All[i];
                    if (t == null || !t.Free) continue;
                    if (Role == BotRole.Defender && FlatDistance(t.transform.position, wanted) > 17f) continue;
                    float d = FlatDistance(t.transform.position, transform.position);
                    if (d >= best) continue;
                    best = d;
                    post = t;
                }
                if (post == null) return false;
                postUntil = Time.time + Random.Range(20f, 36f);
            }
            if (!post.Free || Time.time > postUntil)
            {
                post = null;
                return false;
            }
            Vector3 toFoot = MathUtil.Flat(post.Foot - transform.position);
            if (toFoot.magnitude < 1.3f && post.TryUse(soldier, true)) return true;
            // the last steps go straight at the ladder: steering would lead around the tower
            if (toFoot.magnitude < 2.4f) soldier.motor.SetMove(toFoot.normalized);
            else Travel(post.Foot, 0.4f, 1f);
            return true;
        }

        float lookYaw, nextLook;

        /// <summary>Nothing to shoot at up there: turn the head now and then.</summary>
        void LookAround()
        {
            soldier.motor.SetMove(Vector3.zero);
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + Random.Range(1.2f, 2.8f);
                lookYaw = (soldier.team == Teams.Player ? 90f : -90f) + Random.Range(-75f, 75f);
            }
            soldier.motor.Face(Quaternion.Euler(0f, lookYaw, 0f) * Vector3.forward, 0.2f);
        }

        // ------------------------------------------------------------------ at the wheel

        /// <summary>Drive toward the job, keep the gun's distance from whoever is in sight, shoot in bursts, get out when it is nearly wrecked.</summary>
        void Drive()
        {
            if (ride == null || ride.Driver != soldier)
            {
                ride = null;
                for (int i = 0; i < Vehicle.All.Count; i++)
                {
                    if (Vehicle.All[i] != null && Vehicle.All[i].Driver == soldier) ride = Vehicle.All[i];
                }
                rideSince = Time.time;
                nextBurst = Time.time + 1f;
                rideStuckAt = Time.time + 2f;
                target = null;
            }
            if (ride == null) return;
            if (Frozen || (GameMode.I != null && GameMode.I.Over))
            {
                ride.SetDrive(Vector3.zero);
                return;
            }
            // on foot he is worth more than in a wreck, and nobody drives forever
            if (ride.health.Normalized < 0.18f || Time.time - rideSince > 50f)
            {
                ride.SetDrive(Vector3.zero);
                ride.Exit();
                ride = null;
                return;
            }
            bool flies = ride is HelicopterController;
            WeaponDefinition gun = ride.holder.weapon;
            float range = gun != null ? gun.range : 10f;
            Vector3 me = ride.transform.position;
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 0.3f;
                target = AutoAim.Find(ride.AimOrigin, soldier.team, Mathf.Max(range, 14f), 0, ride.transform, target);
            }
            if (target != null && (!target.IsValid || target.HiddenFrom(soldier.team, me, soldier.FogViewMul))) target = null;

            Vector3 goal;
            float stopDistance;
            bool urgent;
            Targetable forced = null;
            bool hasGoal = Objective(ref forced, out goal, out stopDistance, out urgent);
            Vector3 move = Vector3.zero;
            if (target != null)
            {
                Vector3 to = MathUtil.Flat(target.transform.position - me);
                float d = to.magnitude;
                Vector3 dir = d > 0.1f ? to / d : ride.transform.forward;
                if (Time.time >= nextStrafeFlip)
                {
                    nextStrafeFlip = Time.time + Random.Range(1.5f, 3f);
                    strafeSign = -strafeSign;
                }
                Vector3 side = new Vector3(dir.z, 0f, -dir.x) * strafeSign;
                if (d > range * 0.6f) move = dir;
                else if (d < range * 0.3f) move = -dir * 0.8f + side * 0.4f;
                else move = side * 0.6f;
                Shoot(gun, d <= range, flies);
            }
            else if (hasGoal && FlatDistance(me, goal) > Mathf.Max(stopDistance, 5f))
                move = flies ? MathUtil.Flat(goal - me).normalized : PathDirection(goal);
            else if (NavGrid.I != null)
            {
                // nothing to do here: patrol
                if (Time.time >= nextRoam || FlatDistance(me, roamPoint) < 3f)
                {
                    nextRoam = Time.time + Random.Range(5f, 9f);
                    Vector3 point;
                    if (NavGrid.I.RandomOpen(out point)) roamPoint = point;
                }
                move = flies ? MathUtil.Flat(roamPoint - me).normalized : PathDirection(roamPoint);
            }
            // wedged against something: back out of it
            if (Time.time >= rideStuckAt)
            {
                if (move.sqrMagnitude > 0.1f && Vector3.Distance(rideStuckPos, me) < 0.6f)
                {
                    rideAvoid = -ride.transform.forward + ride.transform.right * strafeSign;
                    rideAvoidUntil = Time.time + 0.9f;
                }
                rideStuckPos = me;
                rideStuckAt = Time.time + 1.6f;
            }
            if (Time.time < rideAvoidUntil) move = rideAvoid;
            ride.SetDrive(Vector3.ClampMagnitude(move, 1f));
        }

        void Shoot(WeaponDefinition gun, bool inRange, bool flies)
        {
            if (gun == null || !inRange || target == null || Shut(ride.AimOrigin, target.AimPoint)) return;
            if (gun.automatic)
            {
                // bursts with pauses: nobody survives a stream that never ends
                if (Time.time >= nextBurst)
                {
                    burstUntil = Time.time + Random.Range(0.7f, 1.3f);
                    nextBurst = burstUntil + Random.Range(0.9f, 1.8f) * BotRules.VehiclePause;
                }
                if (Time.time < burstUntil) ride.FireAtTarget(target);
                return;
            }
            if (Time.time < nextBurst || !ride.holder.CanFire) return;
            nextBurst = Time.time + Random.Range(0.5f, 1.2f) * BotRules.VehiclePause;
            Vector2 miss = Random.insideUnitCircle * (1.1f * BotRules.AimError);
            ride.FireAtPoint(target.AimPoint + MathUtil.Flat(target.Velocity) * (0.3f * BotRules.Lead) + new Vector3(miss.x, 0f, miss.y));
        }

        // ------------------------------------------------------------------ jobs

        /// <summary>A patrol point around a place to guard; a new one every few seconds.</summary>
        public Vector3 GuardPoint(Vector3 center)
        {
            if (Time.time >= nextGuardPoint)
            {
                nextGuardPoint = Time.time + Random.Range(2.5f, 5f);
                Vector2 r = Random.insideUnitCircle * guardRadius;
                guardPoint = center + new Vector3(r.x, 0f, r.y);
            }
            return guardPoint;
        }

        /// <summary>Where this bot wants to be right now. False = nowhere in particular (it wanders near home).</summary>
        bool Objective(ref Targetable forced, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = transform.position;
            stopDistance = 0.4f;
            urgent = false;

            // standing in water or lava: get out first, whatever the job is
            DestructibleTerrain terrain = DestructibleTerrain.I;
            NavGrid nav = NavGrid.I;
            if (terrain != null && nav != null && terrain.IsHazard(transform.position.x, transform.position.z))
            {
                Vector3 safe;
                if (nav.NearestOpen(transform.position, out safe))
                {
                    goal = safe;
                    urgent = true;
                    return true;
                }
            }

            // a teammate is down close by: go and stand next to him until he is back up
            if (ReviveRules.on)
            {
                Soldier down = NearestMate(true, 16f);
                if (down != null)
                {
                    goal = down.transform.position;
                    stopDistance = ReviveRules.Radius * 0.45f;
                    urgent = true;
                    return true;
                }
            }

            // what the person playing told his team to do; a flag on its back goes home first
            if (!soldier.CarryingFlag && TeamOrders.Place(soldier, out goal, out stopDistance, out urgent)) return true;

            if (VehicleMission.I != null && VehicleMission.I.Order(soldier, out goal, out stopDistance)) return true;

            GameMode mode = GameMode.I;
            if (mode != null && !mode.Over && mode.GetObjective(this, soldier, ref forced, out goal, out stopDistance, out urgent)) return true;

            if (Role == BotRole.Hunter && nav != null)
            {
                if (Time.time >= nextRoam || FlatDistance(transform.position, roamPoint) < 1.5f)
                {
                    nextRoam = Time.time + Random.Range(6f, 11f);
                    Vector3 point;
                    if (nav.RandomOpen(out point)) roamPoint = point;
                }
                goal = roamPoint;
                stopDistance = 1f;
                return true;
            }
            return false;
        }

        /// <summary>Closest teammate within range: one who is down (<paramref name="downed"/>) or one who is on his feet.</summary>
        Soldier NearestMate(bool downed, float range)
        {
            GameManager gm = GameManager.I;
            Soldier best = null;
            float bestD = range * range;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == soldier || s.team != soldier.team || !s.IsAlive || s.Downed != downed) continue;
                if (!downed && !s.CanAct) continue;
                float d = MathUtil.Flat(s.transform.position - transform.position).sqrMagnitude;
                if (d >= bestD) continue;
                bestD = d;
                best = s;
            }
            return best;
        }

        void Travel(Vector3 goal, float stopDistance, float speed)
        {
            if (FlatDistance(transform.position, goal) <= stopDistance)
            {
                soldier.motor.SetMove(Vector3.zero);
                return;
            }
            Vector3 dir = PathDirection(goal) * speed;
            soldier.motor.SetMove(linkDrive ? dir : Steer(dir));
        }

        bool FarFromPlayer
        {
            get
            {
                Soldier p = GameManager.I != null ? GameManager.I.player : null;
                return p != null && MathUtil.Flat(p.transform.position - transform.position).sqrMagnitude > 26f * 26f;
            }
        }

        /// <summary>Direction to walk right now to get to the goal, following the nav grid when there is one.</summary>
        Vector3 PathDirection(Vector3 goal)
        {
            Vector3 direct = MathUtil.Flat(goal - transform.position);
            direct = direct.sqrMagnitude > 0.0001f ? direct.normalized : Vector3.zero;
            linkDrive = false;
            NavGrid nav = NavGrid.I;
            if (nav == null) return direct;

            if (Time.time >= nextPath || (goal - pathGoal).sqrMagnitude > 9f)
            {
                // nobody watches a bot at the other end of a big map: it thinks about its way less often
                nextPath = Time.time + Random.Range(0.5f, 0.8f) * (FarFromPlayer ? 2.6f : 1f);
                pathGoal = goal;
                pathIndex = 0;
                pathFailed = !nav.FindPath(transform.position, goal, path, pathLinks);
                if (pathFailed)
                {
                    path.Clear();
                    pathLinks.Clear();
                }
            }
            if (path.Count == 0) return direct;

            // waypoints that are reached by a ladder, a lift or a drop are never skipped
            while (pathIndex < path.Count - 1 && pathLinks[pathIndex] == null && FlatDistance(path[pathIndex], transform.position) < 0.9f) pathIndex++;
            NavLink link = pathLinks[pathIndex];
            if (link != null)
            {
                Vector3 toEnd = MathUtil.Flat(link.to - transform.position);
                bool sameLevel = Mathf.Abs(transform.position.y - link.to.y) < 0.9f;
                if (sameLevel && toEnd.magnitude < (link.kind == NavLinkKind.Drop ? 1.3f : 2.4f))
                {
                    // made it across
                    if (pathIndex < path.Count - 1) pathIndex++;
                }
                else return TakeLink(link, toEnd);
            }

            // cut corners: head for the farthest of the next few waypoints that is in plain view on the grid
            int best = pathIndex;
            int last = pathIndex;
            while (last < path.Count - 1 && last < pathIndex + 5 && pathLinks[last + 1] == null) last++;
            for (int k = last; k > pathIndex; k--)
            {
                if (nav.LineClear(transform.position, path[k]))
                {
                    best = k;
                    break;
                }
            }
            Vector3 d = MathUtil.Flat(path[best] - transform.position);
            return d.sqrMagnitude > 0.01f ? d.normalized : direct;
        }

        /// <summary>Which way to walk to get through a ladder, a lift or a drop.</summary>
        Vector3 TakeLink(NavLink link, Vector3 toEnd)
        {
            linkDrive = true;
            Vector3 ahead = toEnd.sqrMagnitude > 0.0001f ? toEnd.normalized : Vector3.zero;
            switch (link.kind)
            {
                case NavLinkKind.Ladder:
                {
                    Ladder ladder = link.owner as Ladder;
                    if (ladder != null) ladder.TryUse(soldier, true);
                    return ahead;
                }
                case NavLinkKind.Lift:
                {
                    Lift lift = link.owner as Lift;
                    if (lift == null) return ahead;
                    // already going up, or standing on it: keep pressing toward the high ground
                    if (transform.position.y > link.from.y + 0.6f || Time.time < soldier.motor.RidingUntil) return ahead;
                    // it is somewhere up there: wait in front of the shaft, never in it
                    if (!lift.BottomReady)
                    {
                        Vector3 back = MathUtil.Flat(link.from - transform.position);
                        return back.magnitude > 0.5f ? back.normalized : Vector3.zero;
                    }
                    Vector3 toPlatform = MathUtil.Flat(lift.BottomCenter - transform.position);
                    return toPlatform.magnitude > 0.35f ? toPlatform.normalized : ahead * 0.3f;
                }
                default:
                    return ahead;
            }
        }

        // ------------------------------------------------------------------ senses

        void Scan()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + (BotRules.Level == BotLevel.Easy ? 0.25f : 0.12f);

            // somebody else is shooting at it from closer by: he comes first
            Soldier attacker = soldier.LastAttacker;
            bool underFire = attacker != null && attacker.IsAlive && attacker.team != soldier.team && Time.time - soldier.LastHurt < 0.6f;
            if (target != null && target.IsValid)
            {
                // he is behind the ground, and somebody else is not
                if (shutSince > 0f && Time.time - shutSince > 0.4f)
                {
                    Targetable other = AutoAim.Find(soldier.Center, soldier.team, sightRange, 0, transform);
                    if (other != null && other != target && !Physics.Linecast(soldier.Center, other.AimPoint, GameLayers.SolidMask, QueryTriggerInteraction.Ignore))
                    {
                        target = other;
                        seenAt = Time.time;
                        lastSeen = Time.time;
                        shutSince = -1f;
                        return;
                    }
                }
                if (!underFire || attacker.targetable == null || attacker.targetable == target || BotRules.Level == BotLevel.Easy) return;
                if (FlatDistance(attacker.transform.position, transform.position) > FlatDistance(target.transform.position, transform.position) * 0.8f) return;
                if (attacker.targetable.HiddenFrom(soldier.team, transform.position, soldier.FogViewMul)) return;
                target = attacker.targetable;
                seenAt = Time.time - reactionTime * 0.5f;
                lastSeen = Time.time;
                return;
            }
            target = null;

            float sight = GameMode.I != null ? GameMode.I.SightOf(soldier, sightRange) : sightRange;
            Targetable t = AutoAim.Find(soldier.Center, soldier.team, sight, 0, transform);
            if (t == null && soldier.LastAttacker != null && soldier.LastAttacker.IsAlive && Time.time - soldier.health.LastCombatTime < 3f)
                t = soldier.LastAttacker.targetable;
            if (t == null || (t == ignored && Time.time < ignoredUntil)) return;

            bool los = !Physics.Linecast(soldier.Center, t.AimPoint, GameLayers.SolidMask, QueryTriggerInteraction.Ignore);
            float d = FlatDistance(t.transform.position, transform.position);
            bool hurtRecently = Time.time - soldier.health.LastCombatTime < 3f;
            if (los || d < 6f || hurtRecently)
            {
                target = t;
                // no second of surprise for somebody it was looking at a moment ago, nor for whoever just hit it
                bool known = t == lastTarget && Time.time - lastTargetAt < 3f;
                seenAt = known ? Time.time - 10f : hurtRecently ? Time.time - reactionTime * 0.4f : Time.time;
                lastSeen = Time.time;
            }
        }

        void Wander()
        {
            if (Time.time >= nextWander || FlatDistance(transform.position, wanderTarget) < 0.8f)
            {
                nextWander = Time.time + Random.Range(2f, 4.5f);
                Vector2 r = Random.insideUnitCircle * wanderRadius;
                wanderTarget = home + new Vector3(r.x, 0f, r.y);
                if (Random.value < 0.3f) wanderTarget = transform.position; // stand around sometimes
            }
            Vector3 to = MathUtil.Flat(wanderTarget - transform.position);
            if (to.magnitude < 0.8f)
            {
                soldier.motor.SetMove(Vector3.zero);
                return;
            }
            soldier.motor.SetMove(Steer(to.normalized * wanderSpeed));
        }

        // ------------------------------------------------------------------ steering

        Vector3 Steer(Vector3 desired)
        {
            float mag = desired.magnitude;
            if (mag < 0.05f) return Vector3.zero;

            // stuck? try something else for a moment
            if (Time.time >= stuckCheckAt)
            {
                if (Vector3.Distance(stuckPos, transform.position) < 0.35f)
                {
                    Vector2 r = Random.insideUnitCircle.normalized;
                    avoidDir = new Vector3(r.x, 0f, r.y) * mag;
                    avoidUntil = Time.time + 0.7f;
                    strafeSign = -strafeSign;
                    nextPath = 0f;
                }
                stuckPos = transform.position;
                stuckCheckAt = Time.time + 0.9f;
            }

            if (Time.time < avoidUntil) return avoidDir;
            Vector3 d = desired / mag;
            if (!Blocked(d)) return desired;
            for (int i = 0; i < AvoidAngles.Length; i++)
            {
                Vector3 alt = Quaternion.AngleAxis(AvoidAngles[i] * strafeSign, Vector3.up) * d;
                if (Blocked(alt)) continue;
                avoidDir = alt * mag;
                avoidUntil = Time.time + 0.4f;
                return avoidDir;
            }
            return Vector3.zero;
        }

        bool Blocked(Vector3 dir)
        {
            Vector3 origin = transform.position + Vector3.up * 0.7f;
            RaycastHit hit;
            if (Physics.SphereCast(origin, 0.3f, dir, out hit, 1.2f, GameLayers.StructureMask | GameLayers.VehicleMask, QueryTriggerInteraction.Ignore)) return true;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null)
            {
                Vector3 p = transform.position + dir * 0.8f;
                if (terrain.IsSolidWall(p.x, p.z)) return true;
                if (terrain.IsHazard(p.x, p.z) && !terrain.IsHazard(transform.position.x, transform.position.z)) return true;
                if (terrain.SampleHeight(p) - transform.position.y > 0.9f) return true;
            }
            return false;
        }
    }
}
