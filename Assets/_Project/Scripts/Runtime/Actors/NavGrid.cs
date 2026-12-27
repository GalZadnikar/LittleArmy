using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum NavLinkKind
    {
        /// <summary>Climb: the owner is a Ladder.</summary>
        Ladder,
        /// <summary>Ride up: the owner is a Lift; "from" is where to wait for it.</summary>
        Lift,
        /// <summary>Walk straight to the end point and fall off the edge on the way.</summary>
        Drop
    }

    /// <summary>
    /// A way between two spots that the grid does not show as connected: up a ladder, up a lift, off a cliff.
    /// Ladders and lifts add theirs to NavGrid.Links.
    /// </summary>
    public class NavLink
    {
        public NavLinkKind kind;
        public Vector3 from, to;
        public float cost = 4f;
        public Component owner;
        public bool usable = true;
        internal int fromCell = -1, toCell = -1, next = -1;
    }

    /// <summary>
    /// Coarse walkability grid over the arena for the bots, refreshed every second or so because walls and ground keep changing.
    /// A cell is blocked by solid rim, by ground that stands up like a wall, by lava (or water that hurts), or by a structure collider.
    /// Plain water is open but costs more the deeper it is: exactly as much longer as wading takes.
    /// FindPath is plain A* on that grid.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class NavGrid : MonoBehaviour
    {
        public static NavGrid I { get; private set; }
        /// <summary>Ladders, lifts and drops (see NavLink). Rebuilt into the grid at every refresh.</summary>
        public static readonly List<NavLink> Links = new List<NavLink>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null;
            Links.Clear();
        }

        public float cellSize = 1f;
        public float refreshInterval = 1f;
        [Tooltip("Ground this much higher than a bot can step counts as a wall.")]
        public float wallHeight = 1.1f;

        int nx, nz;
        Vector3 min;
        bool[] blocked;
        float[] cost;
        float nextRefresh;

        // A* scratch
        float[] g;
        int[] parent;
        int[] stamp;
        // The links as they were at the last refresh; linkAt and via count into this copy. Links itself gets shorter the moment
        // a ladder falls apart, long before the next refresh.
        readonly List<NavLink> known = new List<NavLink>(32);
        // per cell: the first link that starts there (-1 = none), and the link a path came in by
        int[] linkAt;
        int[] via;
        int pass;
        readonly List<int> heap = new List<int>(512);
        float[] f;

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        void Awake()
        {
            I = this;
        }

        void Start()
        {
            Refresh();
        }

        void Update()
        {
            if (rowsPerFrame > 0 && blocked != null)
            {
                Slice();
                return;
            }
            if (Time.time < nextRefresh) return;
            Refresh();
        }

        [Tooltip("Above 0: a big map is looked over this many rows a frame, in turn, instead of all of it at once every second (no hitch on a phone).")]
        public int rowsPerFrame = 0;
        int row;

        void Slice()
        {
            if (row >= nz)
            {
                // once around: the costs, ladders and lifts
                if (Time.time < nextRefresh) return;
                nextRefresh = Time.time + refreshInterval;
                row = 0;
                if (DestructibleTerrain.I != null) RefreshCosts(DestructibleTerrain.I);
                return;
            }
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null || !terrain.Ready) return;
            for (int n = 0; n < rowsPerFrame && row < nz; n++, row++) RefreshRow(terrain, row);
        }

        public void Refresh()
        {
            nextRefresh = Time.time + refreshInterval;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null || !terrain.Ready) return;
            Vector2 half = terrain.HalfSize;
            Vector3 c = terrain.transform.position;
            int wantX = Mathf.Max(2, Mathf.CeilToInt(half.x * 2f / cellSize));
            int wantZ = Mathf.Max(2, Mathf.CeilToInt(half.y * 2f / cellSize));
            if (blocked == null || wantX != nx || wantZ != nz)
            {
                nx = wantX;
                nz = wantZ;
                blocked = new bool[nx * nz];
                cost = new float[nx * nz];
                g = new float[nx * nz];
                f = new float[nx * nz];
                parent = new int[nx * nz];
                stamp = new int[nx * nz];
                linkAt = new int[nx * nz];
                via = new int[nx * nz];
            }
            min = new Vector3(c.x - half.x, c.y, c.z - half.y);

            for (int j = 0; j < nz; j++) RefreshRow(terrain, j);
            RefreshCosts(terrain);
        }

        void RefreshRow(DestructibleTerrain terrain, int j)
        {
            {
                for (int i = 0; i < nx; i++)
                {
                    Vector3 p = CellCenter(i, j);
                    float h = terrain.SampleHeight(p);
                    bool b = terrain.IsSolidWall(p.x, p.z) || terrain.IsHazard(p.x, p.z);
                    if (!b)
                    {
                        // a wall of ground: much higher than the lowest ground right next to it
                        float low = Mathf.Min(Mathf.Min(terrain.SampleHeight(p.x - cellSize, p.z), terrain.SampleHeight(p.x + cellSize, p.z)),
                            Mathf.Min(terrain.SampleHeight(p.x, p.z - cellSize), terrain.SampleHeight(p.x, p.z + cellSize)));
                        if (h - low > wallHeight) b = true;
                    }
                    if (!b) b = Physics.CheckSphere(new Vector3(p.x, h + 1f, p.z), cellSize * 0.42f, GameLayers.StructureMask, QueryTriggerInteraction.Ignore);
                    blocked[j * nx + i] = b;
                }
            }
        }

        void RefreshCosts(DestructibleTerrain terrain)
        {
            // walking right next to a wall costs extra, so paths keep a little clearance
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    float extra = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        int a = i + DX[k], b = j + DZ[k];
                        if (a < 0 || b < 0 || a >= nx || b >= nz || blocked[b * nx + a])
                        {
                            extra = 1.2f;
                            break;
                        }
                    }
                    if (!blocked[j * nx + i] && HoleRules.mode == HoleMode.Water)
                    {
                        Vector3 p = CellCenter(i, j);
                        extra += 1f / CharacterMotor.WadeSpeed(terrain.WaterDepth(p.x, p.z)) - 1f;
                    }
                    cost[j * nx + i] = 1f + extra;
                }
            }

            // ladders, lifts and drops
            for (int i = 0; i < linkAt.Length; i++) linkAt[i] = -1;
            known.Clear();
            known.AddRange(Links);
            for (int li = 0; li < known.Count; li++)
            {
                NavLink link = known[li];
                if (link == null) continue;
                link.fromCell = -1;
                link.next = -1;
                if (!link.usable) continue;
                int a = NearestOpen(CellOf(link.from)), b = NearestOpen(CellOf(link.to));
                if (blocked[a] || blocked[b] || a == b) continue;
                link.fromCell = a;
                link.toCell = b;
                link.next = linkAt[a];
                linkAt[a] = li;
            }
        }

        Vector3 CellCenter(int i, int j)
        {
            return new Vector3(min.x + (i + 0.5f) * cellSize, min.y, min.z + (j + 0.5f) * cellSize);
        }

        int CellOf(Vector3 p)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt((p.x - min.x) / cellSize), 0, nx - 1);
            int j = Mathf.Clamp(Mathf.FloorToInt((p.z - min.z) / cellSize), 0, nz - 1);
            return j * nx + i;
        }

        public bool IsBlocked(Vector3 p)
        {
            return blocked != null && blocked[CellOf(p)];
        }

        /// <summary>No blocked cell on the straight line between two points.</summary>
        public bool LineClear(Vector3 a, Vector3 b)
        {
            if (blocked == null) return true;
            a.y = 0f;
            b.y = 0f;
            float len = Vector3.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (cellSize * 0.5f)));
            for (int s = 1; s <= steps; s++)
            {
                if (blocked[CellOf(Vector3.Lerp(a, b, s / (float)steps))]) return false;
            }
            return true;
        }

        /// <summary>Closest spot a fighter can stand on (used to get out of water and lava).</summary>
        public bool NearestOpen(Vector3 from, out Vector3 point)
        {
            point = from;
            if (blocked == null) return false;
            int start = CellOf(from);
            int ci = start % nx, cj = start / nx;
            for (int r = 0; r <= 14; r++)
            {
                int best = -1;
                float bestD = float.MaxValue;
                for (int j = cj - r; j <= cj + r; j++)
                {
                    for (int i = ci - r; i <= ci + r; i++)
                    {
                        if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
                        if (Mathf.Max(Mathf.Abs(i - ci), Mathf.Abs(j - cj)) != r) continue;
                        if (blocked[j * nx + i]) continue;
                        float dd = (i - ci) * (i - ci) + (j - cj) * (j - cj);
                        if (dd < bestD)
                        {
                            bestD = dd;
                            best = j * nx + i;
                        }
                    }
                }
                if (best >= 0)
                {
                    point = CellCenter(best % nx, best / nx);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Some open spot on the map (roaming bots).</summary>
        public bool RandomOpen(out Vector3 point)
        {
            point = Vector3.zero;
            if (blocked == null) return false;
            for (int tries = 0; tries < 24; tries++)
            {
                int i = Random.Range(0, nx), j = Random.Range(0, nz);
                if (blocked[j * nx + i]) continue;
                point = CellCenter(i, j);
                return true;
            }
            return false;
        }

        /// <summary>Nearest open cell to a blocked one (small ring search).</summary>
        int NearestOpen(int cell)
        {
            if (!blocked[cell]) return cell;
            int ci = cell % nx, cj = cell / nx;
            for (int r = 1; r <= 5; r++)
            {
                int best = -1;
                float bestD = float.MaxValue;
                for (int j = cj - r; j <= cj + r; j++)
                {
                    for (int i = ci - r; i <= ci + r; i++)
                    {
                        if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
                        if (blocked[j * nx + i]) continue;
                        float dd = (i - ci) * (i - ci) + (j - cj) * (j - cj);
                        if (dd < bestD)
                        {
                            bestD = dd;
                            best = j * nx + i;
                        }
                    }
                }
                if (best >= 0) return best;
            }
            return cell;
        }

        // ------------------------------------------------------------------ A*

        void HeapPush(int cell)
        {
            heap.Add(cell);
            int k = heap.Count - 1;
            while (k > 0)
            {
                int p = (k - 1) / 2;
                if (f[heap[p]] <= f[heap[k]]) break;
                int t = heap[p]; heap[p] = heap[k]; heap[k] = t;
                k = p;
            }
        }

        int HeapPop()
        {
            int top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int k = 0;
            while (true)
            {
                int l = k * 2 + 1, r = l + 1, m = k;
                if (l < heap.Count && f[heap[l]] < f[heap[m]]) m = l;
                if (r < heap.Count && f[heap[r]] < f[heap[m]]) m = r;
                if (m == k) break;
                int t = heap[m]; heap[m] = heap[k]; heap[k] = t;
                k = m;
            }
            return top;
        }

        /// <summary>
        /// Fill <paramref name="path"/> with waypoints from start to goal (start excluded). False when there is no way.
        /// <paramref name="links"/> (optional) gets one entry per waypoint: the ladder / lift / drop the bot has to take
        /// to get to that waypoint from the one before it, or null for plain walking.
        /// </summary>
        public bool FindPath(Vector3 from, Vector3 to, List<Vector3> path, List<NavLink> links = null)
        {
            path.Clear();
            if (links != null) links.Clear();
            if (blocked == null) return false;
            int start = CellOf(from);
            int goal = NearestOpen(CellOf(to));
            if (start == goal)
            {
                path.Add(to);
                if (links != null) links.Add(null);
                return true;
            }
            pass++;
            heap.Clear();
            int gi = goal % nx, gj = goal / nx;
            g[start] = 0f;
            f[start] = 0f;
            parent[start] = -1;
            via[start] = -1;
            stamp[start] = pass;
            HeapPush(start);
            bool found = false;
            int guard = 0;
            while (heap.Count > 0 && guard++ < 6000)
            {
                int cur = HeapPop();
                if (cur == goal)
                {
                    found = true;
                    break;
                }
                int ci = cur % nx, cj = cur / nx;
                for (int k = 0; k < 8; k++)
                {
                    int ni = ci + DX[k], nj = cj + DZ[k];
                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz) continue;
                    int n = nj * nx + ni;
                    if (blocked[n]) continue;
                    // no cutting corners between two blocked cells
                    if (k >= 4 && (blocked[cj * nx + ni] || blocked[nj * nx + ci])) continue;
                    float step = (k >= 4 ? 1.4142f : 1f) * cost[n];
                    float ng = g[cur] + step;
                    if (stamp[n] == pass && ng >= g[n]) continue;
                    stamp[n] = pass;
                    g[n] = ng;
                    parent[n] = cur;
                    via[n] = -1;
                    int ddx = Mathf.Abs(ni - gi), ddz = Mathf.Abs(nj - gj);
                    f[n] = ng + (ddx + ddz) + (1.4142f - 2f) * Mathf.Min(ddx, ddz);
                    HeapPush(n);
                }
                for (int li = linkAt[cur]; li >= 0; li = known[li].next)
                {
                    NavLink link = known[li];
                    if (!link.usable) continue; // gone since the last refresh
                    int n = link.toCell;
                    float ng = g[cur] + link.cost;
                    if (stamp[n] == pass && ng >= g[n]) continue;
                    stamp[n] = pass;
                    g[n] = ng;
                    parent[n] = cur;
                    via[n] = li;
                    int ddx = Mathf.Abs(n % nx - gi), ddz = Mathf.Abs(n / nx - gj);
                    f[n] = ng + (ddx + ddz) + (1.4142f - 2f) * Mathf.Min(ddx, ddz);
                    HeapPush(n);
                }
            }
            if (!found) return false;

            int c = goal;
            int safety = 0;
            bool endsOnLink = via[goal] >= 0;
            while (c != start && c >= 0 && safety++ < 4000)
            {
                int li = via[c];
                if (li >= 0)
                {
                    // arrived here by a link: its two ends are the waypoints
                    NavLink link = known[li];
                    path.Add(new Vector3(link.to.x, min.y, link.to.z));
                    if (links != null) links.Add(link);
                    path.Add(new Vector3(link.from.x, min.y, link.from.z));
                    if (links != null) links.Add(null);
                    c = parent[c];
                    // the cell the link starts in is stood for by its "from" point
                    if (c != start && c >= 0 && via[c] < 0) c = parent[c];
                    continue;
                }
                path.Add(CellCenter(c % nx, c / nx));
                if (links != null) links.Add(null);
                c = parent[c];
            }
            path.Reverse();
            if (links != null) links.Reverse();
            if (path.Count > 0 && !blocked[CellOf(to)])
            {
                Vector3 end = new Vector3(to.x, min.y, to.z);
                if (endsOnLink)
                {
                    path.Add(end);
                    if (links != null) links.Add(null);
                }
                else path[path.Count - 1] = end;
            }
            return true;
        }
    }
}
