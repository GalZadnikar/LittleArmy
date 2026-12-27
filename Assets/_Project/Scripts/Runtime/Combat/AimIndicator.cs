using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Brawl-style manual aim preview drawn on the ground: a strip for bullets and rockets, a fan for shotguns,
    /// a landing circle for lobbed shots. The mesh hugs the (possibly cratered) terrain.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class AimIndicator : MonoBehaviour
    {
        public Color readyColor = new Color(0.25f, 0.72f, 1f, 0.5f);
        public Color emptyColor = new Color(1f, 0.3f, 0.25f, 0.45f);
        [Tooltip("Width of the brighter outline around the shape.")]
        public float outline = 0.09f;
        public float lift = 0.12f;
        public float startOffset = 0.9f;

        Mesh mesh;
        MeshRenderer rend;
        readonly List<Vector3> verts = new List<Vector3>(256);
        readonly List<Color32> colors = new List<Color32>(256);
        readonly List<Vector2> uvs = new List<Vector2>(256);
        readonly List<int> tris = new List<int>(512);

        void Awake()
        {
            mesh = new Mesh();
            mesh.name = "AimIndicator";
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            rend = GetComponent<MeshRenderer>();
            rend.enabled = false;
            transform.SetParent(null);
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        public void Hide()
        {
            if (rend != null) rend.enabled = false;
        }

        /// <param name="strength">0..1 stick deflection, used as distance for lobbed weapons.</param>
        /// <param name="rangeMul">How much farther than normal the gun reaches (high ground).</param>
        public void Show(WeaponDefinition def, Vector3 origin, Vector3 dirXZ, float strength, bool ready, float rangeMul = 1f)
        {
            if (def == null || dirXZ.sqrMagnitude < 0.0001f)
            {
                Hide();
                return;
            }
            dirXZ = MathUtil.Flat(dirXZ).normalized;
            verts.Clear();
            colors.Clear();
            uvs.Clear();
            tris.Clear();
            Color32 col = ready ? readyColor : emptyColor;
            float range = def.range * rangeMul;

            if (def.kind == FireKind.Lob)
            {
                float dist = Mathf.Lerp(range * 0.25f, range, Mathf.Clamp01(strength));
                Vector3 center = origin + dirXZ * dist;
                float radius = def.explosive ? def.explosion.radius : 1.5f;
                AddStrip(origin, dirXZ, startOffset, Mathf.Max(startOffset, dist - radius), 0.16f, col, 0.5f);
                AddDisc(center, radius, col);
            }
            else if (def.pellets > 1 && def.spreadDeg > 8f)
            {
                AddFan(origin, dirXZ, range, def.spreadDeg, col);
            }
            else
            {
                AddStrip(origin, dirXZ, startOffset, range, def.aimWidth, col, 0.75f);
                // brighter rails along both sides so the strip reads on any ground
                Vector3 right = new Vector3(dirXZ.z, 0f, -dirXZ.x) * (def.aimWidth * 0.5f);
                Color32 edge = col;
                edge.a = 255;
                AddStrip(origin + right, dirXZ, startOffset, range, outline, edge, 0.95f);
                AddStrip(origin - right, dirXZ, startOffset, range, outline, edge, 0.95f);
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            rend.enabled = true;
        }

        /// <summary>How wide the bullets spread right now: a faint wedge with a brighter edge on both sides. <paramref name="alpha"/>: below 1 = fainter still.</summary>
        public void ShowCone(Vector3 origin, Vector3 dirXZ, float range, float angleDeg, bool ready, float alpha = 1f)
        {
            dirXZ = MathUtil.Flat(dirXZ);
            if (dirXZ.sqrMagnitude < 0.0001f)
            {
                Hide();
                return;
            }
            dirXZ.Normalize();
            verts.Clear();
            colors.Clear();
            uvs.Clear();
            tris.Clear();
            Color32 col = ready ? readyColor : emptyColor;
            col.a = (byte)(col.a * Mathf.Clamp01(alpha));
            Color32 inner = col;
            inner.a = (byte)(col.a * 0.5f);
            AddFan(origin, dirXZ, range, angleDeg, inner);
            AddStrip(origin, Quaternion.AngleAxis(-angleDeg * 0.5f, Vector3.up) * dirXZ, startOffset, range, outline, col, 0.9f);
            AddStrip(origin, Quaternion.AngleAxis(angleDeg * 0.5f, Vector3.up) * dirXZ, startOffset, range, outline, col, 0.9f);
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            rend.enabled = true;
        }

        /// <summary>A thin line out to a ring on the ground: where a gun that points down at a spot (the helicopter's) will put its rounds.</summary>
        public void ShowLanding(Vector3 origin, Vector3 dirXZ, float distance, float radius, bool ready)
        {
            if (dirXZ.sqrMagnitude < 0.0001f)
            {
                Hide();
                return;
            }
            dirXZ = MathUtil.Flat(dirXZ).normalized;
            verts.Clear();
            colors.Clear();
            uvs.Clear();
            tris.Clear();
            Color32 col = ready ? readyColor : emptyColor;
            AddStrip(origin, dirXZ, startOffset, Mathf.Max(startOffset, distance - radius), 0.14f, col, 0.5f);
            AddDisc(origin + dirXZ * distance, radius, col);
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            rend.enabled = true;
        }

        Vector3 OnGround(Vector3 p, float fallbackY)
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            p.y = (terrain != null ? terrain.SampleHeight(p) : fallbackY) + lift;
            return p;
        }

        void AddStrip(Vector3 origin, Vector3 dir, float from, float to, float width, Color32 col, float alphaMul)
        {
            if (to <= from) return;
            Vector3 right = new Vector3(dir.z, 0f, -dir.x) * (width * 0.5f);
            int segments = Mathf.Clamp(Mathf.CeilToInt((to - from) / 0.5f), 1, 48);
            int start = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 c = origin + dir * Mathf.Lerp(from, to, t);
                Color32 cc = col;
                float fade = Mathf.Clamp01(t * 8f) * Mathf.Lerp(1f, 0.55f, t);
                cc.a = (byte)(col.a * fade * alphaMul);
                verts.Add(OnGround(c - right, origin.y));
                verts.Add(OnGround(c + right, origin.y));
                colors.Add(cc);
                colors.Add(cc);
                uvs.Add(new Vector2(0f, t));
                uvs.Add(new Vector2(1f, t));
                if (i < segments)
                {
                    int v = start + i * 2;
                    tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                    tris.Add(v + 1); tris.Add(v + 2); tris.Add(v + 3);
                }
            }
        }

        void AddFan(Vector3 origin, Vector3 dir, float range, float angleDeg, Color32 col)
        {
            int rays = Mathf.Clamp(Mathf.CeilToInt(angleDeg / 5f), 3, 16);
            int rings = Mathf.Clamp(Mathf.CeilToInt(range / 0.7f), 2, 20);
            int start = verts.Count;
            for (int r = 0; r <= rays; r++)
            {
                float a = Mathf.Lerp(-angleDeg * 0.5f, angleDeg * 0.5f, r / (float)rays);
                Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * dir;
                for (int k = 0; k <= rings; k++)
                {
                    float t = k / (float)rings;
                    Color32 cc = col;
                    cc.a = (byte)(col.a * Mathf.Clamp01(t * 6f) * Mathf.Lerp(1f, 0.5f, t));
                    verts.Add(OnGround(origin + d * Mathf.Lerp(startOffset, range, t), origin.y));
                    colors.Add(cc);
                    uvs.Add(new Vector2(r / (float)rays, t));
                }
            }
            int row = rings + 1;
            for (int r = 0; r < rays; r++)
            {
                for (int k = 0; k < rings; k++)
                {
                    int v = start + r * row + k;
                    tris.Add(v); tris.Add(v + 1); tris.Add(v + row);
                    tris.Add(v + 1); tris.Add(v + row + 1); tris.Add(v + row);
                }
            }
        }

        void AddDisc(Vector3 center, float radius, Color32 col)
        {
            const int Segments = 36;
            int start = verts.Count;
            Color32 inner = col;
            inner.a = (byte)(col.a * 0.45f);
            verts.Add(OnGround(center, center.y));
            colors.Add(inner);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                verts.Add(OnGround(p, center.y));
                colors.Add(col);
                uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                if (i < Segments)
                {
                    tris.Add(start); tris.Add(start + i + 2); tris.Add(start + i + 1);
                }
            }

            // bright rim
            int ringStart = verts.Count;
            Color32 rim = col;
            rim.a = 255;
            for (int i = 0; i <= Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(OnGround(center + dir * (radius - outline), center.y));
                verts.Add(OnGround(center + dir * (radius + outline), center.y));
                colors.Add(rim);
                colors.Add(rim);
                uvs.Add(Vector2.zero);
                uvs.Add(Vector2.one);
                if (i < Segments)
                {
                    int v = ringStart + i * 2;
                    tris.Add(v); tris.Add(v + 2); tris.Add(v + 1);
                    tris.Add(v + 1); tris.Add(v + 2); tris.Add(v + 3);
                }
            }
        }
    }
}
