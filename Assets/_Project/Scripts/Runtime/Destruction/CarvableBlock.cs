using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A wall with no physics in it: the same idea as the destructible ground, turned into an object.
    /// Seen from above the wall is a 2D shape (a density grid). Hits take round bites out of that shape, and the mesh
    /// (flat top + vertical sides, built with marching squares) and its collider are rebuilt from the grid.
    /// Nothing falls, nothing tumbles: what is left simply stays where it is, and small leftover crumbs pop.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-150)]
    public class CarvableBlock : MonoBehaviour, IDamageable
    {
        public static readonly List<CarvableBlock> All = new List<CarvableBlock>();
        float biteDebt;

        [Header("Shape (local space, meters)")]
        [Tooltip("Footprint of a single box wall: x = length, y = thickness.")]
        public Vector2 size = new Vector2(8f, 1.2f);
        [Tooltip("Optional: build the footprint from several boxes instead (x, y = center on the ground; z, w = size). Overrides Size.")]
        public Vector4[] boxes = new Vector4[0];
        public float height = 1.8f;
        public float cornerRadius = 0.12f;
        [Tooltip("Grid resolution. Smaller = rounder bites, more triangles.")]
        public float cellSize = 0.2f;
        public Material material;

        [Header("Damage")]
        [Tooltip("Radius of the bite one bullet takes out (meters).")]
        public float bulletBite = 0.3f;
        [Tooltip("Armor: only one bullet in this many takes a bite, the others just spark (1 = every bullet bites). A bite cannot be made much smaller than the grid, so this is how a wall gets tough against bullets.")]
        public float bulletsPerBite = 1f;
        [Tooltip("Bite radius of an explosion = its ground crater radius times this.")]
        public float explosionBite = 0.8f;
        [Tooltip("Leftover pieces smaller than this many grid points crumble away.")]
        public int minIslandNodes = 14;
        public VfxId chunkVfx = VfxId.GibsStone;
        public VfxId dustVfx = VfxId.BrickDust;
        public SfxId breakSfx = SfxId.BrickBreak;

        public bool IsAlive { get { return solidNodes > 0; } }
        public int Team { get { return Teams.Neutral; } }
        /// <summary>0..1, how much of the wall is still standing.</summary>
        public float Remaining { get { return startNodes > 0 ? solidNodes / (float)startNodes : 0f; } }

        int nx, nz;
        Vector2 gridMin;
        float[] d, d0, burn;
        int[] label;
        int solidNodes, startNodes;
        GameObject body;
        Mesh mesh;
        MeshCollider col;
        bool dirty;
        float nextSfx;

        static readonly List<Vector3> verts = new List<Vector3>(4096);
        static readonly List<Vector3> normals = new List<Vector3>(4096);
        static readonly List<Color32> colors = new List<Color32>(4096);
        static readonly List<int> tris = new List<int>(8192);
        static readonly Vector2[] poly = new Vector2[8];
        static readonly bool[] polyCross = new bool[8];
        static readonly float[] polyCut = new float[8];
        static readonly float[] polyBurn = new float[8];
        static readonly Vector2[] polyNormal = new Vector2[8];
        static readonly Stack<int> flood = new Stack<int>(256);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            Rebuild();
            Explosion.Detonated += OnExplosion;
        }

        void OnDisable()
        {
            Explosion.Detonated -= OnExplosion;
            All.Remove(this);
            DestroyBody();
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled && !Application.isPlaying) Rebuild();
            };
        }
#endif

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void DestroyBody()
        {
            Kill(mesh);
            Kill(body);
            mesh = null;
            body = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform c = transform.GetChild(i);
                if (c.name == "Body (generated)") Kill(c.gameObject);
            }
        }

        // ------------------------------------------------------------------ shape

        float ShapeDistance(Vector2 p)
        {
            float best = float.MaxValue;
            int count = boxes != null && boxes.Length > 0 ? boxes.Length : 1;
            for (int k = 0; k < count; k++)
            {
                Vector2 c = Vector2.zero, s = size;
                if (boxes != null && boxes.Length > 0)
                {
                    c = new Vector2(boxes[k].x, boxes[k].y);
                    s = new Vector2(boxes[k].z, boxes[k].w);
                }
                float r = Mathf.Min(cornerRadius, Mathf.Min(s.x, s.y) * 0.5f);
                Vector2 q = new Vector2(Mathf.Abs(p.x - c.x) - (s.x * 0.5f - r), Mathf.Abs(p.y - c.y) - (s.y * 0.5f - r));
                float outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude;
                float sd = outside + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
                if (sd < best) best = sd;
            }
            return best;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            DestroyBody();
            cellSize = Mathf.Max(0.08f, cellSize);

            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            int count = boxes != null && boxes.Length > 0 ? boxes.Length : 1;
            for (int k = 0; k < count; k++)
            {
                Vector2 c = Vector2.zero, s = size;
                if (boxes != null && boxes.Length > 0)
                {
                    c = new Vector2(boxes[k].x, boxes[k].y);
                    s = new Vector2(boxes[k].z, boxes[k].w);
                }
                lo = Vector2.Min(lo, c - s * 0.5f);
                hi = Vector2.Max(hi, c + s * 0.5f);
            }
            float pad = cellSize * 2f;
            gridMin = lo - new Vector2(pad, pad);
            nx = Mathf.CeilToInt((hi.x - lo.x + pad * 2f) / cellSize) + 1;
            nz = Mathf.CeilToInt((hi.y - lo.y + pad * 2f) / cellSize) + 1;

            d = new float[nx * nz];
            d0 = new float[nx * nz];
            burn = new float[nx * nz];
            label = new int[nx * nz];
            solidNodes = 0;
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    Vector2 p = gridMin + new Vector2(i, j) * cellSize;
                    // density 0.5 sits exactly on the outline; the 2-cell ramp keeps the interpolated outline exact
                    float v = Mathf.Clamp01(0.5f - ShapeDistance(p) / (2f * cellSize));
                    d[j * nx + i] = v;
                    d0[j * nx + i] = v;
                    if (v > 0.5f) solidNodes++;
                }
            }
            startNodes = solidNodes;

            body = new GameObject("Body (generated)");
            body.hideFlags = HideFlags.DontSave;
            body.layer = GameLayers.Structure;
            body.transform.SetParent(transform, false);
            mesh = new Mesh();
            mesh.name = "CarvableBlock";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.MarkDynamic();
            col = null;
            BuildMesh(); // before the collider exists, so it never sees an empty mesh
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = body.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            col = body.AddComponent<MeshCollider>();
            col.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            col.sharedMesh = mesh;
        }

        // ------------------------------------------------------------------ queries

        /// <summary>Is there still wall at this world position?</summary>
        public bool SolidAt(Vector3 worldPoint)
        {
            if (d == null || solidNodes <= 0) return false;
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (local.y < -0.2f || local.y > height + 0.2f) return false;
            float gx = (local.x - gridMin.x) / cellSize, gz = (local.z - gridMin.y) / cellSize;
            int i = Mathf.FloorToInt(gx), j = Mathf.FloorToInt(gz);
            if (i < 0 || j < 0 || i >= nx - 1 || j >= nz - 1) return false;
            float fx = gx - i, fz = gz - j;
            float a = Mathf.Lerp(d[j * nx + i], d[j * nx + i + 1], fx);
            float b = Mathf.Lerp(d[(j + 1) * nx + i], d[(j + 1) * nx + i + 1], fx);
            return Mathf.Lerp(a, b, fz) > 0.5f;
        }

        /// <summary>The wall that is solid at this world position, if any.</summary>
        public static CarvableBlock FindAt(Vector3 worldPoint)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i] != null && All[i].SolidAt(worldPoint)) return All[i];
            }
            return null;
        }

        // ------------------------------------------------------------------ damage

        public void TakeDamage(DamageInfo info)
        {
            // explosions arrive through OnExplosion with their real center and size
            if (info.explosive || !IsAlive) return;
            float mul = info.weapon != null ? Mathf.Sqrt(Mathf.Max(0.25f, info.weapon.structureDamageMul)) : 1f;
            if (info.dig > 0f) mul *= info.dig;
            if (bulletsPerBite > 1f)
            {
                // armored: most bullets only leave sparks
                biteDebt += 1f / bulletsPerBite;
                if (biteDebt < 1f)
                {
                    Vfx.Spawn(VfxId.Sparks, info.point, Quaternion.identity, 0.5f);
                    return;
                }
                biteDebt -= 1f;
            }
            CarveAt(info.point + info.direction * (bulletBite * 0.45f), bulletBite * mul, false);
        }

        void OnExplosion(Vector3 position, ExplosionSpec spec, int team)
        {
            if (!IsAlive || spec == null) return;
            CarveAt(position, Mathf.Max(0.6f, spec.carveRadius * explosionBite), true);
        }

        /// <summary>Take a round bite (seen from above) out of the wall. Returns true when something was removed.</summary>
        public bool CarveAt(Vector3 worldPoint, float radius, bool scorch)
        {
            if (d == null || radius <= 0f) return false;
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (local.y - radius > height || local.y + radius < 0f) return false;
            Vector2 c = new Vector2(local.x, local.z);
            float reach = radius * (scorch ? 1.6f : 1f) + cellSize * 2f;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((c.x - reach - gridMin.x) / cellSize));
            int i1 = Mathf.Min(nx - 1, Mathf.CeilToInt((c.x + reach - gridMin.x) / cellSize));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((c.y - reach - gridMin.y) / cellSize));
            int j1 = Mathf.Min(nz - 1, Mathf.CeilToInt((c.y + reach - gridMin.y) / cellSize));
            if (i0 > i1 || j0 > j1) return false;

            bool removed = false, changed = false;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    int n = j * nx + i;
                    float dist = Vector2.Distance(gridMin + new Vector2(i, j) * cellSize, c);
                    float v = Mathf.Clamp01(0.5f + (dist - radius) / (2f * cellSize));
                    if (v < d[n])
                    {
                        if (d[n] > 0.5f && v <= 0.5f)
                        {
                            solidNodes--;
                            removed = true;
                        }
                        d[n] = v;
                        changed = true;
                    }
                    if (scorch && d[n] > 0f)
                    {
                        float b = Mathf.Clamp01(1f - (dist - radius) / (radius * 0.6f));
                        if (b > burn[n])
                        {
                            burn[n] = b;
                            changed = true;
                        }
                    }
                }
            }
            if (!changed) return false;
            dirty = true;
            if (!Application.isPlaying)
            {
                BuildMesh();
                return removed;
            }
            if (removed)
            {
                int crumbled = RemoveIslands();
                Vector3 fx = new Vector3(worldPoint.x, transform.position.y + Mathf.Clamp(local.y, 0.3f, height), worldPoint.z);
                float k = Mathf.Clamp(radius / 1.2f, 0.35f, 1.4f);
                Vfx.Spawn(dustVfx, fx, Quaternion.identity, k);
                if (radius > 0.5f || crumbled > 0) Vfx.Spawn(chunkVfx, fx, Quaternion.identity, Mathf.Min(1f, k));
                if (Time.time >= nextSfx)
                {
                    nextSfx = Time.time + 0.06f;
                    Sfx.Play(breakSfx, fx, Mathf.Clamp(0.4f + radius * 0.4f, 0.4f, 1f));
                }
            }
            return removed;
        }

        /// <summary>Pieces that got cut off and are too small to matter crumble away. Returns how many grid points went.</summary>
        int RemoveIslands()
        {
            for (int n = 0; n < label.Length; n++) label[n] = 0;
            int next = 0, gone = 0;
            for (int start = 0; start < d.Length; start++)
            {
                if (d[start] <= 0.5f || label[start] != 0) continue;
                next++;
                int size = 0;
                flood.Clear();
                flood.Push(start);
                label[start] = next;
                while (flood.Count > 0)
                {
                    int n = flood.Pop();
                    size++;
                    int i = n % nx, j = n / nx;
                    if (i > 0) Visit(n - 1, next);
                    if (i < nx - 1) Visit(n + 1, next);
                    if (j > 0) Visit(n - nx, next);
                    if (j < nz - 1) Visit(n + nx, next);
                }
                if (size >= minIslandNodes) continue;
                Vector2 sum = Vector2.zero;
                for (int n = 0; n < d.Length; n++)
                {
                    if (label[n] != next) continue;
                    d[n] = 0f;
                    sum += gridMin + new Vector2(n % nx, n / nx) * cellSize;
                    solidNodes--;
                    gone++;
                }
                // soften the grid around the crumb so no sliver of surface is left behind
                Vector2 center = sum / Mathf.Max(1, size);
                Vector3 world = transform.TransformPoint(new Vector3(center.x, height * 0.5f, center.y));
                Vfx.Spawn(chunkVfx, world, Quaternion.identity, 0.6f);
            }
            if (gone > 0)
            {
                for (int n = 0; n < d.Length; n++)
                {
                    if (d[n] <= 0.5f && d[n] > 0f && !HasSolidNeighbour(n)) d[n] = 0f;
                }
            }
            return gone;
        }

        void Visit(int n, int id)
        {
            if (d[n] <= 0.5f || label[n] != 0) return;
            label[n] = id;
            flood.Push(n);
        }

        bool HasSolidNeighbour(int n)
        {
            int i = n % nx, j = n / nx;
            for (int dj = -1; dj <= 1; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    int a = i + di, b = j + dj;
                    if (a < 0 || b < 0 || a >= nx || b >= nz) continue;
                    if (d[b * nx + a] > 0.5f) return true;
                }
            }
            return false;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            BuildMesh();
        }

        // ------------------------------------------------------------------ mesh

        Vector2 Gradient(int i, int j)
        {
            int il = Mathf.Max(0, i - 1), ir = Mathf.Min(nx - 1, i + 1), jd = Mathf.Max(0, j - 1), ju = Mathf.Min(nz - 1, j + 1);
            return new Vector2(d[j * nx + ir] - d[j * nx + il], d[ju * nx + i] - d[jd * nx + i]);
        }

        /// <summary>Add the corner (i, j) to the polygon being built when it is inside the wall.</summary>
        void Corner(ref int count, int i, int j)
        {
            int n = j * nx + i;
            if (d[n] <= 0.5f) return;
            poly[count] = gridMin + new Vector2(i, j) * cellSize;
            polyCross[count] = false;
            polyCut[count] = Mathf.Clamp01((d0[n] - d[n]) * 2.5f);
            polyBurn[count] = burn[n];
            polyNormal[count] = Vector2.zero;
            count++;
        }

        /// <summary>Add the point where the outline crosses the cell edge between two corners.</summary>
        void Crossing(ref int count, int ia, int ja, int ib, int jb)
        {
            int a = ja * nx + ia, b = jb * nx + ib;
            float da = d[a], db = d[b];
            if ((da > 0.5f) == (db > 0.5f)) return;
            float t = Mathf.Clamp01((0.5f - da) / (db - da));
            Vector2 pa = gridMin + new Vector2(ia, ja) * cellSize, pb = gridMin + new Vector2(ib, jb) * cellSize;
            poly[count] = Vector2.Lerp(pa, pb, t);
            polyCross[count] = true;
            // the outside corner tells whether this face was cut (it used to be more solid) or is an original face
            int outside = da > 0.5f ? b : a;
            polyCut[count] = d0[outside] - d[outside] > 0.02f ? 1f : 0f;
            polyBurn[count] = Mathf.Lerp(burn[a], burn[b], t);
            Vector2 g = Vector2.Lerp(Gradient(ia, ja), Gradient(ib, jb), t);
            polyNormal[count] = g.sqrMagnitude > 0.000001f ? -g.normalized : Vector2.zero;
            count++;
        }

        static Color32 Pack(float cut, float burnAmount, bool top)
        {
            return new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(cut) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(burnAmount) * 255f), top ? (byte)255 : (byte)0, 255);
        }

        void BuildMesh()
        {
            if (mesh == null || d == null) return;
            verts.Clear();
            normals.Clear();
            colors.Clear();
            tris.Clear();

            for (int j = 0; j < nz - 1; j++)
            {
                for (int i = 0; i < nx - 1; i++)
                {
                    // walk the cell counter-clockwise (seen from above): corners and outline crossings in order
                    int count = 0;
                    Corner(ref count, i, j);
                    Crossing(ref count, i, j, i + 1, j);
                    Corner(ref count, i + 1, j);
                    Crossing(ref count, i + 1, j, i + 1, j + 1);
                    Corner(ref count, i + 1, j + 1);
                    Crossing(ref count, i + 1, j + 1, i, j + 1);
                    Corner(ref count, i, j + 1);
                    Crossing(ref count, i, j + 1, i, j);
                    if (count < 3) continue;

                    // top
                    int baseIndex = verts.Count;
                    for (int k = 0; k < count; k++)
                    {
                        verts.Add(new Vector3(poly[k].x, height, poly[k].y));
                        normals.Add(Vector3.up);
                        colors.Add(Pack(polyCut[k], polyBurn[k], true));
                    }
                    for (int k = 1; k < count - 1; k++)
                    {
                        tris.Add(baseIndex);
                        tris.Add(baseIndex + k + 1);
                        tris.Add(baseIndex + k);
                    }

                    // sides: every polygon edge that runs between two outline crossings is a piece of wall
                    for (int k = 0; k < count; k++)
                    {
                        int m = (k + 1) % count;
                        if (!polyCross[k] || !polyCross[m]) continue;
                        Vector2 a = poly[k], b = poly[m];
                        Vector2 e = b - a;
                        if (e.sqrMagnitude < 0.0000001f) continue;
                        Vector2 flat = new Vector2(e.y, -e.x).normalized;
                        Vector2 na = polyNormal[k] != Vector2.zero ? polyNormal[k] : flat;
                        Vector2 nb = polyNormal[m] != Vector2.zero ? polyNormal[m] : flat;
                        // original flat faces keep their crisp flat normal, cut faces are shaded smooth
                        bool cut = polyCut[k] > 0.5f || polyCut[m] > 0.5f;
                        if (!cut)
                        {
                            na = flat;
                            nb = flat;
                        }
                        int w = verts.Count;
                        verts.Add(new Vector3(a.x, 0f, a.y));
                        verts.Add(new Vector3(a.x, height, a.y));
                        verts.Add(new Vector3(b.x, height, b.y));
                        verts.Add(new Vector3(b.x, 0f, b.y));
                        normals.Add(new Vector3(na.x, 0f, na.y));
                        normals.Add(new Vector3(na.x, 0f, na.y));
                        normals.Add(new Vector3(nb.x, 0f, nb.y));
                        normals.Add(new Vector3(nb.x, 0f, nb.y));
                        Color32 ca = Pack(polyCut[k], polyBurn[k], false), cb = Pack(polyCut[m], polyBurn[m], false);
                        colors.Add(ca);
                        colors.Add(ca);
                        colors.Add(cb);
                        colors.Add(cb);
                        tris.Add(w); tris.Add(w + 1); tris.Add(w + 2);
                        tris.Add(w); tris.Add(w + 2); tris.Add(w + 3);
                    }
                }
            }

            mesh.Clear();
            mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            if (col != null)
            {
                col.sharedMesh = null;
                bool any = tris.Count >= 3;
                col.enabled = any;
                if (any) col.sharedMesh = mesh;
            }
        }
    }
}
