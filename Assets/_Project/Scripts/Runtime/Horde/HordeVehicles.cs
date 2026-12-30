using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DawnOfPlay.LittleSoilders.Horde
{
    [System.Serializable]
    public class HordeCarStats
    {
        public float cruise = 13f;
        public float charge = 19f;
        [Tooltip("Share of the zombies it touches that die on the spot. 1 = all of them. The ones next to it are pushed aside.")]
        [Range(0f, 1f)] public float hitKills = 1f;
        [Tooltip("Speed it loses with every zombie it kills, m/s. That is what stops it in a big, dense horde: charge speed / this = about how many one charge can kill.")]
        public float speedPerKill = 0.75f;
        [Tooltip("Once it stands in the crowd this goes down by one per second and zombie. At zero it blows up.")]
        public float health = 28f;
        [Tooltip("Seconds it stands still after a charge. That is the moment to get it.")]
        public float rest = 3.2f;
        [Tooltip("People still in it when it blows up. They join the horde.")]
        public int driver = 2;
        public Vector3 size = new Vector3(2.1f, 1.5f, 4.8f);
    }

    /// <summary>
    /// Police cars and army trucks. They drive in over the <see cref="HordeRoads"/>, let their people out, look for a place
    /// with a clear line to the horde, rev up while the lane they are about to take glows on the ground, and then drive right
    /// through the crowd: whoever they touch is dead, the ones next to them are pushed aside. Every kill costs speed. A car
    /// that comes to a stop among zombies is climbed on and blows up. Only one of them charges at a time, and never without
    /// the glowing lane: a car that is just on its way brakes in front of the horde.
    /// </summary>
    public class HordeVehicles : MonoBehaviour
    {
        public HordeCarStats police = new HordeCarStats();
        public HordeCarStats truck = new HordeCarStats { cruise = 10f, charge = 17f, speedPerKill = 0.5f, health = 55f, rest = 4.5f, driver = 4, size = new Vector3(2.5f, 2.45f, 6.6f) };

        [Header("The charge")]
        [Tooltip("Seconds of warning: the lane glows on the ground. Everybody who is still in it when the car comes is dead.")]
        public float warnFor = 1.15f;
        [Tooltip("Seconds of quiet between two charges, whichever car it is.")]
        public float quiet = 2.5f;
        [Tooltip("Share of the zombies close to a car that die when it blows up.")]
        [Range(0f, 1f)] public float blastKills = 0.14f;
        [Tooltip("Share of the others around it that is thrown over. 0 = they stay on their feet.")]
        [Range(0f, 1f)] public float blastThrows;
        [Tooltip("Speed it gives the bodies, m/s. The zombies next to it are pushed aside with half of it.")]
        public float throwPower = 14f;
        [Tooltip("A blink of slow motion when it hits the crowd.")]
        public bool slowMotion = true;
        [Tooltip("In the test areas a new car comes this long after the last one blew up.")]
        public float respawn = 7f;

        /// <summary>Half width of every car for the zombies' jobs.</summary>
        public const float CarRadius = 1.1f;
        const float Braking = 17f;

        public enum State { Off, Drive, Unload, Wait, Rev, Charge, Brake, Wreck }

        public class Vehicle
        {
            public bool truck;
            public State state;
            public float2 pos;
            public float heading, speed;
            /// <summary>True until it has reached its first stop.</summary>
            public bool arriving;

            internal HordeCarStats stats;
            internal HordeRoads roads;
            internal HordePost post;
            internal float time, rest, think, health, held, away;
            internal readonly List<float2> way = new List<float2>();
            internal int leg;
            internal readonly List<byte> crew = new List<byte>();
            internal float2 from;
            internal float clear, run, spinSide, dust;
            /// <summary>What it charges at, measured from the middle of the horde.</summary>
            internal float2 aim;
            internal float look;
            internal uint salt;
            internal bool struck;
            internal float pitch, pitchSpeed, roll, rollSpeed, hop, hopSpeed;
            /// <summary>Goo: 0..1 how much sticks to the front, 0..1 how wet the tyres are, metres since the last piece of track.</summary>
            internal float dirt, wet, track;
        }

        HordeManager m;
        HordeCamera cam;
        readonly Vehicle[] vehicles = new Vehicle[HordeManager.MaxCars];
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x9a31u);
        uint salts = 100;
        float sinceCharge = 99f;
        Mesh policeMesh, truckMesh, cube, ball;
        HordeBatch policeBatch, truckBatch, policeWreck, truckWreck, red, blue, dirtBatch;
        HordePost[] posts = new HordePost[0];
        /// <summary>Where goo sticks: x and height as a share of the car, how far from the nose, size.</summary>
        static readonly Vector4[] Dirt =
        {
            new Vector4(0.1f, 0.4f, 0f, 0.5f), new Vector4(-0.3f, 0.3f, 0f, 0.42f), new Vector4(0.34f, 0.32f, 0f, 0.38f), new Vector4(-0.12f, 0.52f, 0.05f, 0.4f),
            new Vector4(0.24f, 0.64f, 0.75f, 0.55f), new Vector4(-0.26f, 0.64f, 0.6f, 0.45f), new Vector4(0.02f, 0.65f, 1.15f, 0.36f), new Vector4(0.44f, 0.44f, 0.5f, 0.34f), new Vector4(-0.44f, 0.42f, 0.8f, 0.36f),
        };

        public Vehicle[] All { get { return vehicles; } }
        /// <summary>Metres from the edge of the horde to the nearest car that still drives.</summary>
        public float Closest { get; private set; } = 999f;

        public void Init(HordeManager manager)
        {
            m = manager;
            cam = m.cameraTransform != null ? m.cameraTransform.GetComponent<HordeCamera>() : null;
            for (int i = 0; i < vehicles.Length; i++) vehicles[i] = new Vehicle();
            if (m.threats != null && m.threats.postsRoot != null) posts = m.threats.postsRoot.GetComponentsInChildren<HordePost>();

            policeMesh = HordeMeshes.PoliceCar();
            truckMesh = HordeMeshes.Truck();
            cube = HordeMeshes.Cube(0);
            Color glass = new Color(0.07f, 0.08f, 0.12f), burnt = new Color(0.1f, 0.1f, 0.11f);
            policeBatch = new HordeBatch(policeMesh, m.Tint("Police Car", new Color(0.92f, 0.94f, 0.98f), new Color(0.13f, 0.32f, 0.9f), glass, 0f), HordeManager.MaxCars, ShadowCastingMode.On);
            truckBatch = new HordeBatch(truckMesh, m.Tint("Army Truck", new Color(0.62f, 0.52f, 0.33f), new Color(0.47f, 0.42f, 0.28f), glass, 0f), HordeManager.MaxCars, ShadowCastingMode.On);
            policeWreck = new HordeBatch(policeMesh, m.Tint("Police Wreck", burnt, burnt * 1.3f, Color.black, 0f), HordeManager.MaxCars, ShadowCastingMode.On);
            truckWreck = new HordeBatch(truckMesh, m.Tint("Truck Wreck", burnt, burnt * 1.3f, Color.black, 0f), HordeManager.MaxCars, ShadowCastingMode.On);
            red = new HordeBatch(cube, m.Tint("Siren Red", new Color(1f, 0.2f, 0.15f), Color.white, Color.black, 1f), HordeManager.MaxCars * 2);
            blue = new HordeBatch(cube, m.Tint("Siren Blue", new Color(0.25f, 0.5f, 1f), Color.white, Color.black, 1f), HordeManager.MaxCars * 2);
            ball = HordeMeshes.Puff();
            dirtBatch = new HordeBatch(ball, m.Tint("Goo on Car", m.effects != null ? m.effects.slime * 0.85f : Color.green, Color.white, Color.black, 0.35f), HordeManager.MaxCars * Dirt.Length);
        }

        void OnDestroy()
        {
            foreach (Mesh mesh in new[] { policeMesh, truckMesh, cube, ball }) if (mesh != null) Destroy(mesh);
            foreach (HordeBatch b in new[] { policeBatch, truckBatch, policeWreck, truckWreck, red, blue, dirtBatch }) if (b != null) b.Free();
        }

        /// <summary>All cars away. In the test areas every post gets its car again.</summary>
        public void Clear()
        {
            for (int i = 0; i < vehicles.Length; i++)
            {
                vehicles[i].state = State.Off;
                vehicles[i].post = null;
                m.carSegments[i] = new float4(1e5f, 1e5f, 1e5f, 1e5f);
            }
            foreach (HordePost post in posts)
            {
                if (!post.IsCar || post.roads == null) continue;
                Vehicle v = Free();
                if (v == null) return;
                v.post = post;
                v.away = respawn - 0.5f;
                if (!m.AllowedCar(post.kind == PostKind.Truck)) continue;
                Enter(v, post.kind == PostKind.Truck, post.roads, new float2(post.transform.position.x, post.transform.position.z));
                v.arriving = false;
            }
        }

        Vehicle Free()
        {
            foreach (Vehicle v in vehicles) if (v.state == State.Off && v.post == null) return v;
            return null;
        }

        public int Alive(bool trucks)
        {
            int n = 0;
            foreach (Vehicle v in vehicles) if (v.state != State.Off && v.state != State.Wreck && v.truck == trucks) n++;
            return n;
        }

        /// <summary>A car with these people in it comes in through one of the gates.</summary>
        public Vehicle Send(bool isTruck, HordeRoads roads, params byte[] crew)
        {
            Vehicle v = Free();
            if (v == null || roads == null) return null;
            Enter(v, isTruck, roads, roads.Gate(m, random.NextFloat()));
            v.crew.AddRange(crew);
            v.arriving = true;
            return v;
        }

        void Enter(Vehicle v, bool isTruck, HordeRoads roads, float2 at)
        {
            v.truck = isTruck;
            v.stats = isTruck ? truck : police;
            v.roads = roads;
            v.pos = at;
            v.speed = 0f;
            v.health = v.stats.health;
            v.held = v.away = v.think = 0f;
            v.pitch = v.pitchSpeed = v.roll = v.rollSpeed = v.hop = v.hopSpeed = 0f;
            v.dirt = v.wet = v.track = 0f;
            v.crew.Clear();
            Go(v, State.Wait);
            v.rest = 0f;
            if (Plan(v))
            {
                float2 to = v.way[Mathf.Min(1, v.way.Count - 1)] - v.pos;
                v.heading = math.atan2(to.x, to.y);
                v.speed = v.stats.cruise * 0.6f;
                Go(v, State.Drive);
            }
        }

        static void Go(Vehicle v, State state)
        {
            v.state = state;
            v.time = 0f;
        }

        static float2 Ahead(float heading)
        {
            return new float2(math.sin(heading), math.cos(heading));
        }

        static float Turn(float angle)
        {
            return angle - math.round(angle / (2f * math.PI)) * 2f * math.PI;
        }

        // ------------------------------------------------------------------ before the horde moves

        /// <summary>Cars that are held by the crowd can be climbed.</summary>
        public void Before()
        {
            foreach (Vehicle v in vehicles)
            {
                if (v.held < 0.5f || v.state == State.Off || v.state == State.Wreck) continue;
                m.AddHouse(new HouseShape
                {
                    standing = 1, attack = 1, full = 1, centre = v.pos, half = new float2(v.stats.size.x, v.stats.size.z) * 0.5f + 0.1f,
                    axis = new float2(math.cos(v.heading), -math.sin(v.heading)), wall = v.stats.size.y, climbTo = v.stats.size.y,
                    reach = 5.5f, climbers = 0.75f, heap = 0.8f, ramp = 1.3f, rush = 1.1f, climbRate = 1.1f,
                });
            }
        }

        // ------------------------------------------------------------------ after the horde has moved

        public void Step(float dt)
        {
            bool busy = false;
            foreach (Vehicle v in vehicles) busy |= v.state == State.Rev || v.state == State.Charge;
            sinceCharge = busy ? 0f : sinceCharge + dt;
            busy |= sinceCharge < quiet;
            Closest = 999f;
            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle v = vehicles[i];
                if (v.state != State.Off && !m.AllowedCar(v.truck)) Vanish(i, v);
                if (v.state != State.Off && v.state != State.Wreck) Closest = Mathf.Min(Closest, math.distance(v.pos, m.Middle) - m.Radius);
                if (v.state == State.Off)
                {
                    if (v.post != null) ComeBack(v, dt);
                    continue;
                }
                if (v.state == State.Wreck) StepWreck(i, v, dt);
                else StepOne(i, v, dt, ref busy);
            }
        }

        /// <summary>Switched off for a test.</summary>
        void Vanish(int i, Vehicle v)
        {
            for (int k = 0; m.effects != null && k < 5; k++) m.effects.AddPuff(HordePuff.Smoke, new Vector3(v.pos.x + random.NextFloat(-1f, 1f), 0.8f, v.pos.y + random.NextFloat(-1.5f, 1.5f)), Vector3.up, 2f, 0.5f);
            v.state = State.Off;
            v.held = 0f;
            v.away = respawn - 0.5f;
            m.carSegments[i] = new float4(1e5f, 1e5f, 1e5f, 1e5f);
        }

        void ComeBack(Vehicle v, float dt)
        {
            if (!m.AllowedCar(v.post.kind == PostKind.Truck)) return;
            v.away += dt;
            if (v.away < respawn) return;
            float2 at = new float2(v.post.transform.position.x, v.post.transform.position.z);
            if (m.AnyZombieNear(at, 7f)) v.away = respawn - 1f;
            else Enter(v, v.post.kind == PostKind.Truck, v.post.roads, at);
            v.arriving = false;
        }

        void StepOne(int i, Vehicle v, float dt, ref bool busy)
        {
            HordeCarStats s = v.stats;
            v.time += dt;
            int crowd = m.carSwarm[i];
            float before = v.speed, turned = v.heading;

            // slow and surrounded: they have it
            v.held = Mathf.MoveTowards(v.held, v.speed < 4f && crowd >= 5 ? 1f : 0f, dt * 4f);
            if (v.held > 0.5f)
            {
                v.speed = Mathf.MoveTowards(v.speed, 0f, 14f * dt);
                if (v.state == State.Charge || v.state == State.Rev) Go(v, State.Brake);
                v.health -= math.max(0, crowd - 3) * dt;
                v.rollSpeed += Mathf.Sin(Time.time * 13f + i) * 60f * dt;
                if (v.health <= 0f)
                {
                    Blow(v);
                    return;
                }
            }
            else
            {
                switch (v.state)
                {
                    case State.Drive: Drive(i, v, dt, ref busy); break;
                    case State.Unload: Unload(v, dt); break;
                    case State.Wait: Wait(v, dt, ref busy); break;
                    case State.Rev: Rev(v, dt); break;
                    case State.Charge: Charge(v, crowd, dt); break;
                    case State.Brake:
                        v.speed = Mathf.MoveTowards(v.speed, 0f, Braking * dt);
                        v.heading += v.spinSide * 1.3f * math.saturate(v.speed / 6f) * dt;
                        Dust(v, dt, 26f);
                        if (v.speed > 0.05f) break;
                        Go(v, State.Wait);
                        v.rest = s.rest * random.NextFloat(0.85f, 1.2f);
                        break;
                }
            }

            float2 fwd = Ahead(v.heading);
            v.pos += fwd * v.speed * dt;
            Tracks(v, fwd, dt);

            // the body on its springs: squats when it pulls away, dives when it brakes, leans in a turn
            float pull = (v.speed - before) / dt, lean = Turn(v.heading - turned) / dt * v.speed;
            Spring(ref v.pitch, ref v.pitchSpeed, Mathf.Clamp(-pull * 0.16f, -4f, 5f), dt);
            Spring(ref v.roll, ref v.rollSpeed, Mathf.Clamp(lean * 0.35f, -6f, 6f), dt);
            v.hopSpeed -= 16f * dt;
            v.hop += v.hopSpeed * dt;
            if (v.hop < 0f)
            {
                v.hop = 0f;
                v.hopSpeed = 0f;
            }

            float half = s.size.z * 0.5f - CarRadius;
            float2 nose = v.pos + fwd * half;
            m.carSegments[i] = new float4(v.pos - fwd * half, nose);
            if (v.speed < 4.5f) return;
            // only the front hits, the sides just push. It throws them forward and to both sides
            m.QueueHit(new HitShape
            {
                a = nose - fwd * (0.6f + before * dt), b = nose + fwd * (0.3f + v.speed * dt), radius = CarRadius + 0.3f, killShare = s.hitKills,
                knockRadius = CarRadius + 1.5f, power = throwPower * math.saturate(0.35f + v.speed / 22f), push = fwd, plough = 1, salt = v.salt,
            }, i);
        }

        /// <summary>The tyres leave goo behind for the next 12 metres after they rolled over somebody.</summary>
        void Tracks(Vehicle v, float2 fwd, float dt)
        {
            if (v.wet <= 0f || m.effects == null) return;
            const float Piece = 0.6f;
            v.track += v.speed * dt;
            v.wet -= v.speed * dt / 12f;
            for (; v.track > Piece; v.track -= Piece)
            {
                float2 back = v.pos - fwd * (v.stats.size.z * 0.36f + v.track), side = new float2(fwd.y, -fwd.x) * (v.stats.size.x * 0.4f);
                m.effects.AddTrack(back + side, v.heading, Piece + 0.05f, 0.5f + 0.5f * Mathf.Clamp01(v.wet));
                m.effects.AddTrack(back - side, v.heading, Piece + 0.05f, 0.5f + 0.5f * Mathf.Clamp01(v.wet));
            }
        }

        static void Spring(ref float value, ref float speed, float want, float dt)
        {
            speed += ((want - value) * 130f - speed * 13f) * dt;
            value += speed * dt;
        }

        // ------------------------------------------------------------------ driving

        bool Taken(Vehicle me, float2 p)
        {
            foreach (Vehicle v in vehicles)
            {
                if (v == me || v.state == State.Off || v.state == State.Wreck) continue;
                if (math.distancesq(v.pos, p) < 64f) return true;
                if (v.state == State.Drive && v.way.Count > 0 && math.distancesq(v.way[v.way.Count - 1], p) < 64f) return true;
            }
            return false;
        }

        // close enough to be in the picture, far enough for a run-up
        float Near { get { return 9f + m.PackRadius(m.Count) * 1.3f; } }
        float Far { get { return 18f + m.PackRadius(m.Count) * 1.3f; } }

        bool Plan(Vehicle v)
        {
            v.leg = 0;
            v.think = 1.5f;
            return v.roads != null && v.roads.Plan(m, v.pos, m.Middle, Near, Far, p => Taken(v, p), v.way);
        }

        void Drive(int i, Vehicle v, float dt, ref bool busy)
        {
            // on its way with nobody left to drop: a free lane to the horde is a chance it takes at once
            v.look -= dt;
            if (v.look <= 0f && v.crew.Count == 0)
            {
                v.look = 0.3f;
                if (Ready(v, ref busy)) return;
            }
            if (v.leg >= v.way.Count)
            {
                Arrive(v);
                return;
            }
            float2 to = v.way[v.leg] - v.pos;
            float far = math.length(to);
            bool last = v.leg == v.way.Count - 1;
            float2 fwd = Ahead(v.heading);
            if (far < (last ? 1.5f : 4f) || (last && far < 5f && math.dot(to, fwd) < 0f))
            {
                v.leg++;
                if (last) Arrive(v);
                return;
            }
            float diff = Turn(math.atan2(to.x, to.y) - v.heading);
            float turn = 2.7f * math.max(math.saturate(v.speed / 3f), 0.35f) * dt;
            v.heading += math.clamp(diff, -turn, turn);

            float top = last ? math.min(v.stats.cruise, math.sqrt(2f * 9f * far) + 0.5f) : v.stats.cruise;
            top *= math.lerp(1f, 0.35f, math.saturate(math.abs(diff) / 1.2f));
            foreach (Vehicle o in vehicles)
            {
                if (o == v || o.state == State.Off || o.state == State.Wreck) continue;
                float2 d = o.pos - v.pos;
                float len = math.length(d);
                if (len < 10f && len > 0.01f && math.dot(d / len, fwd) > 0.75f) top = math.min(top, len < 7f ? 0f : 4f);
            }
            // the horde stands in its way: no running over anybody without a warning. It stops, and lets its people out right here
            float2 there = m.Middle - v.pos;
            float gap = math.length(there) - m.PackRadius(m.Count) * 1.15f - v.stats.size.z * 0.5f;
            if (gap < 12f && math.dot(math.normalizesafe(there), fwd) > 0.45f)
            {
                top = math.min(top, math.sqrt(2f * 11f * math.max(gap - 2.5f, 0f)));
                if (gap < 5f && v.speed < 3f)
                {
                    Arrive(v);
                    return;
                }
            }
            v.speed = Mathf.MoveTowards(v.speed, top, (v.speed > top ? 18f : 9f) * dt);

            v.think -= dt;
            if (v.think > 0f) return;
            // the horde moves on: is the place still good?
            float2 goal = v.way[v.way.Count - 1];
            float away = HordeRoads.Far(goal, m.Middle);
            if (away > Near - 3f && away < Far + 5f && m.Sees(goal, m.Middle, 0.9f)) v.think = 1.2f;
            else Plan(v);
        }

        void Arrive(Vehicle v)
        {
            v.arriving = false;
            v.rest = v.crew.Count > 0 ? 0f : random.NextFloat(0.2f, 0.7f);
            Go(v, v.crew.Count > 0 ? State.Unload : State.Wait);
        }

        /// <summary>The doors open and they get out, one after the other, left and right.</summary>
        void Unload(Vehicle v, float dt)
        {
            v.speed = Mathf.MoveTowards(v.speed, 0f, 14f * dt);
            if (v.time < 0.45f || v.speed > 0.1f) return;
            if (v.crew.Count == 0)
            {
                if (v.time < 1.3f) return;
                Go(v, State.Wait);
                v.rest = 0.3f;
                return;
            }
            v.time = 0.2f;
            float2 fwd = Ahead(v.heading), side = new float2(fwd.y, -fwd.x) * (v.crew.Count % 2 == 0 ? 1f : -1f);
            byte kind = v.crew[v.crew.Count - 1];
            v.crew.RemoveAt(v.crew.Count - 1);
            float2 at = v.pos + side * (CarRadius + 0.8f) + fwd * random.NextFloat(-1.4f, 0.8f);
            if (m.threats != null) m.threats.Drop(kind, at, v.heading);
            v.rollSpeed += (v.crew.Count % 2 == 0 ? 1f : -1f) * 22f;
            if (v.crew.Count == 0) v.time = 0.45f;
        }

        void Wait(Vehicle v, float dt, ref bool busy)
        {
            v.speed = Mathf.MoveTowards(v.speed, 0f, Braking * dt);
            if (v.time < v.rest || m.Count <= 0 || !InItsYard(v)) return;
            if (Ready(v, ref busy)) return;
            float far = HordeRoads.Far(v.pos, m.Middle);
            if (busy && far > Near - 2f && far < Far + 5f)
            {
                v.rest = v.time + 0.5f; // one at a time
                return;
            }
            // too close, or something in the way: find a better place
            v.rest = v.time + 0.8f;
            if (far < Far + 70f && Plan(v)) Go(v, State.Drive);
        }

        /// <summary>In the test areas a car leaves a horde in the next yard alone, something else is tested there.</summary>
        bool InItsYard(Vehicle v)
        {
            return v.post == null || v.roads == null || v.roads.Holds(m.Middle, 5f);
        }

        /// <summary>At the right distance, with a free lane, and nobody else is charging: it revs up.</summary>
        bool Ready(Vehicle v, ref bool busy)
        {
            if (busy || !InItsYard(v)) return false;
            float far = HordeRoads.Far(v.pos, m.Middle);
            if (far < Near - 2f || far > Far + 5f || !Aim(v)) return false;
            busy = true;
            v.struck = false;
            v.salt = ++salts;
            Go(v, State.Rev);
            return true;
        }

        /// <summary>Looks for the part of the horde with the best way in: the middle, or left and right of it when a wall is in the way.</summary>
        bool Aim(Vehicle v)
        {
            float2 to = math.normalizesafe(m.Middle - v.pos), side = new float2(to.y, -to.x);
            float best = 0f;
            float2 aim = float2.zero;
            for (int i = 0; i < 5; i++)
            {
                float2 offset = side * ((i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 0.3f * m.PackRadius(m.Count));
                float inside = Lane(v, m.Middle + offset) - i * 0.5f;
                if (inside <= best) continue;
                best = inside;
                aim = offset;
            }
            v.aim = aim;
            return best > 2.5f && Lane(v, m.Middle + aim) > 2.5f;
        }

        /// <summary>How many metres of horde it can drive through on the way to this point and on, before something solid stops it.</summary>
        float Lane(Vehicle v, float2 target)
        {
            float2 to = target - v.pos;
            float far = math.length(to);
            float2 dir = to / math.max(far, 0.01f);
            float deep = math.min(m.PackRadius(m.Count) * 1.1f, 9f), want = far + deep + 16f;
            v.clear = 0f;
            while (v.clear < want && m.DistanceAt(v.pos + dir * (v.clear + 0.5f)) > 1.25f) v.clear += 0.5f;
            v.run = far + deep + 3f;
            return math.min(v.clear - v.stats.size.z * 0.5f, far + deep) - (far - deep);
        }

        void Rev(Vehicle v, float dt)
        {
            v.speed = Mathf.MoveTowards(v.speed, 0f, Braking * dt);
            float2 to = m.Middle + v.aim - v.pos;
            float diff = Turn(math.atan2(to.x, to.y) - v.heading);
            // it follows the horde with its nose, but not in the last moment: then it can be dodged
            bool follows = v.time < warnFor - 0.55f;
            if (follows) v.heading += math.clamp(diff, -2.4f * dt, 2.4f * dt);
            if (math.abs(diff) > 0.3f && follows)
            {
                v.time = 0f;
                Dust(v, dt, 30f);
                return;
            }
            float2 dir = Ahead(v.heading);
            if (follows && Lane(v, v.pos + dir * math.length(to)) < 1.5f)
            {
                Go(v, State.Wait);
                v.rest = 0.3f;
                return;
            }
            v.pitchSpeed -= 90f * dt;
            v.rollSpeed += Mathf.Sin(Time.time * 60f) * 70f * dt;
            Dust(v, dt, 18f);
            if (m.effects != null) m.effects.ShowLane(v.pos + dir * v.stats.size.z * 0.5f, v.heading, CarRadius + 0.3f, math.min(v.run, v.clear) + 2f, v.time / warnFor, 1f);
            if (v.time < warnFor) return;
            v.from = v.pos;
            v.spinSide = random.NextBool() ? 1f : -1f;
            Go(v, State.Charge);
            HordeSound.Play(SfxId.ShotTank, new Vector3(v.pos.x, 0f, v.pos.y), 0.5f, 0.6f);
        }

        void Charge(Vehicle v, int crowd, float dt)
        {
            // once it is in the crowd there is only its momentum left, and every kill and every body in the way takes some of it
            if (!v.struck) v.speed = Mathf.MoveTowards(v.speed, v.stats.charge, 34f * dt);
            else v.speed = math.max(0f, v.speed - crowd * (v.truck ? 0.22f : 0.35f) * dt);
            float gone = math.distance(v.pos, v.from);
            if (!v.struck && crowd >= 4 && v.speed > 8f) Strike(v);
            Dust(v, dt, 34f);
            if (m.effects != null && !v.struck) m.effects.ShowLane(v.pos + Ahead(v.heading) * v.stats.size.z * 0.5f, v.heading, CarRadius + 0.3f, math.max(1f, math.min(v.run, v.clear) + 2f - gone), 1f, math.saturate(1f - v.time * 1.5f));
            if (gone > v.run || v.clear - gone < v.speed * v.speed / (2f * Braking) + 1f || (v.time > 0.5f && v.speed < 3f)) Go(v, State.Brake);
        }

        void Dust(Vehicle v, float dt, float perSecond)
        {
            if (m.effects == null) return;
            v.dust += dt * perSecond;
            float2 fwd = Ahead(v.heading), side = new float2(fwd.y, -fwd.x);
            while (v.dust > 1f)
            {
                v.dust -= 1f;
                float2 at = v.pos - fwd * v.stats.size.z * 0.42f + side * (random.NextBool() ? 0.9f : -0.9f);
                m.effects.AddPuff(HordePuff.Dust, new Vector3(at.x, 0.25f, at.y), new Vector3(-fwd.x * 3f + random.NextFloat(-1f, 1f), random.NextFloat(0.6f, 1.6f), -fwd.y * 3f + random.NextFloat(-1f, 1f)), random.NextFloat(0.5f, 1f), random.NextFloat(0.3f, 0.6f));
            }
        }

        // ------------------------------------------------------------------ hits

        /// <summary>One of its hits killed a zombie.</summary>
        public void OnKill(int owner)
        {
            if (owner < 0 || owner >= vehicles.Length) return;
            Vehicle v = vehicles[owner];
            v.speed = math.max(0f, v.speed - v.stats.speedPerKill);
            v.hopSpeed = math.min(v.hopSpeed + 0.35f, 1.4f);
            v.pitchSpeed += random.NextFloat(1f, 6f);
            v.rollSpeed += random.NextFloat(-14f, 14f);
            v.dirt = math.min(1f, v.dirt + 0.09f);
            v.wet = 1f;
            if (!v.struck && v.state == State.Charge) Strike(v);
        }

        /// <summary>The moment it hits the crowd.</summary>
        void Strike(Vehicle v)
        {
            v.struck = true;
            v.pitchSpeed += 40f;
            float2 fwd = Ahead(v.heading);
            Vector3 nose = new Vector3(v.pos.x + fwd.x * v.stats.size.z * 0.5f, 0.5f, v.pos.y + fwd.y * v.stats.size.z * 0.5f);
            if (slowMotion) m.Slow(0.45f, 0.09f);
            if (cam != null) cam.Kick(new Vector3(fwd.x, 0f, fwd.y), v.truck ? 0.75f : 0.55f);
            HordeSound.Play(SfxId.ImpactHard, nose, 1f, 0.6f);
            HordeSound.Play(SfxId.ExplosionSmall, nose, 0.6f, 0.7f);
            if (m.effects == null) return;
            m.effects.Smash(nose + Vector3.up * 0.3f, new Vector3(fwd.x, 0f, fwd.y), throwPower);
            m.effects.AddShock(new float2(nose.x, nose.z), 0.8f, 5f, 0.28f);
            for (int i = 0; i < 8; i++)
            {
                float side = random.NextFloat(-1f, 1f);
                m.effects.AddPuff(HordePuff.Dust, nose, new Vector3(fwd.x * 6f + fwd.y * side * 7f, random.NextFloat(1f, 4f), fwd.y * 6f - fwd.x * side * 7f), random.NextFloat(0.9f, 1.6f), random.NextFloat(0.3f, 0.55f));
            }
        }

        void Blow(Vehicle v)
        {
            float size = v.truck ? 3.4f : 2.8f;
            m.QueueHit(new HitShape { a = v.pos, b = v.pos, radius = size * 0.75f, killShare = blastKills, knockRadius = size * 1.7f, knockShare = blastThrows, power = 9.5f, top = 4f, salt = ++salts }, -1);
            if (m.effects != null) m.effects.Explode(v.pos, size);
            if (cam != null) cam.Kick(Vector3.down, 0.4f);
            if (v.stats.driver > 0)
            {
                m.Rise(v.pos, new float2(1.6f, 1.6f), v.stats.driver, (byte)(v.truck ? 2 : 1));
                if (m.signs != null) m.signs.Pop(new Vector3(v.pos.x, 2.5f, v.pos.y), "+" + v.stats.driver, HordeSigns.Green, 1.1f);
            }
            Go(v, State.Wreck);
            v.speed = 0f;
            v.held = 0f;
            v.hop = 0.1f;
            v.hopSpeed = 7.5f;
            v.pitchSpeed = random.NextFloat(-120f, 120f);
            v.rollSpeed = random.NextFloat(150f, 260f) * (random.NextBool() ? 1f : -1f);
            v.crew.Clear();
        }

        /// <summary>Thrown up, comes down burnt, lies there for a while and is gone.</summary>
        void StepWreck(int i, Vehicle v, float dt)
        {
            v.time += dt;
            if (v.hop > 0f || v.hopSpeed > 0f)
            {
                v.hopSpeed -= 18f * dt;
                v.hop += v.hopSpeed * dt;
                v.pitch += v.pitchSpeed * dt;
                v.roll += v.rollSpeed * dt;
                if (v.hop <= 0f && v.hopSpeed < 0f)
                {
                    v.hop = v.hopSpeed = 0f;
                    v.pitch = 0f;
                    v.roll = Mathf.Round(v.roll / 180f) * 180f + 7f;
                    HordeSound.Play(SfxId.ImpactHard, new Vector3(v.pos.x, 0f, v.pos.y), 0.8f, 0.6f);
                    for (int k = 0; m.effects != null && k < 8; k++) m.effects.AddPuff(HordePuff.Dust, new Vector3(v.pos.x + random.NextFloat(-1.5f, 1.5f), 0.4f, v.pos.y + random.NextFloat(-2f, 2f)), new Vector3(random.NextFloat(-3f, 3f), 1f, random.NextFloat(-3f, 3f)), 1.2f, 0.5f);
                }
            }
            else if (m.effects != null && v.time < 5f && random.NextFloat() < dt * 5f) m.effects.AddPuff(HordePuff.Smoke, new Vector3(v.pos.x, 1f, v.pos.y), new Vector3(0.6f, 2.6f, 0f), 1f, 1f);
            float half = v.stats.size.z * 0.5f - CarRadius;
            float2 fwd = Ahead(v.heading);
            m.carSegments[i] = v.time < 6f ? new float4(v.pos - fwd * half, v.pos + fwd * half) : new float4(1e5f, 1e5f, 1e5f, 1e5f);
            if (v.time < 7f) return;
            v.state = State.Off;
            v.away = 0f;
        }

        public void Render()
        {
            if (m == null) return;
            policeBatch.count = truckBatch.count = policeWreck.count = truckWreck.count = red.count = blue.count = dirtBatch.count = 0;
            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle v = vehicles[i];
                if (v.state == State.Off) continue;
                bool wreck = v.state == State.Wreck;
                float size = wreck ? 1f - Mathf.Clamp01((v.time - 6f) / 1f) : 1f;
                float lift = wreck && Mathf.Abs(Turn(v.roll * Mathf.Deg2Rad)) > 1.6f ? v.stats.size.y : 0f; // on its roof
                Matrix4x4 place = Matrix4x4.TRS(new Vector3(v.pos.x, v.hop + lift, v.pos.y), Quaternion.Euler(0f, v.heading * Mathf.Rad2Deg, 0f) * Quaternion.Euler(v.pitch, 0f, v.roll), Vector3.one * size);
                (v.truck ? (wreck ? truckWreck : truckBatch) : (wreck ? policeWreck : policeBatch)).Add(place);
                if (wreck) continue;
                for (int k = 0; k < Dirt.Length; k++)
                {
                    float part = Mathf.Clamp01(v.dirt * Dirt.Length - k);
                    if (part <= 0f) break;
                    Vector3 size3 = v.stats.size;
                    Vector4 d = Dirt[k];
                    float big = d.w * part * (v.truck ? 1.35f : 1f);
                    dirtBatch.Add(place * Matrix4x4.TRS(new Vector3(d.x * size3.x, d.y * size3.y, size3.z * 0.5f + 0.05f - d.z), Quaternion.identity, new Vector3(big, big * (d.z > 0.3f ? 0.35f : 0.9f), big * (d.z > 0.3f ? 0.9f : 0.35f))));
                }
                if (v.truck) continue;
                bool flip = Mathf.Repeat(Time.time * 3.2f + i * 0.37f, 1f) < 0.5f;
                Matrix4x4 left = place * Matrix4x4.TRS(new Vector3(-0.42f, 1.64f, -0.4f), Quaternion.identity, new Vector3(0.62f, 0.22f, 0.34f));
                Matrix4x4 right = place * Matrix4x4.TRS(new Vector3(0.42f, 1.64f, -0.4f), Quaternion.identity, new Vector3(0.62f, 0.22f, 0.34f));
                (flip ? red : blue).Add(left);
                (flip ? blue : red).Add(right);
            }
            policeBatch.Draw(m);
            truckBatch.Draw(m);
            policeWreck.Draw(m);
            truckWreck.Draw(m);
            red.Draw(m);
            blue.Draw(m);
            dirtBatch.Draw(m);
        }
    }
}
