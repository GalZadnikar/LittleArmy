using System;
using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Glue for one fighter (player or bot): health, movement, weapon, visuals, death and respawn.</summary>
    public class Soldier : MonoBehaviour
    {
        public int team = Teams.Player;
        public bool isPlayer;
        public string displayName = "Soldier";
        public WeaponDefinition startWeapon;
        [Tooltip("Respawn here (team base). Empty = the game manager picks a spawn.")]
        public Transform homeSpawn;

        [Header("Class")]
        [Tooltip("Kind of soldier: its gun, look and traits. Empty = a plain soldier with the scene's starter gun.")]
        public SoldierClass soldierClass;
        /// <summary>Upgrade choices for the class (see ClassLoadout). Only the person playing has any.</summary>
        [NonSerialized] public int[] classPicks;
        /// <summary>Set by a game mode that wants tougher fighters (flood royale).</summary>
        [NonSerialized] public float modeHealthMul = 1f;

        [Header("Parts")]
        public Health health;
        public CharacterMotor motor;
        public WeaponHolder holder;
        public SoldierVisual visual;
        public Targetable targetable;

        [Header("Feel")]
        public float stepDustInterval = 0.26f;

        [Header("Stealth")]
        [Tooltip("An enemy this close sees you even in tall grass.")]
        public float revealDistance = 2.6f;

        public bool InVehicle { get; private set; }
        public bool IsAlive { get { return health != null && health.IsAlive && !dying; } }
        public bool CanAct { get { return IsAlive && !InVehicle && !Downed; } }
        /// <summary>On the ground, crawling, waiting for a teammate (see ReviveRules).</summary>
        public bool Downed { get; private set; }
        /// <summary>0..1: how far a teammate is with getting him back up.</summary>
        public float ReviveProgress { get; private set; }
        /// <summary>Seconds left before a downed soldier dies without help.</summary>
        public float BleedLeft { get; private set; }
        public Vector3 Center { get { return transform.position + Vector3.up * 0.95f; } }
        public Soldier LastAttacker { get; private set; }
        /// <summary>When an enemy last hurt him.</summary>
        public float LastHurt { get; private set; }

        // ---- armor (battle royale; see GearRules)
        /// <summary>0 = no vest, 1 to 3 = light, combat, heavy.</summary>
        public int VestLevel { get; private set; }
        /// <summary>0 = no helmet, 1 to 3.</summary>
        public int HelmetLevel { get; private set; }
        /// <summary>What is left of the vest. It takes the hits before his health does and does not grow back.</summary>
        public float Armor { get; private set; }
        public float ArmorMax { get { return GearRules.VestPoints(VestLevel); } }
        /// <summary>Standing in tall grass.</summary>
        public bool InCover { get; private set; }
        /// <summary>Set by the flag: a flag carrier can never hide.</summary>
        public bool CarryingFlag { get; set; }
        /// <summary>In tall grass and not given away by shooting, being hit or carrying a flag.</summary>
        public bool Concealed { get { return InCover && IsAlive && !InVehicle && !CarryingFlag && Time.time >= revealedUntil; } }

        /// <summary>The numbers this soldier plays with: class + upgrades (plain 1s without a class).</summary>
        public ClassStats Stats { get { return stats; } }

        /// <summary>The bomb: 0..1, fills over time and by hurting enemies.</summary>
        public float SuperCharge { get; private set; }
        /// <summary>
        /// What he throws with the bomb button: dynamite if his class carries it (engineer), else what everybody has in this scene
        /// (a hand grenade, or dynamite where it is needed to get through walls), else nothing.
        /// </summary>
        public WeaponDefinition SuperWeapon
        {
            get
            {
                GameManager gm = GameManager.I;
                if (gm == null) return null;
                if (stats.carriesBomb && gm.classBomb != null) return gm.classBomb;
                return gm.superWeapon;
            }
        }
        /// <summary>Seconds until it is ready again if he only waits (0 = ready).</summary>
        public float SuperWait
        {
            get
            {
                GameManager gm = GameManager.I;
                return gm == null || !HasSuper ? 0f : (1f - SuperCharge) * Mathf.Max(1f, gm.superChargeTime) / Mathf.Max(0.1f, stats.bombCharge);
            }
        }
        public bool HasSuper { get { return SuperWeapon != null; } }
        public bool SuperReady { get { return HasSuper && SuperCharge >= 1f && CanAct; } }
        public float SuperRange { get { WeaponDefinition w = SuperWeapon; return w != null ? w.range : 0f; } }

        /// <summary>
        /// The gun he starts with and falls back to when a found gun runs dry: the pistol while that rule is on,
        /// else his class gun, else the scene's starter.
        /// </summary>
        public WeaponDefinition StarterWeapon
        {
            get
            {
                GameManager gm = GameManager.I;
                WeaponDefinition byMode = GameMode.I != null ? GameMode.I.StartGun(this) : null;
                if (byMode != null) return byMode;
                if (WeaponRules.pistolStart && gm != null && gm.pistol != null) return gm.pistol;
                if (soldierClass != null && soldierClass.weapon != null && (gm == null || gm.classGuns)) return soldierClass.weapon;
                if (gm != null && gm.starterWeapon != null) return gm.starterWeapon;
                return startWeapon;
            }
        }

        public event Action<Soldier, DamageInfo> Died;
        public event Action<Soldier> Respawned;

        bool dying;
        float nextStepDust;
        float slowUntil;
        float revealedUntil;
        float nextBurn;
        Transform fallbackMuzzle;
        ClassStats stats = ClassStats.Default;
        float baseMaxHealth, baseRegen, baseRegenDelay;
        float nextRegenFx;
        string baseName;
        float nextAura;
        DamageInfo downedBy;
        float nextCrawlDust;

        /// <summary>Can someone on <paramref name="viewerTeam"/> standing at <paramref name="viewerPos"/> see this soldier?</summary>
        public bool VisibleTo(int viewerTeam, Vector3 viewerPos)
        {
            if (viewerTeam == team || !Concealed) return true;
            Vector3 d = viewerPos - transform.position;
            d.y = 0f;
            return d.sqrMagnitude < revealDistance * revealDistance;
        }

        /// <summary>Give the position away for a moment (shooting, getting hit).</summary>
        public void Reveal(float seconds)
        {
            revealedUntil = Mathf.Max(revealedUntil, Time.time + seconds);
        }

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (motor == null) motor = GetComponent<CharacterMotor>();
            if (holder == null) holder = GetComponent<WeaponHolder>();
            if (visual == null) visual = GetComponent<SoldierVisual>();
            if (targetable == null) targetable = GetComponent<Targetable>();
            fallbackMuzzle = holder.muzzle;
            baseMaxHealth = health.maxHealth;
            baseRegen = health.regenPerSecond;
            baseRegenDelay = health.regenDelay;
            baseName = displayName;
            health.BeforeDeath = TryGoDown;
            health.Armor = WearArmor;
            LastHurt = -99f;
            ApplyTeam();
        }

        void Start()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
            holder.Shot += OnShot;
            holder.Aiming += OnAiming;
            holder.WeaponChanged += OnWeaponChanged;
            // the player's auto-aim shoots ahead of a moving target
            holder.leadTargets = isPlayer;
            // the person playing carries two guns: his own and one he found
            holder.twoGuns = isPlayer && (GameMode.I == null || GameMode.I.DropsGuns);
            if (!isPlayer)
            {
                // a bot's burst swings after whoever it is fired at, but only so fast (BotRules)
                holder.leadTargets = true;
                holder.leadShare = BotRules.Lead;
                holder.followTurnLimit = BotRules.FollowTurn;
            }
            motor.Landed += OnLanded;
            ApplyClass(true);
            if (WorldBars.I != null) WorldBars.I.Register(this);
            if (GameManager.I != null) SuperCharge = Mathf.Clamp01(GameManager.I.superStartCharge);
        }

        // ------------------------------------------------------------------ class

        /// <summary>Change class or upgrades while playing (debug panel, later the meta screen).</summary>
        public void SetClass(SoldierClass c, int[] picks)
        {
            bool newClass = soldierClass != c;
            soldierClass = c;
            classPicks = picks;
            ApplyClass(false);
            // a new class brings its own gun; new upgrades keep whatever is in the hand
            if (newClass && CanAct) EquipStarter();
        }

        /// <summary>Work the numbers out from the class and its upgrades and push them into health, gun and looks.</summary>
        public void ApplyClass(bool freshStart)
        {
            stats = soldierClass != null ? soldierClass.Build(classPicks) : ClassStats.Default;
            float before = health.maxHealth;
            health.maxHealth = baseMaxHealth * stats.health * Mathf.Max(0.1f, modeHealthMul) * (isPlayer ? 1f : BotRules.Health);
            health.regenPerSecond = baseRegen + stats.selfRegen;
            health.regenDelay = baseRegenDelay > 0f ? baseRegenDelay : 4f;
            if (freshStart || (health.IsAlive && !Mathf.Approximately(before, health.maxHealth))) health.ResetHealth();
            holder.reloadMul = stats.reload;
            holder.extraBars = stats.ammoBars;
            visual.SetLook(soldierClass != null ? soldierClass.look : 0);
            RefreshAura();
            if (!isPlayer) displayName = soldierClass != null && (GameMode.I == null || !GameMode.I.OwnNames) ? soldierClass.displayName.ToUpperInvariant() : baseName;
            if (freshStart) EquipStarter();
        }

        void EquipStarter()
        {
            WeaponDefinition w = StarterWeapon;
            if (w != null) holder.SetOwnGun(w);
        }

        /// <summary>The start-gun rule changed: whoever still has a starter gun (one that never runs dry) swaps it for the new one.</summary>
        public void RefreshStarter()
        {
            if (!CanAct || holder.weapon == null || holder.HoldingConsumable) return;
            if (!holder.Unlimited && !(holder.HasOther && holder.OtherReserve < 0)) return;
            WeaponDefinition w = StarterWeapon;
            if (w != null) holder.SetOwnGun(w);
        }

        /// <summary>Swap the gun in the hands with the one on the back (the person playing carries two). False = nothing to swap.</summary>
        public bool SwapWeapons()
        {
            if (!CanAct || !holder.SwapWeapons()) return false;
            visual.Punch(0.2f);
            Sfx.Play(SfxId.Pickup, transform.position, 0.45f, 1.5f);
            return true;
        }

        /// <summary>Medic: teammates standing close get health back, and so does he, slower.</summary>
        void RefreshAura()
        {
            visual.SetAura(stats.healAura > 0f && !Downed ? ClassStats.BaseHealRadius * stats.healRadius : 0f);
        }

        void UpdateAura()
        {
            if (stats.healAura <= 0f || Time.time < nextAura) return;
            nextAura = Time.time + 0.5f;
            GameManager gm = GameManager.I;
            if (gm == null) return;
            float r = ClassStats.BaseHealRadius * stats.healRadius;
            float amount = stats.healAura * 0.5f;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == this || s.team != team || !s.CanAct || s.health.Normalized >= 1f) continue;
                if (MathUtil.Flat(s.transform.position - transform.position).sqrMagnitude > r * r) continue;
                s.health.Heal(amount);
                DamageNumbers.ShowText(s.transform.position + Vector3.up * 2.3f, "+" + Mathf.RoundToInt(amount), DamageNumbers.Style.Heal, 0.9f);
            }
            if (health.Normalized < 1f) health.Heal(amount * 0.35f);
        }

        public void ApplyTeam()
        {
            health.team = team;
            holder.team = team;
            holder.ownerRoot = transform;
            if (targetable != null)
            {
                targetable.team = team;
                targetable.health = health;
                targetable.soldier = this;
            }
        }

        void Update()
        {
            // the view grows as he climbs and shrinks again on the way down, over about a second
            float floor = DestructibleTerrain.I != null ? DestructibleTerrain.I.transform.position.y : 0f;
            float wantView = IsAlive ? FogRules.HighGroundBonus * Mathf.Clamp01((transform.position.y - floor) / FogRules.HighGround) : 0f;
            heightView = Mathf.MoveTowards(heightView, wantView, Time.deltaTime * 0.6f);
            UpdateStealth();
            if (!IsAlive || InVehicle) return;
            if (Downed)
            {
                UpdateDowned();
                return;
            }
            visual.SetSpeed(motor.Speed01);
            float mul = holder.weapon != null ? holder.weapon.moveSpeedMul : 1f;
            if (stats.steadyHeavy && mul < 1f) mul = 1f;
            mul *= stats.speed * pace;
            if (Time.time < slowUntil) mul *= 0.88f;
            if (CarryingFlag) mul *= CtfMatch.I != null ? CtfMatch.I.carrierSpeed : 0.9f;
            motor.SpeedMul = mul;
            // healing by itself shows: green sparkles at the feet of the player and of everyone on his side
            if (health.Regenerating && Time.time >= nextRegenFx && OnPlayersSide)
            {
                nextRegenFx = Time.time + 0.55f;
                Vfx.Spawn(VfxId.Heal, transform.position + Vector3.up * 0.3f, Quaternion.identity, 0.6f);
            }
            UpdateLiquidDamage();
            UpdateAura();

            // a limited gun that ran dry: back to the starter gun
            if (holder.Reserve == 0 && !holder.Bursting) OutOfAmmo();
            if (HasSuper && SuperCharge < 1f) AddSuperCharge(Time.deltaTime / Mathf.Max(1f, GameManager.I.superChargeTime) * stats.bombCharge);

            Steps();
        }

        /// <summary>Speed on top of everything else: a teammate who was told to follow and has fallen behind runs faster.</summary>
        [NonSerialized] public float pace = 1f;

        bool wasInWater;

        /// <summary>Dust under running feet; in water rings and drops at the surface instead, and a splash when he goes in.</summary>
        void Steps()
        {
            bool wet = motor.InWater;
            // dust and splashes must not give away somebody who is not drawn (in tall grass, under the fog)
            if (HiddenFromPlayer)
            {
                wasInWater = wet;
                return;
            }
            if (wet && !wasInWater) Splash(motor.WaterDepth > 0.35f ? 1f : 0.7f);
            wasInWater = wet;
            if (wet)
            {
                if (motor.Speed01 < 0.08f || Time.time < nextStepDust) return;
                nextStepDust = Time.time + 0.3f;
                Vfx.Spawn(VfxId.WaterStep, AtSurface(), Quaternion.identity, Mathf.Lerp(0.8f, 1.25f, motor.WaterDepth / 0.7f));
                if (isPlayer) Sfx.Play(SfxId.Splash, transform.position, 0.25f, UnityEngine.Random.Range(1.15f, 1.4f));
                return;
            }
            if (!motor.Grounded || motor.Speed01 <= 0.6f || Time.time < nextStepDust) return;
            nextStepDust = Time.time + stepDustInterval;
            Vfx.Spawn(VfxId.DustStep, transform.position + Vector3.up * 0.05f, Quaternion.identity, 1f);
        }

        Vector3 AtSurface()
        {
            Vector3 p = transform.position;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.LiquidLevel + 0.04f;
            return p;
        }

        void Splash(float size)
        {
            Vfx.Spawn(VfxId.WaterSplash, AtSurface(), Quaternion.identity, size);
            Sfx.Play(SfxId.Splash, transform.position, 0.7f * size);
        }

        void UpdateStealth()
        {
            InCover = IsAlive && !InVehicle && GrassPatch.Covers(transform.position);
            // enemies hidden from the person playing are not drawn at all
            bool hide = false;
            if (InCover && !isPlayer)
            {
                Soldier viewer = GameManager.I != null ? GameManager.I.player : null;
                if (viewer != null && viewer != this) hide = !VisibleTo(viewer.team, viewer.transform.position);
            }
            // the fog of war covers everybody; enemies under it also lose their name bar and cannot be locked on to
            if (!hide && !isPlayer && FogRules.on && IsAlive)
            {
                Soldier viewer = GameManager.I != null ? GameManager.I.player : null;
                if (viewer != null && viewer.team != team) hide = FogOfWar.HiddenFromPlayer(transform.position);
            }
            HiddenFromPlayer = hide;
            visual.SetConcealed(hide);
            // in tall grass and not given away: his own side (and he himself) sees him see-through, so it is clear that he is hidden
            visual.SetGhost(!hide && Concealed && OnPlayersSide);
            if (teamLookFor != PlayersTeam)
            {
                teamLookFor = PlayersTeam;
                visual.SetTeamLook(OnPlayersSide, isPlayer);
            }
        }

        static int PlayersTeam
        {
            get
            {
                Soldier p = GameManager.I != null ? GameManager.I.player : null;
                return p != null ? p.team : Teams.Player;
            }
        }

        /// <summary>On the side of the person playing (he himself included).</summary>
        public bool OnPlayersSide { get { return team == PlayersTeam; } }
        int teamLookFor = int.MinValue;

        /// <summary>True while the person playing cannot see this soldier (enemy in tall grass or under the fog of war).</summary>
        public bool HiddenFromPlayer { get; private set; }

        /// <summary>How much farther than normal this soldier sees through the fog of war.</summary>
        /// <summary>
        /// How far he sees through the fog, as a multiple of the fog setting: his class, and the higher he stands the farther
        /// (on high ground half as far again; in between it grows with the height).
        /// </summary>
        public float FogViewMul { get { return stats.fogView * (1f + heightView); } }
        float heightView;
        /// <summary>How far his guns reach compared to flat ground: up to a fifth farther from high ground and watchtowers.</summary>
        public float RangeMul { get { return 1f + WeaponRules.HighGroundRange * Mathf.Clamp01(heightView / Mathf.Max(0.01f, FogRules.HighGroundBonus)); } }

        /// <summary>Lava burns; water only hurts in modes that say so (flood royale: it is the closing zone).</summary>
        void UpdateLiquidDamage()
        {
            if (!HoleRules.HasLiquid || Time.time < nextBurn) return;
            bool lava = HoleRules.mode == HoleMode.Lava;
            float perSecond = lava ? HoleRules.lavaDamagePerSecond : HoleRules.waterDamagePerSecond;
            if (perSecond <= 0f) return;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector3 p = transform.position;
            if (terrain == null || !terrain.InLiquid(p.x, p.z) || p.y > terrain.LiquidLevel + 0.35f) return;
            nextBurn = Time.time + 0.25f;
            DamageInfo burn = new DamageInfo();
            burn.amount = perSecond * 0.25f;
            burn.point = p;
            burn.team = Teams.Neutral;
            burn.explosive = true;
            health.TakeDamage(burn);
            if (lava) Vfx.Spawn(VfxId.LavaBurn, new Vector3(p.x, terrain.LiquidLevel + 0.1f, p.z), Quaternion.identity, 1f);
        }

        // ------------------------------------------------------------------ downed and revive

        /// <summary>Is anyone of his team still on his feet (besides him)?</summary>
        bool HasStandingTeammate()
        {
            GameManager gm = GameManager.I;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s != null && s != this && s.team == team && s.IsAlive && !s.Downed) return true;
            }
            return false;
        }

        /// <summary>Health.BeforeDeath: with the revive rule on, a killing hit puts him on the ground instead.</summary>
        bool TryGoDown(DamageInfo info)
        {
            if (!ReviveRules.on || Downed || dying || InVehicle || !HasStandingTeammate()) return false;
            Downed = true;
            motor.CancelRail();
            downedBy = info;
            BleedLeft = ReviveRules.bleedOut;
            ReviveProgress = 0f;
            health.Set(health.maxHealth * ReviveRules.DownedHealth);
            holder.CancelBurst();
            motor.SetMove(Vector3.zero);
            // bots leave a downed fighter alone, and the player's auto-aim prefers anyone still standing
            if (targetable != null) targetable.priority = 1;
            visual.SetDowned(true);
            // a medic on the ground heals nobody
            visual.SetAura(0f);
            // the burst that dropped him does not also finish him
            Shield(0.9f, false);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.1f, Quaternion.identity, 1f);
            Sfx.Play(SfxId.Death, transform.position, 0.6f, 1.3f);
            if (Hud.I != null)
            {
                Soldier player = GameManager.I != null ? GameManager.I.player : null;
                if (isPlayer) Hud.I.Toast("YOU ARE DOWN", new Color(1f, 0.45f, 0.35f));
                else if (player != null && player.team == team) Hud.I.Toast(displayName + " IS DOWN", new Color(1f, 0.8f, 0.35f));
            }
            return true;
        }

        /// <summary>Debug: put him on the ground right now (only works with the revive option on and a teammate standing).</summary>
        public bool KnockDown()
        {
            if (!IsAlive || Downed) return false;
            DamageInfo info = new DamageInfo();
            info.amount = 1f;
            info.point = Center;
            info.team = Teams.Neutral;
            return TryGoDown(info);
        }

        void UpdateDowned()
        {
            float dt = Time.deltaTime;
            motor.SpeedMul = ReviveRules.CrawlSpeed;
            visual.SetSpeed(0f);
            // no healing by itself while he is down
            health.HoldRegen();

            // teammates in the circle get him up; a medic does it twice as fast
            float help = 0f;
            GameManager gm = GameManager.I;
            float r2 = ReviveRules.Radius * ReviveRules.Radius;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == this || s.team != team || !s.CanAct) continue;
                if (MathUtil.Flat(s.transform.position - transform.position).sqrMagnitude > r2) continue;
                help += s.stats.healAura > 0f ? 2f : 1f;
            }
            if (help > 0f)
            {
                ReviveProgress += dt * Mathf.Min(help, 2.5f) / Mathf.Max(0.2f, ReviveRules.reviveTime);
            }
            else
            {
                ReviveProgress = Mathf.MoveTowards(ReviveProgress, 0f, dt * 0.4f);
                BleedLeft -= dt;
            }
            visual.SetRevive(ReviveProgress, help > 0f);
            // dragging himself along kicks up a little dust
            if (motor.Speed01 > 0.04f && Time.time >= nextCrawlDust)
            {
                nextCrawlDust = Time.time + 0.4f;
                Vfx.Spawn(VfxId.DustStep, transform.position + Vector3.up * 0.05f, Quaternion.identity, 0.8f);
            }

            if (ReviveProgress >= 1f) GetUp();
            else if (BleedLeft <= 0f) Finish();
        }

        void GetUp()
        {
            Downed = false;
            ReviveProgress = 0f;
            health.Set(health.maxHealth * ReviveRules.ReviveHealth);
            if (targetable != null) targetable.priority = 0;
            visual.SetDowned(false);
            RefreshAura();
            Shield(1.2f);
            Vfx.Spawn(VfxId.ReviveBurst, transform.position + Vector3.up * 0.2f, Quaternion.identity, 1.2f);
            Sfx.Play(SfxId.Revive, transform.position);
            DamageNumbers.ShowText(transform.position + Vector3.up * 2.4f, "REVIVED", DamageNumbers.Style.Heal, 1.2f);
            if (isPlayer && Hud.I != null) Hud.I.Toast("BACK ON YOUR FEET", new Color(0.5f, 1f, 0.55f));
        }

        /// <summary>The person playing does not want to wait: die now and respawn.</summary>
        public void GiveUp()
        {
            if (Downed && IsAlive) Finish();
        }

        /// <summary>Bled out or gave up: the kill goes to whoever put him down.</summary>
        void Finish()
        {
            DamageInfo info = downedBy;
            info.amount = health.maxHealth * 100f;
            info.point = transform.position;
            info.impulse = 0f;
            health.invulnerable = false;
            health.TakeDamage(info);
        }

        // ------------------------------------------------------------------ the bomb

        public void AddSuperCharge(float amount)
        {
            if (!HasSuper || amount <= 0f) return;
            bool was = SuperCharge >= 1f;
            SuperCharge = Mathf.Clamp01(SuperCharge + amount);
            if (!was && SuperCharge >= 1f && isPlayer) Sfx.Play(SfxId.Pickup, transform.position, 0.6f, 1.4f);
        }

        /// <summary>Throw the bomb at a spot on the ground. It digs: use it on walls, mounds and marked loot.</summary>
        public bool UseSuper(Vector3 target)
        {
            if (!SuperReady) return false;
            WeaponDefinition def = SuperWeapon;
            Vector3 flat = MathUtil.Flat(target - transform.position);
            if (flat.sqrMagnitude < 0.04f) flat = transform.forward;
            float dist = Mathf.Clamp(flat.magnitude, 2.5f, def.range);
            Vector3 dir = flat.normalized;
            motor.SnapFacing(dir);
            motor.Face(dir, 0.4f);
            Vector3 from = transform.position + Vector3.up * 1.5f + dir * 0.5f;
            Projectile.Launch(def, from, dir, transform, team, transform.position + dir * dist);
            SuperCharge = 0f;
            visual.Punch(0.3f);
            Reveal(1.2f);
            health.NotifyCombat();
            Sfx.Play(def.fireSfx, from, def.fireVolume, def.firePitch);
            return true;
        }

        // ------------------------------------------------------------------ weapons

        /// <summary>
        /// Start an attack along a direction (manual aim). Direction can include pitch; lobTarget matters for lobbed weapons only.
        /// The shot starts at the barrel and meets the aim line at full range, so it follows the aim indicator.
        /// </summary>
        public bool Fire(Vector3 direction, Vector3 lobTarget)
        {
            if (!CanAct || !holder.CanFire || direction.sqrMagnitude < 0.0001f) return false;
            PrepareShot(direction);
            return Launch(AimLineEnd(direction), lobTarget, null);
        }

        /// <summary>
        /// The aim moved while the trigger is held (automatic guns): the rounds still to come go along this direction instead.
        /// Call it every frame the aim is held; it also keeps the gun firing into its next bar.
        /// </summary>
        public void SteerFire(Vector3 direction, Vector3 lobTarget)
        {
            if (!CanAct || !holder.Bursting || direction.sqrMagnitude < 0.0001f) return;
            holder.SteerAt(AimLineEnd(direction), lobTarget);
        }

        /// <summary>
        /// The trigger is held on a target: starts shooting as soon as the gun is ready and keeps the running burst (or magazine) on him.
        /// Call it every frame; when the calls stop, so does the gun. True = it is firing.
        /// </summary>
        public bool TriggerAt(Targetable target)
        {
            if (target == null || !CanAct) return false;
            if (!holder.Bursting && !FireAtTarget(target)) return false;
            holder.Follow(target);
            return true;
        }

        /// <summary>The same along a direction.</summary>
        public bool TriggerAlong(Vector3 direction, Vector3 lobTarget)
        {
            if (!CanAct) return false;
            if (!holder.Bursting && !Fire(direction, lobTarget)) return false;
            SteerFire(direction, lobTarget);
            return true;
        }

        /// <summary>The far end of the aim line: a shot from the barrel (which is off to one side) meets the line there.</summary>
        Vector3 AimLineEnd(Vector3 direction)
        {
            Vector3 d = direction.normalized;
            float flat = Mathf.Max(0.2f, MathUtil.Flat(d).magnitude);
            Vector3 from = transform.position;
            from.y = holder.muzzle != null ? holder.muzzle.position.y : Center.y;
            return from + d * (holder.weapon.range / flat);
        }

        /// <summary>Start an attack at a world point (bots, shots at walls).</summary>
        public bool FireAt(Vector3 point, Vector3 lobTarget)
        {
            if (!CanAct || !holder.CanFire) return false;
            PrepareShot(point - transform.position);
            return Launch(point, lobTarget, null);
        }

        /// <summary>
        /// A bot's attack: aimed at <paramref name="point"/>, off by <paramref name="yawError"/> degrees, and the rounds that are still to
        /// come swing after the target, as fast as the bot's level allows.
        /// </summary>
        public bool FireBurstAt(Targetable target, Vector3 point, Vector3 lobTarget, float yawError)
        {
            if (target == null || !CanAct || !holder.CanFire) return false;
            holder.leadShare = BotRules.Lead;
            holder.followTurnLimit = BotRules.FollowTurn;
            holder.homingMul = 0.35f;
            PrepareShot(point - transform.position);
            if (!holder.TryFireAt(point, lobTarget, target, yawError)) return false;
            slowUntil = Time.time + 0.35f;
            health.NotifyCombat();
            Reveal(1.2f * stats.grassReveal);
            return true;
        }

        /// <summary>Start an attack on a target (auto-aim): the whole burst stays on it, every round aimed at where it is by then.</summary>
        public bool FireAtTarget(Targetable target)
        {
            if (target == null || !CanAct || !holder.CanFire) return false;
            Vector3 from = holder.muzzle != null ? holder.muzzle.position : Center;
            Vector3 point = holder.AimAt(target, from, holder.weapon);
            PrepareShot(point - transform.position);
            return Launch(point, target.Spot, target);
        }

        /// <summary>Turn to the shot and get the gun into its firing pose before anything leaves the barrel.</summary>
        void PrepareShot(Vector3 direction)
        {
            motor.SnapFacing(direction);
            motor.Face(direction, 0.5f);
            visual.PrepareShot(holder.weapon);
        }

        bool Launch(Vector3 point, Vector3 lobTarget, Targetable track)
        {
            if (!holder.TryFireAt(point, lobTarget, track)) return false;
            slowUntil = Time.time + 0.35f;
            health.NotifyCombat();
            Reveal(1.2f * stats.grassReveal);
            return true;
        }

        /// <summary><paramref name="reserve"/>: attacks the gun comes with; negative = full.</summary>
        public void GiveWeapon(WeaponDefinition def, int reserve = -1)
        {
            WeaponDefinition dropped;
            int droppedReserve;
            GiveWeapon(def, reserve, out dropped, out droppedReserve);
        }

        /// <summary>The same, and it says which gun had to go for it (null = none) and what was left in that one.</summary>
        public void GiveWeapon(WeaponDefinition def, int reserve, out WeaponDefinition dropped, out int droppedReserve)
        {
            dropped = null;
            droppedReserve = 0;
            if (def.consumable) holder.EquipConsumable(def, reserve);
            else holder.Take(def, reserve, out dropped, out droppedReserve);
            if (isPlayer && Hud.I != null) Hud.I.Toast(def.displayName.ToUpperInvariant() + "!", def.tierColor);
        }

        void OutOfAmmo()
        {
            // a thrown grenade gives the hands back to the gun from before
            if (holder.RestoreStash()) return;
            // the found gun is used up: back to the other gun he carries, else to the starter
            if (!holder.DrawOther())
            {
                WeaponDefinition fallback = StarterWeapon;
                if (fallback == null) return;
                holder.EquipUnlimited(fallback);
            }
            if (isPlayer && Hud.I != null) Hud.I.Toast("OUT OF AMMO", new Color(1f, 0.6f, 0.3f));
        }

        /// <summary>
        /// A round is about to leave: the gun points where it goes before it does. A small correction is turned smoothly,
        /// anything more is done at once (a new target in the middle of a burst, the next enemy while the button is held).
        /// </summary>
        void OnAiming(Vector3 dir)
        {
            Vector3 flat = MathUtil.Flat(dir);
            if (flat.sqrMagnitude < 0.0001f || !CanAct) return;
            if (Vector3.Angle(transform.forward, flat) > 5f) motor.SnapFacing(flat);
            motor.Face(flat, 0.5f);
        }

        void OnWeaponChanged(WeaponDefinition def)
        {
            visual.SetWeapon(def);
            // shots leave from the end of the barrel of whatever is in the hand
            holder.muzzle = visual.CurrentMuzzle != null ? visual.CurrentMuzzle : fallbackMuzzle;
        }

        void OnShot(WeaponDefinition def, Vector3 dir)
        {
            visual.Shoot(def);
            motor.Face(dir, 0.5f);
            Reveal(1.2f * stats.grassReveal);
            health.NotifyCombat();
            // a stream or a magazine keeps him busy for as long as it lasts
            if (def.automatic || holder.UsesMagazine) slowUntil = Mathf.Max(slowUntil, Time.time + 0.3f);
            Vector3 muzzle = holder.muzzle != null ? holder.muzzle.position : Center;
            Quaternion look = Quaternion.LookRotation(dir);
            Vfx.Spawn(def.muzzleVfx, muzzle, look, def.muzzleScale);
            if (def.muzzleVfx != VfxId.None) Vfx.Spawn(VfxId.MuzzleFlash, muzzle, look, def.muzzleScale);
            if (def.muzzleExtraVfx != VfxId.None) Vfx.Spawn(def.muzzleExtraVfx, muzzle + dir * 0.25f, look, def.muzzleExtraScale);
            if (def.casingVfx != VfxId.None)
            {
                // thrown out to the right of the gun, a little up
                Vector3 side = Vector3.Cross(Vector3.up, MathUtil.Flat(dir).normalized);
                Vfx.Spawn(def.casingVfx, muzzle - dir * 0.55f, Quaternion.LookRotation(side + Vector3.up * 0.9f), 1f);
            }
            if (def.backBlastVfx != VfxId.None)
                Vfx.Spawn(def.backBlastVfx, muzzle - dir * 2.6f, Quaternion.LookRotation(-dir), 1f);
            if (def.muzzleLight > 0f)
                GameFeel.Flash(muzzle, new Color(1f, 0.82f, 0.45f), def.muzzleLight, 4.5f, 0.07f);
            Sfx.Play(def.fireSfx, muzzle, def.fireVolume, def.firePitch);
            // a magazine fires round after round: with the full push of every one of them he would slide across the map
            motor.AddKnockback(-MathUtil.Flat(dir).normalized * (def.recoil * (holder.UsesMagazine ? 0.25f : 1f)));
            // a big gun shoves the whole soldier: he leans into it and kicks up dust
            if (def.recoil >= 1.5f)
            {
                visual.Punch(-0.12f - def.recoil * 0.03f);
                Vfx.Spawn(VfxId.DustStep, transform.position + Vector3.up * 0.05f, Quaternion.identity, 1.5f);
            }
            if (isPlayer)
            {
                GameCamera.Kick(-dir, def.cameraKick);
                GameCamera.Shake(def.cameraShake);
                // the view widens for a blink with the heavy ones
                if (def.cameraKick >= 0.3f) GameCamera.FovPunch(def.cameraKick * 1.8f);
            }
        }

        // ------------------------------------------------------------------ damage

        void OnDamaged(DamageInfo info)
        {
            if (info.source != null)
            {
                Soldier attacker = info.source.GetComponent<Soldier>();
                if (attacker != null)
                {
                    LastAttacker = attacker;
                    if (attacker != this) LastHurt = Time.time;
                    // hurting enemies charges the attacker's bomb
                    if (attacker != this && attacker.team != team && GameManager.I != null)
                        attacker.AddSuperCharge(info.amount * GameManager.I.superChargePerDamage * attacker.stats.bombCharge);
                }
            }
            float strength = Mathf.Clamp(info.amount / 250f, 0.5f, 2f);
            Reveal(0.7f);
            visual.Hit(strength);
            motor.AddKnockback(info.direction * (info.impulse * stats.knockback));
            // a heavy round stops him in his tracks for a moment
            if (info.impulse >= 4f) slowUntil = Mathf.Max(slowUntil, Time.time + 0.45f);
            bool killed = health.Current <= 0f;
            // the vest took most of it: the number is blue, and it sounds like metal
            bool stopped = info.absorbed > info.amount;
            if (stopped)
            {
                DamageNumbers.Hit(transform, 2.3f, info.amount + info.absorbed, DamageNumbers.Style.Armor, false, info.crit);
                Vfx.Spawn(VfxId.Sparks, info.point, Quaternion.identity, 0.6f);
                Sfx.Play(SfxId.ImpactHard, transform.position, 0.7f, 1.25f);
                if (isPlayer) GameCamera.ShakeHurt((info.amount + info.absorbed) * 0.6f);
                return;
            }
            if (isPlayer)
            {
                DamageNumbers.Hit(transform, 2.3f, info.amount, DamageNumbers.Style.PlayerHurt, killed, info.crit);
                GameCamera.ShakeHurt(info.amount);
                if (Hud.I != null) Hud.I.HurtFlash(Mathf.Clamp01(info.amount / 600f));
            }
            else
            {
                DamageNumbers.Hit(transform, 2.3f, info.amount, info.explosive ? DamageNumbers.Style.Explosive : DamageNumbers.Style.Normal, killed, info.crit);
            }
            Sfx.Play(SfxId.HitBody, transform.position, 0.8f);
        }

        // ------------------------------------------------------------------ armor

        /// <summary>Health.Armor: a helmet takes a share off every hit, then the vest takes what is left until it is worn out.</summary>
        DamageInfo WearArmor(DamageInfo info)
        {
            // the storm, water and lava go around it
            if (info.pure) return info;
            if (!isPlayer && GameMode.I != null && GameMode.I.BotAgainstBot < 1f)
            {
                Soldier by = GameManager.Killer(info);
                if (by != null && by != this && !by.isPlayer) info.amount *= GameMode.I.BotAgainstBot;
            }
            if (HelmetLevel == 0 && Armor <= 0f) return info;
            info.amount *= 1f - GearRules.HelmetCut(HelmetLevel);
            if (Armor <= 0f) return info;
            info.absorbed = Mathf.Min(Armor, info.amount);
            info.amount -= info.absorbed;
            Armor -= info.absorbed;
            if (Armor > 0.5f) return info;
            Armor = 0f;
            VestLevel = 0;
            visual.SetGear(VestLevel, HelmetLevel);
            Vfx.Spawn(VfxId.MetalBurst, Center, Quaternion.identity, 0.7f);
            Sfx.Play(SfxId.EnterVehicle, transform.position, 0.9f, 1.7f);
            DamageNumbers.ShowText(transform.position + Vector3.up * 2.6f, "VEST BROKEN", DamageNumbers.Style.Armor, 0.9f);
            return info;
        }

        /// <summary>Would this piece be better than what he wears? <paramref name="points"/>: what is left of a used vest (negative = new).</summary>
        public bool GearImproves(GearKind kind, int level, float points)
        {
            if (kind == GearKind.Helmet) return level > HelmetLevel;
            float fresh = points >= 0f ? points : GearRules.VestPoints(level);
            return fresh > Armor + 25f;
        }

        public void Wear(GearKind kind, int level, float points)
        {
            level = Mathf.Clamp(level, 0, 3);
            if (kind == GearKind.Helmet) HelmetLevel = level;
            else
            {
                VestLevel = level;
                Armor = points >= 0f ? Mathf.Min(points, GearRules.VestPoints(level)) : GearRules.VestPoints(level);
            }
            visual.SetGear(VestLevel, HelmetLevel);
            visual.Punch(0.25f);
            if (isPlayer && Hud.I != null) Hud.I.Toast(GearRules.Name(kind, level) + "!", GearRules.ColorOf(level));
        }

        public void ClearGear()
        {
            VestLevel = HelmetLevel = 0;
            Armor = 0f;
            visual.SetGear(0, 0);
        }

        void OnDied(DamageInfo info)
        {
            if (dying) return;
            dying = true;
            bool wasDown = Downed;
            if (Downed)
            {
                Downed = false;
                visual.HideRevive();
            }
            holder.CancelBurst();
            holder.enabled = false;
            motor.CancelRail();
            // running speed, whatever the last hits did to him, and the push of the one that killed him
            Vector3 thrown = motor.Velocity * 0.8f + motor.Push * 0.4f + ThrownBy(info, wasDown);
            // whatever comes together, he lands a few meters away, not across the map
            thrown = Vector3.ClampMagnitude(MathUtil.Flat(thrown), 5.4f) + Vector3.up * Mathf.Min(thrown.y, 5f);
            motor.SetMove(Vector3.zero);
            if (targetable != null) targetable.enabled = false;
            // and a gold star pops where he stood, in front of him as the camera sees it
            if (!HiddenFromPlayer)
            {
                Vector3 burst = Center;
                if (GameCamera.I != null) burst += (GameCamera.I.transform.position - burst).normalized * 1.1f;
                Vfx.Spawn(VfxId.KillBurst, burst, Quaternion.identity, 1f);
                visual.FlashLong(0.1f);
            }
            // a gun that is left behind on the ground is not in his hand anymore
            Ragdoll body = visual.Collapse(thrown, !LeavesGun);
            if (body != null)
            {
                // from here on only the body is there: nobody bumps into a soldier who is not drawn
                motor.Stop();
                motor.Controller.enabled = false;
                motor.enabled = false;
                Sfx.Play(SfxId.Death, Center);
                if (isPlayer && GameCamera.I != null) GameCamera.I.SetTarget(body.Center, false);
            }
            else
            {
                motor.AddKnockback(info.direction * (8f + info.impulse) + Vector3.up * 5.5f);
                visual.Die(wasDown);
                StartCoroutine(DeathRoutine());
            }
            if (Died != null) Died(this, info);
        }

        /// <summary>How the killing hit throws a body, in m/s: bullets push it over, a blast sends it flying.</summary>
        static Vector3 ThrownBy(DamageInfo info, bool wasDown)
        {
            Vector3 way = MathUtil.Flat(info.direction);
            way = way.sqrMagnitude > 0.0001f ? way.normalized : Vector3.zero;
            if (info.explosive) return way * (2.6f + info.impulse * 0.24f) + Vector3.up * (3.6f + info.impulse * 0.16f);
            if (wasDown) return way * 1.5f + Vector3.up * 0.8f;
            return way * (3f + info.impulse * 0.55f) + Vector3.up * (2.2f + info.impulse * 0.12f);
        }

        /// <summary>A bot that dies leaves a found gun (tier 2 and up) on the ground, with what was left in it.</summary>
        public bool LeavesGun
        {
            get
            {
                WeaponDefinition w = holder.weapon;
                if (GameMode.I != null && !GameMode.I.DropsGuns) return false;
                // battle royale: a rifle is a find, too
                bool worth = w != null && (w.tier >= 2 || (GameMode.I != null && GameMode.I.LootRange > 0f && !holder.Unlimited));
                return !isPlayer && worth && !w.consumable && holder.Reserve != 0;
            }
        }

        IEnumerator DeathRoutine()
        {
            yield return new WaitForSeconds(0.5f);
            Vector3 p = transform.position + Vector3.up * 0.6f;
            Vfx.Spawn(VfxId.DeathPoof, p, Quaternion.identity, 1f);
            Sfx.Play(SfxId.Death, p);
            visual.SetVisible(false);
            motor.Stop();
            motor.Controller.enabled = false;
            motor.enabled = false;
        }

        // ------------------------------------------------------------------ lifecycle

        public void Respawn(Vector3 position, Quaternion rotation, WeaponDefinition weapon, float protectSeconds)
        {
            StopAllCoroutines();
            dying = false;
            InVehicle = false;
            Downed = false;
            ReviveProgress = 0f;
            if (targetable != null) targetable.priority = 0;
            visual.HideRevive();
            LastAttacker = null;
            revealedUntil = 0f;
            wasInWater = false;
            // dying is no way to a new grenade: he comes back with what he had, and at least a head start
            float head = GameManager.I != null ? GameManager.I.superStartCharge : 0f;
            SuperCharge = head > 0f ? Mathf.Clamp(SuperCharge, Mathf.Min(head, 0.35f), 1f) : 0f;
            LastHurt = -99f;
            ClearGear();
            gameObject.SetActive(true);
            motor.enabled = true;
            motor.Controller.enabled = true;
            motor.Teleport(position);
            transform.rotation = rotation;
            holder.enabled = true;
            health.ResetHealth();
            if (targetable != null) targetable.enabled = true;
            visual.ResetVisual();
            // back with one gun: what he found stays where he fell
            holder.ClearOther();
            // a soldier with a class always comes back with his class gun
            if (weapon != null && soldierClass == null) holder.Equip(weapon);
            else
            {
                WeaponDefinition own = StarterWeapon;
                if (own != null) holder.EquipUnlimited(own);
            }
            Vfx.Spawn(VfxId.Respawn, position + Vector3.up * 0.2f, Quaternion.identity, 1f);
            Sfx.Play(SfxId.Respawn, position);
            if (protectSeconds > 0f) StartCoroutine(Protect(protectSeconds));
            if (Respawned != null) Respawned(this);
        }

        /// <summary>Cannot be hurt for a moment (jumping out of the helicopter, going down, getting back up). <paramref name="blink"/>: flicker like after a respawn.</summary>
        public void Shield(float seconds, bool blink = true)
        {
            if (seconds > 0f && isActiveAndEnabled) StartCoroutine(Protect(seconds, blink));
        }

        void OnLanded(float fallSpeed)
        {
            if (!IsAlive || InVehicle) return;
            float k = Mathf.Clamp01((fallSpeed - 6f) / 10f);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.1f, Quaternion.identity, 0.9f + k * 0.6f);
            Sfx.Play(SfxId.ImpactDirt, transform.position, 1f, 0.7f);
            visual.Punch(-0.3f - k * 0.25f);
            slowUntil = Time.time + 0.3f;
            if (isPlayer) GameCamera.Shake(0.12f + k * 0.15f);
        }

        IEnumerator Protect(float seconds, bool blink = true)
        {
            health.invulnerable = true;
            if (blink) visual.Blink(seconds);
            yield return new WaitForSeconds(seconds);
            health.invulnerable = false;
        }

        /// <summary>Hide inside a vehicle / come back out.</summary>
        public void SetInVehicle(bool inside, Vector3 exitPosition)
        {
            InVehicle = inside;
            if (inside)
            {
                holder.CancelBurst();
                motor.Stop();
                motor.Controller.enabled = false;
                motor.enabled = false;
                if (targetable != null) targetable.enabled = false;
                visual.SetVisible(false);
            }
            else
            {
                motor.enabled = true;
                motor.Controller.enabled = true;
                motor.Teleport(exitPosition);
                if (targetable != null) targetable.enabled = health.IsAlive;
                visual.SetVisible(true);
                visual.Punch(0.3f);
            }
        }
    }
}
