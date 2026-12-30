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
    /// Builds stage 1 as a graybox: nine blocks with streets between them. The horde starts in the park in the south, small
    /// houses left and right of it, bigger buildings further in, and the tower in the north. Every block has solid things that
    /// split the horde or squeeze it through a gap: hedges, fences with gates, pillars, planters, containers. Police and army
    /// drive in through eight gates; their streets stay free for at least 1.6 m to both sides of the middle line.
    /// Tools > Zombie Horde > Rebuild Stage 1. Rebuilding throws away hand edits to that scene.
    /// </summary>
    public static class HordeStageBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/ZombieStage1.unity";
        const float World = 112f;

        [MenuItem("Tools/Zombie Horde/Rebuild Stage 1")]
        static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild stage 1",
                "This replaces " + ScenePath + ". Changes made by hand in that scene are lost.", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        [MenuItem("Tools/Zombie Horde/Open Stage 1")]
        static void Open()
        {
            if (!File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Build()
        {
            Scene scene = Kit.Begin(Vector2.zero, new Vector2(World * 2f, World * 2f));
            Transform streets = new GameObject("Streets").transform;
            Transform obstacles = new GameObject("Obstacles").transform;
            Transform buildings = new GameObject("Buildings").transform;

            // ---- streets: four each way, 8 m wide
            float[] lines = { -51f, -17f, 17f, 51f };
            const float Long = World * 2f - 8f;
            Material street = Kit.Street(Long);
            foreach (float at in lines)
            {
                bool through = Mathf.Abs(at) < 30f; // these two go on outside the city
                float length = through ? Long : 110f;
                Kit.Strip(streets, "Street", 0f, at, length, 8f, 0.004f, through ? street : Kit.Street(length));
                Kit.Strip(streets, "Street", at, 0f, 8f, length, 0.006f, through ? street : Kit.Street(length));
            }
            foreach (float x in lines) foreach (float z in lines) Kit.Strip(streets, "Crossing", x, z, 8f, 8f, 0.009f, Kit.Road);

            // ---- the edge of the city, open where the streets go out
            float edge = World * 0.5f + 0.5f;
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float part in new[] { -38.75f, 0f, 38.75f })
                {
                    float length = part == 0f ? 25f : 34.5f;
                    Kit.Box(obstacles, "Edge", part, side * edge, length, 1f, 2f, 0f, Kit.Slate);
                    Kit.Box(obstacles, "Edge", side * edge, part, 1f, length, 2f, 0f, Kit.Slate);
                }
            }

            // ---- buildings
            Color cream = new Color(0.86f, 0.8f, 0.66f), rose = new Color(0.78f, 0.6f, 0.52f), mint = new Color(0.62f, 0.74f, 0.68f), sky = new Color(0.62f, 0.7f, 0.82f);
            Color dark = new Color(0.13f, 0.12f, 0.16f), warm = new Color(0.98f, 0.82f, 0.46f), tiles = new Color(0.66f, 0.31f, 0.21f), slate = new Color(0.32f, 0.34f, 0.44f), flat = new Color(0.3f, 0.31f, 0.37f);
            // small houses next to the start
            Kit.Building(buildings, "HOUSE", -41f, -38f, new Vector3(9f, 3.2f, 8f), 2.2f, 1, 15, 10, 2.2f, cream, dark, tiles);
            Kit.Wooden(Kit.Building(buildings, "HOUSE", -28f, -31f, new Vector3(9f, 3.2f, 8f), 2.2f, 1, 20, 12, 2.4f, rose, dark, slate), "house_wood1", "house_wood1_destroyed");
            Kit.Building(buildings, "HOUSE", 28f, -38f, new Vector3(9f, 3.2f, 8f), 2.2f, 1, 25, 14, 2.5f, mint, dark, tiles);
            Kit.Wooden(Kit.Building(buildings, "HOUSE", 40f, -30f, new Vector3(10f, 3.6f, 9f), 2.4f, 1, 30, 16, 2.7f, sky, dark, slate), "house_wood_2", "house_wood2_destroyed");
            // the middle row
            Kit.Building(buildings, "SHOP", -34f, 5f, new Vector3(20f, 4.4f, 10f), 0f, 1, 50, 28, 3.2f, new Color(0.72f, 0.5f, 0.38f), warm, flat);
            Kit.Building(buildings, "FLATS", 0f, 6.5f, new Vector3(15f, 9.6f, 9f), 0f, 3, 90, 45, 4f, rose, warm, flat);
            Kit.Building(buildings, "OFFICE", 34f, 2f, new Vector3(12f, 12.8f, 12f), 0f, 4, 130, 60, 4.6f, sky, warm, flat);
            // the north
            Kit.Building(buildings, "POLICE", -34f, 36f, new Vector3(16f, 6.4f, 10f), 0f, 2, 70, 18, 3.6f, new Color(0.42f, 0.52f, 0.78f), warm, new Color(0.2f, 0.24f, 0.4f)).peopleKind = 1;
            Kit.Building(buildings, "FLATS", 35f, 35f, new Vector3(14f, 9.6f, 12f), 0f, 3, 110, 50, 4.4f, cream, warm, flat);
            HordeBuilding tower = Kit.Building(buildings, "TOWER", 0f, 35f, new Vector3(15f, 19.2f, 15f), 0f, 6, 230, 0, 5f, new Color(0.45f, 0.52f, 0.66f), warm, new Color(0.24f, 0.27f, 0.35f));
            tower.goal = true;

            Solid(obstacles);

            // ---- roads for the cars: the 16 crossings, joined, and the 8 gates
            List<Vector2> points = new List<Vector2>();
            List<Vector2Int> links = new List<Vector2Int>();
            for (int z = 0; z < 4; z++)
            {
                for (int x = 0; x < 4; x++)
                {
                    points.Add(new Vector2(lines[x], lines[z]));
                    if (x > 0) links.Add(new Vector2Int(z * 4 + x - 1, z * 4 + x));
                    if (z > 0) links.Add(new Vector2Int(z * 4 + x - 4, z * 4 + x));
                }
            }
            const float Gate = 84f;
            int[] gates = new int[8];
            for (int i = 0; i < 8; i++)
            {
                float along = i % 2 == 0 ? -17f : 17f, out_ = i % 4 < 2 ? -Gate : Gate;
                int line = i % 2 == 0 ? 1 : 2, last = i % 4 < 2 ? 0 : 3;
                bool vertical = i < 4;
                gates[i] = points.Count;
                points.Add(vertical ? new Vector2(along, out_) : new Vector2(out_, along));
                links.Add(new Vector2Int(vertical ? last * 4 + line : line * 4 + last, gates[i]));
            }
            HordeRoads roads = Kit.Roads(null, "Roads", points, links, gates);

            // ---- the horde and the stage
            HordeManager horde = Kit.Rig(Vector2.zero, new Vector2(World, World), new Vector3(0f, 0f, -37f), obstacles, null, buildings);
            horde.startCount = 12;
            horde.maxCount = 3000; // for finding the limits of a phone
            horde.civilians = 140;
            horde.showSteeringPoint = false;
            Transform crowds = new GameObject("Gatherings").transform;
            float[,] spots =
            {
                { -7f, -29f }, { 8f, -30f }, { -17f, -40f }, { 17f, -30f }, { 0f, -17f }, { -36f, -17f }, { 40f, -17f }, { -37.4f, -3f }, { 17f, 8f },
                { -17f, 9f }, { 3f, 14.5f }, { 41f, 17f }, { -41f, 17f }, { 17f, 38f }, { -17f, 38f }, { 0f, 50f }, { 49f, -2f }, { -50f, -2f },
            };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                Transform spot = new GameObject("Spot " + (i + 1)).transform;
                spot.SetParent(crowds, false);
                spot.position = new Vector3(spots[i, 0], 0f, spots[i, 1]);
            }
            horde.gatherings = crowds;
            horde.civilianStart = 7f;
            horde.civilianDistance = 34f;
            horde.civilianEvery = 0.8f;
            horde.comeBack = false;
            horde.maxSoldiers = 24;
            horde.buildings.rebuildAfter = 0f;
            HordeStage stage = horde.gameObject.AddComponent<HordeStage>();
            stage.roads = roads;
            horde.stage = stage;
            HordeBot bot = horde.gameObject.AddComponent<HordeBot>();
            bot.horde = horde;
            horde.input.bot = bot;

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("Zombie horde stage 1 built: " + ScenePath);
        }

        /// <summary>
        /// Everything that cannot be broken. The gaps are 3 to 5 m wide: a small horde walks through, a big one streams. Close to a
        /// building there are at least 4 m of free ground on the sides it is attacked from, they need that to heap up.
        /// </summary>
        static void Solid(Transform root)
        {
            // the park: a monument to part around, and hedges with three ways out to the street
            Transform park = Group(root, "Park");
            Kit.Monument(park, 0f, -29f, 1.7f);
            Kit.Hedge(park, -13f, -22.6f, -8.6f, -21.4f);
            Kit.Hedge(park, -5.4f, -22.6f, -1.8f, -21.4f);
            Kit.Hedge(park, 1.8f, -22.6f, 5.4f, -21.4f);
            Kit.Hedge(park, 8.6f, -22.6f, 13f, -21.4f);
            foreach (float side in new[] { -1f, 1f })
            {
                Kit.Hedge(park, side * 12f, -47f, side * 13.2f, -40.7f);
                Kit.Hedge(park, side * 12f, -37.3f, side * 13.2f, -28.7f);
                Kit.Hedge(park, side * 12f, -25.3f, side * 13.2f, -22.6f);
                Kit.Tree(park, side * 9.5f, -44f, 1f);
                Kit.Tree(park, side * 8.5f, -34f, 0.95f);
                Kit.Tree(park, side * 8.8f, -25.5f, 1.05f);
            }

            // the gardens of the small houses: fences with gates
            Transform gardens = Group(root, "Gardens");
            Kit.Wall(gardens, -47f, -22.6f, -42.7f, -21.4f, 1.7f);
            Kit.Wall(gardens, -39.3f, -22.6f, -30.7f, -21.4f, 1.7f);
            Kit.Wall(gardens, -27.3f, -22.6f, -22f, -21.4f, 1.7f);
            Kit.Wall(gardens, -22.2f, -47f, -21f, -40.7f, 1.7f);
            Kit.Wall(gardens, -35.2f, -47f, -34f, -37.4f, 1.7f);
            Kit.Wall(gardens, 22f, -22.6f, 25.3f, -21.4f, 1.7f);
            Kit.Wall(gardens, 28.7f, -22.6f, 37.3f, -21.4f, 1.7f);
            Kit.Wall(gardens, 40.7f, -22.6f, 47f, -21.4f, 1.7f);
            Kit.Wall(gardens, 21f, -32.3f, 22.2f, -28.7f, 1.7f);
            Kit.Wall(gardens, 21f, -25.3f, 22.2f, -22.6f, 1.7f);
            Kit.Wall(gardens, 33.6f, -47f, 34.8f, -38.5f, 1.7f);
            Kit.Tree(gardens, -45f, -27f, 1.1f);
            Kit.Tree(gardens, 45.5f, -42f, 1.1f);

            // the square: the fountain between two rows of pillars
            Transform square = Group(root, "Square");
            Kit.Fountain(square, 0f, -6.5f, 2.8f);
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = 0; i < 4; i++) Kit.Column(square, side * 6.4f, -12f + i * 3.2f);
                Kit.Wall(square, side * 11.8f, -12.8f, side * 13f, -7f);
                Kit.Wall(square, side * 11.8f, 7f, side * 13f, 12.8f);
            }

            // the car park of the shop: two rows of cars to trickle through
            Transform cars = Group(root, "Car Park");
            float[] front = { -44f, -39.6f, -35.2f, -26.4f }, back = { -41.8f, -33f, -28.6f, -24.2f };
            for (int i = 0; i < 4; i++)
            {
                Kit.Box(cars, "Parked Car", front[i], -10.6f, 2f, 4.4f, 1.4f, 0f, Kit.Paint(i));
                Kit.Box(cars, "Parked Car", back[i], -5.2f, 2f, 4.4f, 1.4f, 0f, Kit.Paint(i + 1));
            }

            // the office: planters in a row
            Transform office = Group(root, "Office Front");
            for (int i = 0; i < 5; i++) Kit.Planter(office, 23f + i * 5f, -10f, 2.4f);
            Kit.Planter(office, 22.8f, -4.6f, 2.4f);
            Kit.Planter(office, 22.8f, 5.8f, 2.4f);
            Kit.Planter(office, 22.8f, 11f, 2.4f);
            for (int i = 0; i < 3; i++) Kit.Column(office, 44.5f, -4f + i * 6f);

            // the tower: a wall all around it with five gates
            Transform tower = Group(root, "Tower Wall");
            Kit.Wall(tower, -3.6f, 21.4f, 3.6f, 23.6f, 3.2f);
            Kit.Wall(tower, -11.8f, 45.8f, -3f, 47f);
            Kit.Wall(tower, 3f, 45.8f, 11.8f, 47f);
            foreach (float side in new[] { -1f, 1f })
            {
                Kit.Wall(tower, side * 7.4f, 21.6f, side * 13.2f, 23f);
                Kit.Wall(tower, side * 11.8f, 23f, side * 13.2f, 32.4f);
                Kit.Wall(tower, side * 11.8f, 37.6f, side * 13.2f, 47f);
            }

            // the police yard: barriers in front, two vans
            Transform yard = Group(root, "Police Yard");
            Kit.Wall(yard, -46f, 24.2f, -40.6f, 25.4f, 1.3f);
            Kit.Wall(yard, -37.4f, 24.2f, -30.6f, 25.4f, 1.3f);
            Kit.Wall(yard, -27.4f, 24.2f, -22f, 25.4f, 1.3f);
            Kit.Box(yard, "Van", -45.3f, 33.5f, 2.2f, 5f, 2.1f, 0f, Kit.Paint(0));
            Kit.Box(yard, "Van", -45.3f, 40.5f, 2.2f, 5f, 2.1f, 0f, Kit.Paint(2));
            Kit.Wall(yard, -22.4f, 30f, -21.2f, 40f);

            // containers around the second flats
            Transform store = Group(root, "Container Yard");
            for (int i = 0; i < 3; i++) Kit.Container(store, 24.7f + i * 9f, 24.4f, 90f, i);
            Kit.Container(store, 22.6f, 32f, 0f, 2);
            Kit.Container(store, 22.6f, 41.3f, 0f, 0);
            Kit.Container(store, 31.5f, 45.6f, 90f, 1);
            Kit.Container(store, 40.5f, 45.6f, 90f, 2);

            // road blocks: two containers side by side, 3.8 m between them. A car just fits, a big horde has to squeeze
            Transform blocks = Group(root, "Road Blocks");
            foreach (float side in new[] { -1f, 1f })
            {
                Kit.Container(blocks, side * 17f - 3.15f, 0f, 0f, side < 0f ? 0 : 1);
                Kit.Container(blocks, side * 17f + 3.15f, 0f, 0f, side < 0f ? 2 : 0);
                Kit.Container(blocks, side * 34f, 13.85f, 90f, side < 0f ? 1 : 2);
                Kit.Container(blocks, side * 34f, 20.15f, 90f, side < 0f ? 0 : 1);
            }
            Kit.Bus(blocks, -6.5f, 14f, 90f);
        }

        static Transform Group(Transform root, string name)
        {
            Transform group = new GameObject(name).transform;
            group.SetParent(root, false);
            return group;
        }
    }
}
