using System;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    [Serializable]
    public class TerrainStamp
    {
        public string name = "Mound";
        [Tooltip("World XZ start of the capsule spine.")]
        public Vector2 a;
        [Tooltip("World XZ end of the capsule spine.")]
        public Vector2 b;
        public float radius = 2f;
        [Tooltip("Top height. Negative digs a pit.")]
        public float height = 1.8f;
        [Tooltip("Width of the slope around the flat top.")]
        public float edge = 0.7f;
        [Tooltip("Cannot be carved.")]
        public bool solid;
        [Tooltip("A hill with a wide walkable slope: it keeps the normal ground look instead of showing soil on its sides.")]
        public bool gentle;
        [Tooltip("Rectangle instead of a capsule: a to b is its length, radius its half width. With a positive height and a narrow edge this is a plateau: high ground to play on.")]
        public bool box;
        [Tooltip("Rounding of the corners of a box.")]
        public float corner = 0.8f;
    }

    public enum HoleMode
    {
        /// <summary>Holes are plain walkable bowls.</summary>
        Slopes = 0,
        /// <summary>Holes deeper than the liquid depth fill with water. You can wade through it; the deeper, the slower.</summary>
        Water = 1,
        /// <summary>Holes deeper than the liquid depth show lava. You can cross it, but it burns.</summary>
        Lava = 2,
        /// <summary>The ground slowly grows back.</summary>
        Regrow = 3
    }

    /// <summary>What a hole in the ground means. Switched live from the debug panel; kept across arena resets.</summary>
    public static class HoleRules
    {
        public static HoleMode mode = HoleMode.Slopes;
        /// <summary>How far below the surface anything can dig (meters).</summary>
        public static float digDepth = 1.5f;
        /// <summary>Holes deeper than this fill with water or lava (meters below the surface).</summary>
        public static float liquidDepth = 0.6f;
        /// <summary>Bullets chip the ground at all.</summary>
        public static bool bulletsDig = true;
        public static float lavaDamagePerSecond = 260f;
        /// <summary>Damage per second for standing in deep water. 0 = water only slows (flood royale turns this on).</summary>
        public static float waterDamagePerSecond = 0f;
        public static float regrowDelay = 5f;
        public static float regrowSpeed = 0.22f;

        public static event Action Changed;

        public static bool HasLiquid { get { return mode == HoleMode.Water || mode == HoleMode.Lava; } }

        public static void Apply()
        {
            if (Changed != null) Changed();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            mode = HoleMode.Slopes;
            digDepth = 1.5f;
            liquidDepth = 0.6f;
            bulletsDig = true;
            waterDamagePerSecond = 0f;
            Changed = null;
        }
    }

    /// <summary>
    /// Worms-style destructible ground for a top-down game: a chunked height field.
    /// Explosions subtract a bowl from it (Carve), bullets chip it, and the shader shows the soil layers wherever
    /// the original surface is gone.
    /// Walkability rule: ground that started low ("floor") can never end up with a cliff in it. Every bowl is continued
    /// outwards as a cone with the bowl's own rim slope, so a second hit in the same spot widens the hole instead of
    /// drilling a shaft. Ground that started high (mounds = walls) keeps crisp bitten faces.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-200)]
    public class DestructibleTerrain : MonoBehaviour
    {
        public static DestructibleTerrain I { get; private set; }

        [Header("Grid")]
        public float width = 56f;
        public float depth = 40f;
        public float cellSize = 0.4f;
        public int chunkCells = 20;
        [Tooltip("Carving stops here.")]
        public float bedrockY = -1.5f;
        public Material material;
        [Tooltip("Material of the water / lava sheet that shows in deep holes (hole modes Water and Lava).")]
        public Material liquidMaterial;

        [Header("Walkability")]
        [Tooltip("Ground that started lower than this is floor: holes in it always get walkable sides. Higher ground is a wall and keeps steep bitten faces.")]
        public float floorCap = 0.45f;
        [Tooltip("Steepest side a hole in the floor may have (rise over run). 0.84 = 40 degrees.")]
        public float maxWalkSlope = 0.84f;
        [Tooltip("Ground next to a low solid pad (a team base) can only be dug into a ramp this steep (rise over run), so the pad never ends up as an island nobody can step on.")]
        public float padRamp = 0.5f;

        [Header("Shape")]
        [Tooltip("Solid raised border around the arena.")]
        public float rimWidth = 3f;
        public float rimHeight = 2.4f;
        public float rimEdge = 1.1f;
        public float noiseAmplitude = 0.05f;
        public float noiseScale = 0.16f;
        public TerrainStamp[] stamps = new TerrainStamp[0];

        [Header("Runtime")]
        [Tooltip("Small chips batch their collider rebuild by this many seconds.")]
        public float colliderDelay = 0.1f;
        [Tooltip("Colors used to tint dirt particles.")]
        public Color topColor = new Color(0.8f, 0.8f, 0.78f);
        public Color dirtColor = new Color(0.62f, 0.42f, 0.26f);

        /// <summary>Raised after ground was removed: center and radius.</summary>
        public event Action<Vector3, float> Carved;

        class Chunk
        {
            public GameObject go;
            public Mesh mesh;
            public MeshCollider col;
            public int x0, z0, nx, nz;
            public Vector3[] verts;
            public Vector3[] normals;
            public Color32[] colors;
            public bool colliderDirty;
            public float colliderAt;
            public bool carved;
            public float healAt;
        }

        int cx, cz, vx, vz;
        float[] h, h0, scorch, expose, side, rock, keep;
        bool[] solid;
        Vector3 origin;
        Chunk[] chunks;
        int chunksX, chunksZ;
        static readonly Collider[] wakeBuffer = new Collider[64];
        Material runtimeMaterial;
        GameObject liquid;
        Material liquidInstance;
        float nextRegrow;
        int[] regrowStamp;
        int regrowPass;
        static readonly int LiquidLevelId = Shader.PropertyToID("_LS_LiquidLevel");
        static readonly int LiquidColorId = Shader.PropertyToID("_LS_LiquidColor");
        static readonly int LiquidGlowId = Shader.PropertyToID("_LS_LiquidGlow");
        static readonly int BedrockId = Shader.PropertyToID("_BedrockY");

        public bool Ready { get { return h != null; } }
        /// <summary>Lowest height carving can reach right now (local to the terrain).</summary>
        public float Bedrock { get { return Mathf.Max(bedrockY, -HoleRules.digDepth); } }
        /// <summary>World height of the water / lava surface.</summary>
        public float LiquidLevel { get { return transform.position.y - HoleRules.liquidDepth; } }
        public Vector2 HalfSize { get { return new Vector2(cx * cellSize * 0.5f, cz * cellSize * 0.5f); } }

        void OnEnable()
        {
            I = this;
            Rebuild();
            HoleRules.Changed += ApplyHoleRules;
            ApplyHoleRules();
        }

        void OnDisable()
        {
            HoleRules.Changed -= ApplyHoleRules;
            Shader.SetGlobalFloat(LiquidLevelId, -10000f);
            DestroyChunks();
            Kill(liquid);
            Kill(liquidInstance);
            Kill(runtimeMaterial);
            liquid = null;
            if (I == this) I = null;
        }

        // ------------------------------------------------------------------ hole rules (water, lava, depth)

        /// <summary>The material chunks are drawn with. In play mode this is a private copy, so live tweaks never touch the asset.</summary>
        Material ChunkMaterial
        {
            get
            {
                if (!Application.isPlaying || material == null) return material;
                if (runtimeMaterial == null)
                {
                    runtimeMaterial = new Material(material);
                    runtimeMaterial.name = material.name + " (runtime)";
                    runtimeMaterial.hideFlags = HideFlags.DontSave;
                }
                return runtimeMaterial;
            }
        }

        void ApplyHoleRules()
        {
            bool on = Application.isPlaying && HoleRules.HasLiquid;
            if (Application.isPlaying && runtimeMaterial != null) runtimeMaterial.SetFloat(BedrockId, transform.position.y + Bedrock);

            if (!on)
            {
                Shader.SetGlobalFloat(LiquidLevelId, -10000f);
                if (liquid != null) liquid.SetActive(false);
                return;
            }

            bool lava = HoleRules.mode == HoleMode.Lava;
            if (liquid == null && liquidMaterial != null)
            {
                liquid = GameObject.CreatePrimitive(PrimitiveType.Quad);
                liquid.name = "Liquid";
                liquid.hideFlags = HideFlags.DontSave;
                Kill(liquid.GetComponent<Collider>());
                liquid.transform.SetParent(transform, false);
                liquid.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                liquidInstance = new Material(liquidMaterial);
                liquidInstance.hideFlags = HideFlags.DontSave;
                var mr = liquid.GetComponent<MeshRenderer>();
                mr.sharedMaterial = liquidInstance;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            if (liquid != null)
            {
                liquid.SetActive(true);
                liquid.transform.localPosition = new Vector3(0f, -HoleRules.liquidDepth, 0f);
                liquid.transform.localScale = new Vector3(cx * cellSize, cz * cellSize, 1f);
                liquidInstance.SetFloat("_Lava", lava ? 1f : 0f);
            }
            Shader.SetGlobalFloat(LiquidLevelId, LiquidLevel);
            Shader.SetGlobalColor(LiquidColorId, lava ? new Color(1f, 0.55f, 0.12f, 1f) : new Color(0.75f, 0.93f, 1f, 1f));
            Shader.SetGlobalColor(LiquidGlowId, lava ? new Color(1.5f, 0.5f, 0.1f, 1f) : new Color(0f, 0f, 0f, 0f));
        }

        /// <summary>Deep enough to be under water or lava right now.</summary>
        public bool InLiquid(float x, float z)
        {
            return h != null && HoleRules.HasLiquid && SampleHeight(x, z) < LiquidLevel - 0.06f;
        }

        /// <summary>Meters of water over the ground here (0 = dry land, and in every other hole mode).</summary>
        public float WaterDepth(float x, float z)
        {
            return h != null && HoleRules.mode == HoleMode.Water ? Mathf.Max(0f, LiquidLevel - SampleHeight(x, z)) : 0f;
        }

        /// <summary>Somewhere a bot should not step: lava, or water that hurts (flood royale). Plain water is only slow.</summary>
        public bool IsHazard(float x, float z)
        {
            if (h == null || !HoleRules.HasLiquid) return false;
            if (HoleRules.mode == HoleMode.Water && HoleRules.waterDamagePerSecond <= 0f) return false;
            return SampleHeight(x, z) < LiquidLevel - 0.1f;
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

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            DestroyChunks();
            cellSize = Mathf.Max(0.1f, cellSize);
            chunkCells = Mathf.Max(4, chunkCells);
            cx = Mathf.Max(4, Mathf.RoundToInt(width / cellSize));
            cz = Mathf.Max(4, Mathf.RoundToInt(depth / cellSize));
            vx = cx + 1;
            vz = cz + 1;
            origin = transform.position + new Vector3(-cx * cellSize * 0.5f, 0f, -cz * cellSize * 0.5f);

            h = new float[vx * vz];
            h0 = new float[vx * vz];
            scorch = new float[vx * vz];
            expose = new float[vx * vz];
            side = new float[vx * vz];
            rock = new float[vx * vz];
            for (int i = 0; i < expose.Length; i++)
            {
                expose[i] = -1f;
                side[i] = -1f;
            }
            solid = new bool[vx * vz];
            keep = new float[vx * vz];
            GenerateHeights();

            chunksX = Mathf.CeilToInt(cx / (float)chunkCells);
            chunksZ = Mathf.CeilToInt(cz / (float)chunkCells);
            chunks = new Chunk[chunksX * chunksZ];
            for (int z = 0; z < chunksZ; z++)
                for (int x = 0; x < chunksX; x++)
                    chunks[z * chunksX + x] = CreateChunk(x, z);
        }

        static float Smooth01(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        /// <summary>Distance from the flat top of a stamp: 0 on its edge, negative inside, positive outside.</summary>
        static float StampDistance(TerrainStamp st, Vector2 p)
        {
            if (!st.box) return DistToSegment(p, st.a, st.b) - st.radius;
            Vector2 mid = (st.a + st.b) * 0.5f;
            Vector2 u = st.b - st.a;
            float halfLen = u.magnitude * 0.5f;
            u = halfLen > 0.0001f ? u / (halfLen * 2f) : Vector2.right;
            Vector2 v = new Vector2(-u.y, u.x);
            Vector2 d = p - mid;
            float r = Mathf.Max(0f, Mathf.Min(st.corner, Mathf.Min(halfLen, st.radius)));
            float qx = Mathf.Abs(Vector2.Dot(d, u)) - halfLen + r;
            float qy = Mathf.Abs(Vector2.Dot(d, v)) - st.radius + r;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        /// <summary>The stamps typed into this component plus every TerrainShape object under it (the Level Builder places those).</summary>
        TerrainStamp[] AllStamps()
        {
            TerrainShape[] shapes = GetComponentsInChildren<TerrainShape>(false);
            if (shapes.Length == 0) return stamps;
            var list = new System.Collections.Generic.List<TerrainStamp>();
            if (stamps != null) list.AddRange(stamps);
            for (int i = 0; i < shapes.Length; i++)
            {
                // not isActiveAndEnabled: when a scene loads, the terrain wakes up before the shapes under it do
                if (shapes[i] != null && shapes[i].enabled && shapes[i].gameObject.activeInHierarchy) list.Add(shapes[i].ToStamp());
            }
            return list.ToArray();
        }

#if UNITY_EDITOR
        /// <summary>Raised in the editor (not while playing) after the ground was rebuilt because a shape moved.</summary>
        public static event Action<DestructibleTerrain> RebuiltInEditor;
        bool rebuildQueued;

        /// <summary>Editor: rebuild once after the current burst of changes (dragging a shape around).</summary>
        public void RebuildSoon()
        {
            if (Application.isPlaying || rebuildQueued) return;
            rebuildQueued = true;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                rebuildQueued = false;
                if (this == null || !isActiveAndEnabled || Application.isPlaying) return;
                Rebuild();
                if (RebuiltInEditor != null) RebuiltInEditor(this);
            };
        }
#endif

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        void GenerateHeights()
        {
            float halfW = cx * cellSize * 0.5f;
            float halfD = cz * cellSize * 0.5f;
            Vector3 c = transform.position;
            TerrainStamp[] stamps = AllStamps();
            for (int iz = 0; iz < vz; iz++)
            {
                for (int ix = 0; ix < vx; ix++)
                {
                    int i = iz * vx + ix;
                    Vector2 p = new Vector2(origin.x + ix * cellSize, origin.z + iz * cellSize);
                    float y = (Mathf.PerlinNoise(p.x * noiseScale + 31.7f, p.y * noiseScale + 12.3f) - 0.5f) * 2f * noiseAmplitude;
                    bool s = false;
                    // lowest height this spot may ever be dug to (ramps around base pads)
                    float kp = -1000f;
                    // how rocky the spot looks (0..1): a smooth value, so round rock pads get a clean round outline
                    float rk = 0f;

                    // "sd" below is a smooth band value: positive on a slope, negative on the flat top and on the floor.
                    // The shader draws soil where it is positive, which keeps slope edges clean instead of stair-stepped.
                    float sd = -1f;
                    float edgeDist = Mathf.Min(halfW - Mathf.Abs(p.x - c.x), halfD - Mathf.Abs(p.y - c.z));
                    float rimT = (edgeDist - rimWidth) / Mathf.Max(0.01f, rimEdge);
                    float rim = 1f - Smooth01(rimT);
                    if (rim > 0f)
                    {
                        y = Mathf.Max(y, rimHeight * rim);
                        if (rim > 0.02f)
                        {
                            s = true;
                            rk = 1f;
                        }
                    }
                    sd = Mathf.Max(sd, Mathf.Min(rimT, 1f - rimT) * 2f);

                    if (stamps != null)
                    {
                        for (int k = 0; k < stamps.Length; k++)
                        {
                            TerrainStamp st = stamps[k];
                            if (st == null) continue;
                            float band = StampDistance(st, p) / Mathf.Max(0.01f, st.edge);
                            float t = 1f - Smooth01(band);
                            if (!st.gentle) sd = Mathf.Max(sd, Mathf.Min(band, 1f - band) * 2f);
                            // a low solid pad keeps a walkable ramp of ground around it
                            if (st.solid && st.height >= 0f && st.height < 0.6f && padRamp > 0f)
                                kp = Mathf.Max(kp, st.height - Mathf.Max(0f, band - 1f) * st.edge * padRamp);
                            if (t <= 0f) continue;
                            if (st.height >= 0f) y = Mathf.Max(y, st.height * t);
                            else y = Mathf.Min(y, st.height * t);
                            if (st.solid && t > 0.02f)
                            {
                                s = true;
                                rk = Mathf.Max(rk, Smooth01(t * 2.5f));
                            }
                        }
                    }

                    h[i] = y;
                    h0[i] = y;
                    solid[i] = s;
                    keep[i] = Mathf.Min(kp, y);
                    rock[i] = rk;
                    side[i] = Mathf.Clamp(sd, -1f, 1f);
                }
            }
        }

        Chunk CreateChunk(int chunkX, int chunkZ)
        {
            var c = new Chunk();
            c.x0 = chunkX * chunkCells;
            c.z0 = chunkZ * chunkCells;
            c.nx = Mathf.Min(chunkCells, cx - c.x0);
            c.nz = Mathf.Min(chunkCells, cz - c.z0);
            int count = (c.nx + 1) * (c.nz + 1);
            c.verts = new Vector3[count];
            c.normals = new Vector3[count];
            c.colors = new Color32[count];

            c.go = new GameObject("Chunk_" + chunkX + "_" + chunkZ);
            c.go.hideFlags = HideFlags.DontSave;
            c.go.layer = GameLayers.Ground;
            c.go.transform.SetParent(transform, false);

            c.mesh = new Mesh();
            c.mesh.name = "TerrainChunk";
            c.mesh.hideFlags = HideFlags.DontSave;
            c.mesh.MarkDynamic();

            FillChunk(c);
            c.mesh.vertices = c.verts;
            c.mesh.normals = c.normals;
            c.mesh.colors32 = c.colors;

            var uvs = new Vector2[count];
            for (int j = 0; j <= c.nz; j++)
                for (int i = 0; i <= c.nx; i++)
                    uvs[j * (c.nx + 1) + i] = new Vector2(side[(c.z0 + j) * vx + c.x0 + i] * 0.5f + 0.5f, 0f);
            c.mesh.uv = uvs;

            int[] tris = new int[c.nx * c.nz * 6];
            int ti = 0;
            int row = c.nx + 1;
            for (int j = 0; j < c.nz; j++)
            {
                for (int i = 0; i < c.nx; i++)
                {
                    int v00 = j * row + i, v10 = v00 + 1, v01 = v00 + row, v11 = v01 + 1;
                    if (((i + c.x0 + j + c.z0) & 1) == 0)
                    {
                        tris[ti++] = v00; tris[ti++] = v01; tris[ti++] = v10;
                        tris[ti++] = v10; tris[ti++] = v01; tris[ti++] = v11;
                    }
                    else
                    {
                        tris[ti++] = v00; tris[ti++] = v01; tris[ti++] = v11;
                        tris[ti++] = v00; tris[ti++] = v11; tris[ti++] = v10;
                    }
                }
            }
            c.mesh.triangles = tris;
            c.mesh.RecalculateBounds();

            var mf = c.go.AddComponent<MeshFilter>();
            mf.sharedMesh = c.mesh;
            var mr = c.go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ChunkMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            c.col = c.go.AddComponent<MeshCollider>();
            c.col.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            c.col.sharedMesh = c.mesh;
            return c;
        }

        void FillChunk(Chunk c)
        {
            Vector3 local = origin - transform.position;
            int row = c.nx + 1;
            float twoCell = 2f * cellSize;
            for (int j = 0; j <= c.nz; j++)
            {
                int iz = c.z0 + j;
                for (int i = 0; i <= c.nx; i++)
                {
                    int ix = c.x0 + i;
                    int g = iz * vx + ix;
                    int v = j * row + i;
                    float y = h[g];
                    c.verts[v] = new Vector3(local.x + ix * cellSize, y, local.z + iz * cellSize);

                    float hl = h[ix > 0 ? g - 1 : g];
                    float hr = h[ix < vx - 1 ? g + 1 : g];
                    float hd = h[iz > 0 ? g - vx : g];
                    float hu = h[iz < vz - 1 ? g + vx : g];
                    c.normals[v] = new Vector3(hl - hr, twoCell, hd - hu).normalized;

                    int carve = Mathf.Clamp(Mathf.RoundToInt((h0[g] - y) * 100f), 0, 255);
                    int ex = Mathf.Clamp(Mathf.RoundToInt((expose[g] * 0.5f + 0.5f) * 255f), 0, 255);
                    c.colors[v] = new Color32((byte)carve, (byte)Mathf.RoundToInt(Mathf.Clamp01(scorch[g]) * 255f), (byte)Mathf.RoundToInt(rock[g] * 255f), (byte)ex);
                }
            }
        }

        void ApplyMesh(Chunk c)
        {
            c.mesh.vertices = c.verts;
            c.mesh.normals = c.normals;
            c.mesh.colors32 = c.colors;
            c.mesh.RecalculateBounds();
        }

        static void ApplyCollider(Chunk c)
        {
            c.colliderDirty = false;
            if (c.col == null) return;
            c.col.sharedMesh = null;
            c.col.sharedMesh = c.mesh;
        }

        void DestroyChunks()
        {
            if (chunks != null)
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    Chunk c = chunks[i];
                    if (c == null) continue;
                    Kill(c.mesh);
                    Kill(c.go);
                }
            }
            chunks = null;
            // leftovers from a previous domain (edit mode preview)
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name.StartsWith("Chunk_")) Kill(child.gameObject);
            }
            h = null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void Update()
        {
            if (!Application.isPlaying || chunks == null) return;
            float now = Time.time;
            for (int i = 0; i < chunks.Length; i++)
            {
                Chunk c = chunks[i];
                if (c.colliderDirty && now >= c.colliderAt) ApplyCollider(c);
            }
            if (HoleRules.mode == HoleMode.Regrow && now >= nextRegrow)
            {
                nextRegrow = now + 0.2f;
                Regrow(0.2f);
            }
        }

        /// <summary>Hole mode Regrow: carved ground rises back toward its original shape, burn marks fade.</summary>
        void Regrow(float dt)
        {
            float rise = HoleRules.regrowSpeed * dt;
            float now = Time.time;
            if (regrowStamp == null || regrowStamp.Length != h.Length) regrowStamp = new int[h.Length];
            regrowPass++;
            for (int k = 0; k < chunks.Length; k++)
            {
                Chunk c = chunks[k];
                if (!c.carved || now < c.healAt) continue;
                bool pending = false, shape = false;
                for (int j = 0; j <= c.nz; j++)
                {
                    int g = (c.z0 + j) * vx + c.x0;
                    for (int i = 0; i <= c.nx; i++, g++)
                    {
                        // border vertices are shared by two chunks: move each only once per pass
                        if (regrowStamp[g] == regrowPass)
                        {
                            if (h[g] < h0[g] || scorch[g] > 0f) pending = true;
                            continue;
                        }
                        regrowStamp[g] = regrowPass;
                        if (h[g] < h0[g])
                        {
                            h[g] = Mathf.Min(h0[g], h[g] + rise);
                            shape = true;
                            if (h[g] >= h0[g]) expose[g] = -1f;
                            else
                            {
                                pending = true;
                                expose[g] = Mathf.Min(expose[g], (h0[g] - h[g]) * 5f - 0.15f);
                            }
                        }
                        if (scorch[g] > 0f)
                        {
                            scorch[g] = Mathf.Max(0f, scorch[g] - dt * 0.25f);
                            pending = true;
                        }
                    }
                }
                c.carved = pending;
                RefreshRegion(c.x0, c.x0 + c.nx, c.z0, c.z0 + c.nz, shape, false, false);
            }
        }

        // ------------------------------------------------------------------ queries

        public float SampleHeight(float x, float z)
        {
            if (h == null) return transform.position.y;
            float gx = Mathf.Clamp((x - origin.x) / cellSize, 0f, cx - 0.001f);
            float gz = Mathf.Clamp((z - origin.z) / cellSize, 0f, cz - 0.001f);
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            int i = iz * vx + ix;
            float a = Mathf.Lerp(h[i], h[i + 1], fx);
            float b = Mathf.Lerp(h[i + vx], h[i + vx + 1], fx);
            return origin.y + Mathf.Lerp(a, b, fz);
        }

        public float SampleHeight(Vector3 p)
        {
            return SampleHeight(p.x, p.z);
        }

        public Vector3 SampleNormal(float x, float z)
        {
            float e = cellSize;
            return new Vector3(SampleHeight(x - e, z) - SampleHeight(x + e, z), 2f * e, SampleHeight(x, z - e) - SampleHeight(x, z + e)).normalized;
        }

        /// <summary>How far below the original surface this spot has been dug (meters).</summary>
        public float CarvedDepth(float x, float z)
        {
            if (h == null) return 0f;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - origin.x) / cellSize), 0, vx - 1);
            int iz = Mathf.Clamp(Mathf.RoundToInt((z - origin.z) / cellSize), 0, vz - 1);
            int i = iz * vx + ix;
            return h0[i] - h[i];
        }

        public bool IsSolid(float x, float z)
        {
            if (h == null) return false;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - origin.x) / cellSize), 0, vx - 1);
            int iz = Mathf.Clamp(Mathf.RoundToInt((z - origin.z) / cellSize), 0, vz - 1);
            return solid[iz * vx + ix];
        }

        /// <summary>Solid rock that also stands up like a wall (the arena border). Solid pads at floor level are walkable.</summary>
        public bool IsSolidWall(float x, float z)
        {
            if (h == null) return false;
            int ix = Mathf.Clamp(Mathf.RoundToInt((x - origin.x) / cellSize), 0, vx - 1);
            int iz = Mathf.Clamp(Mathf.RoundToInt((z - origin.z) / cellSize), 0, vz - 1);
            int i = iz * vx + ix;
            return solid[i] && h[i] > 0.6f;
        }

        public Color ParticleColorAt(Vector3 p)
        {
            return CarvedDepth(p.x, p.z) > 0.06f || SampleNormal(p.x, p.z).y < 0.8f ? dirtColor : Color.Lerp(topColor, dirtColor, 0.55f);
        }

        // ------------------------------------------------------------------ editing

        /// <summary>
        /// Remove ground: a bowl of the given radius and depth around <paramref name="center"/>.
        /// <paramref name="maxDig"/> limits how far below the original surface this hit may reach (bullets only scuff); negative = no limit.
        /// Returns the removed volume (0 when nothing changed, e.g. bedrock or solid rim).
        /// </summary>
        public float Carve(Vector3 center, float radius, float carveDepth, float scorchAmount, bool immediateCollider, float maxDig = -1f)
        {
            if (h == null || radius <= 0f) return 0f;
            float ground = SampleHeight(center.x, center.z);
            // an air burst still bites into the ground under it
            float cy = Mathf.Min(center.y, ground + carveDepth * 0.25f) - origin.y;
            float bed = Bedrock;
            // outside the bowl the cut continues as a cone with the bowl's rim slope, so floor never gets a cliff
            float slope = Mathf.Clamp(2f * carveDepth / radius, 0.2f, maxWalkSlope);
            float coneReach = radius + Mathf.Max(0f, floorCap + 0.15f - Mathf.Max(cy, bed)) / slope;
            float scorchR = radius * 1.3f;
            float reach = Mathf.Max(Mathf.Max(scorchAmount > 0f ? scorchR : radius, radius + cellSize * 2.5f), coneReach + cellSize);

            int ix0 = Mathf.Clamp(Mathf.FloorToInt((center.x - reach - origin.x) / cellSize), 0, vx - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt((center.x + reach - origin.x) / cellSize), 0, vx - 1);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt((center.z - reach - origin.z) / cellSize), 0, vz - 1);
            int iz1 = Mathf.Clamp(Mathf.CeilToInt((center.z + reach - origin.z) / cellSize), 0, vz - 1);

            float r2 = radius * radius;
            float removed = 0f;
            bool changed = false;
            for (int iz = iz0; iz <= iz1; iz++)
            {
                float dz = origin.z + iz * cellSize - center.z;
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float dx = origin.x + ix * cellSize - center.x;
                    float d2 = dx * dx + dz * dz;
                    int i = iz * vx + ix;
                    if (!solid[i])
                    {
                        bool inside = d2 < r2;
                        // a wall is anything still standing above floor level (mounds); floor is everything else
                        bool wall = h[i] > Mathf.Min(h0[i], floorCap) + 0.06f;
                        float bowl = carveDepth * (1f - d2 / r2);
                        float target;
                        float f;
                        bool cut;
                        if (wall)
                        {
                            // crisp bite: only inside the radius. "f" is the signed bite field the shader draws the edge from.
                            target = cy - bowl;
                            f = Mathf.Min(bowl, h[i] - target);
                            cut = inside;
                        }
                        else
                        {
                            target = inside ? cy - bowl : cy + (Mathf.Sqrt(d2) - radius) * slope;
                            f = h[i] - target;
                            cut = true;
                        }
                        f = Mathf.Clamp(f, -1f, 1f);
                        if (f > expose[i])
                        {
                            expose[i] = f;
                            changed = true;
                        }
                        if (cut)
                        {
                            if (target < bed) target = bed;
                            if (target < keep[i]) target = keep[i];
                            if (maxDig >= 0f && target < h0[i] - maxDig) target = h0[i] - maxDig;
                            if (target < h[i])
                            {
                                removed += h[i] - target;
                                h[i] = target;
                                changed = true;
                            }
                        }
                    }
                    if (scorchAmount > 0f && d2 < scorchR * scorchR)
                    {
                        float s = (1f - Mathf.Sqrt(d2) / scorchR) * scorchAmount;
                        if (s > scorch[i])
                        {
                            scorch[i] = Mathf.Min(1f, s);
                            changed = true;
                        }
                    }
                }
            }
            if (!changed) return 0f;

            RefreshRegion(ix0 - 1, ix1 + 1, iz0 - 1, iz1 + 1, removed > 0f, immediateCollider);

            if (removed > 0f && Application.isPlaying)
            {
                if (immediateCollider) WakeBodies(center, radius + 1.5f);
                if (Carved != null) Carved(center, radius);
            }
            return removed * cellSize * cellSize;
        }

        /// <summary>Darken the surface without changing its shape (tank tracks, burn marks).</summary>
        public void Stain(Vector3 center, float radius, float amount)
        {
            if (h == null || radius <= 0f) return;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt((center.x - radius - origin.x) / cellSize), 0, vx - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt((center.x + radius - origin.x) / cellSize), 0, vx - 1);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt((center.z - radius - origin.z) / cellSize), 0, vz - 1);
            int iz1 = Mathf.Clamp(Mathf.CeilToInt((center.z + radius - origin.z) / cellSize), 0, vz - 1);
            bool changed = false;
            for (int iz = iz0; iz <= iz1; iz++)
            {
                float dz = origin.z + iz * cellSize - center.z;
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float dx = origin.x + ix * cellSize - center.x;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d >= radius) continue;
                    int i = iz * vx + ix;
                    float s = amount * (1f - d / radius);
                    if (s > scorch[i])
                    {
                        scorch[i] = Mathf.Min(1f, s);
                        changed = true;
                    }
                }
            }
            if (changed) RefreshRegion(ix0, ix1, iz0, iz1, false, false);
        }

        void RefreshRegion(int ix0, int ix1, int iz0, int iz1, bool shapeChanged, bool immediateCollider, bool mark = true)
        {
            int c0 = Mathf.Clamp(Mathf.FloorToInt((ix0 - 1) / (float)chunkCells), 0, chunksX - 1);
            int c1 = Mathf.Clamp(Mathf.FloorToInt(ix1 / (float)chunkCells), 0, chunksX - 1);
            int d0 = Mathf.Clamp(Mathf.FloorToInt((iz0 - 1) / (float)chunkCells), 0, chunksZ - 1);
            int d1 = Mathf.Clamp(Mathf.FloorToInt(iz1 / (float)chunkCells), 0, chunksZ - 1);
            for (int z = d0; z <= d1; z++)
            {
                for (int x = c0; x <= c1; x++)
                {
                    Chunk c = chunks[z * chunksX + x];
                    FillChunk(c);
                    ApplyMesh(c);
                    if (mark && Application.isPlaying)
                    {
                        c.carved = true;
                        c.healAt = Time.time + HoleRules.regrowDelay;
                    }
                    if (!shapeChanged) continue;
                    if (immediateCollider || !Application.isPlaying) ApplyCollider(c);
                    else if (!c.colliderDirty)
                    {
                        c.colliderDirty = true;
                        c.colliderAt = Time.time + colliderDelay;
                    }
                }
            }
        }

        static void WakeBodies(Vector3 center, float radius)
        {
            int n = Physics.OverlapSphereNonAlloc(center, radius, wakeBuffer, GameLayers.StructureMask | GameLayers.DebrisMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Rigidbody rb = wakeBuffer[i].attachedRigidbody;
                if (rb != null) rb.WakeUp();
            }
        }
    }
}
