using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Fifth-round content: high ground (plateaus), the ladder and the lift, and everything the Level Builder window does:
    /// make a new level scene, place pieces in it, connect them (fighters, spawns, flags) and refresh its managers and HUD.
    /// Level scenes live in Assets/_Project/Scenes/Levels. Unlike the five built-in scenes they are never wiped by
    /// "Build Everything": only their managers, camera and HUD are regenerated, what was placed stays.
    /// </summary>
    public static partial class LSBuilder
    {
        public const string LevelDir = Root + "/Scenes/Levels";
        public const string DemoLevelPath = LevelDir + "/HighGround.unity";

        // ------------------------------------------------------------------ assets

        static void BuildLevelMaterials()
        {
            Lit("M_Ladder", Hex("C08A3E"), 0.25f, false);
            Lit("M_Lift_Deck", Hex("59606B"), 0.4f, false);
            Lit("M_Lift_Stripe", Hex("FFC83D"), 0.3f, true);
            Lit("M_Lift_Post", Hex("3A3D43"), 0.35f, false);
        }

        static void BuildLadderAndLift()
        {
            // ladder: two rails and a row of rungs; the Ladder script stretches them to the cliff it stands at
            {
                var root = new GameObject("Ladder");
                var ladder = root.AddComponent<Ladder>();
                GameObject visual = Child("Visual", root.transform, Vector3.zero);
                Material wood = Mat("M_Ladder");
                GameObject left = Shape("RailLeft", "Cube", visual.transform, new Vector3(-0.31f, 0f, 1.2f), Vector3.zero, new Vector3(0.09f, 0.09f, 2.4f), wood);
                GameObject right = Shape("RailRight", "Cube", visual.transform, new Vector3(0.31f, 0f, 1.2f), Vector3.zero, new Vector3(0.09f, 0.09f, 2.4f), wood);
                var rungs = new List<Transform>();
                for (int i = 0; i < 28; i++)
                    rungs.Add(Shape("Rung" + i, "Cube", visual.transform, new Vector3(0f, 0f, 0.3f + i * 0.36f), Vector3.zero, new Vector3(0.62f, 0.06f, 0.07f), wood).transform);
                ladder.visual = visual.transform;
                ladder.railLeft = left.transform;
                ladder.railRight = right.transform;
                ladder.rungs = rungs.ToArray();
                SavePrefab(root, "Ladder");
            }
            // lift: a deck that slides up two posts
            {
                var root = new GameObject("Lift");
                var lift = root.AddComponent<Lift>();
                float size = lift.size, lip = lift.lip;
                GameObject platform = Child("Platform", root.transform, new Vector3(0f, 0.13f, 0f));
                platform.layer = GameLayers.Structure;
                var box = platform.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0f, lip * 0.5f);
                box.size = new Vector3(size, 0.18f, size + lip);
                var rb = platform.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                Shape("Deck", "Cube", platform.transform, new Vector3(0f, 0f, lip * 0.5f), Vector3.zero, new Vector3(size, 0.18f, size + lip), Mat("M_Lift_Deck"));
                // hazard stripes along the two open sides and an arrow of stripes pointing at the cliff
                Shape("StripeLeft", "Cube", platform.transform, new Vector3(-size * 0.5f + 0.09f, 0.095f, 0f), Vector3.zero, new Vector3(0.16f, 0.02f, size - 0.1f), Mat("M_Lift_Stripe"));
                Shape("StripeRight", "Cube", platform.transform, new Vector3(size * 0.5f - 0.09f, 0.095f, 0f), Vector3.zero, new Vector3(0.16f, 0.02f, size - 0.1f), Mat("M_Lift_Stripe"));
                Shape("StripeBack", "Cube", platform.transform, new Vector3(0f, 0.095f, -size * 0.5f + 0.09f), Vector3.zero, new Vector3(size - 0.4f, 0.02f, 0.16f), Mat("M_Lift_Stripe"));
                Shape("ArrowA", "Cube", platform.transform, new Vector3(-0.28f, 0.095f, 0.15f), new Vector3(0f, 40f, 0f), new Vector3(0.14f, 0.02f, 0.95f), Mat("M_Lift_Stripe"));
                Shape("ArrowB", "Cube", platform.transform, new Vector3(0.28f, 0.095f, 0.15f), new Vector3(0f, -40f, 0f), new Vector3(0.14f, 0.02f, 0.95f), Mat("M_Lift_Stripe"));
                GameObject postLeft = Shape("PostLeft", "Cube", root.transform, new Vector3(-size * 0.5f + 0.1f, 1.6f, size * 0.5f + 0.05f), Vector3.zero, new Vector3(0.16f, 3.3f, 0.16f), Mat("M_Lift_Post"));
                GameObject postRight = Shape("PostRight", "Cube", root.transform, new Vector3(size * 0.5f - 0.1f, 1.6f, size * 0.5f + 0.05f), Vector3.zero, new Vector3(0.16f, 3.3f, 0.16f), Mat("M_Lift_Post"));
                SetLayerRecursive(platform, GameLayers.Structure);
                lift.platform = platform.transform;
                lift.postLeft = postLeft.transform;
                lift.postRight = postRight.transform;
                SavePrefab(root, "Lift");
            }
        }

        // ------------------------------------------------------------------ a new level

        static Transform LevelParent(string root, string name)
        {
            return FindOrCreateChild(FindOrCreateRoot(root), name);
        }

        public static string[] LevelScenes()
        {
            if (!Directory.Exists(LevelDir)) return new string[0];
            return Directory.GetFiles(LevelDir, "*.unity").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
        }

        public static bool IsLevelScene(Scene scene)
        {
            return scene.IsValid() && !string.IsNullOrEmpty(scene.path) && scene.path.Replace('\\', '/').StartsWith(LevelDir + "/");
        }

        /// <summary>Create an empty level: flat arena, you on the left, managers and HUD for the chosen mode. Returns the scene path, or null.</summary>
        public static string NewLevel(string levelName, LevelMode mode)
        {
            levelName = string.Concat((levelName ?? "").Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '_' || ch == '-')).Trim();
            if (levelName.Length == 0) return null;
            Directory.CreateDirectory(LevelDir);
            string path = LevelDir + "/" + levelName + ".unity";
            if (File.Exists(path)) return null;
            Scene active = SceneManager.GetActiveScene();
            if (active.isDirty && !string.IsNullOrEmpty(active.path)) EditorSceneManager.SaveScene(active);

            // start from a copy of the sandbox scene, so the level has the same light, camera and post-processing setup,
            // then empty it
            if (!File.Exists(ExperimentalScenePath) || !AssetDatabase.CopyAsset(ExperimentalScenePath, path)) return null;
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (string rootName in new[] { "Environment", "Gameplay", "UI", "_Dynamic" }) ClearChildren(FindOrCreateRoot(rootName));
            ClearChildren(FindOrCreateChild(FindOrCreateRoot("--- SETUP ---"), "Managers"));
            var levelGo = new GameObject("Level");
            LevelInfo info = levelGo.AddComponent<LevelInfo>();
            info.mode = mode;
            info.scoreToWin = mode == LevelMode.CaptureTheFlag ? 3 : 8;

            Transform environment = FindOrCreateRoot("Environment");
            DestructibleTerrain terrain = BuildTerrain(environment, new TerrainStamp[0]);
            PlacePiece("fighter/player", new Vector3(-23f, 0f, 0f), 90f, Teams.Player, "", Vector2.zero, 0f);
            BuildLevelFrame();
            EditorSceneManager.SaveScene(scene);

            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            return path;
        }

        /// <summary>
        /// (Re)build what a level scene needs around its content: lighting, camera, managers for its mode, HUD.
        /// Everything under Environment and Gameplay stays as it is. Works on the open scene.
        /// </summary>
        public static bool BuildLevelFrame()
        {
            LevelInfo info = Object.FindFirstObjectByType<LevelInfo>();
            if (info == null) return false;
            Scene scene = SceneManager.GetActiveScene();
            Transform setup = FindOrCreateRoot("--- SETUP ---");
            setup.SetAsFirstSibling();
            Transform managers = FindOrCreateChild(setup, "Managers");
            Transform lighting = FindOrCreateChild(setup, "Lighting");
            Transform cameras = FindOrCreateChild(setup, "Cameras");
            Transform environment = FindOrCreateRoot("Environment");
            Transform gameplay = FindOrCreateRoot("Gameplay");
            Transform ui = FindOrCreateRoot("UI");
            Transform dynamic = FindOrCreateRoot("_Dynamic");
            ClearChildren(managers);
            ClearChildren(ui);
            ClearChildren(dynamic);
            BuildLighting(lighting);
            GameCamera gameCamera = BuildCamera(cameras);
            DestructibleTerrain terrain = Object.FindFirstObjectByType<DestructibleTerrain>();
            if (terrain == null) terrain = BuildTerrain(environment, new TerrainStamp[0]);

            GameManager gm = BuildManagers(managers, dynamic);
            gm.defaultHoleMode = info.holes;
            gm.classGuns = !info.rifleStart;
            // everybody carries something to throw: dynamite when the level says so, else a grenade
            if (info.bomb)
            {
                gm.superWeapon = Weapon("Dynamite");
                gm.superChargeTime = 9f;
            }
            else GiveGrenades(gm);
            AddManager<NavGrid>(managers, "NavGrid");
            Transform[] drops = Object.FindObjectsByType<LevelPiece>(FindObjectsSortMode.None).Where(p => p.piece == "mode/drop").Select(p => p.transform).ToArray();
            if (drops.Length > 0)
            {
                VehicleMission mission = AddManager<VehicleMission>(managers, "VehicleMission");
                mission.spots = drops;
                WireMission(mission);
            }
            switch (info.mode)
            {
                case LevelMode.TeamDeathmatch:
                {
                    DeathmatchMatch match = AddManager<DeathmatchMatch>(managers, "DeathmatchMatch");
                    match.scoreToWin = Mathf.Max(1, info.scoreToWin);
                    match.hint = "MOST KILLS WINS";
                    gm.playerRespawnDelay = 3f;
                    gm.botRespawnDelay = 4f;
                    break;
                }
                case LevelMode.CaptureTheFlag:
                {
                    CtfMatch match = AddManager<CtfMatch>(managers, "CtfMatch");
                    match.scoreToWin = Mathf.Clamp(info.scoreToWin, 1, 9);
                    break;
                }
                case LevelMode.FloodRoyale:
                {
                    gm.defaultHoleMode = HoleMode.Water;
                    FloodRoyaleMatch match = AddManager<FloodRoyaleMatch>(managers, "FloodRoyaleMatch");
                    match.markerPrefab = Prefab("LandingMarker");
                    match.bomb = new ExplosionSpec { radius = 3.2f, damage = 220f, edgeDamage = 0.35f, force = 10f, carveRadius = 2.8f, carveDepth = 1.25f, vfx = VfxId.ExplosionBig, vfxScale = 1f, sfx = SfxId.ExplosionBig, shake = 0.5f, hitStop = 0f, flash = 9f };
                    break;
                }
            }

            // the aim strip and the lock ring belong to the scene, not to a piece
            foreach (string n in new[] { "AimIndicator", "LockRing", "RangeRing" })
            {
                Transform old = gameplay.Find(n);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            Soldier player = Object.FindObjectsByType<Soldier>(FindObjectsSortMode.None).FirstOrDefault(s => s.isPlayer);
            WirePlayerAim(gameplay, player != null ? player.gameObject : null);
            WireLevel();
            if (player != null) FocusCamera(gameCamera, player.gameObject);
            BuildHud(ui, gm);
            EditorSceneManager.MarkSceneDirty(scene);
            return true;
        }

        /// <summary>
        /// Connect what was placed: who the player is, who the bots are and what they do, where everyone respawns,
        /// which flag belongs to which base. Returns what is still missing, one line each ("" = the level is playable).
        /// </summary>
        public static string WireLevel()
        {
            var problems = new List<string>();
            LevelInfo info = Object.FindFirstObjectByType<LevelInfo>();
            GameManager gm = Object.FindFirstObjectByType<GameManager>();
            if (info == null || gm == null) return "This scene is not a level (no Level object or no managers).";
            DestructibleTerrain terrain = Object.FindFirstObjectByType<DestructibleTerrain>();

            Soldier[] soldiers = Object.FindObjectsByType<Soldier>(FindObjectsSortMode.None);
            Soldier[] players = soldiers.Where(s => s.isPlayer).ToArray();
            if (players.Length == 0) problems.Add("There is no player. Place \"You\" (Fighters).");
            if (players.Length > 1) problems.Add("There are " + players.Length + " players. Keep one.");
            Soldier player = players.Length > 0 ? players[0] : null;
            List<Soldier> bots = soldiers.Where(s => !s.isPlayer).OrderBy(s => s.team).ThenBy(s => s.transform.position.z).ToList();

            // every fighter respawns where he was placed
            Transform spawns = LevelParent("Gameplay", "SpawnPoints (made by the Level Builder)");
            ClearChildren(spawns);
            var botSpawns = new List<Transform>();
            Transform playerSpawn = null;
            int allies = 0, enemies = 0;
            foreach (Soldier s in (player != null ? new[] { player } : new Soldier[0]).Concat(bots))
            {
                int team = s.isPlayer ? Teams.Player : s.team;
                if (info.mode == LevelMode.FloodRoyale && !s.isPlayer) team = Teams.Enemy + enemies;
                if (!s.isPlayer)
                {
                    if (team == Teams.Player) allies++;
                    else enemies++;
                }
                var go = new GameObject((s.isPlayer ? "Player" : team == Teams.Player ? "Blue" : "Red") + " spawn");
                go.transform.SetParent(spawns, false);
                go.transform.SetPositionAndRotation(new Vector3(s.transform.position.x, 0f, s.transform.position.z), Quaternion.Euler(0f, s.transform.eulerAngles.y, 0f));
                go.AddComponent<SpawnPoint>().team = team;
                s.team = team;
                s.homeSpawn = info.mode == LevelMode.FloodRoyale && !s.isPlayer ? null : go.transform;
                Keep(s);
                Health h = s.GetComponent<Health>();
                h.team = team;
                Keep(h);
                Targetable t = s.GetComponent<Targetable>();
                if (t != null)
                {
                    t.team = team;
                    Keep(t);
                }
                WeaponHolder holder = s.GetComponent<WeaponHolder>();
                if (holder != null)
                {
                    holder.team = team;
                    Keep(holder);
                }
                if (s.isPlayer) playerSpawn = go.transform;
                else if (team != Teams.Player) botSpawns.Add(go.transform);
            }

            // names and jobs
            int blueIndex = 0, redIndex = 0;
            int blueCount = bots.Count(b => b.team == Teams.Player), redCount = bots.Count - blueCount;
            foreach (Soldier s in bots)
            {
                bool blue = s.team == Teams.Player;
                int index = blue ? blueIndex++ : redIndex++;
                int count = blue ? blueCount : redCount;
                s.displayName = blue ? "ALLY " + (index + 1) : (info.mode == LevelMode.FloodRoyale ? "BOT " : "RED ") + (index + 1);
                Keep(s);
                BotController bot = s.GetComponent<BotController>();
                if (bot == null) continue;
                switch (info.mode)
                {
                    case LevelMode.Sandbox: bot.role = BotRole.Free; break;
                    case LevelMode.CaptureTheFlag: bot.role = count > 1 && index == count - 1 ? BotRole.Defender : BotRole.Attacker; break;
                    default: bot.role = BotRole.Hunter; break;
                }
                Keep(bot);
            }
            gm.player = player;
            gm.bots = bots.ToArray();
            gm.playerSpawn = playerSpawn;
            gm.botSpawns = botSpawns.ToArray();
            Keep(gm);
            if (enemies == 0 && info.mode != LevelMode.Sandbox) problems.Add("There are no enemies. Place some (Fighters).");

            if (info.mode == LevelMode.CaptureTheFlag)
            {
                CtfMatch match = Object.FindFirstObjectByType<CtfMatch>();
                Transform modeRoot = LevelParent("Gameplay", "Mode");
                foreach (string n in new[] { "Blue Base", "Red Base" })
                {
                    Transform old = modeRoot.Find(n);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }
                Flag[] flags = Object.FindObjectsByType<Flag>(FindObjectsSortMode.None);
                for (int team = 0; team < 2; team++)
                {
                    Flag[] mine = flags.Where(f => f.team == team).ToArray();
                    string side = team == Teams.Player ? "Blue" : "Red";
                    if (mine.Length != 1)
                    {
                        problems.Add("Capture the flag needs exactly one " + side.ToLowerInvariant() + " flag (Mode pieces). There " + (mine.Length == 1 ? "is" : "are") + " " + mine.Length + ".");
                        if (mine.Length == 0) continue;
                    }
                    Flag flag = mine[0];
                    Vector3 p = flag.transform.position;
                    if (terrain != null) p.y = terrain.SampleHeight(p);
                    Transform baseT = Child(side + " Base", modeRoot, p).transform;
                    if (match != null)
                    {
                        Shape("Zone", "Quad", baseT, new Vector3(0f, 0.09f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * (match.captureRadius * 2f + 0.6f), Mat(team == Teams.Player ? "M_Zone_Blue" : "M_Zone_Red"), false);
                        match.bases[team] = baseT;
                        match.flags[team] = flag;
                        Keep(match);
                    }
                    flag.stand = baseT;
                    Keep(flag);
                    foreach (GrassPatch g in Object.FindObjectsByType<GrassPatch>(FindObjectsSortMode.None))
                    {
                        if (InGrass(g, p)) problems.Add("The " + side.ToLowerInvariant() + " flag stands in tall grass. Move one of the two.");
                    }
                }
            }
            if ((info.mode == LevelMode.TeamDeathmatch || info.mode == LevelMode.CaptureTheFlag) && player != null && enemies > 0 && allies == 0)
                problems.Add("Note: you have no teammates. Fine, but the revive option needs one.");

            // drops placed after the level was opened: the mission knows all of them again
            VehicleMission drop = Object.FindFirstObjectByType<VehicleMission>();
            Transform[] at = Object.FindObjectsByType<LevelPiece>(FindObjectsSortMode.None).Where(p => p.piece == "mode/drop").Select(p => p.transform).ToArray();
            if (drop == null && at.Length > 0)
            {
                drop = AddManager<VehicleMission>(gm.transform.parent, "VehicleMission");
                WireMission(drop);
            }
            if (drop != null)
            {
                drop.spots = at;
                Keep(drop);
            }

            foreach (Ladder l in Object.FindObjectsByType<Ladder>(FindObjectsSortMode.None))
            {
                l.Probe();
                if (!l.Usable) problems.Add("A ladder at (" + l.transform.position.x.ToString("0") + ", " + l.transform.position.z.ToString("0") + ") is not at a cliff. Stand it at the foot of high ground, facing it.");
            }
            foreach (Lift l in Object.FindObjectsByType<Lift>(FindObjectsSortMode.None))
            {
                l.Probe();
                if (!l.Usable) problems.Add("A lift at (" + l.transform.position.x.ToString("0") + ", " + l.transform.position.z.ToString("0") + ") is not at a cliff. Stand it at the foot of high ground, facing it.");
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return string.Join("\n", problems);
        }

        /// <summary>Does this patch of tall grass cover the spot (with a step of room around it)?</summary>
        static bool InGrass(GrassPatch g, Vector3 p)
        {
            Vector3 local = g.transform.InverseTransformPoint(p);
            return Mathf.Abs(local.x) < g.size.x * 0.5f + 1f && Mathf.Abs(local.z) < g.size.y * 0.5f + 1f;
        }

        // ------------------------------------------------------------------ pieces

        /// <summary>The palette of the Level Builder: id, name on the button. The part of the id before the slash is the group.</summary>
        public static readonly string[][] LevelPalette =
        {
            new[] { "ground/plateau", "High ground" }, new[] { "ground/round", "Round high ground" }, new[] { "ground/hill", "Hill" }, new[] { "ground/rock", "Rock" }, new[] { "ground/pit", "Pit" },
            new[] { "access/ladder", "Ladder" }, new[] { "access/lift", "Lift" }, new[] { "access/tower", "Watchtower" },
            new[] { "cover/wall", "Wall" }, new[] { "cover/steel", "Steel wall" }, new[] { "cover/tree", "Tree" }, new[] { "cover/grass", "Tall grass" }, new[] { "cover/barrel", "Barrel" }, new[] { "cover/crate", "Wood crate" }, new[] { "cover/supply", "Supply crate" },
            new[] { "pickup/Rifle", "Rifle" }, new[] { "pickup/Shotgun", "Shotgun" }, new[] { "pickup/SMG", "SMG" }, new[] { "pickup/MachineGun", "Machine gun" }, new[] { "pickup/Sniper", "Sniper" }, new[] { "pickup/GrenadeLauncher", "Launcher" },
            new[] { "pickup/RocketLauncher", "Bazooka" }, new[] { "pickup/Minigun", "Minigun" }, new[] { "pickup/Grenade", "Hand grenade" }, new[] { "pickup/ammo", "Ammo box" },
            new[] { "fighter/player", "You" }, new[] { "fighter/bot", "Bot" }, new[] { "fighter/dummy", "Dummy" },
            new[] { "vehicle/tank", "Tank" }, new[] { "vehicle/helicopter", "Helicopter" },
            new[] { "mode/flag", "Flag" }, new[] { "mode/drop", "Vehicle drop" },
        };

        /// <summary>Does this piece come in a blue and a red version?</summary>
        public static bool PieceHasTeam(string id)
        {
            return id == "fighter/bot" || id == "mode/flag" || id == "cover/wall";
        }

        /// <summary>Does this piece use the size fields (length, width)? And the height field?</summary>
        public static bool PieceHasSize(string id, out bool hasHeight)
        {
            hasHeight = id.StartsWith("ground/");
            return id.StartsWith("ground/") || id == "cover/wall" || id == "cover/steel" || id == "cover/grass";
        }

        /// <summary>
        /// Find the cliff next to a clicked spot: the foot of the nearest steep rise and the direction into it.
        /// <paramref name="standOff"/>: how far in front of the cliff the piece should stand. False when there is no cliff within reach.
        /// </summary>
        public static bool SnapToCliff(DestructibleTerrain terrain, Vector3 point, float standOff, out Vector3 position, out float yaw)
        {
            position = point;
            yaw = 0f;
            if (terrain == null || !terrain.Ready) return false;
            float baseY = terrain.SampleHeight(point);
            // the nearest cliff wins: the direction in which the ground starts to rise soonest and ends up high enough
            Vector3 bestDir = Vector3.zero;
            float bestAt = float.MaxValue;
            for (int k = 0; k < 36; k++)
            {
                float a = k * 10f * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                float at;
                if (!CliffAlong(terrain, point, d, baseY, out at) || at >= bestAt) continue;
                bestAt = at;
                bestDir = d;
            }
            if (bestDir != Vector3.zero)
            {
                // square up: the slope of the cliff face itself says which way is straight into it
                Vector3 face = point + bestDir * (bestAt + 0.1f);
                const float e = 0.3f;
                Vector3 slope = new Vector3(
                    terrain.SampleHeight(face + Vector3.right * e) - terrain.SampleHeight(face - Vector3.right * e), 0f,
                    terrain.SampleHeight(face + Vector3.forward * e) - terrain.SampleHeight(face - Vector3.forward * e));
                if (slope.magnitude > 0.2f)
                {
                    Vector3 straight = slope.normalized;
                    float at;
                    if (Vector3.Dot(straight, bestDir) > 0.7f && CliffAlong(terrain, point, straight, baseY, out at))
                    {
                        bestDir = straight;
                        bestAt = at;
                    }
                }
            }
            if (bestDir == Vector3.zero) return false;
            position = point + bestDir * (bestAt - standOff);
            position.y = terrain.SampleHeight(position);
            yaw = Mathf.Round(Mathf.Atan2(bestDir.x, bestDir.z) * Mathf.Rad2Deg);
            return true;
        }

        /// <summary>Walking from a spot in one direction: where does a cliff start (ground 0.3 m up) and is it a real one (0.9 m or more)?</summary>
        static bool CliffAlong(DestructibleTerrain terrain, Vector3 point, Vector3 dir, float baseY, out float start)
        {
            start = -1f;
            float top = baseY, before = baseY;
            const float step = 0.04f;
            for (float r = 0.1f; r <= 3.5f; r += step)
            {
                float h = terrain.SampleHeight(point + dir * r);
                if (start < 0f && h > baseY + 0.3f)
                {
                    // the exact spot between the last two samples
                    float t = h - before > 0.0001f ? Mathf.Clamp01((baseY + 0.3f - before) / (h - before)) : 1f;
                    start = r - step + step * t;
                }
                before = h;
                top = Mathf.Max(top, h);
            }
            return start >= 0f && top - baseY >= 0.9f;
        }

        /// <summary>
        /// Put one piece of the palette into the open level. <paramref name="option"/>: the class of a bot ("Medic").
        /// <paramref name="size"/> and <paramref name="height"/>: for ground shapes, walls and grass (zero = the default of the piece).
        /// </summary>
        public static GameObject PlacePiece(string id, Vector3 point, float yaw, int team, string option, Vector2 size, float height)
        {
            DestructibleTerrain terrain = Object.FindFirstObjectByType<DestructibleTerrain>();
            if (terrain == null) return null;
            float x = point.x, z = point.z;
            GameObject go = null;
            bool sit = true;
            int slash = id.IndexOf('/');
            string group = slash > 0 ? id.Substring(0, slash) : id, what = slash > 0 ? id.Substring(slash + 1) : "";
            switch (group)
            {
                case "ground":
                {
                    go = new GameObject("Shape");
                    go.transform.SetParent(terrain.transform, false);
                    go.transform.SetPositionAndRotation(new Vector3(x, terrain.transform.position.y, z), Quaternion.Euler(0f, yaw, 0f));
                    TerrainShape shape = go.AddComponent<TerrainShape>();
                    switch (what)
                    {
                        case "plateau": shape.kind = TerrainShapeKind.Plateau; shape.size = new Vector2(10f, 7f); shape.height = 2.2f; shape.edge = 0.5f; go.name = "High ground"; break;
                        case "round": shape.kind = TerrainShapeKind.RoundPlateau; shape.size = new Vector2(7f, 7f); shape.height = 2.2f; shape.edge = 0.5f; go.name = "Round high ground"; break;
                        case "hill": shape.kind = TerrainShapeKind.Hill; shape.size = new Vector2(11f, 11f); shape.height = 1.4f; shape.edge = 3.4f; go.name = "Hill"; break;
                        case "rock": shape.kind = TerrainShapeKind.Rock; shape.size = new Vector2(4f, 2.6f); shape.height = 1.9f; shape.edge = 0.8f; go.name = "Rock"; break;
                        default: shape.kind = TerrainShapeKind.Pit; shape.size = new Vector2(5f, 5f); shape.height = 1.1f; shape.edge = 1.6f; go.name = "Pit"; break;
                    }
                    if (size.x > 0.1f) shape.size = new Vector2(size.x, size.y > 0.1f ? size.y : shape.size.y);
                    if (height > 0.05f) shape.height = height;
                    sit = false;
                    break;
                }
                case "access":
                {
                    if (what == "tower")
                    {
                        go = TowerAt(LevelParent("Gameplay", "Access"), terrain, x, z, yaw);
                        break;
                    }
                    bool ladder = what == "ladder";
                    Vector3 pos;
                    float cliffYaw;
                    // a click near a cliff puts it against that cliff, facing it
                    if (SnapToCliff(terrain, point, ladder ? 0.3f : 1.25f, out pos, out cliffYaw))
                    {
                        x = pos.x;
                        z = pos.z;
                        yaw = cliffYaw;
                    }
                    go = Place(ladder ? "Ladder" : "Lift", LevelParent("Gameplay", "Access"), terrain, x, z, yaw);
                    break;
                }
                case "cover":
                    switch (what)
                    {
                        case "wall":
                        {
                            CarvableBlock b = PlaceWall(team == Teams.Player ? "CarvableWall_Blue" : team == Teams.Enemy ? "CarvableWall_Red" : "CarvableWall", LevelParent("Environment", "Walls"), terrain, x, z, yaw, size.x > 0.1f ? size.x : 5f);
                            go = b != null ? b.gameObject : null;
                            break;
                        }
                        case "steel": go = SteelWall(LevelParent("Environment", "Walls"), terrain, x, z, yaw, size.x > 0.1f ? size.x : 4f); break;
                        case "tree": go = TreeAt(LevelParent("Environment", "Trees"), terrain, x, z); break;
                        case "grass":
                        {
                            GrassPatch g = PlaceGrass(LevelParent("Environment", "Grass"), terrain, x, z, size.x > 0.1f ? size.x : 5f, size.y > 0.1f ? size.y : 4f);
                            go = g != null ? g.gameObject : null;
                            sit = false;
                            break;
                        }
                        case "barrel": go = Place("Barrel_Explosive", LevelParent("Environment", "Props"), terrain, x, z, yaw); break;
                        case "crate": go = Place("Crate_Wood", LevelParent("Environment", "Props"), terrain, x, z, yaw); break;
                        default: go = Place("Crate_Supply", LevelParent("Environment", "Props"), terrain, x, z, yaw); break;
                    }
                    break;
                case "pickup":
                    if (what == "ammo") go = Place("AmmoPickup", LevelParent("Gameplay", "Pickups"), terrain, x, z, 0f);
                    else
                    {
                        go = Place("WeaponPickup", LevelParent("Gameplay", "Pickups"), terrain, x, z, 0f, "Pickup_" + what);
                        if (go != null)
                        {
                            WeaponPickup p = go.GetComponent<WeaponPickup>();
                            p.weapon = Weapon(what);
                            Keep(p);
                            if (p.label != null && p.weapon != null)
                            {
                                p.label.text = p.weapon.displayName.ToUpperInvariant();
                                Keep(p.label);
                            }
                        }
                    }
                    break;
                case "fighter":
                    if (what == "dummy")
                    {
                        go = Place("TargetDummy", LevelParent("Gameplay", "Fighters"), terrain, x, z, yaw);
                        break;
                    }
                    if (what == "player")
                    {
                        // only one of you: placing again moves you
                        Soldier existing = Object.FindObjectsByType<Soldier>(FindObjectsSortMode.None).FirstOrDefault(s => s.isPlayer);
                        if (existing != null)
                        {
                            go = existing.gameObject;
                            Undo.RecordObject(go.transform, "Move player");
                            go.transform.SetPositionAndRotation(new Vector3(x, terrain.SampleHeight(x, z) + 0.02f, z), Quaternion.Euler(0f, yaw, 0f));
                            Keep(go.transform);
                            return go;
                        }
                        go = Place("Soldier_Player", LevelParent("Gameplay", "Fighters"), terrain, x, z, yaw, "Player");
                    }
                    else
                    {
                        bool blue = team == Teams.Player;
                        go = Place(blue ? "Soldier_Ally" : "Soldier_Bot", LevelParent("Gameplay", "Fighters"), terrain, x, z, yaw, blue ? "Ally" : "Enemy");
                        if (go != null)
                        {
                            Soldier s = go.GetComponent<Soldier>();
                            s.team = blue ? Teams.Player : Teams.Enemy;
                            s.soldierClass = ClassAsset(string.IsNullOrEmpty(option) ? "Assault" : option);
                            Keep(s);
                            go.name = (blue ? "Ally " : "Enemy ") + (s.soldierClass != null ? s.soldierClass.displayName : "");
                        }
                    }
                    break;
                case "vehicle":
                    go = Place(what == "tank" ? "Tank" : "Helicopter", LevelParent("Gameplay", "Vehicles"), terrain, x, z, yaw);
                    break;
                case "mode":
                {
                    if (what == "drop")
                    {
                        // only a spot: the vehicle comes when the match runs
                        go = Spot(LevelParent("Gameplay", "Vehicle drops"), terrain, "Vehicle drop", x, z).gameObject;
                        break;
                    }
                    bool blue = team == Teams.Player;
                    // one flag per side: placing again moves it
                    Flag existing = Object.FindObjectsByType<Flag>(FindObjectsSortMode.None).FirstOrDefault(f => f.team == (blue ? Teams.Player : Teams.Enemy));
                    if (existing != null)
                    {
                        go = existing.gameObject;
                        Undo.RecordObject(go.transform, "Move flag");
                        go.transform.position = new Vector3(x, terrain.SampleHeight(x, z) + 0.02f, z);
                        Keep(go.transform);
                        return go;
                    }
                    go = Place(blue ? "Flag_Blue" : "Flag_Red", LevelParent("Gameplay", "Mode"), terrain, x, z, 0f, blue ? "Blue Flag" : "Red Flag");
                    break;
                }
            }
            if (go == null) return null;
            LevelPiece piece = go.GetComponent<LevelPiece>();
            if (piece == null) piece = go.AddComponent<LevelPiece>();
            piece.piece = id;
            piece.sitOnGround = sit;
            Keep(piece);
            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }

        /// <summary>Put every placed piece back on the ground (after the ground changed).</summary>
        public static void SeatPieces()
        {
            DestructibleTerrain terrain = Object.FindFirstObjectByType<DestructibleTerrain>();
            if (terrain == null || !terrain.Ready) return;
            foreach (LevelPiece piece in Object.FindObjectsByType<LevelPiece>(FindObjectsSortMode.None))
            {
                if (!piece.sitOnGround) continue;
                Vector3 p = piece.transform.position;
                float y = terrain.SampleHeight(p) + 0.02f;
                if (Mathf.Abs(p.y - y) < 0.005f) continue;
                p.y = y;
                piece.transform.position = p;
                Keep(piece.transform);
            }
        }

        // ------------------------------------------------------------------ keeping levels up to date

        /// <summary>Regenerate managers, camera and HUD of every level scene (what was placed in them stays). Part of "Build All Scenes".</summary>
        [MenuItem("LittleSoilders/Levels/Refresh All Levels", priority = 41)]
        public static void RefreshLevels()
        {
            foreach (string path in LevelScenes())
            {
                Scene scene = OpenScene(path);
                if (BuildLevelFrame()) EditorSceneManager.SaveScene(scene);
            }
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path.Replace('\\', '/').StartsWith(LevelDir + "/") && !File.Exists(s.path));
            foreach (string path in LevelScenes())
            {
                if (!scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>
        /// The example level: team deathmatch around a big piece of high ground with two ladders and a lift.
        /// Made with the same calls the Level Builder window makes. Only created when it does not exist yet,
        /// so changes made to it by hand are kept; the menu entry builds it again from scratch.
        /// </summary>
        public static void BuildDemoLevelIfMissing()
        {
            if (!File.Exists(DemoLevelPath)) BuildDemoLevel();
        }

        [MenuItem("LittleSoilders/Levels/Rebuild Example Level (High Ground)", priority = 42)]
        public static void BuildDemoLevel()
        {
            if (File.Exists(DemoLevelPath))
            {
                Scene open = SceneManager.GetActiveScene();
                if (open.path == DemoLevelPath) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(DemoLevelPath);
            }
            if (NewLevel("HighGround", LevelMode.TeamDeathmatch) == null) return;
            LevelInfo info = Object.FindFirstObjectByType<LevelInfo>();
            info.scoreToWin = 8;
            Keep(info);
            DestructibleTerrain terrain = Object.FindFirstObjectByType<DestructibleTerrain>();
            Vector2 none = Vector2.zero;

            // the ground: one big plateau in the middle, a smaller one on each side, two rocks
            PlacePiece("ground/plateau", new Vector3(0f, 0f, 1f), 0f, 0, "", new Vector2(15f, 10f), 2.2f);
            PlacePiece("ground/round", new Vector3(-13.5f, 0f, -11f), 0f, 0, "", new Vector2(6.5f, 6.5f), 1.8f);
            PlacePiece("ground/round", new Vector3(13.5f, 0f, -11f), 0f, 0, "", new Vector2(6.5f, 6.5f), 1.8f);
            PlacePiece("ground/rock", new Vector3(-12f, 0f, 9.5f), 30f, 0, "", new Vector2(4.5f, 2.6f), 1.9f);
            PlacePiece("ground/rock", new Vector3(12f, 0f, 9.5f), -30f, 0, "", new Vector2(4.5f, 2.6f), 1.9f);
            terrain.Rebuild();

            // ways up: a ladder on each team's side, a lift at the back, a ladder to each side plateau
            PlacePiece("access/ladder", new Vector3(-8.6f, 0f, 1f), 0f, 0, "", none, 0f);
            PlacePiece("access/ladder", new Vector3(8.6f, 0f, 1f), 0f, 0, "", none, 0f);
            PlacePiece("access/lift", new Vector3(0f, 0f, -6.2f), 0f, 0, "", none, 0f);
            PlacePiece("access/ladder", new Vector3(-13.5f, 0f, -6.9f), 0f, 0, "", none, 0f);
            PlacePiece("access/ladder", new Vector3(13.5f, 0f, -6.9f), 0f, 0, "", none, 0f);

            // cover and loot: the good guns are up top
            PlacePiece("cover/wall", new Vector3(-17f, 0f, 0f), 90f, Teams.Player, "", new Vector2(6f, 0f), 0f);
            PlacePiece("cover/wall", new Vector3(17f, 0f, 0f), 90f, Teams.Enemy, "", new Vector2(6f, 0f), 0f);
            PlacePiece("cover/wall", new Vector3(0f, 0f, 1f), 90f, Teams.Neutral, "", new Vector2(4f, 0f), 0f);
            PlacePiece("cover/grass", new Vector3(-7f, 0f, 12.5f), 0f, 0, "", new Vector2(6f, 4f), 0f);
            PlacePiece("cover/grass", new Vector3(7f, 0f, 12.5f), 0f, 0, "", new Vector2(6f, 4f), 0f);
            PlacePiece("cover/barrel", new Vector3(-9.5f, 0f, -4.5f), 0f, 0, "", none, 0f);
            PlacePiece("cover/barrel", new Vector3(9.5f, 0f, -4.5f), 0f, 0, "", none, 0f);
            PlacePiece("cover/crate", new Vector3(-4f, 0f, -12.5f), 20f, 0, "", none, 0f);
            PlacePiece("cover/crate", new Vector3(4f, 0f, -12.5f), -20f, 0, "", none, 0f);
            PlacePiece("pickup/Sniper", new Vector3(-4.5f, 0f, 3.5f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/RocketLauncher", new Vector3(4.5f, 0f, 3.5f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Minigun", new Vector3(0f, 0f, -1.8f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/MachineGun", new Vector3(-13.5f, 0f, -11f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/MachineGun", new Vector3(13.5f, 0f, -11f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Rifle", new Vector3(-19.5f, 0f, -8f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Rifle", new Vector3(19.5f, 0f, -8f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Shotgun", new Vector3(-19f, 0f, 9f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/SMG", new Vector3(19f, 0f, 9f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Grenade", new Vector3(-10f, 0f, 5.5f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Grenade", new Vector3(10f, 0f, 5.5f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/Grenade", new Vector3(0f, 0f, 12f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/ammo", new Vector3(-6f, 0f, -10f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/ammo", new Vector3(6f, 0f, -10f), 0f, 0, "", none, 0f);
            PlacePiece("pickup/ammo", new Vector3(0f, 0f, 5f), 0f, 0, "", none, 0f);

            // three against three
            PlacePiece("fighter/player", new Vector3(-23.5f, 0f, 0f), 90f, Teams.Player, "", none, 0f);
            PlacePiece("fighter/bot", new Vector3(-23.5f, 0f, 4f), 90f, Teams.Player, "Medic", none, 0f);
            PlacePiece("fighter/bot", new Vector3(-23.5f, 0f, -4f), 90f, Teams.Player, "Engineer", none, 0f);
            PlacePiece("fighter/bot", new Vector3(23.5f, 0f, 0f), -90f, Teams.Enemy, "Assault", none, 0f);
            PlacePiece("fighter/bot", new Vector3(23.5f, 0f, 4f), -90f, Teams.Enemy, "Heavy", none, 0f);
            PlacePiece("fighter/bot", new Vector3(23.5f, 0f, -4f), -90f, Teams.Enemy, "Sniper", none, 0f);

            SeatPieces();
            BuildLevelFrame();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }
    }
}
