using System.IO;
using DawnOfPlay.LittleSoilders.Horde;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>
    /// Builds the zombie horde test scene from nothing: ground, simple obstacles (fountain, pillars, a narrow alley, a big block,
    /// parked cars, a chicane, a funnel, a slanted wall), the horde, camera, HUD and the demo path.
    /// Tools > Zombie Horde > Rebuild Prototype Scene. Rebuilding throws away hand edits to that scene.
    /// </summary>
    public static class HordeSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/ZombieHorde.unity";
        const string MaterialFolder = "Assets/_Project/Art/Materials/Horde";
        const string TextureFolder = "Assets/_Project/Art/Textures/Horde";
        const float World = 96f;
        const float Depth = 240f;   // the old map (96) + two rows of test areas (96) + the house (48)
        const float CentreZ = 72f;

        [MenuItem("Tools/Zombie Horde/Rebuild Prototype Scene")]
        static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild zombie horde scene",
                "This replaces " + ScenePath + ". Changes made by hand in that scene are lost.", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        [MenuItem("Tools/Zombie Horde/Open Prototype Scene")]
        static void Open()
        {
            if (!File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Build()
        {
            EnsureFolder(MaterialFolder);
            EnsureFolder(TextureFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- look of the world
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.34f, 0.36f, 0.5f);
            RenderSettings.fog = false;

            GameObject sun = new GameObject("Moonlight");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.78f, 0.84f, 1f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);

            Material groundMaterial = Mat("M_Horde_Ground", new Color(0.2f, 0.23f, 0.33f), 0.05f);
            groundMaterial.SetTexture("_BaseMap", GroundTexture());
            groundMaterial.SetTextureScale("_BaseMap", new Vector2(World / 4f, Depth / 4f));
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, 0f, CentreZ);
            ground.transform.localScale = new Vector3(World / 10f, 1f, Depth / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
            ground.isStatic = true;

            // ---- obstacles: every collider under this object is baked into the walk grid
            Material brick = Mat("M_Horde_Brick", new Color(0.5f, 0.24f, 0.24f));
            Material slate = Mat("M_Horde_Slate", new Color(0.27f, 0.3f, 0.42f));
            Material concrete = Mat("M_Horde_Concrete", new Color(0.52f, 0.55f, 0.62f));
            Material stone = Mat("M_Horde_Stone", new Color(0.66f, 0.7f, 0.76f));
            Material water = Mat("M_Horde_Water", new Color(0.25f, 0.7f, 0.95f), 0.8f, false, new Color(0.1f, 0.5f, 0.8f));
            Material carBlue = Mat("M_Horde_Car_Blue", new Color(0.2f, 0.36f, 0.85f), 0.5f);
            Material carYellow = Mat("M_Horde_Car_Yellow", new Color(0.92f, 0.76f, 0.2f), 0.5f);
            Material carWhite = Mat("M_Horde_Car_White", new Color(0.88f, 0.9f, 0.92f), 0.5f);
            Material pillar = Mat("M_Horde_Pillar", new Color(0.8f, 0.74f, 0.62f));

            Transform obstacles = new GameObject("Obstacles").transform;
            float edge = World * 0.5f;
            Box(obstacles, "Edge North", 0f, CentreZ + Depth * 0.5f + 0.5f, World + 2f, 1f, 2f, 0f, slate);
            Box(obstacles, "Edge South", 0f, -edge - 0.5f, World + 2f, 1f, 2f, 0f, slate);
            Box(obstacles, "Edge East", edge + 0.5f, CentreZ, 1f, Depth, 2f, 0f, slate);
            Box(obstacles, "Edge West", -edge - 0.5f, CentreZ, 1f, Depth, 2f, 0f, slate);

            // fountain right in front of the start: the horde has to part around it
            Cylinder(obstacles, "Fountain", 0f, -20f, 3.2f, 0.9f, stone);
            Cylinder(obstacles, "Fountain Core", 0f, -20f, 0.9f, 2.4f, stone);
            GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pool.name = "Fountain Water";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(obstacles, false);
            pool.transform.position = new Vector3(0f, 0.93f, -20f);
            pool.transform.localScale = new Vector3(5.6f, 0.02f, 5.6f);
            pool.GetComponent<MeshRenderer>().sharedMaterial = water;

            // comb of pillars
            for (int i = 0; i < 6; i++) Cylinder(obstacles, "Pillar " + (i + 1), -10f + i * 4f, -9f, 0.55f, 3.2f, pillar);

            // two buildings with a 3 m alley between them, then a block to flow around
            Box(obstacles, "Building West", -9.5f, 8f, 16f, 16f, 4f, 0f, brick);
            Box(obstacles, "Building East", 9.5f, 8f, 16f, 16f, 4f, 0f, slate);
            Box(obstacles, "Block", 0f, 30f, 14f, 10f, 4.5f, 0f, brick);

            // parked cars, east
            Box(obstacles, "Car 1", 26f, -26f, 2.2f, 4.6f, 1.5f, 20f, carBlue);
            Box(obstacles, "Car 2", 31f, -18f, 2.2f, 4.6f, 1.5f, -35f, carYellow);
            Box(obstacles, "Car 3", 24f, -10f, 2.2f, 4.6f, 1.5f, 80f, carWhite);
            Box(obstacles, "Car 4", 33f, -4f, 2.2f, 4.6f, 1.5f, 10f, carBlue);
            Box(obstacles, "Car 5", 27f, 4f, 2.2f, 4.6f, 1.5f, -60f, carYellow);
            Box(obstacles, "Car 6", 35f, 12f, 2.2f, 4.6f, 1.5f, 30f, carWhite);
            Box(obstacles, "Car 7", 25f, 16f, 2.2f, 4.6f, 1.5f, 5f, carBlue);

            // chicane, west
            Box(obstacles, "Chicane 1", -36f, -22f, 22f, 1.5f, 3f, 0f, concrete);
            Box(obstacles, "Chicane 2", -28f, -12f, 22f, 1.5f, 3f, 0f, concrete);
            Box(obstacles, "Chicane 3", -36f, -2f, 22f, 1.5f, 3f, 0f, concrete);

            // funnel, north-west: wide mouth to the south, 3.6 m gap at the top
            Box(obstacles, "Funnel West", -37.5f, 29f, 14f, 1.5f, 3f, -35f, concrete);
            Box(obstacles, "Funnel East", -22.5f, 29f, 14f, 1.5f, 3f, 35f, concrete);

            // slanted wall, north-east
            Box(obstacles, "Slanted Wall", 30f, 30f, 18f, 1.5f, 3f, 45f, concrete);

            // ---- test areas north of the map, walls between them with 10 m gates
            foreach (float z in new[] { 48f, 96f })
            {
                Box(obstacles, "Wall", -38.5f, z, 19f, 1.5f, 2.5f, 0f, concrete);
                Box(obstacles, "Wall", 0f, z, 38f, 1.5f, 2.5f, 0f, concrete);
                Box(obstacles, "Wall", 38.5f, z, 19f, 1.5f, 2.5f, 0f, concrete);
            }
            foreach (float z in new[] { 72f, 120f })
            {
                Box(obstacles, "Wall", 0f, z - 14.5f, 1.5f, 19f, 2.5f, 0f, concrete);
                Box(obstacles, "Wall", 0f, z + 14.5f, 1.5f, 19f, 2.5f, 0f, concrete);
            }
            Material road = Mat("M_Horde_Road", new Color(0.13f, 0.14f, 0.2f), 0f);
            Transform posts = new GameObject("Threat Posts").transform;
            Transform areaRoot = new GameObject("Test Areas").transform;

            Transform areaMap = Area(areaRoot, "MAP", 0f, -34f, null);
            Transform areaCars = Area(areaRoot, "CARS", -24f, 49f, new float[,] { { -24f, 58f }, { -37f, 66f }, { -36f, 80f }, { -24f, 86f }, { -11f, 78f }, { -12f, 62f } });
            CarLoop(posts, road, -24f, 71f, 13f, 14f, 4);
            Box(obstacles, "Block", -24f, 71f, 9f, 9f, 3.5f, 0f, brick);

            Transform areaGuns = Area(areaRoot, "GUNS", 24f, 49f, new float[,] { { 24f, 62f }, { 35f, 74f }, { 24f, 83f }, { 13f, 74f } });
            for (int i = 0; i < 6; i++) Post(posts, PostKind.Gunner, 11.5f + i * 5f, 90f, 180f);
            Post(posts, PostKind.Gunner, 6f, 78f, 120f);
            Post(posts, PostKind.Gunner, 42f, 78f, 240f);
            Post(posts, PostKind.Gunner, 6f, 70f, 90f);
            Post(posts, PostKind.Gunner, 42f, 70f, 270f);
            for (int i = 0; i < 5; i++) Box(obstacles, "Crate", 14f + i * 5f, 89f, 1.6f, 1.2f, 1f, 0f, pillar);

            Transform areaRockets = Area(areaRoot, "BAZOOKA", -24f, 97f, new float[,] { { -24f, 110f }, { -13f, 122f }, { -24f, 130f }, { -35f, 122f } });
            for (int i = 0; i < 4; i++) Post(posts, PostKind.Bazooka, -33f + i * 6f, 138f, 180f);
            Post(posts, PostKind.Bazooka, -43f, 126f, 120f);
            Post(posts, PostKind.Bazooka, -5f, 126f, 240f);
            for (int i = 0; i < 3; i++) Box(obstacles, "Crate", -30f + i * 6f, 137f, 1.6f, 1.2f, 1f, 0f, pillar);

            Transform areaAll = Area(areaRoot, "ALL", 24f, 97f, new float[,] { { 24f, 108f }, { 35f, 116f }, { 24f, 128f }, { 13f, 116f } });
            CarLoop(posts, road, 24f, 117f, 14f, 12f, 3);
            for (int i = 0; i < 5; i++) Post(posts, PostKind.Gunner, 12f + i * 6f, 138f, 180f);
            for (int i = 0; i < 4; i++) Post(posts, PostKind.Bazooka, 15f + i * 6f, 140.5f, 180f);
            for (int i = 0; i < 4; i++) Post(posts, PostKind.Gunner, i % 2 == 0 ? 18f : 30f, i < 2 ? 113f : 121f, 180f);
            Box(obstacles, "Block", 24f, 117f, 6f, 4f, 2.5f, 0f, brick);

            // HOUSE DEMO: an empty yard with one house in it. Its gate is in the far corner, out of sight of the bazookas
            Box(obstacles, "Wall", 4f, 144f, 88f, 1.5f, 2.5f, 0f, concrete);
            Transform areaHouse = Area(areaRoot, "HOUSE", 14f, 151f, new float[,] { { 10f, 153f }, { 3f, 156f }, { 0f, 161f } });
            areaHouse.Find("Path").GetChild(2).name = "P3 House";
            GameObject houseObject = new GameObject("House (demo)");
            houseObject.transform.position = new Vector3(0f, 0f, 168f);
            BoxCollider footprint = houseObject.AddComponent<BoxCollider>();
            footprint.center = new Vector3(0f, 1.6f, 0f);
            footprint.size = new Vector3(13f, 3.2f, 10f);
            HordeHouse house = houseObject.AddComponent<HordeHouse>();
            house.footprint = footprint;

            // ---- zombies
            Material[] clothes =
            {
                Mat("M_Zombie_Purple", new Color(0.5f, 0.36f, 0.8f), 0.1f, true),
                Mat("M_Zombie_Teal", new Color(0.2f, 0.52f, 0.64f), 0.1f, true),
                Mat("M_Zombie_Orange", new Color(0.93f, 0.52f, 0.2f), 0.1f, true),
                Mat("M_Zombie_White", new Color(0.86f, 0.86f, 0.82f), 0.1f, true),
                Mat("M_Zombie_Slate", new Color(0.22f, 0.24f, 0.34f), 0.1f, true),
                Mat("M_Zombie_Pink", new Color(0.85f, 0.34f, 0.58f), 0.1f, true),
            };
            Material[] skins =
            {
                Mat("M_Zombie_Skin_A", new Color(0.46f, 0.78f, 0.56f), 0.1f, true),
                Mat("M_Zombie_Skin_B", new Color(0.36f, 0.68f, 0.62f), 0.1f, true),
                Mat("M_Zombie_Skin_C", new Color(0.62f, 0.82f, 0.5f), 0.1f, true),
            };
            Material alphaClothes = Mat("M_Zombie_Alpha_Clothes", new Color(0.1f, 0.35f, 0.16f), 0.2f, false, new Color(0.02f, 0.25f, 0.06f));
            Material alphaSkin = Mat("M_Zombie_Alpha_Skin", new Color(0.4f, 1f, 0.5f), 0.2f, false, new Color(0.25f, 1.4f, 0.4f));
            Material marker = Mat("M_Horde_Marker", new Color(0.3f, 1f, 0.45f), 0f, false, null, true);

            GameObject hordeObject = new GameObject("Horde");
            Transform spawn = new GameObject("Spawn").transform;
            spawn.SetParent(hordeObject.transform, false);
            spawn.position = new Vector3(0f, 0f, -34f);

            Transform path = new GameObject("Demo Path").transform;
            path.SetParent(hordeObject.transform, false);
            float[,] points =
            {
                { -5.5f, -21f }, { 0f, -13.5f }, { 0f, -2f }, { 0f, 19f }, { 0f, 22f }, { 11.5f, 23f }, { 11.5f, 38f }, { 0f, 41f },
                { -11.5f, 38f }, { -11.5f, 21f }, { -30f, 20f }, { -30f, 37f }, { -44f, 40f }, { -44f, 20f }, { -21f, 14f }, { -21f, -7f },
                { -43f, -7f }, { -43f, -17f }, { -21f, -17f }, { -21f, -30f }, { 0f, -37f }, { 20f, -37f }, { 38f, -30f }, { 40f, -10f },
                { 40f, 20f }, { 40f, 40f }, { 20f, 42f }, { 20f, 20f }, { 21f, -3f }, { 0f, -4f }, { 0f, -13.5f }, { 5.5f, -21f }, { 0f, -34f },
            };
            for (int i = 0; i < points.GetLength(0); i++)
            {
                string tag = i == 10 || i == 20 ? " Split" : (i == 11 || i == 22 ? " Rally" : "");
                Transform p = new GameObject("P" + (i + 1).ToString("00") + tag).transform;
                p.SetParent(path, false);
                p.position = new Vector3(points[i, 0], 0f, points[i, 1]);
            }

            path.SetParent(areaMap, false);
            path.name = "Path";

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.05f, 0.06f, 0.11f);
            camera.fieldOfView = 34f;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = 220f;
            camera.allowHDR = false; // nothing here is brighter than white, and a phone saves the bigger buffer
            cameraObject.AddComponent<AudioListener>();
            HordeCamera hordeCamera = cameraObject.AddComponent<HordeCamera>();
            cameraObject.transform.rotation = Quaternion.Euler(57f, 0f, 0f);
            cameraObject.transform.position = new Vector3(0f, 0f, -34f) - cameraObject.transform.forward * 42f;

            HordeManager horde = hordeObject.AddComponent<HordeManager>();
            HordeInput input = hordeObject.AddComponent<HordeInput>();
            HordeHud hud = hordeObject.AddComponent<HordeHud>();
            horde.worldSize = new Vector2(World, Depth);
            horde.worldCenter = new Vector2(0f, CentreZ);
            horde.crowdMaterial = CrowdMaterial();
            horde.blobMaterial = Mat("M_Horde_Blob", new Color(0.09f, 0.1f, 0.16f), 0f, true, null, true);
            horde.areas = new[] { areaMap, areaCars, areaGuns, areaRockets, areaAll, areaHouse };
            horde.control = HordeControl.Group;
            HordeThreats threats = hordeObject.AddComponent<HordeThreats>();
            threats.postsRoot = posts;
            horde.threats = threats;
            horde.house = house; // HOUSE DEMO
            horde.obstaclesRoot = obstacles;
            horde.spawnPoint = spawn;
            horde.clothes = clothes;
            horde.skins = skins;
            horde.alphaClothes = alphaClothes;
            horde.alphaSkin = alphaSkin;
            horde.markerMaterial = marker;
            horde.input = input;
            horde.cameraTransform = cameraObject.transform;
            input.horde = horde;
            input.hud = hud;
            input.demoPath = path;
            hud.horde = horde;
            hud.input = input;
            hordeCamera.horde = horde;

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("Zombie horde scene built: " + ScenePath);
        }

        // ------------------------------------------------------------------ pieces

        static Transform Area(Transform root, string name, float x, float z, float[,] points)
        {
            Transform area = new GameObject(name).transform;
            area.SetParent(root, false);
            Transform entry = new GameObject("Entry").transform;
            entry.SetParent(area, false);
            entry.position = new Vector3(x, 0f, z);
            if (points == null) return area;
            Transform path = new GameObject("Path").transform;
            path.SetParent(area, false);
            for (int i = 0; i < points.GetLength(0); i++)
            {
                Transform p = new GameObject("P" + (i + 1)).transform;
                p.SetParent(path, false);
                p.position = new Vector3(points[i, 0], 0f, points[i, 1]);
            }
            return area;
        }

        static HordePost Post(Transform root, PostKind kind, float x, float z, float turn)
        {
            HordePost post = new GameObject(kind.ToString()).AddComponent<HordePost>();
            post.kind = kind;
            post.transform.SetParent(root, false);
            post.transform.position = new Vector3(x, 0f, z);
            post.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            return post;
        }

        /// <summary>A ring road (a rectangle with cut corners) and some cars spread along it.</summary>
        static void CarLoop(Transform root, Material road, float x, float z, float halfX, float halfZ, int cars)
        {
            Transform route = new GameObject("Car Route").transform;
            route.SetParent(root, false);
            const float Cut = 5f;
            float[,] ring =
            {
                { -halfX + Cut, -halfZ }, { halfX - Cut, -halfZ }, { halfX, -halfZ + Cut }, { halfX, halfZ - Cut },
                { halfX - Cut, halfZ }, { -halfX + Cut, halfZ }, { -halfX, halfZ - Cut }, { -halfX, -halfZ + Cut },
            };
            for (int i = 0; i < 8; i++)
            {
                Transform p = new GameObject("R" + (i + 1)).transform;
                p.SetParent(route, false);
                p.position = new Vector3(x + ring[i, 0], 0f, z + ring[i, 1]);
            }
            for (int i = 0; i < 4; i++)
            {
                bool wide = i < 2;
                float side = i % 2 == 0 ? -1f : 1f;
                GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strip.name = "Road";
                Object.DestroyImmediate(strip.GetComponent<Collider>());
                strip.transform.SetParent(root, false);
                strip.transform.position = new Vector3(x + (wide ? 0f : side * halfX), 0.004f + (wide ? 0.003f : 0f), z + (wide ? side * halfZ : 0f));
                strip.transform.localScale = wide ? new Vector3(halfX * 2f + 4.4f, 0.01f, 4.4f) : new Vector3(4.4f, 0.01f, halfZ * 2f + 4.4f);
                strip.GetComponent<MeshRenderer>().sharedMaterial = road;
                strip.isStatic = true;
            }
            for (int i = 0; i < cars; i++)
            {
                int start = i * 8 / cars;
                HordePost post = Post(root, PostKind.Car, x + ring[start, 0], z + ring[start, 1], 0f);
                post.route = route;
                post.startPoint = start;
            }
        }

        static Material CrowdMaterial()
        {
            string path = MaterialFolder + "/M_Horde_Crowd.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("LittleSoilders/HordeCrowd"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Box(Transform parent, string name, float x, float z, float sizeX, float sizeZ, float height, float turn, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = new Vector3(x, height * 0.5f, z);
            box.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            box.transform.localScale = new Vector3(sizeX, height, sizeZ);
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            box.isStatic = true;
        }

        static void Cylinder(Transform parent, string name, float x, float z, float radius, float height, Material material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.position = new Vector3(x, height * 0.5f, z);
            cylinder.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            cylinder.GetComponent<MeshRenderer>().sharedMaterial = material;
            cylinder.isStatic = true;
        }

        static Material Mat(string name, Color color, float smoothness = 0.15f, bool instanced = false, Color? emission = null, bool unlit = false)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Simple Lit: these are plain colours, and the ground fills the whole screen of a phone
            Shader shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Simple Lit");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.shader != shader) material.shader = shader;
            material.SetColor("_BaseColor", color);
            if (!unlit) material.SetFloat("_Smoothness", smoothness);
            if (!unlit)
            {
                material.SetFloat("_SpecularHighlights", 0f);
                material.SetColor("_SpecColor", Color.black);
                material.DisableKeyword("_SPECULAR_COLOR");
            }
            material.enableInstancing = instanced;
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Paving grid, so movement over the ground is easy to read.</summary>
        static Texture2D GroundTexture()
        {
            string path = TextureFolder + "/T_Horde_Ground.png";
            if (!File.Exists(path))
            {
                const int Size = 256;
                Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        bool line = x < 3 || y < 3 || x >= Size - 3 || y >= Size - 3;
                        bool half = Mathf.Abs(x - Size / 2) < 1 || Mathf.Abs(y - Size / 2) < 1;
                        float v = line ? 0.72f : (half ? 0.9f : 1f);
                        texture.SetPixel(x, y, new Color(v, v, v, 1f));
                    }
                }
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
