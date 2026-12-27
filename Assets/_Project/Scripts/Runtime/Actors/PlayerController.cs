using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Drives the player's soldier (or the vehicle he is sitting in) from GameInput.
    /// On foot there is always at most one enemy with the ring under him: the lock. What the right thumb does with it depends on the
    /// control scheme (<see cref="ControlRules"/>): click a burst at him, stand still and let the gun do it, or hold the button and run.
    /// Whatever wears the ring is what gets shot.
    /// </summary>
    [RequireComponent(typeof(Soldier))]
    public class PlayerController : MonoBehaviour
    {
        public AimIndicator aimIndicator;
        [Tooltip("Ring shown under whatever a click on the fire button would shoot at.")]
        public Transform lockRing;
        [Tooltip("Dashed circle that shows how far the gun reaches.")]
        public RangeRing rangeRing;

        [Header("Aiming")]
        [Tooltip("Auto-aim looks this much farther than the circle around the player. 0 = whoever touches the circle can be shot, nobody else.")]
        public float reachSlack = 0f;
        [Tooltip("Explosives aimed by hand tilt toward a target inside this half-angle, so shots into craters and up mounds connect.")]
        public float pitchAssistAngle = 7f;
        [Tooltip("Dragging the fire stick picks an enemy within this many degrees of it (Stop and shoot, Run and gun).")]
        public float pickAngle = 26f;

        [Header("Click")]
        [Tooltip("A click made while the gun is busy waits at least this long for it.")]
        public float clickMemory = 0.35f;

        [Header("Stop and shoot")]
        [Tooltip("Pushing the move stick less than this is walking slowly, and that still allows shooting. 1 = the push for full speed, so 0.7 is a bit less than half way to the edge of the stick.")]
        [Range(0f, 1f)] public float walkPush = 0.7f;
        [Tooltip("Share of the running speed while walking slowly.")]
        [Range(0f, 1f)] public float walkSpeed = 0.42f;
        [Tooltip("Seconds between stopping and the first shot.")]
        public float settleTime = 0.1f;
        [Tooltip("Run and gun, Stop and shoot: seconds the gun keeps going after the thumb lifts.")]
        public float sprayTime = 0.45f;

        [Header("Run and gun, Click + run")]
        [Tooltip("Seconds of standing still until the spread is as tight as it gets...")]
        public float focusTime = 0.35f;
        [Tooltip("...and seconds of running until it is as wide as it gets.")]
        public float blurTime = 0.15f;
        [Tooltip("Click + run: the spread starts to open at this push of the move stick...")]
        [Range(0f, 1f)] public float spreadFrom = 0.1f;
        [Tooltip("...and is fully open at this one.")]
        [Range(0f, 1f)] public float spreadFull = 0.7f;
        [Tooltip("Click + run: share of the gun's running spread a click gets (1 = the same as Run and gun).")]
        [Range(0f, 1.5f)] public float clickRunSpread = 1f;

        public Soldier Soldier { get; private set; }
        public Vehicle Vehicle { get; private set; }
        public IInteractable CurrentInteractable { get; private set; }
        /// <summary>The enemy with the ring.</summary>
        public Targetable LockTarget { get { return lockTarget; } }
        /// <summary>When the trigger was last pulled on an empty gun (the ammo display flashes red).</summary>
        public float EmptyClickTime { get; private set; }

        /// <summary>The tank and the helicopter are big: they look a touch past the circle.</summary>
        const float VehicleSlack = 0.4f;

        enum Waiting { Nothing, Click, Aimed }

        Camera cam;
        Vector3 shotLook;
        float shotLookUntil;
        float lastStreamTime = -9f;

        // ---- the lock
        Targetable lockTarget;
        bool lockByHand;
        float nextLockScan;
        // nobody in reach: what a click would go at instead (an enemy too far away, a barrel, a crate)
        Targetable looseTarget;
        float nextLooseScan;
        // the enemy an aimed shot is being helped to
        Targetable aimedAt;
        // ---- the ring
        Targetable ringTarget, ringOn;
        bool ringReady;
        float ringSnap, ringAlpha, ringSpin;
        Renderer ringRenderer;
        Color ringColor = Color.white;
        MaterialPropertyBlock ringBlock;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // ---- a click or an aimed shot that waits for the gun
        Waiting waiting;
        float waitUntil;
        Vector3 waitDir;
        float waitStrength;
        // ---- movement
        bool running;
        float movePush;
        // magazine controls: the gun is set off when the thumb lifts
        float sprayStart = -9f, sprayUntil = -9f, sprayStrength;
        bool sprayAimed;
        Vector3 sprayDir;
        float lastRunTime = -9f;
        float focus = 1f;
        bool fireWasHeld;

        void Awake()
        {
            Soldier = GetComponent<Soldier>();
            EmptyClickTime = -9f;
        }

        void Start()
        {
            cam = Camera.main;
            if (GameCamera.I != null) GameCamera.I.SetTarget(transform, true);
            if (lockRing != null)
            {
                ringRenderer = lockRing.GetComponent<Renderer>();
                if (ringRenderer != null && ringRenderer.sharedMaterial != null && ringRenderer.sharedMaterial.HasProperty(BaseColorId))
                    ringColor = ringRenderer.sharedMaterial.GetColor(BaseColorId);
            }
        }

        void Update()
        {
            GameInput input = GameInput.I;
            if (input == null) return;
            WeaponHolder holder = Soldier.holder;
            holder.SetMagazineMode(ControlRules.UsesMagazine);
            // a bullet gun in the hands fires when the thumb lands; everything else (rockets, grenades, vehicles) when it lifts
            input.touchFires = Vehicle == null && Soldier.CanAct && holder.weapon != null && holder.weapon.kind == FireKind.Bullet;

            if (!Soldier.health.IsAlive)
            {
                StandDown(input);
                return;
            }

            if (Soldier.Downed)
            {
                // down: the move stick still drags him along, slowly; nothing else works except giving up
                Soldier.motor.SetMove(GameCamera.StickToWorld(input.Move));
                if (GameCamera.I != null) GameCamera.I.SetLook(Vector3.zero);
                StandDown(input);
                if (input.ConsumeGiveUp()) Soldier.GiveUp();
                return;
            }
            input.ConsumeGiveUp();

            if (Vehicle != null)
            {
                if (!Vehicle.IsOccupied || Vehicle.Driver != Soldier)
                {
                    // thrown out (tank destroyed)
                    Vehicle = null;
                    OnLeftVehicle();
                }
                else
                {
                    waiting = Waiting.Nothing;
                    aimedAt = null;
                    UpdateLock(ControlScheme.Click);
                    DriveVehicle(input);
                    ringTarget = lockTarget;
                    ringReady = true;
                    UpdateRing();
                    if (Vehicle != null && rangeRing != null && Vehicle.holder.weapon != null)
                    {
                        Vector3 under = Vehicle.transform.position;
                        rangeRing.Show(under, Vehicle.holder.weapon.range, lockTarget != null, Vehicle.holder.weapon);
                    }
                    return;
                }
            }

            WeaponDefinition weapon = holder.weapon;
            if (GameCamera.I != null) GameCamera.I.SetZoom(FarSight(weapon));
            // bazooka, grenades: the same in every scheme, drag and let go or click
            ControlScheme scheme = weapon != null && weapon.kind == FireKind.Bullet ? ControlRules.Scheme : ControlScheme.Click;

            UpdateLock(scheme);
            Vector3 move = Walk(input, scheme);

            Vector3 aimDir;
            float aimStrength;
            bool aiming = ReadManualAim(input, transform.position, weapon, out aimDir, out aimStrength);
            aimedAt = null;
            ringTarget = lockTarget;
            ringReady = holder.HasAmmo;
            holder.spreadAdd = 0f;
            holder.homingMul = 1f;
            if (weapon != null)
            {
                switch (scheme)
                {
                    case ControlScheme.StopAndShoot: StopAndShoot(input, weapon, aiming, aimDir, aimStrength); break;
                    case ControlScheme.RunAndGun: RunAndGun(input, weapon, aiming, aimDir, aimStrength); break;
                    case ControlScheme.ClickAndRun:
                        // the faster he goes, the wider the gun sprays; standing still pulls it tight again
                        Steady(weapon, Mathf.InverseLerp(spreadFrom, Mathf.Max(spreadFrom + 0.01f, spreadFull), movePush), clickRunSpread);
                        ClickControls(input, weapon, aiming, aimDir, aimStrength, true);
                        break;
                    default: ClickControls(input, weapon, aiming, aimDir, aimStrength, false); break;
                }
            }
            else if (aimIndicator != null) aimIndicator.Hide();
            fireWasHeld = input.FireHeld;

            // aiming a grenade: its landing circle takes the place of the gun's aim
            bool throwing = input.SuperAiming && Soldier.SuperReady;
            Vector3 throwDir = Vector3.zero;
            if (throwing)
            {
                throwDir = GameCamera.StickToWorld(input.SuperAim.normalized);
                Soldier.motor.Face(throwDir, 0.15f);
                if (aimIndicator != null) aimIndicator.Show(Soldier.SuperWeapon, transform.position, throwDir, input.SuperAim.magnitude, true);
            }

            if (GameCamera.I != null)
                GameCamera.I.SetLook(throwing ? throwDir : aiming ? aimDir : (Time.time < shotLookUntil ? shotLook : move * 0.6f));

            Vector2 superAim;
            if (input.ConsumeSuper(out superAim))
            {
                if (superAim.sqrMagnitude > 0.0001f) ThrowBomb(input, true, GameCamera.StickToWorld(superAim.normalized), superAim.magnitude);
                else ThrowBomb(input, aiming, aimDir, aimStrength);
            }
            // the other gun: a click that was waiting for the old one is forgotten
            if (input.ConsumeSwap() && Soldier.SwapWeapons()) waiting = Waiting.Nothing;

            UpdateRing();
            if (rangeRing != null && weapon != null)
                rangeRing.Show(transform.position, throwing ? Soldier.SuperRange : Reach(weapon), lockTarget != null, weapon);

            UpdateInteraction(input);
        }

        /// <summary>Dead or down: forget everything that has to do with shooting.</summary>
        void StandDown(GameInput input)
        {
            if (aimIndicator != null) aimIndicator.Hide();
            input.ClearQueues();
            CurrentInteractable = null;
            waiting = Waiting.Nothing;
            lockTarget = null;
            looseTarget = null;
            aimedAt = null;
            lockByHand = false;
            ringTarget = null;
            UpdateRing();
        }

        Vector3 Walk(GameInput input, ControlScheme scheme)
        {
            float push = input.Move.magnitude;
            movePush = push;
            running = push > walkPush;
            if (running) lastRunTime = Time.time;
            if (push < 0.001f)
            {
                Soldier.motor.SetMove(Vector3.zero);
                return Vector3.zero;
            }
            // Stop and shoot has two clear gears: a slow walk that lets the gun work, and running that does not
            float speed = scheme == ControlScheme.StopAndShoot ? (running ? 1f : walkSpeed) : Mathf.Lerp(0.5f, 1f, push);
            Vector3 move = GameCamera.StickToWorld(input.Move / push) * speed;
            Soldier.motor.SetMove(move);
            return move;
        }

        bool ReadManualAim(GameInput input, Vector3 origin, WeaponDefinition weapon, out Vector3 dir, out float strength)
        {
            dir = Vector3.zero;
            strength = 1f;
            if (input.StickAiming)
            {
                dir = GameCamera.StickToWorld(input.StickAim);
                strength = input.StickAimStrength;
                return true;
            }
            if (input.MouseAimHeld && cam != null)
            {
                Ray ray = cam.ScreenPointToRay(input.MousePosition);
                Plane plane = new Plane(Vector3.up, new Vector3(0f, origin.y + 0.5f, 0f));
                float enter;
                if (plane.Raycast(ray, out enter))
                {
                    Vector3 to = MathUtil.Flat(ray.GetPoint(enter) - origin);
                    if (to.sqrMagnitude > 0.04f)
                    {
                        dir = to.normalized;
                        strength = weapon != null ? Mathf.Clamp01(to.magnitude / Mathf.Max(0.1f, weapon.range * (Vehicle == null ? Soldier.RangeMul : 1f))) : 1f;
                        return true;
                    }
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ who gets shot

        /// <summary>How far away somebody can stand and still get the ring: the radius of the dashed circle.</summary>
        float Reach(WeaponDefinition weapon)
        {
            return weapon.range * Soldier.RangeMul + reachSlack;
        }

        /// <summary>Who wears the ring: the nearest enemy in reach, and he keeps it until he is gone or somebody is clearly closer.</summary>
        void UpdateLock(ControlScheme scheme)
        {
            bool inVehicle = Vehicle != null && Vehicle.IsOccupied;
            WeaponHolder holder = inVehicle ? Vehicle.holder : Soldier.holder;
            if (holder.weapon == null)
            {
                lockTarget = null;
                looseTarget = null;
                lockByHand = false;
                return;
            }
            Vector3 from = inVehicle ? Vehicle.AimOrigin : Soldier.Center;
            Transform self = inVehicle ? Vehicle.transform : transform;
            float reach = inVehicle ? holder.weapon.range + VehicleSlack : Reach(holder.weapon);

            // whoever was picked by hand may step a little out of reach before he is dropped
            if (lockTarget != null && !Reachable(lockTarget, from, reach + (lockByHand ? 1.2f : 0.3f)))
            {
                lockTarget = null;
                lockByHand = false;
            }
            // while a burst is on someone, the ring stays under him
            Targetable busy = holder.Following;
            if (busy != null)
            {
                if (busy != lockTarget) lockByHand = false;
                lockTarget = busy;
            }
            else if (!(lockByHand && lockTarget != null) && (lockTarget == null || Time.time >= nextLockScan))
            {
                nextLockScan = Time.time + 0.08f;
                lockTarget = AutoAim.Find(from, Soldier.team, reach, 1, self, lockTarget);
            }

            if (lockTarget != null || !ControlRules.Clicks(scheme) || inVehicle) looseTarget = null;
            else if (Time.time >= nextLooseScan || (looseTarget != null && !looseTarget.IsValid))
            {
                nextLooseScan = Time.time + 0.12f;
                looseTarget = EnemyInView(from);
                if (looseTarget == null) looseTarget = AutoAim.Find(from, Soldier.team, reach, 2, self);
            }
        }

        bool Reachable(Targetable t, Vector3 from, float reach)
        {
            if (!t.IsValid || t.HiddenFrom(Soldier.team, from, Soldier.FogViewMul)) return false;
            return MathUtil.Flat(t.AimPoint - from).magnitude - t.radius <= reach;
        }

        /// <summary>The nearest enemy on the screen, however far away he is.</summary>
        Targetable EnemyInView(Vector3 from)
        {
            if (cam == null) return null;
            Targetable best = null;
            float bestDist = float.MaxValue;
            var all = Targetable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Targetable t = all[i];
                if (t == null || !t.IsValid || t.priority > 0 || t.team == Soldier.team) continue;
                Vector3 v = cam.WorldToViewportPoint(t.AimPoint);
                if (v.z < 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) continue;
                if (t.HiddenFrom(Soldier.team, from, Soldier.FogViewMul)) continue;
                float dist = MathUtil.Flat(t.AimPoint - from).sqrMagnitude;
                if (dist >= bestDist) continue;
                bestDist = dist;
                best = t;
            }
            return best;
        }

        void LockByHand(Targetable t)
        {
            lockTarget = t;
            ringTarget = t;
            lockByHand = true;
        }

        /// <summary>Move the ring to the next enemy in reach, clockwise.</summary>
        void LockNext(WeaponDefinition weapon)
        {
            Vector3 from = Soldier.Center;
            float start = lockTarget != null ? Heading(lockTarget, from) : transform.eulerAngles.y;
            Targetable best = null;
            float bestTurn = float.MaxValue;
            var all = Targetable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Targetable t = all[i];
                if (t == null || t == lockTarget || t.priority > 1 || t.team == Soldier.team || t.transform == transform) continue;
                if (!Reachable(t, from, Reach(weapon))) continue;
                float turn = Mathf.Repeat(Heading(t, from) - start, 360f);
                if (turn >= bestTurn) continue;
                bestTurn = turn;
                best = t;
            }
            if (best != null) LockByHand(best);
        }

        static float Heading(Targetable t, Vector3 from)
        {
            Vector3 d = t.transform.position - from;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        bool CanSee(Targetable t)
        {
            return !Physics.Linecast(Soldier.Center, t.AimPoint, GameLayers.SolidMask, QueryTriggerInteraction.Ignore);
        }

        void UpdateRing()
        {
            if (lockRing == null) return;
            Targetable t = ringTarget;
            bool show = t != null && t.IsValid;
            if (lockRing.gameObject.activeSelf != show) lockRing.gameObject.SetActive(show);
            if (!show)
            {
                ringOn = null;
                return;
            }
            if (ringOn != t)
            {
                ringOn = t;
                ringSnap = Time.unscaledTime;
            }
            // it drops onto a new target from twice its size
            float k = 1f - Mathf.Clamp01((Time.unscaledTime - ringSnap) / 0.13f);
            k = k * k * k;
            Vector3 p = t.Spot;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null) p.y = terrain.SampleHeight(p);
            float size = (t.radius * 2f + 1.5f) * (1f + k * 1.2f);
            ringSpin = Mathf.Repeat(ringSpin + Time.unscaledDeltaTime * (60f + k * 700f), 360f);
            lockRing.position = p + Vector3.up * 0.14f;
            lockRing.localScale = new Vector3(size, size, size);
            lockRing.rotation = Quaternion.Euler(90f, ringSpin, 0f);
            // faint = you cannot shoot him right now
            ringAlpha = Mathf.MoveTowards(ringAlpha, ringReady ? 1f : 0.35f, Time.unscaledDeltaTime * 8f);
            if (ringRenderer == null) return;
            if (ringBlock == null) ringBlock = new MaterialPropertyBlock();
            Color c = ringColor;
            c.a *= ringAlpha;
            ringBlock.SetColor(BaseColorId, c);
            ringRenderer.SetPropertyBlock(ringBlock);
        }

        // ------------------------------------------------------------------ Click

        /// <summary>
        /// A click is one attack at the ring, also while running. Holding still keeps attacking.
        /// Drag and let go = one aimed attack, helped to an enemy close to the line; back to the middle = nothing.
        /// </summary>
        /// <param name="cone">Click + run: show on the ground how wide the gun sprays right now.</param>
        void ClickControls(GameInput input, WeaponDefinition weapon, bool aiming, Vector3 aimDir, float aimStrength, bool cone)
        {
            WeaponHolder holder = Soldier.holder;
            bool bullets = weapon.kind == FireKind.Bullet;
            // only worth drawing when it is wider than the aim strip
            bool wide = cone && holder.spreadAdd > 1.5f;

            bool manual;
            Vector2 dir2;
            float strength;
            while (input.TryDequeueFire(out manual, out dir2, out strength))
            {
                if (!holder.HasAmmo && holder.ReloadRemaining > clickMemory)
                {
                    EmptyClick();
                    continue;
                }
                // the gun may still be busy with the last click: remember this one
                waiting = manual ? Waiting.Aimed : Waiting.Click;
                waitUntil = Time.time + Mathf.Clamp(holder.BusyFor + 0.1f, clickMemory, 0.9f);
                waitDir = GameCamera.StickToWorld(dir2);
                waitStrength = strength;
            }

            if (aiming)
            {
                aimedAt = bullets ? HelpedTarget(aimDir, weapon) : null;
                Vector3 shown = aimedAt != null ? MathUtil.Flat(aimedAt.AimPoint - Soldier.Center).normalized : aimDir;
                // a running stream turns the body itself: a heavy gun swings slower than the stick
                if (!holder.Bursting) Soldier.motor.Face(shown, 0.15f);
                if (aimIndicator != null)
                {
                    if (wide) aimIndicator.ShowCone(transform.position, shown, Reach(weapon), Mathf.Max(3f, holder.Spread), holder.HasAmmo);
                    else aimIndicator.Show(weapon, transform.position, shown, aimStrength, holder.HasAmmo, Soldier.RangeMul);
                }
                // aiming by hand: the ring only shows whom the shot will be helped to
                ringTarget = aimedAt;
            }
            else
            {
                if (aimIndicator != null)
                {
                    // running at somebody: a faint wedge says how much of the burst will reach him
                    if (wide && lockTarget != null)
                        aimIndicator.ShowCone(transform.position, lockTarget.AimPoint - Soldier.Center, Reach(weapon), Mathf.Max(3f, holder.Spread), holder.HasAmmo, 0.6f);
                    else aimIndicator.Hide();
                }
                if (ringTarget == null && looseTarget != null)
                {
                    ringTarget = looseTarget;
                    ringReady = false;
                }
            }

            if (waiting != Waiting.Nothing)
            {
                bool done = waiting == Waiting.Aimed ? FireAimed(waitDir, waitStrength) : FireClick(weapon);
                if (done) waiting = Waiting.Nothing;
                else if (Time.time > waitUntil)
                {
                    waiting = Waiting.Nothing;
                    if (!holder.HasAmmo) EmptyClick();
                }
            }
            else if (aiming && input.MouseAimHeld)
            {
                // the mouse has no release to wait for: hold the button and it shoots at the cursor
                if (holder.Bursting && weapon.automatic) TriggerManual(aimDir, aimStrength);
                else FireAimed(aimDir, aimStrength);
            }
            else if (!aiming && input.AutoFireHeld) HoldFire(weapon);
        }

        /// <summary>The enemy an aimed shot goes at because he is this close to the line (StickSettings, AIM HELP).</summary>
        Targetable HelpedTarget(Vector3 dirXZ, WeaponDefinition weapon)
        {
            float help = StickSettings.aimHelp.Value;
            if (help <= 0.01f) return null;
            return AutoAim.Pick(Soldier.Center, dirXZ, Soldier.team, Reach(weapon), help, transform);
        }

        /// <summary>One attack at whatever wears the ring, else straight ahead. False = the gun was not ready.</summary>
        bool FireClick(WeaponDefinition weapon)
        {
            if (!Soldier.holder.CanFire) return false;
            Vector3 from = Soldier.Center;
            Targetable t = lockTarget != null ? lockTarget : looseTarget;
            if (t != null && t.IsValid)
            {
                bool inReach = lockTarget != null || Reachable(t, from, Reach(weapon));
                if (inReach)
                {
                    if (!Soldier.FireAtTarget(t)) return false;
                }
                else
                {
                    // too far away: shoot his way anyway, that is what was asked for
                    Vector3 way = MathUtil.Flat(t.AimPoint - from).normalized;
                    if (!Soldier.Fire(way, transform.position + way * Reach(weapon))) return false;
                }
                LookAlong(t.AimPoint - from);
                return true;
            }
            Vector3 f = transform.forward;
            return Soldier.Fire(f, transform.position + f * weapon.range * 0.7f);
        }

        /// <summary>The fire button is held down: one attack after the other; the running one stays on its target and moves on when that one is gone.</summary>
        void HoldFire(WeaponDefinition weapon)
        {
            WeaponHolder holder = Soldier.holder;
            if (!holder.Bursting)
            {
                if (!FireClick(weapon)) return;
                if (lockTarget != null) holder.Follow(lockTarget);
                return;
            }
            if (lockTarget != null)
            {
                holder.Follow(lockTarget);
                LookAlong(lockTarget.AimPoint - Soldier.Center);
            }
            else
            {
                Vector3 ahead = transform.forward;
                Soldier.SteerFire(ahead, transform.position + ahead * weapon.range * 0.7f);
            }
        }

        /// <summary>One attack along a direction, or at the enemy close to it. False = the gun was not ready.</summary>
        bool FireAimed(Vector3 dirXZ, float strength)
        {
            WeaponHolder holder = Soldier.holder;
            WeaponDefinition weapon = holder.weapon;
            if (weapon == null || !holder.CanFire) return false;
            Targetable t = weapon.kind == FireKind.Bullet ? HelpedTarget(dirXZ, weapon) : null;
            if (t != null) return Soldier.FireAtTarget(t);
            Vector3 dir, lob;
            if (!ManualAim(weapon, dirXZ, strength, out dir, out lob)) return true;
            return Soldier.Fire(dir, lob);
        }

        /// <summary>The trigger was pulled on an empty gun: click, and the ammo display flashes.</summary>
        void EmptyClick()
        {
            if (Time.time - EmptyClickTime < 0.15f) return;
            EmptyClickTime = Time.time;
            Sfx.Play(SfxId.ImpactHard, transform.position, 0.5f, 1.9f);
        }

        // ------------------------------------------------------------------ Stop and shoot

        /// <summary>
        /// Running: the gun is silent. Standing still or walking slowly: it fires at the ring by itself until the magazine is empty.
        /// The fire stick only picks: drag toward another enemy, or shoot that way when nobody is there; a click takes the next enemy.
        /// </summary>
        void StopAndShoot(GameInput input, WeaponDefinition weapon, bool aiming, Vector3 aimDir, float aimStrength)
        {
            WeaponHolder holder = Soldier.holder;
            // nothing fires while the thumb is down: a tap takes the next enemy, a drag toward nobody that is let go is a burst that way
            Vector3 relDir;
            float relStrength;
            int released = Released(input, out relDir, out relStrength);
            if (released == 1) LockNext(weapon);
            else if (released == 2 && AutoAim.Pick(Soldier.Center, relDir, Soldier.team, Reach(weapon), pickAngle, transform) == null) StartSpray(true, relDir, relStrength);
            bool free = PickByHand(aiming, aimDir, weapon);
            bool settled = Time.time - lastRunTime >= settleTime;
            bool see = !free && lockTarget != null && CanSee(lockTarget);
            ringReady = settled && see && holder.HasAmmo;
            if (free) ringTarget = null;

            if (aimIndicator != null)
            {
                if (free) aimIndicator.Show(weapon, transform.position, aimDir, aimStrength, settled && holder.HasAmmo, Soldier.RangeMul);
                else aimIndicator.Hide();
            }
            if (!settled) return;
            if (Spraying && sprayAimed) TriggerManual(sprayDir, sprayStrength);
            else if (!free && see && Soldier.TriggerAt(lockTarget)) LookAlong(lockTarget.AimPoint - Soldier.Center);
        }

        // ------------------------------------------------------------------ Run and gun

        /// <summary>
        /// A tap that is let go sprays at the ring for a moment, a drag that is let go sprays that way; nothing fires while the
        /// thumb is down. Running sprays wide, standing still is tight: the cone on the ground shows how wide.
        /// </summary>
        void RunAndGun(GameInput input, WeaponDefinition weapon, bool aiming, Vector3 aimDir, float aimStrength)
        {
            WeaponHolder holder = Soldier.holder;
            Steady(weapon, running ? 1f : 0f, 1f);
            bool free = PickByHand(aiming, aimDir, weapon);
            if (free) ringTarget = null;

            // nothing fires while the thumb is down: a tap or a drag that is let go sets the gun off for a moment
            Vector3 relDir;
            float relStrength;
            int released = Released(input, out relDir, out relStrength);
            if (released == 1) StartSpray(false, Vector3.zero, 0f);
            else if (released == 2) StartSpray(AutoAim.Pick(Soldier.Center, relDir, Soldier.team, Reach(weapon), pickAngle, transform) == null, relDir, relStrength);

            // the key and the mouse button have no release worth waiting for: holding them shoots, as before
            bool held = input.KeyAutoHeld || input.MouseAimHeld;
            Vector3 dir = free ? aimDir : (lockTarget != null ? MathUtil.Flat(lockTarget.AimPoint - Soldier.Center).normalized : transform.forward);
            bool firing = false;
            if (held)
            {
                firing = true;
                if (free) TriggerManual(aimDir, aimStrength);
                else FireAtRing(weapon, ref dir);
            }
            else if (Spraying)
            {
                firing = true;
                if (sprayAimed)
                {
                    dir = sprayDir;
                    TriggerManual(sprayDir, sprayStrength);
                }
                else FireAtRing(weapon, ref dir);
            }
            if (aimIndicator != null)
            {
                if (firing || input.AimHeld) aimIndicator.ShowCone(transform.position, dir, Reach(weapon), Mathf.Max(3f, holder.Spread), holder.HasAmmo, firing ? 1f : 0.6f);
                else aimIndicator.Hide();
            }
        }

        /// <summary>The trigger is pulled with nothing picked by hand: at whatever wears the ring, else at an enemy in view, else straight ahead.</summary>
        void FireAtRing(WeaponDefinition weapon, ref Vector3 dir)
        {
            if (lockTarget != null)
            {
                dir = MathUtil.Flat(lockTarget.AimPoint - Soldier.Center).normalized;
                if (Soldier.TriggerAt(lockTarget)) LookAlong(dir);
                return;
            }
            Targetable t = EnemyInView(Soldier.Center);
            if (t == null) t = AutoAim.Find(Soldier.Center, Soldier.team, Reach(weapon), 2, transform);
            dir = t != null ? MathUtil.Flat(t.AimPoint - Soldier.Center).normalized : transform.forward;
            TriggerManual(dir, 0.8f);
        }

        // ------------------------------------------------------------------ fire when the thumb lifts (magazine controls)

        /// <summary>What the thumb did when it left the fire stick: 0 = nothing, 1 = a tap, 2 = a drag that was let go.</summary>
        static int Released(GameInput input, out Vector3 dir, out float strength)
        {
            int what = 0;
            dir = Vector3.zero;
            strength = 0f;
            bool manual;
            Vector2 d;
            float s;
            while (input.TryDequeueFire(out manual, out d, out s))
            {
                what = manual ? 2 : 1;
                dir = GameCamera.StickToWorld(d);
                strength = s;
            }
            return what;
        }

        /// <summary>The gun goes off for a moment: along a direction (<paramref name="aimed"/>) or at the ring.</summary>
        void StartSpray(bool aimed, Vector3 dir, float strength)
        {
            sprayStart = Time.time;
            sprayUntil = Time.time + sprayTime;
            sprayAimed = aimed;
            sprayDir = dir;
            sprayStrength = strength;
            if (!Soldier.holder.HasAmmo) EmptyClick();
        }

        /// <summary>The gun is still going from the last release. A slow gun gets the time for at least one round.</summary>
        bool Spraying
        {
            get { return Time.time <= sprayUntil || (Soldier.holder.LastShotTime < sprayStart && Time.time <= sprayStart + 1.2f); }
        }

        /// <summary>
        /// Moving opens the gun's spread, standing still closes it again. <paramref name="blur"/>: 0 = standing, 1 = at a run.
        /// <paramref name="share"/>: how much of the gun's running spread this control uses.
        /// </summary>
        void Steady(WeaponDefinition weapon, float blur, float share)
        {
            WeaponHolder holder = Soldier.holder;
            float target = 1f - Mathf.Clamp01(blur);
            focus = Mathf.MoveTowards(focus, target, Time.deltaTime / Mathf.Max(0.01f, target < focus ? blurTime : focusTime));
            holder.spreadAdd = weapon.runSpreadDeg * share * (1f - focus);
            holder.homingMul = Mathf.Lerp(0.2f, 1f, focus);
        }

        // ------------------------------------------------------------------ shared by the magazine schemes

        /// <summary>Was the fire button clicked? (Aimed shots mean nothing here: the stick only points.)</summary>
        static bool Clicked(GameInput input)
        {
            bool clicked = false, manual;
            Vector2 dir;
            float strength;
            while (input.TryDequeueFire(out manual, out dir, out strength)) clicked |= !manual;
            return clicked;
        }

        /// <summary>The stick is dragged: take the enemy in that direction. True = nobody is there, so shoot that way.</summary>
        bool PickByHand(bool aiming, Vector3 aimDir, WeaponDefinition weapon)
        {
            if (!aiming) return false;
            Targetable t = AutoAim.Pick(Soldier.Center, aimDir, Soldier.team, Reach(weapon), pickAngle, transform);
            if (t == null) return true;
            LockByHand(t);
            return false;
        }

        /// <summary>The trigger is held and the gun points along a direction. Call it every frame.</summary>
        void TriggerManual(Vector3 dirXZ, float strength)
        {
            Vector3 dir, lob;
            if (!ManualAim(Soldier.holder.weapon, dirXZ, strength, out dir, out lob)) return;
            lastStreamTime = Time.time;
            Soldier.TriggerAlong(dir, lob);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// The bomb button: thrown where you are aiming if you are aiming, at the mouse cursor on desktop,
        /// else at the nearest enemy, else a few meters ahead.
        /// </summary>
        void ThrowBomb(GameInput input, bool aiming, Vector3 aimDir, float aimStrength)
        {
            if (!Soldier.SuperReady) return;
            float range = Soldier.SuperRange;
            Vector3 target;
            Vector3 cursor;
            // the same distances as the landing circle shows (AimIndicator)
            if (aiming) target = transform.position + aimDir * Mathf.Lerp(range * 0.25f, range, Mathf.Clamp01(aimStrength));
            else if (input.UsedKeyboardOrMouse && CursorOnGround(input, out cursor)) target = cursor;
            else
            {
                Targetable t = AutoAim.Find(Soldier.Center, Soldier.team, range + 1f, 1, transform);
                // it needs a moment to go off: thrown a little ahead of somebody who runs
                target = t != null ? t.transform.position + MathUtil.Flat(t.Velocity) * 0.7f : transform.position + transform.forward * Mathf.Min(6f, range);
            }
            if (Soldier.UseSuper(target)) LookAlong(target - transform.position);
        }

        bool CursorOnGround(GameInput input, out Vector3 point)
        {
            point = Vector3.zero;
            if (cam == null) return false;
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null) return false;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Plane plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
            float enter;
            if (!plane.Raycast(ray, out enter)) return false;
            point = ray.GetPoint(enter);
            return true;
        }

        /// <summary>Lean the camera toward where we just shot, so the impact is on screen.</summary>
        void LookAlong(Vector3 dir)
        {
            dir = MathUtil.Flat(dir);
            if (dir.sqrMagnitude < 0.0001f) return;
            shotLook = dir.normalized;
            shotLookUntil = Time.time + 0.8f;
        }

        /// <summary>
        /// Turn a stick direction into the shot: tilted at a target inside the narrow assist cone, else at the ground
        /// where the stick points (level ground gives a level shot; from high ground it tips down, from below it tips up).
        /// </summary>
        bool ManualAim(WeaponDefinition weapon, Vector3 dirXZ, float strength, out Vector3 dir, out Vector3 lob)
        {
            dir = Vector3.zero;
            lob = transform.position;
            if (weapon == null || dirXZ.sqrMagnitude < 0.0001f) return false;
            dirXZ = dirXZ.normalized;
            dir = dirXZ;
            if (weapon.kind != FireKind.Lob)
            {
                Targetable t = AutoAim.FindInCone(Soldier.Center, dirXZ, Soldier.team, Reach(weapon) + 1f, pitchAssistAngle, transform);
                if (t != null)
                {
                    WeaponHolder holder = Soldier.holder;
                    Vector3 muzzle = holder.muzzle != null ? holder.muzzle.position : Soldier.Center;
                    Vector3 to = t.AimPoint - muzzle;
                    float flat = MathUtil.Flat(to).magnitude;
                    if (flat > 0.5f) dir = (dirXZ * flat + Vector3.up * to.y).normalized;
                }
            }
            float far = Reach(weapon);
            float dist = Mathf.Lerp(far * 0.25f, far, Mathf.Clamp01(strength));
            if (weapon.kind != FireKind.Lob && dir == dirXZ)
            {
                DestructibleTerrain terrain = DestructibleTerrain.I;
                if (terrain != null)
                {
                    Vector3 spot = transform.position + dirXZ * dist;
                    float rise = terrain.SampleHeight(spot) - transform.position.y;
                    if (Mathf.Abs(rise) > 0.6f) dir = (dirXZ * dist + Vector3.up * rise).normalized;
                }
            }
            lob = transform.position + dirXZ * dist;
            return true;
        }

        // ------------------------------------------------------------------ interaction

        void UpdateInteraction(GameInput input)
        {
            IInteractable best = null;
            float bestDist = float.MaxValue;
            var list = WeaponPickup.Interactables;
            Vector3 p = transform.position;
            for (int i = 0; i < list.Count; i++)
            {
                IInteractable it = list[i];
                if (it == null || !it.CanInteract(Soldier)) continue;
                float d = Vector3.Distance(MathUtil.Flat(it.Position), MathUtil.Flat(p));
                if (d > it.Range || d >= bestDist) continue;
                bestDist = d;
                best = it;
            }
            CurrentInteractable = best;
            if (input.ConsumeAction() && best != null)
            {
                Vehicle vehicle = best as Vehicle;
                best.Interact(Soldier);
                if (vehicle != null && vehicle.Driver == Soldier) OnEnteredVehicle(vehicle);
            }
        }

        void OnEnteredVehicle(Vehicle vehicle)
        {
            Vehicle = vehicle;
            CurrentInteractable = null;
            lockTarget = null;
            lockByHand = false;
            if (aimIndicator != null) aimIndicator.Hide();
            if (GameCamera.I != null)
            {
                GameCamera.I.SetTarget(vehicle.transform, false);
                GameCamera.I.SetZoom(vehicle.cameraZoom);
                // a flying vehicle: keep looking at the ground under it
                DestructibleTerrain terrain = DestructibleTerrain.I;
                GameCamera.I.SetGroundLock(vehicle is HelicopterController, terrain != null ? terrain.transform.position.y : 0f);
            }
        }

        /// <summary>
        /// The camera stands back a little for guns that reach far (nothing up to 9 m, 15 % for the sniper's 15 m), so the dashed
        /// circle stays in the picture.
        /// </summary>
        static float FarSight(WeaponDefinition weapon)
        {
            return weapon == null ? 1f : 1f + 0.15f * Mathf.InverseLerp(9f, 15f, weapon.range);
        }

        void OnLeftVehicle()
        {
            lockTarget = null;
            if (GameCamera.I != null)
            {
                GameCamera.I.SetTarget(transform, false);
                GameCamera.I.SetZoom(1f);
                GameCamera.I.SetGroundLock(false, 0f);
            }
        }

        // ------------------------------------------------------------------ tank and helicopter

        void DriveVehicle(GameInput input)
        {
            Vehicle vehicle = Vehicle;
            Vector3 move = GameCamera.StickToWorld(input.Move);
            vehicle.SetDrive(move);

            WeaponHolder holder = vehicle.holder;
            WeaponDefinition weapon = holder.weapon;
            Vector3 origin = vehicle.transform.position;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null && vehicle is HelicopterController) origin.y = terrain.SampleHeight(origin);

            bool manual;
            Vector2 dir2;
            float strength;
            if (vehicle is HelicopterController)
            {
                // The nose gun is aimed for you: any thumb on the fire stick (tap, hold or drag) shoots the closest
                // target in range and stays on it; with nobody in range it fires ahead of the nose.
                if (aimIndicator != null) aimIndicator.Hide();
                bool pressed = input.FireHeld || input.MouseAimHeld;
                while (input.TryDequeueFire(out manual, out dir2, out strength)) pressed = true;
                if (pressed) VehicleFireAuto(vehicle, true);
                if (GameCamera.I != null) GameCamera.I.SetLook(Time.time < shotLookUntil ? shotLook : move * 0.7f);
                input.ConsumeSuper();
                CurrentInteractable = vehicle;
                if (input.ConsumeAction())
                {
                    vehicle.Exit();
                    Vehicle = null;
                    OnLeftVehicle();
                }
                return;
            }

            Vector3 aimDir;
            float aimStrength;
            bool aiming = ReadManualAim(input, origin, weapon, out aimDir, out aimStrength);
            bool stream = weapon != null && weapon.automatic;
            if (aiming)
            {
                vehicle.Aim(aimDir);
                if (aimIndicator != null) aimIndicator.Show(weapon, origin, aimDir, aimStrength, holder.Ammo >= 1 || (stream && holder.Bursting));
            }
            else if (aimIndicator != null) aimIndicator.Hide();

            if (GameCamera.I != null) GameCamera.I.SetLook(aiming ? aimDir : (Time.time < shotLookUntil ? shotLook : move * 0.7f));

            while (input.TryDequeueFire(out manual, out dir2, out strength))
            {
                if (manual)
                {
                    // letting go of the stick after a stream is not one more attack
                    if (stream && Time.time - lastStreamTime < 0.4f) continue;
                    vehicle.FireDirection(GameCamera.StickToWorld(dir2), strength);
                }
                else VehicleFireAuto(vehicle, false);
            }
            if (aiming && (stream || input.MouseAimHeld))
            {
                // an automatic gun fires for as long as the aim is held and walks its stream after the stick
                if (stream) lastStreamTime = Time.time;
                vehicle.FireDirection(aimDir, aimStrength);
            }
            else if (input.AutoFireHeld) VehicleFireAuto(vehicle, true);
            input.ConsumeSuper();

            CurrentInteractable = vehicle;
            if (input.ConsumeAction())
            {
                vehicle.Exit();
                Vehicle = null;
                OnLeftVehicle();
            }
        }

        void VehicleFireAuto(Vehicle vehicle, bool held)
        {
            WeaponHolder holder = vehicle.holder;
            if (holder.weapon == null) return;
            Vector3 from = vehicle.AimOrigin;
            float reach = holder.weapon.range + VehicleSlack;
            if (holder.Bursting)
            {
                // button held on an automatic gun: stay on the target, move on to the next when it is gone
                if (!held || !holder.weapon.automatic) return;
                Targetable current = holder.Following;
                if (current == null || MathUtil.Flat(current.AimPoint - from).magnitude - current.radius > reach + 1f)
                    current = AutoAim.Find(from, Soldier.team, reach, 2, vehicle.transform);
                if (current != null)
                {
                    vehicle.FireAtTarget(current);
                    LookAlong(current.AimPoint - from);
                }
                else vehicle.FireDirection(vehicle.AimForward, 0.7f);
                return;
            }
            if (!holder.CanFire) return;
            Targetable t = AutoAim.Find(from, Soldier.team, reach, 2, vehicle.transform);
            if (t != null)
            {
                if (vehicle.FireAtTarget(t))
                {
                    LookAlong(t.AimPoint - from);
                    if (held && holder.weapon.automatic) holder.Follow(t);
                }
            }
            else
            {
                vehicle.FireDirection(vehicle.AimForward, 0.7f);
            }
        }
    }
}
