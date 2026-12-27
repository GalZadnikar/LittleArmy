using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A lift ("dvigalo") up to high ground. Stand it at the foot of a cliff, facing the cliff: it measures the cliff itself.
    /// Step on it and it goes up; step on it at the top and it goes down; left empty at the top it comes back down by itself.
    /// It never comes down on somebody standing under it.
    /// </summary>
    [ExecuteAlways]
    public class Lift : MonoBehaviour
    {
        [Tooltip("Side length of the platform in meters.")]
        public float size = 2.4f;
        public float speed = 2.8f;
        [Tooltip("Seconds someone has to stand on it before it moves.")]
        public float boardTime = 0.35f;
        [Tooltip("Seconds it waits empty at the top before it goes back down.")]
        public float topWait = 2.5f;
        [Tooltip("Seconds a passenger can stay on after arriving before it takes him back.")]
        public float stayTime = 2.2f;
        [Tooltip("How far the platform reaches toward the cliff beyond its square, so there is no gap at the top.")]
        public float lip = 0.7f;
        public float minHeight = 0.9f;

        [Header("Model")]
        public Transform platform;
        public Transform postLeft;
        public Transform postRight;

        enum State { Bottom, Up, Top, Down }
        State state = State.Bottom;
        float bottomY, topY;
        float dwell, stay, emptyFor;
        bool needEmpty;
        float nextProbe;
        NavLink up, down;

        public bool Usable { get; private set; }
        /// <summary>Resting at the bottom, ready to be boarded.</summary>
        public bool BottomReady { get { return state == State.Bottom; } }
        public bool Moving { get { return state == State.Up || state == State.Down; } }
        /// <summary>Middle of the platform when it is down.</summary>
        public Vector3 BottomCenter { get { return new Vector3(transform.position.x, bottomY, transform.position.z); } }

        const float Slab = 0.18f;

        void OnEnable()
        {
            Probe();
            if (!Application.isPlaying) return;
            up = new NavLink { kind = NavLinkKind.Lift, owner = this, cost = 7f };
            down = new NavLink { kind = NavLinkKind.Drop, owner = this, cost = 3f };
            NavGrid.Links.Add(up);
            NavGrid.Links.Add(down);
            UpdateLinks();
        }

        void OnDisable()
        {
            // the bots' grid keeps its copy until the next refresh: tell it right away
            if (up != null) up.usable = false;
            if (down != null) down.usable = false;
            if (up != null) NavGrid.Links.Remove(up);
            if (down != null) NavGrid.Links.Remove(down);
            up = null;
            down = null;
        }

        void Start()
        {
            Probe();
            UpdateLinks();
            if (Application.isPlaying && platform != null) SetPlatformY(bottomY);
        }

        Vector3 Forward
        {
            get
            {
                Vector3 f = MathUtil.Flat(transform.forward);
                return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
            }
        }

        /// <summary>Measure the cliff in front and fit the posts to it.</summary>
        public void Probe()
        {
            DestructibleTerrain terrain = GetComponentInParent<DestructibleTerrain>();
            if (terrain == null) terrain = DestructibleTerrain.I;
            Vector3 fwd = Forward;
            Vector3 c = transform.position;
            float half = size * 0.5f;
            float ground = c.y, top = c.y + 2.2f;
            bool found = false;
            if (terrain != null && terrain.Ready)
            {
                ground = terrain.SampleHeight(c);
                float best = ground;
                for (float d = half; d <= half + 3.5f; d += 0.1f) best = Mathf.Max(best, terrain.SampleHeight(c + fwd * d));
                if (best - ground >= minHeight)
                {
                    top = best;
                    found = true;
                }
            }
            Usable = found;
            bottomY = ground + Slab * 0.5f + 0.04f;
            topY = top - Slab * 0.5f + 0.03f;
            if (!Application.isPlaying && platform != null) SetPlatformY(bottomY);
            float postHeight = (top - ground) + 1.1f;
            if (postLeft != null)
            {
                postLeft.position = new Vector3(c.x, ground + postHeight * 0.5f, c.z) + fwd * (half + 0.05f) - transform.right * (half - 0.1f);
                postLeft.localScale = new Vector3(0.16f, postHeight, 0.16f);
            }
            if (postRight != null)
            {
                postRight.position = new Vector3(c.x, ground + postHeight * 0.5f, c.z) + fwd * (half + 0.05f) + transform.right * (half - 0.1f);
                postRight.localScale = new Vector3(0.16f, postHeight, 0.16f);
            }
        }

        void SetPlatformY(float y)
        {
            Vector3 p = platform.position;
            p.x = transform.position.x;
            p.z = transform.position.z;
            p.y = y;
            platform.position = p;
        }

        void UpdateLinks()
        {
            if (up == null) return;
            Vector3 fwd = Forward;
            float half = size * 0.5f;
            Vector3 c = transform.position;
            up.usable = Usable;
            down.usable = Usable;
            up.from = new Vector3(c.x, bottomY, c.z) - fwd * (half + 1f);
            up.to = new Vector3(c.x, topY, c.z) + fwd * (half + lip + 1.7f);
            down.from = up.to;
            down.to = new Vector3(c.x, bottomY, c.z) + transform.right * (half + 1.3f) - fwd * 0.3f;
        }

        bool Inside(Vector3 p)
        {
            Vector3 local = transform.InverseTransformPoint(new Vector3(p.x, transform.position.y, p.z));
            float half = size * 0.5f;
            return Mathf.Abs(local.x) < half - 0.1f && local.z > -half + 0.05f && local.z < half + lip - 0.1f;
        }

        void Update()
        {
            if (!Application.isPlaying)
            {
                Probe();
                return;
            }
            if (platform == null) return;
            if (Time.time >= nextProbe && !Moving)
            {
                nextProbe = Time.time + 1f;
                Probe();
                UpdateLinks();
            }
            if (!Usable) return;

            float dt = Time.deltaTime;
            float surface = platform.position.y + Slab * 0.5f;
            GameManager gm = GameManager.I;
            int riders = 0;
            bool under = false;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.IsAlive || s.InVehicle || s.motor.OnRail) continue;
                Vector3 p = s.transform.position;
                if (!Inside(p)) continue;
                if (Mathf.Abs(p.y - surface) < 0.55f) riders++;
                else if (p.y < surface - 0.6f) under = true;
            }

            switch (state)
            {
                case State.Bottom:
                    if (WantsRide(riders, dt)) Go(State.Up);
                    break;
                case State.Up:
                    Move(Mathf.Min(speed * dt, topY - platform.position.y), gm, surface);
                    if (platform.position.y >= topY - 0.0005f) Arrive(State.Top, riders);
                    break;
                case State.Top:
                    if (riders == 0)
                    {
                        emptyFor += dt;
                        if (emptyFor >= topWait) Go(State.Down);
                    }
                    else emptyFor = 0f;
                    if (WantsRide(riders, dt)) Go(State.Down);
                    break;
                case State.Down:
                    // never onto somebody's head
                    if (under) break;
                    Move(-Mathf.Min(speed * dt, platform.position.y - bottomY), gm, surface);
                    if (platform.position.y <= bottomY + 0.0005f) Arrive(State.Bottom, riders);
                    break;
            }
        }

        /// <summary>Somebody has been standing on it long enough. Those who just arrived have to step off first, or wait.</summary>
        bool WantsRide(int riders, float dt)
        {
            if (riders == 0)
            {
                dwell = 0f;
                stay = 0f;
                needEmpty = false;
                return false;
            }
            if (needEmpty)
            {
                stay += dt;
                if (stay < stayTime) return false;
                needEmpty = false;
            }
            dwell += dt;
            return dwell >= boardTime;
        }

        void Go(State next)
        {
            state = next;
            dwell = 0f;
            stay = 0f;
            emptyFor = 0f;
            Sfx.Play(SfxId.EnterVehicle, platform.position, 0.6f, 0.8f);
        }

        void Arrive(State at, int riders)
        {
            state = at;
            dwell = 0f;
            stay = 0f;
            emptyFor = 0f;
            needEmpty = riders > 0;
            Sfx.Play(SfxId.ExitVehicle, platform.position, 0.5f, 0.9f);
        }

        void Move(float dy, GameManager gm, float surface)
        {
            if (Mathf.Abs(dy) < 0.00001f) return;
            platform.position += Vector3.up * dy;
            Physics.SyncTransforms();
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.IsAlive || s.InVehicle || s.motor.OnRail) continue;
                Vector3 p = s.transform.position;
                if (!Inside(p) || Mathf.Abs(p.y - surface) > 0.55f) continue;
                s.motor.Carry(Vector3.up * dy);
                s.motor.RidingUntil = Time.time + 0.15f;
            }
        }
    }
}
