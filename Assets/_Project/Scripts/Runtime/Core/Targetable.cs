using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Anything auto-aim can lock on. Priority 0 = fighters, 1 = dummies, 2 = props.</summary>
    public class Targetable : MonoBehaviour
    {
        public static readonly List<Targetable> All = new List<Targetable>();

        public int team = Teams.Neutral;
        public int priority = 0;
        public float aimHeight = 0.8f;
        public float radius = 0.5f;
        public Health health;
        [Tooltip("Set on fighters, so tall grass can hide them from auto-aim and bots.")]
        public Soldier soldier;

        /// <summary>
        /// Hidden from this viewer: in tall grass, or under the fog of war.
        /// <paramref name="fogView"/> = how much farther than normal the viewer sees through fog (a soldier's FogViewMul).
        /// </summary>
        public bool HiddenFrom(int viewerTeam, Vector3 viewerPos, float fogView = 1f)
        {
            if (soldier != null && !soldier.VisibleTo(viewerTeam, viewerPos)) return true;
            return FogOfWar.Hides(viewerPos, transform.position, fogView);
        }

        /// <summary>
        /// Set on things that can be knocked over (crates, barrels): aim at the middle of what is really there. Their own position is the
        /// middle of the underside, which is somewhere else entirely once they lie on their side.
        /// </summary>
        [System.NonSerialized] public Collider body;

        public Vector3 AimPoint { get { return body != null ? body.bounds.center : transform.position + Vector3.up * aimHeight; } }
        /// <summary>The place on the map it stands (or lies) at.</summary>
        public Vector3 Spot { get { return body != null ? new Vector3(body.bounds.center.x, transform.position.y, body.bounds.center.z) : transform.position; } }
        public bool IsValid { get { return isActiveAndEnabled && (health == null || health.IsAlive); } }
        /// <summary>How it is moving right now (m/s), smoothed over a few frames. Shots are aimed ahead by this.</summary>
        public Vector3 Velocity { get; private set; }

        Vector3 lastPosition;
        bool hasLast;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            hasLast = false;
            Velocity = Vector3.zero;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 p = transform.position;
            if (hasLast)
            {
                Vector3 v = (p - lastPosition) / dt;
                // a respawn or a teleport is not movement
                if (v.sqrMagnitude > 900f) v = Vector3.zero;
                Velocity = Vector3.Lerp(Velocity, v, Mathf.Clamp01(dt * 12f));
            }
            lastPosition = p;
            hasLast = true;
        }

        void OnDisable()
        {
            All.Remove(this);
        }
    }

    public static class AutoAim
    {
        /// <summary>How well whoever is aiming sees through fog: the soldier himself, or the driver of the vehicle.</summary>
        static float FogView(Transform shooter)
        {
            if (shooter == null || !FogRules.on) return 1f;
            Soldier s = shooter.GetComponent<Soldier>();
            if (s == null)
            {
                Vehicle v = shooter.GetComponent<Vehicle>();
                if (v != null) s = v.Driver;
            }
            return s != null ? s.FogViewMul : 1f;
        }

        /// <summary>
        /// Nearest valid hostile target in range. Fighters beat dummies beat props; a visible target beats a hidden one.
        /// <paramref name="current"/> is the target right now: he keeps it until somebody is clearly closer.
        /// </summary>
        public static Targetable Find(Vector3 origin, int myTeam, float range, int maxPriority, Transform ignoreRoot, Targetable current = null)
        {
            Targetable best = null;
            float bestScore = float.MaxValue;
            float fogView = FogView(ignoreRoot);
            var all = Targetable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Targetable t = all[i];
                if (t == null || !t.IsValid) continue;
                if (t.priority > maxPriority) continue;
                if (t.team == myTeam && myTeam != Teams.Neutral) continue;
                if (ignoreRoot != null && t.transform.IsChildOf(ignoreRoot)) continue;
                if (t.HiddenFrom(myTeam, origin, fogView)) continue;

                Vector3 to = t.AimPoint - origin;
                to.y = 0f;
                float dist = to.magnitude - t.radius;
                if (dist > range) continue;

                float score = (t == current ? dist * 0.8f - 0.8f : dist) + t.priority * 1000f;
                if (t.priority < 2)
                {
                    // hidden behind ground or a wall: still valid, but a visible one wins
                    if (Physics.Linecast(origin, t.AimPoint, GameLayers.SolidMask, QueryTriggerInteraction.Ignore)) score += 7f;
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }

        /// <summary>
        /// The target somebody means who points in this direction: the one closest to the line, the nearer one of two on the same line,
        /// and a barrel only when no enemy is around there.
        /// </summary>
        public static Targetable Pick(Vector3 origin, Vector3 dirXZ, int myTeam, float range, float halfAngleDeg, Transform ignoreRoot)
        {
            Targetable best = null;
            float bestScore = float.MaxValue;
            float fogView = FogView(ignoreRoot);
            var all = Targetable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Targetable t = all[i];
                if (t == null || !t.IsValid) continue;
                if (t.team == myTeam && myTeam != Teams.Neutral) continue;
                if (ignoreRoot != null && t.transform.IsChildOf(ignoreRoot)) continue;
                if (t.HiddenFrom(myTeam, origin, fogView)) continue;
                Vector3 to = t.AimPoint - origin;
                to.y = 0f;
                float dist = to.magnitude;
                if (dist < 0.01f || dist - t.radius > range) continue;
                float angle = Mathf.Max(0f, Vector3.Angle(dirXZ, to) - Mathf.Atan2(t.radius, dist) * Mathf.Rad2Deg);
                if (angle > halfAngleDeg) continue;
                float score = angle + dist * 0.6f + t.priority * 60f;
                if (score >= bestScore) continue;
                bestScore = score;
                best = t;
            }
            return best;
        }

        /// <summary>Target closest to the aim direction inside a narrow cone, used to tilt manual shots up or down.</summary>
        public static Targetable FindInCone(Vector3 origin, Vector3 dirXZ, int myTeam, float range, float halfAngleDeg, Transform ignoreRoot)
        {
            Targetable best = null;
            float bestAngle = halfAngleDeg;
            float fogView = FogView(ignoreRoot);
            var all = Targetable.All;
            for (int i = 0; i < all.Count; i++)
            {
                Targetable t = all[i];
                if (t == null || !t.IsValid) continue;
                if (t.team == myTeam && myTeam != Teams.Neutral) continue;
                if (ignoreRoot != null && t.transform.IsChildOf(ignoreRoot)) continue;
                if (t.HiddenFrom(myTeam, origin, fogView)) continue;
                Vector3 to = t.AimPoint - origin;
                to.y = 0f;
                float dist = to.magnitude;
                if (dist > range || dist < 0.01f) continue;
                float slack = Mathf.Atan2(t.radius, dist) * Mathf.Rad2Deg;
                float angle = Vector3.Angle(dirXZ, to) - slack;
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = t;
                }
            }
            return best;
        }
    }
}
