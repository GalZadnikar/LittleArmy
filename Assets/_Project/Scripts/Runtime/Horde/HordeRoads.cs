using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// The streets cars drive on: points, and which of them are joined. <see cref="HordeVehicles"/> asks it for the way to a
    /// good place to stand. Gates are points where cars come in, best outside the picture.
    /// </summary>
    public class HordeRoads : MonoBehaviour
    {
        [Tooltip("Crossings, corners and gates.")]
        public Transform[] points = new Transform[0];
        [Tooltip("Pairs of points with a straight road between them.")]
        public Vector2Int[] links = new Vector2Int[0];
        [Tooltip("The points where cars come in.")]
        public int[] gates = new int[0];

        const float Step = 4f;

        readonly List<float2> at = new List<float2>();
        readonly List<List<int>> next = new List<List<int>>();
        float[] cost;
        int[] from;
        bool[] done;
        float2 low = float.MaxValue, high = float.MinValue;

        /// <summary>Distance as the camera sees it: the picture is wide and not very deep, so up and down count for more.</summary>
        public static float Far(float2 a, float2 b)
        {
            return math.length((a - b) * new float2(0.88f, 1.25f));
        }

        /// <summary>Cuts the roads into short pieces, so a car can stop anywhere on them.</summary>
        void Prepare()
        {
            if (cost != null) return;
            foreach (Transform p in points) Add(new float2(p.position.x, p.position.z));
            foreach (Vector2Int link in links)
            {
                float2 a = at[link.x], b = at[link.y];
                int pieces = Mathf.Max(1, Mathf.RoundToInt(math.distance(a, b) / Step));
                int last = link.x;
                for (int i = 1; i < pieces; i++)
                {
                    int n = Add(math.lerp(a, b, i / (float)pieces));
                    Join(last, n);
                    last = n;
                }
                Join(last, link.y);
            }
            cost = new float[at.Count];
            from = new int[at.Count];
            done = new bool[at.Count];
        }

        int Add(float2 p)
        {
            at.Add(p);
            next.Add(new List<int>());
            low = math.min(low, p);
            high = math.max(high, p);
            return at.Count - 1;
        }

        /// <summary>Is this place inside the block these roads run around, give or take a few metres?</summary>
        public bool Holds(float2 p, float margin)
        {
            Prepare();
            return math.all(p > low - margin) && math.all(p < high + margin);
        }

        void Join(int a, int b)
        {
            next[a].Add(b);
            next[b].Add(a);
        }

        /// <summary>The gate a car should use: not close to the horde, and not always the same one.</summary>
        public float2 Gate(HordeManager m, float roll)
        {
            Prepare();
            float2 best = float2.zero;
            float bestScore = float.MaxValue;
            for (int g = 0; g < gates.Length; g++)
            {
                float2 p = at[gates[g]];
                float far = math.distance(p, m.Middle);
                float score = (far < 34f + m.Radius ? 200f - far : far) + 45f * Mathf.Repeat(roll * 7.31f + g * 0.377f, 1f);
                if (score >= bestScore) continue;
                bestScore = score;
                best = p;
            }
            return best;
        }

        /// <summary>
        /// The way from here over the roads to a good place to attack from: near to far metres from the target, with a clear line
        /// to it, and not where another car stands. Without such a place: as close as it can get to that distance.
        /// </summary>
        public bool Plan(HordeManager m, float2 pos, float2 target, float near, float far, System.Func<float2, bool> taken, List<float2> way)
        {
            Prepare();
            int n = at.Count;
            if (n == 0) return false;
            int closest = 0;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                done[i] = false;
                from[i] = -1;
                cost[i] = float.MaxValue;
                float d = math.distance(at[i], pos);
                if (d < math.distance(at[closest], pos)) closest = i;
                if (d > 40f || !m.Sees(pos, at[i], 1.1f)) continue;
                cost[i] = d;
                any = true;
            }
            if (!any) cost[closest] = math.distance(at[closest], pos);

            float keepOff = m.PackRadius(m.Count) + 7f;
            int best = -1;
            float bestScore = float.MaxValue;
            for (int round = 0; round < n; round++)
            {
                int c = -1;
                for (int i = 0; i < n; i++) if (!done[i] && cost[i] < float.MaxValue && (c < 0 || cost[i] < cost[c])) c = i;
                if (c < 0) break;
                done[c] = true;

                float d = Far(at[c], target);
                bool good = d > near && d < far && m.Sees(at[c], target, 0.9f);
                float off = good ? math.abs(d - (near * 0.6f + far * 0.4f)) * 1.5f : 300f + math.abs(d - far) * 3f;
                float score = cost[c] + off + (taken(at[c]) ? 80f : 0f) + UnityEngine.Random.value * 10f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
                foreach (int o in next[c])
                {
                    // round the horde rather than through it
                    float step = math.distance(at[c], at[o]) * (math.distance(at[o], target) < keepOff ? 5f : 1f);
                    if (cost[c] + step >= cost[o]) continue;
                    cost[o] = cost[c] + step;
                    from[o] = c;
                }
            }
            if (best < 0) return false;
            way.Clear();
            for (int c = best; c >= 0; c = from[c]) way.Add(at[c]);
            way.Reverse();
            return true;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.7f, 1f, 0.8f);
            foreach (Vector2Int link in links)
            {
                if (link.x >= points.Length || link.y >= points.Length || points[link.x] == null || points[link.y] == null) continue;
                Gizmos.DrawLine(points[link.x].position + Vector3.up * 0.3f, points[link.y].position + Vector3.up * 0.3f);
            }
            Gizmos.color = new Color(1f, 0.6f, 0.2f);
            foreach (int g in gates) if (g < points.Length && points[g] != null) Gizmos.DrawWireSphere(points[g].position, 1.5f);
        }
    }
}
