using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A circle on the ground that fills up: the outline runs around clockwise with the progress, and inside a disc of the same color
    /// grows from the middle out to it. It follows the ground, so it reads on hills and in the water.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class ZoneRing : MonoBehaviour
    {
        [Tooltip("Width of the outline in meters.")]
        public float width = 0.42f;
        public float lift = 0.11f;
        [Tooltip("The empty part of the circle...")]
        [Range(0f, 1f)] public float insideAlpha = 0.12f;
        [Tooltip("...and the part that is claimed.")]
        [Range(0f, 1f)] public float claimedAlpha = 0.4f;

        const int Segments = 72, Rings = 5;
        Mesh mesh;
        MeshRenderer rend;
        Vector3[] verts;
        Color32[] colors;
        Vector3 shownCenter = new Vector3(0f, -999f, 0f);
        float shownRadius = -1f, shownClaimed = -1f;
        float nextShape;

        void Awake()
        {
            mesh = new Mesh();
            mesh.name = "ZoneRing";
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            rend = GetComponent<MeshRenderer>();
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            int row = Segments + 1;
            // the inside: circles from the middle out, each with two edges so the claimed disc ends in a sharp line;
            // the outline: its inner and outer edge
            verts = new Vector3[row * (Rings * 2 + 2)];
            colors = new Color32[verts.Length];
            var tris = new List<int>((Rings + 1) * Segments * 6);
            for (int r = 0; r <= Rings; r++) Band(tris, r * 2 * row, (r * 2 + 1) * row);
            mesh.SetVertices(new List<Vector3>(verts));
            mesh.SetUVs(0, new List<Vector2>(new Vector2[verts.Length]));
            mesh.SetTriangles(tris, 0);
        }

        static void Band(List<int> tris, int inner, int outer)
        {
            for (int i = 0; i < Segments; i++)
            {
                tris.Add(inner + i); tris.Add(outer + i); tris.Add(inner + i + 1);
                tris.Add(inner + i + 1); tris.Add(outer + i); tris.Add(outer + i + 1);
            }
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        public void Hide()
        {
            if (rend != null) rend.enabled = false;
            shownRadius = -1f;
        }

        /// <summary><paramref name="progress"/> 0..1: how much of the outline wears the fill color, clockwise from the top of the screen.</summary>
        public void Show(Vector3 center, float radius, float progress, Color ring, Color fill)
        {
            if (mesh == null) return;
            int row = Segments + 1;
            // where the claimed disc ends: one of the edges sits exactly there (equal areas for equal time)
            float inner = radius - width, claimed = inner * Mathf.Sqrt(Mathf.Clamp01(progress));
            // the shape changes when it moves or grows; the ground under it is looked at a few times a second
            if (radius != shownRadius || Mathf.Abs(claimed - shownClaimed) > 0.03f || (center - shownCenter).sqrMagnitude > 0.0001f || Time.time >= nextShape)
            {
                shownRadius = radius;
                shownClaimed = claimed;
                shownCenter = center;
                nextShape = Time.time + 0.25f;
                DestructibleTerrain terrain = DestructibleTerrain.I;
                float water = terrain != null && HoleRules.HasLiquid ? terrain.LiquidLevel : float.MinValue;
                for (int i = 0; i < row; i++)
                {
                    float a = i / (float)Segments * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    for (int r = 0; r < Rings; r++)
                    {
                        verts[r * 2 * row + i] = Ground(center + d * Edge(r, claimed, inner), terrain, water);
                        verts[(r * 2 + 1) * row + i] = Ground(center + d * Edge(r + 1, claimed, inner), terrain, water);
                    }
                    verts[Rings * 2 * row + i] = Ground(center + d * inner, terrain, water);
                    verts[(Rings * 2 + 1) * row + i] = Ground(center + d * radius, terrain, water);
                }
                mesh.vertices = verts;
                mesh.bounds = new Bounds(center, new Vector3(radius * 2f + 1f, 10f, radius * 2f + 1f));
            }
            Color empty = ring, taken = fill;
            empty.a = insideAlpha * ring.a;
            taken.a = claimedAlpha * fill.a;
            for (int i = 0; i < row; i++)
            {
                bool on = progress > 0.001f && i / (float)Segments <= progress;
                Color32 c = on ? fill : ring;
                colors[Rings * 2 * row + i] = c;
                colors[(Rings * 2 + 1) * row + i] = c;
                for (int r = 0; r < Rings; r++) colors[r * 2 * row + i] = colors[(r * 2 + 1) * row + i] = r < TakenRings ? taken : empty;
            }
            mesh.colors32 = colors;
            rend.enabled = true;
        }

        // the first circles are the claimed disc, the rest is what is left
        const int TakenRings = 3;

        static float Edge(int r, float claimed, float inner)
        {
            return r <= TakenRings ? claimed * r / TakenRings : Mathf.Lerp(claimed, inner, (r - TakenRings) / (float)(Rings - TakenRings));
        }

        Vector3 Ground(Vector3 p, DestructibleTerrain terrain, float water)
        {
            if (terrain != null) p.y = Mathf.Max(terrain.SampleHeight(p), water);
            p.y += lift;
            return p;
        }
    }
}
