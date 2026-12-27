using System;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Owns the current weapon, its ammo and the firing routine. Used by soldiers and by the vehicles.
    /// Ammo comes in two kinds. Bars: one attack = one bar = a whole burst, bars come back one at a time.
    /// Magazine (the player's bullet guns, when his control scheme says so): the gun fires round after round for as long as the
    /// trigger is held, and the magazine is changed as a whole.
    /// A holder with <see cref="twoGuns"/> (the person playing) carries a second gun on the back and can swap the two:
    /// his own gun, which never runs dry, and one found gun. The gun on the back keeps its ammo and goes on reloading.
    /// </summary>
    public class WeaponHolder : MonoBehaviour
    {
        public WeaponDefinition weapon;
        [Tooltip("Where projectiles leave from.")]
        public Transform muzzle;
        [Tooltip("Root of whoever is shooting; its colliders are ignored by its own projectiles.")]
        public Transform ownerRoot;
        public int team = Teams.Neutral;
        [Tooltip("A half-empty magazine is changed after this many seconds without a shot.")]
        public float idleReload = 1.6f;
        [Tooltip("Seconds between swapping guns and the first shot with the new one.")]
        public float drawTime = 0.22f;

        /// <summary>Carries a second gun on the back (set for the person playing).</summary>
        [System.NonSerialized] public bool twoGuns;

        /// <summary>Reload speed multiplier of whoever holds the gun (class and upgrades).</summary>
        [System.NonSerialized] public float reloadMul = 1f;
        /// <summary>Extra ammo bars on top of the gun's own (class and upgrades). A magazine grows by the same share.</summary>
        [System.NonSerialized] public int extraBars;
        /// <summary>Degrees of spread on top of the gun's own (shooting while running).</summary>
        [System.NonSerialized] public float spreadAdd;
        /// <summary>How much of the gun's homing the rounds get (1 = all of it).</summary>
        [System.NonSerialized] public float homingMul = 1f;
        /// <summary>Aim ahead of a moving target by the time the round needs to get there (the player's auto-aim).</summary>
        [System.NonSerialized] public bool leadTargets;
        /// <summary>How much of that way it aims ahead (1 = all of it; a bot less).</summary>
        [System.NonSerialized] public float leadShare = 1f;
        /// <summary>
        /// Above 0: a burst that follows a target swings after it no faster than this (degrees per second),
        /// whatever the gun itself allows. Bots use it, so strafing still gets you out of their fire.
        /// </summary>
        [System.NonSerialized] public float followTurnLimit;

        // ------------------------------------------------------------------ ammo, as others see it

        /// <summary>Loaded ammo bars.</summary>
        public int Ammo { get; private set; }
        /// <summary>Rounds in the magazine (only counts while <see cref="UsesMagazine"/>).</summary>
        public int Rounds { get; private set; }
        /// <summary>Attacks left in total, loaded ammo included. -1 = unlimited.</summary>
        public int Reserve { get; private set; }
        public bool Unlimited { get { return Reserve < 0; } }
        /// <summary>The attacks left in this gun go down and mean something: limited ammo is on, or it is a one-time item.</summary>
        public bool RunsDry { get { return Reserve >= 0 && (WeaponRules.limitedAmmo || HoldingConsumable); } }
        /// <summary>0..1 progress of the bar or the magazine being reloaded.</summary>
        public float ReloadProgress { get; private set; }
        /// <summary>The magazine is being changed.</summary>
        public bool Reloading { get; private set; }
        public float LastShotTime { get; private set; }

        /// <summary>This gun fires from a magazine right now instead of from ammo bars.</summary>
        public bool UsesMagazine { get { return IsMagazineGun(weapon); } }
        /// <summary>Ammo bars this gun has in these hands. A magazine is drawn as this many segments.</summary>
        public int MaxBars { get { return BarsOf(weapon); } }
        /// <summary>Rounds a full magazine has in these hands.</summary>
        public int MagazineMax { get { return MagazineOf(weapon); } }

        bool IsMagazineGun(WeaponDefinition def)
        {
            return magazineMode && def != null && def.kind == FireKind.Bullet && def.magazineSize > 0 && !def.consumable;
        }

        int BarsOf(WeaponDefinition def)
        {
            return def == null ? 0 : def.ammoMax + Mathf.Max(0, extraBars);
        }

        int MagazineOf(WeaponDefinition def)
        {
            return def == null ? 0 : Mathf.RoundToInt(def.magazineSize * (1f + Mathf.Max(0, extraBars) / (float)Mathf.Max(1, def.ammoMax)));
        }
        /// <summary>How many bars (or rounds) can be loaded right now: a full gun, or less when the reserve is nearly gone.</summary>
        public int LoadedMax
        {
            get
            {
                if (weapon == null) return 0;
                if (UsesMagazine) return Reserve < 0 ? MagazineMax : Mathf.Min(MagazineMax, Reserve * RoundsPerAttack - spentOfAttack);
                return Reserve < 0 ? MaxBars : Mathf.Min(MaxBars, Reserve);
            }
        }
        /// <summary>There is something to shoot with (it may still be in the middle of a burst or a pause).</summary>
        public bool HasAmmo { get { return UsesMagazine ? Rounds >= 1 && !(Reloading && !CanBreakReload) : Ammo >= 1; } }
        /// <summary>Seconds until the bar or the magazine being reloaded is ready (0 when nothing is reloading).</summary>
        public float ReloadRemaining
        {
            get
            {
                if (weapon == null) return 0f;
                if (UsesMagazine) return Reloading ? (1f - ReloadProgress) * weapon.magazineReload / Mathf.Max(0.05f, reloadMul) : 0f;
                return Ammo < LoadedMax ? (1f - ReloadProgress) * weapon.reloadTime / Mathf.Max(0.05f, reloadMul) : 0f;
            }
        }

        /// <summary>How full segment <paramref name="i"/> of the ammo display is (0..1), for both kinds of ammo.</summary>
        public float BarFill(int i)
        {
            if (weapon == null) return 0f;
            if (UsesMagazine)
            {
                float full = Reloading ? ReloadProgress : Rounds / (float)Mathf.Max(1, MagazineMax);
                return Mathf.Clamp01(full * MaxBars - i);
            }
            if (i < Ammo) return 1f;
            if (i > Ammo) return 0f;
            // an automatic gun in mid-stream: the bar it is working through empties as it fires
            return Bursting && burstDef != null && burstDef.automatic ? BarLeft : ReloadProgress;
        }

        /// <summary>An attack is running: rounds of it are still to come.</summary>
        public bool Bursting { get { return roundsLeft > 0; } }
        /// <summary>Automatic gun in mid-stream: how much of the bar it is working through is left (1 = just started, 0 = not firing).</summary>
        public float BarLeft { get { return Bursting && burstDef != null ? roundsLeft / (float)Mathf.Max(1, burstDef.burstCount) : 0f; } }
        /// <summary>The target the burst in progress stays on (null when it is not following one).</summary>
        public Targetable Following { get { return Bursting && follow != null && follow.IsValid ? follow : null; } }
        /// <summary>Seconds until the burst and the pause after it are over (ammo is not counted).</summary>
        public float BusyFor
        {
            get
            {
                if (!Bursting || burstDef == null) return Mathf.Max(0f, nextFireTime - Time.time);
                float step = magazineBurst ? 0f : burstDef.burstInterval;
                return Mathf.Max(0f, nextRoundTime - Time.time) + Mathf.Max(0, roundsLeft - 1) * step + (magazineBurst ? 0f : burstDef.cooldown);
            }
        }
        /// <summary>Degrees between the outermost shots right now.</summary>
        public float Spread { get { return weapon != null ? weapon.spreadDeg + spreadAdd : 0f; } }

        public event Action<WeaponDefinition> WeaponChanged;
        /// <summary>Raised for every shot of a burst: weapon, direction.</summary>
        public event Action<WeaponDefinition, Vector3> Shot;
        /// <summary>
        /// Raised right before a round leaves, with the direction it will take: whoever holds the gun turns it that way now,
        /// so no bullet ever comes out of a barrel that points somewhere else.
        /// </summary>
        public event Action<Vector3> Aiming;
        /// <summary>Raised when the last attack of a limited gun has been fired.</summary>
        public event Action<WeaponDefinition> Emptied;

        float nextFireTime;
        bool magazineMode;
        // rounds fired since the reserve last went down by one attack
        int spentOfAttack;
        // the burst in progress
        WeaponDefinition burstDef;
        bool magazineBurst;
        int roundsLeft;
        float nextRoundTime;
        Vector3 burstDir, burstLob, burstPoint;
        bool burstAimed;
        // live aim of the rounds still to come: a target to stay on, or a point the owner keeps moving
        Targetable follow;
        float followYaw;
        bool steering;
        Vector3 steerPoint, steerLob;
        float steerUntil, sustainUntil;
        // the last round, to limit how fast the stream swings
        Vector3 lastFlat;
        float lastRoundTime = -99f;
        // the gun that was in the hands before a one-time item (hand grenade) was picked up
        WeaponDefinition stashWeapon;
        int stashReserve, stashAmmo;

        /// <summary>A gun that is carried but not in the hands, with the ammo it had when it was put away.</summary>
        struct Stowed
        {
            public WeaponDefinition weapon;
            public int reserve, ammo, rounds, spent;
            public float progress, since;
            public bool reloading;
        }
        Stowed other;

        // ------------------------------------------------------------------ the gun on the back, as others see it

        public bool HasOther { get { return other.weapon != null; } }
        public WeaponDefinition OtherWeapon { get { return other.weapon; } }
        /// <summary>Attacks left in the gun on the back. -1 = unlimited.</summary>
        public int OtherReserve { get { return other.weapon != null ? other.reserve : 0; } }
        public int OtherMaxBars { get { return BarsOf(other.weapon); } }
        /// <summary>How full segment <paramref name="i"/> of the ammo display of the gun on the back is (0..1).</summary>
        public float OtherBarFill(int i)
        {
            if (other.weapon == null) return 0f;
            if (IsMagazineGun(other.weapon))
            {
                float full = other.reloading ? other.progress : other.rounds / (float)Mathf.Max(1, MagazineOf(other.weapon));
                return Mathf.Clamp01(full * BarsOf(other.weapon) - i);
            }
            if (i < other.ammo) return 1f;
            return i == other.ammo ? other.progress : 0f;
        }

        /// <summary>Holding a one-time item right now.</summary>
        public bool HoldingConsumable { get { return weapon != null && weapon.consumable; } }

        int RoundsPerAttack { get { return weapon != null ? Mathf.Max(1, weapon.burstCount) : 1; } }
        /// <summary>A magazine that is still at least half full can be used although it is being changed.</summary>
        bool CanBreakReload { get { return Rounds * 2 >= MagazineMax; } }
        /// <summary>How long the trigger counts as held after it was last reported. A magazine has to stop at once, a bar only has to run on.</summary>
        float Hold { get { return magazineBurst ? Mathf.Max(0.05f, Time.deltaTime * 1.5f) : 0.15f; } }

        void Awake()
        {
            if (ownerRoot == null) ownerRoot = transform;
            LastShotTime = -99f;
        }

        void OnDisable()
        {
            StopBurst();
        }

        void StopBurst()
        {
            roundsLeft = 0;
            burstDef = null;
            magazineBurst = false;
            follow = null;
            steering = false;
        }

        void FillUp()
        {
            Ammo = weapon == null ? 0 : (Reserve < 0 ? MaxBars : Mathf.Min(MaxBars, Reserve));
            Rounds = UsesMagazine ? Mathf.Max(0, LoadedMax) : 0;
            ReloadProgress = 0f;
            Reloading = false;
        }

        /// <summary>Bars or magazine for bullet guns. Switching fills the gun up.</summary>
        public void SetMagazineMode(bool on)
        {
            if (magazineMode == on) return;
            magazineMode = on;
            StopBurst();
            spentOfAttack = 0;
            FillUp();
            if (other.weapon != null) other = Full(other.weapon, other.reserve);
        }

        // ------------------------------------------------------------------ two guns

        /// <summary>A gun for the back, fully loaded.</summary>
        Stowed Full(WeaponDefinition def, int reserve)
        {
            Stowed s = new Stowed();
            s.weapon = def;
            s.reserve = reserve;
            s.ammo = reserve < 0 ? BarsOf(def) : Mathf.Min(BarsOf(def), reserve);
            s.rounds = IsMagazineGun(def) ? (reserve < 0 ? MagazineOf(def) : Mathf.Min(MagazineOf(def), reserve * Mathf.Max(1, def.burstCount))) : 0;
            s.since = Time.time;
            return s;
        }

        /// <summary>The gun in the hands, as it goes on the back.</summary>
        Stowed Stow()
        {
            Stowed s = new Stowed();
            s.weapon = weapon;
            s.reserve = Reserve;
            s.ammo = Ammo;
            s.rounds = Rounds;
            s.spent = spentOfAttack;
            s.progress = ReloadProgress;
            s.reloading = Reloading;
            s.since = Time.time;
            return s;
        }

        /// <summary>The gun on the back goes on reloading while it is there.</summary>
        void Settle(ref Stowed s)
        {
            if (s.weapon == null) return;
            float elapsed = Mathf.Max(0f, Time.time - s.since) * Mathf.Max(0.05f, reloadMul);
            s.since = Time.time;
            if (IsMagazineGun(s.weapon))
            {
                int full = s.reserve < 0 ? MagazineOf(s.weapon) : Mathf.Min(MagazineOf(s.weapon), s.reserve * Mathf.Max(1, s.weapon.burstCount) - s.spent);
                full = Mathf.Max(0, full);
                if (s.rounds >= full)
                {
                    s.rounds = full;
                    s.progress = 0f;
                    s.reloading = false;
                    return;
                }
                s.reloading = true;
                s.progress += elapsed / Mathf.Max(0.05f, s.weapon.magazineReload);
                if (s.progress < 1f) return;
                s.rounds = full;
                s.progress = 0f;
                s.reloading = false;
                return;
            }
            int bars = Mathf.Max(0, s.reserve < 0 ? BarsOf(s.weapon) : Mathf.Min(BarsOf(s.weapon), s.reserve));
            if (s.ammo >= bars)
            {
                s.ammo = bars;
                s.progress = 0f;
                return;
            }
            s.progress += elapsed / Mathf.Max(0.05f, s.weapon.reloadTime);
            while (s.progress >= 1f && s.ammo < bars)
            {
                s.progress -= 1f;
                s.ammo++;
            }
            if (s.ammo >= bars) s.progress = 0f;
        }

        /// <summary>Put a stowed gun into the hands as it is.</summary>
        void Draw(Stowed s)
        {
            StopBurst();
            weapon = s.weapon;
            Reserve = s.reserve;
            Ammo = s.ammo;
            Rounds = s.rounds;
            spentOfAttack = s.spent;
            ReloadProgress = s.progress;
            Reloading = s.reloading;
            nextFireTime = Time.time + drawTime;
            if (WeaponChanged != null) WeaponChanged(weapon);
        }

        /// <summary>Swap the gun in the hands with the one on the back. False = there is no second gun, or the hands hold a one-time item.</summary>
        public bool SwapWeapons()
        {
            if (other.weapon == null || weapon == null || HoldingConsumable) return false;
            Stowed mine = Stow();
            Stowed take = other;
            Settle(ref take);
            other = mine;
            Draw(take);
            return true;
        }

        /// <summary>
        /// Take a found gun. With two guns he keeps his own (the one that never runs dry) and one found gun: the new one comes into
        /// the hands, his own goes on the back, and a found gun he already carried is given up.
        /// <paramref name="dropped"/>: the gun that had to go (null = none), with <paramref name="droppedReserve"/> attacks left in it.
        /// </summary>
        public void Take(WeaponDefinition def, int reserve, out WeaponDefinition dropped, out int droppedReserve)
        {
            dropped = null;
            droppedReserve = 0;
            if (!twoGuns || weapon == null || HoldingConsumable)
            {
                dropped = weapon;
                droppedReserve = Reserve;
                Equip(def, reserve);
                return;
            }
            if (other.weapon == null)
            {
                // the back is free: his gun goes there
                other = Stow();
            }
            else if (!Unlimited)
            {
                // the hands hold a found gun: that is the one the new gun replaces
                dropped = weapon;
                droppedReserve = Reserve;
            }
            else if (other.reserve >= 0)
            {
                // his own gun is in the hands and a found one on the back: the found one goes, his own moves to the back
                dropped = other.weapon;
                droppedReserve = other.reserve;
                other = Stow();
            }
            Equip(def, reserve);
        }

        /// <summary>The found gun he carries, in the hands or on the back (null = none).</summary>
        public WeaponDefinition FoundGun
        {
            get
            {
                if (weapon != null && !Unlimited && !weapon.consumable) return weapon;
                if (HoldingConsumable && stashWeapon != null && stashReserve >= 0) return stashWeapon;
                return other.weapon != null && other.reserve >= 0 ? other.weapon : null;
            }
        }

        /// <summary>Does he carry this gun, in the hands or on the back?</summary>
        public bool Carries(WeaponDefinition def)
        {
            return def != null && (weapon == def || other.weapon == def || stashWeapon == def);
        }

        /// <summary>There is room for one more gun without giving one up.</summary>
        public bool HasFreeSlot { get { return twoGuns && weapon != null && other.weapon == null && Unlimited; } }

        /// <summary>
        /// His own gun changed (class, start-gun rule): replace whichever of the two never runs dry, wherever it is.
        /// Without one, the new gun goes into the hands.
        /// </summary>
        public void SetOwnGun(WeaponDefinition def)
        {
            if (def == null) return;
            if (other.weapon != null && other.reserve < 0 && !(weapon != null && Unlimited))
            {
                if (other.weapon != def) other = Full(def, -1);
                return;
            }
            if (weapon == def && Unlimited) return;
            EquipUnlimited(def);
        }

        /// <summary>Forget the gun on the back (respawn).</summary>
        public void ClearOther()
        {
            other = new Stowed();
        }

        /// <summary>The gun in the hands is used up: take the one from the back. False = there is none.</summary>
        public bool DrawOther()
        {
            if (other.weapon == null) return false;
            Stowed take = other;
            Settle(ref take);
            other = new Stowed();
            Draw(take);
            return true;
        }

        /// <summary>Put a gun in. <paramref name="reserve"/>: attacks it comes with; negative = the gun's full reserve.</summary>
        public void Equip(WeaponDefinition def, int reserve = -1)
        {
            StopBurst();
            stashWeapon = null;
            weapon = def;
            if (def == null || def.reserveShots <= 0) Reserve = -1;
            else Reserve = reserve >= 0 ? Mathf.Min(reserve, def.reserveShots) : def.reserveShots;
            spentOfAttack = 0;
            FillUp();
            nextFireTime = Time.time + 0.15f;
            if (WeaponChanged != null) WeaponChanged(def);
        }

        /// <summary>Put a one-time item in the hands and remember the gun that was there, with its ammo.</summary>
        public void EquipConsumable(WeaponDefinition def, int uses)
        {
            WeaponDefinition keep = weapon != null && !weapon.consumable ? weapon : stashWeapon;
            int keepReserve = weapon != null && !weapon.consumable ? Reserve : stashReserve;
            int keepAmmo = weapon != null && !weapon.consumable ? Ammo : stashAmmo;
            Equip(def, uses);
            stashWeapon = keep;
            stashReserve = keepReserve;
            stashAmmo = keepAmmo;
        }

        /// <summary>The one-time item is used up: back to the gun from before. False when there was none.</summary>
        public bool RestoreStash()
        {
            if (stashWeapon == null) return false;
            WeaponDefinition w = stashWeapon;
            int reserve = stashReserve, loaded = stashAmmo;
            Equip(w, reserve);
            if (reserve < 0)
            {
                Reserve = -1;
                FillUp();
            }
            if (!UsesMagazine) Ammo = Mathf.Clamp(loaded, 0, LoadedMax);
            nextFireTime = Time.time + 0.25f;
            return true;
        }

        /// <summary>Put a gun in that never runs dry, whatever its normal reserve is (a soldier's own class gun).</summary>
        public void EquipUnlimited(WeaponDefinition def)
        {
            Equip(def);
            Reserve = -1;
            FillUp();
        }

        /// <summary>Abort a burst in progress (owner died, entered a vehicle...).</summary>
        public void CancelBurst()
        {
            StopBurst();
        }

        public bool CanFire
        {
            get { return weapon != null && isActiveAndEnabled && !Bursting && Time.time >= nextFireTime && HasAmmo; }
        }

        /// <summary>Top the reserve up (ammo box, or the same gun picked up again). Returns false when it was already full.</summary>
        public bool AddReserve(int attacks)
        {
            if (weapon == null || Reserve < 0 || Reserve >= weapon.reserveShots) return false;
            Reserve = Mathf.Min(weapon.reserveShots, Reserve + Mathf.Max(1, attacks));
            return true;
        }

        /// <summary>The same for a gun he carries, in the hands or on the back. False = he does not carry it, or it is full.</summary>
        public bool AddReserveTo(WeaponDefinition def, int attacks)
        {
            if (def == null) return false;
            if (weapon == def) return AddReserve(attacks);
            if (other.weapon != def || other.reserve < 0 || other.reserve >= def.reserveShots) return false;
            other.reserve = Mathf.Min(def.reserveShots, other.reserve + Mathf.Max(1, attacks));
            return true;
        }

        /// <summary>Ammo for whatever found gun he carries: the one in the hands first, else the one on the back.</summary>
        public bool AddReserveAny(float share)
        {
            if (weapon != null && Reserve >= 0 && Reserve < weapon.reserveShots)
                return AddReserve(Mathf.Max(1, Mathf.RoundToInt(weapon.reserveShots * share)));
            if (other.weapon != null && other.reserve >= 0 && other.reserve < other.weapon.reserveShots)
                return AddReserveTo(other.weapon, Mathf.Max(1, Mathf.RoundToInt(other.weapon.reserveShots * share)));
            return false;
        }

        void Update()
        {
            StepBurst();
            Settle(ref other);
            if (weapon == null)
            {
                ReloadProgress = 0f;
                return;
            }
            float speed = Time.deltaTime * Mathf.Max(0.05f, reloadMul);
            if (UsesMagazine)
            {
                UpdateMagazine(speed);
                return;
            }
            int full = LoadedMax;
            if (Ammo >= full)
            {
                // lost a bar (an upgrade was switched off): never hold more than fits
                Ammo = Mathf.Max(0, full);
                ReloadProgress = 0f;
                return;
            }
            ReloadProgress += speed / Mathf.Max(0.05f, weapon.reloadTime);
            if (ReloadProgress >= 1f)
            {
                ReloadProgress = 0f;
                Ammo++;
            }
        }

        void UpdateMagazine(float speed)
        {
            int full = Mathf.Max(0, LoadedMax);
            if (Rounds > full) Rounds = full;
            if (Bursting) return;
            if (!Reloading)
            {
                if (Rounds >= full || (Rounds > 0 && Time.time - LastShotTime < idleReload)) return;
                Reloading = true;
                ReloadProgress = 0f;
            }
            ReloadProgress += speed / Mathf.Max(0.05f, weapon.magazineReload);
            if (ReloadProgress < 1f) return;
            Reloading = false;
            ReloadProgress = 0f;
            Rounds = full;
        }

        /// <summary>Start one attack. Direction may point up or down (auto-aim); lobTarget is used by lobbed weapons.</summary>
        public bool TryFire(Vector3 direction, Vector3 lobTarget)
        {
            if (!CanFire) return false;
            if (direction.sqrMagnitude < 0.0001f) return false;
            Begin(direction.normalized, lobTarget, false, Vector3.zero, null, 0f);
            return true;
        }

        /// <summary>
        /// Start one attack at a world point. Every shot of the burst is aimed from wherever the muzzle is at that moment,
        /// so shots converge on the point even though the gun is held off-center and moves with the animation.
        /// With <paramref name="track"/> the burst stays on that target: every round is aimed at where it is by then.
        /// <paramref name="yawError"/>: degrees the whole burst is off to one side of it (a bot's aim error).
        /// </summary>
        public bool TryFireAt(Vector3 point, Vector3 lobTarget, Targetable track = null, float yawError = 0f)
        {
            if (!CanFire) return false;
            Vector3 from = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            Vector3 dir = point - from;
            if (MathUtil.Flat(dir).sqrMagnitude < 0.36f) dir = MathUtil.Flat(point - ownerRoot.position);
            if (dir.sqrMagnitude < 0.0001f) dir = ownerRoot.forward;
            Begin(dir.normalized, lobTarget, true, point, track, yawError);
            return true;
        }

        /// <summary>
        /// The trigger is still held and the aim moved: the rounds still to come go to this point instead.
        /// Call it every frame while the aim is held; it is also what keeps an automatic gun firing bar after bar, and a magazine running.
        /// </summary>
        public void SteerAt(Vector3 point, Vector3 lobTarget)
        {
            steering = true;
            steerPoint = point;
            steerLob = lobTarget;
            steerUntil = Time.time + 0.15f;
            sustainUntil = Time.time + Hold;
            follow = null;
        }

        /// <summary>
        /// The trigger is still held on auto-aim: the rounds still to come stay on this target (or switch to it).
        /// Call it every frame while the button is held; it is also what keeps an automatic gun firing bar after bar, and a magazine running.
        /// </summary>
        public void Follow(Targetable target)
        {
            if (target == null) return;
            if (follow != target) followYaw = 0f;
            follow = target;
            steering = false;
            sustainUntil = Time.time + Hold;
        }

        /// <summary>Where to shoot to hit this target: its aim point, moved ahead by how far it gets while the round is in the air (when this holder leads).</summary>
        public Vector3 AimAt(Targetable target, Vector3 from, WeaponDefinition def)
        {
            Vector3 p = target.AimPoint;
            if (!leadTargets || def == null || def.kind == FireKind.Lob || def.projectileSpeed < 1f) return p;
            float time = Mathf.Min(0.45f, MathUtil.Flat(p - from).magnitude / def.projectileSpeed);
            return p + MathUtil.Flat(target.Velocity) * (time * leadShare);
        }

        void Begin(Vector3 dir, Vector3 lobTarget, bool aimed, Vector3 point, Targetable track, float yawError)
        {
            burstDef = weapon;
            burstDir = dir;
            burstLob = lobTarget;
            burstAimed = aimed;
            burstPoint = point;
            follow = track;
            followYaw = yawError;
            steering = false;
            magazineBurst = UsesMagazine;
            if (magazineBurst)
            {
                Reloading = false;
                ReloadProgress = 0f;
                roundsLeft = Rounds;
                sustainUntil = Time.time + Hold;
            }
            else
            {
                Ammo--;
                SpendAttack();
                roundsLeft = Mathf.Max(1, weapon.burstCount);
            }
            nextRoundTime = Time.time;
            // a fresh pull of the trigger points where it is told at once; only a running stream has to swing
            lastRoundTime = -99f;
            StepBurst();
        }

        /// <summary>One round out of the magazine; every burst's worth of rounds takes one attack off the reserve.</summary>
        void SpendRound()
        {
            Rounds = Mathf.Max(0, Rounds - 1);
            if (++spentOfAttack < RoundsPerAttack) return;
            spentOfAttack = 0;
            SpendAttack();
        }

        void SpendAttack()
        {
            if (Reserve > 0 && RunsDry) Reserve--;
        }

        /// <summary>Fire every round that is due. Rounds are timed on their own clock, so the stream is as dense at 30 fps as at 120.</summary>
        void StepBurst()
        {
            if (roundsLeft <= 0) return;
            if (burstDef == null || weapon != burstDef || !isActiveAndEnabled)
            {
                StopBurst();
                return;
            }
            if (magazineBurst && Time.time > sustainUntil)
            {
                // the trigger was let go: the gun stops at once, and the next round keeps its distance to the last one
                float next = nextRoundTime;
                StopBurst();
                nextFireTime = Mathf.Max(nextFireTime, next);
                return;
            }
            int guard = 0;
            while (roundsLeft > 0 && Time.time >= nextRoundTime && guard++ < 6)
            {
                WeaponDefinition def = burstDef;
                bool magazine = magazineBurst;
                FireRound(def, Mathf.Clamp(Time.time - nextRoundTime, 0f, 0.05f));
                // the shot may have taken the gun out of these hands
                if (burstDef != def || roundsLeft <= 0) return;
                roundsLeft--;
                if (magazine) SpendRound();
                nextRoundTime += Mathf.Max(0.01f, magazine ? def.magazineInterval : def.burstInterval);
                if (roundsLeft > 0) continue;
                // an automatic gun with the trigger still held runs straight on into the next bar
                if (!magazine && def.automatic && Time.time <= sustainUntil && Ammo >= 1)
                {
                    Ammo--;
                    SpendAttack();
                    roundsLeft = Mathf.Max(1, def.burstCount);
                }
                else
                {
                    StopBurst();
                    nextFireTime = magazine ? nextRoundTime : Time.time + def.cooldown;
                    if (Reserve == 0 && weapon == def && Emptied != null) Emptied(def);
                    return;
                }
            }
            // a hitch must not turn into a wall of bullets
            if (roundsLeft > 0 && Time.time - nextRoundTime > 0.2f) nextRoundTime = Time.time;
        }

        /// <summary><paramref name="late"/>: seconds this round should already have been in the air (it starts that far down its path).</summary>
        /// <summary>Where a round starts right now: the end of the barrel.</summary>
        Vector3 RoundOrigin()
        {
            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            // if the muzzle pokes through a wall, start from the chest so the shot hits that wall
            Vector3 chest = ownerRoot.position + Vector3.up * Mathf.Max(0.3f, origin.y - ownerRoot.position.y);
            if (Physics.Linecast(chest, origin, GameLayers.SolidMask, QueryTriggerInteraction.Ignore)) origin = chest;
            return origin;
        }

        void FireRound(WeaponDefinition def, float late)
        {
            Vector3 origin = RoundOrigin();

            // where should this round go right now? A held aim beats a followed target beats where the burst started
            bool live = false;
            Targetable homeOn = null;
            if (steering && Time.time <= steerUntil)
            {
                live = true;
                burstAimed = true;
                burstPoint = steerPoint;
                burstLob = steerLob;
            }
            else if (follow != null)
            {
                if (follow.IsValid)
                {
                    live = true;
                    Vector3 p = AimAt(follow, origin, def);
                    if (followYaw != 0f) p = ownerRoot.position + Quaternion.AngleAxis(followYaw, Vector3.up) * (p - ownerRoot.position);
                    burstAimed = true;
                    burstPoint = p;
                    burstLob = follow.transform.position;
                    homeOn = follow;
                }
                else follow = null; // it is gone: the rest of the burst goes where the last round went
            }

            Vector3 dir = burstDir;
            if (burstAimed)
            {
                Vector3 to = burstPoint - origin;
                if (MathUtil.Flat(to).sqrMagnitude > 0.36f) dir = to.normalized;
            }

            // a running stream cannot be swung around at once: heavy guns sweep, and bots trail behind whoever they follow
            Vector3 flat = MathUtil.Flat(dir);
            float flatLength = flat.magnitude;
            bool swung = false;
            if (flatLength > 0.001f)
            {
                flat /= flatLength;
                float limit = def.aimTurnSpeed;
                if (follow != null && followTurnLimit > 0f) limit = limit > 0f ? Mathf.Min(limit, followTurnLimit) : followTurnLimit;
                float since = Time.time - lastRoundTime;
                if (live && limit > 0f && since < 0.3f && lastFlat.sqrMagnitude > 0.5f)
                {
                    flat = Vector3.RotateTowards(lastFlat, flat, limit * Mathf.Deg2Rad * Mathf.Max(since, 0.005f), 0f).normalized;
                    dir = (flat * flatLength + Vector3.up * dir.y).normalized;
                    swung = true;
                }
                lastFlat = flat;
            }
            if (Aiming != null)
            {
                // the gun is turned to the shot first; the barrel is somewhere else after that, so take the round from where it is now
                Aiming(dir);
                origin = RoundOrigin();
                if (burstAimed && !swung)
                {
                    Vector3 to = burstPoint - origin;
                    if (MathUtil.Flat(to).sqrMagnitude > 0.36f) dir = to.normalized;
                }
            }
            burstDir = dir;
            lastRoundTime = Time.time;

            // one roll for the whole round: all the pellets of a blast hit critically, or none
            bool critical = def.critChance > 0f && UnityEngine.Random.value < def.critChance;
            int count = Mathf.Max(1, def.pellets);
            float spread = Mathf.Max(0f, def.spreadDeg + spreadAdd);
            for (int p = 0; p < count; p++)
            {
                float angle;
                if (def.evenSpread && count > 1)
                    angle = Mathf.Lerp(-spread * 0.5f, spread * 0.5f, p / (float)(count - 1)) + UnityEngine.Random.Range(-1.2f, 1.2f);
                else // two dice instead of one: most rounds go near the middle, some stray
                    angle = (UnityEngine.Random.value - UnityEngine.Random.value) * spread * 0.5f;
                Vector3 d = Quaternion.AngleAxis(angle, Vector3.up) * dir;

                Vector3 target = burstLob;
                if (def.kind == FireKind.Lob && count > 1)
                {
                    Vector2 jitter = UnityEngine.Random.insideUnitCircle * def.lobScatter;
                    target += new Vector3(jitter.x, 0f, jitter.y);
                }
                Projectile.Launch(def, origin, d, ownerRoot, team, target, homeOn, late, homingMul, critical);
            }
            LastShotTime = Time.time;
            if (Shot != null) Shot(def, dir);
        }
    }
}
