using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Everything that hurts the horde: soldiers with guns, soldiers with bazookas, cars that drive through it. Places come from
    /// the <see cref="HordePost"/> objects under <see cref="postsRoot"/>. The heavy part (who sees whom, who gets hit, how many
    /// zombies hang on a car) runs in the Burst jobs of <see cref="HordeManager"/>; this script only decides when to shoot, moves
    /// the few cars and rockets, and draws them, the thrown bodies and the puffs with instanced calls. No GameObjects, no physics.
    /// </summary>
    public class HordeThreats : MonoBehaviour
    {
        public Transform postsRoot;

        [Header("Gun soldiers")]
        public float gunRange = 17f;
        public float gunInterval = 0.7f;
        [Range(0f, 1f)] public float gunAccuracy = 0.75f;

        [Header("Bazooka soldiers")]
        public float bazookaRange = 22f;
        public float bazookaInterval = 3.2f;
        public float rocketSpeed = 18f;
        public float blastRadius = 2.3f;

        [Header("Cars")]
        public float carSpeed = 10f;
        [Tooltip("With this many zombies hanging on it a car can hardly move.")]
        public float carCrowdToStop = 18f;
        [Tooltip("Goes down by one per second for every zombie on the car above five. At zero the car blows up.")]
        public float carHealth = 45f;

        [Header("They come back")]
        public float soldierRespawn = 8f;
        public float carRespawn = 7f;

        /// <summary>Half length and radius of the car's capsule.</summary>
        public const float CarHalf = 1.15f;
        public const float CarRadius = 1.05f;

        const int MaxCorpses = 256;
        const int MaxPuffs = 512;
        const int MaxTracers = 64;
        const int MaxRockets = 32;

        class Soldier
        {
            public PostKind kind;
            public float2 post;
            public float facing;
            public int slot;
            public float cooldown;
            public float away;
        }

        class Car
        {
            public float2[] route;
            public int start;
            public int next;
            public float2 pos;
            public float heading;
            public float speed;
            public float health;
            public float away;
            public bool alive;
        }

        struct Rocket { public float2 from, to; public float t, duration; }
        struct Tracer { public Vector3 from, to; public float life; }
        struct Puff { public Vector3 pos, vel; public float size, age, life; public int kind; }
        struct Corpse { public Vector3 pos, vel; public float heading, tilt, spin, life, size; public int look; }

        const int Blood = 0, Fire = 1, Flame = 2, Smoke = 3, PuffKinds = 4;

        HordeManager m;
        readonly List<Soldier> soldiers = new List<Soldier>();
        readonly List<Car> cars = new List<Car>();
        readonly Rocket[] rockets = new Rocket[MaxRockets];
        readonly Tracer[] tracers = new Tracer[MaxTracers];
        readonly Puff[] puffs = new Puff[MaxPuffs];
        readonly Corpse[] corpses = new Corpse[MaxCorpses];
        int rocketCount, tracerCount, puffCount, corpseCount;

        Mesh carMesh, puffMesh, barMesh;
        Material carMaterial, rocketMaterial, tracerMaterial;
        readonly Material[] puffMaterials = new Material[PuffKinds];
        readonly Matrix4x4[] carMatrices = new Matrix4x4[HordeManager.MaxCars];
        readonly Matrix4x4[] barMatrices = new Matrix4x4[MaxTracers];
        readonly Matrix4x4[] rocketMatrices = new Matrix4x4[MaxRockets];
        readonly Matrix4x4[][] puffMatrices = new Matrix4x4[PuffKinds][];
        readonly int[] puffDraw = new int[PuffKinds];
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x77a1u);

        public int CarCount { get { return cars.Count; } }

        public int SoldierPosts
        {
            get
            {
                int n = 0;
                if (postsRoot != null)
                {
                    foreach (HordePost post in postsRoot.GetComponentsInChildren<HordePost>())
                    {
                        if (post.kind != PostKind.Car) n++;
                    }
                }
                return n;
            }
        }

        /// <summary>Called by the manager once its arrays exist.</summary>
        public void Init(HordeManager manager)
        {
            m = manager;
            if (postsRoot != null)
            {
                foreach (HordePost post in postsRoot.GetComponentsInChildren<HordePost>())
                {
                    float2 at = new float2(post.transform.position.x, post.transform.position.z);
                    if (post.kind != PostKind.Car)
                    {
                        Soldier s = new Soldier
                        {
                            kind = post.kind, post = at, facing = post.transform.eulerAngles.y * Mathf.Deg2Rad,
                            slot = m.CivilianSlots + soldiers.Count, cooldown = random.NextFloat(0.2f, 2f),
                        };
                        soldiers.Add(s);
                        m.SetHuman(s.slot, (byte)s.kind, s.post, s.facing);
                    }
                    else if (post.route != null && post.route.childCount > 1 && cars.Count < HordeManager.MaxCars)
                    {
                        Car c = new Car { route = new float2[post.route.childCount], start = post.startPoint % post.route.childCount };
                        for (int i = 0; i < c.route.Length; i++)
                        {
                            Vector3 p = post.route.GetChild(i).position;
                            c.route[i] = new float2(p.x, p.z);
                        }
                        cars.Add(c);
                        PlaceCar(c);
                    }
                }
            }

            carMesh = HordeMeshes.Car();
            puffMesh = HordeMeshes.Puff();
            barMesh = HordeMeshes.Bar();
            carMaterial = m.Tint("Car", new Color(0.92f, 0.94f, 0.98f), new Color(0.15f, 0.4f, 1f), new Color(0.07f, 0.08f, 0.12f), 0f);
            rocketMaterial = m.Tint("Rocket", new Color(0.95f, 0.3f, 0.15f), Color.white, Color.black, 0.6f);
            tracerMaterial = m.Tint("Tracer", new Color(1f, 0.92f, 0.45f), Color.white, Color.black, 1f);
            puffMaterials[Blood] = m.Tint("Blood", new Color(0.35f, 0.9f, 0.3f), Color.white, Color.black, 0.35f);
            puffMaterials[Fire] = m.Tint("Fire", new Color(1f, 0.85f, 0.3f), Color.white, Color.black, 1f);
            puffMaterials[Flame] = m.Tint("Flame", new Color(1f, 0.45f, 0.1f), Color.white, Color.black, 0.9f);
            puffMaterials[Smoke] = m.Tint("Smoke", new Color(0.5f, 0.5f, 0.56f), Color.white, Color.black, 0.1f);
            for (int k = 0; k < PuffKinds; k++) puffMatrices[k] = new Matrix4x4[MaxPuffs];
        }

        void OnDestroy()
        {
            if (carMesh != null) Destroy(carMesh);
            if (puffMesh != null) Destroy(puffMesh);
            if (barMesh != null) Destroy(barMesh);
            if (carMaterial != null) Destroy(carMaterial);
            if (rocketMaterial != null) Destroy(rocketMaterial);
            if (tracerMaterial != null) Destroy(tracerMaterial);
            foreach (Material p in puffMaterials) if (p != null) Destroy(p);
        }

        /// <summary>One step, on the main thread, after the horde jobs of this frame are done.</summary>
        public void Step(float dt)
        {
            StepSoldiers(dt);
            StepCars(dt);
            StepRockets(dt);
            StepEffects(dt);
        }

        // ------------------------------------------------------------------ soldiers

        void StepSoldiers(float dt)
        {
            for (int i = 0; i < soldiers.Count; i++)
            {
                Soldier s = soldiers[i];
                if (m.HumanKind(s.slot) == HordeManager.Nobody)
                {
                    // bitten: a new one takes the post when no zombie is close to it
                    s.away += dt;
                    if (s.away < soldierRespawn) continue;
                    if (m.AnyZombieNear(s.post, 5f))
                    {
                        s.away = soldierRespawn - 1f;
                        continue;
                    }
                    s.away = 0f;
                    s.cooldown = random.NextFloat(0.4f, 1.2f);
                    m.SetHuman(s.slot, (byte)s.kind, s.post, s.facing);
                    continue;
                }

                s.cooldown -= dt;
                float3 aim = m.HumanAim(s.slot);
                if (s.cooldown > 0f || aim.z < 0.5f) continue;
                float2 at = m.HumanPosition(s.slot);
                float2 to = aim.xy - at;
                float far = math.length(to);
                if (far < 0.1f) continue;
                float2 dir = to / far;

                if (s.kind == PostKind.Gunner)
                {
                    s.cooldown = gunInterval * random.NextFloat(0.8f, 1.2f);
                    float2 hit = aim.xy;
                    if (random.NextFloat() < gunAccuracy) m.QueueHit(new HitShape { a = hit, b = hit, radius = 0.55f, power = 4f, push = dir }, -1);
                    else hit += random.NextFloat2Direction() * 0.9f;
                    Vector3 muzzle = new Vector3(at.x + dir.x * 1f, 0.68f, at.y + dir.y * 1f);
                    if (tracerCount < MaxTracers) tracers[tracerCount++] = new Tracer { from = muzzle, to = new Vector3(hit.x, 0.6f, hit.y), life = 0.07f };
                    AddPuff(Fire, muzzle, Vector3.zero, 0.34f, 0.07f);
                }
                else
                {
                    if (far < blastRadius + 1f) continue; // too close, he would hit himself
                    s.cooldown = bazookaInterval * random.NextFloat(0.8f, 1.2f);
                    if (rocketCount < MaxRockets) rockets[rocketCount++] = new Rocket { from = at + dir, to = aim.xy, duration = far / rocketSpeed };
                    AddPuff(Smoke, new Vector3(at.x - dir.x, 1f, at.y - dir.y), new Vector3(-dir.x, 0.4f, -dir.y) * 2f, 0.8f, 0.4f);
                }
            }
        }

        // ------------------------------------------------------------------ cars

        void PlaceCar(Car c)
        {
            c.pos = c.route[c.start];
            c.next = (c.start + 1) % c.route.Length;
            float2 to = c.route[c.next] - c.pos;
            c.heading = math.atan2(to.x, to.y);
            c.speed = carSpeed * 0.5f;
            c.health = carHealth;
            c.away = 0f;
            c.alive = true;
        }

        void StepCars(float dt)
        {
            for (int i = 0; i < cars.Count; i++)
            {
                Car c = cars[i];
                if (!c.alive)
                {
                    m.carSegments[i] = new float4(1e5f, 1e5f, 1e5f, 1e5f);
                    c.away += dt;
                    if (c.away < carRespawn) continue;
                    if (m.AnyZombieNear(c.route[c.start], 6f)) c.away = carRespawn - 1f;
                    else PlaceCar(c);
                    continue;
                }

                float2 fwd = new float2(math.sin(c.heading), math.cos(c.heading));
                int crowd = m.carSwarm[i];
                float top = math.lerp(carSpeed, 0.8f, math.saturate(crowd / math.max(carCrowdToStop, 1f)));
                for (int o = 0; o < cars.Count; o++)
                {
                    if (o == i || !cars[o].alive) continue;
                    float2 d = cars[o].pos - c.pos;
                    float len = math.length(d);
                    if (len < 8f && len > 0.01f && math.dot(d / len, fwd) > 0.7f) top = math.min(top, len < 5.5f ? 0f : 3f);
                }
                c.speed = Mathf.MoveTowards(c.speed, top, (c.speed > top ? 16f : 5f) * dt);

                float2 to = c.route[c.next] - c.pos;
                if (math.length(to) < 3.5f) c.next = (c.next + 1) % c.route.Length;
                float diff = math.atan2(to.x, to.y) - c.heading;
                diff -= math.round(diff / (2f * math.PI)) * 2f * math.PI;
                float turn = 2.6f * math.saturate(c.speed / 3f) * dt;
                c.heading += math.clamp(diff, -turn, turn);
                fwd = new float2(math.sin(c.heading), math.cos(c.heading));
                c.pos += fwd * c.speed * dt;

                c.health -= math.max(0, crowd - 5) * dt;
                if (c.health <= 0f)
                {
                    c.alive = false;
                    c.away = 0f;
                    Explode(c.pos, 3.4f);
                    m.carSegments[i] = new float4(1e5f, 1e5f, 1e5f, 1e5f);
                    continue;
                }
                float2 tail = c.pos - fwd * CarHalf;
                float2 nose = c.pos + fwd * CarHalf;
                m.carSegments[i] = new float4(tail, nose);
                // only the front runs people over, the sides just push them away
                if (c.speed > 4f) m.QueueHit(new HitShape { a = c.pos + fwd * 0.5f, b = nose + fwd * 0.15f, radius = CarRadius + 0.42f, power = 3f + c.speed * 0.6f, push = fwd }, i);
            }
        }

        // ------------------------------------------------------------------ rockets and explosions

        void StepRockets(float dt)
        {
            for (int i = rocketCount - 1; i >= 0; i--)
            {
                Rocket r = rockets[i];
                r.t += dt / math.max(r.duration, 0.05f);
                if (r.t >= 1f)
                {
                    Explode(r.to, blastRadius);
                    rockets[i] = rockets[--rocketCount];
                    continue;
                }
                rockets[i] = r;
                AddPuff(Smoke, RocketPosition(r, r.t), new Vector3(0f, 0.3f, 0f), 0.34f, 0.35f);
            }
        }

        static Vector3 RocketPosition(Rocket r, float t)
        {
            float2 p = math.lerp(r.from, r.to, t);
            return new Vector3(p.x, Mathf.Lerp(1f, 0.4f, t) + Mathf.Sin(t * Mathf.PI) * 1.1f, p.y);
        }

        void Explode(float2 at, float radius)
        {
            m.QueueHit(new HitShape { a = at, b = at, radius = radius, power = 8f }, -1);
            Vector3 c = new Vector3(at.x, 0.5f, at.y);
            AddPuff(Fire, c, Vector3.zero, radius * 1.5f, 0.2f);
            for (int i = 0; i < 9; i++)
            {
                float2 d = random.NextFloat2Direction() * random.NextFloat(0.4f, 1f);
                AddPuff(i % 3 == 0 ? Fire : Flame, c + new Vector3(d.x, 0f, d.y) * radius * 0.35f, new Vector3(d.x, random.NextFloat(0.3f, 1f), d.y) * radius * 2f, radius * random.NextFloat(0.4f, 0.7f), random.NextFloat(0.25f, 0.5f));
            }
            for (int i = 0; i < 5; i++)
            {
                float2 d = random.NextFloat2Direction() * random.NextFloat(0.2f, 1f);
                AddPuff(Smoke, c + new Vector3(d.x, 0.4f, d.y) * radius * 0.4f, new Vector3(d.x, 1.6f, d.y) * 1.4f, radius * random.NextFloat(0.4f, 0.6f), random.NextFloat(0.6f, 1f));
            }
        }

        // ------------------------------------------------------------------ thrown bodies and puffs

        /// <summary>A zombie was hit: throw its body and splash. Called by the manager just before it takes the zombie out.</summary>
        public void OnKill(float2 at, float heading, int look, float size, HitShape shape, int owner)
        {
            if (owner >= 0 && owner < cars.Count) cars[owner].speed = math.max(0f, cars[owner].speed - 0.6f);
            float2 away = at - math.lerp(shape.a, shape.b, 0.3f);
            float2 dir = math.normalizesafe(math.normalizesafe(away) + shape.push * 1.2f, new float2(0f, 1f));
            float power = shape.power * random.NextFloat(0.7f, 1.2f);
            if (corpseCount < MaxCorpses)
            {
                corpses[corpseCount++] = new Corpse
                {
                    pos = new Vector3(at.x, 0.1f, at.y), vel = new Vector3(dir.x * power, power * 0.75f, dir.y * power), heading = heading,
                    spin = random.NextFloat(4f, 11f), life = random.NextFloat(1.1f, 1.7f), size = size, look = look,
                };
            }
            AddPuff(Blood, new Vector3(at.x, 0.7f, at.y), new Vector3(dir.x, 1f, dir.y) * 1.5f, 0.75f, 0.3f);
        }

        void AddPuff(int kind, Vector3 pos, Vector3 vel, float size, float life)
        {
            if (puffCount >= MaxPuffs) return;
            puffs[puffCount++] = new Puff { kind = kind, pos = pos, vel = vel, size = size, life = life };
        }

        public void AddDust(Vector3 at, float size, float life)
        {
            AddPuff(Smoke, at, new Vector3(random.NextFloat(-1f, 1f), 1f, random.NextFloat(-1f, 1f)), size, life);
        }

        public void AddDust(Vector3 at, Vector3 vel, float size, float life)
        {
            AddPuff(Smoke, at, vel, size, life);
        }

        void StepEffects(float dt)
        {
            for (int i = puffCount - 1; i >= 0; i--)
            {
                puffs[i].age += dt;
                if (puffs[i].age >= puffs[i].life)
                {
                    puffs[i] = puffs[--puffCount];
                    continue;
                }
                puffs[i].pos += puffs[i].vel * dt;
                puffs[i].vel *= Mathf.Max(0f, 1f - 3f * dt);
            }
            for (int i = tracerCount - 1; i >= 0; i--)
            {
                tracers[i].life -= dt;
                if (tracers[i].life <= 0f) tracers[i] = tracers[--tracerCount];
            }
            for (int i = corpseCount - 1; i >= 0; i--)
            {
                Corpse c = corpses[i];
                c.life -= dt;
                if (c.life <= 0f)
                {
                    corpses[i] = corpses[--corpseCount];
                    continue;
                }
                c.vel.y -= 20f * dt;
                c.pos += c.vel * dt;
                if (c.pos.y < 0.18f)
                {
                    c.pos.y = 0.18f;
                    c.vel *= Mathf.Max(0f, 1f - 12f * dt);
                    c.tilt = Mathf.MoveTowards(c.tilt, Mathf.PI * 0.5f, 12f * dt);
                }
                else c.tilt = Mathf.MoveTowards(c.tilt, Mathf.PI * 0.5f, c.spin * dt);
                corpses[i] = c;
            }
        }

        /// <summary>Thrown bodies go into the same instanced draw as the living zombies of their colour.</summary>
        public void AppendCorpses(NativeArray<Matrix4x4> matrices, int stride, int[] perVariant)
        {
            for (int i = 0; i < corpseCount; i++)
            {
                Corpse c = corpses[i];
                float size = c.size * Mathf.Clamp01(c.life / 0.35f);
                int v = c.look;
                if (perVariant[v] >= stride) continue;
                matrices[v * stride + perVariant[v]++] = Matrix4x4.TRS(c.pos, Quaternion.Euler(-c.tilt * Mathf.Rad2Deg, c.heading * Mathf.Rad2Deg, 0f), new Vector3(size, size, size));
            }
        }

        public void Render()
        {
            if (m == null) return;
            int n = 0;
            for (int i = 0; i < cars.Count; i++)
            {
                if (!cars[i].alive) continue;
                float shake = m.carSwarm[i] > 6 ? Mathf.Sin(Time.time * 31f + i) * 2.5f : 0f;
                carMatrices[n++] = Matrix4x4.TRS(new Vector3(cars[i].pos.x, 0f, cars[i].pos.y), Quaternion.Euler(0f, cars[i].heading * Mathf.Rad2Deg, shake), Vector3.one);
            }
            if (n > 0) Graphics.RenderMeshInstanced(m.Params(carMaterial, true), carMesh, 0, carMatrices, n);

            for (int i = 0; i < rocketCount; i++)
            {
                Vector3 p = RocketPosition(rockets[i], rockets[i].t);
                Vector3 ahead = RocketPosition(rockets[i], rockets[i].t + 0.02f) - p;
                rocketMatrices[i] = Matrix4x4.TRS(p, Quaternion.LookRotation(ahead.sqrMagnitude > 1e-6f ? ahead : Vector3.forward), new Vector3(0.24f, 0.24f, 0.8f));
            }
            if (rocketCount > 0) Graphics.RenderMeshInstanced(m.Params(rocketMaterial, false), barMesh, 0, rocketMatrices, rocketCount);

            for (int i = 0; i < tracerCount; i++)
            {
                Vector3 d = tracers[i].to - tracers[i].from;
                float length = Mathf.Max(d.magnitude, 0.1f);
                barMatrices[i] = Matrix4x4.TRS((tracers[i].from + tracers[i].to) * 0.5f, Quaternion.LookRotation(d / length), new Vector3(0.07f, 0.07f, length));
            }
            if (tracerCount > 0) Graphics.RenderMeshInstanced(m.Params(tracerMaterial, false), barMesh, 0, barMatrices, tracerCount);

            for (int k = 0; k < PuffKinds; k++) puffDraw[k] = 0;
            for (int i = 0; i < puffCount; i++)
            {
                Puff p = puffs[i];
                float t = p.age / p.life;
                float size = p.size * (p.kind == Smoke ? Mathf.Sin(Mathf.Clamp01(t * 0.85f + 0.15f) * Mathf.PI) : Mathf.Min(1f, 0.5f + t * 3f) * (1f - t * t));
                puffMatrices[p.kind][puffDraw[p.kind]++] = Matrix4x4.TRS(p.pos, Quaternion.identity, new Vector3(size, size, size));
            }
            for (int k = 0; k < PuffKinds; k++)
            {
                if (puffDraw[k] > 0) Graphics.RenderMeshInstanced(m.Params(puffMaterials[k], false), puffMesh, 0, puffMatrices[k], puffDraw[k]);
            }
        }
    }
}
