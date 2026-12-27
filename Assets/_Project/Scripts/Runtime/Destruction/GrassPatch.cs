using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A patch of tall grass you can hide in (like the bushes in Brawl Stars).
    /// A soldier standing in it is invisible to the other team unless they come close, or the soldier shoots, gets hit
    /// or carries a flag. Explosions burn the grass away, so cover can be removed.
    /// The patch is a grid of tufts; one mesh is rebuilt whenever tufts are lost.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-140)]
    public class GrassPatch : MonoBehaviour
    {
        public static readonly List<GrassPatch> All = new List<GrassPatch>();

        [Header("Shape (local space, meters)")]
        public Vector2 size = new Vector2(7f, 5f);
        [Tooltip("Round the footprint into an oval with a ragged edge.")]
        public bool oval = true;
        public float cellSize = 0.5f;
        public float bladeHeight = 1.55f;
        public float bladeWidth = 0.3f;
        public int bladesPerCell = 6;
        public Material material;

        [Header("Fire")]
        [Tooltip("Burned radius = explosion crater radius times this.")]
        public float burnRadiusMul = 1f;

        int nx, nz;
        bool[] alive;
        int aliveCount;
        GameObject body;
        Mesh mesh;
        bool dirty;

        static readonly List<Vector3> verts = new List<Vector3>(8192);
        static readonly List<Vector3> normals = new List<Vector3>(8192);
        static readonly List<Vector2> uvs = new List<Vector2>(8192);
        static readonly List<Color32> colors = new List<Color32>(8192);
        static readonly List<int> tris = new List<int>(16384);
        static readonly Vector4[] pushers = new Vector4[8];
        static readonly int PushersId = Shader.PropertyToID("_LS_GrassPushers");
        static readonly int PusherCountId = Shader.PropertyToID("_LS_GrassPusherCount");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        /// <summary>Is this ground position inside living tall grass?</summary>
        public static bool Covers(Vector3 worldPos)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i] != null && All[i].Contains(worldPos)) return true;
            }
            return false;
        }

        /// <summary>Flatten grass around a point (tank tracks).</summary>
        public static void CutAll(Vector3 worldPos, float radius)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i] != null) All[i].Cut(worldPos, radius, false);
            }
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
                if (c.name == "Grass (generated)") Kill(c.gameObject);
            }
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            DestroyBody();
            cellSize = Mathf.Max(0.2f, cellSize);
            nx = Mathf.Max(1, Mathf.RoundToInt(size.x / cellSize));
            nz = Mathf.Max(1, Mathf.RoundToInt(size.y / cellSize));
            alive = new bool[nx * nz];
            aliveCount = 0;
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    bool on = true;
                    if (oval)
                    {
                        float u = ((i + 0.5f) / nx - 0.5f) * 2f, v = ((j + 0.5f) / nz - 0.5f) * 2f;
                        float edge = 0.86f + Hash(i * 7 + 3, j * 13 + 5) * 0.22f;
                        on = u * u + v * v < edge * edge;
                    }
                    alive[j * nx + i] = on;
                    if (on) aliveCount++;
                }
            }

            body = new GameObject("Grass (generated)");
            body.hideFlags = HideFlags.DontSave;
            body.transform.SetParent(transform, false);
            mesh = new Mesh();
            mesh.name = "GrassPatch";
            mesh.hideFlags = HideFlags.DontSave;
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = body.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            BuildMesh();
        }

        bool Contains(Vector3 worldPos)
        {
            if (alive == null || aliveCount == 0) return false;
            Vector3 l = transform.InverseTransformPoint(worldPos);
            int i = Mathf.FloorToInt((l.x + size.x * 0.5f) / cellSize);
            int j = Mathf.FloorToInt((l.z + size.y * 0.5f) / cellSize);
            if (i < 0 || j < 0 || i >= nx || j >= nz) return false;
            return alive[j * nx + i];
        }

        void OnExplosion(Vector3 position, ExplosionSpec spec, int team)
        {
            if (spec == null) return;
            Cut(position, spec.carveRadius * burnRadiusMul, true);
        }

        /// <summary>Remove the tufts inside a circle. Returns true when any were lost.</summary>
        public bool Cut(Vector3 worldPos, float radius, bool burn)
        {
            if (alive == null || aliveCount == 0 || radius <= 0f) return false;
            Vector3 l = transform.InverseTransformPoint(worldPos);
            int i0 = Mathf.Max(0, Mathf.FloorToInt((l.x - radius + size.x * 0.5f) / cellSize));
            int i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((l.x + radius + size.x * 0.5f) / cellSize));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((l.z - radius + size.y * 0.5f) / cellSize));
            int j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((l.z + radius + size.y * 0.5f) / cellSize));
            int lost = 0;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    int n = j * nx + i;
                    if (!alive[n]) continue;
                    float cxp = -size.x * 0.5f + (i + 0.5f) * cellSize - l.x;
                    float czp = -size.y * 0.5f + (j + 0.5f) * cellSize - l.z;
                    if (cxp * cxp + czp * czp > radius * radius) continue;
                    alive[n] = false;
                    lost++;
                }
            }
            if (lost == 0) return false;
            aliveCount -= lost;
            dirty = true;
            if (Application.isPlaying && burn)
                Vfx.Spawn(VfxId.GrassBurst, worldPos + Vector3.up * 0.5f, Quaternion.identity, Mathf.Clamp(radius / 2.4f, 0.6f, 1.4f));
            return true;
        }

        void LateUpdate()
        {
            if (dirty)
            {
                dirty = false;
                BuildMesh();
            }
            if (Application.isPlaying && All.Count > 0 && All[0] == this) UpdatePushers();
        }

        /// <summary>Tell the grass shader who is standing in it, so blades part around fighters the player can see.</summary>
        static void UpdatePushers()
        {
            int count = 0;
            GameManager gm = GameManager.I;
            if (gm != null)
            {
                count = Add(gm.player, count);
                for (int i = 0; i < gm.bots.Length; i++) count = Add(gm.bots[i], count);
            }
            for (int i = 0; i < Vehicle.All.Count && count < pushers.Length; i++)
            {
                Vehicle v = Vehicle.All[i];
                if (v == null || v.GrassPushRadius <= 0f) continue;
                Vector3 p = v.transform.position;
                pushers[count++] = new Vector4(p.x, p.y, p.z, v.GrassPushRadius);
            }
            for (int i = count; i < pushers.Length; i++) pushers[i] = new Vector4(0f, -1000f, 0f, 0.01f);
            Shader.SetGlobalVectorArray(PushersId, pushers);
            Shader.SetGlobalFloat(PusherCountId, count);
        }

        static int Add(Soldier s, int count)
        {
            if (s == null || count >= pushers.Length || !s.IsAlive || s.InVehicle || s.HiddenFromPlayer) return count;
            Vector3 p = s.transform.position;
            pushers[count] = new Vector4(p.x, p.y, p.z, s.isPlayer ? 1.25f : 1.05f);
            return count + 1;
        }

        void BuildMesh()
        {
            if (mesh == null || alive == null) return;
            verts.Clear();
            normals.Clear();
            uvs.Clear();
            colors.Clear();
            tris.Clear();

            DestructibleTerrain terrain = DestructibleTerrain.I;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            int seed = Mathf.RoundToInt(transform.position.x * 31f + transform.position.z * 17f);

            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    if (!alive[j * nx + i]) continue;
                    for (int b = 0; b < bladesPerCell; b++)
                    {
                        int key = (j * nx + i) * 16 + b + seed * 1000;
                        float rx = Hash(key, 1), rz = Hash(key, 2), ryaw = Hash(key, 3), rh = Hash(key, 4), rt = Hash(key, 5), rl = Hash(key, 6);
                        Vector3 local = new Vector3(-size.x * 0.5f + (i + rx) * cellSize, 0f, -size.y * 0.5f + (j + rz) * cellSize);
                        Vector3 world = transform.TransformPoint(local);
                        if (terrain != null && terrain.Ready) world.y = terrain.SampleHeight(world);
                        local = toLocal.MultiplyPoint3x4(world);

                        float yaw = ryaw * Mathf.PI * 2f;
                        Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                        Vector3 lean = new Vector3(-side.z, 0f, side.x) * ((rl - 0.5f) * 0.5f);
                        float h = bladeHeight * Mathf.Lerp(0.72f, 1.12f, rh);
                        float w = bladeWidth * Mathf.Lerp(0.8f, 1.25f, rt) * 0.5f;
                        byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(190f, 255f, rt));
                        Color32 tint = new Color32(shade, shade, shade, 255);
                        Vector3 n = (Vector3.up + lean * 0.4f).normalized;

                        int v0 = verts.Count;
                        // a leaf: wide at the bottom, a belly at 45 % of its height, a point at the top
                        Add(local - side * w, n, new Vector2(ryaw, 0f), tint);
                        Add(local + side * w, n, new Vector2(ryaw, 0f), tint);
                        Vector3 mid = local + Vector3.up * (h * 0.45f) + lean * 0.35f;
                        Add(mid - side * (w * 1.15f), n, new Vector2(ryaw, 0.45f), tint);
                        Add(mid + side * (w * 1.15f), n, new Vector2(ryaw, 0.45f), tint);
                        Add(local + Vector3.up * h + lean, n, new Vector2(ryaw, 1f), tint);
                        tris.Add(v0); tris.Add(v0 + 2); tris.Add(v0 + 1);
                        tris.Add(v0 + 1); tris.Add(v0 + 2); tris.Add(v0 + 3);
                        tris.Add(v0 + 2); tris.Add(v0 + 4); tris.Add(v0 + 3);
                    }
                }
            }

            mesh.Clear();
            mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            Bounds bounds = new Bounds(new Vector3(0f, bladeHeight * 0.5f, 0f), new Vector3(size.x + 2f, bladeHeight + 4f, size.y + 2f));
            mesh.bounds = bounds;
        }

        static void Add(Vector3 p, Vector3 n, Vector2 uv, Color32 c)
        {
            verts.Add(p);
            normals.Add(n);
            uvs.Add(uv);
            colors.Add(c);
        }
    }
}
