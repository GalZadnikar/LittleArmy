using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Builds the stand-in bodies in code. Each one is a single low-poly mesh for the crowd shader: the vertex colour says which
    /// material colour a part gets (red = clothes, green = skin, blue = dark). Faces that look down are left out, nobody sees them.
    /// </summary>
    public class HordeMeshes
    {
        static readonly Color Clothes = new Color(1f, 0f, 0f);
        static readonly Color Skin = new Color(0f, 1f, 0f);
        static readonly Color Dark = new Color(0f, 0f, 1f);

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        public static Mesh Zombie()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(-0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Clothes);
            b.Box(0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Clothes);
            b.Box(0f, 0.52f, 0f, 0.54f, 0.46f, 0.36f, Clothes);
            b.Ball(0f, 0.99f, 0.03f, 0.31f, 7, 5, Skin);
            b.Box(-0.24f, 0.63f, 0.3f, 0.13f, 0.13f, 0.5f, Skin);
            b.Box(0.24f, 0.69f, 0.3f, 0.13f, 0.13f, 0.5f, Skin);
            return b.Finish("Horde Zombie");
        }

        /// <summary>Hands in the air.</summary>
        public static Mesh Civilian()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(-0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Clothes);
            b.Box(0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Clothes);
            b.Box(0f, 0.52f, 0f, 0.5f, 0.46f, 0.34f, Clothes);
            b.Ball(0f, 0.98f, 0f, 0.28f, 7, 5, Skin);
            b.Box(-0.33f, 0.98f, 0f, 0.12f, 0.56f, 0.12f, Skin);
            b.Box(0.33f, 0.98f, 0f, 0.12f, 0.56f, 0.12f, Skin);
            return b.Finish("Horde Civilian");
        }

        /// <summary>Peaked cap and a pistol held in both hands.</summary>
        public static Mesh Policeman()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(-0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Dark);
            b.Box(0.13f, 0.15f, 0f, 0.19f, 0.3f, 0.22f, Dark);
            b.Box(0f, 0.53f, 0f, 0.54f, 0.48f, 0.36f, Clothes);
            b.Ball(0f, 0.98f, 0.02f, 0.27f, 7, 5, Skin);
            b.Box(0f, 1.2f, -0.02f, 0.58f, 0.16f, 0.58f, Clothes);
            b.Box(0f, 1.13f, 0.3f, 0.4f, 0.06f, 0.2f, Dark);
            b.Box(-0.13f, 0.72f, 0.32f, 0.12f, 0.12f, 0.46f, Skin);
            b.Box(0.13f, 0.72f, 0.32f, 0.12f, 0.12f, 0.46f, Skin);
            b.Box(0f, 0.76f, 0.64f, 0.1f, 0.16f, 0.34f, Dark);
            return b.Finish("Horde Policeman");
        }

        /// <summary>Helmet and a rifle, or a fat tube on the shoulder.</summary>
        public static Mesh Soldier(bool bazooka)
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(-0.14f, 0.15f, 0f, 0.2f, 0.3f, 0.24f, Clothes);
            b.Box(0.14f, 0.15f, 0f, 0.2f, 0.3f, 0.24f, Clothes);
            b.Box(0f, 0.54f, 0f, 0.56f, 0.5f, 0.4f, Clothes);
            b.Ball(0f, 1.0f, 0.02f, 0.28f, 7, 5, Skin);
            b.Box(0f, 1.2f, 0f, 0.56f, 0.2f, 0.56f, Clothes);
            if (bazooka) b.Box(0.36f, 0.98f, 0.15f, 0.26f, 0.26f, 1.5f, Dark);
            else b.Box(0.16f, 0.66f, 0.5f, 0.11f, 0.13f, 0.95f, Dark);
            b.Box(-0.2f, 0.64f, 0.26f, 0.13f, 0.13f, 0.42f, Skin);
            return b.Finish(bazooka ? "Horde Bazooka Soldier" : "Horde Gun Soldier");
        }

        /// <summary>Patrol car, nose along +z, 2.1 x 4.8 m. Clothes = body, skin = doors, dark = windows, wheels and the ram.</summary>
        public static Mesh PoliceCar()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(0f, 0.66f, 0f, 2.1f, 0.62f, 4.7f, Clothes);
            b.Box(0f, 1.2f, -0.35f, 1.86f, 0.48f, 2.5f, Dark);
            b.Box(0f, 1.48f, -0.4f, 1.82f, 0.12f, 2.1f, Clothes);
            b.Box(0f, 0.68f, -0.3f, 2.16f, 0.34f, 2.4f, Skin);
            b.Box(0f, 0.98f, 1.45f, 0.5f, 0.05f, 1.5f, Skin);
            b.Box(0f, 0.6f, 2.44f, 2.16f, 0.5f, 0.2f, Dark);
            for (int i = 0; i < 4; i++) b.Box(i % 2 == 0 ? -0.98f : 0.98f, 0.38f, i < 2 ? 1.5f : -1.5f, 0.3f, 0.74f, 0.8f, Dark);
            return b.Finish("Horde Police Car");
        }

        /// <summary>Army truck, nose along +z, 2.5 x 6.6 m. Clothes = cab and bed, skin = canvas, dark = windows, wheels and the ram.</summary>
        public static Mesh Truck()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(0f, 1.05f, 2.1f, 2.4f, 1.1f, 2f, Clothes);
            b.Box(0f, 1.8f, 2f, 2.2f, 0.5f, 1.6f, Dark);
            b.Box(0f, 2.1f, 1.95f, 2.3f, 0.14f, 1.75f, Clothes);
            b.Box(0f, 1.62f, -1.15f, 2.5f, 1.7f, 4.1f, Skin);
            b.Box(0f, 0.68f, -1.1f, 2.54f, 0.34f, 4.3f, Clothes);
            b.Box(0f, 0.78f, 3.22f, 2.6f, 0.8f, 0.24f, Dark);
            for (int i = 0; i < 6; i++) b.Box(i % 2 == 0 ? -1.12f : 1.12f, 0.44f, i < 2 ? 2.1f : (i < 4 ? -1f : -2.3f), 0.36f, 0.88f, 0.95f, Dark);
            return b.Finish("Horde Truck");
        }

        public static Mesh Puff()
        {
            HordeMeshes b = new HordeMeshes();
            b.Ball(0f, 0f, 0f, 0.5f, 6, 4, Clothes);
            return b.Finish("Horde Puff");
        }

        /// <summary>One metre each way, centred, in the first, second or third colour of its material.</summary>
        public static Mesh Cube(int paint)
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(0f, 0f, 0f, 1f, 1f, 1f, Paint(paint));
            return b.Finish("Horde Cube " + paint);
        }

        static Color Paint(int paint)
        {
            return paint == 0 ? Clothes : (paint == 1 ? Skin : Dark);
        }

        /// <summary>
        /// Many turned and stretched cubes in one mesh, for a building nobody has touched yet. Faces that look into the
        /// building are left out.
        /// </summary>
        public static Mesh Merge(string meshName, List<Matrix4x4> cubes, List<int> paint, System.Func<Vector3, bool> hidden)
        {
            HordeMeshes b = new HordeMeshes();
            Vector3[] sides = { Vector3.up, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            for (int i = 0; i < cubes.Count; i++)
            {
                Matrix4x4 m = cubes[i];
                foreach (Vector3 side in sides)
                {
                    Vector3 normal = m.MultiplyVector(side).normalized;
                    Vector3 middle = m.MultiplyPoint3x4(side * 0.5f);
                    if (hidden(middle + normal * 0.15f)) continue;
                    Vector3 u = Mathf.Abs(side.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 v = Mathf.Abs(side.z) > 0.5f ? Vector3.right : Vector3.forward;
                    Vector3 du = m.MultiplyVector(u * 0.5f), dv = m.MultiplyVector(v * 0.5f);
                    Color mask = Paint(paint[i]);
                    int p = b.Add(middle - du - dv, normal, mask), q = b.Add(middle + du - dv, normal, mask);
                    int r = b.Add(middle + du + dv, normal, mask), t = b.Add(middle - du + dv, normal, mask);
                    b.Triangle(p, q, r);
                    b.Triangle(p, r, t);
                }
            }
            return b.Finish(meshName);
        }

        // ------------------------------------------------------------------ flat shapes for the marks on the ground (LittleSoilders/HordeZone)

        /// <summary>A disc with a radius of one metre.</summary>
        public static Mesh Circle(int sides)
        {
            Vector3[] points = new Vector3[sides + 1];
            int[] index = new int[sides * 3];
            for (int i = 0; i < sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                points[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                index[i * 3 + 1] = i + 1;
                index[i * 3 + 2] = (i + 1) % sides + 1;
            }
            return Flat("Horde Circle", points, new Vector2[sides + 1], index);
        }

        /// <summary>A circle line. The shader gives it its width.</summary>
        public static Mesh Ring(int sides)
        {
            Vector3[] points = new Vector3[(sides + 1) * 2];
            Vector2[] uv = new Vector2[points.Length];
            int[] index = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                points[i * 2] = points[i * 2 + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                uv[i * 2] = new Vector2(i / (float)sides, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)sides, 1f);
                if (i == sides) break;
                int k = i * 6, o = i * 2;
                index[k] = o; index[k + 1] = o + 1; index[k + 2] = o + 3;
                index[k + 3] = o; index[k + 4] = o + 3; index[k + 5] = o + 2;
            }
            return Flat("Horde Ring", points, uv, index);
        }

        /// <summary>From -1 to 1 across and from 0 to 1 ahead.</summary>
        public static Mesh Strip()
        {
            Vector3[] points = { new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f) };
            return Flat("Horde Strip", points, new Vector2[4], new[] { 0, 2, 1, 0, 3, 2 });
        }

        static Mesh Flat(string meshName, Vector3[] points, Vector2[] uv, int[] index)
        {
            Mesh mesh = new Mesh { name = meshName, vertices = points, uv = uv, triangles = index };
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>One metre long along +z, centred. Scaled into bullets' tracers and rockets.</summary>
        public static Mesh Bar()
        {
            HordeMeshes b = new HordeMeshes();
            b.Box(0f, 0f, 0f, 1f, 1f, 1f, Clothes);
            return b.Finish("Horde Bar");
        }

        /// <summary>Flat eight-sided disc: the cheap shadow.</summary>
        public static Mesh Disc(float radius)
        {
            HordeMeshes b = new HordeMeshes();
            const int Sides = 8;
            b.Add(Vector3.zero, Vector3.up, Dark);
            for (int i = 0; i < Sides; i++)
            {
                float a = Mathf.PI * 2f * i / Sides;
                b.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius), Vector3.up, Dark);
            }
            for (int i = 0; i < Sides; i++) b.Triangle(0, 1 + i, 1 + (i + 1) % Sides);
            return b.Finish("Horde Blob Shadow");
        }

        // ------------------------------------------------------------------ parts

        int Add(Vector3 position, Vector3 normal, Color mask)
        {
            vertices.Add(position);
            normals.Add(normal);
            colors.Add(mask);
            return vertices.Count - 1;
        }

        /// <summary>Adds the triangle so that its front looks the way its normals point.</summary>
        void Triangle(int a, int b, int c)
        {
            Vector3 face = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            bool front = Vector3.Dot(face, normals[a] + normals[b] + normals[c]) >= 0f;
            triangles.Add(a);
            triangles.Add(front ? b : c);
            triangles.Add(front ? c : b);
        }

        void Box(float x, float y, float z, float sizeX, float sizeY, float sizeZ, Color mask)
        {
            Vector3 centre = new Vector3(x, y, z);
            Vector3 half = new Vector3(sizeX, sizeY, sizeZ) * 0.5f;
            Face(centre, half, Vector3.up, Vector3.right, Vector3.forward, mask);
            Face(centre, half, Vector3.right, Vector3.up, Vector3.forward, mask);
            Face(centre, half, Vector3.left, Vector3.up, Vector3.forward, mask);
            Face(centre, half, Vector3.forward, Vector3.up, Vector3.right, mask);
            Face(centre, half, Vector3.back, Vector3.up, Vector3.right, mask);
        }

        void Face(Vector3 centre, Vector3 half, Vector3 normal, Vector3 u, Vector3 v, Color mask)
        {
            Vector3 o = centre + Vector3.Scale(normal, half);
            Vector3 du = Vector3.Scale(u, half);
            Vector3 dv = Vector3.Scale(v, half);
            int a = Add(o - du - dv, normal, mask);
            int b = Add(o + du - dv, normal, mask);
            int c = Add(o + du + dv, normal, mask);
            int d = Add(o - du + dv, normal, mask);
            Triangle(a, b, c);
            Triangle(a, c, d);
        }

        void Ball(float x, float y, float z, float radius, int around, int rings, Color mask)
        {
            Vector3 centre = new Vector3(x, y, z);
            int top = Add(centre + Vector3.up * radius, Vector3.up, mask);
            int first = vertices.Count;
            for (int r = 1; r < rings; r++)
            {
                float a = Mathf.PI * r / rings;
                for (int i = 0; i < around; i++)
                {
                    float t = Mathf.PI * 2f * i / around;
                    Vector3 n = new Vector3(Mathf.Sin(a) * Mathf.Cos(t), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(t));
                    Add(centre + n * radius, n, mask);
                }
            }
            int bottom = Add(centre - Vector3.up * radius, Vector3.down, mask);
            for (int i = 0; i < around; i++)
            {
                int next = (i + 1) % around;
                Triangle(top, first + i, first + next);
                for (int r = 0; r < rings - 2; r++)
                {
                    int p = first + r * around;
                    Triangle(p + i, p + next, p + around + next);
                    Triangle(p + i, p + around + next, p + around + i);
                }
                int l = first + (rings - 2) * around;
                Triangle(l + i, l + next, bottom);
            }
        }

        Mesh Finish(string meshName)
        {
            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
