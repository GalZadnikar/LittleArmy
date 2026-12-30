using System.Collections.Generic;
using System.IO;
using DawnOfPlay.LittleSoilders.Horde;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Kit = DawnOfPlay.LittleSoilders.HordeEditor.HordeSceneKit;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>
    /// Builds the zombie horde test scene from nothing: the obstacle map (fountain, pillars, a narrow alley, a big block, parked
    /// cars, a chicane, a funnel, a slanted wall) and north of it one yard for each thing to test: cars, guns, bazookas, all of
    /// them, and buildings. Tools > Zombie Horde > Rebuild Prototype Scene. Rebuilding throws away hand edits to that scene.
    /// </summary>
    public static class HordeSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/ZombieHorde.unity";
        const float World = 96f;
        const float Depth = 240f;   // the obstacle map (96) + two rows of test yards (96) + the buildings (48)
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
            Scene scene = Kit.Begin(new Vector2(0f, CentreZ), new Vector2(World, Depth));
            Material brick = Kit.Brick, slate = Kit.Slate, concrete = Kit.Concrete, pillar = Kit.Pillar;

            // ---- obstacles: every collider under this object is baked into the walk grid
            Transform obstacles = new GameObject("Obstacles").transform;
            float edge = World * 0.5f;
            Kit.Box(obstacles, "Edge North", 0f, CentreZ + Depth * 0.5f + 0.5f, World + 2f, 1f, 2f, 0f, slate);
            Kit.Box(obstacles, "Edge South", 0f, -edge - 0.5f, World + 2f, 1f, 2f, 0f, slate);
            Kit.Box(obstacles, "Edge East", edge + 0.5f, CentreZ, 1f, Depth, 2f, 0f, slate);
            Kit.Box(obstacles, "Edge West", -edge - 0.5f, CentreZ, 1f, Depth, 2f, 0f, slate);

            // fountain right in front of the start: the horde has to part around it
            Kit.Fountain(obstacles, 0f, -20f, 3.2f);

            // comb of pillars
            for (int i = 0; i < 6; i++) Kit.Cylinder(obstacles, "Pillar " + (i + 1), -10f + i * 4f, -9f, 0.55f, 3.2f, pillar);

            // two buildings with a 3 m alley between them, then a block to flow around
            Kit.Box(obstacles, "Building West", -9.5f, 8f, 16f, 16f, 4f, 0f, brick);
            Kit.Box(obstacles, "Building East", 9.5f, 8f, 16f, 16f, 4f, 0f, slate);
            Kit.Box(obstacles, "Block", 0f, 30f, 14f, 10f, 4.5f, 0f, brick);

            // parked cars, east
            float[,] cars = { { 26f, -26f, 20f }, { 31f, -18f, -35f }, { 24f, -10f, 80f }, { 33f, -4f, 10f }, { 27f, 4f, -60f }, { 35f, 12f, 30f }, { 25f, 16f, 5f } };
            for (int i = 0; i < cars.GetLength(0); i++) Kit.Box(obstacles, "Car " + (i + 1), cars[i, 0], cars[i, 1], 2.2f, 4.6f, 1.5f, cars[i, 2], Kit.Paint(i));

            // chicane, west
            Kit.Box(obstacles, "Chicane 1", -36f, -22f, 22f, 1.5f, 3f, 0f, concrete);
            Kit.Box(obstacles, "Chicane 2", -28f, -12f, 22f, 1.5f, 3f, 0f, concrete);
            Kit.Box(obstacles, "Chicane 3", -36f, -2f, 22f, 1.5f, 3f, 0f, concrete);

            // funnel, north-west: wide mouth to the south, 3.6 m gap at the top
            Kit.Box(obstacles, "Funnel West", -37.5f, 29f, 14f, 1.5f, 3f, -35f, concrete);
            Kit.Box(obstacles, "Funnel East", -22.5f, 29f, 14f, 1.5f, 3f, 35f, concrete);

            // slanted wall, north-east
            Kit.Box(obstacles, "Slanted Wall", 30f, 30f, 18f, 1.5f, 3f, 45f, concrete);

            // ---- test yards north of the map, walls between them with 10 m gates
            foreach (float z in new[] { 48f, 96f })
            {
                Kit.Box(obstacles, "Wall", -38.5f, z, 19f, 1.5f, 2.5f, 0f, concrete);
                Kit.Box(obstacles, "Wall", 0f, z, 38f, 1.5f, 2.5f, 0f, concrete);
                Kit.Box(obstacles, "Wall", 38.5f, z, 19f, 1.5f, 2.5f, 0f, concrete);
            }
            foreach (float z in new[] { 72f, 120f })
            {
                Kit.Box(obstacles, "Wall", 0f, z - 14.5f, 1.5f, 19f, 2.5f, 0f, concrete);
                Kit.Box(obstacles, "Wall", 0f, z + 14.5f, 1.5f, 19f, 2.5f, 0f, concrete);
            }
            Transform posts = new GameObject("Threat Posts").transform;
            Transform areaRoot = new GameObject("Test Areas").transform;
            Transform areaMap = Area(areaRoot, "MAP", 0f, -34f, null);

            // two police cars and a truck, open ground to dodge on
            Transform areaCars = Area(areaRoot, "CARS", -24f, 52f, new float[,] { { -24f, 62f }, { -34f, 68f }, { -34f, 78f }, { -24f, 82f }, { -14f, 78f }, { -14f, 66f } });
            HordeRoads ring = Ring(posts, "Roads Cars", -24f, 72f, 19f, 19f);
            Car(posts, PostKind.PoliceCar, ring, 5);
            Car(posts, PostKind.PoliceCar, ring, 3);
            Car(posts, PostKind.Truck, ring, 4);

            // policemen on the left, rifles on the right: to compare how far they reach
            Transform areaGuns = Area(areaRoot, "GUNS", 24f, 50f, new float[,] { { 24f, 58f }, { 14f, 68f }, { 12f, 80f }, { 24f, 72f }, { 36f, 80f }, { 34f, 66f } });
            for (int i = 0; i < 4; i++) Post(posts, PostKind.Police, 8f + i * 4f, i % 2 == 0 ? 86f : 88.5f, 180f);
            for (int i = 0; i < 4; i++) Post(posts, PostKind.Rifle, 29f + i * 4f, i % 2 == 0 ? 86f : 88.5f, 180f);
            for (int i = 0; i < 4; i++) Kit.Box(obstacles, "Crate", 11f + i * 8.5f, 82f, 1.8f, 1.2f, 1f, 0f, pillar);

            Transform areaRockets = Area(areaRoot, "BAZOOKA", -24f, 98f, new float[,] { { -24f, 108f }, { -14f, 118f }, { -24f, 126f }, { -34f, 118f } });
            Post(posts, PostKind.Bazooka, -35f, 126f, 170f);
            Post(posts, PostKind.Bazooka, -26f, 128f, 180f);
            Post(posts, PostKind.Bazooka, -18f, 128f, 180f);
            Post(posts, PostKind.Bazooka, -9f, 126f, 190f);
            for (int i = 0; i < 3; i++) Kit.Box(obstacles, "Crate", -31f + i * 8f, 121f, 1.8f, 1.2f, 1f, 0f, pillar);

            // one of everything, few enough to follow with the eye
            Transform areaAll = Area(areaRoot, "ALL", 24f, 98f, new float[,] { { 24f, 108f }, { 34f, 116f }, { 24f, 126f }, { 14f, 116f } });
            HordeRoads all = Ring(posts, "Roads All", 24f, 116f, 17f, 15f);
            Car(posts, PostKind.PoliceCar, all, 5);
            Post(posts, PostKind.Police, 11f, 121f, 160f);
            Post(posts, PostKind.Police, 14f, 124f, 170f);
            Post(posts, PostKind.Rifle, 31f, 127f, 185f);
            Post(posts, PostKind.Rifle, 35f, 126f, 190f);
            Post(posts, PostKind.Rifle, 38.5f, 124f, 200f);
            Post(posts, PostKind.Bazooka, 20f, 128f, 180f);
            Post(posts, PostKind.Bazooka, 26f, 128f, 180f);

            // buildings: one this horde can take, one that is just possible, one that is too big for 300. The gate is in the far
            // corner, out of sight of the bazookas
            Kit.Box(obstacles, "Wall", 4f, 144f, 88f, 1.5f, 2.5f, 0f, concrete);
            Transform areaHouses = Area(areaRoot, "BUILDINGS", -14f, 149f, new float[,] { { -14f, 156f }, { -14f, 160.6f }, { 8f, 157f }, { 8f, 161.6f }, { 31f, 157f }, { 31f, 162.6f } });
            foreach (int i in new[] { 1, 3, 5 }) areaHouses.Find("Path").GetChild(i).name = "P" + (i + 1) + " House";
            Transform buildings = new GameObject("Buildings").transform;
            Kit.Building(buildings, "HOUSE", -14f, 167f, new Vector3(13f, 3.2f, 10f), 2.4f, 1, 100, 12, 4.8f, new Color(0.86f, 0.8f, 0.66f), new Color(0.13f, 0.12f, 0.16f), new Color(0.66f, 0.31f, 0.21f));
            Kit.Building(buildings, "FLATS", 8f, 169f, new Vector3(14f, 9.6f, 12f), 0f, 3, 250, 30, 5f, new Color(0.6f, 0.44f, 0.4f), new Color(0.95f, 0.78f, 0.42f), new Color(0.3f, 0.3f, 0.36f));
            Kit.Building(buildings, "TOWER", 31f, 170f, new Vector3(12f, 19.2f, 12f), 0f, 6, 450, 40, 6f, new Color(0.44f, 0.5f, 0.62f), new Color(0.98f, 0.84f, 0.5f), new Color(0.26f, 0.28f, 0.34f));

            // ---- the horde
            HordeManager horde = Kit.Rig(new Vector2(0f, CentreZ), new Vector2(World, Depth), new Vector3(0f, 0f, -34f), obstacles, posts, buildings);
            horde.buildings.rebuildAfter = 10f;
            horde.areas = new[] { areaMap, areaCars, areaGuns, areaRockets, areaAll, areaHouses };
            horde.input.demoPath = MapPath(areaMap);

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("Zombie horde scene built: " + ScenePath);
        }

        static Transform MapPath(Transform area)
        {
            Transform path = new GameObject("Path").transform;
            path.SetParent(area, false);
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
            return path;
        }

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

        /// <summary>A car that lives on these roads and starts at this point of them.</summary>
        static void Car(Transform root, PostKind kind, HordeRoads roads, int point)
        {
            Vector3 p = roads.points[point].position;
            Post(root, kind, p.x, p.z, 180f).roads = roads;
        }

        /// <summary>A road all around the yard, with a cross in the middle. 0..7 = the ring, 8 = the middle.</summary>
        static HordeRoads Ring(Transform root, string name, float x, float z, float halfX, float halfZ)
        {
            List<Vector2> points = new List<Vector2>
            {
                new Vector2(x, z - halfZ), new Vector2(x + halfX, z - halfZ), new Vector2(x + halfX, z), new Vector2(x + halfX, z + halfZ),
                new Vector2(x, z + halfZ), new Vector2(x - halfX, z + halfZ), new Vector2(x - halfX, z), new Vector2(x - halfX, z - halfZ), new Vector2(x, z),
            };
            List<Vector2Int> links = new List<Vector2Int>();
            for (int i = 0; i < 8; i++) links.Add(new Vector2Int(i, (i + 1) % 8));
            for (int i = 0; i < 8; i += 2) links.Add(new Vector2Int(i, 8));
            Material road = Kit.Road;
            for (int side = -1; side <= 1; side += 2)
            {
                Kit.Strip(root, "Road", x, z + side * halfZ, halfX * 2f + 4.4f, 4.4f, 0.007f, road);
                Kit.Strip(root, "Road", x + side * halfX, z, 4.4f, halfZ * 2f + 4.4f, 0.004f, road);
            }
            return Kit.Roads(root, name, points, links, 3, 5);
        }
    }
}
