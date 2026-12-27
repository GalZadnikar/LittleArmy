using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>The edge of the storm: a round curtain of light around the circle one can stand in, and a purple veil on the ground outside.</summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class StormWall : MonoBehaviour
    {
        public float height = 5.5f;
        [Tooltip("How far the veil on the ground reaches beyond the edge.")]
        public float veil = 110f;
        const int Segments = 128;
        Mesh mesh;
        float shown = -1f;
        Vector3[] v;
        Vector2[] uv;

        void Awake()
        {
            mesh = new Mesh();
            mesh.name = "Storm";
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            int row = Segments + 1;
            v = new Vector3[row * 4];
            uv = new Vector2[row * 4];
            var tris = new List<int>(Segments * 12);
            for (int i = 0; i < Segments; i++)
            {
                // the curtain
                tris.Add(i); tris.Add(row + i); tris.Add(i + 1);
                tris.Add(i + 1); tris.Add(row + i); tris.Add(row + i + 1);
                // the veil
                int a = row * 2 + i, b = row * 3 + i;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
            }
            Shape(1f);
            mesh.SetTriangles(tris, 0);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        void Shape(float radius)
        {
            shown = radius;
            int row = Segments + 1;
            for (int i = 0; i <= Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float along = a * Mathf.Max(3f, radius);
                v[i] = d * radius + Vector3.down * 1.5f;
                v[row + i] = d * radius + Vector3.up * height;
                v[row * 2 + i] = d * radius + Vector3.up * 0.35f;
                v[row * 3 + i] = d * (radius + veil) + Vector3.up * 0.35f;
                // x = meters along the edge, y = 0 to 1 up the curtain; the veil has 2 and 3
                uv[i] = new Vector2(along, 0f);
                uv[row + i] = new Vector2(along, 1f);
                uv[row * 2 + i] = new Vector2(along, 2f);
                uv[row * 3 + i] = new Vector2(along, 3f);
            }
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3((radius + veil) * 2f, height * 2f + 4f, (radius + veil) * 2f));
        }

        public void Set(Vector3 center, float radius)
        {
            transform.position = new Vector3(center.x, DestructibleTerrain.I != null ? DestructibleTerrain.I.transform.position.y : 0f, center.z);
            if (Mathf.Abs(radius - shown) > 0.02f) Shape(Mathf.Max(0.05f, radius));
        }
    }
}
