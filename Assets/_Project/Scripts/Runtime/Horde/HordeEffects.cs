using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DawnOfPlay.LittleSoilders.Horde
{
    public enum HordePuff { Blood, Fire, Flame, Smoke, Dust }

    /// <summary>
    /// Everything short-lived: thrown bodies, puffs, tracers, shock rings, dark patches where something burned or fell, the mess a
    /// car makes in the crowd (goo that flies and leaves splats, body parts, sparks, tyre tracks), and the flat warnings on the
    /// ground (how far the guns reach, the lane of a charging car, the place a rocket will hit).
    /// All of it is instanced draws, there are no GameObjects and no physics.
    /// </summary>
    public class HordeEffects : MonoBehaviour
    {
        [Tooltip("Material with the LittleSoilders/HordeZone shader. Every mark on the ground is a copy of it.")]
        public Material zoneMaterial;

        [Header("Attack ranges on the ground")]
        public bool showRanges = true;
        public Color gunColor = new Color(1f, 0.25f, 0.22f);
        public Color bazookaColor = new Color(1f, 0.64f, 0.14f);
        [Range(0f, 1f)] public float rangeFill = 0.045f;
        [Range(0f, 1f)] public float rangeLine = 0.6f;

        [Header("Mess")]
        [Tooltip("How much flies around when a car runs somebody over. 0 = nothing, 1 = as made, 2 = twice as much.")]
        [Range(0f, 2f)] public float mess = 1f;
        [Tooltip("Brighter and more yellow than the zombies, or nobody would see it.")]
        public Color slime = new Color(0.76f, 1f, 0.16f);
        [Tooltip("Seconds the splats and tyre tracks stay on the ground.")]
        public float splatStay = 6f;

        const int MaxCorpses = 256;
        const int MaxPuffs = 640;
        const int MaxTracers = 48;
        const int MaxShocks = 16;
        const int MaxStains = 48;
        const int PuffKinds = 5;
        const int MaxDrops = 420;
        const int MaxSplats = 260;

        struct Tracer { public Vector3 from, to; public float life; }
        struct Puff { public Vector3 pos, vel; public float size, age, life; public int kind; }
        struct Corpse { public Vector3 pos, vel; public float heading, tilt, spin, life, size; public int look; }
        struct Shock { public float2 at; public float from, to, age, life; }
        struct Stain { public float2 at, half; public bool round; public float age, life; }
        enum DropKind { Goo, Skin, Cloth, Spark }
        const int DropKinds = 4;
        struct Drop { public Vector3 pos, vel, axis; public float size, age, life, spin, turn; public DropKind kind; public bool lies; }
        struct Splat { public float2 at; public float wide, along, turn, age, life; public bool round; }

        HordeManager m;
        readonly Tracer[] tracers = new Tracer[MaxTracers];
        readonly Puff[] puffs = new Puff[MaxPuffs];
        readonly Corpse[] corpses = new Corpse[MaxCorpses];
        readonly Shock[] shocks = new Shock[MaxShocks];
        readonly Stain[] stains = new Stain[MaxStains];
        readonly Drop[] drops = new Drop[MaxDrops];
        readonly Splat[] splats = new Splat[MaxSplats];
        int tracerCount, puffCount, corpseCount, shockCount, stainCount, dropCount, splatCount, splatNext;
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x3d91u);

        Mesh puffMesh, cube, circle, ring, strip;
        readonly HordeBatch[] puffBatch = new HordeBatch[PuffKinds];
        readonly HordeBatch[] dropBatch = new HordeBatch[DropKinds];
        HordeBatch tracerBatch, shockBatch, stainRound, stainSquare, splatRound, splatTrack;
        // drawn for one frame, by whoever asks for them in that frame
        HordeBatch gunFill, gunLine, bazookaFill, bazookaLine, laneAll, laneGrow, markLine, markFill, aim;
        int freshIn = -1;

        /// <summary>Called by the manager before anything else.</summary>
        public void Init(HordeManager manager)
        {
            m = manager;
            puffMesh = HordeMeshes.Puff();
            cube = HordeMeshes.Cube(0);
            circle = HordeMeshes.Circle(40);
            ring = HordeMeshes.Ring(56);
            strip = HordeMeshes.Strip();

            Color[] colors = { new Color(0.36f, 0.8f, 0.32f), new Color(1f, 0.86f, 0.42f), new Color(1f, 0.5f, 0.16f), new Color(0.32f, 0.32f, 0.38f), new Color(0.62f, 0.58f, 0.54f) };
            float[] glow = { 0.3f, 1f, 0.9f, 0.1f, 0.25f };
            for (int k = 0; k < PuffKinds; k++) puffBatch[k] = new HordeBatch(puffMesh, m.Tint(((HordePuff)k).ToString(), colors[k], Color.white, Color.black, glow[k]), MaxPuffs);
            tracerBatch = new HordeBatch(cube, m.Tint("Tracer", new Color(1f, 0.94f, 0.6f), Color.white, Color.black, 1f), MaxTracers);
            aim = new HordeBatch(cube, m.Tint("Aim", bazookaColor, Color.white, Color.black, 1f), 16);

            dropBatch[(int)DropKind.Goo] = new HordeBatch(puffMesh, m.Tint("Goo", slime, Color.white, Color.black, 0.8f), MaxDrops);
            dropBatch[(int)DropKind.Skin] = new HordeBatch(cube, m.Tint("Part Skin", new Color(0.4f, 0.78f, 0.42f), Color.white, Color.black, 0.15f), MaxDrops);
            dropBatch[(int)DropKind.Cloth] = new HordeBatch(cube, m.Tint("Part Cloth", new Color(0.4f, 0.36f, 0.5f), Color.white, Color.black, 0.1f), MaxDrops);
            dropBatch[(int)DropKind.Spark] = new HordeBatch(cube, m.Tint("Spark", new Color(1f, 0.88f, 0.5f), Color.white, Color.black, 1f), MaxDrops);

            // the order in which they lie on top of each other
            stainSquare = Mark(strip, new Color(0.05f, 0.05f, 0.07f, 0.55f), 0f, 0f, 0, 0, 2990, MaxStains);
            stainRound = Mark(circle, new Color(0.05f, 0.05f, 0.07f, 0.5f), 0f, 0f, 0, 0, 2990, MaxStains);
            splatTrack = Mark(strip, Alpha(slime * 0.6f, 0.75f), 0f, 0f, 16, 16, 2990, MaxSplats);
            splatRound = Mark(circle, Alpha(slime * 0.6f, 0.9f), 0f, 0f, 16, 16, 2990, MaxSplats);
            gunFill = Mark(circle, Alpha(gunColor, rangeFill), 0f, 0f, 2, 3, 2991, 64);
            gunLine = Mark(ring, Alpha(gunColor, rangeLine), 0.2f, 0.95f, 1, 3, 2992, 64);
            bazookaFill = Mark(circle, Alpha(bazookaColor, rangeFill * 0.6f), 0f, 0f, 8, 12, 2991, 32);
            bazookaLine = Mark(ring, Alpha(bazookaColor, rangeLine), 0.2f, 0.95f, 4, 12, 2992, 32);
            laneAll = Mark(strip, new Color(1f, 0.3f, 0.2f, 0.13f), 0f, 0f, 0, 0, 2993, 12);
            laneGrow = Mark(strip, new Color(1f, 0.42f, 0.25f, 0.24f), 0f, 0f, 0, 0, 2994, 12);
            markFill = Mark(circle, new Color(1f, 0.45f, 0.1f, 0.3f), 0f, 0f, 0, 0, 2995, 16);
            markLine = Mark(ring, new Color(1f, 0.6f, 0.15f, 0.95f), 0.22f, 0f, 0, 0, 2996, 16);
            shockBatch = Mark(ring, new Color(1f, 0.96f, 0.88f, 0.6f), 0.7f, 0f, 0, 0, 2997, MaxShocks);
        }

        static Color Alpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        /// <summary>stencil 0 = every one is drawn by itself, otherwise all of them get one common outline.</summary>
        HordeBatch Mark(Mesh mesh, Color color, float width, float dash, int stencil, int bits, int queue, int most)
        {
            Material material = new Material(zoneMaterial) { name = "Mark", enableInstancing = true, renderQueue = queue };
            material.SetColor("_Color", color);
            material.SetFloat("_Width", width);
            material.SetFloat("_Dash", dash);
            material.SetFloat("_Speed", dash > 0f ? 0.25f : 0f);
            material.SetFloat("_Ref", stencil);
            material.SetFloat("_Mask", stencil > 0 ? bits : 255);
            material.SetFloat("_Comp", (float)(stencil > 0 ? CompareFunction.Greater : CompareFunction.Always));
            material.SetFloat("_Op", (float)(stencil > 0 ? StencilOp.Replace : StencilOp.Keep));
            return new HordeBatch(mesh, material, most);
        }

        void OnDestroy()
        {
            foreach (Mesh mesh in new[] { puffMesh, cube, circle, ring, strip }) if (mesh != null) Destroy(mesh);
            foreach (HordeBatch b in puffBatch) if (b != null) b.Free();
            foreach (HordeBatch b in dropBatch) if (b != null) b.Free();
            foreach (HordeBatch b in new[] { tracerBatch, shockBatch, stainRound, stainSquare, splatRound, splatTrack, gunFill, gunLine, bazookaFill, bazookaLine, laneAll, laneGrow, markLine, markFill, aim }) if (b != null) b.Free();
        }

        public void Clear()
        {
            tracerCount = puffCount = corpseCount = shockCount = stainCount = dropCount = splatCount = splatNext = 0;
            freshIn = -1;
            Fresh();
        }

        float Any(float a, float b)
        {
            return random.NextFloat(a, b);
        }

        // ------------------------------------------------------------------ things that happen

        /// <summary>A zombie was killed: throw its body. Called by the manager just before it takes the zombie out.</summary>
        public void Body(float2 at, float heading, int look, float size, HitShape shape)
        {
            bool car = shape.plough != 0;
            float2 dir = math.normalizesafe(math.normalizesafe(at - math.lerp(shape.a, shape.b, 0.3f)) + shape.push * (car ? 1.5f : 1.2f), new float2(0f, 1f));
            float power = shape.power * (car ? Any(0.3f, 1f) : Any(0.7f, 1.2f)); // a car throws some and rolls over others
            if (corpseCount < MaxCorpses)
            {
                corpses[corpseCount++] = new Corpse
                {
                    pos = new Vector3(at.x, 0.2f, at.y), vel = new Vector3(dir.x * power, power * (car ? Any(0.4f, 0.8f) : 0.7f), dir.y * power), heading = heading,
                    spin = Any(4f, 11f), life = car ? Any(1.5f, 2.2f) : Any(1.1f, 1.7f), size = size, look = look,
                };
            }
            if (car) Splash(new Vector3(at.x, 0.55f, at.y), new Vector3(dir.x, 0f, dir.y), shape.power, 8, 2);
            AddPuff(HordePuff.Blood, new Vector3(at.x, 0.7f, at.y), new Vector3(dir.x, 1f, dir.y) * 1.5f, car ? 1.15f : 0.65f, 0.28f);
            HordeSound.Play(SfxId.HitBody, new Vector3(at.x, 0f, at.y), 0.4f, car ? 0.75f : 1f);
        }

        /// <summary>Somebody was turned into a zombie.</summary>
        public void Bite(float2 at)
        {
            AddPuff(HordePuff.Blood, new Vector3(at.x, 0.7f, at.y), Vector3.up, 1.1f, 0.25f);
            HordeSound.Play(SfxId.Pickup, new Vector3(at.x, 0f, at.y), 0.45f);
        }

        public void AddPuff(HordePuff kind, Vector3 pos, Vector3 vel, float size, float life)
        {
            if (puffCount < MaxPuffs) puffs[puffCount++] = new Puff { kind = (int)kind, pos = pos, vel = vel, size = size, life = life };
        }

        /// <summary>Goo and body parts that fly this way. Every drop of goo leaves a splat where it lands, and there is a big one right here.</summary>
        public void Splash(Vector3 at, Vector3 way, float power, int drips, int parts)
        {
            if (mess <= 0f) return;
            AddSplat(new float2(at.x, at.z), Any(0.45f, 0.8f));
            for (int i = Mathf.RoundToInt(drips * mess); i > 0; i--)
            {
                Vector3 vel = way * (power * Any(0.15f, 0.95f)) + new Vector3(Any(-1f, 1f), 0f, Any(-1f, 1f)) * (power * 0.32f) + Vector3.up * (power * Any(0.3f, 0.85f)); // over their heads
                AddDrop(DropKind.Goo, at, vel, Any(0.16f, 0.4f), 2f);
            }
            for (int i = Mathf.RoundToInt(parts * mess); i > 0; i--)
            {
                Vector3 vel = way * (power * Any(0.2f, 0.75f)) + new Vector3(Any(-1f, 1f), 0f, Any(-1f, 1f)) * (power * 0.3f) + Vector3.up * (power * Any(0.35f, 0.75f));
                AddDrop(i % 2 == 0 ? DropKind.Skin : DropKind.Cloth, at + Vector3.up * 0.2f, vel, Any(0.17f, 0.3f), Any(1.2f, 1.9f));
            }
        }

        /// <summary>The first moment of a car in the crowd: a flash, sparks from the bumper and a wave of goo.</summary>
        public void Smash(Vector3 nose, Vector3 way, float power)
        {
            // a star of short bright rays around a small core
            Vector3 side = new Vector3(way.z, 0f, -way.x);
            AddPuff(HordePuff.Fire, nose + Vector3.up * 0.5f, way * 4f, 1.1f, 0.09f);
            for (int i = 0; i < 9; i++)
            {
                float a = Mathf.Lerp(-1.9f, 1.9f, i / 8f) + Any(-0.12f, 0.12f);
                Vector3 ray = (way * Mathf.Cos(a) + side * Mathf.Sin(a)) * Any(1.9f, 3.4f) + Vector3.up * Any(0.3f, 1.5f);
                AddTracer(nose + Vector3.up * 0.5f + ray * 0.35f, nose + Vector3.up * 0.5f + ray);
            }
            for (int i = 0; i < 6; i++) AddPuff(HordePuff.Blood, nose + side * Any(-0.9f, 0.9f), way * Any(2f, 7f) + side * Any(-7f, 7f) + Vector3.up * Any(2f, 5f), Any(0.9f, 1.7f), Any(0.25f, 0.4f));
            if (mess <= 0f) return;
            for (int i = Mathf.RoundToInt(16 * mess); i > 0; i--) AddDrop(DropKind.Spark, nose + side * Any(-0.9f, 0.9f), way * Any(3f, 13f) + side * Any(-11f, 11f) + Vector3.up * Any(2f, 9f), Any(0.05f, 0.09f), Any(0.25f, 0.5f));
            for (int i = Mathf.RoundToInt(34 * mess); i > 0; i--)
            {
                float out_ = Any(-1f, 1f);
                AddDrop(DropKind.Goo, nose + side * out_ * 0.9f, way * (power * Any(0.3f, 0.9f)) + side * (out_ * power * 0.75f) + Vector3.up * (power * Any(0.35f, 0.9f)), Any(0.18f, 0.45f), 2f);
            }
        }

        void AddDrop(DropKind kind, Vector3 pos, Vector3 vel, float size, float life)
        {
            if (dropCount >= MaxDrops) return;
            drops[dropCount++] = new Drop { kind = kind, pos = pos, vel = vel, size = size, life = life, axis = new Vector3(Any(-1f, 1f), Any(-1f, 1f), Any(-1f, 1f)).normalized, spin = Any(300f, 900f), turn = Any(0f, 360f) };
        }

        void AddSplat(float2 at, float radius)
        {
            PutSplat(new Splat { at = at, wide = radius, along = radius, round = true, life = splatStay * Any(0.75f, 1.15f) });
        }

        /// <summary>One piece of a slimy tyre track.</summary>
        public void AddTrack(float2 at, float heading, float length, float part)
        {
            PutSplat(new Splat { at = at, wide = 0.17f * part, along = length, turn = heading * Mathf.Rad2Deg, life = splatStay });
        }

        /// <summary>When there are too many the oldest one goes.</summary>
        void PutSplat(Splat s)
        {
            splats[splatNext] = s;
            splatNext = (splatNext + 1) % MaxSplats;
            splatCount = Mathf.Min(splatCount + 1, MaxSplats);
        }

        public void AddTracer(Vector3 from, Vector3 to)
        {
            if (tracerCount < MaxTracers) tracers[tracerCount++] = new Tracer { from = from, to = to, life = 0.06f };
        }

        /// <summary>A ring that runs outwards over the ground.</summary>
        public void AddShock(float2 at, float from, float to, float life)
        {
            if (shockCount < MaxShocks) shocks[shockCount++] = new Shock { at = at, from = from, to = to, life = life };
        }

        /// <summary>A dark patch: burned (round) or covered in rubble (square).</summary>
        public void AddStain(float2 at, float2 half, bool round, float life)
        {
            if (stainCount >= MaxStains) stains[0] = stains[--stainCount];
            stains[stainCount++] = new Stain { at = at, half = half, round = round, life = life };
        }

        /// <summary>Fire, smoke and a shock ring. What it does to the horde is up to the caller.</summary>
        public void Explode(float2 at, float size)
        {
            Vector3 c = new Vector3(at.x, 0.5f, at.y);
            AddPuff(HordePuff.Fire, c, Vector3.zero, size * 1.5f, 0.14f);
            for (int i = 0; i < 7; i++)
            {
                float2 d = random.NextFloat2Direction() * Any(0.4f, 1f);
                AddPuff(HordePuff.Flame, c + new Vector3(d.x, 0f, d.y) * size * 0.35f, new Vector3(d.x, Any(0.4f, 1.1f), d.y) * size * 1.8f, size * Any(0.4f, 0.65f), Any(0.2f, 0.4f));
            }
            for (int i = 0; i < 5; i++)
            {
                float2 d = random.NextFloat2Direction() * Any(0.2f, 1f);
                AddPuff(HordePuff.Smoke, c + new Vector3(d.x, 0.4f, d.y) * size * 0.4f, new Vector3(d.x, 1.7f, d.y) * 1.3f, size * Any(0.4f, 0.6f), Any(0.6f, 1f));
            }
            AddShock(at, size * 0.4f, size * 1.7f, 0.3f);
            AddStain(at, new float2(size * 0.7f, size * 0.7f), true, 7f);
            HordeSound.Play(SfxId.ExplosionBig, c, 0.8f);
        }

        // ------------------------------------------------------------------ warnings, for one frame each

        void Fresh()
        {
            if (freshIn == Time.frameCount) return;
            freshIn = Time.frameCount;
            gunFill.count = gunLine.count = bazookaFill.count = bazookaLine.count = 0;
            laneAll.count = laneGrow.count = markLine.count = markFill.count = aim.count = 0;
        }

        static Matrix4x4 Flat(float2 at, float y, float size, float strength)
        {
            return Matrix4x4.TRS(new Vector3(at.x, y, at.y), Quaternion.identity, new Vector3(size, Mathf.Max(strength, 0.001f), size));
        }

        /// <summary>How far somebody shoots. Everybody's ranges flow together into one area.</summary>
        public void ShowRange(float2 at, float radius, bool bazooka, float strength)
        {
            Fresh();
            if (!showRanges || strength < 0.02f) return;
            (bazooka ? bazookaFill : gunFill).Add(Flat(at, 0.03f, radius - 0.2f, strength));
            (bazooka ? bazookaLine : gunLine).Add(Flat(at, 0.03f, radius, strength));
        }

        /// <summary>The way a car is about to charge. part = 0..1, how soon.</summary>
        public void ShowLane(float2 from, float heading, float halfWidth, float length, float part, float strength)
        {
            Fresh();
            Quaternion turn = Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);
            Vector3 at = new Vector3(from.x, 0.045f, from.y);
            laneAll.Add(Matrix4x4.TRS(at, turn, new Vector3(halfWidth, Mathf.Max(strength, 0.001f), length)));
            laneGrow.Add(Matrix4x4.TRS(at, turn, new Vector3(halfWidth, Mathf.Max(strength, 0.001f), length * Mathf.Clamp01(part))));
        }

        /// <summary>A rocket will hit here. part = 0..1, how soon.</summary>
        public void ShowMark(float2 at, float radius, float part)
        {
            Fresh();
            markLine.Add(Flat(at, 0.06f, radius, 1f));
            markFill.Add(Flat(at, 0.05f, radius * Mathf.Clamp01(part), 1f));
        }

        /// <summary>Somebody takes aim.</summary>
        public void ShowAim(Vector3 from, Vector3 to)
        {
            Fresh();
            aim.Add(Beam(from, to, 0.06f));
        }

        static Matrix4x4 Beam(Vector3 from, Vector3 to, float thick)
        {
            Vector3 d = to - from;
            float length = Mathf.Max(d.magnitude, 0.1f);
            return Matrix4x4.TRS((from + to) * 0.5f, Quaternion.LookRotation(d / length), new Vector3(thick, thick, length));
        }

        // ------------------------------------------------------------------ every frame

        public void Step(float dt)
        {
            Fresh();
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
            for (int i = shockCount - 1; i >= 0; i--)
            {
                shocks[i].age += dt;
                if (shocks[i].age >= shocks[i].life) shocks[i] = shocks[--shockCount];
            }
            for (int i = stainCount - 1; i >= 0; i--)
            {
                stains[i].age += dt;
                if (stains[i].age >= stains[i].life) stains[i] = stains[--stainCount];
            }
            for (int i = 0; i < splatCount; i++) splats[i].age += dt;
            for (int i = dropCount - 1; i >= 0; i--)
            {
                Drop d = drops[i];
                d.age += dt;
                bool gone = d.age >= d.life;
                if (!d.lies)
                {
                    d.vel.y -= 22f * dt;
                    d.pos += d.vel * dt;
                    d.turn += d.spin * dt;
                    float floor = d.kind == DropKind.Skin || d.kind == DropKind.Cloth ? d.size * 0.4f : 0.05f;
                    if (d.pos.y < floor && d.vel.y < 0f)
                    {
                        d.pos.y = floor;
                        if (d.kind == DropKind.Goo)
                        {
                            AddSplat(new float2(d.pos.x, d.pos.z), d.size * Any(1f, 1.9f));
                            gone = true;
                        }
                        else if (d.vel.y < -4f)
                        {
                            d.vel = new Vector3(d.vel.x * 0.55f, d.vel.y * -0.38f, d.vel.z * 0.55f);
                            d.spin *= 0.5f;
                        }
                        else d.lies = true;
                    }
                }
                if (gone) drops[i] = drops[--dropCount];
                else drops[i] = d;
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
        public void AppendCorpses(NativeArray<Matrix4x4> matrices, int stride, int[] perVariant, NativeArray<float4> rows, Vector4 fall)
        {
            for (int i = 0; i < corpseCount; i++)
            {
                Corpse c = corpses[i];
                float size = c.size * Mathf.Clamp01(c.life / 0.35f);
                int v = c.look;
                if (perVariant[v] >= stride) continue;
                if (fall.y > 0f)
                {
                    // the characters have a fall of their own; thrown bodies only turn a little on top of it
                    float down = Mathf.Clamp01(c.tilt / (Mathf.PI * 0.5f)), row = fall.x + fall.y * (0.3f + 0.7f * down), air = Mathf.Clamp01((c.pos.y - 0.2f) * 1.2f);
                    int at = v * stride + perVariant[v]++;
                    rows[at] = new float4(row, row, 0f, 0f);
                    matrices[at] = Matrix4x4.TRS(c.pos + Vector3.down * 0.16f, Quaternion.Euler(-35f * air, c.heading * Mathf.Rad2Deg, 0f), new Vector3(size, size, size));
                    continue;
                }
                matrices[v * stride + perVariant[v]++] = Matrix4x4.TRS(c.pos, Quaternion.Euler(-c.tilt * Mathf.Rad2Deg, c.heading * Mathf.Rad2Deg, 0f), new Vector3(size, size, size));
            }
        }

        public void Render()
        {
            if (m == null) return;
            foreach (HordeBatch b in puffBatch) b.count = 0;
            for (int i = 0; i < puffCount; i++)
            {
                Puff p = puffs[i];
                float t = p.age / p.life;
                bool soft = p.kind >= (int)HordePuff.Smoke;
                float size = p.size * (soft ? Mathf.Sin(Mathf.Clamp01(t * 0.85f + 0.15f) * Mathf.PI) : Mathf.Min(1f, 0.5f + t * 3f) * (1f - t * t));
                puffBatch[p.kind].Add(Matrix4x4.TRS(p.pos, Quaternion.identity, new Vector3(size, size, size)));
            }
            foreach (HordeBatch b in puffBatch) b.Draw(m);

            tracerBatch.count = 0;
            for (int i = 0; i < tracerCount; i++) tracerBatch.Add(Beam(tracers[i].from, tracers[i].to, 0.07f));
            tracerBatch.Draw(m);

            stainRound.count = stainSquare.count = 0;
            for (int i = 0; i < stainCount; i++)
            {
                Stain s = stains[i];
                float strength = Mathf.Clamp01(s.age * 6f) * Mathf.Clamp01((s.life - s.age) / 2f);
                if (s.round) stainRound.Add(Flat(s.at, 0.015f, s.half.x, strength));
                else stainSquare.Add(Matrix4x4.TRS(new Vector3(s.at.x, 0.012f, s.at.y - s.half.y), Quaternion.identity, new Vector3(s.half.x, Mathf.Max(strength, 0.001f), s.half.y * 2f)));
            }
            stainRound.Draw(m);
            stainSquare.Draw(m);

            splatRound.count = splatTrack.count = 0;
            for (int i = 0; i < splatCount; i++)
            {
                Splat s = splats[i];
                if (s.age >= s.life) continue;
                // it spreads a little when it lands and dries out at the end
                float left = Mathf.Clamp01((s.life - s.age) / 1.5f), grown = s.round ? 0.5f + 0.5f * Mathf.Clamp01(s.age * 9f) : 1f;
                if (s.round) splatRound.Add(Flat(s.at, 0.02f, s.wide * grown * (0.6f + 0.4f * left), left));
                else splatTrack.Add(Matrix4x4.TRS(new Vector3(s.at.x, 0.019f, s.at.y), Quaternion.Euler(0f, s.turn, 0f), new Vector3(s.wide, Mathf.Max(left, 0.001f), s.along)));
            }
            splatTrack.Draw(m);
            splatRound.Draw(m);

            foreach (HordeBatch b in dropBatch) b.count = 0;
            for (int i = 0; i < dropCount; i++)
            {
                Drop d = drops[i];
                float size = d.size * Mathf.Clamp01((d.life - d.age) / 0.2f);
                if (d.kind == DropKind.Goo || d.kind == DropKind.Spark)
                {
                    // stretched the way it flies
                    float fast = d.vel.magnitude;
                    dropBatch[(int)d.kind].Add(Matrix4x4.TRS(d.pos, fast > 0.1f ? Quaternion.LookRotation(d.vel / fast) : Quaternion.identity, new Vector3(size, size, size * (1f + fast * (d.kind == DropKind.Goo ? 0.09f : 0.45f)))));
                }
                else dropBatch[(int)d.kind].Add(Matrix4x4.TRS(d.pos, Quaternion.AngleAxis(d.turn, d.axis), new Vector3(size * 0.8f, size * 1.7f, size * 0.8f)));
            }
            foreach (HordeBatch b in dropBatch) b.Draw(m);

            gunFill.Draw(m);
            gunLine.Draw(m);
            bazookaFill.Draw(m);
            bazookaLine.Draw(m);
            laneAll.Draw(m);
            laneGrow.Draw(m);
            markFill.Draw(m);
            markLine.Draw(m);
            aim.Draw(m);

            shockBatch.count = 0;
            for (int i = 0; i < shockCount; i++)
            {
                float t = shocks[i].age / shocks[i].life;
                shockBatch.Add(Flat(shocks[i].at, 0.07f, Mathf.Lerp(shocks[i].from, shocks[i].to, 1f - (1f - t) * (1f - t)), 1f - t));
            }
            shockBatch.Draw(m);
        }
    }

    /// <summary>One mesh in one material at many places.</summary>
    public class HordeBatch
    {
        public readonly Mesh mesh;
        public readonly Material material;
        public readonly Matrix4x4[] matrices;
        public readonly ShadowCastingMode shadows;
        public int count;

        public HordeBatch(Mesh mesh, Material material, int most, ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            this.mesh = mesh;
            this.material = material;
            this.shadows = shadows;
            matrices = new Matrix4x4[most];
        }

        public void Add(Matrix4x4 place)
        {
            if (count < matrices.Length) matrices[count++] = place;
        }

        public void Draw(HordeManager m)
        {
            for (int s = 0; s < count; s += 1023) Graphics.RenderMeshInstanced(m.Params(material, shadows), mesh, 0, matrices, Mathf.Min(1023, count - s), s);
        }

        /// <summary>The material is a copy made for this batch, the mesh may be shared.</summary>
        public void Free()
        {
            if (material != null) Object.Destroy(material);
        }
    }

    /// <summary>Sounds of the horde scenes, quieter the further they are from the horde. Silent when the scene has no <see cref="Sfx"/>.</summary>
    public static class HordeSound
    {
        const float Range = 45f;

        public static void Play(SfxId id, Vector3 at, float volume = 1f, float pitch = 1f)
        {
            if (Sfx.I == null) return;
            HordeManager m = HordeManager.I;
            if (m != null)
            {
                float far = Mathf.Clamp01((Vector3.Distance(at, m.Centroid) - m.Extent) / Range);
                volume *= (1f - far) * (1f - far);
            }
            if (volume > 0.02f) Sfx.Play(id, at, volume, pitch);
        }
    }
}
