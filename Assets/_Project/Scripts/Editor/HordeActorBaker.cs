using System.Collections.Generic;
using System.IO;
using DawnOfPlay.LittleSoilders.Horde;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>
    /// Turns the Toony Tiny characters into figures for the crowd: one mesh, one material, and every move written into two pictures
    /// (see <see cref="HordeActor"/>). Tools > Zombie Horde > Bake Characters. Run it again after a change here or in the models; the
    /// scenes keep their links. Another character: one more line in <see cref="BakeAll"/>.
    /// </summary>
    public static class HordeActorBaker
    {
        public const string Folder = "Assets/_Project/Art/Horde/Characters";
        const string ZombiePicture = "Assets/_Project/Art/Textures/Horde/T_Horde_Zombie.png";
        const string Demo = "Assets/ToonyTinyPeople/TT_demo/";
        const string Army = "Assets/ToonyTinyPeople/TT_Soldiers/";
        const string DemoPicture = Demo + "models/Materials/TT_demo_texture.tga";

        /// <summary>The models are 1.6 m high, the horde is made for 1.4 m.</summary>
        const float Scale = 0.86f;
        /// <summary>Moments per second that are written down: idle, walk, run, act, fall. What is between them is mixed.</summary>
        static readonly float[] Rate = { 6f, 24f, 30f, 20f, 14f };

        enum Paint { None, First, Second, Skin }

        class Cast
        {
            public string name, prefab, picture, weapon;
            /// <summary>Idle, walk, run, act, fall.</summary>
            public string[] moves;
            /// <summary>Degrees the head is turned up. We look down on them, so this is what makes the faces visible.</summary>
            public float headUp;
            public bool armed;
            /// <summary>Colour in the picture, height in the model, is it the head: what may be painted there?</summary>
            public System.Func<Color, float, bool, Paint> paint;
        }

        class Shape
        {
            public Vector3[] vertices, normals;
            public Vector2[] uv;
            public int[] index;
        }

        [MenuItem("Tools/Zombie Horde/Bake Characters")]
        public static void BakeAll()
        {
            string z = Demo + "animation/zombie/", m = Demo + "animation/male/", f = Demo + "animation/female/", s = Army + "animation/", w = Army + "animation/weapon/", l = Army + "animation/rocketlauncher/";
            string[] zombie = { z + "Z_idle_A", z + "Z_walk", z + "Z_run", z + "Z_attack_A", z + "Z_death_A" };
            string[] man = { m + "m_idle_A", m + "m_walk", s + "m_panic_run", m + "m_idle_A", m + "m_death_A" };
            string[] woman = { f + "f_idle_A", f + "f_walk", s + "m_panic_run", f + "f_idle_A", f + "f_death_A" };
            string[] pistol = { m + "m_pistol_idle_A", w + "m_pistol_walk", m + "m_pistol_run", m + "m_pistol_shoot", m + "m_death_A" };
            string[] rifle = { w + "m_weapon_idle_A", w + "m_weapon_walk", w + "m_weapon_run", w + "m_weapon_shoot", w + "m_weapon_death_A" };
            string[] launcher = { l + "m_launcher_idle_A", l + "m_launcher_walk", l + "m_launcher_run", l + "m_launcher_shoot", l + "m_launcher_death_A" };
            string soldier = Army + "prefabs/TTS_Camo_Digital_Desert/TTS_Camo_DigiDesert_Soldier.prefab";
            Recolour();

            List<Cast> all = new List<Cast>
            {
                new Cast { name = "Zombie", prefab = Demo + "prefabs/TT_demo_zombie.prefab", picture = ZombiePicture, moves = zombie, headUp = 33f, paint = ZombiePaint },
                new Cast { name = "Zombie Police", prefab = Demo + "prefabs/TT_demo_police.prefab", moves = zombie, headUp = 33f, paint = UniformPaint },
                new Cast { name = "Zombie Soldier", prefab = soldier, moves = zombie, headUp = 33f, paint = SkinOnly },
                new Cast { name = "Citizen A", prefab = Demo + "prefabs/TT_demo_male_A.prefab", moves = man, headUp = 14f, paint = (c, h, head) => PeoplePaint(c, h, head, 0.5f) },
                new Cast { name = "Citizen B", prefab = Demo + "prefabs/TT_demo_male_B.prefab", moves = man, headUp = 14f, paint = (c, h, head) => PeoplePaint(c, h, head, 0.5f) },
                new Cast { name = "Citizen C", prefab = Demo + "prefabs/TT_demo_female.prefab", moves = woman, headUp = 14f, paint = (c, h, head) => PeoplePaint(c, h, head, 0.25f) },
                new Cast { name = "Policeman", prefab = Demo + "prefabs/TT_demo_police.prefab", moves = pistol, headUp = 14f, armed = true, paint = UniformPaint },
                new Cast { name = "Soldier Rifle", prefab = soldier, moves = rifle, headUp = 12f, armed = true, paint = SkinOnly },
                new Cast { name = "Soldier Bazooka", prefab = soldier, moves = launcher, headUp = 12f, armed = true, weapon = Army + "model/weapons/big_weapons/w_rpg.FBX", paint = SkinOnly },
            };
            EnsureFolder(Folder);
            string done = "";
            foreach (Cast c in all) done += Bake(c) + "\n";
            AssetDatabase.SaveAssets();
            Debug.Log("Characters baked:\n" + done);
        }

        public static HordeActor Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<HordeActor>(Folder + "/" + name + ".asset");
        }

        // ------------------------------------------------------------------ what may be painted

        static bool IsSkin(Color c)
        {
            return c.r > 0.6f && c.r - c.b > 0.25f;
        }

        static Paint ZombiePaint(Color c, float height, bool head)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            if (h > 0.1f && h < 0.22f && s > 0.25f && v > 0.25f) return Paint.Skin;
            if (head) return v < 0.3f && s < 0.35f ? Paint.Second : Paint.None;
            return v > 0.5f && s < 0.4f && height > 0.45f ? Paint.First : Paint.None;
        }

        static Paint PeoplePaint(Color c, float height, bool head, float waist)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            if (IsSkin(c)) return Paint.Skin;
            if (head) return height > 1.4f && v > 0.5f && s < 0.3f ? Paint.First : (height > 1.2f ? Paint.Second : Paint.None);
            return height > waist ? Paint.First : Paint.None;
        }

        static Paint UniformPaint(Color c, float height, bool head)
        {
            if (IsSkin(c)) return Paint.Skin;
            if (head) return height > 1.33f ? Paint.First : Paint.None;
            return height > 0.5f ? Paint.First : (height > 0.1f ? Paint.Second : Paint.None);
        }

        static Paint SkinOnly(Color c, float height, bool head)
        {
            return head && c.r > 0.55f && c.r - c.b > 0.3f ? Paint.Skin : Paint.None;
        }

        /// <summary>The zombie's part of the picture in brighter colours: green skin, green head, light shirt. The eyes stay as they are.</summary>
        static void Recolour()
        {
            Texture2D from = Readable(AssetDatabase.LoadAssetAtPath<Texture2D>(DemoPicture));
            int size = from.width;
            Color[] px = from.GetPixels();
            Color skin = new Color(0.47f, 0.86f, 0.36f);
            for (int y = (int)(size * 0.683f); y < size; y++)
            {
                for (int x = (int)(size * 0.3125f); x < size * 0.622f; x++)
                {
                    Color c = px[y * size + x], n = c;
                    float h, s, v;
                    Color.RGBToHSV(c, out h, out s, out v);
                    bool head = y > size * 0.81f;
                    if (h > 0.1f && h < 0.22f && s > 0.25f && v > 0.25f && !(head && v > 0.8f)) n = skin * (v / 0.54f);
                    else if (head && s < 0.3f && v < 0.3f && v > 0.12f) n = skin * 0.7f;
                    else if (!head && s < 0.35f && v > 0.6f) n = new Color(0.8f, 0.8f, 0.78f) * (v / 0.75f);
                    else if (!head && v < 0.4f) n = c * 1.5f;
                    n.a = 1f;
                    px[y * size + x] = n;
                }
            }
            from.SetPixels(px);
            File.WriteAllBytes(ZombiePicture, from.EncodeToPNG());
            Object.DestroyImmediate(from);
            AssetDatabase.ImportAsset(ZombiePicture);
        }

        // ------------------------------------------------------------------ baking

        static string Bake(Cast c)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c.prefab);
            if (prefab == null) return c.name + ": model not found, " + c.prefab;
            GameObject go = Object.Instantiate(prefab);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            PlayableGraph graph = PlayableGraph.Create("Bake " + c.name);
            Texture2D colours = null;
            try
            {
                List<Renderer> parts = new List<Renderer>();
                List<Shape> shapes = new List<Shape>();
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                {
                    bool held = r.name.StartsWith("w_");
                    if (held && !c.armed) continue;
                    MeshFilter filter = r.GetComponent<MeshFilter>();
                    if (held && c.weapon != null && filter != null) filter.sharedMesh = AssetDatabase.LoadAssetAtPath<GameObject>(c.weapon).GetComponentInChildren<MeshFilter>().sharedMesh;
                    SkinnedMeshRenderer skinned = r as SkinnedMeshRenderer;
                    Mesh mesh = skinned != null ? skinned.sharedMesh : (filter != null ? filter.sharedMesh : null);
                    if (mesh == null) continue;
                    parts.Add(r);
                    shapes.Add(Read(mesh));
                }

                Animator animator = go.GetComponentInChildren<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Out", animator);

                // every move, moment by moment
                List<Vector3[]> places = new List<Vector3[]>(), normals = new List<Vector3[]>();
                HordeActor.Move[] moves = new HordeActor.Move[c.moves.Length];
                for (int k = 0; k < moves.Length; k++)
                {
                    AnimationClip clip = ClipAt(c.moves[k]);
                    if (clip == null) return c.name + ": move not found, " + c.moves[k];
                    bool loops = k != (int)HordeMove.Fall;
                    int n = Mathf.Max(3, Mathf.CeilToInt(clip.length * Rate[k])), rows = loops ? n + 1 : n; // a loop ends with its first moment again
                    moves[k] = new HordeActor.Move { clip = clip.name, first = places.Count, rows = rows, seconds = clip.length };
                    AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, clip);
                    playable.SetApplyFootIK(false);
                    output.SetSourcePlayable(playable);
                    playable.SetTime(0.01); // the first answer after a change still has the hips on the ground
                    graph.Evaluate();
                    for (int i = 0; i < rows; i++)
                    {
                        playable.SetTime(loops ? clip.length * (i % n) / n : clip.length * i / (n - 1f));
                        graph.Evaluate();
                        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        Vector3[] at, up;
                        Pose(parts, shapes, k == (int)HordeMove.Fall ? 0f : c.headUp, out at, out up);
                        places.Add(at);
                        normals.Add(up);
                    }
                    playable.Destroy();
                }

                string picture = c.picture != null ? c.picture : AssetDatabase.GetAssetPath(Picture(parts[0].sharedMaterial));
                string original = c.picture != null ? DemoPicture : picture;
                colours = Readable(AssetDatabase.LoadAssetAtPath<Texture2D>(original));
                Texture2D shown = c.picture != null ? Readable(AssetDatabase.LoadAssetAtPath<Texture2D>(picture)) : colours;
                Mesh body = Body(c, parts, shapes, places[0], normals[0], colours, shown);
                if (shown != colours) Object.DestroyImmediate(shown);
                return Save(c, body, shapes, places, normals, moves, AssetDatabase.LoadAssetAtPath<Texture2D>(picture));
            }
            finally
            {
                graph.Destroy();
                if (colours != null) Object.DestroyImmediate(colours);
                Object.DestroyImmediate(go);
            }
        }

        static bool IsHead(Renderer r)
        {
            return r.name.ToLowerInvariant().Contains("head");
        }

        /// <summary>Where all corners of all parts are right now.</summary>
        static void Pose(List<Renderer> parts, List<Shape> shapes, float headUp, out Vector3[] at, out Vector3[] up)
        {
            List<Vector3> places = new List<Vector3>(), normals = new List<Vector3>();
            Mesh baked = new Mesh();
            for (int p = 0; p < parts.Count; p++)
            {
                SkinnedMeshRenderer skinned = parts[p] as SkinnedMeshRenderer;
                Vector3[] v = shapes[p].vertices, n = shapes[p].normals;
                Matrix4x4 to = parts[p].transform.localToWorldMatrix;
                if (skinned != null)
                {
                    skinned.BakeMesh(baked, true);
                    v = baked.vertices;
                    n = baked.normals;
                }
                else if (IsHead(parts[p]) && headUp != 0f)
                {
                    Vector3 neck = parts[p].transform.position;
                    to = Matrix4x4.Translate(neck) * Matrix4x4.Rotate(Quaternion.AngleAxis(-headUp, Vector3.right)) * Matrix4x4.Translate(-neck) * to;
                }
                for (int i = 0; i < v.Length; i++)
                {
                    places.Add(to.MultiplyPoint3x4(v[i]) * Scale);
                    normals.Add(to.MultiplyVector(n[i]).normalized);
                }
            }
            Object.DestroyImmediate(baked);
            at = places.ToArray();
            up = normals.ToArray();
        }

        /// <summary>All parts in one mesh, with what may be painted in the vertex colour and the column in the pictures in uv1.</summary>
        static Mesh Body(Cast c, List<Renderer> parts, List<Shape> shapes, Vector3[] at, Vector3[] up, Texture2D colours, Texture2D shown)
        {
            List<Vector2> uv = new List<Vector2>();
            List<int> index = new List<int>();
            Paint[] paint = new Paint[at.Length];
            int[] part = new int[at.Length];
            float[,] sum = new float[parts.Count, 4], area = new float[parts.Count, 4]; // a black shirt and a white cap in the same colour: each part has its own brightness
            int first = 0;
            for (int p = 0; p < parts.Count; p++)
            {
                Shape s = shapes[p];
                uv.AddRange(s.uv);
                bool head = IsHead(parts[p]);
                for (int i = 0; i < s.index.Length; i += 3)
                {
                    int a = s.index[i], b = s.index[i + 1], d = s.index[i + 2];
                    index.Add(first + a);
                    index.Add(first + b);
                    index.Add(first + d);
                    float height = (at[first + a].y + at[first + b].y + at[first + d].y) / (3f * Scale), size = Vector3.Cross(at[first + b] - at[first + a], at[first + d] - at[first + a]).magnitude, light = 0f;
                    // a look at 15 places of the triangle: a face has eyes, hair and skin on it
                    int[] votes = new int[4];
                    for (int x = 0; x < 5; x++)
                    {
                        for (int y = 0; y < 5 - x; y++)
                        {
                            Vector2 q = s.uv[a] + (s.uv[b] - s.uv[a]) * ((x + 0.33f) / 5f) + (s.uv[d] - s.uv[a]) * ((y + 0.33f) / 5f);
                            votes[(int)c.paint(colours.GetPixelBilinear(q.x, q.y), height, head)]++;
                            Color k = shown.GetPixelBilinear(q.x, q.y).linear;
                            light += (k.r * 0.3f + k.g * 0.4f + k.b * 0.3f) / 15f;
                        }
                    }
                    Paint what = votes[(int)Paint.Second] > 11 ? Paint.Second : (votes[(int)Paint.First] > 9 ? Paint.First : (votes[(int)Paint.Skin] > 4 ? Paint.Skin : Paint.None));
                    if (parts[p].name.StartsWith("w_")) what = Paint.None;
                    paint[first + a] = paint[first + b] = paint[first + d] = what;
                    sum[p, (int)what] += light * size;
                    area[p, (int)what] += size;
                }
                for (int i = 0; i < s.vertices.Length; i++) part[first + i] = p;
                first += s.vertices.Length;
            }
            Vector2[] column = new Vector2[at.Length];
            Color[] mask = new Color[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                int what = (int)paint[i];
                column[i] = new Vector2((i + 0.5f) / at.Length, area[part[i], what] > 0f ? area[part[i], what] / Mathf.Max(sum[part[i], what], 0.0001f) : 1f);
                mask[i] = new Color(paint[i] == Paint.First ? 1f : 0f, paint[i] == Paint.Skin ? 1f : 0f, paint[i] == Paint.Second ? 1f : 0f, 1f);
            }
            Mesh mesh = new Mesh { name = c.name };
            mesh.vertices = at;
            mesh.normals = up;
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, column);
            mesh.colors = mask;
            mesh.SetIndices(index, MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The same corners with fewer triangles. Part by part: all at once the first thing to go would be the head, and that is
        /// what we see most of.
        /// </summary>
        static Mesh Lighter(Mesh mesh, List<Shape> shapes, float share, string name)
        {
            Mesh light = Object.Instantiate(mesh);
            light.name = name;
#if UNITY_6000_2_OR_NEWER
            int[] all = mesh.GetIndices(0);
            List<int> index = new List<int>();
            int first = 0;
            foreach (Shape s in shapes)
            {
                int[] own = new int[s.index.Length];
                System.Array.Copy(all, first, own, 0, own.Length);
                first += own.Length;
                float want = Mathf.Max(own.Length / 3 * share, Mathf.Min(24, own.Length / 3));
                Mesh steps = Object.Instantiate(mesh);
                steps.SetIndices(own, MeshTopology.Triangles, 0);
                MeshLodUtility.GenerateMeshLods(steps, 6);
                int best = 0;
                for (int i = 1; i < steps.lodCount && steps.GetLod(0, i).indexCount / 3 >= want * 0.8f; i++) best = i;
                index.AddRange(steps.GetIndices(0, best, true));
                Object.DestroyImmediate(steps);
            }
            light.SetIndices(index, MeshTopology.Triangles, 0, false);
#endif
            light.bounds = mesh.bounds;
            return light;
        }

        static string Save(Cast c, Mesh mesh, List<Shape> shapes, List<Vector3[]> places, List<Vector3[]> normals, HordeActor.Move[] moves, Texture2D picture)
        {
            int wide = mesh.vertexCount, high = places.Count;
            Color[] a = new Color[wide * high], b = new Color[wide * high];
            for (int y = 0; y < high; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    Vector3 p = places[y][x], n = normals[y][x];
                    a[y * wide + x] = new Color(p.x, p.y, p.z, 1f);
                    b[y * wide + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            Texture2D placeMap = Map(c.name + " Places", wide, high, TextureFormat.RGBAHalf, a);
            Texture2D normalMap = Map(c.name + " Normals", wide, high, TextureFormat.RGBA32, b);
            Mesh light = Lighter(mesh, shapes, 0.5f, c.name + " Light"), tiny = Lighter(mesh, shapes, 0.25f, c.name + " Tiny");
            Material material = new Material(Shader.Find("LittleSoilders/HordeActor")) { name = c.name, enableInstancing = true };
            material.SetTexture("_BaseMap", picture);
            material.SetTexture("_Places", placeMap);
            material.SetTexture("_Normals", normalMap);

            string path = Folder + "/" + c.name + ".asset";
            HordeActor actor = AssetDatabase.LoadAssetAtPath<HordeActor>(path);
            if (actor == null)
            {
                actor = ScriptableObject.CreateInstance<HordeActor>();
                AssetDatabase.CreateAsset(actor, path);
            }
            else foreach (Object old in AssetDatabase.LoadAllAssetsAtPath(path)) if (old != actor) Object.DestroyImmediate(old, true);
            foreach (Object part in new Object[] { mesh, light, tiny, placeMap, normalMap, material }) AssetDatabase.AddObjectToAsset(part, actor);
            actor.mesh = mesh;
            actor.light = light;
            actor.tiny = tiny;
            actor.material = material;
            actor.moves = moves;
            actor.rows = high;
            EditorUtility.SetDirty(actor);
            return c.name + ": " + mesh.GetIndexCount(0) / 3 + " / " + light.GetIndexCount(0) / 3 + " / " + tiny.GetIndexCount(0) / 3 + " triangles, " + wide + " corners, " + high + " moments";
        }

        static Texture2D Map(string name, int wide, int high, TextureFormat format, Color[] pixels)
        {
            Texture2D t = new Texture2D(wide, high, format, false, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0 };
            t.SetPixels(pixels);
            t.Apply(false, false);
            return t;
        }

        // ------------------------------------------------------------------ reading

        static AnimationClip ClipAt(string path)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path + ".FBX"))
            {
                AnimationClip clip = o as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__")) return clip;
            }
            return null;
        }

        static Texture Picture(Material material)
        {
            return material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null ? material.GetTexture("_BaseMap") : material.mainTexture;
        }

        /// <summary>Works for meshes that are not marked as readable too.</summary>
        static Shape Read(Mesh mesh)
        {
            Shape s = new Shape();
            using (Mesh.MeshDataArray all = MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                Mesh.MeshData d = all[0];
                using (var v = new Unity.Collections.NativeArray<Vector3>(d.vertexCount, Unity.Collections.Allocator.Temp))
                {
                    d.GetVertices(v);
                    s.vertices = v.ToArray();
                    d.GetNormals(v);
                    s.normals = v.ToArray();
                }
                using (var uv = new Unity.Collections.NativeArray<Vector2>(d.vertexCount, Unity.Collections.Allocator.Temp))
                {
                    d.GetUVs(0, uv);
                    s.uv = uv.ToArray();
                }
                List<int> index = new List<int>();
                for (int k = 0; k < d.subMeshCount; k++)
                {
                    using (var part = new Unity.Collections.NativeArray<int>(d.GetSubMesh(k).indexCount, Unity.Collections.Allocator.Temp))
                    {
                        d.GetIndices(part, k);
                        index.AddRange(part.ToArray());
                    }
                }
                s.index = index.ToArray();
            }
            return s;
        }

        static Texture2D Readable(Texture2D texture)
        {
            RenderTexture rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, rt);
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            copy.Apply();
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            return copy;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace("\\", "/");
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
