using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// Makes a whole house as one mesh for the LittleSoilders/HordeHouse shader. Walls, windows, doors and roofs are cut out of the
    /// picture of the Toony Tiny City demo, everything plain gets the colour of its corners. It is exactly as big as the building
    /// it stands for. The side that looks north has no windows, the camera never sees it.
    /// </summary>
    public class HordeHouseMesh
    {
        // where things are in the picture: x, y, width and height, from its lower left corner
        static readonly Rect RedBrick = new Rect(0.004f, 0.276f, 0.242f, 0.245f);
        static readonly Rect PaleBrick = new Rect(0.253f, 0.324f, 0.216f, 0.194f);
        static readonly Rect Sandstone = new Rect(0.23f, 0.53f, 0.159f, 0.159f);
        static readonly Rect GreyStone = new Rect(0.004f, 0.754f, 0.242f, 0.242f);
        static readonly Rect FlatRoof = new Rect(0.638f, 0.717f, 0.122f, 0.114f);
        static readonly Rect DarkWindow = new Rect(0.631f, 0.002f, 0.042f, 0.078f);
        static readonly Rect LitWindow = new Rect(0.387f, 0.004f, 0.036f, 0.057f);
        static readonly Rect ShopWindow = new Rect(0.773f, 0.003f, 0.123f, 0.078f);
        static readonly Rect Door = new Rect(0.886f, 0.09f, 0.044f, 0.092f);
        static readonly Rect Plain = new Rect(0.93f, 0.39f, 0f, 0f); // white

        static readonly Color Brown = new Color(0.36f, 0.22f, 0.17f), Dark = new Color(0.2f, 0.2f, 0.25f), Grey = new Color(0.5f, 0.5f, 0.53f), Cream = new Color(0.72f, 0.68f, 0.58f);

        /// <summary>One wall seen from outside: its lower left corner, the way to the right, the way out.</summary>
        struct Side
        {
            public Vector3 origin, right, normal;
            public float length;
        }

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        /// <summary>What flies around when it breaks is in these colours.</summary>
        public Color wall, roof;
        public Mesh mesh;

        public static HordeHouseMesh Build(HordeBuilding b)
        {
            HordeHouseMesh h = new HordeHouseMesh();
            Vector3 at = b.transform.position;
            h.Make(b, new System.Random(Mathf.RoundToInt(at.x * 7f + at.z * 13f) + 1000));
            h.mesh = new Mesh { name = b.title + " Whole" };
            h.mesh.SetVertices(h.vertices);
            h.mesh.SetNormals(h.normals);
            h.mesh.SetUVs(0, h.uvs);
            h.mesh.SetColors(h.colors);
            h.mesh.SetTriangles(h.triangles, 0);
            h.mesh.RecalculateBounds();
            h.mesh.UploadMeshData(true);
            return h;
        }

        void Make(HordeBuilding b, System.Random random)
        {
            float w = b.size.x, high = b.size.y, d = b.size.z, floor = high / b.floors;
            bool pointed = b.roofRise > 0f, shop = b.title == "SHOP", police = b.title == "POLICE", tower = b.goal || b.title == "TOWER";

            // what it is built of
            Rect stone = PaleBrick;
            Color tint = Color.white, trim = Brown, band = Brown;
            float lit = 0.35f;
            int kind = random.Next(3);
            if (pointed) stone = kind == 0 ? Sandstone : (kind == 1 ? PaleBrick : RedBrick);
            else if (shop) stone = Sandstone;
            else if (police)
            {
                stone = GreyStone;
                tint = new Color(0.62f, 0.72f, 1f);
                trim = Dark;
                band = new Color(0.1f, 0.24f, 0.8f);
                lit = 0.5f;
            }
            else if (tower)
            {
                tint = new Color(0.62f, 0.68f, 0.95f);
                trim = band = Dark;
                lit = 0.6f;
            }
            else if (b.title == "OFFICE")
            {
                stone = GreyStone;
                trim = band = Cream;
                lit = 0.45f;
            }
            else if (kind == 0)
            {
                stone = RedBrick;
                trim = band = Cream;
            }
            wall = Seen(stone) * tint * 1.5f;
            roof = pointed ? b.roof : trim * 1.3f;

            Side[] sides =
            {
                new Side { origin = new Vector3(-w, 0f, -d) * 0.5f, right = Vector3.right, normal = Vector3.back, length = w },
                new Side { origin = new Vector3(w, 0f, -d) * 0.5f, right = Vector3.forward, normal = Vector3.right, length = d },
                new Side { origin = new Vector3(-w, 0f, d) * 0.5f, right = Vector3.back, normal = Vector3.left, length = d },
                new Side { origin = new Vector3(w, 0f, d) * 0.5f, right = Vector3.left, normal = Vector3.forward, length = w },
            };
            for (int i = 0; i < 4; i++)
            {
                Side s = sides[i];
                Wall(s, 0f, high, stone, tint);
                Block(s, -0.1f, s.length + 0.1f, 0f, 0.45f, 0.1f, Dark);
                for (int f = 1; f < b.floors; f++) Block(s, -0.08f, s.length + 0.08f, f * floor - 0.09f, f * floor + 0.09f, 0.08f, band);
                if (!pointed) Block(s, -0.16f, s.length + 0.16f, high - 0.34f, high - 0.02f, 0.16f, trim);
                if (i == 3) continue;

                int across = Mathf.Max(2, Mathf.RoundToInt(s.length / 2.9f));
                for (int f = 0; f < b.floors; f++)
                {
                    if (f == 0 && i == 0 && shop)
                    {
                        Shop(s, floor);
                        continue;
                    }
                    for (int k = 0; k < across; k++)
                    {
                        float x = s.length * (k + 0.5f) / across;
                        if (f == 0 && i == 0 && Mathf.Abs(x - s.length * 0.5f) < 1.5f) continue; // the door
                        Window(s, x, f * floor + floor * 0.3f, pointed ? 1.3f : 1.2f, floor * 0.5f, random.NextDouble() < lit, trim, b.floors < 5);
                    }
                }
                if (i == 0 && !shop) Entrance(s, floor, trim, police);
            }

            if (pointed) Pointed(w, high, d, b.roofRise, b.roof, stone, tint);
            else
            {
                Flat(w, high, d);
                // the rim
                float x = w * 0.5f, z = d * 0.5f, low = high - 0.02f, top = high + 0.42f;
                Bar(new Vector3(-x - 0.26f, low, -z - 0.26f), new Vector3(x + 0.26f, top, -z + 0.2f), trim);
                Bar(new Vector3(-x - 0.26f, low, z - 0.2f), new Vector3(x + 0.26f, top, z + 0.26f), trim);
                Bar(new Vector3(-x - 0.26f, low, -z + 0.2f), new Vector3(-x + 0.2f, top, z - 0.2f), trim);
                Bar(new Vector3(x - 0.2f, low, -z + 0.2f), new Vector3(x + 0.26f, top, z - 0.2f), trim);
                OnTheRoof(b, x, high, z, tower, police);
            }
        }

        /// <summary>The colour that part of the picture has on average.</summary>
        static Color Seen(Rect stone)
        {
            if (stone == RedBrick) return new Color(0.46f, 0.27f, 0.21f);
            if (stone == PaleBrick) return new Color(0.42f, 0.33f, 0.32f);
            return stone == Sandstone ? new Color(0.5f, 0.43f, 0.31f) : new Color(0.47f, 0.44f, 0.36f);
        }

        // ------------------------------------------------------------------ parts of a house

        void Wall(Side s, float y0, float y1, Rect stone, Color tint)
        {
            int across = Mathf.Max(1, Mathf.RoundToInt(s.length / 3f)), up = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 2.1f));
            for (int i = 0; i < across; i++)
            {
                for (int k = 0; k < up; k++) Patch(s, s.length * i / across, s.length * (i + 1) / across, Mathf.Lerp(y0, y1, k / (float)up), Mathf.Lerp(y0, y1, (k + 1f) / up), 0f, stone, tint, 0f);
            }
        }

        void Window(Side s, float x, float y, float wide, float tall, bool lit, Color trim, bool frame)
        {
            float half = wide * 0.5f;
            Patch(s, x - half, x + half, y, y + tall, 0.05f, lit ? LitWindow : DarkWindow, Color.white, lit ? 1f : 0f);
            Block(s, x - half - 0.2f, x + half + 0.2f, y + tall, y + tall + 0.22f, 0.24f, trim);
            Block(s, x - half - 0.14f, x + half + 0.14f, y - 0.14f, y, 0.2f, trim);
            if (!frame) return;
            Block(s, x - half - 0.12f, x - half, y, y + tall, 0.12f, trim);
            Block(s, x + half, x + half + 0.12f, y, y + tall, 0.12f, trim);
        }

        void Entrance(Side s, float floor, Color trim, bool police)
        {
            float x = s.length * 0.5f, tall = Mathf.Min(2.5f, floor * 0.76f);
            Patch(s, x - 0.75f, x + 0.75f, 0.2f, 0.2f + tall, 0.06f, Door, Color.white, 0f);
            Block(s, x - 1.05f, x + 1.05f, 0.2f + tall, 0.45f + tall, 0.5f, trim);
            Block(s, x - 0.95f, x - 0.75f, 0f, 0.2f + tall, 0.2f, trim);
            Block(s, x + 0.75f, x + 0.95f, 0f, 0.2f + tall, 0.2f, trim);
            Block(s, x - 1.1f, x + 1.1f, 0f, 0.2f, 0.8f, Grey);
            if (police) Block(s, x - 0.3f, x + 0.3f, 0.5f + tall, 0.95f + tall, 0.4f, new Color(0.25f, 0.5f, 1f), 1f);
        }

        /// <summary>Big windows with striped awnings all along.</summary>
        void Shop(Side s, float floor)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(s.length / 5f));
            Color red = new Color(0.7f, 0.16f, 0.18f), white = new Color(0.86f, 0.84f, 0.8f);
            for (int i = 0; i < n; i++)
            {
                float x = s.length * (i + 0.5f) / n, y = floor * 0.74f, half = Mathf.Min(2.1f, s.length / n * 0.44f);
                if (i == n / 2 && n % 2 == 1) Patch(s, x - 0.8f, x + 0.8f, 0.1f, 2.5f, 0.05f, Door, Color.white, 0f);
                else Patch(s, x - half + 0.2f, x + half - 0.2f, 0.7f, 2.6f, 0.05f, i % 2 == 0 ? ShopWindow : LitWindow, Color.white, i % 2 == 0 ? 0.25f : 0.9f);
                const int Stripes = 8;
                Vector3 up = Vector3.up * y, outward = s.normal * 1.35f + Vector3.up * (y - 0.75f), lip = Vector3.down * 0.3f;
                for (int k = 0; k < Stripes; k++)
                {
                    Vector3 l = s.origin + s.right * Mathf.Lerp(x - half, x + half, k / (float)Stripes), r = s.origin + s.right * Mathf.Lerp(x - half, x + half, (k + 1f) / Stripes);
                    Color c = k % 2 == 0 ? red : white;
                    Quad(l + outward, r + outward, r + up, l + up, Plain, c, 0f);
                    Quad(l + outward + lip, r + outward + lip, r + outward, l + outward, Plain, c * 0.9f, 0f);
                }
            }
        }

        void Flat(float w, float high, float d)
        {
            int nx = Mathf.Max(1, Mathf.RoundToInt(w / 4f)), nz = Mathf.Max(1, Mathf.RoundToInt(d / 4f));
            Color c = new Color(0.8f, 0.82f, 0.9f);
            for (int i = 0; i < nx; i++)
            {
                for (int k = 0; k < nz; k++)
                {
                    float x0 = w * (i / (float)nx - 0.5f), x1 = w * ((i + 1f) / nx - 0.5f), z0 = d * (k / (float)nz - 0.5f), z1 = d * ((k + 1f) / nz - 0.5f);
                    Quad(new Vector3(x0, high, z0), new Vector3(x1, high, z0), new Vector3(x1, high, z1), new Vector3(x0, high, z1), FlatRoof, c, 0f);
                }
            }
        }

        /// <summary>Only near the edges, there the crowd on the roof is thinnest.</summary>
        void OnTheRoof(HordeBuilding b, float x, float high, float z, bool tower, bool police)
        {
            Bar(new Vector3(x - 2.6f, high, z - 1.7f), new Vector3(x - 1f, high + 0.9f, z - 0.7f), Grey);
            Bar(new Vector3(x - 2.4f, high + 0.9f, z - 1.55f), new Vector3(x - 1.2f, high + 1f, z - 0.85f), Dark);
            if (tower)
            {
                Bar(new Vector3(-x + 1.1f, high, z - 1.4f), new Vector3(-x + 1.3f, high + 4.2f, z - 1.2f), Dark);
                Bar(new Vector3(-x + 1f, high + 4.2f, z - 1.5f), new Vector3(-x + 1.4f, high + 4.55f, z - 1.1f), new Color(1f, 0.2f, 0.14f), 1f);
            }
            else if (!police && b.floors > 2) Tank(new Vector3(-x + 2f, high, z - 2f));
        }

        void Tank(Vector3 at)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 leg = at + new Vector3(i % 2 == 0 ? -0.75f : 0.75f, 0f, i < 2 ? -0.75f : 0.75f);
                Bar(leg + new Vector3(-0.09f, 0f, -0.09f), leg + new Vector3(0.09f, 1.1f, 0.09f), Dark);
            }
            const int Around = 9;
            const float Wide = 1.15f, Low = 1.1f, Tall = 1.9f, Tip = 0.75f;
            Color tin = new Color(0.6f, 0.62f, 0.64f), lid = new Color(0.32f, 0.37f, 0.46f);
            for (int i = 0; i < Around; i++)
            {
                float a = Mathf.PI * 2f * i / Around, c = Mathf.PI * 2f * (i + 1) / Around;
                Vector3 p = at + new Vector3(Mathf.Sin(a) * Wide, Low, Mathf.Cos(a) * Wide), q = at + new Vector3(Mathf.Sin(c) * Wide, Low, Mathf.Cos(c) * Wide);
                Quad(q, p, p + Vector3.up * Tall, q + Vector3.up * Tall, Plain, i % 2 == 0 ? tin : tin * 0.88f, 0f);
                Vector3 tip = at + Vector3.up * (Low + Tall + Tip);
                Quad(q + Vector3.up * Tall, p + Vector3.up * Tall, tip, tip, Plain, lid, 0f);
            }
        }

        /// <summary>Two slopes with the ridge along x, the pointed walls under them, and a chimney.</summary>
        void Pointed(float w, float high, float d, float rise, Color colour, Rect stone, Color tint)
        {
            const float Over = 0.3f, Thick = 0.16f;
            float half = d * 0.5f, steep = rise / half, out_ = half + Over, low = high - Over * steep, x0 = -w * 0.5f - Over, length = w + Over * 2f;
            bool red = colour.r > colour.b;
            Rect tiles = red ? RedBrick : GreyStone;
            Color roofTint = red ? new Color(1f, 0.86f, 0.8f) : new Color(0.5f, 0.56f, 0.82f), edge = red ? Brown : Dark;
            int across = Mathf.Max(2, Mathf.RoundToInt(length / 2.6f)), up = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(out_ * out_ + rise * rise) / 1.8f));
            for (int side = -1; side <= 1; side += 2)
            {
                System.Func<float, float, Vector3> at = (x, t) => new Vector3(x, Mathf.Lerp(low, high + rise, t) + 0.05f, side * Mathf.Lerp(out_, 0f, t));
                for (int i = 0; i < across; i++)
                {
                    float l = x0 + length * i / across, r = x0 + length * (i + 1) / across;
                    if (side > 0)
                    {
                        float t = l;
                        l = r;
                        r = t;
                    }
                    for (int k = 0; k < up; k++) Quad(at(l, k / (float)up), at(r, k / (float)up), at(r, (k + 1f) / up), at(l, (k + 1f) / up), tiles, roofTint * (k % 2 == 0 ? 1f : 0.93f), 0f);
                    Quad(at(l, 0f) + Vector3.down * Thick, at(r, 0f) + Vector3.down * Thick, at(r, 0f), at(l, 0f), Plain, edge, 0f);
                }
                // the sides of the roof
                Vector3 drop = Vector3.down * Thick;
                Quad(at(x0, side < 0 ? 1f : 0f) + drop, at(x0, side < 0 ? 0f : 1f) + drop, at(x0, side < 0 ? 0f : 1f), at(x0, side < 0 ? 1f : 0f), Plain, edge, 0f);
                Quad(at(-x0, side < 0 ? 0f : 1f) + drop, at(-x0, side < 0 ? 1f : 0f) + drop, at(-x0, side < 0 ? 1f : 0f), at(-x0, side < 0 ? 0f : 1f), Plain, edge, 0f);

                // the pointed wall at this end
                const int Parts = 4;
                float x = side * w * 0.5f;
                for (int k = 0; k < Parts; k++)
                {
                    float z0 = -side * half + side * d * k / Parts, z1 = -side * half + side * d * (k + 1) / Parts;
                    float h0 = rise * (1f - Mathf.Abs(z0) / half), h1 = rise * (1f - Mathf.Abs(z1) / half);
                    Vector3 a = new Vector3(x, high, z0), b = new Vector3(x, high, z1);
                    Quad(a, b, b + Vector3.up * h1, a + Vector3.up * h0, new Rect(stone.x, stone.y, stone.width, stone.height * 0.9f), tint, 0f);
                }
            }
            Vector3 foot = new Vector3(w * 0.24f, high + rise * 0.3f, d * 0.16f);
            Bar(foot + new Vector3(-0.45f, 0f, -0.45f), foot + new Vector3(0.45f, rise * 0.7f + 0.9f, 0.45f), new Color(0.5f, 0.3f, 0.26f));
            Bar(foot + new Vector3(-0.55f, rise * 0.7f + 0.9f, -0.55f), foot + new Vector3(0.55f, rise * 0.7f + 1.1f, 0.55f), Dark);
        }

        // ------------------------------------------------------------------ simple shapes

        /// <summary>A flat piece of the picture on this wall, or a little in front of it.</summary>
        void Patch(Side s, float x0, float x1, float y0, float y1, float before, Rect picture, Color tint, float glow)
        {
            Vector3 o = s.origin + s.normal * before;
            Quad(o + s.right * x0 + Vector3.up * y0, o + s.right * x1 + Vector3.up * y0, o + s.right * x1 + Vector3.up * y1, o + s.right * x0 + Vector3.up * y1, picture, tint, glow);
        }

        /// <summary>A plain box that sticks out of this wall: front, top and both ends.</summary>
        void Block(Side s, float x0, float x1, float y0, float y1, float out_, Color c, float glow = 0f)
        {
            Vector3 a = s.origin + s.right * x0 + Vector3.up * y0, b = s.origin + s.right * x1 + Vector3.up * y0, up = Vector3.up * (y1 - y0), n = s.normal * out_;
            Quad(a + n, b + n, b + n + up, a + n + up, Plain, c, glow);
            Quad(a + n + up, b + n + up, b + up, a + up, Plain, c * 1.12f, glow);
            Quad(a, a + n, a + n + up, a + up, Plain, c, glow);
            Quad(b + n, b, b + up, b + n + up, Plain, c, glow);
        }

        /// <summary>A plain box without a bottom.</summary>
        void Bar(Vector3 low, Vector3 top, Color c, float glow = 0f)
        {
            Vector3 a = low, b = new Vector3(top.x, low.y, low.z), e = new Vector3(top.x, low.y, top.z), f = new Vector3(low.x, low.y, top.z), up = Vector3.up * (top.y - low.y);
            Quad(a, b, b + up, a + up, Plain, c, glow);
            Quad(b, e, e + up, b + up, Plain, c, glow);
            Quad(e, f, f + up, e + up, Plain, c, glow);
            Quad(f, a, a + up, f + up, Plain, c, glow);
            Quad(a + up, b + up, e + up, f + up, Plain, c, glow);
        }

        /// <summary>Lower left, lower right, upper right, upper left, as seen from the front.</summary>
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect picture, Color tint, float glow)
        {
            Vector3 normal = Vector3.Cross(d - a, c - a);
            if (normal.sqrMagnitude < 1e-8f) normal = Vector3.Cross(c - a, b - a);
            normal.Normalize();
            Color colour = tint.linear;
            if (picture.width <= 0f && glow <= 0f) colour *= 0.6f; // the picture is darker than plain colours, the material makes up for it
            colour.a = glow;
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            uvs.Add(new Vector2(picture.xMin, picture.yMin));
            uvs.Add(new Vector2(picture.xMax, picture.yMin));
            uvs.Add(new Vector2(picture.xMax, picture.yMax));
            uvs.Add(new Vector2(picture.xMin, picture.yMax));
            for (int i = 0; i < 4; i++)
            {
                normals.Add(normal);
                colors.Add(colour);
            }
            triangles.Add(first);
            triangles.Add(first + 3);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 1);
        }

        // ------------------------------------------------------------------ what is left of it

        /// <summary>A heap of rubble for the crowd shader, low enough to walk over: broken walls along the edge, slabs in the middle.</summary>
        public static Mesh Ruins(Vector3 size, System.Random random)
        {
            List<Matrix4x4> boxes = new List<Matrix4x4>();
            List<int> paint = new List<int>();
            System.Func<float, float, float> any = (a, b) => a + (b - a) * (float)random.NextDouble();
            float x = size.x * 0.5f, z = size.z * 0.5f;
            for (int side = 0; side < 4; side++)
            {
                bool wide = side < 2;
                float half = wide ? x : z, sign = side % 2 == 0 ? -1f : 1f;
                for (float at = -half + 0.7f; at < half - 0.6f; at += any(1.3f, 2.4f))
                {
                    float tall = Mathf.Min(any(0.15f, 0.7f), any(0.15f, 0.7f));
                    Vector3 place = wide ? new Vector3(at, tall * 0.42f, sign * (z - 0.15f)) : new Vector3(sign * (x - 0.15f), tall * 0.42f, at);
                    boxes.Add(Matrix4x4.TRS(place, Quaternion.Euler(any(-7f, 7f), (wide ? 0f : 90f) + any(-6f, 6f), any(-7f, 7f)), new Vector3(any(1f, 1.9f), tall, 0.3f)));
                    paint.Add(0);
                }
            }
            int slabs = Mathf.Clamp(Mathf.RoundToInt(size.x * size.z / 2.4f), 14, 90);
            for (int i = 0; i < slabs; i++)
            {
                // more of it towards the edge
                float r = Mathf.Sqrt(any(0.05f, 1.15f)), a = any(0f, 6.283f);
                float big = any(0.45f, 1.35f);
                boxes.Add(Matrix4x4.TRS(new Vector3(Mathf.Cos(a) * r * x, any(0.02f, 0.12f), Mathf.Sin(a) * r * z), Quaternion.Euler(any(-13f, 13f), any(0f, 360f), any(-13f, 13f)), new Vector3(big, any(0.14f, 0.3f), big * any(0.5f, 0.9f))));
                paint.Add(random.NextDouble() < 0.7 ? 0 : (random.NextDouble() < 0.25 ? 1 : 2));
            }
            return HordeMeshes.Merge("Ruins", boxes, paint, v => v.y < 0f);
        }
    }
}
