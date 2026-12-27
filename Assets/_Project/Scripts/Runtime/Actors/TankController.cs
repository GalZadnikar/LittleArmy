using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Drivable tank. Hop in with the action button: the stick steers the hull, the fire stick swings the turret and fires shells.
    /// It plows through brick walls, flattens crates, leaves track marks and blows up big when destroyed.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class TankController : Vehicle
    {
        [Header("Tank parts")]
        [Tooltip("Leans with the ground and rocks on recoil.")]
        public Transform tilt;
        public Transform turret;
        public WeaponDefinition cannon;

        [Header("Drive")]
        public float maxSpeed = 3.5f;
        public float acceleration = 9f;
        public float turnSpeed = 190f;
        public float turretTurnSpeed = 480f;
        public float gravity = -30f;

        [Header("Crush")]
        public float crushRadius = 1.35f;
        public float crushForward = 1.25f;
        public float runOverDamage = 450f;

        [Header("Destroyed")]
        public ExplosionSpec deathExplosion = new ExplosionSpec();

        public override Vector3 AimForward { get { return TurretForward; } }
        public Vector3 TurretForward
        {
            get { return turret != null ? MathUtil.Flat(turret.forward).normalized : transform.forward; }
        }

        CharacterController cc;
        Vector3 drive;
        float speed;
        float vy;
        Vector3 turretAim;
        float turretHoldUntil;
        Vector3 spawnPos;
        Quaternion spawnRot;

        float recoil, recoilVel;
        float pitchKick, pitchKickVel;
        float hop, hopVel;
        Quaternion groundRotation = Quaternion.identity;
        Vector3 turretBasePos;
        Vector3 lastTrackPos;
        float nextCrush, nextDust, nextSmoke, nextRunOver;
        static readonly Collider[] buffer = new Collider[48];

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (health == null) health = GetComponent<Health>();
            if (holder == null) holder = GetComponent<WeaponHolder>();
            if (targetable == null) targetable = GetComponent<Targetable>();
            holder.ownerRoot = transform;
            if (turret != null) turretBasePos = turret.localPosition;
        }

        void Start()
        {
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            lastTrackPos = transform.position;
            turretAim = transform.forward;
            health.team = Teams.Neutral;
            health.Damaged += OnDamaged;
            health.Died += OnDied;
            holder.Shot += OnShot;
            if (cannon != null) holder.Equip(cannon);
            if (targetable != null)
            {
                targetable.health = health;
                targetable.enabled = false;
            }
            if (WorldBars.I != null) WorldBars.I.Register(this);
        }

        // ------------------------------------------------------------------ driver API

        public override void SetDrive(Vector3 moveXZ)
        {
            drive = Vector3.ClampMagnitude(MathUtil.Flat(moveXZ), 1f);
        }

        public override void Aim(Vector3 dirXZ)
        {
            AimTurret(dirXZ);
        }

        public override bool FireDirection(Vector3 dirXZ, float strength)
        {
            return FireAt(dirXZ, false);
        }

        public override bool FireAtPoint(Vector3 point)
        {
            Vector3 from = holder.muzzle != null ? holder.muzzle.position : AimOrigin;
            return FireAt(point - from, true);
        }

        public void AimTurret(Vector3 dirXZ)
        {
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude < 0.0001f) return;
            turretAim = dirXZ.normalized;
            turretHoldUntil = Time.time + 1.6f;
        }

        public bool FireAt(Vector3 direction, bool usePitch)
        {
            if (IsWreck || !holder.CanFire || direction.sqrMagnitude < 0.0001f) return false;
            Vector3 flat = MathUtil.Flat(direction).normalized;
            Vector3 d = usePitch ? direction.normalized : flat;
            AimTurret(flat);
            SnapTurret(0.75f);
            return holder.TryFire(d, transform.position + flat * holder.weapon.range * 0.7f);
        }

        // ------------------------------------------------------------------ seat

        public override void Enter(Soldier who)
        {
            if (IsOccupied || IsWreck || who == null) return;
            Driver = who;
            who.SetInVehicle(true, who.transform.position);
            health.team = who.team;
            holder.team = who.team;
            if (targetable != null)
            {
                targetable.team = who.team;
                targetable.enabled = true;
            }
            hopVel = 3.2f;
            Sfx.Play(SfxId.EnterVehicle, transform.position);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.2f, Quaternion.identity, 1.4f);
        }

        public override void Exit()
        {
            if (!IsOccupied) return;
            Soldier who = Driver;
            Driver = null;
            drive = Vector3.zero;
            holder.CancelBurst();
            health.team = Teams.Neutral;
            if (targetable != null) targetable.enabled = false;
            who.SetInVehicle(false, FindExitPoint(2.3f, 2.9f));
            hopVel = 2f;
            Sfx.Play(SfxId.ExitVehicle, transform.position);
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 want = IsOccupied && !IsWreck ? drive : Vector3.zero;
            float targetSpeed = 0f;
            if (want.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(want.normalized);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * dt);
                float align = Vector3.Dot(transform.forward, want.normalized);
                targetSpeed = maxSpeed * want.magnitude * Mathf.SmoothStep(0f, 1f, (align - 0.1f) / 0.7f);
                // it drives through water too, slower the deeper it is (it stands higher than a soldier, so it loses less)
                DestructibleTerrain ground = DestructibleTerrain.I;
                if (ground != null) targetSpeed *= Mathf.Lerp(1f, CharacterMotor.WadeSpeed(ground.WaterDepth(transform.position.x, transform.position.z)), 0.75f);
            }
            speed = Mathf.MoveTowards(speed, targetSpeed, acceleration * dt);

            if (cc.isGrounded && vy < 0f) vy = -4f;
            else vy += gravity * dt;
            Vector3 before = transform.position;
            if (cc.enabled) cc.Move(transform.forward * (speed * dt) + Vector3.up * (vy * dt));
            float moved = MathUtil.Flat(transform.position - before).magnitude / dt;
            if (moved < speed * 0.35f) speed = Mathf.Min(speed, moved + 1f); // blocked: do not build up speed against a wall

            UpdateTilt(dt);
            UpdateTurret(dt);
            if (!IsWreck)
            {
                if (moved > 1f)
                {
                    Crush(moved);
                    Tracks(moved);
                }
                if (health.Normalized < 0.4f && Time.time >= nextSmoke)
                {
                    nextSmoke = Time.time + 0.35f;
                    Vfx.Spawn(VfxId.SmokeBurst, transform.position + Vector3.up * 1.6f, Quaternion.identity, 0.7f);
                }
            }
            else if (Time.time >= nextSmoke)
            {
                nextSmoke = Time.time + 0.5f;
                Vfx.Spawn(VfxId.SmokeBurst, transform.position + Vector3.up * 1.4f, Quaternion.identity, 0.9f);
            }
        }

        void UpdateTilt(float dt)
        {
            if (tilt == null) return;
            Vector3 n = Vector3.up;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null)
            {
                Vector3 p = transform.position;
                Vector3 f = transform.forward * 1.1f, r = transform.right * 0.8f;
                n = terrain.SampleNormal(p.x, p.z)
                    + terrain.SampleNormal(p.x + f.x, p.z + f.z) + terrain.SampleNormal(p.x - f.x, p.z - f.z)
                    + terrain.SampleNormal(p.x + r.x, p.z + r.z) + terrain.SampleNormal(p.x - r.x, p.z - r.z);
                n.Normalize();
            }
            pitchKick = MathUtil.Spring(pitchKick, 0f, ref pitchKickVel, 160f, 14f, dt);
            hop = MathUtil.Spring(hop, 0f, ref hopVel, 220f, 16f, dt);
            Vector3 localN = transform.InverseTransformDirection(n);
            Quaternion target = Quaternion.FromToRotation(Vector3.up, localN);
            Vector3 aimLocal = transform.InverseTransformDirection(TurretForward);
            Quaternion kick = Quaternion.AngleAxis(pitchKick, Vector3.Cross(Vector3.up, aimLocal));
            groundRotation = Quaternion.Slerp(groundRotation, target, 1f - Mathf.Exp(-9f * dt));
            tilt.localRotation = groundRotation * kick;
            tilt.localPosition = new Vector3(0f, Mathf.Max(-0.1f, hop), 0f);
            tilt.localScale = new Vector3(1f - hop * 0.15f, 1f + hop * 0.3f, 1f - hop * 0.15f);
        }

        void UpdateTurret(float dt)
        {
            if (turret == null) return;
            Vector3 world = Time.time < turretHoldUntil ? turretAim : transform.forward;
            Vector3 local = turret.parent.InverseTransformDirection(world);
            local.y = 0f;
            if (local.sqrMagnitude > 0.0001f)
                turret.localRotation = Quaternion.RotateTowards(turret.localRotation, Quaternion.LookRotation(local.normalized), turretTurnSpeed * dt);
            recoil = MathUtil.Spring(recoil, 0f, ref recoilVel, 190f, 17f, dt);
            turret.localPosition = turretBasePos + turret.localRotation * new Vector3(0f, 0f, Mathf.Clamp(recoil, -0.6f, 0.3f));
        }

        void SnapTurret(float amount)
        {
            if (turret == null) return;
            Vector3 local = turret.parent.InverseTransformDirection(turretAim);
            local.y = 0f;
            if (local.sqrMagnitude < 0.0001f) return;
            turret.localRotation = Quaternion.Slerp(turret.localRotation, Quaternion.LookRotation(local.normalized), amount);
        }

        void Crush(float moved)
        {
            if (Time.time < nextCrush) return;
            nextCrush = Time.time + 0.04f;
            Vector3 c = transform.position + transform.forward * crushForward + Vector3.up * 0.9f;
            int n = Physics.OverlapSphereNonAlloc(c, crushRadius, buffer, GameLayers.StructureMask | GameLayers.CharacterMask | GameLayers.DebrisMask, QueryTriggerInteraction.Ignore);
            bool hitBrick = false;
            for (int i = 0; i < n; i++)
            {
                Collider col = buffer[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;

                Brick brick = col.GetComponent<Brick>();
                if (brick != null)
                {
                    if (brick.Attached)
                    {
                        Vector3 v = transform.forward * (moved + 2.5f) + Vector3.up * 2.5f + Random.insideUnitSphere * 1.5f;
                        brick.Detach(v, false);
                        hitBrick = true;
                    }
                    continue;
                }

                CarvableBlock block = col.GetComponentInParent<CarvableBlock>();
                if (block != null)
                {
                    if (block.CarveAt(transform.position + transform.forward * (crushForward + 0.5f), 1.25f, true)) hitBrick = true;
                    continue;
                }

                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                    rb.AddForce((transform.forward + Vector3.up * 0.35f) * (moved * rb.mass * 0.5f), ForceMode.Impulse);

                Health h = col.GetComponentInParent<Health>();
                if (h == null || h == health || !h.IsAlive) continue;
                if (h.GetComponent<DestructibleProp>() != null || h.GetComponent<DestructibleTree>() != null)
                {
                    DamageInfo crush = new DamageInfo();
                    crush.amount = 99999f;
                    crush.point = col.bounds.center;
                    crush.direction = transform.forward;
                    crush.source = gameObject;
                    crush.team = health.team;
                    h.TakeDamage(crush);
                }
                else if (Time.time >= nextRunOver && Teams.Hostile(h.team, health.team) && IsOccupied)
                {
                    nextRunOver = Time.time + 0.5f;
                    DamageInfo hit = new DamageInfo();
                    hit.amount = runOverDamage;
                    hit.point = col.bounds.center;
                    hit.direction = (transform.forward + transform.right * Random.Range(-0.6f, 0.6f)).normalized;
                    hit.source = Driver != null ? Driver.gameObject : gameObject;
                    hit.team = health.team;
                    hit.impulse = 9f;
                    h.TakeDamage(hit);
                    GameFeel.HitStop(0.04f);
                }
            }
            if (hitBrick)
            {
                speed *= 0.9f;
                Sfx.Play(SfxId.BrickBreak, c, 0.9f);
                Vfx.Spawn(VfxId.BrickDust, c, Quaternion.identity, 1.2f);
                if (IsOccupied && Driver.isPlayer) GameCamera.Shake(0.16f);
            }
        }

        void Tracks(float moved)
        {
            if (Time.time >= nextDust)
            {
                nextDust = Time.time + 0.13f;
                Vfx.Spawn(VfxId.DustStep, transform.position - transform.forward * 1.2f + Vector3.up * 0.1f, Quaternion.identity, 1.8f);
            }
            if (Vector3.Distance(lastTrackPos, transform.position) < 0.55f) return;
            lastTrackPos = transform.position;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null) return;
            Vector3 r = transform.right * 0.78f;
            terrain.Stain(transform.position + r, 0.5f, 0.55f);
            terrain.Stain(transform.position - r, 0.5f, 0.55f);
        }

        // ------------------------------------------------------------------ events

        void OnShot(WeaponDefinition def, Vector3 dir)
        {
            recoilVel -= 7f;
            pitchKickVel -= 80f;
            Vector3 muzzle = holder.muzzle != null ? holder.muzzle.position : transform.position + Vector3.up * 1.6f;
            Vfx.Spawn(def.muzzleVfx, muzzle, Quaternion.LookRotation(dir), def.muzzleScale);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.15f, Quaternion.identity, 1.6f);
            Sfx.Play(def.fireSfx, muzzle, def.fireVolume, def.firePitch);
            GameFeel.Flash(muzzle, new Color(1f, 0.8f, 0.5f), 6f, 9f, 0.12f);
            if (IsOccupied && Driver.isPlayer)
            {
                GameCamera.Kick(-dir, def.cameraKick);
                GameCamera.Shake(def.cameraShake);
                GameCamera.FovPunch(0.8f);
            }
            speed = Mathf.Max(0f, speed - 1.5f);
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash(1f);
            pitchKickVel += Random.Range(-30f, 30f);
            hopVel += 0.6f;
            bool mine = IsOccupied && Driver.isPlayer;
            DamageNumbers.Hit(transform, 2.6f, info.amount, mine ? DamageNumbers.Style.PlayerHurt : (info.explosive ? DamageNumbers.Style.Explosive : DamageNumbers.Style.Normal), false, info.crit);
            if (mine)
            {
                GameCamera.ShakeHurt(info.amount * 0.5f);
                if (Hud.I != null) Hud.I.HurtFlash(Mathf.Clamp01(info.amount / 900f));
            }
            Sfx.Play(SfxId.ImpactHard, transform.position, 0.8f);
        }

        void OnDied(DamageInfo info)
        {
            if (IsWreck) return;
            IsWreck = true;
            Explosion.Detonate(transform.position + Vector3.up * 0.8f, deathExplosion, info.source, Teams.Neutral, null);
            Soldier who = Driver;
            if (who != null)
            {
                bool wasPlayer = who.isPlayer;
                Exit();
                DamageInfo eject = new DamageInfo();
                eject.amount = who.health.maxHealth * 0.3f;
                eject.point = who.transform.position;
                eject.direction = (who.transform.position - transform.position).normalized;
                eject.explosive = true;
                eject.impulse = 9f;
                eject.team = Teams.Neutral;
                who.health.TakeDamage(eject);
                if (wasPlayer && Hud.I != null) Hud.I.Toast("TANK DESTROYED", new Color(1f, 0.45f, 0.3f));
            }
            if (targetable != null) targetable.enabled = false;
            speed = 0f;
            SetTint(new Color(0.16f, 0.15f, 0.15f, 1f), true);
            StartCoroutine(RespawnLater());
        }

        IEnumerator RespawnLater()
        {
            yield return new WaitForSeconds(respawnDelay);
            Vfx.Spawn(VfxId.SmokeBurst, transform.position + Vector3.up, Quaternion.identity, 2f);
            if (!respawns)
            {
                Destroy(gameObject);
                yield break;
            }
            cc.enabled = false;
            Vector3 p = spawnPos;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p) + 0.1f;
            transform.SetPositionAndRotation(p, spawnRot);
            cc.enabled = true;
            vy = 0f;
            IsWreck = false;
            SetTint(Color.white, false);
            health.team = Teams.Neutral;
            health.ResetHealth();
            if (cannon != null) holder.Equip(cannon);
            hopVel = 4f;
            Vfx.Spawn(VfxId.Respawn, p + Vector3.up * 0.3f, Quaternion.identity, 1.8f);
            Sfx.Play(SfxId.Respawn, p);
        }
    }
}
