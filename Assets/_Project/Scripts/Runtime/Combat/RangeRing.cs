using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Thin dashed circle on the ground around the player: how far the gun in his hands reaches. It is always there while he can
    /// shoot, in every control scheme. A bullet dies on this line, so whoever touches the circle can be hit.
    /// With another gun the circle glides to the new range and a soft disc opens out to it once, so the eye catches the change.
    /// The dashes follow the ground and lie on top of water.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class RangeRing : MonoBehaviour
    {
        public Color color = new Color(1f, 1f, 1f, 1f);
        [Tooltip("How visible it is with nobody in reach...")]
        [Range(0f, 1f)] public float idleAlpha = 0.55f;
        [Tooltip("...and with somebody in reach.")]
        [Range(0f, 1f)] public float targetAlpha = 0.95f;
        [Tooltip("Dark line under the white one, so it reads on light ground. 0 = none.")]
        [Range(0f, 1f)] public float shade = 0.4f;
        [Tooltip("Length of a dash and of the gap after it, in meters: the same for a short and for a long range.")]
        public float dash = 0.42f;
        public float gap = 0.3f;
        public float width = 0.085f;
        public float lift = 0.1f;
        [Tooltip("Meters per second the circle grows or shrinks when the gun changes.")]
        public float glide = 24f;

        [Header("Another gun: a disc opens once")]
        public float pulseTime = 0.55f;
        [Range(0f, 1f)] public float pulseAlpha = 0.3f;

        const int MaxDashes = 170, PulseSegments = 56;
        const int DashVerts = 8, PulseVerts = (PulseSegments + 1) * 2;

        Mesh mesh;
        MeshRenderer rend;
        Vector3[] verts;
        Color32[] colors;
        float radius, alpha;
        WeaponDefinition shownGun;
        float shownUntil, pulseStart = -9f;

        /// <summary>The radius that is drawn right now (it glides after a gun change).</summary>
        public float Radius { get { return radius; } }

        void Awake()
        {
            mesh = new Mesh();
            mesh.name = "RangeRing";
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            rend = GetComponent<MeshRenderer>();
            rend.enabled = false;
            transform.SetParent(null);
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            int count = PulseVerts + MaxDashes * DashVerts;
            verts = new Vector3[count];
            colors = new Color32[count];
            var tris = new List<int>(PulseSegments * 6 + MaxDashes * 12);
            // drawn in this order: the disc, then for every dash the dark line and the white one on top of it
            for (int i = 0; i < PulseSegments; i++) Quad(tris, i * 2);
            for (int i = 0; i < MaxDashes; i++)
            {
                Quad(tris, PulseVerts + i * DashVerts);
                Quad(tris, PulseVerts + i * DashVerts + 4);
            }
            mesh.SetVertices(new List<Vector3>(verts));
            mesh.SetUVs(0, new List<Vector2>(new Vector2[count]));
            mesh.SetTriangles(tris, 0);
        }

        static void Quad(List<int> tris, int v)
        {
            tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
            tris.Add(v + 1); tris.Add(v + 2); tris.Add(v + 3);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        /// <summary>
        /// Call every frame it should be visible. <paramref name="reach"/>: meters around <paramref name="center"/>.
        /// The disc opens only for another <paramref name="gun"/>. The reach itself changes with every bump one walks over (high ground
        /// adds to it): the circle just follows that. (Until b4 every 5 cm of it opened the disc again.)
        /// </summary>
        public void Show(Vector3 center, float reach, bool target, WeaponDefinition gun)
        {
            if (mesh == null) return;
            shownUntil = Time.unscaledTime + 0.1f;
            transform.position = Vector3.zero;
            if (gun != shownGun)
            {
                if (shownGun != null) pulseStart = Time.time;
                shownGun = gun;
            }
            radius = !rend.enabled ? reach * 0.4f : Mathf.MoveTowards(radius, reach, Time.deltaTime * glide);
            alpha = Mathf.MoveTowards(alpha, target ? targetAlpha : idleAlpha, Time.deltaTime * 3f);
            DestructibleTerrain terrain = DestructibleTerrain.I;
            float water = terrain != null && HoleRules.HasLiquid ? terrain.LiquidLevel : float.MinValue;

            // the disc that opens
            float p = pulseTime > 0.01f ? (Time.time - pulseStart) / pulseTime : 1f;
            bool pulsing = p < 1f;
            float open = 1f - (1f - Mathf.Clamp01(p)) * (1f - Mathf.Clamp01(p));
            Color32 inner = color, outer = color;
            inner.a = 0;
            outer.a = (byte)(255f * pulseAlpha * (pulsing ? 1f - p * p : 0f));
            for (int i = 0; i <= PulseSegments; i++)
            {
                int v = i * 2;
                if (pulsing)
                {
                    float a = i / (float)PulseSegments * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts[v] = Ground(center + d * (reach * open * 0.25f), terrain, water);
                    verts[v + 1] = Ground(center + d * (reach * open), terrain, water);
                }
                else verts[v] = verts[v + 1] = center;
                colors[v] = inner;
                colors[v + 1] = outer;
            }

            // the dashes: as many as fit at this radius
            int dashes = Mathf.Clamp(Mathf.RoundToInt(Mathf.PI * 2f * radius / Mathf.Max(0.05f, dash + gap)), 12, MaxDashes);
            float step = Mathf.PI * 2f / dashes, share = dash / Mathf.Max(0.05f, dash + gap);
            Color white = color, dark = new Color(0.05f, 0.07f, 0.12f, 1f);
            white.a = alpha;
            dark.a = alpha * shade;
            Color32 w32 = white, d32 = dark;
            float w = width * 0.5f, wd = width * 0.5f + 0.045f;
            for (int i = 0; i < MaxDashes; i++)
            {
                int v = PulseVerts + i * DashVerts;
                if (i >= dashes)
                {
                    for (int k = 0; k < DashVerts; k++) verts[v + k] = center;
                    continue;
                }
                float a0 = i * step, a1 = a0 + step * share;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 p0 = Ground(center + d0 * radius, terrain, water), p1 = Ground(center + d1 * radius, terrain, water);
                verts[v] = p0 - d0 * wd;
                verts[v + 1] = p0 + d0 * wd;
                verts[v + 2] = p1 - d1 * wd;
                verts[v + 3] = p1 + d1 * wd;
                verts[v + 4] = p0 - d0 * w;
                verts[v + 5] = p0 + d0 * w;
                verts[v + 6] = p1 - d1 * w;
                verts[v + 7] = p1 + d1 * w;
                colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = d32;
                colors[v + 4] = colors[v + 5] = colors[v + 6] = colors[v + 7] = w32;
            }
            mesh.vertices = verts;
            mesh.colors32 = colors;
            mesh.bounds = new Bounds(center, new Vector3(reach * 2f + 4f, 12f, reach * 2f + 4f));
            rend.enabled = true;
        }

        Vector3 Ground(Vector3 p, DestructibleTerrain terrain, float water)
        {
            if (terrain != null) p.y = Mathf.Max(terrain.SampleHeight(p), water);
            p.y += lift;
            return p;
        }

        void LateUpdate()
        {
            if (rend.enabled && Time.unscaledTime > shownUntil)
            {
                rend.enabled = false;
                alpha = 0f;
            }
        }
    }
}
