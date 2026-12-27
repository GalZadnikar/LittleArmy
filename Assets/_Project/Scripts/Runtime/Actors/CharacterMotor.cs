using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Snappy top-down movement on a CharacterController: acceleration, gravity, knockback and facing.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class CharacterMotor : MonoBehaviour
    {
        public float speed = 6.2f;
        public float acceleration = 60f;
        public float deceleration = 70f;
        public float turnSpeed = 1080f;
        public float gravity = -30f;
        [Tooltip("Speed given to loose objects the character walks into.")]
        public float pushSpeed = 2.5f;

        public float SpeedMul { get; set; }
        public Vector3 Velocity { get { return planar; } }
        /// <summary>What hits and recoil are doing to him right now (m/s along the ground, it fades within a moment).</summary>
        public Vector3 Push { get { return knock; } }
        public float Speed01 { get { return speed > 0f ? Mathf.Clamp01(planar.magnitude / speed) : 0f; } }
        public bool Grounded { get { return cc != null && cc.isGrounded; } }
        /// <summary>How deep he stands in water right now, in meters (hole mode Water). It slows him, see <see cref="WadeSpeed"/>.</summary>
        public float WaterDepth { get; private set; }
        public bool InWater { get { return WaterDepth > 0.08f; } }
        /// <summary>Raised when the character touches down after a real fall; the value is the downward speed in m/s.</summary>
        public event System.Action<float> Landed;
        public CharacterController Controller { get { return cc; } }
        /// <summary>The move input right now (-1..1 on the ground plane), before speed and acceleration.</summary>
        public Vector3 Desired { get { return desired; } }
        /// <summary>Being moved along a fixed line (climbing a ladder): input, gravity and pushes do nothing until it ends.</summary>
        public bool OnRail { get { return railCount > 0; } }
        /// <summary>Set by a moving lift every frame it carries this character.</summary>
        public float RidingUntil { get; set; }
        [Tooltip("Stand still while a lift carries you (bots, so they do not walk off it).")]
        public bool holdOnLift;

        CharacterController cc;
        Vector3 desired;
        Vector3 planar;
        Vector3 knock;
        float vy;
        Vector3 lockDir;
        float lockUntil;
        float airTime;
        Vector3 carry;
        readonly Vector3[] rail = new Vector3[3];
        int railCount, railIndex;
        float railSpeed;
        Vector3 railFacing;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            SpeedMul = 1f;
        }

        public void SetMove(Vector3 dirXZ)
        {
            desired = Vector3.ClampMagnitude(MathUtil.Flat(dirXZ), 1f);
        }

        /// <summary>Look this way for a while even when moving elsewhere (shooting, aiming).</summary>
        public void Face(Vector3 dirXZ, float holdSeconds)
        {
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude < 0.0001f) return;
            lockDir = dirXZ.normalized;
            lockUntil = Time.time + holdSeconds;
        }

        public void SnapFacing(Vector3 dirXZ)
        {
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dirXZ.normalized);
        }

        public void AddKnockback(Vector3 velocity)
        {
            if (railCount > 0) return;
            knock += MathUtil.Flat(velocity);
            if (velocity.y > 0f) vy = Mathf.Max(vy, velocity.y);
        }

        public void Stop()
        {
            desired = Vector3.zero;
            planar = Vector3.zero;
            knock = Vector3.zero;
            carry = Vector3.zero;
            vy = 0f;
            airTime = 0f;
            WaterDepth = 0f;
        }

        /// <summary>
        /// Stay inside this circle for now, whatever the input says (the small deck of a watchtower). Call it every frame.
        /// A hard push (a blast, a heavy round) still throws him out of it.
        /// </summary>
        public void Leash(Vector3 center, float radius)
        {
            leashCenter = center;
            leashRadius = radius;
            leashUntil = Time.time + 0.1f;
        }

        Vector3 leashCenter;
        float leashRadius, leashUntil;

        /// <summary>Moved by something under the feet (a lift): applied with the next step.</summary>
        public void Carry(Vector3 delta)
        {
            carry += delta;
        }

        /// <summary>Go through up to three points in a straight line each, ignoring collisions (a ladder). Facing stays on <paramref name="facing"/>.</summary>
        public void BeginRail(Vector3 a, Vector3 b, Vector3 c, float speed, Vector3 facing)
        {
            rail[0] = a;
            rail[1] = b;
            rail[2] = c;
            railCount = 3;
            railIndex = 0;
            railSpeed = Mathf.Max(0.5f, speed);
            railFacing = MathUtil.Flat(facing).normalized;
            knock = Vector3.zero;
            carry = Vector3.zero;
            vy = 0f;
            airTime = 0f;
            if (cc != null) cc.enabled = false;
        }

        /// <summary>Drop off the rail where you are (shot off the ladder).</summary>
        public void CancelRail()
        {
            if (railCount == 0) return;
            railCount = 0;
            if (cc != null && enabled) cc.enabled = true;
        }

        void UpdateRail(float dt)
        {
            Vector3 p = transform.position;
            float left = railSpeed * dt;
            while (left > 0f && railIndex < railCount)
            {
                Vector3 to = rail[railIndex];
                float d = Vector3.Distance(p, to);
                if (d <= left)
                {
                    p = to;
                    left -= d;
                    railIndex++;
                }
                else
                {
                    p = Vector3.MoveTowards(p, to, left);
                    left = 0f;
                }
            }
            transform.position = p;
            // legs keep moving while climbing
            planar = railFacing * (speed * 0.6f);
            if (railFacing != Vector3.zero)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(railFacing), turnSpeed * dt);
            if (railIndex >= railCount)
            {
                railCount = 0;
                vy = -4f;
                if (cc != null) cc.enabled = true;
            }
        }

        public void Teleport(Vector3 position)
        {
            CancelRail();
            bool was = cc.enabled;
            cc.enabled = false;
            transform.position = position;
            cc.enabled = was;
            Stop();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || cc == null) return;
            if (railCount > 0)
            {
                UpdateRail(dt);
                return;
            }
            if (!cc.enabled) return;

            WaterDepth = FeetUnderWater();
            float wade = WadeSpeed(WaterDepth);
            Vector3 target = desired * (speed * SpeedMul * wade);
            if (holdOnLift && Time.time < RidingUntil) target = Vector3.zero;
            float rate = target.sqrMagnitude > 0.01f ? acceleration : deceleration;
            planar = Vector3.MoveTowards(planar, target, rate * dt);

            if (cc.isGrounded && vy < 0f)
            {
                if (airTime > 0.25f && vy < -6f && Landed != null) Landed(-vy);
                airTime = 0f;
                vy = -4f;
            }
            else
            {
                airTime += dt;
                vy += gravity * dt;
            }

            knock = Vector3.Lerp(knock, Vector3.zero, 1f - Mathf.Exp(-7f * dt));
            Vector3 step = (planar + knock * wade) * dt;
            if (Time.time < leashUntil && knock.sqrMagnitude < 16f)
            {
                Vector3 off = MathUtil.Flat(transform.position + step - leashCenter);
                if (off.sqrMagnitude > leashRadius * leashRadius)
                    step = MathUtil.Flat(leashCenter + off.normalized * leashRadius - transform.position);
            }
            cc.Move(step + Vector3.up * (vy * dt) + carry);
            carry = Vector3.zero;
            // slipped through the ground (it was rebuilt under him in the same moment): back on top of it
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null && terrain.Ready && transform.position.y < terrain.transform.position.y + terrain.bedrockY - 1.5f)
            {
                Vector3 p = transform.position;
                p.y = terrain.transform.position.y + terrain.SampleHeight(p) + 0.1f;
                Teleport(p);
                return;
            }

            Vector3 face = Time.time < lockUntil ? lockDir : (planar.sqrMagnitude > 0.3f ? planar.normalized : Vector3.zero);
            if (face != Vector3.zero)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), turnSpeed * dt);
        }

        // ------------------------------------------------------------------ water

        // how deep, and what is left of the speed there: ankle, knee, hip, chest
        static readonly float[] WadeDepth = { 0.05f, 0.2f, 0.4f, 0.7f, 1f };
        static readonly float[] WadeShare = { 1f, 0.84f, 0.66f, 0.47f, 0.36f };

        /// <summary>
        /// Share of the normal speed left in water this deep (meters). Water stops nobody: it slows, and the deeper the slower.
        /// The same numbers go into the bots' path finding, so they wade when that is quicker than walking around.
        /// </summary>
        public static float WadeSpeed(float depth)
        {
            if (depth <= WadeDepth[0]) return 1f;
            for (int i = 1; i < WadeDepth.Length; i++)
            {
                if (depth <= WadeDepth[i]) return Mathf.Lerp(WadeShare[i - 1], WadeShare[i], (depth - WadeDepth[i - 1]) / (WadeDepth[i] - WadeDepth[i - 1]));
            }
            return WadeShare[WadeShare.Length - 1];
        }

        /// <summary>How far his feet are under the water. Measured at the feet, so a bridge or a tower over the water is dry.</summary>
        float FeetUnderWater()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null || HoleRules.mode != HoleMode.Water) return 0f;
            Vector3 p = transform.position;
            float under = terrain.LiquidLevel - p.y;
            return under > 0f && terrain.WaterDepth(p.x, p.z) > 0f ? under : 0f;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Rigidbody rb = hit.rigidbody;
            if (rb == null || rb.isKinematic || hit.moveDirection.y < -0.3f) return;
            Vector3 push = MathUtil.Flat(hit.moveDirection) * pushSpeed;
            Vector3 v = rb.linearVelocity;
            if (Vector3.Dot(v, push.normalized) < pushSpeed)
            {
                v.x = push.x;
                v.z = push.z;
                rb.linearVelocity = v;
            }
        }
    }
}
