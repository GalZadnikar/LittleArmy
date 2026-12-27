using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Capture the flag in three stages (26 Dec 2026). Each one tries a different answer to "run in, grab it, run home":
    /// 1 Three Lanes: a big piece of high ground in the middle, a lane on each side of it.
    /// 2 Fortress: every flag stands in a closed keep; you blast your way in (everyone carries dynamite).
    /// 3 Hidden Flag: a river splits the map, and every flag stands at one of three spots and moves after a capture.
    /// The same in all three: no guns on the ground but loot crates, a minimap, a flag you have to find first, watchtowers, trees,
    /// a few steel walls, and fighters who come back in the middle of their half, never beside their flag.
    /// Stages 1 and 3 have the vehicle mission: a tank or a helicopter drops somewhere in the middle and has to be claimed.
    /// </summary>
    public static partial class LSBuilder
    {
        public const string FortressScenePath = Root + "/Scenes/GameFortress.unity";
        public const string RiverScenePath = Root + "/Scenes/GameRiver.unity";

        [MenuItem("LittleSoilders/Scenes/Build Flag Stage 1 (Three Lanes)", priority = 34)]
        public static void BuildGameScene()
        {
            BuildCtfScene(GameScenePath, 1);
        }

        [MenuItem("LittleSoilders/Scenes/Build Flag Stage 2 (Fortress)", priority = 34)]
        public static void BuildFortressScene()
        {
            BuildCtfScene(FortressScenePath, 2);
        }

        [MenuItem("LittleSoilders/Scenes/Build Flag Stage 3 (Hidden Flag)", priority = 34)]
        public static void BuildRiverScene()
        {
            BuildCtfScene(RiverScenePath, 3);
        }

        static void BuildCtfScene(string path, int stage)
        {
            if (!File.Exists(path)) AssetDatabase.CopyAsset(File.Exists(GameScenePath) ? GameScenePath : ExperimentalScenePath, path);
            var scene = OpenScene(path);
            Transform setup = FindOrCreateRoot("--- SETUP ---");
            Transform managers = FindOrCreateChild(setup, "Managers");
            Transform lighting = FindOrCreateChild(setup, "Lighting");
            Transform cameras = FindOrCreateChild(setup, "Cameras");
            Transform environment = FindOrCreateRoot("Environment");
            Transform gameplay = FindOrCreateRoot("Gameplay");
            Transform ui = FindOrCreateRoot("UI");
            Transform dynamic = FindOrCreateRoot("_Dynamic");
            ClearChildren(managers);
            ClearChildren(environment);
            ClearChildren(gameplay);
            ClearChildren(ui);
            ClearChildren(dynamic);
            BuildLighting(lighting);

            GameCamera gameCamera = BuildCamera(cameras, CtfWidth, CtfDepth);
            TerrainStamp[] ground = stage == 2 ? FortressGround() : stage == 3 ? RiverGround() : LanesGround();
            DestructibleTerrain terrain = BuildTerrain(environment, ground, CtfWidth, CtfDepth);

            GameManager gm = BuildManagers(managers, dynamic);
            gm.playerRespawnDelay = 3f;
            gm.botRespawnDelay = 4.5f;
            // loot crates are a gamble: empty or a gun (or an ammo box, with limited ammo); the better the gun, the rarer it is
            gm.lootTable = new[]
            {
                Weapon("Rifle"), Weapon("Shotgun"), Weapon("SMG"), Weapon("MachineGun"), Weapon("Grenade"),
                Weapon("Sniper"), Weapon("GrenadeLauncher"), Weapon("RocketLauncher"), Weapon("Minigun")
            };
            // (a hand grenade is what everyone carries anyway, except in the fortress, where it is dynamite)
            if (stage != 2) gm.lootTable = System.Array.FindAll(gm.lootTable, w => w != null && !w.consumable);
            gm.lootTierWeight = new[] { 30f, 11f, 6f, 2.5f };
            gm.lootNothing = 0.3f;
            gm.lootAmmo = 0.08f;

            var navGo = new GameObject("NavGrid");
            navGo.transform.SetParent(managers, false);
            navGo.AddComponent<NavGrid>();

            var matchGo = new GameObject("CtfMatch");
            matchGo.transform.SetParent(managers, false);
            CtfMatch match = matchGo.AddComponent<CtfMatch>();
            match.carrierSpeed = 0.8f;
            match.flagHidden = true;

            if (stage == 2) BuildFortressWorld(environment, gameplay, terrain, gm, match, gameCamera);
            else if (stage == 3) BuildRiverWorld(environment, gameplay, terrain, gm, match, gameCamera);
            else BuildLanesWorld(environment, gameplay, terrain, gm, match, gameCamera);

            BuildHud(ui, gm);
            BuildMinimap(ui, CtfWidth, CtfDepth);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ------------------------------------------------------------------ shared by the three stages

        class CtfRig
        {
            public Transform walls, steel, trees, bricks, grass, props, access, bases, pickups, spawns, fighters;
            public Transform managers;
            public readonly List<Transform>[] teamSpawns = { new List<Transform>(), new List<Transform>() };
        }

        static CtfRig CtfFolders(Transform environment, Transform gameplay, CtfMatch match)
        {
            var r = new CtfRig();
            r.walls = Child("Walls (carvable, no physics)", environment, Vector3.zero).transform;
            r.steel = Child("Steel walls (nothing breaks them)", environment, Vector3.zero).transform;
            r.trees = Child("Trees", environment, Vector3.zero).transform;
            r.bricks = Child("Brick walls (physics)", environment, Vector3.zero).transform;
            r.grass = Child("Grass", environment, Vector3.zero).transform;
            r.props = Child("Props", environment, Vector3.zero).transform;
            r.access = Child("Ladders, lifts and watchtowers", gameplay, Vector3.zero).transform;
            r.bases = Child("Bases", gameplay, Vector3.zero).transform;
            r.pickups = Child("Loot", gameplay, Vector3.zero).transform;
            r.spawns = Child("SpawnPoints", gameplay, Vector3.zero).transform;
            r.fighters = Child("Fighters", gameplay, Vector3.zero).transform;
            r.managers = match.transform.parent;
            match.bases = new Transform[2];
            match.flags = new Flag[2];
            return r;
        }

        static string SideName(int team)
        {
            return team == Teams.Player ? "Blue" : "Red";
        }

        /// <summary>
        /// One team's end of the map: the ring a carrier has to reach, the flag (on the ring, or on a stand of its own somewhere else)
        /// and the places its fighters stand when the match starts; the first one is the player's.
        /// </summary>
        static Flag CtfBase(CtfRig rig, CtfMatch match, DestructibleTerrain terrain, int team, Vector2 baseAt, Vector2 flagAt, params Vector2[] spawnAt)
        {
            string side = SideName(team);
            Transform baseT = Child(side + " Base", rig.bases, new Vector3(baseAt.x, terrain.SampleHeight(baseAt.x, baseAt.y), baseAt.y)).transform;
            Shape("Zone", "Quad", baseT, new Vector3(0f, 0.09f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * (match.captureRadius * 2f + 0.6f), Mat(team == Teams.Player ? "M_Zone_Blue" : "M_Zone_Red"), false);
            match.bases[team] = baseT;
            Transform stand = baseT;
            if ((flagAt - baseAt).sqrMagnitude > 0.01f) stand = Spot(rig.bases, terrain, side + " Flag Stand", flagAt.x, flagAt.y);
            GameObject flagGo = Place("Flag_" + side, rig.bases, terrain, flagAt.x, flagAt.y, 0f, side + " Flag");
            Flag flag = flagGo.GetComponent<Flag>();
            flag.stand = stand;
            Keep(flag);
            match.flags[team] = flag;
            for (int i = 0; i < spawnAt.Length; i++)
            {
                Transform sp = Child(side + " Spawn " + (i + 1), rig.spawns, new Vector3(spawnAt[i].x, 0f, spawnAt[i].y)).transform;
                sp.rotation = Quaternion.Euler(0f, team == Teams.Player ? 90f : -90f, 0f);
                rig.teamSpawns[team].Add(sp);
            }
            return flag;
        }

        /// <summary>
        /// Where a team comes back after a death (26 Dec, the user: respawns must not be on the flag). Each time the match picks
        /// one of them: away from living enemies and at least 14 m from the own flag. See CtfMatch.PickSpawn.
        /// </summary>
        static void ComeBackAt(CtfRig rig, CtfMatch match, DestructibleTerrain terrain, int team, params Vector2[] at)
        {
            var list = new Transform[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                list[i] = Spot(rig.spawns, terrain, SideName(team) + " comes back " + (i + 1), at[i].x, at[i].y);
                list[i].rotation = Quaternion.Euler(0f, team == Teams.Player ? 90f : -90f, 0f);
            }
            if (team == Teams.Player) match.blueSpawns = list;
            else match.redSpawns = list;
            Keep(match);
        }

        static Transform Spot(Transform parent, DestructibleTerrain terrain, string name, float x, float z)
        {
            return Child(name, parent, new Vector3(x, terrain.SampleHeight(x, z), z)).transform;
        }

        /// <summary>A loot crate that comes back half a minute after it was broken.</summary>
        static void Crate(CtfRig rig, DestructibleTerrain terrain, float x, float z)
        {
            GameObject go = Child("Loot crate", rig.pickups, new Vector3(x, terrain.SampleHeight(x, z), z));
            go.transform.rotation = Quaternion.Euler(0f, Mathf.Repeat(x * 37f + z * 17f, 90f), 0f);
            CrateSpawner spawner = go.AddComponent<CrateSpawner>();
            spawner.prefab = Prefab("Crate_Supply");
        }

        /// <summary>
        /// A wall that takes a while: thicker, armored against bullets (one in <paramref name="bulletsPerBite"/> takes a bite)
        /// and a blast bites <paramref name="explosionBite"/> of its crater out of it (a normal wall: 0.8).
        /// </summary>
        static CarvableBlock StrongWall(string prefab, Transform parent, DestructibleTerrain terrain, float x, float z, float yaw, float length, float thickness, float bulletsPerBite, float explosionBite, string name)
        {
            CarvableBlock b = PlaceWall(prefab, parent, terrain, x, z, yaw, length, name);
            if (b == null) return null;
            b.size = new Vector2(length, thickness);
            b.bulletsPerBite = bulletsPerBite;
            b.explosionBite = explosionBite;
            Keep(b);
            b.Rebuild();
            return b;
        }

        /// <summary>
        /// A wall of loose bricks with its middle at (x, z), three bricks high: bullets knock bricks out of it and a blast sends
        /// them flying. <paramref name="alongZ"/>: it runs north-south instead of east-west.
        /// </summary>
        static void BrickWall(CtfRig rig, DestructibleTerrain terrain, float x, float z, bool alongZ, int length, string brickA, string brickB, string name)
        {
            Transform structure = Structure(name, rig.bricks);
            float half = length * 0.5f;
            if (alongZ) Wall(structure, terrain, x, z - half, 0f, 1f, length, 3, brickA, brickB);
            else Wall(structure, terrain, x - half, z, 1f, 0f, length, 3, brickA, brickB);
        }

        /// <summary>You and two allies against three; the classes; the aim helpers; the camera.</summary>
        static void CtfFighters(CtfRig rig, Transform gameplay, DestructibleTerrain terrain, GameManager gm, GameCamera gameCamera)
        {
            Transform mine = rig.teamSpawns[Teams.Player][0];
            GameObject player = Place("Soldier_Player", rig.fighters, terrain, mine.position.x, mine.position.z, 90f, "Player");
            Soldier playerSoldier = player != null ? player.GetComponent<Soldier>() : null;
            if (playerSoldier != null)
            {
                playerSoldier.homeSpawn = mine;
                Keep(playerSoldier);
            }

            var bots = new List<Soldier>();
            string[] blueNames = { "ALLY 1", "ALLY 2" };
            BotRole[] blueRoles = { BotRole.Attacker, BotRole.Defender };
            for (int i = 0; i < blueNames.Length; i++)
                bots.Add(PlaceBot("Soldier_Ally", rig.fighters, terrain, rig.teamSpawns[Teams.Player][i + 1], blueNames[i], blueRoles[i], Teams.Player));
            string[] redNames = { "RED 1", "RED 2", "RED 3" };
            BotRole[] redRoles = { BotRole.Attacker, BotRole.Attacker, BotRole.Defender };
            for (int i = 0; i < redNames.Length; i++)
                bots.Add(PlaceBot("Soldier_Bot", rig.fighters, terrain, rig.teamSpawns[Teams.Enemy][i], redNames[i], redRoles[i], Teams.Enemy));
            bots.RemoveAll(b => b == null);
            // blue: a medic and an engineer at your side; red: sniper, heavy, assault
            AssignClasses(bots, "Medic", "Engineer", "Sniper", "Heavy", "Assault");

            WirePlayerAim(gameplay, player);
            gm.player = playerSoldier;
            gm.bots = bots.ToArray();
            gm.playerSpawn = mine;
            gm.botSpawns = rig.teamSpawns[Teams.Enemy].ToArray();
            FocusCamera(gameCamera, player);

            // no flag in tall grass, whichever of its places it takes
            CtfMatch match = Object.FindFirstObjectByType<CtfMatch>();
            var places = new List<Transform>(match.blueSpots);
            places.AddRange(match.redSpots);
            foreach (Flag f in match.flags) places.Add(f.transform);
            foreach (GrassPatch g in Object.FindObjectsByType<GrassPatch>(FindObjectsSortMode.None))
            {
                foreach (Transform p in places)
                {
                    if (p != null && InGrass(g, p.position)) Debug.LogWarning("[LittleSoilders] The flag place '" + p.name + "' is inside the grass '" + g.name + "'.");
                }
            }

            // a tank or a helicopter needs room where it drops (crates, barrels and trees it crushes)
            VehicleMission mission = Object.FindFirstObjectByType<VehicleMission>();
            if (mission != null)
            {
                Physics.SyncTransforms();
                foreach (Transform t in mission.spots)
                {
                    foreach (Collider c in Physics.OverlapSphere(t.position + Vector3.up * 1.2f, 2.5f, GameLayers.StructureMask, QueryTriggerInteraction.Ignore))
                    {
                        if (c.GetComponentInParent<DestructibleProp>() == null && c.GetComponentInParent<DestructibleTree>() == null)
                            Debug.LogWarning("[LittleSoilders] The vehicle " + t.name + " at " + t.position + " has no room: '" + c.name + "' is in the way.");
                    }
                }
            }

            foreach (Ladder l in Object.FindObjectsByType<Ladder>(FindObjectsSortMode.None))
            {
                l.Probe();
                if (!l.Usable) Debug.LogWarning("[LittleSoilders] The ladder '" + l.name + "' is not at a cliff.");
            }
            foreach (Lift l in Object.FindObjectsByType<Lift>(FindObjectsSortMode.None))
            {
                l.Probe();
                if (!l.Usable) Debug.LogWarning("[LittleSoilders] The lift '" + l.name + "' is not at a cliff.");
            }
        }

        // ------------------------------------------------------------------ stage 1: Three Lanes

        /// <summary>
        /// Three lanes, mirrored left / right. The middle is one big piece of high ground; the north lane is open,
        /// in the south two small nests of high ground stand above a crater.
        /// (Until the evening of 26 Dec a helicopter was locked in a vault up there and a tank in a garage in the north lane.)
        /// </summary>
        static TerrainStamp[] LanesGround()
        {
            return new[]
            {
                Plateau("Center high ground", 0f, 0f, 17f, 12f, 2.2f),
                // (night of 26 Dec, the user: "sides parts even a bit higher than middle part") from up here you look down on the middle
                RoundPlateau("South-west nest", -15.5f, -14.6f, 6.8f, 3f),
                RoundPlateau("South-east nest", 15.5f, -14.6f, 6.8f, 3f),
                Rock("West rock", -15.5f, 5.4f, 4.4f, 2.4f, 28f, 1.8f),
                Rock("East rock", 15.5f, 5.4f, 4.4f, 2.4f, -28f, 1.8f),
                Rock("North-west rock", -21.5f, 12.5f, 3.6f, 2.4f, -24f, 1.7f),
                Rock("North-east rock", 21.5f, 12.5f, 3.6f, 2.4f, 24f, 1.7f),
                Mound("South crater", 0f, -15.8f, 0f, -15.8f, 2.3f, -0.9f),
                Pad("Blue base", -CtfBaseX, 0f, 3.4f),
                Pad("Red base", CtfBaseX, 0f, 3.4f),
            };
        }

        static void BuildLanesWorld(Transform environment, Transform gameplay, DestructibleTerrain terrain, GameManager gm, CtfMatch match, GameCamera gameCamera)
        {
            CtfRig rig = CtfFolders(environment, gameplay, match);
            match.stageName = "STAGE 1: THREE LANES";
            GiveGrenades(gm);
            const float BaseX = CtfBaseX;

            for (int team = 0; team < 2; team++)
            {
                float s = team == Teams.Player ? -1f : 1f;
                string side = SideName(team);
                CtfBase(rig, match, terrain, team, new Vector2(s * BaseX, 0f), new Vector2(s * BaseX, 0f),
                    new Vector2(s * (BaseX - 2.4f), 0f), new Vector2(s * (BaseX - 2f), 3.4f), new Vector2(s * (BaseX - 2f), -3.4f));
                ComeBackAt(rig, match, terrain, team, new Vector2(s * 12.4f, 13.6f), new Vector2(s * 13.4f, -0.6f), new Vector2(s * 19f, -11.4f));

                // the base: a wall in the team color in front of the flag and a short one on each side; the gaps at the corners are the ways in
                PlaceWall("CarvableWall_" + side, rig.walls, terrain, s * 23.4f, 0f, 90f, 7f, side + " base wall");
                PlaceWall("CarvableWall_" + side, rig.walls, terrain, s * 26.6f, 7f, 0f, 4.5f, side + " base wall north");
                PlaceWall("CarvableWall_" + side, rig.walls, terrain, s * 26.6f, -7f, 0f, 4.5f, side + " base wall south");
                Crate(rig, terrain, s * 25.6f, 4.4f);

                // the middle lane: cover on the way to the high ground
                BrickWall(rig, terrain, s * 18.6f, -4.6f, true, 4, "Brick_Orange", "Brick_Orange2", side + " mid brick wall");
                PlaceGrass(rig.grass, terrain, s * 20.6f, 3.2f, 4.5f, 4f, side + " mid grass");
                Place("Barrel_Explosive", rig.props, terrain, s * 20.4f, -1.2f, 110f);
                Crate(rig, terrain, s * 11.6f, -2.4f);
                AccessAt(rig.access, terrain, "Ladder", s * 9.2f, 0.8f, side + " ladder");

                // the north lane: grass to sneak through, a wall to stop at before the hill
                PlaceGrass(rig.grass, terrain, s * 13.5f, 16.8f, 10f, 5f, side + " north grass");
                PlaceGrass(rig.grass, terrain, s * 25.6f, 13.2f, 4.5f, 4.5f, side + " base grass");
                PlaceWall("CarvableWall", rig.walls, terrain, s * 16.5f, 10.2f, 0f, 5f, side + " north wall");
                BrickWall(rig, terrain, s * 8.8f, 9.4f, true, 4, "Brick_Light", "Brick_Mid", side + " garage brick wall");
                Place("Barrel_Explosive", rig.props, terrain, s * 12.6f, 8.4f, 20f);
                Place("Crate_Wood", rig.props, terrain, s * 6.8f, 19.2f, 40f);
                Crate(rig, terrain, s * 17.4f, 13.4f);
                AmmoAt(rig.pickups, terrain, s * 10.6f, 14.8f);

                // the south lane: tight, with a nest of high ground that looks down on it and into the crater
                AccessAt(rig.access, terrain, "Ladder", s * 15.5f, -10.4f, side + " nest ladder");
                Crate(rig, terrain, s * 15.5f, -14.8f);
                PlaceWall("CarvableWall", rig.walls, terrain, s * 8.2f, -10.4f, 0f, 4.5f, side + " south wall");
                PlaceGrass(rig.grass, terrain, s * 22.8f, -13.6f, 5f, 5f, side + " south grass");
                PlaceGrass(rig.grass, terrain, s * 5f, -18.4f, 5f, 3f, side + " crater grass");
                Place("Barrel_Explosive", rig.props, terrain, s * 10.8f, -8.4f, 70f);
                Place("Crate_Wood", rig.props, terrain, s * 24.6f, -9.6f, 15f);
                Crate(rig, terrain, s * 20.4f, -17.8f);
                AmmoAt(rig.pickups, terrain, s * 11.6f, -18.4f);

                // on the high ground: a crate, and steel to stand behind
                Crate(rig, terrain, s * 7f, 4.8f);
                SteelWall(rig.steel, terrain, s * 4f, -1.2f, 90f, 4f, side + " plateau steel wall");
                // steel in the open north lane, where the garage was, and in front of the flag's back corner
                SteelWall(rig.steel, terrain, s * 5.2f, 15.4f, 90f, 4f, side + " north steel wall");
                SteelWall(rig.steel, terrain, s * 31.2f, 5.6f, 90f, 4f, side + " base steel wall");
                TowerAt(rig.access, terrain, s * 22.6f, -7.4f, s < 0f ? 90f : -90f, side + " watchtower south");
                TowerAt(rig.access, terrain, s * 20.8f, 8.6f, s < 0f ? 90f : -90f, side + " watchtower north");
                foreach (Vector2 t in new[] { new Vector2(31.6f, 10.4f), new Vector2(29.6f, 17.4f), new Vector2(31.8f, -9.6f), new Vector2(28.8f, -17.2f), new Vector2(20.2f, 18.6f), new Vector2(9.4f, 12.8f), new Vector2(3.2f, 19.6f) })
                    TreeAt(rig.trees, terrain, s * t.x, t.y);
            }

            // the tank and the helicopter drop somewhere in the middle and have to be claimed (26 Dec: they were reached too fast)
            Mission(rig.managers, gameplay, terrain, new Vector2(0f, 14.8f), new Vector2(0f, 0f), new Vector2(-8.6f, 16.4f), new Vector2(8.6f, 16.4f), new Vector2(-7.4f, -14.6f), new Vector2(7.4f, -14.6f));
            AccessAt(rig.access, terrain, "Lift", 0f, -7.1f, "Lift");

            // ---- between and beyond them
            Crate(rig, terrain, 0f, 9.3f);
            Crate(rig, terrain, 0f, -15.8f);
            Place("Barrel_Explosive", rig.props, terrain, 0f, -11.2f, 45f);
            // (beside the lift, not on it)
            AmmoAt(rig.pickups, terrain, 3.4f, -9.8f);

            CtfFighters(rig, gameplay, terrain, gm, gameCamera);
        }

        // ------------------------------------------------------------------ stage 2: Fortress

        /// <summary>
        /// Two towers of high ground in the middle with three passes between and around them. At each end a keep:
        /// the flag stands on rock inside it, the ring where captures count lies in the open in front of it.
        /// </summary>
        static TerrainStamp[] FortressGround()
        {
            return new[]
            {
                RoundPlateau("North tower", 0f, 10f, 8f, 2f),
                RoundPlateau("South tower", 0f, -10f, 8f, 2f),
                Hill("West hill", -12f, 15.8f, 2.2f, 1.2f, 3f),
                Hill("East hill", 12f, 15.8f, 2.2f, 1.2f, 3f),
                Rock("West gate rock north", -13f, 4.8f, 4f, 2.2f, 70f, 1.8f),
                Rock("East gate rock north", 13f, 4.8f, 4f, 2.2f, -70f, 1.8f),
                Rock("West gate rock south", -13f, -5.6f, 4f, 2.2f, -70f, 1.8f),
                Rock("East gate rock south", 13f, -5.6f, 4f, 2.2f, 70f, 1.8f),
                Mound("South-west pit", -11.5f, -15.6f, -11.5f, -15.6f, 2.2f, -0.9f),
                Mound("South-east pit", 11.5f, -15.6f, 11.5f, -15.6f, 2.2f, -0.9f),
                Pad("Blue base", -FortBaseX, 0f, 3.2f),
                Pad("Red base", FortBaseX, 0f, 3.2f),
                Pad("Blue keep floor", -FortFlagX, 0f, 2.4f),
                Pad("Red keep floor", FortFlagX, 0f, 2.4f),
            };
        }

        const float FortBaseX = 18.4f, FortFlagX = 29.6f;

        static void BuildFortressWorld(Transform environment, Transform gameplay, DestructibleTerrain terrain, GameManager gm, CtfMatch match, GameCamera gameCamera)
        {
            CtfRig rig = CtfFolders(environment, gameplay, match);
            match.stageName = "STAGE 2: FORTRESS";
            // everyone carries the bomb: it is the key to a keep
            gm.superWeapon = Weapon("Dynamite");
            match.guardPosts = new Transform[2];
            var keeps = new List<CarvableBlock>[] { new List<CarvableBlock>(), new List<CarvableBlock>() };

            for (int team = 0; team < 2; team++)
            {
                float s = team == Teams.Player ? -1f : 1f;
                string side = SideName(team);
                CtfBase(rig, match, terrain, team, new Vector2(s * FortBaseX, 0f), new Vector2(s * FortFlagX, 0f),
                    new Vector2(s * 16.4f, 0f), new Vector2(s * 16.8f, 3f), new Vector2(s * 16.8f, -3f));
                ComeBackAt(rig, match, terrain, team, new Vector2(s * 14.8f, 13f), new Vector2(s * 11.2f, 0.8f), new Vector2(s * 15f, -13f));
                // defenders stand in front of the keep, where captures count, not inside it
                match.guardPosts[team] = match.bases[team];

                // the keep: closed on three sides, the rock at the edge of the map is its back. No door.
                // Thicker than a normal wall and bullets bite less out of it, so the bomb is the way in.
                const float Thick = 1.6f, Bite = 2f, Blast = 0.8f;
                keeps[team].Add(StrongWall("CarvableWall_" + side, rig.walls, terrain, s * 24.6f, 0f, 90f, 12.6f, Thick, Bite, Blast, side + " keep front"));
                keeps[team].Add(StrongWall("CarvableWall_" + side, rig.walls, terrain, s * 29.8f, 5.6f, 0f, 10.4f, Thick, Bite, Blast, side + " keep north"));
                keeps[team].Add(StrongWall("CarvableWall_" + side, rig.walls, terrain, s * 29.8f, -5.6f, 0f, 10.4f, Thick, Bite, Blast, side + " keep south"));

                // in front of the keep: two rocks make a gate, a crate between them
                Crate(rig, terrain, s * 14.6f, -0.4f);
                BrickWall(rig, terrain, s * 8.6f, -1.6f, true, 4, "Brick_Orange", "Brick_Orange2", side + " mid brick wall");
                Place("Barrel_Explosive", rig.props, terrain, s * 17.6f, 5.4f, 30f);
                Place("Barrel_Explosive", rig.props, terrain, s * 6.2f, -5.2f, 80f);

                // north: a hill, grass beside the keep
                PlaceWall("CarvableWall", rig.walls, terrain, s * 17f, 10.4f, 0f, 5f, side + " north wall");
                PlaceGrass(rig.grass, terrain, s * 21f, 15.2f, 6f, 5f, side + " north grass");
                PlaceGrass(rig.grass, terrain, s * 5.4f, 18.2f, 5f, 3f, side + " tower grass");
                Crate(rig, terrain, s * 12f, 15.8f);
                Crate(rig, terrain, s * 25f, 11.6f);
                AmmoAt(rig.pickups, terrain, s * 8f, 8.4f);

                // south: a pit, grass beside the keep
                BrickWall(rig, terrain, s * 17f, -10.8f, false, 5, "Brick_Light", "Brick_Mid", side + " south brick wall");
                PlaceGrass(rig.grass, terrain, s * 21f, -15.2f, 6f, 5f, side + " south grass");
                PlaceGrass(rig.grass, terrain, s * 5.6f, -18.2f, 5f, 3f, side + " pit grass");
                Crate(rig, terrain, s * 11.5f, -15.6f);
                Crate(rig, terrain, s * 25f, -11.6f);
                AmmoAt(rig.pickups, terrain, s * 8f, -8.6f);
                Place("Crate_Wood", rig.props, terrain, s * 20.6f, -6.4f, 20f);

                // steel on both flanks of the keep (cover for whoever blasts his way in, and for whoever stops him), watchtowers
                // that look down on its corners, trees along the edge
                SteelWall(rig.steel, terrain, s * 26.4f, 9.6f, 0f, 4f, side + " north flank steel wall");
                SteelWall(rig.steel, terrain, s * 26.4f, -9.8f, 0f, 4f, side + " south flank steel wall");
                SteelWall(rig.steel, terrain, s * 4.2f, 16.6f, 90f, 3f, side + " north pass steel wall");
                TowerAt(rig.access, terrain, s * 20.4f, 8.4f, s < 0f ? 90f : -90f, side + " watchtower north");
                TowerAt(rig.access, terrain, s * 20.4f, -9.4f, s < 0f ? 90f : -90f, side + " watchtower south");
                foreach (Vector2 t in new[] { new Vector2(29.6f, 10.4f), new Vector2(31.4f, 15.2f), new Vector2(27f, 18.6f), new Vector2(29.8f, -10.2f), new Vector2(31.2f, -16f), new Vector2(26.4f, -18.8f), new Vector2(14.6f, 19.4f), new Vector2(16f, -19.4f) })
                    TreeAt(rig.trees, terrain, s * t.x, t.y);

                // the towers: a ladder on each team's side
                AccessAt(rig.access, terrain, "Ladder", s * 4.7f, 10f, side + " north tower ladder");
                AccessAt(rig.access, terrain, "Ladder", s * 4.7f, -10f, side + " south tower ladder");
            }
            match.blueKeep = keeps[Teams.Player].FindAll(b => b != null).ToArray();
            match.redKeep = keeps[Teams.Enemy].FindAll(b => b != null).ToArray();

            // ---- the middle
            Crate(rig, terrain, 0f, 10f);
            Crate(rig, terrain, 0f, -10f);
            PlaceWall("CarvableWall", rig.walls, terrain, 0f, 0f, 90f, 4.6f, "Middle wall");
            Place("Barrel_Explosive", rig.props, terrain, 0f, 4f, 0f);
            Place("Barrel_Explosive", rig.props, terrain, 0f, -4f, 45f);
            PlaceGrass(rig.grass, terrain, 0f, 18.4f, 5f, 3.4f, "North pass grass");
            PlaceGrass(rig.grass, terrain, 0f, -18.4f, 5f, 3.4f, "South pass grass");

            CtfFighters(rig, gameplay, terrain, gm, gameCamera);
        }

        // ------------------------------------------------------------------ stage 3: Hidden Flag

        /// <summary>
        /// A stretch of river: a trench that fills with water (hole mode Water). You can wade through it; it is up to 0.85 m deep in
        /// the middle and slows you to less than half there. The banks are gentle enough to walk out anywhere (38 degrees at most).
        /// </summary>
        static TerrainStamp River(string name, float ax, float az, float bx, float bz)
        {
            TerrainStamp s = Mound(name, ax, az, bx, bz, 1.5f, -1.45f);
            s.edge = 2.8f;
            return s;
        }

        /// <summary>A low strip of solid rock. Listed after the river it lies on top of it: a bridge that cannot be blown away.</summary>
        static TerrainStamp Bridge(string name, float ax, float az, float bx, float bz, float halfWidth)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.a = new Vector2(ax, az);
            s.b = new Vector2(bx, bz);
            s.radius = halfWidth;
            s.height = 0.14f;
            s.edge = 0.5f;
            s.solid = true;
            return s;
        }

        /// <summary>
        /// A river runs down the middle, in three pieces. The two gaps between the pieces are dry fords about six meters wide (the
        /// tank and the helicopter drop there), and a narrow stone bridge crosses the middle piece: three quick ways across.
        /// Everywhere else you can wade, which costs you about two seconds.
        /// </summary>
        static TerrainStamp[] RiverGround()
        {
            return new[]
            {
                River("River north", 1.2f, 23f, -1.2f, 15.6f),
                River("River middle", -1.4f, 3.2f, 1.4f, -3.2f),
                River("River south", 1.2f, -15.6f, 0f, -23f),
                Bridge("Stone bridge", -4.6f, 0f, 4.6f, 0f, 1.3f),
                RoundPlateau("West lookout", -11.4f, -8.8f, 6.6f, 1.9f),
                RoundPlateau("East lookout", 11.4f, -8.8f, 6.6f, 1.9f),
                Hill("West hill", -14f, 9.6f, 2.2f, 1.2f, 3f),
                Hill("East hill", 14f, 9.6f, 2.2f, 1.2f, 3f),
                // the map rises from the river to the sides: every flag stands on a hill you can walk up from anywhere
                Hill("North-west flag hill", -27.4f, 14.8f, 2.4f, 1.6f, 4f),
                Hill("North-east flag hill", 27.4f, 14.8f, 2.4f, 1.6f, 4f),
                Hill("West flag hill", -31.4f, -1.6f, 2.4f, 1.6f, 4f),
                Hill("East flag hill", 31.4f, -1.6f, 2.4f, 1.6f, 4f),
                Hill("South-west flag hill", -26.4f, -15.6f, 2.4f, 1.6f, 4f),
                Hill("South-east flag hill", 26.4f, -15.6f, 2.4f, 1.6f, 4f),
                Rock("North-west rock", -22f, 16.4f, 3.6f, 2.2f, -30f, 1.7f),
                Rock("North-east rock", 22f, 16.4f, 3.6f, 2.2f, 30f, 1.7f),
                Rock("West back rock", -28.6f, -5.6f, 3.4f, 2.2f, 10f, 1.7f),
                Rock("East back rock", 28.6f, -5.6f, 3.4f, 2.2f, -10f, 1.7f),
                Rock("South-west rock", -21.4f, -17.4f, 3.6f, 2.2f, 20f, 1.7f),
                Rock("South-east rock", 21.4f, -17.4f, 3.6f, 2.2f, -20f, 1.7f),
                Rock("West bank rock", -7.6f, 17f, 3f, 2f, 80f, 1.6f),
                Rock("East bank rock", 7.6f, 17f, 3f, 2f, -80f, 1.6f),
                Pad("Blue base", -RiverBaseX, 0f, 3.2f),
                Pad("Red base", RiverBaseX, 0f, 3.2f),
            };
        }

        const float RiverBaseX = 20.5f;

        static void BuildRiverWorld(Transform environment, Transform gameplay, DestructibleTerrain terrain, GameManager gm, CtfMatch match, GameCamera gameCamera)
        {
            CtfRig rig = CtfFolders(environment, gameplay, match);
            match.stageName = "STAGE 3: HIDDEN FLAG";
            GiveGrenades(gm);
            // the river is water that slows you down; blasts stay too shallow to make more of it
            gm.defaultHoleMode = HoleMode.Water;
            gm.defaultDigDepth = 0.5f;
            gm.defaultLiquidDepth = 0.6f;
            var spots = new List<Transform>[] { new List<Transform>(), new List<Transform>() };

            for (int team = 0; team < 2; team++)
            {
                float s = team == Teams.Player ? -1f : 1f;
                string side = SideName(team);
                // the three places this team's flag can stand, in the open: north corner, far back, south corner
                Vector2[] hide = { new Vector2(s * 27f, 14.6f), new Vector2(s * 31f, -1.6f), new Vector2(s * 26f, -15.4f) };
                CtfBase(rig, match, terrain, team, new Vector2(s * RiverBaseX, 0f), hide[1],
                    new Vector2(s * (RiverBaseX - 1.8f), 0f), new Vector2(s * (RiverBaseX - 1.2f), 2.8f), new Vector2(s * (RiverBaseX - 1.2f), -2.8f));
                // back at the front, on the own side of the river: 14 m or more from every flag spot
                ComeBackAt(rig, match, terrain, team, new Vector2(s * 12.2f, 13.4f), new Vector2(s * 12.6f, 2f), new Vector2(s * 11f, -14.4f));
                for (int i = 0; i < hide.Length; i++) spots[team].Add(Spot(rig.bases, terrain, side + " Flag Spot " + (i + 1), hide[i].x, hide[i].y));
                // (26 Dec, the user: "dont place flag inside grass") the grass is on the way to a flag, never around it
                PlaceGrass(rig.grass, terrain, s * 20.6f, 12.4f, 4.5f, 4.5f, side + " approach grass north");
                PlaceGrass(rig.grass, terrain, s * 31.4f, 5.6f, 4.5f, 4f, side + " approach grass back");
                PlaceGrass(rig.grass, terrain, s * 20.8f, -12.4f, 4.5f, 4f, side + " approach grass south");
                // steel that stands between a flag and whoever comes for it: a way around it, never through it
                SteelWall(rig.steel, terrain, s * 24f, 16.6f, 90f, 4f, side + " steel wall north");
                SteelWall(rig.steel, terrain, s * 27.4f, -0.8f, 90f, 4f, side + " steel wall back");
                SteelWall(rig.steel, terrain, s * 23f, -16.6f, 90f, 3f, side + " steel wall south");
                SteelWall(rig.steel, terrain, s * 6.8f, 2f, 0f, 3f, side + " steel wall bridge");
                TowerAt(rig.access, terrain, s * 25.6f, -9.4f, s < 0f ? 90f : -90f, side + " watchtower back");
                TowerAt(rig.access, terrain, s * 9.8f, 6.6f, s < 0f ? 90f : -90f, side + " watchtower front");
                foreach (Vector2 t in new[] { new Vector2(31.6f, 11.4f), new Vector2(29.8f, 18.8f), new Vector2(32.2f, -7.4f), new Vector2(30.6f, -17.8f), new Vector2(18.4f, 19.4f), new Vector2(10.4f, 19.2f), new Vector2(17.2f, -18.6f), new Vector2(9.4f, -19.6f), new Vector2(17.8f, 5f) })
                    TreeAt(rig.trees, terrain, s * t.x, t.y);

                // around the base
                PlaceWall("CarvableWall_" + side, rig.walls, terrain, s * 16.6f, 0f, 90f, 6f, side + " base wall");
                Crate(rig, terrain, s * 25.4f, 7.4f);
                Place("Crate_Wood", rig.props, terrain, s * 22.2f, -7f, 25f);

                // the north ford
                PlaceGrass(rig.grass, terrain, s * 7.4f, 8.8f, 6f, 5f, side + " ford grass");
                PlaceWall("CarvableWall", rig.walls, terrain, s * 6.6f, 13f, 90f, 4f, side + " north ford wall");
                Crate(rig, terrain, s * 5.6f, 5f);
                Crate(rig, terrain, s * 14f, 9.6f);
                PlaceGrass(rig.grass, terrain, s * 17f, 17f, 7f, 4f, side + " north grass");
                AmmoAt(rig.pickups, terrain, s * 13f, 15.6f);

                // the stone bridge
                BrickWall(rig, terrain, s * 9.4f, -2.4f, false, 4, "Brick_Light", "Brick_Mid", side + " bridge brick wall");
                Place("Barrel_Explosive", rig.props, terrain, s * 6.2f, -2.2f, 40f);
                Crate(rig, terrain, s * 13.6f, -1.6f);

                // the south ford, with a lookout above it
                AccessAt(rig.access, terrain, "Ladder", s * 11.4f, -4.6f, side + " lookout ladder");
                Crate(rig, terrain, s * 11.4f, -8.8f);
                PlaceGrass(rig.grass, terrain, s * 6f, -13.6f, 5f, 4f, side + " south ford grass");
                BrickWall(rig, terrain, s * 6.8f, -17.6f, true, 4, "Brick_Orange", "Brick_Orange2", side + " south ford brick wall");
                Place("Barrel_Explosive", rig.props, terrain, s * 5.4f, -7.4f, 10f);
                PlaceGrass(rig.grass, terrain, s * 16.4f, -15.6f, 6f, 4f, side + " south grass");
                Crate(rig, terrain, s * 17f, -11.4f);
                AmmoAt(rig.pickups, terrain, s * 14.6f, -3.4f);
                Place("Barrel_Explosive", rig.props, terrain, s * 18.6f, 7.6f, 70f);
            }
            // the tank and the helicopter: on one of the fords, as far from one side as from the other; now and then the helicopter
            // comes down on one of the lookouts (too high for the tank)
            Mission(rig.managers, gameplay, terrain, new Vector2(0f, 9.4f), new Vector2(0f, -9.4f), new Vector2(-11.4f, -8.8f), new Vector2(11.4f, -8.8f));
            match.blueSpots = spots[Teams.Player].ToArray();
            match.redSpots = spots[Teams.Enemy].ToArray();

            CtfFighters(rig, gameplay, terrain, gm, gameCamera);
        }

        // ------------------------------------------------------------------ HUD: the minimap

        /// <summary>The small map under the health bar. The kill feed moves down to make room.</summary>
        static void BuildMinimap(Transform ui, float worldWidth, float worldDepth)
        {
            Transform root = ui.Find("HUD");
            if (root == null) return;
            const float W = 290f, Pad = 5f;
            float h = Mathf.Round(W * worldDepth / worldWidth);
            RectTransform rect = UiRect("Minimap", root);
            Put(rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, -124f), new Vector2(W + Pad * 2f, h + Pad * 2f));
            rect.SetAsFirstSibling();
            Image frame = rect.gameObject.AddComponent<Image>();
            frame.sprite = UiSprite("Rounded");
            frame.type = Image.Type.Sliced;
            frame.color = new Color(0.07f, 0.08f, 0.11f, 0.78f);
            frame.raycastTarget = false;

            RectTransform groundRect = UiRect("Ground", rect);
            Stretch(groundRect, Pad);
            RawImage ground = groundRect.gameObject.AddComponent<RawImage>();
            ground.raycastTarget = false;
            ground.color = new Color(1f, 1f, 1f, 0.92f);
            RectTransform dots = UiRect("Marks", rect);
            Stretch(dots, Pad);

            Minimap map = rect.gameObject.AddComponent<Minimap>();
            map.ground = ground;
            map.dots = dots;
            map.dot = UiSprite("Circle");
            map.ring = UiSprite("Ring");
            map.flag = UiSprite("Flag");

            Hud hud = root.GetComponent<Hud>();
            if (hud != null && hud.feedLines != null)
            {
                foreach (TMP_Text line in hud.feedLines)
                {
                    if (line != null) line.rectTransform.anchoredPosition += new Vector2(0f, -(h + Pad * 2f + 6f));
                }
            }
            // the text box for the team and its buttons sit under the map
            foreach (string part in new[] { "TeamBox", "TeamPanel" })
            {
                Transform t = root.Find(part);
                if (t != null) ((RectTransform)t).anchoredPosition += new Vector2(0f, -(h + Pad * 2f + 6f));
            }
        }
    }
}
