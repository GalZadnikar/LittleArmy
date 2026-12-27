using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Bullets, rockets and lobbed grenades. Moves itself and sphere-casts each frame (no rigidbody), so fast shots never tunnel.
    /// Bullets chip the ground, explosive ones call Explosion.Detonate.
    /// A lobbed shot with a fuse (hand grenade) lands, bounces off ground and walls, rolls out and goes off a moment later;
    /// the circle on the ground follows it and shows who has to get out of there.
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        public TrailRenderer trail;
        [Tooltip("Hidden on impact while the trail fades out.")]
        public GameObject model;
        public ParticleSystem[] loopSystems;
        [Tooltip("Degrees per second the model tumbles (grenades).")]
        public float spin = 0f;
        [Tooltip("Ring shown where a lobbed shot will land (or around a grenade with a burning fuse).")]
        public GameObject landingMarkerPrefab;
        [Tooltip("The ring fills up while the fuse burns (LittleSoilders/ReviveRing shader).")]
        public bool markerFills;
        public float lingerAfterHit = 0.45f;
        [Header("Team tint (so you can read whose shot it is)")]
        public Renderer[] tintRenderers;
        public Color playerColor = new Color(1f, 0.85f, 0.4f, 1f);
        public Color enemyColor = new Color(1f, 0.28f, 0.22f, 1f);
        public float glow = 2.2f;
        [Tooltip("How visible the far end of the trail stays. 0 = fades out along its length (normal tracers), near 1 = a solid line that hangs in the air (sniper).")]
        [Range(0f, 1f)] public float trailEndAlpha = 0f;
        [Header("Toon bullet (materials with the LittleSoilders/Tracer shader)")]
        [Tooltip("Flat card with the bullet drawn on it; it is turned to the camera around the flight direction. Empty = an ordinary model.")]
        public Renderer card;
        [Tooltip("Parent of the card and the tail. It is turned along the bullet's path as the moving camera sees it, so a bullet never seems to slide sideways.")]
        public Transform visual;
        [Tooltip("Flat tail behind the bullet (a mesh, not a trail: it turns with the bullet).")]
        public Renderer tail;
        [Tooltip("Length of the tail in meters. It grows out of the barrel, it never sticks out behind the shooter.")]
        public float tailLength = 1f;
        [Tooltip("Shape of the bullet: how much of its length is the rounded point (1 = a ball, 0.3 = a long round with a short point).")]
        [Range(0.05f, 1f)] public float nose = 0.6f;
        [Tooltip("Width of the dark rim, as a share of the half width.")]
        [Range(0f, 0.9f)] public float rim = 0.34f;
        [Tooltip("How much of a white-hot middle the bullet has.")]
        [Range(0f, 1f)] public float hot = 0.5f;
        [ColorUsage(false, true)] public Color playerCore = new Color(4f, 1.48f, 0.06f, 1f);
        [ColorUsage(false, true)] public Color playerRim = new Color(2.4f, 0.07f, 0.01f, 1f);
        [ColorUsage(false, true)] public Color enemyCore = new Color(4f, 1.22f, 0.92f, 1f);
        [ColorUsage(false, true)] public Color enemyRim = new Color(1.6f, 0.01f, 0.03f, 1f);

        WeaponDefinition def;
        Transform owner;
        int team;
        Vector3 dir;
        float traveled;
        bool finished;

        // the way flown so far, for the tail (traveled is measured from the shooter, for the range)
        float flown;
        float maxRange;
        bool crit;

        // ---- a grenade with a fuse
        bool fused, touched;
        Vector3 vel;
        float grav, fuseLeft, airTime;
        float nextTick, nextBounceFx;
        Vector3 modelScale = Vector3.one;
        Renderer markerRenderer;
        MaterialPropertyBlock markerBlock;
        static readonly int FillId = Shader.PropertyToID("_Fill");
        static readonly int FillColorId = Shader.PropertyToID("_FillColor");
        /// <summary>Share of the speed along the ground that is left after a bounce, and how quickly it stops rolling.</summary>
        const float BounceKeep = 0.58f, RollBrake = 4.2f, GrenadeRadius = 0.15f;

        /// <summary>Every grenade with a fuse that has not gone off yet: bots run from these.</summary>
        public static readonly List<Projectile> Grenades = new List<Projectile>();
        /// <summary>Where it will go off, as far as anyone can tell: where it lies, or where it was thrown to.</summary>
        public Vector3 DangerPoint { get { return touched ? transform.position : lobEnd; } }
        public float DangerRadius { get { return def != null && def.explosion != null ? def.explosion.radius : 0f; } }
        public int Team { get { return team; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Grenades.Clear();
        }

        void Awake()
        {
            if (model != null) modelScale = model.transform.localScale;
        }

        void OnDisable()
        {
            Grenades.Remove(this);
        }

        bool lob;
        Vector3 lobStart, lobEnd;
        float lobT, lobDuration, lobArc;
        GameObject marker;

        int pierceLeft;
        readonly List<Transform> passed = new List<Transform>(4);
        // from the class and upgrades of whoever fired
        float damageMul = 1f, digMul = 1f;
        bool ownerIsPlayer;
        float fogStep;
        // auto-aimed bullets of some guns bend a little toward the target they were fired at
        Targetable homing;
        // meant for a fighter: it passes over a crate that lies on its side instead of going into it
        bool atFighter;
        float homingSpeed;
        float speed;

        static readonly RaycastHit[] hits = new RaycastHit[24];
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        static readonly int LengthRatioId = Shader.PropertyToID("_LengthRatio");
        static readonly int NoseId = Shader.PropertyToID("_Nose");
        static readonly int RimId = Shader.PropertyToID("_Rim");
        static readonly int HotId = Shader.PropertyToID("_Hot");
        MaterialPropertyBlock block;
        float tailWidth = -1f;

        /// <summary>
        /// <paramref name="homeOn"/>: the target this shot was auto-aimed at (it bends toward it if the gun has homing).
        /// <paramref name="late"/>: seconds the shot should already have been flying; it starts that far down its path.
        /// <paramref name="homingMul"/>: share of the gun's homing this shot gets.
        /// <paramref name="critical"/>: the roll said critical hit (decided when the round leaves the gun).
        /// </summary>
        public static void Launch(WeaponDefinition def, Vector3 origin, Vector3 direction, Transform owner, int team, Vector3 lobTarget, Targetable homeOn = null, float late = 0f, float homingMul = 1f, bool critical = false)
        {
            if (def == null || def.projectilePrefab == null) return;
            GameObject go = Pool.Spawn(def.projectilePrefab, origin, Quaternion.LookRotation(direction));
            Projectile p = go.GetComponent<Projectile>();
            if (p != null) p.Init(def, origin, direction, owner, team, lobTarget, homeOn, late, homingMul, critical);
        }

        void Init(WeaponDefinition weapon, Vector3 origin, Vector3 direction, Transform ownerRoot, int ownerTeam, Vector3 lobTarget, Targetable homeOn, float late, float homingMul, bool critical)
        {
            def = weapon;
            owner = ownerRoot;
            team = ownerTeam;
            dir = direction.normalized;
            crit = critical;
            flown = 0f;
            // the range counts from the shooter, not from the end of his barrel: a bullet dies on the circle around him
            traveled = owner != null ? Mathf.Max(0f, Vector3.Dot(MathUtil.Flat(origin - owner.position), MathUtil.Flat(dir).normalized)) : 0f;
            finished = false;
            lob = def.kind == FireKind.Lob;
            fused = lob && def.explosive && def.fuseTime > 0f;
            touched = false;
            homingSpeed = def.homing * homingMul;
            homing = !lob && homingSpeed > 0f ? homeOn : null;
            atFighter = homeOn != null && homeOn.soldier != null;
            speed = def.projectileSpeed * (def.speedJitter > 0f ? Random.Range(1f - def.speedJitter, 1f + def.speedJitter) : 1f);
            pierceLeft = def.pierce;
            damageMul = 1f;
            digMul = 1f;
            maxRange = def.range;
            Soldier shooter = owner != null ? owner.GetComponent<Soldier>() : null;
            ownerIsPlayer = shooter != null && shooter.isPlayer;
            if (shooter != null)
            {
                maxRange *= shooter.RangeMul;
                damageMul = shooter.Stats.damage;
                // the guns are tuned for the person playing; bots hit softer with the same gun
                if (!shooter.isPlayer && !def.explosive) damageMul *= BotRules.BulletDamage;
                digMul = shooter.Stats.dig;
                if (!def.explosive) pierceLeft += shooter.Stats.pierce;
            }
            else if (owner != null)
            {
                Vehicle vehicle = owner.GetComponent<Vehicle>();
                ownerIsPlayer = vehicle != null && vehicle.Driver != null && vehicle.Driver.isPlayer;
                // a bot behind the gun of a helicopter is no better than a bot with a rifle
                if (vehicle != null && vehicle.Driver != null && !vehicle.Driver.isPlayer && !def.explosive) damageMul *= BotRules.VehicleDamage;
            }
            // straight shots cut a path through the fog of war, starting at the barrel
            fogStep = 0f;
            if (!lob && FogRules.on) FogOfWar.Trail(origin);
            passed.Clear();

            if (model != null)
            {
                model.transform.localScale = modelScale;
                model.SetActive(true);
            }
            // a critical round is a size bigger
            if (visual != null) visual.localScale = Vector3.one * (crit ? 1.4f : 1f);
            // everyone who is not on the player's side shoots red
            bool friendly = team == Teams.Player || team == Teams.Neutral;
            Color tint = friendly ? playerColor : enemyColor;
            if (card != null)
            {
                if (block == null) block = new MaterialPropertyBlock();
                block.Clear();
                block.SetColor(CoreColorId, friendly ? playerCore : enemyCore);
                block.SetColor(RimColorId, friendly ? playerRim : enemyRim);
                // the outline is as thick at the tip as at the sides, whatever shape the bullet has
                Vector3 shape = card.transform.localScale;
                block.SetFloat(LengthRatioId, shape.z / Mathf.Max(0.01f, shape.x * 0.5f));
                block.SetFloat(NoseId, nose);
                block.SetFloat(RimId, rim);
                block.SetFloat(HotId, hot);
                card.SetPropertyBlock(block);
                if (tail != null)
                {
                    if (tailWidth < 0f) tailWidth = tail.transform.localScale.x;
                    tail.SetPropertyBlock(block);
                    GrowTail();
                }
                if (trail != null)
                {
                    trail.Clear();
                    trail.emitting = true;
                    trail.SetPropertyBlock(block);
                }
                FaceCamera();
            }
            else if (trail != null)
            {
                trail.Clear();
                trail.emitting = true;
                trail.startColor = tint;
                trail.endColor = new Color(tint.r, tint.g, tint.b, trailEndAlpha);
            }
            if (tintRenderers != null && tintRenderers.Length > 0)
            {
                if (block == null) block = new MaterialPropertyBlock();
                Color hdr = new Color(tint.r * glow, tint.g * glow, tint.b * glow, 1f);
                for (int i = 0; i < tintRenderers.Length; i++)
                {
                    if (tintRenderers[i] == null) continue;
                    tintRenderers[i].GetPropertyBlock(block);
                    block.SetColor(BaseColorId, hdr);
                    tintRenderers[i].SetPropertyBlock(block);
                }
            }
            if (loopSystems != null)
            {
                for (int i = 0; i < loopSystems.Length; i++)
                {
                    if (loopSystems[i] == null) continue;
                    loopSystems[i].Clear(true);
                    loopSystems[i].Play(true);
                }
            }

            if (lob)
            {
                lobStart = origin;
                Vector3 flat = MathUtil.Flat(lobTarget - origin);
                float dist = Mathf.Clamp(flat.magnitude, 1.5f, maxRange);
                Vector3 fdir = flat.sqrMagnitude > 0.001f ? flat.normalized : MathUtil.Flat(dir).normalized;
                Vector3 end = origin + fdir * dist;
                DestructibleTerrain terrain = DestructibleTerrain.I;
                end.y = terrain != null ? terrain.SampleHeight(end) : lobTarget.y;
                lobEnd = end;
                lobDuration = Mathf.Clamp(dist / Mathf.Max(1f, def.projectileSpeed), def.lobMinTime, def.lobMaxTime);
                lobArc = def.lobHeight * Mathf.Clamp(dist / Mathf.Max(1f, def.range), 0.45f, 1f);
                lobT = 0f;
                if (landingMarkerPrefab != null)
                {
                    marker = Pool.Spawn(landingMarkerPrefab, end + Vector3.up * 0.12f, Quaternion.identity);
                    float size = def.explosive ? def.explosion.radius * 2f : 2f;
                    marker.transform.localScale = new Vector3(size, size, size);
                    markerRenderer = markerFills ? marker.GetComponentInChildren<Renderer>() : null;
                    ShowFuse(0f);
                }
                if (fused) BeginThrow();
            }
            else if (late > 0f)
            {
                Step(late);
            }
        }

        void Update()
        {
            if (finished || def == null) return;
            if (fused) UpdateFused(Time.deltaTime);
            else if (lob) UpdateLob();
            else Step(Time.deltaTime);
        }

        /// <summary>
        /// Turn the flat bullet until it shows its face to the camera, and point it along its path as the camera sees that path.
        /// The camera follows the player: while he runs sideways, a bullet drawn along its true direction seems to slide across
        /// the screen at an angle. Drawn along (its speed - the camera's speed) it flies point first, whoever is moving.
        /// </summary>
        void FaceCamera()
        {
            Vector3 view = GameCamera.I != null ? GameCamera.I.transform.forward : Vector3.down;
            Vector3 along = dir;
            if (visual != null && Time.timeScale > 0.5f)
            {
                Vector3 seen = dir * speed - GameCamera.Velocity;
                if (seen.sqrMagnitude > 4f) along = seen.normalized;
            }
            Transform t = visual != null ? visual : card.transform;
            t.rotation = Quaternion.LookRotation(along, -view);
        }

        /// <summary>The tail comes out of the barrel with the bullet: no longer than the way flown so far.</summary>
        void GrowTail()
        {
            if (tail == null) return;
            tail.transform.localScale = new Vector3(tailWidth, 1f, Mathf.Clamp(flown, 0.02f, Mathf.Max(0.02f, tailLength)));
        }

        void Step(float dt)
        {
            float step = speed * dt;
            if (step <= 0f) return;
            Vector3 pos = transform.position;

            if (homing != null)
            {
                Vector3 to = homing.IsValid ? homing.AimPoint - pos : Vector3.zero;
                // it only bends toward what is still in front of it: once it is past, a miss stays a miss
                if (to.sqrMagnitude > 0.09f && Vector3.Angle(dir, to) < 40f)
                {
                    dir = Vector3.RotateTowards(dir, to.normalized, homingSpeed * Mathf.Deg2Rad * dt, 0f).normalized;
                    transform.rotation = Quaternion.LookRotation(dir);
                }
                else homing = null;
            }

            int n = Physics.SphereCastNonAlloc(pos, def.projectileRadius, dir, hits, step, GameLayers.HitMask, QueryTriggerInteraction.Ignore);
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (owner != null && c.transform.IsChildOf(owner)) continue;
                if (passed.Count > 0 && AlreadyPassed(c.transform)) continue;
                IDamageable d = c.GetComponentInParent<IDamageable>();
                if (d != null && team != Teams.Neutral && d.Team == team) continue; // no friendly fire
                if (d != null && !d.IsAlive && c.gameObject.layer == GameLayers.Character) continue; // a body that is still falling stops nothing
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = i;
                }
            }

            if (best >= 0)
            {
                RaycastHit h = hits[best];
                bool inside = h.distance <= 0f;
                Vector3 point = inside ? pos : h.point, normal = inside ? -dir : h.normal;
                Component victim = h.collider.GetComponentInParent<IDamageable>() as Component;
                if (!def.explosive && pierceLeft > 0 && victim != null && h.collider.gameObject.layer == GameLayers.Character)
                {
                    // a piercing round hurts this fighter and keeps going
                    pierceLeft--;
                    Transform through = victim.transform;
                    Hit(h.collider, point, normal);
                    passed.Add(through);
                }
                else
                {
                    Impact(h.collider, point, normal);
                    return;
                }
            }

            else if (!atFighter)
            {
                // a crate or a barrel on its side is lower than the barrel of a gun: a level shot at it counts all the same
                Vector3 at;
                DestructibleProp low = DestructibleProp.Below(pos, dir, step, def.projectileRadius, out at);
                if (low != null && low.Box != null && (owner == null || !low.transform.IsChildOf(owner)))
                {
                    Impact(low.Box, at, -dir);
                    return;
                }
            }

            transform.position = pos + dir * step;
            traveled += step;
            flown += step;
            if (card != null)
            {
                FaceCamera();
                GrowTail();
            }
            if (FogRules.on)
            {
                fogStep += step;
                if (fogStep >= 0.8f)
                {
                    fogStep = 0f;
                    FogOfWar.Trail(transform.position);
                }
            }
            if (traveled >= maxRange) Expire();
        }

        void UpdateLob()
        {
            lobT += Time.deltaTime / Mathf.Max(0.05f, lobDuration);
            float t = Mathf.Clamp01(lobT);
            Vector3 prev = transform.position;
            Vector3 pos = Vector3.Lerp(lobStart, lobEnd, t);
            pos.y += lobArc * 4f * t * (1f - t);

            Vector3 seg = pos - prev;
            float len = seg.magnitude;
            if (len > 0.0001f)
            {
                RaycastHit hit;
                if (t > 0.15f && Physics.Raycast(prev, seg / len, out hit, len, GameLayers.SolidMask, QueryTriggerInteraction.Ignore))
                {
                    Impact(hit.collider, hit.point, hit.normal);
                    return;
                }
                transform.rotation = Quaternion.LookRotation(seg / len);
            }
            transform.position = pos;
            if (model != null && spin != 0f) model.transform.Rotate(spin * Time.deltaTime, spin * 0.6f * Time.deltaTime, 0f, Space.Self);

            if (t >= 1f)
            {
                Vector3 p = lobEnd;
                if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p);
                Impact(null, p, Vector3.up);
            }
        }

        // ------------------------------------------------------------------ a grenade with a fuse

        /// <summary>
        /// Throw it so that it comes to rest at the target: it touches down short of it, by as much as it will still bounce and roll.
        /// </summary>
        void BeginThrow()
        {
            float time = Mathf.Max(0.1f, lobDuration);
            grav = 8f * lobArc / (time * time);
            // how far it still goes after touching down, for every meter per second it has along the ground
            float up = (4f * lobArc + Mathf.Max(0f, lobStart.y - lobEnd.y)) / time, along = 1f, after = 0f;
            for (int i = 0; i < 6; i++)
            {
                up *= def.bounce;
                along *= BounceKeep;
                if (up < 1.4f) break;
                after += along * 2f * up / grav;
            }
            after += along / RollBrake;
            // one that goes off on whoever it hits is thrown right at him, not short of him
            if (def.directDamage > 0f) after = 0f;
            Vector3 flat = MathUtil.Flat(lobEnd - lobStart);
            Vector3 toLanding = flat / (1f + after / time);
            Vector3 landing = lobStart + toLanding;
            landing.y = GroundAt(landing);
            vel = toLanding / time;
            vel.y = (landing.y - lobStart.y + 4f * lobArc) / time;
            fuseLeft = def.fuseTime;
            airTime = 0f;
            nextTick = 0f;
            nextBounceFx = 0f;
            if (!Grenades.Contains(this)) Grenades.Add(this);
        }

        static float GroundAt(Vector3 p)
        {
            return (DestructibleTerrain.I != null ? DestructibleTerrain.I.SampleHeight(p) : 0f) + GrenadeRadius;
        }

        void UpdateFused(float dt)
        {
            // short steps, so it bounces the same at 30 and at 120 frames a second
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.012f), 1, 10);
            for (int i = 0; i < steps; i++)
            {
                StepFused(dt / steps);
                if (!touched && airTime > 0.06f && def.directDamage > 0f && LandedOnSomebody()) return;
            }
            airTime += dt;
            // thrown over the edge of the world or stuck somewhere: the fuse burns anyway
            if (!touched && airTime > lobDuration * 1.6f + 0.5f) touched = true;

            Vector3 pos = transform.position;
            float speedNow = vel.magnitude;
            if (model != null) model.transform.Rotate(speedNow * 95f * dt, speedNow * 40f * dt, 0f, Space.Self);
            if (touched) fuseLeft -= dt;
            float burnt = touched ? 1f - Mathf.Clamp01(fuseLeft / Mathf.Max(0.05f, def.fuseTime)) : 0f;
            if (marker != null)
            {
                Vector3 at = touched ? pos : lobEnd;
                DestructibleTerrain terrain = DestructibleTerrain.I;
                Vector3 up = Vector3.up;
                if (terrain != null)
                {
                    at.y = terrain.SampleHeight(at);
                    if (HoleRules.HasLiquid) at.y = Mathf.Max(at.y, terrain.LiquidLevel);
                    else up = Vector3.Slerp(Vector3.up, terrain.SampleNormal(at.x, at.z), 0.6f);
                }
                marker.transform.SetPositionAndRotation(at + Vector3.up * 0.14f, Quaternion.FromToRotation(Vector3.up, up));
                ShowFuse(burnt);
            }
            if (touched)
            {
                // it swells and ticks, faster and faster
                if (model != null) model.transform.localScale = modelScale * (1f + 0.28f * Mathf.Abs(Mathf.Sin(burnt * burnt * 14f + burnt * 6f)));
                if (Time.time >= nextTick)
                {
                    nextTick = Time.time + Mathf.Lerp(0.26f, 0.09f, burnt);
                    Sfx.Play(SfxId.FuseTick, pos, 0.8f, 1f + burnt * 0.35f);
                }
                if (fuseLeft <= 0f)
                {
                    GameObject source = owner != null ? owner.gameObject : null;
                    Explosion.Detonate(pos + Vector3.up * 0.1f, def.explosion, source, team, def);
                    Finish();
                }
            }
        }

        static readonly Collider[] near = new Collider[12];

        /// <summary>Right on somebody, before it touched anything else: no waiting for the fuse. His circle was on the ground all the way.</summary>
        bool LandedOnSomebody()
        {
            Vector3 pos = transform.position;
            int n = Physics.OverlapSphereNonAlloc(pos, GrenadeRadius + 0.12f, near, 1 << GameLayers.Character, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (owner != null && near[i].transform.IsChildOf(owner)) continue;
                Soldier s = near[i].GetComponentInParent<Soldier>();
                if (s == null || !s.IsAlive || s.team == team) continue;
                GameObject source = owner != null ? owner.gameObject : null;
                var info = new DamageInfo();
                info.amount = def.directDamage;
                info.point = pos;
                info.direction = MathUtil.Flat(vel).normalized;
                info.source = source;
                info.team = team;
                info.weapon = def;
                s.health.TakeDamage(info);
                Explosion.Detonate(pos, def.explosion, source, team, def);
                Finish();
                return true;
            }
            return false;
        }

        void ShowFuse(float burnt)
        {
            if (markerRenderer == null) return;
            if (markerBlock == null) markerBlock = new MaterialPropertyBlock();
            bool friendly = team == Teams.Player || team == Teams.Neutral;
            Color c = friendly ? new Color(1f, 0.86f, 0.4f, 0.55f) : new Color(1f, 0.25f, 0.18f, 0.75f);
            Color f = friendly ? new Color(1f, 0.72f, 0.1f, 1f) : new Color(1f, 0.08f, 0.04f, 1f);
            markerBlock.SetFloat(FillId, burnt);
            markerBlock.SetColor(BaseColorId, c);
            markerBlock.SetColor(FillColorId, f);
            markerRenderer.SetPropertyBlock(markerBlock);
        }

        void StepFused(float dt)
        {
            if (dt <= 0f) return;
            Vector3 pos = transform.position, before = pos;
            vel.y -= grav * dt;
            Vector3 move = vel * dt;
            float len = move.magnitude;
            RaycastHit hit;
            // walls, crates, towers, trees
            if (len > 0.0001f && Physics.SphereCast(pos, GrenadeRadius * 0.9f, move / len, out hit, len + 0.02f, GameLayers.StructureMask, QueryTriggerInteraction.Ignore) && hit.distance > 0f)
            {
                pos += move / len * Mathf.Max(0f, hit.distance - 0.02f);
                float into = Vector3.Dot(vel, hit.normal);
                if (into < 0f)
                {
                    Vector3 slide = vel - hit.normal * into;
                    float back = -into * def.bounce;
                    if (hit.normal.y > 0.6f && back < 1.4f) back = 0f;
                    vel = slide * (hit.normal.y > 0.6f && back <= 0f ? Mathf.Exp(-RollBrake * dt) : 0.8f) + hit.normal * back;
                    Touch(hit.point, -into, SfxId.ImpactHard);
                }
            }
            else pos += move;

            float ground = GroundAt(pos);
            if (pos.y < ground)
            {
                DestructibleTerrain terrain = DestructibleTerrain.I;
                Vector3 n = terrain != null ? terrain.SampleNormal(pos.x, pos.z) : Vector3.up;
                if (ground - pos.y > 0.4f && n.y < 0.8f)
                {
                    // ran into a cliff: back where it came from
                    Vector3 away = MathUtil.Flat(n).normalized;
                    pos = new Vector3(before.x, Mathf.Max(pos.y, GroundAt(before)), before.z);
                    float into = Vector3.Dot(vel, away);
                    if (into < 0f)
                    {
                        vel -= away * (into * (1f + def.bounce));
                        Touch(pos, -into, SfxId.ImpactDirt);
                    }
                }
                else
                {
                    pos.y = ground;
                    float into = Vector3.Dot(vel, n);
                    if (into < 0f)
                    {
                        Vector3 slide = vel - n * into;
                        float back = -into * def.bounce;
                        if (back >= 1.4f) vel = slide * BounceKeep + n * back;
                        else
                        {
                            // it stays down: roll out, downhill if there is a slope
                            vel = MathUtil.Flat(slide) * Mathf.Exp(-RollBrake * dt) + MathUtil.Flat(n) * (14f * dt);
                        }
                        Touch(pos, -into, SfxId.ImpactDirt);
                    }
                }
            }
            transform.position = pos;
        }

        /// <summary>It touched something: the fuse starts with the first touch. <paramref name="force"/>: how hard, in m/s.</summary>
        void Touch(Vector3 point, float force, SfxId sound)
        {
            touched = true;
            if (force < 2.5f || Time.time < nextBounceFx) return;
            nextBounceFx = Time.time + 0.06f;
            Sfx.Play(sound, point, Mathf.Clamp(force / 14f, 0.25f, 0.9f), 1.5f);
            if (sound == SfxId.ImpactDirt) Vfx.Spawn(VfxId.DustStep, point, Quaternion.identity, Mathf.Clamp(force / 9f, 0.6f, 1.6f));
        }

        // ------------------------------------------------------------------ hits

        bool AlreadyPassed(Transform t)
        {
            for (int i = 0; i < passed.Count; i++)
            {
                if (passed[i] != null && t.IsChildOf(passed[i])) return true;
            }
            return false;
        }

        void Impact(Collider col, Vector3 point, Vector3 normal)
        {
            transform.position = point;
            Hit(col, point, normal);
            Finish();
        }

        /// <summary>The same spot on the screen, but nearer to the camera: seen from above, an effect at the point of the hit would be half inside the body.</summary>
        static Vector3 InFront(Vector3 point)
        {
            if (GameCamera.I == null) return point;
            return point + (GameCamera.I.transform.position - point).normalized * 0.9f;
        }

        /// <summary>Damage and effects of touching something; the projectile itself carries on or is finished by the caller.</summary>
        void Hit(Collider col, Vector3 point, Vector3 normal)
        {
            GameObject source = owner != null ? owner.gameObject : null;

            if (def.explosive)
            {
                Explosion.Detonate(point + normal * 0.1f, def.explosion, source, team, def);
            }
            else if (col != null)
            {
                IDamageable d = col.GetComponentInParent<IDamageable>();
                int layer = col.gameObject.layer;
                if (d != null)
                {
                    // some guns hit softer far away (SMG, shotgun), the sniper hits harder
                    float reach = maxRange > 0.01f ? Mathf.Clamp01(traveled / maxRange) : 0f;
                    float falloff = def.falloffStart >= 0.999f ? 1f : Mathf.Lerp(1f, def.falloffEnd, Mathf.Clamp01((reach - def.falloffStart) / Mathf.Max(0.01f, 1f - def.falloffStart)));
                    DamageInfo info = new DamageInfo();
                    info.amount = def.damage * damageMul * falloff;
                    if (passed.Count > 0 && def.pierceDamageMul < 1f) info.amount *= Mathf.Pow(def.pierceDamageMul, passed.Count);
                    info.point = point;
                    info.direction = dir;
                    info.source = source;
                    info.team = team;
                    info.impulse = def.knockback;
                    info.weapon = def;
                    info.dig = digMul;
                    if (crit && (layer == GameLayers.Character || layer == GameLayers.Vehicle))
                    {
                        info.amount *= Mathf.Max(1f, def.critMul);
                        info.impulse *= 1.5f;
                        info.crit = true;
                        Vfx.Spawn(VfxId.CritHit, InFront(point), Quaternion.LookRotation(dir), 1f);
                        Sfx.Play(SfxId.Crit, point);
                        if (ownerIsPlayer)
                        {
                            GameFeel.HitStop(0.03f);
                            GameCamera.Shake(0.1f);
                        }
                    }
                    d.TakeDamage(info);
                    if (layer == GameLayers.Character)
                    {
                        Vfx.Spawn(def.hitVfx != VfxId.None ? def.hitVfx : VfxId.ImpactBody, InFront(point), Quaternion.LookRotation(dir), def.impactScale);
                        if (ownerIsPlayer)
                        {
                            if (def.hitStop > 0f) GameFeel.HitStop(def.hitStop);
                            if (def.hitShake > 0f) GameCamera.Shake(def.hitShake);
                        }
                    }
                    else
                    {
                        Vfx.Spawn(VfxId.ImpactHard, point, Quaternion.LookRotation(normal), def.impactScale);
                        Sfx.Play(SfxId.ImpactHard, point);
                    }
                    if (def.impactExtraVfx != VfxId.None) Vfx.Spawn(def.impactExtraVfx, point, Quaternion.LookRotation(normal), def.impactExtraScale);
                }
                else if (layer == GameLayers.Ground)
                {
                    DestructibleTerrain terrain = DestructibleTerrain.I;
                    Color c = new Color(0.6f, 0.45f, 0.3f);
                    if (terrain != null)
                    {
                        c = terrain.ParticleColorAt(point);
                        // bullets only scuff the surface; real holes are for explosives
                        if (def.chipRadius > 0f && HoleRules.bulletsDig) terrain.Carve(point, def.chipRadius * digMul, def.chipDepth * digMul, 0f, false, 0.45f);
                    }
                    Vfx.SpawnTinted(VfxId.ImpactDirt, point, Quaternion.identity, def.impactScale, c);
                    if (def.impactExtraVfx != VfxId.None) Vfx.Spawn(def.impactExtraVfx, point + Vector3.up * 0.1f, Quaternion.LookRotation(Vector3.up), def.impactExtraScale);
                    Sfx.Play(SfxId.ImpactDirt, point);
                }
                else
                {
                    Vfx.Spawn(VfxId.ImpactHard, point, Quaternion.LookRotation(normal), def.impactScale);
                    if (def.impactExtraVfx != VfxId.None) Vfx.Spawn(def.impactExtraVfx, point, Quaternion.LookRotation(normal), def.impactExtraScale);
                    Sfx.Play(SfxId.ImpactHard, point);
                }
            }
        }

        void Expire()
        {
            if (def.explosive)
            {
                GameObject source = owner != null ? owner.gameObject : null;
                Explosion.Detonate(transform.position, def.explosion, source, team, def);
            }
            Finish();
        }

        void Finish()
        {
            if (finished) return;
            finished = true;
            Grenades.Remove(this);
            if (marker != null)
            {
                Pool.Despawn(marker);
                marker = null;
                markerRenderer = null;
            }
            if (model != null) model.SetActive(false);
            if (trail != null) trail.emitting = false;
            bool linger = trail != null;
            if (loopSystems != null)
            {
                for (int i = 0; i < loopSystems.Length; i++)
                {
                    if (loopSystems[i] == null) continue;
                    loopSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    linger = true;
                }
            }
            if (linger) Pool.Despawn(gameObject, lingerAfterHit);
            else Pool.Despawn(gameObject);
        }
    }
}
