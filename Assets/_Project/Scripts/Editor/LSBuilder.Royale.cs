using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// The round of 27 Dec 2026: vests and helmets, the battle royale with its big water map, the gun race, and what the HUD got with them
    /// (zoom slider, armor, race bar, result screen).
    /// </summary>
    public static partial class LSBuilder
    {
        public const string RoyaleScenePath = Root + "/Scenes/BattleRoyale.unity";
        public const string RaceScenePath = Root + "/Scenes/GunRace.unity";
        /// <summary>Pictures out of the GUI pack of the HitMaster project (GUI Pro - Casual Game).</summary>
        const string GuiDir = "Assets/ThirdParty/GUI Pro-CasualGame";
        static Sprite Gui(string name) { return Load<Sprite>(GuiDir + "/" + name + ".png"); }

        // ------------------------------------------------------------------ vests and helmets

        static void BuildGearMaterials()
        {
            string[] plate = { "5FCF66", "3F9EF2", "FFC02E" };
            for (int i = 0; i < 3; i++) Lit("M_Gear" + (i + 1), Hex(plate[i]), 0.35f + i * 0.15f, false);
            Lit("M_Gear_Dark", Hex("2E3440"), 0.25f, false);
            OverlayMat("M_LootBeam", new Color(3f, 3f, 3f, 0.5f), Tex("Beam"), false, false);
            var storm = new Material(Shader.Find("LittleSoilders/Storm"));
            storm.name = "M_Storm";
            CreateOrReplace(storm, MatDir + "/M_Storm.mat");
        }

        /// <summary>A vest around the middle of the chest: x = right, y = up, z = the way he looks. In meters.</summary>
        static GameObject VestModel(Transform parent, int level)
        {
            GameObject root = Child("Vest" + level, parent, Vector3.zero);
            Material color = Mat("M_Gear" + level), dark = Mat("M_Gear_Dark");
            float w = 0.62f + level * 0.03f, h = 0.46f + level * 0.03f, d = 0.27f + level * 0.012f, t = 0.09f + level * 0.02f;
            Shape("Front", "Cube", root.transform, new Vector3(0f, 0f, d), new Vector3(-4f, 0f, 0f), new Vector3(w * 0.86f, h, t), color);
            Shape("Back", "Cube", root.transform, new Vector3(0f, 0f, -d), new Vector3(4f, 0f, 0f), new Vector3(w * 0.86f, h, t), color);
            for (int s = -1; s <= 1; s += 2)
            {
                Shape("Strap", "Cube", root.transform, new Vector3(s * w * 0.3f, h * 0.56f, 0f), Vector3.zero, new Vector3(0.13f, 0.07f, d * 2f + t), dark);
                Shape("Side", "Cube", root.transform, new Vector3(s * w * 0.46f, -h * 0.2f, 0f), Vector3.zero, new Vector3(0.08f, h * 0.42f, d * 2f), dark);
            }
            if (level >= 2)
            {
                for (int i = -1; i <= 1; i++)
                    Shape("Pouch", "Cube", root.transform, new Vector3(i * w * 0.27f, -h * 0.26f, d + t * 0.75f), Vector3.zero, new Vector3(w * 0.22f, h * 0.36f, 0.09f), dark);
            }
            if (level >= 3)
            {
                Shape("Crest", "Cube", root.transform, new Vector3(0f, h * 0.22f, d + t * 0.6f), new Vector3(0f, 0f, 45f), new Vector3(0.17f, 0.17f, 0.07f), Mat("M_Pole"));
                for (int s = -1; s <= 1; s += 2)
                    Shape("Shoulder", "Sphere", root.transform, new Vector3(s * (w * 0.5f + 0.09f), h * 0.42f, 0f), Vector3.zero, new Vector3(0.16f, 0.12f, 0.19f), color);
            }
            return root;
        }

        /// <summary>A helmet over the one of the uniform, its origin in the middle of the head. (Spheres and cylinders are given by radius.)</summary>
        static GameObject HelmetModel(Transform parent, int level)
        {
            GameObject root = Child("Helmet" + level, parent, Vector3.zero);
            Material color = Mat("M_Gear" + level), dark = Mat("M_Gear_Dark");
            Shape("Shell", "Sphere", root.transform, new Vector3(0f, 0.27f, -0.02f), Vector3.zero, new Vector3(0.5f, 0.32f, 0.52f), color);
            Shape("Brim", "Cylinder", root.transform, new Vector3(0f, 0.19f, 0.01f), Vector3.zero, new Vector3(0.53f, 0.025f, 0.58f), level == 1 ? color : dark);
            if (level >= 2)
            {
                for (int s = -1; s <= 1; s += 2)
                    Shape("Ear", "Cylinder", root.transform, new Vector3(s * 0.49f, 0.06f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.13f, 0.05f, 0.13f), dark);
                Shape("Lamp", "Cube", root.transform, new Vector3(0f, 0.38f, 0.45f), new Vector3(-30f, 0f, 0f), new Vector3(0.2f, 0.14f, 0.1f), dark);
            }
            if (level >= 3)
            {
                Shape("Ridge", "Cube", root.transform, new Vector3(0f, 0.55f, -0.03f), Vector3.zero, new Vector3(0.12f, 0.12f, 0.66f), Mat("M_Pole"));
                Shape("Visor", "Cube", root.transform, new Vector3(0f, 0.2f, 0.55f), new Vector3(8f, 0f, 0f), new Vector3(0.6f, 0.12f, 0.08f), dark);
            }
            return root;
        }

        /// <summary>Every vest and helmet hangs on the soldier from the start, switched off.</summary>
        static void AddGear(GameObject model, SoldierVisual visual)
        {
            if (model == null) return;
            Transform spine = null, neck = null, head = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Bip001 Spine") spine = t;
                else if (t.name == "Bip001 Neck") neck = t;
                else if (t.name == "Bip001 Head") head = t;
            }
            if (spine == null || neck == null || head == null) return;
            visual.vests = new GameObject[3];
            visual.helmets = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject v = VestModel(null, i + 1), h = HelmetModel(null, i + 1);
                Hang(v, spine, Vector3.Lerp(spine.position, neck.position, 0.5f), model.transform.rotation);
                Hang(h, head, head.position + Vector3.up * 0.25f, model.transform.rotation);
                v.SetActive(false);
                h.SetActive(false);
                visual.vests[i] = v;
                visual.helmets[i] = h;
            }
        }

        static void Hang(GameObject go, Transform bone, Vector3 at, Quaternion turn)
        {
            go.transform.SetPositionAndRotation(at, turn);
            go.transform.localScale = Vector3.one;
            go.transform.SetParent(bone, true);
        }

        static LootBeam AddBeam(GameObject root)
        {
            GameObject quad = Shape("Beam", "Quad", root.transform, new Vector3(0f, 2f, 0f), Vector3.zero, new Vector3(1f, 4f, 1f), Mat("M_LootBeam"), false);
            var b = root.AddComponent<LootBeam>();
            b.beam = quad.GetComponent<Renderer>();
            quad.SetActive(false);
            return b;
        }

        static void BuildGearPickup()
        {
            var root = new GameObject("GearPickup");
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1.05f;
            trigger.center = new Vector3(0f, 0.7f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            GameObject modelRoot = Child("ModelRoot", root.transform, new Vector3(0f, 0.8f, 0f));
            GameObject ring = Shape("Ring", "Quad", root.transform, new Vector3(0f, 0.08f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 1.9f, Mat("M_Pickup_Ring"), false);
            GameObject glow = Shape("Glow", "Quad", root.transform, new Vector3(0f, 0.1f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 2.6f, Mat("M_Pickup_Glow"), false);
            var labelGo = Child("Label", root.transform, new Vector3(0f, 1.85f, 0f));
            var label = labelGo.AddComponent<TextMeshPro>();
            label.font = GameFont();
            if (GameFontOutline() != null) label.fontSharedMaterial = GameFontOutline();
            label.fontSize = 3.6f;
            label.alignment = TextAlignmentOptions.Center;
            label.text = "VEST";
            label.rectTransform.sizeDelta = new Vector2(8f, 1f);
            var g = root.AddComponent<GearPickup>();
            g.modelRoot = modelRoot.transform;
            g.ring = ring.GetComponent<Renderer>();
            g.glow = glow.GetComponent<Renderer>();
            g.label = label;
            g.models = new GameObject[6];
            for (int i = 0; i < 3; i++)
            {
                g.models[i] = VestModel(modelRoot.transform, i + 1);
                g.models[i].transform.localScale = Vector3.one * 1.25f;
                g.models[i + 3] = HelmetModel(modelRoot.transform, i + 1);
                g.models[i + 3].transform.localScale = Vector3.one * 1.15f;
                g.models[i].SetActive(false);
                g.models[i + 3].SetActive(false);
            }
            g.beam = AddBeam(root);
            SetLayerRecursive(root, GameLayers.Pickup);
            SavePrefab(root, "GearPickup");
        }

        // ------------------------------------------------------------------ battle royale

        const float RoyaleWidth = 126f, RoyaleDepth = 88f;

        /// <summary>The same thing again on the other side of the middle (turned by half a turn).</summary>
        static TerrainStamp Twin(TerrainStamp s)
        {
            var t = new TerrainStamp();
            t.name = s.name + " (twin)";
            t.a = -s.a;
            t.b = -s.b;
            t.radius = s.radius;
            t.height = s.height;
            t.edge = s.edge;
            t.solid = s.solid;
            t.gentle = s.gentle;
            t.box = s.box;
            t.corner = s.corner;
            return t;
        }

        /// <summary>
        /// Two and a half times the ground of the flag stages, made of the same things as stage 3: a lake in the middle with an island, four
        /// rivers that run from it to the edges, each with a ford, two stone bridges to the island and two over the long rivers.
        /// Between the rivers: a village (houses without roofs) and a steel fort, each of them twice.
        /// </summary>
        static TerrainStamp[] RoyaleGround()
        {
            var lake = Mound("Lake", -4f, 1f, 4f, -1f, 7.5f, -1.45f);
            lake.edge = 2.8f;
            var half = new[]
            {
                // water first: what comes later in the list lies on top of it
                River("North river", 3.4f, 9f, 6f, 19f),
                River("North river end", 7f, 27f, 4f, 42f),
                River("East river", 11f, -2f, 24f, -5.6f),
                River("East river end", 32f, -7.6f, 46f, -4.6f),
                River("East river mouth", 46f, -4.6f, 62f, -6f),
                Bridge("Bridge to the island", 14.6f, 3.4f, 3f, 0.8f, 1.3f),
                Bridge("River bridge", 40f, -11.4f, 40f, -0.6f, 1.4f),
                // the village side
                Plateau("Bluff", 47f, 15f, 9f, 11f, 2.4f),
                Rock("Village rock", 14f, 9.4f, 3.8f, 2.4f, 25f, 1.7f),
                Rock("North rock", 32f, 28.6f, 4.2f, 2.4f, -20f, 1.7f),
                // the fort side
                RoundPlateau("Fort tower", -28f, 22f, 6.4f, 2.2f),
                Hill("West hill", -45f, 26f, 2.8f, 1.5f, 3.6f),
                Rock("West rock", -43f, 14.6f, 4.4f, 2.6f, 35f, 1.8f),
                Rock("Ford rock", -5f, 25f, 3.6f, 2.2f, 75f, 1.7f),
            };
            var all = new List<TerrainStamp> { lake };
            foreach (TerrainStamp s in half)
            {
                all.Add(s);
                all.Add(Twin(s));
            }
            all.Add(Hill("Island", 0f, 0f, 2.4f, 1.1f, 2.6f));
            return all.ToArray();
        }

        /// <summary>A house without a roof: four walls that can be shot to pieces and a door. <paramref name="yaw"/> 0 = the door is on the south side.</summary>
        static void House(Transform parent, DestructibleTerrain terrain, string wall, float x, float z, float yaw, float w, float d, string name)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            System.Action<float, float, float, float> side = (lx, lz, turn, length) =>
            {
                Vector3 p = q * new Vector3(lx, 0f, lz);
                PlaceWall(wall, parent, terrain, x + p.x, z + p.z, yaw + turn, length, name);
            };
            const float Door = 2.8f, Thick = 1.2f;
            float front = (w - Door) * 0.5f;
            side(0f, d * 0.5f, 0f, w);
            side(-(Door + front) * 0.5f, -d * 0.5f, 0f, front);
            side((Door + front) * 0.5f, -d * 0.5f, 0f, front);
            side(-w * 0.5f + Thick * 0.5f, 0f, 90f, d - Thick);
            side(w * 0.5f - Thick * 0.5f, 0f, 90f, d - Thick);
        }

        [MenuItem("LittleSoilders/Scenes/Build Battle Royale", priority = 32)]
        public static void BuildRoyaleScene()
        {
            SceneRoots r = BeginNew(RoyaleScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras, RoyaleWidth, RoyaleDepth);
            DestructibleTerrain terrain = BuildTerrain(r.environment, RoyaleGround(), RoyaleWidth, RoyaleDepth, 0.4f);
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            GiveGrenades(gm);
            // the first grenade has to be waited for: everybody starts with a pistol and nothing else
            gm.superStartCharge = 0f;
            gm.defaultHoleMode = HoleMode.Water;
            gm.defaultDigDepth = 0.5f;
            gm.defaultLiquidDepth = 0.6f;
            gm.lootTable = new[] { Weapon("Rifle"), Weapon("SMG"), Weapon("Shotgun"), Weapon("MachineGun"), Weapon("Sniper"), Weapon("GrenadeLauncher"), Weapon("RocketLauncher"), Weapon("Minigun") };
            gm.lootTierWeight = new[] { 20f, 13f, 8f, 4f };
            gm.lootNothing = 0f;
            gm.lootAmmo = 0f;
            gm.gearPrefab = Prefab("GearPickup").GetComponent<GearPickup>();
            gm.lootGear = 0.45f;
            gm.lootSecond = 0.55f;
            Keep(gm);
            NavGrid nav = AddManager<NavGrid>(r.managers, "NavGrid");
            // a map this big is looked over a few rows at a time
            nav.rowsPerFrame = 3;
            RoyaleMatch match = AddManager<RoyaleMatch>(r.managers, "RoyaleMatch");
            match.restartDelay = 14f;
            match.firstRadius = 66f;
            match.stages = new[]
            {
                new RoyaleMatch.Stage { wait = 40f, move = 25f, radius = 36f, damage = 35f },
                new RoyaleMatch.Stage { wait = 25f, move = 20f, radius = 22f, damage = 55f },
                new RoyaleMatch.Stage { wait = 20f, move = 18f, radius = 12f, damage = 85f },
                new RoyaleMatch.Stage { wait = 15f, move = 14f, radius = 5f, damage = 130f },
                new RoyaleMatch.Stage { wait = 10f, move = 14f, radius = 0f, damage = 200f },
            };
            var stormGo = new GameObject("Storm", typeof(MeshFilter), typeof(MeshRenderer));
            stormGo.transform.SetParent(r.environment, false);
            var smr = stormGo.GetComponent<MeshRenderer>();
            smr.sharedMaterial = Mat("M_Storm");
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;
            match.wall = stormGo.AddComponent<StormWall>();

            Transform walls = Child("Walls (carvable, no physics)", r.environment, Vector3.zero).transform;
            Transform steel = Child("Steel walls (nothing breaks them)", r.environment, Vector3.zero).transform;
            Transform trees = Child("Trees", r.environment, Vector3.zero).transform;
            Transform bricks = Child("Brick walls (physics)", r.environment, Vector3.zero).transform;
            Transform grass = Child("Grass", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform access = Child("Ladders and watchtowers", r.gameplay, Vector3.zero).transform;
            Transform loot = Child("Loot", r.gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;
            var rig = new CtfRig { bricks = bricks, pickups = loot };
            var starts = new List<Transform>();

            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? 1f : -1f;
                float turn = k == 0 ? 0f : 180f;
                string side = k == 0 ? "North" : "South";
                string paint = k == 0 ? "CarvableWall_Orange" : "CarvableWall";

                // ---- the village
                House(walls, terrain, paint, s * 20.5f, s * 12.6f, turn, 8f, 7f, side + " house 1");
                House(walls, terrain, paint, s * 34f, s * 11.4f, turn + 90f, 8f, 7f, side + " house 2");
                House(walls, terrain, paint, s * 23.4f, s * 26.6f, turn, 9f, 7.4f, side + " house 3");
                foreach (Vector2 c in new[] { new Vector2(20.5f, 12.8f), new Vector2(34f, 11.4f), new Vector2(23.4f, 27f), new Vector2(28f, 19f), new Vector2(41f, 23.4f), new Vector2(13f, 19.6f), new Vector2(47f, 15.5f), new Vector2(17f, 3f) })
                    CrateOnce(loot, terrain, s * c.x, s * c.y);
                AccessAt(access, terrain, "Ladder", s * 41.6f, s * 15f, side + " bluff ladder");
                TowerAt(access, terrain, s * 27.6f, s * 5.4f, turn, side + " village watchtower");
                PlaceGrass(grass, terrain, s * 13.4f, s * 14.6f, 5f, 4.5f, side + " village grass");
                PlaceGrass(grass, terrain, s * 38.6f, s * 28.4f, 8f, 5f, side + " corner grass");
                PlaceGrass(grass, terrain, s * 47.4f, s * 3f, 6f, 4.5f, side + " river grass");
                BrickWall(rig, terrain, s * 28f, s * 23.4f, false, 4, "Brick_Light", "Brick_Mid", side + " village brick wall");
                Place("Barrel_Explosive", props, terrain, s * 26.6f, s * 11.4f, 30f);
                Place("Barrel_Explosive", props, terrain, s * 30.4f, s * 25f, 70f);
                Place("Crate_Wood", props, terrain, s * 16f, s * 22.6f, 20f);
                Place("Crate_Wood", props, terrain, s * 39.6f, s * 5f, 45f);
                foreach (Vector2 t in new[] { new Vector2(50f, 30f), new Vector2(44f, 33f), new Vector2(31f, 33f), new Vector2(16f, 33f), new Vector2(11f, 26f), new Vector2(52f, 6f), new Vector2(33f, 2.4f), new Vector2(51.4f, 24f), new Vector2(23f, -1f) })
                    TreeAt(trees, terrain, s * t.x, s * t.y);

                // ---- the fort: steel all around, a gap in the middle of every side, a tower of earth inside
                foreach (float e in new[] { -1f, 1f })
                {
                    SteelWall(steel, terrain, s * (-28f + e * 5.4f), s * 29f, 0f, 6f, side + " fort wall north");
                    SteelWall(steel, terrain, s * (-28f + e * 5.4f), s * 15f, 0f, 6f, side + " fort wall south");
                    SteelWall(steel, terrain, s * (-28f + e * 8.6f), s * 25.8f, 90f, 5f, side + " fort wall");
                    SteelWall(steel, terrain, s * (-28f + e * 8.6f), s * 18.2f, 90f, 5f, side + " fort wall");
                }
                AccessAt(access, terrain, "Ladder", s * -28f, s * 18f, side + " fort ladder");
                foreach (Vector2 c in new[] { new Vector2(-28f, 22.4f), new Vector2(-34f, 26.4f), new Vector2(-22f, 17.6f), new Vector2(-45f, 26f), new Vector2(-10.6f, 18.4f), new Vector2(-15.4f, 30f), new Vector2(-50f, 17f) })
                    CrateOnce(loot, terrain, s * c.x, s * c.y);
                TowerAt(access, terrain, s * -14f, s * 21.4f, turn, side + " fort watchtower");
                PlaceGrass(grass, terrain, s * -10.6f, s * 25.4f, 6f, 5f, side + " ford grass");
                PlaceGrass(grass, terrain, s * -40.4f, s * 31.4f, 8f, 4f, side + " back grass");
                PlaceGrass(grass, terrain, s * -48f, s * 10.6f, 6f, 4f, side + " west grass");
                BrickWall(rig, terrain, s * -14f, s * 13f, true, 4, "Brick_Orange", "Brick_Orange2", side + " lake brick wall");
                BrickWall(rig, terrain, s * -39.4f, s * 20f, true, 5, "Brick_Orange", "Brick_Orange2", side + " west brick wall");
                Place("Barrel_Explosive", props, terrain, s * -31.6f, s * 17.4f, 10f);
                Place("Barrel_Explosive", props, terrain, s * -18f, s * 26.6f, 50f);
                Place("Crate_Wood", props, terrain, s * -24f, s * 11.6f, 35f);
                foreach (Vector2 t in new[] { new Vector2(-51f, 32f), new Vector2(-52f, 23f), new Vector2(-34f, 33f), new Vector2(-22f, 33.4f), new Vector2(-7f, 32.6f), new Vector2(-32f, 11f), new Vector2(-18f, 9.4f), new Vector2(-37f, 9f) })
                    TreeAt(trees, terrain, s * t.x, s * t.y);

                foreach (Vector2 at in new[] { new Vector2(45f, 29f), new Vector2(13f, 29.6f), new Vector2(50.6f, 1.6f), new Vector2(-50.4f, 13.4f), new Vector2(-46f, 31f), new Vector2(-20.6f, 31.4f), new Vector2(-8f, 14.4f) })
                    starts.Add(Spot(spawns, terrain, "Start " + (starts.Count + 1), s * at.x, s * at.y));
            }
            CrateOnce(loot, terrain, 0f, 0f);
            match.starts = starts.ToArray();
            Keep(match);

            string[] names = { "VIPER", "GHOST", "TANGO", "BRAVO", "COBRA", "HAWK", "WOLF", "BEAR", "FOX", "JOKER", "ROOKIE" };
            FreeForAll(r, terrain, gm, gameCamera, fighters, starts, names);
            BuildHud(r.ui, gm);
            BuildMinimap(r.ui, RoyaleWidth, RoyaleDepth);
            BuildArmorHud(r.ui);
            EndScene(r);
        }

        /// <summary>A loot crate that is there once.</summary>
        static void CrateOnce(Transform parent, DestructibleTerrain terrain, float x, float z)
        {
            GameObject go = Child("Loot crate", parent, new Vector3(x, terrain.SampleHeight(x, z), z));
            go.transform.rotation = Quaternion.Euler(0f, Mathf.Repeat(x * 37f + z * 17f, 90f), 0f);
            CrateSpawner spawner = go.AddComponent<CrateSpawner>();
            spawner.prefab = Prefab("Crate_Supply");
            spawner.comesBack = false;
        }

        /// <summary>You and as many bots as there are names, every one on a team of his own.</summary>
        static void FreeForAll(SceneRoots r, DestructibleTerrain terrain, GameManager gm, GameCamera gameCamera, Transform fighters, List<Transform> starts, string[] names)
        {
            Transform mine = starts[0];
            GameObject player = Place("Soldier_Player", fighters, terrain, mine.position.x, mine.position.z, 90f, "Player");
            var bots = new List<Soldier>();
            string[] kinds = { "Assault", "Medic", "Engineer", "Sniper", "Heavy" };
            var classes = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                Soldier s = PlaceBot("Soldier_Bot", fighters, terrain, starts[(i + 1) % starts.Count], names[i], BotRole.Hunter, Teams.Enemy + i);
                if (s == null) continue;
                s.homeSpawn = null;
                Keep(s);
                bots.Add(s);
                classes.Add(kinds[i % kinds.Length]);
            }
            AssignClasses(bots, classes.ToArray());
            WirePlayerAim(r.gameplay, player);
            gm.player = player != null ? player.GetComponent<Soldier>() : null;
            gm.bots = bots.ToArray();
            gm.playerSpawn = mine;
            gm.botSpawns = starts.ToArray();
            Keep(gm);
            FocusCamera(gameCamera, player);
        }

        static SceneRoots BeginNew(string path)
        {
            if (!File.Exists(path)) AssetDatabase.CopyAsset(File.Exists(FloodScenePath) ? FloodScenePath : ExperimentalScenePath, path);
            return BeginScene(path);
        }

        // ------------------------------------------------------------------ gun race

        static readonly string[] RaceGuns = { "Pistol", "SMG", "Shotgun", "Rifle", "MachineGun", "Sniper", "RocketLauncher", "Minigun" };

        static TerrainStamp[] RaceGround()
        {
            var half = new[]
            {
                River("North stream", -3.4f, 19f, -1.6f, 9f),
                Rock("West rock", -13.6f, 8.6f, 4f, 2.4f, 20f, 1.8f),
                Hill("West hill", -15.4f, -9.4f, 2.4f, 1.4f, 3.2f),
            };
            var all = new List<TerrainStamp>();
            foreach (TerrainStamp s in half)
            {
                all.Add(s);
                all.Add(Twin(s));
            }
            all.Add(RoundPlateau("Middle", 0f, 0f, 8f, 2f));
            return all.ToArray();
        }

        [MenuItem("LittleSoilders/Scenes/Build Gun Race", priority = 32)]
        public static void BuildGunRaceScene()
        {
            SceneRoots r = BeginNew(RaceScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras);
            DestructibleTerrain terrain = BuildTerrain(r.environment, RaceGround());
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            gm.defaultHoleMode = HoleMode.Water;
            gm.defaultDigDepth = 0.5f;
            gm.defaultLiquidDepth = 0.6f;
            gm.playerRespawnDelay = 1.8f;
            gm.botRespawnDelay = 2.2f;
            gm.crateItem = null;
            gm.crateItemChance = 0f;
            // only the gun of the list counts: no dynamite either
            gm.classBomb = null;
            Keep(gm);
            AddManager<NavGrid>(r.managers, "NavGrid");
            GunRaceMatch match = AddManager<GunRaceMatch>(r.managers, "GunRaceMatch");
            match.restartDelay = 14f;
            match.guns = RaceGuns.Select(Weapon).ToArray();

            Transform walls = Child("Walls (carvable, no physics)", r.environment, Vector3.zero).transform;
            Transform steel = Child("Steel walls (nothing breaks them)", r.environment, Vector3.zero).transform;
            Transform trees = Child("Trees", r.environment, Vector3.zero).transform;
            Transform bricks = Child("Brick walls (physics)", r.environment, Vector3.zero).transform;
            Transform grass = Child("Grass", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform access = Child("Ladders and watchtowers", r.gameplay, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;
            var rig = new CtfRig { bricks = bricks };
            var starts = new List<Transform>();
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? 1f : -1f, turn = k == 0 ? 0f : 180f;
                AccessAt(access, terrain, "Ladder", s * -4.6f, 0f, "Ladder");
                PlaceWall("CarvableWall", walls, terrain, s * -9f, s * -3.4f, 90f, 5f);
                PlaceWall("CarvableWall_Orange", walls, terrain, s * -18.4f, s * 2.6f, 0f, 5.4f);
                PlaceWall("CarvableWall_Orange", walls, terrain, s * -8.4f, s * 13.4f, 90f, 4.6f);
                SteelWall(steel, terrain, s * -20.6f, s * -5.4f, 90f, 4f);
                BrickWall(rig, terrain, s * -7f, s * -10.6f, false, 5, "Brick_Light", "Brick_Mid", "Brick wall");
                PlaceGrass(grass, terrain, s * -20.4f, s * 11.6f, 6f, 4.5f);
                PlaceGrass(grass, terrain, s * -8.6f, s * 5.4f, 5f, 4f);
                PlaceGrass(grass, terrain, s * -9f, s * -15f, 7f, 3.6f);
                TowerAt(access, terrain, s * -22.4f, s * 6f, turn + 90f);
                Place("Barrel_Explosive", props, terrain, s * -13f, s * 1.6f, 20f);
                Place("Barrel_Explosive", props, terrain, s * -4f, s * -7.6f, 60f);
                Place("Crate_Wood", props, terrain, s * -15.6f, s * 14.6f, 30f);
                foreach (Vector2 t in new[] { new Vector2(-25f, 16f), new Vector2(-25.4f, -1.6f), new Vector2(-24f, -15.6f), new Vector2(-12f, 17f) })
                    TreeAt(trees, terrain, s * t.x, s * t.y);
                foreach (Vector2 at in new[] { new Vector2(-24.4f, 1.6f), new Vector2(-21.6f, 15.4f), new Vector2(-10.6f, 10f), new Vector2(-22f, -11.6f), new Vector2(-12.6f, -4.6f), new Vector2(-3f, -16f) })
                    starts.Add(Spot(spawns, terrain, "Start " + (starts.Count + 1), s * at.x, s * at.y));
            }
            match.starts = starts.ToArray();
            Keep(match);
            // seven bots, spread over the places
            var spread = new List<Transform> { starts[0], starts[6], starts[3], starts[9], starts[1], starts[7], starts[5], starts[11] };
            FreeForAll(r, terrain, gm, gameCamera, fighters, spread, new[] { "VIPER", "GHOST", "TANGO", "COBRA", "HAWK", "WOLF", "JOKER" });
            BuildHud(r.ui, gm);
            BuildMinimap(r.ui, TerrainWidth, TerrainDepth);
            BuildRaceBar(r.ui, match);
            EndScene(r);
        }

        // ------------------------------------------------------------------ HUD

        /// <summary>Next to the map: how near the camera is. One setting for every camera, remembered on the device.</summary>
        static void BuildZoomSlider(Transform root)
        {
            RectTransform box = UiRect("ZoomSlider", root);
            Put(box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(344f, -124f), new Vector2(60f, 216f));
            var group = box.gameObject.AddComponent<CanvasGroup>();
            Image near = Img("Near", box, Gui("Icon_Pictoicon_Zoomin"), Color.white);
            Put(near.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(30f, 30f));
            Image far = Img("Far", box, Gui("Icon_Pictoicon_Zoomout"), Color.white);
            Put(far.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(30f, 30f));
            // the whole strip catches the thumb
            Image area = Img("Bar", box, null, new Color(0f, 0f, 0f, 0f), true);
            area.rectTransform.anchorMin = Vector2.zero;
            area.rectTransform.anchorMax = Vector2.one;
            area.rectTransform.offsetMin = new Vector2(0f, 34f);
            area.rectTransform.offsetMax = new Vector2(0f, -34f);
            Image back = Img("Back", area.transform, UiSprite("Rounded"), new Color(0.07f, 0.08f, 0.11f, 0.78f), false, true);
            Upright(back.rectTransform, 14f);
            RectTransform track = UiRect("Track", area.transform);
            Upright(track, 14f);
            Image fill = Img("Fill", track, UiSprite("Rounded"), Hex("FFC83D"), false, true);
            Stretch(fill.rectTransform, 2f);
            Image mark = Img("Normal", track, null, new Color(1f, 1f, 1f, 0.75f));
            mark.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            mark.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            mark.rectTransform.sizeDelta = new Vector2(8f, 3f);
            RectTransform handles = UiRect("Handles", area.transform);
            Upright(handles, 38f);
            Image handle = Img("Handle", handles, Gui("Switch_Handle_On"), Color.white, true);
            handle.rectTransform.sizeDelta = new Vector2(0f, 42f);
            handle.preserveAspect = true;
            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.BottomToTop;
            var z = box.gameObject.AddComponent<ZoomSlider>();
            z.slider = slider;
            z.group = group;
            z.normalMark = mark.rectTransform;
        }

        static void Upright(RectTransform t, float width)
        {
            t.anchorMin = new Vector2(0.5f, 0f);
            t.anchorMax = new Vector2(0.5f, 1f);
            t.pivot = new Vector2(0.5f, 0.5f);
            t.anchoredPosition = Vector2.zero;
            t.sizeDelta = new Vector2(width, 0f);
        }

        static Button GuiButton(string name, Transform parent, string sprite, string label, float size, Vector2 anchor, Vector2 pos, Vector2 box, string icon = null)
        {
            Image back = Img(name, parent, Gui(sprite), Color.white, true, true);
            Put(back.rectTransform, anchor, new Vector2(0.5f, 0.5f), pos, box);
            float left = 0f;
            if (icon != null)
            {
                Image i = Img("Icon", back.transform, Gui(icon), Color.white);
                Put(i.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(box.y * 0.62f, 5f), Vector2.one * box.y * 0.46f);
                i.preserveAspect = true;
                left = box.y * 0.72f;
            }
            TextMeshProUGUI t = Txt("Label", back.transform, label, size, Color.white, TextAlignmentOptions.Center);
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = new Vector2(16f + left, 10f);
            t.rectTransform.offsetMax = new Vector2(-16f, 0f);
            t.enableAutoSizing = true;
            t.fontSizeMin = 16f;
            t.fontSizeMax = size;
            var b = back.gameObject.AddComponent<Button>();
            b.targetGraphic = back;
            return b;
        }

        /// <summary>The result, and the two ways on from there.</summary>
        static void BuildMatchEnd(Transform root)
        {
            RectTransform all = UiRect("MatchEnd", root);
            Stretch(all);
            var end = all.gameObject.AddComponent<MatchEnd>();
            end.group = all.gameObject.AddComponent<CanvasGroup>();
            Image ribbon = Img("Ribbon", all, Gui("Title_Flag01_Orange"), Color.white);
            Put(ribbon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 4f), new Vector2(860f, 226f));
            end.ribbon = ribbon.rectTransform;
            end.ribbonImage = ribbon;
            end.wonRibbon = Gui("Title_Flag01_Orange");
            end.lostRibbon = Gui("Title_Flag01_Blue");
            TextMeshProUGUI title = Txt("Title", ribbon.transform, "VICTORY!", 84f, Color.white, TextAlignmentOptions.Center);
            Put(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(760f, 100f));
            title.enableAutoSizing = true;
            title.fontSizeMin = 40f;
            title.fontSizeMax = 84f;
            end.title = title;
            TextMeshProUGUI line = Txt("Line", ribbon.transform, "", 28f, Color.white, TextAlignmentOptions.Center);
            Put(line.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -114f), new Vector2(720f, 40f));
            line.enableAutoSizing = true;
            line.fontSizeMin = 18f;
            line.fontSizeMax = 28f;
            end.line = line;
            Button menu = GuiButton("MenuButton", all, "Button01_145_Blue", "MENU", 40f, new Vector2(0.5f, 0f), new Vector2(-255f, 92f), new Vector2(290f, 116f), "Icon_Pictoicon_Home_0");
            UnityEditor.Events.UnityEventTools.AddPersistentListener(menu.onClick, new UnityEngine.Events.UnityAction(end.Menu));
            Button again = GuiButton("AgainButton", all, "Button01_145_Yellow", "PLAY AGAIN", 42f, new Vector2(0.5f, 0f), new Vector2(155f, 92f), new Vector2(480f, 116f), "Icon_Pictoicon_Control_Play");
            UnityEditor.Events.UnityEventTools.AddPersistentListener(again.onClick, new UnityEngine.Events.UnityAction(end.Again));
            end.again = again.GetComponentInChildren<TextMeshProUGUI>();
        }

        static void BuildArmorHud(Transform ui)
        {
            Transform root = ui.Find("HUD");
            if (root == null) return;
            // between the health bar and the map
            RectTransform box = UiRect("Armor", root);
            Put(box, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(476f, -66f), new Vector2(330f, 50f));
            Image vest = Img("Vest", box, Gui("Icon_Pictoicon_Armor"), new Color(1f, 1f, 1f, 0.22f));
            Put(vest.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            vest.preserveAspect = true;
            Image back = Img("Back", box, UiSprite("Rounded"), new Color(0.07f, 0.08f, 0.11f, 0.8f), false, true);
            Put(back.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(98f, 34f));
            RectTransform track = UiRect("Track", back.transform);
            Stretch(track, 4f);
            Image fill = Img("Fill", track, UiSprite("Rounded"), Color.white, false, true);
            Stretch(fill.rectTransform);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            TextMeshProUGUI points = Txt("Points", back.transform, "NO VEST", 20f, Color.white, TextAlignmentOptions.Center);
            Stretch(points.rectTransform);
            Image helmet = Img("Helmet", box, Gui("Icon_Pictoicon_Helmet"), new Color(1f, 1f, 1f, 0.22f));
            Put(helmet.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(156f, 0f), new Vector2(44f, 44f));
            helmet.preserveAspect = true;
            TextMeshProUGUI cut = Txt("Cut", box, "", 24f, Color.white, TextAlignmentOptions.Left);
            Put(cut.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(202f, 0f), new Vector2(70f, 40f));
            var a = box.gameObject.AddComponent<ArmorHud>();
            a.fill = fill.rectTransform;
            a.fillImage = fill;
            a.points = points;
            a.vest = vest;
            a.helmet = helmet;
            a.helmetText = cut;
        }

        /// <summary>The list of guns across the top: how far you are, and how far the best of the others is.</summary>
        static void BuildRaceBar(Transform ui, GunRaceMatch match)
        {
            Transform root = ui.Find("HUD");
            if (root == null) return;
            int n = match.guns.Length;
            const float Step = 92f, Size = 78f;
            float width = (n - 1) * Step;
            RectTransform box = UiRect("GunRaceBar", root);
            Put(box, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(10f, -22f), new Vector2(width + Size, Size));
            // under the messages and the result
            box.SetSiblingIndex(Mathf.Max(0, root.Find("Toast") != null ? root.Find("Toast").GetSiblingIndex() : 0));
            var bar = box.gameObject.AddComponent<GunRaceBar>();
            Image back = Img("Line", box, UiSprite("Rounded"), new Color(0.05f, 0.07f, 0.12f, 0.9f), false, true);
            Put(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 20f));
            RectTransform track = UiRect("Track", back.transform);
            Stretch(track, 3f);
            Image fill = Img("Fill", track, UiSprite("Rounded"), Hex("FFC22E"), false, true);
            Stretch(fill.rectTransform);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.fill = fill.rectTransform;
            bar.slots = new GunRaceBar.Slot[n];
            for (int i = 0; i < n; i++)
            {
                Image card = Img("Gun" + (i + 1), box, Gui("CardFrame07_Bg"), Color.white, false, true);
                Put(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-width * 0.5f + i * Step, 0f), new Vector2(Size, Size));
                Image icon = Img("Icon", card.transform, match.guns[i] != null ? match.guns[i].icon : null, Color.white);
                Stretch(icon.rectTransform, 9f);
                icon.rectTransform.offsetMin += new Vector2(0f, 5f);
                icon.preserveAspect = true;
                Image check = Img("Check", card.transform, Gui("Icon_Pictoicon_Check"), Color.white);
                Put(check.rectTransform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-12f, 16f), new Vector2(34f, 34f));
                check.preserveAspect = true;
                check.gameObject.SetActive(false);
                bar.slots[i] = new GunRaceBar.Slot { root = card.rectTransform, back = card, icon = icon, check = check.gameObject };
            }
            RectTransform rival = UiRect("Rival", box);
            Put(rival, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(120f, 40f));
            Image pin = Img("Pin", rival, UiSprite("Pointer"), Hex("FF4B3E"));
            Put(pin.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(20f, 20f));
            pin.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            TextMeshProUGUI who = Txt("Name", rival, "", 19f, Hex("FF9A90"), TextAlignmentOptions.Top);
            Put(who.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(160f, 26f));
            bar.rival = rival;
            bar.rivalName = who;

            // the line of text of the mode goes under it, without its plate
            Transform mode = root.Find("ModePanel");
            if (mode != null)
            {
                ((RectTransform)mode).anchoredPosition = new Vector2(10f, -72f);
                Transform plate = mode.Find("Back");
                if (plate != null) plate.GetComponent<Image>().enabled = false;
            }
        }
    }
}
