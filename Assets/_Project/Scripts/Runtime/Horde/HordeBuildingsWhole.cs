using UnityEngine;
using UnityEngine.Rendering;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// The other way to take a building down (HOUSES button). The house stays in one piece: while they tear at it, it shakes,
    /// cracks and drops in jolts, with each of them a little deeper and leaning over more, and rubble, glass and dust burst out
    /// of its walls. In the end it goes down into its own cloud and a heap of rubble is left. This works with any house model,
    /// nothing has to be cut into pieces.
    /// </summary>
    public partial class HordeBuildings
    {
        [Header("Whole houses instead of pieces (HOUSES button)")]
        public bool whole;
        [Tooltip("Material with the LittleSoilders/HordeHouse shader. Every house gets a copy of it.")]
        public Material houseMaterial;
        [Tooltip("How far down it is when it gives way, as a share of its height. It gets there in jolts.")]
        [Range(0f, 0.4f)] public float wholeSinks = 0.2f;
        [Tooltip("How hard it shakes and leans. 1 = as made.")]
        [Range(0f, 2f)] public float wholeShake = 1f;
        [Tooltip("How much rubble flies out of it. 1 = as made.")]
        [Range(0f, 2f)] public float wholeRubble = 1f;

        const int MostRubble = 150;

        public partial class Site
        {
            /// <summary>One solid house instead of pieces.</summary>
            public bool whole;

            internal Mesh house, ruins;
            internal Material houseLook, rubbleLook;
            /// <summary>A model from somewhere else, and the same one badly damaged.</summary>
            internal Transform model, broken;
            internal Piece[] rubble;
            internal HordeBatch[] rubbleBatch;
            internal int nextRubble, jolts;
            internal float squash, squashSpeed, sunk, sinkTo, heap, trickle, smoke, shownDamage = -1f;
            internal Vector3 tilt, tiltTo, at, scale = Vector3.one;
        }

        /// <summary>Pieces or whole houses. One they are at right now stays as it is until they let go of it.</summary>
        public void ToggleHouses()
        {
            whole = !whole;
        }

        void SetWhole(Site s, bool on)
        {
            if (on && s.rubble == null && houseMaterial != null) MakeWhole(s);
            s.whole = on && s.rubble != null;
            ShowModel(s);
        }

        void MakeWhole(Site s)
        {
            HordeHouseMesh made = HordeHouseMesh.Build(s.b);
            s.house = made.mesh;
            s.houseLook = new Material(houseMaterial) { name = s.b.title + " Whole" };
            s.shownFade = -1f;
            bool own = s.b.model == null;
            s.rubbleLook = m.Tint(s.b.title + " Rubble", own ? made.wall : s.b.wall, new Color(0.45f, 0.62f, 0.72f), own ? made.roof : s.b.roof, 0f);
            s.ruins = HordeHouseMesh.Ruins(s.b.size, random);
            s.rubble = new Piece[MostRubble];
            for (int i = 0; i < s.rubble.Length; i++) s.rubble[i].state = Away;
            s.rubbleBatch = new HordeBatch[3];
            for (int p = 0; p < 3; p++) s.rubbleBatch[p] = new HordeBatch(cubes[p], s.rubbleLook, MostRubble, ShadowCastingMode.On);
            if (own) return;
            s.model = Put(s, s.b.model);
            if (s.b.broken != null) s.broken = Put(s, s.b.broken);
        }

        /// <summary>A copy of this model that is exactly as big as the building, with its foot in the middle of the ground.</summary>
        Transform Put(Site s, GameObject prefab)
        {
            GameObject pivot = new GameObject(s.b.title + " " + prefab.name);
            GameObject copy = Instantiate(prefab);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>()) c.enabled = false;
            copy.transform.position = Vector3.zero;
            Bounds box = new Bounds();
            bool any = false;
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>())
            {
                if (any) box.Encapsulate(r.bounds);
                else box = r.bounds;
                any = true;
            }
            Vector3 fit = any ? new Vector3(s.b.size.x / Mathf.Max(box.size.x, 0.01f), s.b.Top / Mathf.Max(box.size.y, 0.01f), s.b.size.z / Mathf.Max(box.size.z, 0.01f)) : Vector3.one;
            Transform between = new GameObject("Size").transform;
            between.SetParent(pivot.transform, false);
            copy.transform.SetParent(between, true);
            between.localScale = fit;
            between.localPosition = -Vector3.Scale(new Vector3(box.center.x, box.min.y, box.center.z), fit);
            pivot.transform.SetParent(transform, false);
            pivot.SetActive(false);
            return pivot.transform;
        }

        void FreeWhole(Site s)
        {
            if (s.house != null) Destroy(s.house);
            if (s.ruins != null) Destroy(s.ruins);
            if (s.houseLook != null) Destroy(s.houseLook);
            if (s.rubbleLook != null) Destroy(s.rubbleLook);
        }

        /// <summary>Part of <see cref="Restore"/>.</summary>
        void RestoreWhole(Site s)
        {
            s.squash = s.squashSpeed = s.sunk = s.sinkTo = s.heap = s.trickle = s.smoke = 0f;
            s.jolts = 0;
            s.tilt = s.tiltTo = Vector3.zero;
            s.at = s.middle;
            s.scale = Vector3.one;
            for (int i = 0; s.rubble != null && i < s.rubble.Length; i++) s.rubble[i].state = Away;
            ShowModel(s);
        }

        void ShowModel(Site s)
        {
            if (s.model == null) return;
            bool hurt = s.broken != null && s.left < 0.55f, there = s.whole && s.Standing;
            Transform now = hurt ? s.broken : s.model;
            if (s.model.gameObject.activeSelf != (there && !hurt)) s.model.gameObject.SetActive(there && !hurt);
            if (s.broken != null && s.broken.gameObject.activeSelf != (there && hurt)) s.broken.gameObject.SetActive(there && hurt);
            if (!there) return;
            now.localScale = s.scale;
            now.SetPositionAndRotation(s.at, s.lean);
        }

        // ------------------------------------------------------------------ how it goes down

        /// <summary>Part of <see cref="Crush"/>: the jolts, and what crumbles between them.</summary>
        void Batter(Site s, float dt)
        {
            int all = Mathf.Clamp(Mathf.RoundToInt(s.b.secondsToFall * 1.3f), 3, 7), due = Mathf.Min((int)((1f - s.left) * (all + 1)), all);
            while (s.jolts < due)
            {
                s.jolts++;
                Jolt(s, s.jolts / (float)all);
            }
            float worn = 1f - s.left;
            Vector3 way;
            s.trickle += dt * (5f + 16f * worn) * wholeRubble;
            while (s.trickle > 1f)
            {
                s.trickle -= 1f;
                Vector3 at = OnWall(s, Range(0.4f, 1f), out way);
                Throw(s, random.NextDouble() < 0.2 ? 1 : 0, at, way * Range(0.8f, 2.4f) + Vector3.up * Range(0f, 1.5f), Range(0.14f, 0.3f));
            }
            if (m.effects == null || worn < 0.3f) return;
            s.smoke += dt * 7f * worn;
            while (s.smoke > 1f)
            {
                s.smoke -= 1f;
                Vector3 at = s.place.MultiplyPoint3x4(new Vector3(Range(-0.4f, 0.4f) * s.b.size.x, s.b.size.y + s.b.roofRise * 0.5f, Range(-0.4f, 0.4f) * s.b.size.z));
                m.effects.AddPuff(HordePuff.Smoke, at, new Vector3(Range(-0.5f, 1f), Range(2f, 4f), Range(-0.4f, 0.4f)), Range(1f, 2.1f) * Cloud(s), Range(0.7f, 1.2f));
            }
        }

        /// <summary>Something inside gives way: it drops, tips over to another side, and the walls burst. part = 0..1, how far the whole thing is.</summary>
        void Jolt(Site s, float part)
        {
            float high = s.b.size.y, small = 9f / Mathf.Max(9f, high), big = Cloud(s), wide = Mathf.Sqrt(s.b.size.x * s.b.size.z) / 9f;
            float a = Range(0f, 6.283f);
            s.sinkTo = part * wholeSinks * high;
            s.squashSpeed += 1.25f * wholeShake;
            s.tiltTo = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ((1.4f + 2.6f * part) * small * wholeShake);
            if (cam != null) cam.Kick(new Vector3(Mathf.Sin(a), -1f, Mathf.Cos(a)).normalized, 0.12f + 0.2f * part);
            HordeSound.Play(SfxId.BrickBreak, s.middle, 1f, Range(0.5f, 0.7f));
            HordeSound.Play(SfxId.ImpactHard, s.middle, 0.35f, 0.5f);

            Vector3 way;
            for (int i = Mathf.RoundToInt((9f + 9f * part) * wide * wholeRubble); i > 0; i--)
            {
                Vector3 at = OnWall(s, Range(0.25f, 1f), out way);
                Throw(s, random.NextDouble() < 0.3 ? 1 : (random.NextDouble() < 0.2 ? 2 : 0), at, way * Range(3f, 8f) + Vector3.up * Range(1.5f, 6f), Range(0.22f, 0.62f));
            }
            if (m.effects == null) return;
            // dust shoots out of the walls, and runs along the ground all around
            for (int i = Mathf.RoundToInt(5f * wide); i > 0; i--)
            {
                Vector3 at = OnWall(s, Range(0.15f, 0.95f), out way);
                m.effects.AddPuff(HordePuff.Dust, at, way * Range(5f, 10f) + Vector3.up * Range(0f, 2f), Range(1.3f, 2.3f) * big, Range(0.5f, 0.9f));
            }
            for (int i = Mathf.RoundToInt(14f * wide); i > 0; i--)
            {
                Vector3 at = OnEdge(s, 0.3f, Range(0.2f, 0.7f)), away = at - s.middle;
                away.y = 0f;
                m.effects.AddPuff(HordePuff.Dust, at, away.normalized * Range(3f, 8f) + Vector3.up * Range(0.3f, 1.2f), Range(1.2f, 2.2f) * big, Range(0.5f, 0.9f));
            }
        }

        /// <summary>Instead of <see cref="Tremble"/>: where the house is right now while they are at it.</summary>
        void Sway(Site s, float dt)
        {
            float t = Time.time, worn = 1f - s.left, small = 9f / Mathf.Max(9f, s.b.size.y), high = s.b.size.y;
            s.squashSpeed += (-s.squash * 270f - s.squashSpeed * 15f) * dt;
            s.squash = Mathf.Clamp(s.squash + s.squashSpeed * dt, -0.08f, 0.12f);
            s.sunk = Mathf.MoveTowards(s.sunk, s.sinkTo, dt * Mathf.Max(2f, high * 0.8f));
            s.tilt = Vector3.Lerp(s.tilt, s.tiltTo, 1f - Mathf.Exp(-13f * dt));
            float hard = (s.heat * (0.045f + 0.075f * worn) + Mathf.Abs(s.squash) * 0.9f) * wholeShake;
            Vector3 shiver = new Vector3(Mathf.Sin(t * 47f) + Mathf.Sin(t * 31f), 0f, Mathf.Cos(t * 41f) + Mathf.Sin(t * 29f)) * (hard * 0.6f);
            s.lean = Quaternion.Euler(s.tilt.x + Mathf.Sin(t * 5.1f) * s.heat * small * wholeShake, 0f, s.tilt.z + Mathf.Sin(t * 3.9f) * 1.3f * s.heat * small * wholeShake);
            s.at = s.middle + shiver + Vector3.down * s.sunk;
            s.scale = new Vector3(1f + s.squash * 0.45f, 1f - s.squash, 1f + s.squash * 0.45f);
            s.place = Matrix4x4.TRS(s.at, s.lean, s.scale);
            s.shape.wall = Mathf.Max(0.2f, high * s.scale.y - s.sunk);
            s.stale = true;
        }

        /// <summary>Part of <see cref="StepFall"/>: the foot of the house is ground to dust as it goes down.</summary>
        void Grind(Site s, float dt)
        {
            float around = s.b.size.x + s.b.size.z, big = Cloud(s);
            Vector3 way;
            s.trickle += dt * around * 2.6f * wholeRubble;
            while (s.trickle > 1f)
            {
                s.trickle -= 1f;
                Vector3 at = OnEdge(s, 0.2f, 0.3f), away = at - s.middle;
                away.y = 0f;
                Throw(s, random.NextDouble() < 0.2 ? 2 : 0, at, away.normalized * Range(3f, 9f) + Vector3.up * Range(3f, 9f), Range(0.25f, 0.75f));
            }
            if (m.effects == null) return;
            s.smoke += dt * around * 6f / big;
            while (s.smoke > 1f)
            {
                s.smoke -= 1f;
                Vector3 at = OnEdge(s, Range(0f, 1f), Range(0.3f, 1.4f)), away = at - s.middle;
                away.y = 0f;
                m.effects.AddPuff(HordePuff.Dust, at, away.normalized * Range(1f, 6f) + Vector3.up * Range(1.5f, 7f), Range(1.9f, 3.5f) * big, Range(0.7f, 1.2f));
                if (random.NextDouble() > 0.15) continue;
                at = OnWall(s, Range(0.3f, 0.95f), out way);
                if (at.y > 0.5f) m.effects.AddPuff(HordePuff.Dust, at, way * Range(3f, 7f) + Vector3.up, Range(1.2f, 2.2f) * big, Range(0.5f, 0.9f));
            }
        }

        /// <summary>Part of <see cref="Down"/>: one last fountain of rubble.</summary>
        void Burst(Site s)
        {
            float wide = Mathf.Sqrt(s.b.size.x * s.b.size.z) / 9f;
            for (int i = Mathf.RoundToInt(34f * wide * wholeRubble); i > 0; i--)
            {
                Vector3 at = s.middle + new Vector3(Range(-0.5f, 0.5f) * s.b.size.x, 0.4f, Range(-0.5f, 0.5f) * s.b.size.z), away = at - s.middle;
                Throw(s, random.NextDouble() < 0.7 ? 0 : 2, at, away.normalized * Range(1f, 7f) + Vector3.up * Range(4f, 11f), Range(0.25f, 0.8f));
            }
            s.heap = 0.01f;
            ShowModel(s);
        }

        /// <summary>A place on its walls as they stand right now, this far up (0..1), and the way out of the wall there.</summary>
        Vector3 OnWall(Site s, float up, out Vector3 way)
        {
            float x = s.b.size.x * 0.5f, z = s.b.size.z * 0.5f, along = Range(-0.95f, 0.95f);
            // half of it on the front, that is the wall one sees
            double side = random.NextDouble();
            way = side < 0.5 ? Vector3.back : (side < 0.7 ? Vector3.left : (side < 0.9 ? Vector3.right : Vector3.forward));
            Vector3 l = way.x != 0f ? new Vector3(way.x * x, 0f, along * z) : new Vector3(along * x, 0f, way.z * z);
            l.y = up * s.b.size.y;
            way = s.lean * way;
            return s.place.MultiplyPoint3x4(l);
        }

        /// <summary>One more bit of rubble in the air. When there are too many the oldest one goes. paint: 0 = wall, 1 = glass, 2 = roof.</summary>
        void Throw(Site s, int paint, Vector3 at, Vector3 vel, float size)
        {
            if (at.y < 0f) return;
            int i = s.nextRubble;
            s.nextRubble = (i + 1) % s.rubble.Length;
            if (s.rubble[i].state == Flying) s.flying--;
            if (s.rubble[i].state == Flying || s.rubble[i].state == Lying) s.loose--;
            Vector3 box = paint == 1 ? new Vector3(size, size * 0.8f, 0.05f) : new Vector3(size * Range(0.8f, 1.5f), size * Range(0.45f, 0.85f), size * Range(0.6f, 1.1f));
            s.rubble[i] = new Piece
            {
                state = Flying, paint = paint, size = box, pos = at, vel = vel, turn = Quaternion.Euler(Range(0f, 360f), Range(0f, 360f), 0f),
                axis = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)).normalized, spin = Range(200f, 700f), life = Range(0.7f, 1.7f) * piecesStay + Vanish,
                rest = Mathf.Min(box.x, box.y, box.z) * 0.5f + 0.01f * (i % 9),
            };
            s.flying++;
            s.loose++;
            s.stale = true;
        }

        // ------------------------------------------------------------------ drawing

        void RenderWhole(Site s)
        {
            if (s.Standing)
            {
                if (s.model != null) ShowModel(s);
                else
                {
                    float damage = Mathf.Clamp01(1f - s.left);
                    if (!Mathf.Approximately(damage, s.shownDamage))
                    {
                        s.shownDamage = damage;
                        s.houseLook.SetFloat("_Damage", damage);
                        if (damage > 0.01f) s.houseLook.EnableKeyword("_DAMAGE_ON");
                        else s.houseLook.DisableKeyword("_DAMAGE_ON");
                    }
                    RenderParams look = m.Params(s.houseLook, ShadowCastingMode.On);
                    look.worldBounds = s.bounds;
                    Graphics.RenderMesh(look, s.house, 0, s.open ? s.place : Matrix4x4.Translate(s.middle));
                }
            }
            else if (s.heap > 0f)
            {
                // comes up under the dust, a little too far first
                float k = s.heap - 1f, up = 1f + 2.7f * k * k * k + 1.7f * k * k;
                RenderParams look = m.Params(s.rubbleLook, ShadowCastingMode.On);
                look.worldBounds = s.bounds;
                Graphics.RenderMesh(look, s.ruins, 0, Matrix4x4.TRS(s.middle, Quaternion.identity, new Vector3(1f, Mathf.Max(up, 0.01f), 1f)));
            }
            if (s.loose <= 0) return;
            if (s.stale)
            {
                s.stale = false;
                for (int p = 0; p < 3; p++) s.rubbleBatch[p].count = 0;
                for (int i = 0; i < s.rubble.Length; i++) if (s.rubble[i].state != Away) s.rubbleBatch[s.rubble[i].paint].Add(Place(s.rubble[i]));
            }
            for (int p = 0; p < 3; p++) s.rubbleBatch[p].Draw(m);
        }
    }
}
