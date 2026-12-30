using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Taking buildings. Push the horde into one and they throw themselves at it. A horde that is big enough floods over the
    /// roof, tears it apart and rides it down; the people inside join in. One that is too small heaps up as far as it can, strains,
    /// and falls off again, and the bar next to the building shows how far they got. Steer away at any moment and they let go.
    /// The climbing itself is in HordeSimJob, this script decides how far up they get and draws the buildings.
    /// </summary>
    public partial class HordeBuildings : MonoBehaviour
    {
        [Tooltip("Every HordeBuilding under this object can be taken.")]
        public Transform root;

        [Header("Attack")]
        [Tooltip("The attack starts when you push towards a building from this close, in metres.")]
        public float grabDistance = 4.5f;
        [Tooltip("Share of the horde that goes up once it is big enough.")]
        [Range(0f, 1f)] public float roofShare = 0.94f;
        [Tooltip("1 = as set on each building, 2 = everything falls twice as fast.")]
        public float demolitionSpeed = 1f;
        [Tooltip("Seconds the broken pieces lie on the ground before they are gone.")]
        public float piecesStay = 0.8f;
        [Tooltip("A moment of slow motion when one starts to fall.")]
        public bool slowDown;
        [Tooltip("It stands again this long after it fell, once the horde has left. 0 = it stays down.")]
        public float rebuildAfter;

        public enum Step { Whole, Climb, Strain, Slip, Regroup, Crush, Fall, Gone }

        const byte InPlace = 0, Flying = 1, Lying = 2, Away = 3;
        const float Gravity = 16f;
        const float Sunk = 0.6f;        // metres it has gone down by the time it gives way
        const float Vanish = 0.35f;     // seconds a piece takes to go
        const int MostFlying = 170;

        internal struct Piece
        {
            public Matrix4x4 home;
            public Vector3 at, size, pos, vel, axis;
            public Quaternion turn, flat;
            public float spin, life, rest;
            public byte state;
            public int paint;
        }

        /// <summary>One building and how it is doing.</summary>
        public partial class Site
        {
            public HordeBuilding b;
            public Step step;
            public float time;
            /// <summary>0..1 of its height: how far up they may go right now, and how far this horde can get.</summary>
            public float climb, limit;
            /// <summary>0..1 of its height: where the highest of them really is, and the best try so far.</summary>
            public float peak, best;
            /// <summary>1 = untouched, 0 = it falls.</summary>
            public float left = 1f;
            public float fade;
            public int on;
            public Vector3 middle;

            internal HouseShape shape;
            internal Mesh mesh;
            internal Material material;
            internal Bounds bounds;
            internal Piece[] pieces;
            internal int[] order;
            /// <summary>Pieces that have come off, in the air, and in the air or on the ground.</summary>
            internal int loosened, flying, loose, index = -1;
            internal bool open, stale;
            internal float heat, pile, drop, dropSpeed, gone, shownFade = -1f;
            internal Matrix4x4 place;
            internal Quaternion lean = Quaternion.identity, leanBefore = Quaternion.identity;
            internal readonly HordeBatch[] batch = new HordeBatch[3];

            public bool Standing { get { return shape.standing != 0; } }
            /// <summary>Metres from its walls, negative inside.</summary>
            public float Outside(float2 p) { return shape.Outside(p); }
        }

        HordeManager m;
        HordeCamera cam;
        readonly List<Site> sites = new List<Site>();
        readonly Mesh[] cubes = new Mesh[3];
        Site attacked, candidate;
        float hold, leaving, dustDebt, crumble;
        bool pushing;
        int horde;
        float pack;
        readonly System.Random random = new System.Random(5);

        public List<Site> Sites { get { return sites; } }
        /// <summary>The one they are on right now, or null.</summary>
        public Site Attacked { get { return attacked; } }

        /// <summary>Extra room for the steering point. While the horde sits on a building its middle is the building, so without this the point could never get away.</summary>
        public float LeashBonus
        {
            get
            {
                float bonus = 0f;
                foreach (Site s in sites) if (s == attacked || (s.Standing && s.shape.released < 2.5f)) bonus = Mathf.Max(bonus, 5f + math.cmax(s.shape.half));
                return bonus;
            }
        }

        /// <summary>Called by the manager before the walk map is made.</summary>
        public void Init(HordeManager manager)
        {
            m = manager;
            cam = m.cameraTransform != null ? m.cameraTransform.GetComponent<HordeCamera>() : null;
            for (int p = 0; p < 3; p++) cubes[p] = HordeMeshes.Cube(p);
            if (root == null) return;
            foreach (HordeBuilding b in root.GetComponentsInChildren<HordeBuilding>())
            {
                if (b.preview != null) b.preview.SetActive(false);
                sites.Add(MakeSite(b));
            }
        }

        void OnDestroy()
        {
            foreach (Mesh cube in cubes) if (cube != null) Destroy(cube);
            foreach (Site s in sites)
            {
                if (s.mesh != null) Destroy(s.mesh);
                if (s.material != null) Destroy(s.material);
                FreeWhole(s);
            }
        }

        Site MakeSite(HordeBuilding b)
        {
            Site s = new Site { b = b, middle = new Vector3(b.transform.position.x, 0f, b.transform.position.z) };
            s.material = m.Tint(b.title, b.wall, b.windows, b.roof, 0f);
            s.bounds = new Bounds(s.middle + Vector3.up * b.Top * 0.5f, new Vector3(b.size.x + 1f, b.Top + 1f, b.size.z + 1f));

            List<Matrix4x4> boxes = new List<Matrix4x4>();
            List<int> paint = new List<int>();
            b.Boxes(boxes, paint, random);
            s.pieces = new Piece[boxes.Count];
            s.order = new int[boxes.Count];
            float[] when = new float[boxes.Count];
            for (int i = 0; i < boxes.Count; i++)
            {
                Vector3 at = boxes[i].GetColumn(3);
                s.pieces[i] = new Piece { home = boxes[i], at = at, size = boxes[i].lossyScale, paint = paint[i] };
                s.order[i] = i;
                // what comes off first: the roof and the top, and windows burst everywhere
                when[i] = Range(0f, 0.7f) + (1f - at.y / b.Top) * 0.7f + (paint[i] == 1 ? -0.4f : 0f);
            }
            System.Array.Sort(when, s.order);

            boxes.Add(Matrix4x4.TRS(Vector3.up * (b.size.y - 0.1f) * 0.5f, Quaternion.identity, new Vector3(b.size.x - 0.2f, b.size.y - 0.1f, b.size.z - 0.2f)));
            paint.Add(2);
            float hx = b.size.x * 0.5f - 0.02f, hz = b.size.z * 0.5f - 0.02f, top = b.size.y - 0.02f;
            s.mesh = HordeMeshes.Merge(b.title, boxes, paint, v => Mathf.Abs(v.x) < hx && Mathf.Abs(v.z) < hz && v.y < top);
            Restore(s);
            return s;
        }

        /// <summary>As if nothing had happened.</summary>
        void Restore(Site s)
        {
            for (int i = 0; i < s.pieces.Length; i++) s.pieces[i].state = InPlace;
            s.step = Step.Whole;
            s.time = s.climb = s.limit = s.peak = s.best = s.heat = s.pile = s.drop = s.dropSpeed = s.gone = s.fade = 0f;
            s.left = 1f;
            s.loosened = s.flying = s.loose = s.on = 0;
            s.index = -1;
            s.open = false;
            s.stale = true;
            s.place = Matrix4x4.Translate(s.middle);
            s.lean = Quaternion.identity;
            s.shape = new HouseShape
            {
                standing = 1, centre = new float2(s.middle.x, s.middle.z), half = new float2(s.b.size.x, s.b.size.z) * 0.5f, axis = new float2(1f, 0f),
                wall = s.b.size.y, rise = s.b.roofRise, rush = 1f, climbRate = 1f, released = 99f,
            };
            RestoreWhole(s);
        }

        /// <summary>Puts every building up again.</summary>
        public void RestoreAll()
        {
            bool changed = false;
            attacked = null;
            candidate = null;
            foreach (Site s in sites)
            {
                changed |= !s.Standing;
                Restore(s);
            }
            if (changed) m.RebuildMap();
        }

        /// <summary>Marks the ground of every standing building as solid, except this one.</summary>
        public void Stamp(HordeGrid grid, NativeArray<byte> blocked, Site without = null)
        {
            foreach (Site s in sites)
            {
                if (!s.Standing || s == without) continue;
                int2 a = grid.CellOf(s.shape.centre - s.shape.half + 0.01f), b = grid.CellOf(s.shape.centre + s.shape.half - 0.01f);
                for (int y = a.y; y <= b.y; y++) for (int x = a.x; x <= b.x; x++) blocked[y * grid.width + x] = 1;
            }
        }

        /// <summary>Is a standing building this close to the point?</summary>
        public bool StandsAt(float2 p, float near)
        {
            foreach (Site s in sites) if (s.Standing && s.shape.Outside(p) < near) return true;
            return false;
        }

        // ------------------------------------------------------------------ the fight

        static float2 Towards(Site s, float2 focus)
        {
            float2 l = s.shape.Local(focus);
            return math.normalizesafe(s.shape.OutsideLocal(l) > 0.05f ? math.clamp(l, -s.shape.half, s.shape.half) - l : -l);
        }

        /// <summary>
        /// Before the horde moves: what are they attacking, and how far up do they get? An attack starts by pushing the stick
        /// towards a building from close by, goes on while the stick is let go, and ends as soon as the stick points along the
        /// wall or away from it.
        /// </summary>
        public void Before(float2 focus, float2 wish, float dt)
        {
            if (m == null) return;
            horde = m.Count;
            pack = m.PackRadius(horde);
            bool steering = math.lengthsq(wish) > 0.3f;
            float2 dir = steering ? math.normalize(wish) : float2.zero;

            if (attacked == null)
            {
                Site best = null;
                float near = grabDistance;
                pushing = false;
                for (int i = 0; steering && i < sites.Count; i++)
                {
                    Site s = sites[i];
                    if (!s.Standing) continue;
                    float outside = s.shape.Outside(focus);
                    // walking past one is not an attack: from further away the stick has to point right at it
                    if (outside >= near || math.dot(dir, Towards(s, focus)) < (outside < 1.5f ? 0.4f : 0.7f)) continue;
                    near = outside;
                    best = s;
                }
                hold = best != null && best == candidate ? hold + dt : 0f;
                candidate = best;
                if (best != null && hold > 0.08f) Begin(best);
            }
            else if (attacked.step != Step.Fall)
            {
                float push = steering ? math.dot(dir, Towards(attacked, focus)) : 0f;
                pushing = steering && push > 0.35f;
                leaving = steering && push < 0.15f ? leaving + dt : 0f;
                if (leaving > 0.1f || attacked.shape.Outside(focus) > grabDistance + pack + 6f) LetGo();
            }

            foreach (Site s in sites)
            {
                s.index = -1;
                if (!s.Standing) continue;
                s.shape.released += dt;
                if (s == attacked) StepAttack(s, dt);
                else
                {
                    s.climb = Mathf.MoveTowards(s.climb, 0f, dt * 1.5f);
                    s.pile = Mathf.MoveTowards(s.pile, 0f, dt * 2.5f);
                    s.heat = Mathf.MoveTowards(s.heat, 0f, dt * 2f);
                    s.shape.slip = 0f;
                    s.shape.full = 0;
                }
                s.shape.attack = (byte)(s == attacked ? 1 : 0);
                s.shape.climbTo = s.climb * s.b.size.y;
                s.shape.heap = Mathf.Min(s.b.size.y + 0.4f, 3.7f) * s.pile;
                s.shape.ramp = 0.6f + 3f * s.pile;
                s.shape.reach = 9f + pack;
                if (s == attacked || s.on > 0 || s.shape.released < 4f || s.shape.Outside(focus) < pack + 10f) s.index = m.AddHouse(s.shape);
            }
        }

        void Begin(Site s)
        {
            attacked = s;
            leaving = 0f;
            pushing = true;
            s.open = true;
            Go(s, Step.Climb);
        }

        void LetGo()
        {
            attacked.shape.released = 0f;
            if (attacked.step != Step.Gone) attacked.step = Step.Whole;
            attacked = null;
            hold = 0f;
        }

        static void Go(Site s, Step step)
        {
            s.step = step;
            s.time = 0f;
        }

        /// <summary>0..1 of the height: how far a horde that is too small gets.</summary>
        float Reach(int needed)
        {
            return Mathf.Clamp(Mathf.Pow(horde / (float)Mathf.Max(needed, 1), 0.8f) * 0.92f, 0.12f, 0.9f);
        }

        void StepAttack(Site s, float dt)
        {
            float wall = s.b.size.y;
            bool enough = horde >= s.b.zombiesNeeded || s.step >= Step.Crush;
            float mass = Mathf.Clamp01((horde - 60f) / 260f);
            // nobody is up there before the first ones have reached the wall
            float ready = Mathf.Clamp01(s.on / (2f + 0.12f * horde));
            float speed = Mathf.Max(3.4f, wall / (enough ? 2.1f : 2.7f));
            float tall = Mathf.Clamp01((wall - 4f) / 8f);
            float slip = 0f, wantPile = enough ? 0.55f + 0.45f * mass : 0.4f + 0.4f * tall;
            s.time += dt;

            switch (s.step)
            {
                case Step.Climb:
                    s.limit = enough ? 1f : Reach(s.b.zombiesNeeded);
                    s.climb = Mathf.MoveTowards(s.climb, s.limit, speed / wall * ready * dt);
                    s.best = Mathf.Max(s.best, s.peak);
                    s.heat = Mathf.MoveTowards(s.heat, 0.25f, dt);
                    if (s.climb < s.limit - 0.0001f || (s.peak < s.limit * 0.93f && s.time < 5f)) break; // the first ones have to be up there
                    if (enough) Overrun(s);
                    else Go(s, Step.Strain);
                    break;

                case Step.Strain:
                    // as far as they get. They hang on, it trembles, nothing gives
                    s.heat = Mathf.MoveTowards(s.heat, 0.45f, dt * 2f);
                    s.best = Mathf.Max(s.best, s.peak);
                    if (enough) Go(s, Step.Climb);
                    else if (s.time > 0.75f)
                    {
                        Go(s, Step.Slip);
                        HordeSound.Play(SfxId.StepDown, s.middle, 0.7f);
                    }
                    break;

                case Step.Slip:
                    slip = Mathf.Clamp01(s.time / 0.3f);
                    s.climb = Mathf.MoveTowards(s.climb, 0f, dt * 2.4f);
                    s.heat = Mathf.MoveTowards(s.heat, 0f, dt * 3f);
                    wantPile = 0f;
                    if (m.effects != null && random.NextDouble() < dt * 22f) m.effects.AddPuff(HordePuff.Dust, OnEdge(s, 1.2f, 0.4f), Vector3.up, Range(0.8f, 1.4f), Range(0.4f, 0.7f));
                    if (s.time > 0.7f) Go(s, Step.Regroup);
                    break;

                case Step.Regroup:
                    s.climb = 0f;
                    wantPile = 0f;
                    if (enough || (s.time > 0.8f && pushing)) Go(s, Step.Climb);
                    else if (s.time > 1.2f) LetGo();
                    break;
            }

            s.pile = Mathf.MoveTowards(s.pile, wantPile, dt * (wantPile > s.pile ? 0.9f : 2.5f));
            s.shape.full = (byte)(enough ? 1 : 0);
            s.shape.slip = slip;
            s.shape.climbers = enough ? roofShare : 0.8f;
            s.shape.rush = enough ? 1.25f + 0.25f * mass : 1.05f;
            s.shape.climbRate = Mathf.Clamp(speed / 3.4f, 1f, 3f) * 1.4f;
        }

        void Overrun(Site s)
        {
            s.climb = 1f;
            Go(s, Step.Crush);
            if (m.effects != null) for (int i = 0; i < 10; i++) m.effects.AddPuff(HordePuff.Dust, OnEdge(s, 0.6f, s.b.size.y), Vector3.up * 1.5f, Range(0.8f, 1.6f), Range(0.4f, 0.8f));
            if (m.signs != null && s.b.zombiesNeeded >= 60) m.signs.Shout("OVERRUN!", HordeSigns.Green, 0.9f);
        }

        /// <summary>After the horde has moved.</summary>
        public void After(float dt)
        {
            if (m == null) return;
            foreach (Site s in sites)
            {
                s.on = s.Standing ? m.OnHouse(s.index) : 0;
                float top = s.on > 0 ? Mathf.Clamp01(m.PeakOn(s.index) / s.b.size.y) : 0f;
                s.peak = Mathf.MoveTowards(s.peak, top, dt * (top > s.peak ? 2.5f : 1.4f));
            }

            Site a = attacked;
            if (a != null && a.step == Step.Crush) Crush(a, dt);
            if (a != null && a.step == Step.Fall) StepFall(a, dt);

            float3 eye = cam != null ? (float3)cam.transform.position : new float3(0f, 100f, -50f);
            foreach (Site s in sites)
            {
                if (s.open) StepPieces(s, dt);
                if (s.Standing)
                {
                    if (s.open && s.step != Step.Fall)
                    {
                        if (s.whole) Sway(s, dt);
                        else Tremble(s);
                    }
                    bool busy = s.step == Step.Crush || s.step == Step.Fall;
                    s.fade = Mathf.MoveTowards(s.fade, busy ? 0f : (Hides(s, eye) ? (s == attacked ? 0.4f : 0.62f) : 0f), dt * 3f);
                    if (s != attacked && s.open && s.loosened + s.jolts == 0 && s.heat < 0.01f) s.open = false; // nothing happened to it
                    continue;
                }
                s.gone += dt;
                if (s.whole) s.heap = Mathf.MoveTowards(s.heap, 1f, dt * 3f);
                if (rebuildAfter <= 0f || s.gone < rebuildAfter) continue;
                if (m.AnyZombieNear(s.shape.centre, math.cmax(s.shape.half) + 4f)) s.gone = rebuildAfter - 1f;
                else
                {
                    Restore(s);
                    m.RebuildMap();
                }
            }
            Frame();
        }

        /// <summary>What the camera should do about it: show the whole building, and move in a little while it breaks.</summary>
        void Frame()
        {
            if (cam == null) return;
            Site show = attacked;
            float near = show != null ? 1f : 0f;
            for (int i = 0; show == null && i < sites.Count; i++)
            {
                // on the way to a tall one the top should come into the picture
                Site s = sites[i];
                if (!s.Standing || s.b.size.y < 6f) continue;
                float k = 0.7f * (1f - Mathf.Clamp01((s.shape.Outside(new float2(m.LeaderPosition.x, m.LeaderPosition.z)) - 3f) / 9f));
                if (k <= near) continue;
                near = k;
                show = s;
            }
            if (show != null) cam.Show(show.middle, show.b.Top);
            cam.wantNear = near;
            cam.wantDrama = attacked != null && (attacked.step == Step.Crush || attacked.step == Step.Fall) ? 0.5f + 0.5f * (1f - attacked.left) : 0f;
        }

        /// <summary>Does it stand between the camera and the horde?</summary>
        bool Hides(Site s, float3 eye)
        {
            Vector3 middle = m.Centroid, side = Vector3.right * (m.Extent * 0.6f);
            return Between(s, middle, eye) || Between(s, m.LeaderPosition, eye) || Between(s, middle + side, eye) || Between(s, middle - side, eye);
        }

        static bool Between(Site s, Vector3 p, float3 eye)
        {
            p.y = 0.6f;
            float far;
            return s.bounds.IntersectRay(new Ray(p, (Vector3)eye - p), out far) && far > 0f;
        }

        /// <summary>They tear it apart. More zombies are faster, but not in proportion, and it takes a moment to get going.</summary>
        void Crush(Site s, float dt)
        {
            float power = Mathf.Clamp(Mathf.Sqrt(s.on / (float)Mathf.Max(s.b.zombiesNeeded, 1)), 0.45f, 1.7f);
            float start = Mathf.Clamp01(s.time / 0.7f);
            s.left -= dt / Mathf.Max(s.b.secondsToFall, 0.1f) * demolitionSpeed * power * start;
            s.heat = Mathf.MoveTowards(s.heat, start * (0.5f + 0.5f * (1f - s.left)), dt * 2f);

            if (s.whole) Batter(s, dt);
            int due = s.whole ? 0 : Mathf.Min((int)((1f - s.left) * 0.42f * s.order.Length), s.order.Length);
            while (s.loosened < due) Loosen(s, s.order[s.loosened++], 1f);

            float bigness = Mathf.Sqrt(s.b.size.x * s.b.size.z) / 9f;
            dustDebt += dt * (5f + 11f * s.heat) * bigness;
            while (dustDebt > 1f && m.effects != null)
            {
                dustDebt -= 1f;
                Vector3 at = OnEdge(s, 0.7f, Range(0.2f, s.b.size.y));
                m.effects.AddPuff(HordePuff.Dust, at, (at - s.middle).normalized * 1.5f + Vector3.up, Range(0.6f, 1.3f), Range(0.35f, 0.8f));
            }
            crumble -= dt;
            if (crumble <= 0f)
            {
                crumble = Range(0.16f, 0.3f);
                HordeSound.Play(SfxId.BrickBreak, s.middle, 0.35f + 0.3f * s.heat, Range(0.7f, 1f));
            }
            if (s.left > 0f) return;

            s.left = 0f;
            s.drop = s.whole ? s.sunk : Sunk; // it goes on from where it is
            s.dropSpeed = 0f;
            s.leanBefore = s.lean;
            Go(s, Step.Fall);
            m.PrepareMap(s);
            HordeSound.Play(SfxId.TreeFall, s.middle, 0.9f, 0.8f);
            if (slowDown) m.Slow(0.4f, 0.2f + 0.012f * s.b.size.y);
        }

        /// <summary>It sways a little as they work on it, and sinks and leans as it gives way.</summary>
        void Tremble(Site s)
        {
            float t = Time.time, worn = 1f - s.left;
            Vector3 shiver = new Vector3(Mathf.Sin(t * 27f), 0f, Mathf.Cos(t * 23f)) * (0.045f * s.heat);
            float small = 9f / Mathf.Max(9f, s.b.size.y); // the same angle moves the top of a tower much further
            s.lean = Quaternion.Euler(Mathf.Sin(t * 4.7f) * 1.1f * s.heat * small, 0f, (Mathf.Sin(t * 3.6f) * 1.5f * s.heat + worn * 1.8f) * small);
            s.place = Matrix4x4.TRS(s.middle + shiver + Vector3.down * (worn * worn * Sunk), s.lean, Vector3.one);
            s.shape.wall = s.b.size.y - worn * worn * Sunk;
            s.stale = true;
        }

        /// <summary>The walls give way at the bottom and it goes straight down, roof last, with everybody on it.</summary>
        void StepFall(Site s, float dt)
        {
            float high = s.b.size.y;
            s.time += dt;
            s.dropSpeed += Gravity * dt;
            s.drop += s.dropSpeed * dt;
            float part = Mathf.Clamp01(s.drop / high);
            // from the way it leans right now into the fall, without a jump
            Quaternion lean = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(2.5f * part, 0f, 2f + 3f * part), 9f / Mathf.Max(9f, high));
            if (s.whole) lean = Quaternion.Euler(s.tiltTo * (1f + 1.7f * part)); // over to the side of the last jolt
            s.lean = Quaternion.Slerp(s.leanBefore, lean, Mathf.SmoothStep(0f, 1f, s.time / 0.35f));
            s.at = s.middle + Vector3.down * s.drop;
            if (s.whole) s.at += new Vector3(Mathf.Sin(Time.time * 53f), 0f, Mathf.Cos(Time.time * 47f)) * (0.1f * wholeShake);
            s.scale = Vector3.one;
            s.place = Matrix4x4.TRS(s.at, s.lean, s.scale);
            s.shape.wall = Mathf.Max(0.2f, high - s.drop);
            s.shape.rise = s.b.roofRise * (1f - 0.8f * part);
            s.shape.sink = s.dropSpeed;
            s.stale = true;

            if (s.whole) Grind(s, dt);
            for (int i = 0; !s.whole && i < s.pieces.Length; i++)
            {
                if (s.pieces[i].state != InPlace || s.pieces[i].at.y - s.drop > 0.2f) continue;
                if (s.flying < MostFlying && random.NextDouble() < 0.5) Loosen(s, i, 1.2f);
                else s.pieces[i].state = Away;
            }
            if (m.effects != null)
            {
                dustDebt += dt * (s.b.size.x + s.b.size.z) * 2.2f / Cloud(s);
                while (dustDebt > 1f)
                {
                    dustDebt -= 1f;
                    Vector3 at = OnEdge(s, 0.4f, Range(0.2f, 0.8f));
                    Vector3 away = at - s.middle;
                    away.y = 0f;
                    m.effects.AddPuff(HordePuff.Dust, at, away.normalized * Range(4f, 9f) + Vector3.up * Range(0.5f, 2f), Range(1.4f, 2.6f) * Cloud(s), Range(0.6f, 1.1f));
                }
            }
            if (s.drop >= high - 0.25f) Down(s);
        }

        void Down(Site s)
        {
            Go(s, Step.Gone);
            s.shape.standing = 0;
            s.shape.attack = 0;
            s.gone = 0f;
            s.climb = s.pile = s.heat = 0f;
            attacked = null;
            if (s.whole) Burst(s);
            for (int i = 0; !s.whole && i < s.pieces.Length; i++) if (s.pieces[i].state == InPlace) Loosen(s, i, 1f);

            float high = s.b.size.y;
            float2 centre = s.shape.centre, half = s.shape.half;
            HordeSound.Play(SfxId.ExplosionHuge, s.middle, Mathf.Lerp(0.5f, 1f, high / 14f), Mathf.Lerp(1.15f, 0.85f, high / 16f));
            if (cam != null) cam.Kick(Vector3.down, Mathf.Clamp(0.35f + high * 0.05f, 0.4f, 1.2f));
            if (m.effects != null)
            {
                float big = math.cmax(half);
                m.effects.AddShock(centre, big, big * 2.1f + 2f, 0.4f);
                m.effects.AddStain(centre, half + 0.5f, false, rebuildAfter > 0f ? rebuildAfter : 100000f);
                int n = Mathf.RoundToInt((10f + big * 2f) / Cloud(s));
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.PI * 2f * i / n;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    m.effects.AddPuff(HordePuff.Dust, s.middle + new Vector3(d.x * half.x, 0.6f, d.z * half.y), d * Range(7f, 12f) * Cloud(s) + Vector3.up, Range(1.8f, 3f) * Cloud(s), Range(0.7f, 1.2f));
                }
            }
            m.CommitMap();
            if (s.b.people > 0) m.Rise(centre, half, s.b.people, (byte)s.b.peopleKind);
            m.Cheer(1.4f);
            if (m.signs != null && s.b.people > 0) m.signs.Pop(s.middle + Vector3.up * 3f, "+" + s.b.people, HordeSigns.Green, 1.5f);
            if (m.stage != null) m.stage.OnFallen(s.b);
            else if (m.signs != null) m.signs.Shout("DEMOLISHED!", HordeSigns.Orange, 1f);
        }

        // ------------------------------------------------------------------ pieces

        void Loosen(Site s, int i, float force)
        {
            if (s.pieces[i].state != InPlace) return;
            Vector3 at = s.place.MultiplyPoint3x4(s.pieces[i].at);
            Vector3 away = at - s.middle;
            away.y = 0f;
            away = away.normalized + new Vector3(Range(-0.5f, 0.5f), 0f, Range(-0.5f, 0.5f));
            s.pieces[i].state = Flying;
            s.pieces[i].pos = at;
            s.pieces[i].turn = s.lean * s.pieces[i].home.rotation;
            s.pieces[i].vel = away * Range(2f, 5.5f) * force + Vector3.up * Range(2.5f, 7f) * force;
            s.pieces[i].axis = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)).normalized;
            s.pieces[i].spin = Range(200f, 600f);
            s.pieces[i].life = Range(0.7f, 1.3f) * piecesStay + Vanish;
            // where its middle is once it lies flat. Each a little higher or lower, or they would flicker where they overlap
            s.pieces[i].rest = Mathf.Min(s.pieces[i].size.x, s.pieces[i].size.y, s.pieces[i].size.z) * 0.5f + 0.012f * (i % 9);
            s.flying++;
            s.loose++;
            s.stale = true;
        }

        /// <summary>They fly, bounce once, settle flat on the ground, lie there for a moment, and sink away.</summary>
        void StepPieces(Site s, float dt)
        {
            if (s.loose <= 0) return;
            s.stale = true;
            Piece[] all = s.whole ? s.rubble : s.pieces;
            for (int i = 0; i < all.Length; i++)
            {
                Piece p = all[i];
                if (p.state == Flying)
                {
                    p.vel.y -= Gravity * dt;
                    p.pos += p.vel * dt;
                    p.turn = Quaternion.AngleAxis(p.spin * dt, p.axis) * p.turn;
                    if (p.pos.y <= p.rest && p.vel.y < 0f)
                    {
                        p.pos.y = p.rest;
                        if (p.vel.y < -5f)
                        {
                            p.vel = new Vector3(p.vel.x * 0.45f, p.vel.y * -0.22f, p.vel.z * 0.45f);
                            p.spin *= 0.35f;
                        }
                        else
                        {
                            // from here on it never moves by itself again: it only turns flat and waits
                            p.state = Lying;
                            p.flat = Flat(p);
                            s.flying--;
                        }
                    }
                }
                else if (p.state == Lying)
                {
                    float k = 1f - Mathf.Exp(-16f * dt);
                    p.turn = Quaternion.Slerp(p.turn, p.flat, k);
                    p.life -= dt;
                    if (p.life <= 0f)
                    {
                        p.state = Away;
                        s.loose--;
                    }
                }
                else continue;
                all[i] = p;
            }
        }

        /// <summary>The shortest turn that puts its broad side on the ground.</summary>
        static Quaternion Flat(Piece p)
        {
            Vector3 thin = p.size.x <= p.size.y && p.size.x <= p.size.z ? Vector3.right : (p.size.y <= p.size.z ? Vector3.up : Vector3.forward);
            Vector3 way = p.turn * thin;
            return Quaternion.FromToRotation(way, way.y < 0f ? Vector3.down : Vector3.up) * p.turn;
        }

        public void Render()
        {
            if (m == null) return;
            foreach (Site s in sites)
            {
                if (s.whole != whole && s.Standing && !s.open) SetWhole(s, whole);
                if (!Mathf.Approximately(s.fade, s.shownFade))
                {
                    s.shownFade = s.fade;
                    SeeThrough(s.material, s.fade);
                    if (s.houseLook != null) SeeThrough(s.houseLook, s.fade);
                }
                if (s.whole)
                {
                    RenderWhole(s);
                    continue;
                }
                if (!s.open)
                {
                    RenderParams look = m.Params(s.material, ShadowCastingMode.On);
                    look.worldBounds = s.bounds;
                    Graphics.RenderMesh(look, s.mesh, 0, Matrix4x4.Translate(s.middle));
                    continue;
                }
                if (s.stale) Collect(s);
                for (int p = 0; p < 3; p++) s.batch[p].Draw(m);
            }
        }

        static void SeeThrough(Material material, float fade)
        {
            material.SetFloat("_Fade", fade);
            if (fade > 0.01f) material.EnableKeyword("_FADE_ON");
            else material.DisableKeyword("_FADE_ON");
        }

        /// <summary>Where a loose piece is. At its end it shrinks and sinks away.</summary>
        static Matrix4x4 Place(Piece p)
        {
            float left = Mathf.Clamp01(p.life / Vanish);
            left = left * left * (3f - 2f * left);
            return Matrix4x4.TRS(p.pos + Vector3.down * ((1f - left) * 0.2f), p.turn, p.size * left);
        }

        /// <summary>Every box where it is right now.</summary>
        void Collect(Site s)
        {
            s.stale = false;
            for (int p = 0; p < 3; p++)
            {
                if (s.batch[p] == null) s.batch[p] = new HordeBatch(cubes[p], s.material, s.pieces.Length + 1, ShadowCastingMode.On);
                s.batch[p].count = 0;
            }
            if (s.Standing)
            {
                // the dark inside behind the holes; it shrinks as the walls go down
                Vector3 size = s.b.size;
                float high = Mathf.Max(0.05f, size.y - s.drop - 0.25f);
                Matrix4x4 at = s.step == Step.Fall ? Matrix4x4.Translate(s.middle) : s.place;
                s.batch[2].Add(at * Matrix4x4.TRS(Vector3.up * high * 0.5f, Quaternion.identity, new Vector3(size.x - 0.6f, high, size.z - 0.6f)));
            }
            for (int i = 0; i < s.pieces.Length; i++)
            {
                byte state = s.pieces[i].state;
                if (state == Away) continue;
                HordeBatch b = s.batch[s.pieces[i].paint];
                if (state == InPlace)
                {
                    b.Add(s.place * s.pieces[i].home);
                    continue;
                }
                b.Add(Place(s.pieces[i]));
            }
        }

        float Range(float a, float b)
        {
            return a + (b - a) * (float)random.NextDouble();
        }

        /// <summary>Size of its dust, 1 = a tall building. A small house is seen from much closer and makes more, smaller clouds.</summary>
        static float Cloud(Site s)
        {
            return Mathf.Clamp(s.b.size.y / 9f, 0.5f, 1f);
        }

        /// <summary>Some place just outside its walls.</summary>
        Vector3 OnEdge(Site s, float out_, float y)
        {
            float x = Range(-1f, 1f), z = Range(-1f, 1f);
            if (random.NextDouble() < 0.5) x = x < 0f ? -1f : 1f;
            else z = z < 0f ? -1f : 1f;
            return s.middle + new Vector3(x * (s.shape.half.x + out_), y, z * (s.shape.half.y + out_));
        }
    }
}
