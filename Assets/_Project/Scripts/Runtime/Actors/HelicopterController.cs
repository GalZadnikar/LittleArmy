using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Drivable helicopter. It hovers a few meters over the ground, so it flies over walls, mounds, holes and water.
    /// Left stick flies (it can strafe), the fire stick aims the nose gun down at the ground. Without a pilot it lands
    /// where it is. Shots from the ground can hit it; ground explosions mostly cannot reach it.
    /// </summary>
    public class HelicopterController : Vehicle
    {
        [Header("Helicopter parts")]
        [Tooltip("Leans into the flight direction.")]
        public Transform tilt;
        public Transform mainRotor;
        public Transform tailRotor;
        [Tooltip("Flat marker kept on the ground under the helicopter while it is in the air.")]
        public Transform groundMarker;
        public WeaponDefinition gun;

        [Header("Flight")]
        public float maxSpeed = 9.5f;
        public float acceleration = 16f;
        [Tooltip("Height of the skids above the ground while flying.")]
        public float hoverHeight = 3.4f;
        public float climbSpeed = 5f;
        public float turnSpeed = 300f;
        [Tooltip("Lean in degrees at full speed.")]
        public float maxLean = 16f;
        public float rotorSpeed = 1500f;

        [Header("Destroyed")]
        public ExplosionSpec deathExplosion = new ExplosionSpec();
        [Tooltip("The smaller blasts that go off around the wreck right after it hits the ground.")]
        public ExplosionSpec secondaryExplosion = new ExplosionSpec();
        public int secondaryBlasts = 4;
        [Tooltip("Seconds the wreck keeps burning and smoking.")]
        public float burnTime = 7f;
        [Tooltip("Share of the pilot's health lost when the helicopter is shot down.")]
        public float crashDamage = 0.35f;

        public override Vector3 AimForward { get { return MathUtil.Flat(transform.forward).normalized; } }
        public override Vector3 AimOrigin { get { return transform.position + Vector3.up * 0.6f; } }
        public override bool Airborne { get { return IsOccupied || transform.position.y - groundY > 0.6f; } }
        /// <summary>High enough that getting out means jumping.</summary>
        bool HighUp { get { return transform.position.y - groundY > 1.3f; } }
        public override string Prompt { get { return IsOccupied ? (HighUp ? "JUMP" : "EXIT") : enterPrompt; } }

        /// <summary>An empty helicopter that is still coming down cannot be boarded: nobody climbs back in mid-air by tapping twice.</summary>
        public override bool CanInteract(Soldier who)
        {
            if (!IsOccupied && HighUp) return false;
            return base.CanInteract(who);
        }
        public override float GrassPushRadius { get { return Airborne ? 3f : 0f; } }

        Vector3 drive;
        Vector3 velocity;
        float groundY;
        float verticalVel;
        Vector3 faceDir;
        float faceHoldUntil;
        float rotor;
        float rotorRate;
        Vector3 spawnPos;
        Quaternion spawnRot;
        float nextDust, nextSmoke;
        float kick, kickVel;
        bool crashing;
        float crashSpin;
        float nextCrashFx;
        float burnUntil;

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (holder == null) holder = GetComponent<WeaponHolder>();
            if (targetable == null) targetable = GetComponent<Targetable>();
            holder.ownerRoot = transform;
        }

        void Start()
        {
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            faceDir = transform.forward;
            groundY = transform.position.y;
            health.team = Teams.Neutral;
            health.Damaged += OnDamaged;
            health.Died += OnDied;
            holder.Shot += OnShot;
            if (gun != null) holder.Equip(gun);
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
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude < 0.0001f) return;
            faceDir = dirXZ.normalized;
            faceHoldUntil = Time.time + 1.2f;
        }

        /// <summary>How far ahead of the helicopter the gun points for this stick deflection (0..1).</summary>
        public float AimDistance(float strength)
        {
            float range = holder != null && holder.weapon != null ? holder.weapon.range : 14f;
            return Mathf.Lerp(range * 0.3f, range * 0.85f, Mathf.Clamp01(strength));
        }

        public override bool FireDirection(Vector3 dirXZ, float strength)
        {
            if (IsWreck || holder.weapon == null) return false;
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude < 0.0001f) return false;
            dirXZ.Normalize();
            // the gun points down at the ground: the farther the stick is pulled, the farther ahead the rounds land
            Vector3 point = transform.position + dirXZ * AimDistance(strength);
            DestructibleTerrain terrain = DestructibleTerrain.I;
            point.y = (terrain != null ? terrain.SampleHeight(point) : groundY) + 0.8f;
            if (holder.Bursting)
            {
                // already firing: walk the stream over the ground to where the stick points now
                if (!holder.weapon.automatic) return false;
                Aim(dirXZ);
                holder.SteerAt(point, point);
                return true;
            }
            if (!FireAtPoint(point)) return false;
            if (holder.weapon.automatic) holder.SteerAt(point, point);
            return true;
        }

        public override bool FireAtPoint(Vector3 point)
        {
            if (IsWreck || !holder.CanFire) return false;
            TurnToShot(point);
            return holder.TryFireAt(point, point);
        }

        public override bool FireAtTarget(Targetable target)
        {
            if (target == null || IsWreck || holder.weapon == null) return false;
            if (holder.Bursting)
            {
                // already firing: stay on this one
                if (!holder.weapon.automatic) return false;
                Aim(target.transform.position - transform.position);
                holder.Follow(target);
                return true;
            }
            if (!holder.CanFire) return false;
            Vector3 from = holder.muzzle != null ? holder.muzzle.position : transform.position;
            Vector3 point = holder.AimAt(target, from, holder.weapon);
            TurnToShot(point);
            return holder.TryFireAt(point, point, target);
        }

        void TurnToShot(Vector3 point)
        {
            Vector3 flat = MathUtil.Flat(point - transform.position);
            if (flat.sqrMagnitude < 0.01f) return;
            Aim(flat);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat.normalized), 120f);
        }

        // ------------------------------------------------------------------ seat

        public override void Enter(Soldier who)
        {
            if (IsOccupied || IsWreck || who == null) return;
            Driver = who;
            who.SetInVehicle(true, who.transform.position);
            health.team = who.team;
            holder.team = who.team;
            holder.leadTargets = who.isPlayer;
            if (targetable != null)
            {
                targetable.team = who.team;
                targetable.enabled = true;
            }
            Sfx.Play(SfxId.EnterVehicle, transform.position, 1f, 1.5f);
            Vfx.Spawn(VfxId.DustPoof, transform.position + Vector3.up * 0.2f, Quaternion.identity, 1.8f);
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
            if (HighUp)
            {
                // in the air: jump out of the side door, keep some of the helicopter's speed and drop to the ground.
                // The helicopter drifts on and sets down by itself.
                Vector3 side = JumpSide();
                Vector3 door = transform.position + side * 1.5f + Vector3.down * 0.3f;
                who.SetInVehicle(false, door);
                who.motor.AddKnockback(velocity * 0.9f + side * 4.5f + Vector3.up * 3.5f);
                who.motor.SnapFacing(velocity.sqrMagnitude > 1f ? velocity : side);
                who.Shield(1.1f, false);
                Vfx.Spawn(VfxId.DustStep, door, Quaternion.identity, 2f);
            }
            else
            {
                who.SetInVehicle(false, FindExitPoint(2.4f, 3f));
            }
            Sfx.Play(SfxId.ExitVehicle, transform.position, 1f, 1.4f);
        }

        /// <summary>Which door to jump from: the side with ground a soldier can stand on, the right one if both are fine.</summary>
        Vector3 JumpSide()
        {
            Vector3 right = MathUtil.Flat(transform.right).normalized;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null) return right;
            Vector3 a = transform.position + right * 2.2f, b = transform.position - right * 2.2f;
            bool badA = terrain.IsHazard(a.x, a.z) || terrain.IsSolidWall(a.x, a.z);
            bool badB = terrain.IsHazard(b.x, b.z) || terrain.IsSolidWall(b.x, b.z);
            return badA && !badB ? -right : right;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector3 p = transform.position;
            bool flying = IsOccupied && !IsWreck;

            // ---- across the ground
            Vector3 want = flying ? drive * maxSpeed : Vector3.zero;
            // with nobody at the stick it does not stop dead: it glides on for a few meters while it comes down
            velocity = Vector3.MoveTowards(velocity, want, (flying ? acceleration : acceleration * 0.45f) * dt);
            p += velocity * dt;
            if (terrain != null)
            {
                // stay over the arena
                Vector2 half = terrain.HalfSize;
                float margin = terrain.rimWidth + 1.5f;
                Vector3 c = terrain.transform.position;
                float beforeX = p.x, beforeZ = p.z;
                p.x = Mathf.Clamp(p.x, c.x - half.x + margin, c.x + half.x - margin);
                p.z = Mathf.Clamp(p.z, c.z - half.y + margin, c.z + half.y - margin);
                if (p.x != beforeX) velocity.x = 0f;
                if (p.z != beforeZ) velocity.z = 0f;
            }

            // ---- height: hover over the highest ground nearby, or sink down and land
            groundY = GroundUnder(p, terrain);
            if (crashing)
            {
                // shot down: spins out of the sky trailing fire and smoke
                verticalVel -= 19f * dt;
                p.y += verticalVel * dt;
                transform.Rotate(0f, crashSpin * dt, 0f, Space.World);
                if (Time.time >= nextCrashFx)
                {
                    nextCrashFx = Time.time + 0.06f;
                    Vfx.Spawn(VfxId.SmokeBurst, p + Vector3.up * 1.1f, Quaternion.identity, 1.2f);
                    if (Random.value < 0.4f) Vfx.Spawn(VfxId.ExplosionSmall, p + Random.insideUnitSphere * 1.3f + Vector3.up, Quaternion.identity, 0.75f);
                }
                if (p.y <= groundY + 0.05f)
                {
                    p.y = groundY + 0.05f;
                    crashing = false;
                    verticalVel = 0f;
                    velocity = Vector3.zero;
                    transform.position = p;
                    HitTheGround(p);
                }
            }
            else
            {
                float targetY = flying ? HighGround(p, terrain) + hoverHeight + Mathf.Sin(Time.time * 2.1f) * 0.1f : LandingHeight(p);
                p.y = Mathf.SmoothDamp(p.y, targetY, ref verticalVel, flying ? 0.32f : 0.7f, climbSpeed * 2f, dt);
            }
            transform.position = p;

            // ---- facing: where it shoots, else where it flies
            Vector3 face = Time.time < faceHoldUntil ? faceDir : (velocity.sqrMagnitude > 1.5f ? velocity.normalized : Vector3.zero);
            if (flying && face != Vector3.zero)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), turnSpeed * dt);

            // ---- lean into the flight, kick back on shots
            kick = MathUtil.Spring(kick, 0f, ref kickVel, 180f, 16f, dt);
            if (tilt != null)
            {
                Vector3 local = transform.InverseTransformDirection(velocity) / Mathf.Max(0.1f, maxSpeed);
                Quaternion lean = Quaternion.Euler(local.z * maxLean + kick, 0f, -local.x * maxLean);
                // falling out of the sky: nose down, rolled over
                if (crashing) lean = Quaternion.Euler(38f, 0f, 28f);
                else if (IsWreck) lean = Quaternion.Euler(4f, 0f, 16f);
                tilt.localRotation = Quaternion.Slerp(tilt.localRotation, lean, 1f - Mathf.Exp(-8f * dt));
            }

            // ---- rotors
            float wantRate = IsWreck ? 0f : (flying || p.y - groundY > 0.4f ? 1f : 0f);
            rotorRate = Mathf.MoveTowards(rotorRate, wantRate, dt * (wantRate > rotorRate ? 1.6f : 0.5f));
            rotor += rotorSpeed * rotorRate * dt;
            if (mainRotor != null) mainRotor.localRotation = Quaternion.Euler(0f, rotor, 0f);
            if (tailRotor != null) tailRotor.localRotation = Quaternion.Euler(0f, 0f, rotor * 1.7f);

            // ---- marker on the ground under it
            if (groundMarker != null)
            {
                bool up = p.y - groundY > 0.7f && !IsWreck;
                if (groundMarker.gameObject.activeSelf != up) groundMarker.gameObject.SetActive(up);
                if (up)
                {
                    float level = groundY;
                    if (HoleRules.HasLiquid && terrain != null) level = Mathf.Max(level, terrain.LiquidLevel);
                    groundMarker.position = new Vector3(p.x, level + 0.07f, p.z);
                    groundMarker.rotation = Quaternion.identity;
                }
            }

            // ---- rotor wash and damage smoke
            if (rotorRate > 0.6f && Time.time >= nextDust && p.y - groundY < 6f)
            {
                nextDust = Time.time + 0.16f;
                Vector2 r = Random.insideUnitCircle * 1.6f;
                Vfx.Spawn(VfxId.DustStep, new Vector3(p.x + r.x, groundY + 0.1f, p.z + r.y), Quaternion.identity, 2.4f);
            }
            if ((IsWreck || health.Normalized < 0.4f) && Time.time >= nextSmoke)
            {
                bool burning = IsWreck && !crashing && Time.time < burnUntil;
                nextSmoke = Time.time + (burning ? 0.22f : (IsWreck ? 0.5f : 0.3f));
                Vfx.Spawn(burning ? VfxId.SmokeBig : VfxId.SmokeBurst, p + Vector3.up * 1.2f, Quaternion.identity, burning ? 0.9f : 0.8f);
                if (burning && Random.value < 0.5f)
                {
                    Vector3 r = Random.insideUnitSphere;
                    Vfx.Spawn(VfxId.LavaBurn, p + new Vector3(r.x * 1.3f, 0.5f + Mathf.Abs(r.y), r.z * 1.3f), Quaternion.identity, 1.3f);
                }
            }
        }

        static float GroundUnder(Vector3 p, DestructibleTerrain terrain)
        {
            return terrain != null ? terrain.SampleHeight(p) : 0f;
        }

        /// <summary>Highest ground around a point, so the helicopter rises before it reaches a mound.</summary>
        static float HighGround(Vector3 p, DestructibleTerrain terrain)
        {
            if (terrain == null) return 0f;
            float h = terrain.SampleHeight(p);
            const float r = 2.2f;
            h = Mathf.Max(h, terrain.SampleHeight(p.x + r, p.z));
            h = Mathf.Max(h, terrain.SampleHeight(p.x - r, p.z));
            h = Mathf.Max(h, terrain.SampleHeight(p.x, p.z + r));
            h = Mathf.Max(h, terrain.SampleHeight(p.x, p.z - r));
            // water and lava count as ground level: never dip into a flooded hole
            if (HoleRules.HasLiquid) h = Mathf.Max(h, terrain.LiquidLevel);
            return h;
        }

        /// <summary>Whatever is under the helicopter to set down on: ground, a wall top, the water surface.</summary>
        float LandingHeight(Vector3 p)
        {
            float y = groundY;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null && HoleRules.HasLiquid) y = Mathf.Max(y, terrain.LiquidLevel);
            RaycastHit hit;
            if (Physics.SphereCast(p + Vector3.up * 1.5f, 0.8f, Vector3.down, out hit, 30f, GameLayers.StructureMask, QueryTriggerInteraction.Ignore))
                y = Mathf.Max(y, hit.point.y);
            return y + 0.05f;
        }

        // ------------------------------------------------------------------ events

        void OnShot(WeaponDefinition def, Vector3 dir)
        {
            // a stream is many small kicks, a burst a few big ones
            kickVel -= def.automatic ? 9f : 26f;
            Vector3 muzzle = holder.muzzle != null ? holder.muzzle.position : transform.position;
            Quaternion look = Quaternion.LookRotation(dir);
            Vfx.Spawn(def.muzzleVfx, muzzle, look, def.muzzleScale);
            Vfx.Spawn(VfxId.MuzzleFlash, muzzle, look, def.muzzleScale);
            if (def.casingVfx != VfxId.None)
                Vfx.Spawn(def.casingVfx, muzzle - dir * 0.6f, Quaternion.LookRotation(transform.right + Vector3.down * 0.4f), 1f);
            Sfx.Play(def.fireSfx, muzzle, def.fireVolume, def.firePitch);
            if (def.muzzleLight > 0f) GameFeel.Flash(muzzle, new Color(1f, 0.82f, 0.45f), def.muzzleLight, 5f, 0.07f);
            if (IsOccupied && Driver.isPlayer)
            {
                GameCamera.Kick(-dir, def.cameraKick);
                GameCamera.Shake(def.cameraShake);
            }
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash(1f);
            kickVel += Random.Range(-40f, 40f);
            bool mine = IsOccupied && Driver.isPlayer;
            DamageNumbers.Hit(transform, 2f, info.amount, mine ? DamageNumbers.Style.PlayerHurt : (info.explosive ? DamageNumbers.Style.Explosive : DamageNumbers.Style.Normal), false, info.crit);
            if (mine)
            {
                GameCamera.ShakeHurt(info.amount * 0.6f);
                if (Hud.I != null) Hud.I.HurtFlash(Mathf.Clamp01(info.amount / 800f));
            }
            Sfx.Play(SfxId.ImpactHard, transform.position, 0.8f);
        }

        void OnDied(DamageInfo info)
        {
            if (IsWreck) return;
            IsWreck = true;
            // the hit that kills it: fireball, shock ring and metal in the air
            Vector3 at = transform.position + Vector3.up * 0.9f;
            Vfx.Spawn(VfxId.ExplosionBig, at, Quaternion.identity, 1.5f);
            Vfx.Spawn(VfxId.Fireball, at, Quaternion.identity, 1.5f);
            Vfx.Spawn(VfxId.MetalBurst, at, Quaternion.identity, 1.5f);
            Vfx.Spawn(VfxId.GibsMetal, at, Quaternion.identity, 1.4f);
            Vfx.Spawn(VfxId.ShockRing, at, Quaternion.LookRotation(Vector3.up), 2.4f);
            Sfx.Play(SfxId.ExplosionBig, at);
            GameCamera.ShakeAt(at, 0.85f, 36f);
            GameFeel.Flash(at, new Color(1f, 0.7f, 0.3f), 14f, 18f, 0.35f);
            Soldier who = Driver;
            if (who != null)
            {
                bool wasPlayer = who.isPlayer;
                Exit();
                DamageInfo eject = new DamageInfo();
                eject.amount = who.health.maxHealth * crashDamage;
                eject.point = who.transform.position;
                eject.direction = Vector3.zero;
                eject.explosive = true;
                eject.team = Teams.Neutral;
                // jumping out shields him for a moment; the crash itself still hurts
                who.health.invulnerable = false;
                who.health.TakeDamage(eject);
                // thrown clear: what follows on the ground should not finish him off
                who.Shield(1.6f);
                if (wasPlayer && Hud.I != null) Hud.I.Toast("SHOT DOWN!", new Color(1f, 0.45f, 0.3f));
            }
            if (targetable != null) targetable.enabled = false;
            drive = Vector3.zero;
            crashing = transform.position.y - groundY > 0.5f;
            crashSpin = (Random.value < 0.5f ? -1f : 1f) * Random.Range(420f, 620f);
            // a short kick upwards before it drops
            verticalVel = crashing ? 3.5f : 0f;
            SetTint(new Color(0.16f, 0.15f, 0.15f, 1f), true);
            if (!crashing) HitTheGround(transform.position);
            StartCoroutine(RespawnLater());
        }

        /// <summary>The wreck is on the ground: the big blast, then a string of smaller ones around it, then it burns.</summary>
        void HitTheGround(Vector3 p)
        {
            Explosion.Detonate(p + Vector3.up * 0.5f, deathExplosion, null, Teams.Neutral, null);
            Vfx.Spawn(VfxId.Fireball, p + Vector3.up, Quaternion.identity, 2f);
            Vfx.Spawn(VfxId.MetalBurst, p + Vector3.up * 0.6f, Quaternion.identity, 1.8f);
            Vfx.Spawn(VfxId.GibsMetal, p + Vector3.up * 0.6f, Quaternion.identity, 1.6f);
            Vfx.Spawn(VfxId.SmokeBig, p + Vector3.up * 1.2f, Quaternion.identity, 1.6f);
            Vfx.Spawn(VfxId.ShockRing, p + Vector3.up * 0.3f, Quaternion.LookRotation(Vector3.up), 3.2f);
            // the rotor does not survive this
            if (mainRotor != null) mainRotor.gameObject.SetActive(false);
            if (tailRotor != null) tailRotor.gameObject.SetActive(false);
            burnUntil = Time.time + burnTime;
            StartCoroutine(SecondaryBlasts(p));
        }

        IEnumerator SecondaryBlasts(Vector3 center)
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            for (int i = 0; i < secondaryBlasts; i++)
            {
                yield return new WaitForSeconds(Random.Range(0.14f, 0.34f));
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(1.4f, 3.6f);
                Vector3 q = center + new Vector3(r.x, 0f, r.y);
                if (terrain != null) q.y = terrain.SampleHeight(q);
                Explosion.Detonate(q + Vector3.up * 0.3f, secondaryExplosion, null, Teams.Neutral, null);
                Vfx.Spawn(VfxId.MetalBurst, q + Vector3.up * 0.5f, Quaternion.identity, 1.1f);
            }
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
            Vector3 p = spawnPos;
            if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p) + 0.05f;
            transform.SetPositionAndRotation(p, spawnRot);
            velocity = Vector3.zero;
            verticalVel = 0f;
            crashing = false;
            IsWreck = false;
            burnUntil = 0f;
            if (mainRotor != null) mainRotor.gameObject.SetActive(true);
            if (tailRotor != null) tailRotor.gameObject.SetActive(true);
            if (tilt != null) tilt.localRotation = Quaternion.identity;
            SetTint(Color.white, false);
            health.team = Teams.Neutral;
            health.ResetHealth();
            if (gun != null) holder.Equip(gun);
            Vfx.Spawn(VfxId.Respawn, p + Vector3.up * 0.3f, Quaternion.identity, 1.8f);
            Sfx.Play(SfxId.Respawn, p);
        }
    }
}
