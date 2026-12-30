using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Plays a stage by itself, for watching and for testing the balance. It goes for whatever gives the most people for the
    /// way: crowds, soldiers, buildings it is big enough for, and the goal as soon as it can. It steps out of the lane of a
    /// charging car when it is quick enough. Not clever, about as good as somebody who plays it for the first time.
    /// </summary>
    public class HordeBot : MonoBehaviour
    {
        public HordeManager horde;
        [Tooltip("It goes for the goal once the horde is this many times as big as needed.")]
        public float margin = 1f;
        [Tooltip("Seconds it needs to react to a charging car.")]
        public float reaction = 0.35f;

        const float Cell = 2f;

        int width, height, version = -1;
        float2 origin;
        bool[] free;
        int[] steps, from;
        readonly Queue<int> open = new Queue<int>();
        readonly List<float2> way = new List<float2>();
        HordeBuildings.Site site;
        float think, danger;

        /// <summary>Which way to go, in the world.</summary>
        public float2 Steer(float dt)
        {
            if (horde == null || horde.Count <= 0) return float2.zero;
            float2 me = new float2(horde.LeaderPosition.x, horde.LeaderPosition.z);

            float2 dodge;
            if (Dodge(me, dt, out dodge)) return dodge;

            HordeBuildings.Site on = horde.buildings != null ? horde.buildings.Attacked : null;
            if (on != null && (horde.Count >= on.b.zombiesNeeded || on.step >= HordeBuildings.Step.Crush)) return math.normalizesafe(new float2(on.middle.x, on.middle.z) - me);

            think -= dt;
            if (think <= 0f)
            {
                think = 0.35f;
                Decide(me);
            }
            if (site != null && site.Standing && site.Outside(me) < 6f)
            {
                float2 l = math.clamp(me, site.shape.centre - site.shape.half, site.shape.centre + site.shape.half) - me;
                return math.normalizesafe(math.lengthsq(l) > 0.01f ? l : site.shape.centre - me);
            }
            if (way.Count == 0 || math.distance(way[0], me) < 1.5f)
            {
                way.Clear(); // it is there
                think = 0f;
                return float2.zero;
            }
            // the furthest point of the way it can see, or the next one when it stands so close to a wall that it sees none
            for (int i = 0; i < way.Count; i++)
            {
                if (i >= way.Count - 2 || horde.Sees(me, way[i], 0.7f)) return math.normalizesafe(way[i] - me);
            }
            return float2.zero;
        }

        /// <summary>A car is about to charge: out of its lane, to the nearer side.</summary>
        bool Dodge(float2 me, float dt, out float2 way_)
        {
            way_ = float2.zero;
            if (horde.vehicles == null) return false;
            foreach (HordeVehicles.Vehicle v in horde.vehicles.All)
            {
                if (v.state != HordeVehicles.State.Rev && v.state != HordeVehicles.State.Charge) continue;
                float2 fwd = new float2(math.sin(v.heading), math.cos(v.heading)), side = new float2(fwd.y, -fwd.x);
                float2 d = me - v.pos;
                float along = math.dot(d, fwd), across = math.dot(d, side);
                if (along < 0f || math.abs(across) > horde.PackRadius(horde.Count) + 2.5f) continue;
                danger += dt;
                if (danger < reaction) return false;
                way_ = side * (across < 0f ? -1f : 1f);
                if (horde.DistanceAt(me + way_ * 3f) < 0.8f) way_ = -way_;
                return true;
            }
            danger = 0f;
            return false;
        }

        void Look()
        {
            if (version == horde.MapVersion) return;
            version = horde.MapVersion;
            width = Mathf.CeilToInt(horde.worldSize.x / Cell);
            height = Mathf.CeilToInt(horde.worldSize.y / Cell);
            origin = new float2(horde.worldCenter.x - horde.worldSize.x * 0.5f, horde.worldCenter.y - horde.worldSize.y * 0.5f);
            free = new bool[width * height];
            steps = new int[free.Length];
            from = new int[free.Length];
            for (int i = 0; i < free.Length; i++) free[i] = horde.DistanceAt(Place(i)) > 0.62f; // the gates are narrow
        }

        float2 Place(int cell)
        {
            return origin + new float2(cell % width + 0.5f, cell / width + 0.5f) * Cell;
        }

        int CellOf(float2 p)
        {
            int2 c = math.clamp((int2)math.floor((p - origin) / Cell), new int2(0, 0), new int2(width - 1, height - 1));
            return c.y * width + c.x;
        }

        /// <summary>The nearest cell to walk from; in a corner of the map the one it stands in counts as blocked.</summary>
        int FreeCell(float2 p)
        {
            int own = CellOf(p), best = own;
            if (free[own]) return own;
            float nearest = float.MaxValue;
            for (int y = math.max(own / width - 3, 0); y <= math.min(own / width + 3, height - 1); y++)
            {
                for (int x = math.max(own % width - 3, 0); x <= math.min(own % width + 3, width - 1); x++)
                {
                    int c = y * width + x;
                    float d = math.distancesq(Place(c), p);
                    if (!free[c] || d >= nearest) continue;
                    nearest = d;
                    best = c;
                }
            }
            return best;
        }

        void Decide(float2 me)
        {
            Look();
            // how far is everything from here, on foot
            for (int i = 0; i < steps.Length; i++) steps[i] = -1;
            open.Clear();
            int start = FreeCell(me);
            steps[start] = 0;
            from[start] = -1;
            open.Enqueue(start);
            while (open.Count > 0)
            {
                int c = open.Dequeue();
                int x = c % width, y = c / width;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : (k == 1 ? -1 : 0)), ny = y + (k == 2 ? 1 : (k == 3 ? -1 : 0));
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int n = ny * width + nx;
                    if (!free[n] || steps[n] >= 0) continue;
                    steps[n] = steps[c] + 1;
                    from[n] = c;
                    open.Enqueue(n);
                }
            }

            int count = horde.Count;
            float best = 0f;
            int goal = -1;
            site = null;

            // crowds: everybody counts for the people around him too
            int across = (width + 2) / 3;
            float[] crowd = new float[across * ((height + 2) / 3)];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < horde.HumanSlots; i++)
                {
                    byte kind = horde.HumanKind(i);
                    if (kind == HordeManager.Nobody) continue;
                    int cell = CellOf(horde.HumanPosition(i));
                    int block = cell / width / 3 * across + cell % width / 3;
                    if (pass == 0)
                    {
                        // soldiers are worth it only for a horde that can take a few losses
                        crowd[block] += kind == 0 ? 1f : (count > 25 ? 2f : -2f);
                        continue;
                    }
                    if (steps[cell] < 0) continue;
                    float score = (crowd[block] + 0.5f) / (steps[cell] * Cell / horde.settings.leaderSpeed + 1.5f);
                    if (score <= best) continue;
                    best = score;
                    goal = cell;
                }
            }

            for (int i = 0; horde.buildings != null && i < horde.buildings.Sites.Count; i++)
            {
                HordeBuildings.Site s = horde.buildings.Sites[i];
                if (!s.Standing || count < s.b.zombiesNeeded * (s.b.goal ? margin : 1f)) continue;
                int near = Nearest(s);
                if (near < 0) continue;
                float score = (s.b.goal ? 1000f : s.b.people) / (steps[near] * Cell / horde.settings.leaderSpeed + s.b.secondsToFall + 3f);
                if (score <= best) continue;
                best = score;
                goal = near;
                site = s;
            }

            way.Clear();
            for (int c = goal; c >= 0; c = from[c]) way.Add(Place(c));
        }

        /// <summary>The place next to its walls that is quickest to reach.</summary>
        int Nearest(HordeBuildings.Site s)
        {
            int best = -1;
            int2 a = (int2)math.floor((s.shape.centre - s.shape.half - 3f - origin) / Cell), b = (int2)math.floor((s.shape.centre + s.shape.half + 3f - origin) / Cell);
            for (int y = math.max(a.y, 0); y <= math.min(b.y, height - 1); y++)
            {
                for (int x = math.max(a.x, 0); x <= math.min(b.x, width - 1); x++)
                {
                    int c = y * width + x;
                    if (steps[c] < 0 || s.Outside(Place(c)) > 3f) continue;
                    if (best < 0 || steps[c] < steps[best]) best = c;
                }
            }
            return best;
        }
    }
}
