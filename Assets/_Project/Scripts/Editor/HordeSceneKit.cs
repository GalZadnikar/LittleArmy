using System.Collections.Generic;
using System.IO;
using DawnOfPlay.LittleSoilders.Horde;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>What the horde scenes are built from: materials, light, ground, simple boxes, roads, buildings, sounds and the horde itself.</summary>
    static class HordeSceneKit
    {
        const string MaterialFolder = "Assets/_Project/Art/Materials/Horde";
        const string TextureFolder = "Assets/_Project/Art/Textures/Horde";
        const string SoundFolder = "Assets/ThirdParty/Epic Toon FX/Sound/";
        const string OwnSoundFolder = "Assets/_Project/Audio/Generated/";
        const string CityPicture = "Assets/Tiny_Toony_City_Demo/Textures/T_City_Demo.tga";
        const string ArmyPack = "Assets/CartoonArmyUniverse/";

        public static Material Brick { get { return Mat("M_Horde_Brick", new Color(0.5f, 0.24f, 0.24f)); } }
        public static Material Slate { get { return Mat("M_Horde_Slate", new Color(0.27f, 0.3f, 0.42f)); } }
        public static Material Concrete { get { return Mat("M_Horde_Concrete", new Color(0.52f, 0.55f, 0.62f)); } }
        public static Material Stone { get { return Mat("M_Horde_Stone", new Color(0.66f, 0.7f, 0.76f)); } }
        public static Material Water { get { return Mat("M_Horde_Water", new Color(0.25f, 0.7f, 0.95f), 0.8f, false, new Color(0.1f, 0.5f, 0.8f)); } }
        public static Material Pillar { get { return Mat("M_Horde_Pillar", new Color(0.8f, 0.74f, 0.62f)); } }
        public static Material Road { get { return Mat("M_Horde_Road", new Color(0.13f, 0.14f, 0.2f), 0f); } }
        public static Material Leaves { get { return Mat("M_Horde_Leaves", new Color(0.16f, 0.3f, 0.26f)); } }
        public static Material Trunk { get { return Mat("M_Horde_Trunk", new Color(0.3f, 0.24f, 0.22f)); } }

        public static Material Paint(int i)
        {
            switch (i % 3)
            {
                case 0: return Mat("M_Horde_Car_Blue", new Color(0.24f, 0.33f, 0.58f), 0.5f);
                case 1: return Mat("M_Horde_Car_Yellow", new Color(0.62f, 0.54f, 0.28f), 0.5f);
                default: return Mat("M_Horde_Car_White", new Color(0.62f, 0.64f, 0.68f), 0.5f);
            }
        }

        // ------------------------------------------------------------------ the world

        /// <summary>An empty scene with the evening light and a paved ground.</summary>
        public static Scene Begin(Vector2 centre, Vector2 size)
        {
            EnsureFolder(MaterialFolder);
            EnsureFolder(TextureFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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

            // one material per size, because the paving repeats with it
            Material paving = Mat("M_Horde_Ground_" + Mathf.RoundToInt(size.x) + "x" + Mathf.RoundToInt(size.y), new Color(0.2f, 0.23f, 0.33f), 0.05f);
            paving.SetTexture("_BaseMap", Picture("T_Horde_Ground", 256, (x, y) =>
            {
                bool line = x < 3 || y < 3 || x >= 253 || y >= 253;
                bool half = Mathf.Abs(x - 128) < 1 || Mathf.Abs(y - 128) < 1;
                return line ? 0.72f : (half ? 0.9f : 1f);
            }));
            paving.SetTextureScale("_BaseMap", size / 4f);
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(centre.x, 0f, centre.y);
            ground.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = paving;
            ground.isStatic = true;
            return scene;
        }

        public static GameObject Box(Transform parent, string name, float x, float z, float sizeX, float sizeZ, float height, float turn, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = new Vector3(x, height * 0.5f, z);
            box.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            box.transform.localScale = new Vector3(sizeX, height, sizeZ);
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            box.isStatic = true;
            return box;
        }

        public static GameObject Cylinder(Transform parent, string name, float x, float z, float radius, float height, Material material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.position = new Vector3(x, height * 0.5f, z);
            cylinder.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            cylinder.GetComponent<MeshRenderer>().sharedMaterial = material;
            cylinder.isStatic = true;
            return cylinder;
        }

        /// <summary>The same box without a collider: only to look at.</summary>
        static void Trim(Transform parent, string name, float x, float y, float z, float sizeX, float sizeY, float sizeZ, float turn, Material material)
        {
            GameObject trim = Box(parent, name, x, z, sizeX, sizeZ, sizeY, turn, material);
            Object.DestroyImmediate(trim.GetComponent<Collider>());
            trim.transform.position = new Vector3(x, y, z);
        }

        // ---- solid things: nobody can break these, the horde has to find its way around or squeeze through between two of them.
        // All of them have a light edge on top, so they do not look like the buildings that can be taken

        /// <summary>A straight wall that fills this rectangle.</summary>
        public static void Wall(Transform parent, float x0, float z0, float x1, float z1, float height = 2.2f)
        {
            float x = (x0 + x1) * 0.5f, z = (z0 + z1) * 0.5f, sizeX = Mathf.Abs(x1 - x0), sizeZ = Mathf.Abs(z1 - z0);
            Box(parent, "Wall", x, z, sizeX, sizeZ, height, 0f, Concrete);
            Trim(parent, "Wall Top", x, height, z, sizeX + 0.16f, 0.16f, sizeZ + 0.16f, 0f, Stone);
        }

        public static void Hedge(Transform parent, float x0, float z0, float x1, float z1)
        {
            float x = (x0 + x1) * 0.5f, z = (z0 + z1) * 0.5f, sizeX = Mathf.Abs(x1 - x0), sizeZ = Mathf.Abs(z1 - z0);
            Box(parent, "Hedge", x, z, sizeX, sizeZ, 1.5f, 0f, Leaves);
            Trim(parent, "Hedge Foot", x, 0.15f, z, sizeX + 0.2f, 0.3f, sizeZ + 0.2f, 0f, Concrete);
        }

        /// <summary>A shipping container, 2.5 x 6.2 m. Two of them side by side make an alley.</summary>
        public static void Container(Transform parent, float x, float z, float turn, int paint)
        {
            Box(parent, "Container", x, z, 2.5f, 6.2f, 2.6f, turn, Paint(paint));
            Vector3 along = Quaternion.Euler(0f, turn, 0f) * Vector3.forward;
            for (int i = -1; i <= 1; i++) Trim(parent, "Container Rib", x + along.x * i * 2.95f, 1.33f, z + along.z * i * 2.95f, 2.62f, 2.7f, 0.22f, turn, Stone);
        }

        public static void Planter(Transform parent, float x, float z, float size)
        {
            Box(parent, "Planter", x, z, size, size, 0.7f, 0f, Stone);
            Trim(parent, "Bush", x, 1f, z, size * 0.8f, 0.8f, size * 0.8f, 0f, Leaves);
        }

        public static void Column(Transform parent, float x, float z)
        {
            Cylinder(parent, "Pillar", x, z, 0.58f, 3f, Pillar);
            Trim(parent, "Pillar Top", x, 3.05f, z, 1.45f, 0.22f, 1.45f, 0f, Stone);
        }

        public static void Monument(Transform parent, float x, float z, float radius)
        {
            Cylinder(parent, "Monument", x, z, radius, 0.7f, Stone);
            Cylinder(parent, "Monument Middle", x, z, radius * 0.62f, 1.5f, Concrete);
            Trim(parent, "Monument Stone", x, 3f, z, radius * 0.55f, 3.2f, radius * 0.55f, 45f, Stone);
        }

        public static void Bus(Transform parent, float x, float z, float turn)
        {
            Box(parent, "Bus", x, z, 2.4f, 9f, 2.7f, turn, Paint(1));
            Trim(parent, "Bus Windows", x, 1.9f, z, 2.46f, 0.7f, 8.2f, turn, Slate);
            Trim(parent, "Bus Top", x, 2.72f, z, 2.2f, 0.1f, 8.6f, turn, Stone);
        }

        public static void Fountain(Transform parent, float x, float z, float radius)
        {
            Cylinder(parent, "Fountain", x, z, radius, 0.9f, Stone);
            Cylinder(parent, "Fountain Core", x, z, radius * 0.28f, 2.4f, Stone);
            GameObject pool = Cylinder(parent, "Fountain Water", x, z, radius * 0.875f, 0.04f, Water);
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.position = new Vector3(x, 0.93f, z);
        }

        /// <summary>Only the trunk is in the way.</summary>
        public static void Tree(Transform parent, float x, float z, float size)
        {
            Cylinder(parent, "Tree", x, z, 0.35f * size, 2f * size, Trunk);
            GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crown.name = "Leaves";
            Object.DestroyImmediate(crown.GetComponent<Collider>());
            crown.transform.SetParent(parent, false);
            crown.transform.position = new Vector3(x, 2.7f * size, z);
            crown.transform.localScale = new Vector3(2.7f, 2.3f, 2.7f) * size;
            crown.GetComponent<MeshRenderer>().sharedMaterial = Leaves;
            crown.isStatic = true;
        }

        /// <summary>A flat strip on the ground, nothing to bump into.</summary>
        public static GameObject Strip(Transform parent, string name, float x, float z, float sizeX, float sizeZ, float y, Material material)
        {
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Quad);
            strip.name = name;
            Object.DestroyImmediate(strip.GetComponent<Collider>());
            strip.transform.SetParent(parent, false);
            // the picture runs along the longer side
            bool turned = sizeX > sizeZ;
            strip.transform.position = new Vector3(x, y, z);
            strip.transform.rotation = Quaternion.Euler(90f, turned ? 90f : 0f, 0f);
            strip.transform.localScale = turned ? new Vector3(sizeZ, sizeX, 1f) : new Vector3(sizeX, sizeZ, 1f);
            MeshRenderer renderer = strip.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            strip.isStatic = true;
            return strip;
        }

        /// <summary>Asphalt with a broken line in the middle, for a street this long.</summary>
        public static Material Street(float length)
        {
            Material material = Mat("M_Horde_Street_" + Mathf.RoundToInt(length), new Color(0.36f, 0.385f, 0.55f), 0f); // the lines are the bright part of the picture
            material.SetTexture("_BaseMap", Picture("T_Horde_Street", 128, (x, y) =>
            {
                if ((x > 3 && x < 6) || (x > 121 && x < 124)) return 2.2f;
                return Mathf.Abs(x - 64) < 2 && y > 24 && y < 88 ? 2.4f : 1f;
            }));
            material.SetTextureScale("_BaseMap", new Vector2(1f, length / 8f));
            return material;
        }

        // ------------------------------------------------------------------ roads and buildings

        public static HordeRoads Roads(Transform parent, string name, List<Vector2> points, List<Vector2Int> links, params int[] gates)
        {
            HordeRoads roads = new GameObject(name).AddComponent<HordeRoads>();
            roads.transform.SetParent(parent, false);
            roads.points = new Transform[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                roads.points[i] = new GameObject("R" + i).transform;
                roads.points[i].SetParent(roads.transform, false);
                roads.points[i].position = new Vector3(points[i].x, 0f, points[i].y);
            }
            roads.links = links.ToArray();
            roads.gates = gates;
            return roads;
        }

        public static HordeBuilding Building(Transform parent, string title, float x, float z, Vector3 size, float roofRise, int floors, int needed, int people, float seconds, Color wall, Color windows, Color roof)
        {
            HordeBuilding b = new GameObject(title).AddComponent<HordeBuilding>();
            b.transform.SetParent(parent, false);
            b.transform.position = new Vector3(x, 0f, z);
            b.title = title;
            b.size = size;
            b.roofRise = roofRise;
            b.floors = floors;
            b.zombiesNeeded = needed;
            b.people = people;
            b.secondsToFall = seconds;
            b.wall = wall;
            b.windows = windows;
            b.roof = roof;

            // only for the scene view; the game draws the building itself
            GameObject preview = GameObject.CreatePrimitive(PrimitiveType.Cube);
            preview.name = "Preview";
            Object.DestroyImmediate(preview.GetComponent<Collider>());
            preview.transform.SetParent(b.transform, false);
            preview.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            preview.transform.localScale = size;
            preview.GetComponent<MeshRenderer>().sharedMaterial = Pillar;
            b.preview = preview;
            return b;
        }

        /// <summary>For whole houses (HOUSES button): this one is a ready-made model, whole and damaged, from the Cartoon Army pack.</summary>
        public static void Wooden(HordeBuilding b, string whole, string broken)
        {
            b.model = AssetDatabase.LoadAssetAtPath<GameObject>(ArmyPack + "Prefabs/Buildings/" + whole + ".prefab");
            b.broken = AssetDatabase.LoadAssetAtPath<GameObject>(ArmyPack + "Prefabs/Buildings/" + broken + ".prefab");
        }

        // ------------------------------------------------------------------ the horde

        /// <summary>The horde with everything it needs: camera, input, screens, soldiers, cars, buildings, effects, sounds.</summary>
        public static HordeManager Rig(Vector2 centre, Vector2 size, Vector3 start, Transform obstacles, Transform posts, Transform buildings)
        {
            Material[] clothes =
            {
                // dull on purpose: the horde should read as one green mass and the people, police and army as the bright ones
                Mat("M_Zombie_Purple", new Color(0.35f, 0.32f, 0.46f), 0.1f, true),
                Mat("M_Zombie_Teal", new Color(0.22f, 0.36f, 0.4f), 0.1f, true),
                Mat("M_Zombie_Orange", new Color(0.44f, 0.33f, 0.27f), 0.1f, true),
                Mat("M_Zombie_White", new Color(0.5f, 0.51f, 0.5f), 0.1f, true),
                Mat("M_Zombie_Slate", new Color(0.2f, 0.22f, 0.3f), 0.1f, true),
                Mat("M_Zombie_Pink", new Color(0.46f, 0.28f, 0.33f), 0.1f, true),
            };
            Material[] skins =
            {
                Mat("M_Zombie_Skin_A", new Color(0.4f, 0.8f, 0.42f), 0.1f, true),
                Mat("M_Zombie_Skin_B", new Color(0.33f, 0.7f, 0.42f), 0.1f, true),
                Mat("M_Zombie_Skin_C", new Color(0.52f, 0.84f, 0.38f), 0.1f, true),
            };

            GameObject hordeObject = new GameObject("Horde");
            Transform spawn = new GameObject("Spawn").transform;
            spawn.SetParent(hordeObject.transform, false);
            spawn.position = start;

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
            cameraObject.transform.position = start - cameraObject.transform.forward * 42f;

            HordeManager horde = hordeObject.AddComponent<HordeManager>();
            HordeInput input = hordeObject.AddComponent<HordeInput>();
            HordeHud hud = hordeObject.AddComponent<HordeHud>();
            HordeSigns signs = hordeObject.AddComponent<HordeSigns>();
            HordeThreats threats = hordeObject.AddComponent<HordeThreats>();
            HordeVehicles vehicles = hordeObject.AddComponent<HordeVehicles>();
            HordeBuildings taking = hordeObject.AddComponent<HordeBuildings>();
            HordeEffects effects = hordeObject.AddComponent<HordeEffects>();

            horde.worldSize = size;
            horde.worldCenter = centre;
            horde.crowdMaterial = ShaderMaterial("M_Horde_Crowd", "LittleSoilders/HordeCrowd");
            horde.blobMaterial = Mat("M_Horde_Blob", new Color(0.09f, 0.1f, 0.16f), 0f, true, null, true);
            horde.control = HordeControl.Group;
            horde.obstaclesRoot = obstacles;
            horde.spawnPoint = spawn;
            horde.clothes = clothes;
            horde.skins = skins;
            horde.alphaClothes = Mat("M_Zombie_Alpha_Clothes", new Color(0.1f, 0.35f, 0.16f), 0.2f, false, new Color(0.02f, 0.25f, 0.06f));
            horde.alphaSkin = Mat("M_Zombie_Alpha_Skin", new Color(0.4f, 1f, 0.5f), 0.2f, false, new Color(0.25f, 1.4f, 0.4f));
            horde.zombie = HordeActorBaker.Load("Zombie");
            horde.zombiePolice = HordeActorBaker.Load("Zombie Police");
            horde.zombieArmy = HordeActorBaker.Load("Zombie Soldier");
            horde.citizens = new[] { HordeActorBaker.Load("Citizen A"), HordeActorBaker.Load("Citizen B"), HordeActorBaker.Load("Citizen C") };
            horde.policeman = HordeActorBaker.Load("Policeman");
            horde.rifleman = HordeActorBaker.Load("Soldier Rifle");
            horde.bazookaman = HordeActorBaker.Load("Soldier Bazooka");
            horde.maxCount = 3000;
            horde.markerMaterial = Mat("M_Horde_Marker", new Color(0.3f, 1f, 0.45f), 0f, false, null, true);
            horde.policeColor = new Color(0.16f, 0.36f, 0.9f);
            horde.armyColor = new Color(0.74f, 0.6f, 0.36f);
            horde.bazookaColor = new Color(0.82f, 0.36f, 0.16f);
            horde.input = input;
            horde.cameraTransform = cameraObject.transform;
            horde.threats = threats;
            horde.vehicles = vehicles;
            horde.buildings = taking;
            horde.effects = effects;
            horde.signs = signs;
            threats.postsRoot = posts;
            taking.root = buildings;
            taking.houseMaterial = House;
            effects.zoneMaterial = ShaderMaterial("M_Horde_Zone", "LittleSoilders/HordeZone");
            signs.horde = horde;
            input.horde = horde;
            input.hud = hud;
            hud.horde = horde;
            hud.input = input;
            hordeCamera.horde = horde;
            Sounds(hordeObject.transform);
            Helicopter(horde, hud);
            return horde;
        }

        /// <summary>A demo that nothing else needs, see HordeHelicopter.</summary>
        public static void Helicopter(HordeManager horde, HordeHud hud)
        {
            HordeHelicopter h = new GameObject("Helicopter (demo)").AddComponent<HordeHelicopter>();
            h.horde = horde;
            h.hud = hud;
            h.body = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Meshes/Heli_Body.asset");
            h.rotor = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Meshes/Heli_Rotor.asset");
            h.tailRotor = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Meshes/Heli_TailRotor.asset");
            h.policeLook = AssetDatabase.LoadAssetAtPath<Material>(ArmyPack + "Materials/Navi/Helicopter_Blue.mat");
            h.armyLook = AssetDatabase.LoadAssetAtPath<Material>(ArmyPack + "Materials/Navi/Helicopter_Green.mat");
        }

        static void Sounds(Transform parent)
        {
            GameObject go = new GameObject("Sfx");
            go.transform.SetParent(parent, false);
            Sfx sfx = go.AddComponent<Sfx>();
            sfx.voices = 24;
            sfx.entries = new[]
            {
                S(SfxId.ShotPistol, 0.5f, 1.2f, 1.32f, 0.05f, "etfx_shoot_pistol02"),
                S(SfxId.ShotRifle, 0.45f, 0.9f, 1.02f, 0.04f, "etfx_shoot_pistol02", "etfx_shoot_pistol03"),
                S(SfxId.ShotRocket, 0.8f, 0.95f, 1.05f, 0.05f, "etfx_shoot_rocket", "etfx_shoot_rocket02", "etfx_shoot_rocket03"),
                S(SfxId.ShotTank, 0.9f, 0.55f, 0.62f, 0.1f, "etfx_shoot_rocket03"),
                S(SfxId.ExplosionSmall, 0.8f, 0.92f, 1.08f, 0.05f, "etfx_explosion_grenade"),
                S(SfxId.ExplosionBig, 0.9f, 0.88f, 1.05f, 0.06f, "etfx_explosion_rocket", "etfx_explosion_rocket2"),
                S(SfxId.ExplosionHuge, 1f, 0.9f, 1f, 0.2f, "etfx_explosion_nuke"),
                S(SfxId.ImpactHard, 0.6f, 0.9f, 1.2f, 0.06f, "etfx_impact_metal01", "etfx_impact_metal02", "etfx_impact_metal03"),
                S(SfxId.HitBody, 0.5f, 0.9f, 1.2f, 0.05f, "etfx_target_hit"),
                S(SfxId.Pickup, 0.55f, 1.1f, 1.4f, 0.05f, "etfx_pop_balloon"),
                S(SfxId.BrickBreak, 0.6f, 0.7f, 0.95f, 0.07f, "etfx_explosion_bullet"),
                S(SfxId.Alert, 0.8f, 1f, 1f, 0.4f, "ls_alert"),
                S(SfxId.Claimed, 0.9f, 1f, 1f, 0.3f, "ls_claimed"),
                S(SfxId.TreeFall, 0.9f, 0.92f, 1.08f, 0.1f, "ls_treefall"),
                S(SfxId.StepUp, 0.8f, 1f, 1f, 0.05f, "ls_stepup"),
                S(SfxId.StepDown, 0.7f, 1f, 1f, 0.05f, "ls_stepdown"),
            };
        }

        static SfxEntry S(SfxId id, float volume, float pitchMin, float pitchMax, float gap, params string[] clips)
        {
            List<AudioClip> found = new List<AudioClip>();
            foreach (string clip in clips)
            {
                AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>((clip.StartsWith("ls_") ? OwnSoundFolder : SoundFolder) + clip + ".wav");
                if (c != null) found.Add(c);
                else Debug.LogWarning("Horde scene: sound not found: " + clip);
            }
            return new SfxEntry { id = id, volume = volume, pitchMin = pitchMin, pitchMax = pitchMax, minInterval = gap, clips = found.ToArray() };
        }

        // ------------------------------------------------------------------ assets

        /// <summary>For whole houses: the picture of the Toony Tiny City demo, and cracks made in code.</summary>
        public static Material House
        {
            get
            {
                Material material = ShaderMaterial("M_Horde_House", "LittleSoilders/HordeHouse");
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(CityPicture));
                material.SetTexture("_Cracks", Cracks());
                material.SetFloat("_Bright", 1.9f);
                return material;
            }
        }

        /// <summary>Red = how far it is to the nearest crack, green = when this one opens. It can be laid side by side.</summary>
        static Texture2D Cracks()
        {
            string path = TextureFolder + "/T_Horde_Cracks.png";
            if (!File.Exists(path))
            {
                const int Size = 256, Cells = 30, Grid = 4;
                System.Random random = new System.Random(11);
                Vector2[] cells = new Vector2[Cells];
                for (int i = 0; i < Cells; i++) cells[i] = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
                float[] late = new float[Grid * Grid];
                for (int i = 0; i < late.Length; i++) late[i] = (float)random.NextDouble();
                Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        Vector2 p = new Vector2(x, y) / Size;
                        p += new Vector2(Mathf.Sin(p.y * Mathf.PI * 14f), Mathf.Sin(p.x * Mathf.PI * 18f)) * 0.012f; // no straight lines
                        float first = 9f, second = 9f;
                        foreach (Vector2 cell in cells)
                        {
                            Vector2 d = p - cell;
                            float far = new Vector2(d.x - Mathf.Round(d.x), d.y - Mathf.Round(d.y)).magnitude;
                            if (far < first)
                            {
                                second = first;
                                first = far;
                            }
                            else if (far < second) second = far;
                        }
                        float gx = x * Grid / (float)Size, gy = y * Grid / (float)Size;
                        int ix = (int)gx, iy = (int)gy, jx = (ix + 1) % Grid, jy = (iy + 1) % Grid;
                        float tx = Mathf.SmoothStep(0f, 1f, gx - ix), ty = Mathf.SmoothStep(0f, 1f, gy - iy);
                        float when = Mathf.Lerp(Mathf.Lerp(late[iy * Grid + ix], late[iy * Grid + jx], tx), Mathf.Lerp(late[jy * Grid + ix], late[jy * Grid + jx], tx), ty);
                        texture.SetPixel(x, y, new Color(Mathf.Clamp01((second - first) * 6f), 0.06f + when * 0.9f, 0f, 1f));
                    }
                }
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.sRGBTexture = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material ShaderMaterial(string name, string shader)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(material, path);
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Mat(string name, Color color, float smoothness = 0.15f, bool instanced = false, Color? emission = null, bool unlit = false)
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
            if (!unlit)
            {
                material.SetFloat("_Smoothness", smoothness);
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

        /// <summary>A grey picture made in code, once. Values above 1 are brighter than the material's colour, up to 2.5.</summary>
        static Texture2D Picture(string name, int size, System.Func<int, int, float> pixel)
        {
            string path = TextureFolder + "/" + name + ".png";
            if (!File.Exists(path))
            {
                Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                float most = 1f;
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) most = Mathf.Max(most, pixel(x, y));
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float v = pixel(x, y) / most;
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
