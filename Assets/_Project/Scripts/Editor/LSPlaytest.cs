using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Scripted playtests: they play the real game in the editor, frame by frame, and write down numbers.
    /// Start play mode in the right scene first, then call one of the public methods (from the MCP "execute code" tool or a menu).
    /// Every frame is exactly 0.02 s of game time, however fast the computer is, so two runs can be compared.
    /// Results: <see cref="Report"/> and Temp/playtest.txt.
    /// </summary>
    public static class LSPlaytest
    {
        static IEnumerator job;
        static string jobName = "";
        static readonly StringBuilder report = new StringBuilder();
        static int framesDone;
        /// <summary>How long the editor plays before it lets anything else happen.</summary>
        public static int SliceMs = 1600;
        static bool fogBefore;
        static float viewBefore;

        public static bool Running { get { return job != null; } }
        public static string Report { get { return (Running ? "[running: " + jobName + ", " + (framesDone * 0.02f).ToString("0") + " s played]\n" : "[done: " + jobName + "]\n") + report; } }

        static string N(float v, string format = "0.0")
        {
            return v.ToString(format, CultureInfo.InvariantCulture);
        }

        static void Line(string text)
        {
            report.AppendLine(text);
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp/playtest.txt"), report.ToString()); }
            catch (IOException) { }
        }

        static string Begin(string name, IEnumerator what)
        {
            if (!EditorApplication.isPlaying) return "Start play mode first.";
            Stop();
            report.Length = 0;
            jobName = name;
            job = what;
            framesDone = 0;
            fogBefore = FogRules.on;
            viewBefore = FogRules.viewRadius;
            EditorApplication.isPaused = true;
            EditorApplication.update += Tick;
            return "started: " + name;
        }

        public static void Stop()
        {
            EditorApplication.update -= Tick;
            if (job != null)
            {
                FogRules.on = fogBefore;
                FogRules.viewRadius = viewBefore;
            }
            job = null;
        }

        static void Tick()
        {
            if (job == null || !EditorApplication.isPlaying)
            {
                Stop();
                return;
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // more than a second at a time: an editor in the background only ticks about once a second
            while (watch.ElapsedMilliseconds < SliceMs)
            {
                bool more;
                try { more = job.MoveNext(); }
                catch (System.Exception e)
                {
                    Line("ERROR " + e);
                    more = false;
                }
                if (!more)
                {
                    Stop();
                    return;
                }
                EditorApplication.Step();
                framesDone++;
            }
        }

        // ------------------------------------------------------------------ for a caller that waits (the MCP "execute code" tool)

        /// <summary>
        /// Play on right now, for this many milliseconds of real time. An editor in the background hardly ticks by itself;
        /// up to about 55000 works in one call.
        /// </summary>
        public static string Pump(int milliseconds)
        {
            int before = SliceMs;
            SliceMs = milliseconds;
            Tick();
            SliceMs = before;
            return Report;
        }

        /// <summary>Play this many frames.</summary>
        public static void Step(int frames)
        {
            EditorApplication.isPaused = true;
            for (int i = 0; i < frames; i++) EditorApplication.Step();
        }

        /// <summary>A picture of the game with its HUD: Temp/name.png.</summary>
        public static void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp/" + name + ".png"));
            Step(2);
        }

        /// <summary>A place on the ground.</summary>
        public static Vector3 At(float x, float z)
        {
            DestructibleTerrain t = DestructibleTerrain.I;
            return new Vector3(x, t != null ? t.transform.position.y + t.SampleHeight(x, z) + 0.05f : 0.05f, z);
        }

        static int seen = -1;

        /// <summary>
        /// Drawing nothing makes a run several times faster. The camera stays on and shows an empty picture: with it switched off
        /// the screen is never wiped and the HUD smears all over it.
        /// </summary>
        static void Blind(bool on)
        {
            if (GameCamera.I == null || GameCamera.I.Cam == null) return;
            Camera cam = GameCamera.I.Cam;
            if (on && cam.cullingMask != 0) seen = cam.cullingMask;
            cam.cullingMask = on ? 0 : seen;
        }

        // ------------------------------------------------------------------ guns: how long does a kill take?

        /// <summary>
        /// The player clicks four times a second at one bot. Scene: CombatTest.
        /// <paramref name="guns"/>: asset names with commas, <paramref name="distances"/>: meters with commas.
        /// <paramref name="mode"/>: "still", "strafe" (the bot runs from side to side) or "run" (both of them do).
        /// </summary>
        public static string Guns(string guns, string distances, string mode, int rounds)
        {
            return Begin("guns " + mode, GunJob(guns.Split(','), distances.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray(), mode, rounds));
        }

        static IEnumerator GunJob(string[] guns, float[] distances, string mode, int rounds)
        {
            Blind(true);
            FogRules.on = false;
            GameManager gm = GameManager.I;
            Soldier player = gm.player;
            Soldier bot = gm.bots[0];
            BotController.Frozen = true;
            for (int i = 1; i < gm.bots.Length; i++) gm.bots[i].gameObject.SetActive(false);
            GameInput input = GameInput.I;
            input.scripted = true;
            player.health.invulnerable = true;
            gm.botRespawnDelay = 0.3f;
            BotController brain = bot.GetComponent<BotController>();
            Line("mode " + mode + ", bot " + bot.health.maxHealth + " health; seconds from the first click to the kill (clicks), - = not within 10 s");
            foreach (string name in guns)
            {
                WeaponDefinition w = LoadWeapon(name.Trim());
                if (w == null) continue;
                var row = new StringBuilder(name.Trim().PadRight(16));
                foreach (float distance in distances)
                {
                    if (distance > w.range + 0.4f)
                    {
                        row.Append((N(distance, "0.#") + " m: out of reach").PadRight(26));
                        continue;
                    }
                    float seconds = 0f, clicks = 0f;
                    int kills = 0;
                    for (int r = 0; r < rounds; r++)
                    {
                        int guard = 0;
                        while (!bot.IsAlive && guard++ < 400) yield return null;
                        bot.health.invulnerable = false;
                        brain.enabled = false;
                        player.holder.EquipUnlimited(w);
                        bot.health.ResetHealth();
                        Vector3 from = new Vector3(-12f, 0.05f, 9f);
                        player.motor.Teleport(from);
                        bot.motor.Teleport(from + Vector3.right * distance);
                        player.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                        input.ClearQueues();
                        input.scriptedMove = Vector2.zero;
                        for (int i = 0; i < 20; i++) yield return null;
                        float start = Time.time, nextClick = Time.time, flip = Random.Range(0.2f, 0.9f);
                        float side = 1f, mySide = -1f, myFlip = Random.Range(0.2f, 0.9f);
                        int used = 0;
                        while (bot.IsAlive && Time.time - start < 10f)
                        {
                            if (Time.time >= nextClick)
                            {
                                nextClick += 0.25f;
                                input.scriptedClick = true;
                                used++;
                            }
                            if (mode != "still")
                            {
                                if ((flip -= 0.02f) <= 0f)
                                {
                                    side = -side;
                                    flip = Random.Range(0.6f, 1.2f);
                                }
                                bot.motor.SetMove(new Vector3(0f, 0f, side));
                            }
                            // standing still means still: without this the hits push him out of reach
                            else bot.motor.Stop();
                            if (mode == "run")
                            {
                                if ((myFlip -= 0.02f) <= 0f)
                                {
                                    mySide = -mySide;
                                    myFlip = Random.Range(0.6f, 1.2f);
                                }
                                input.scriptedMove = new Vector2(0f, mySide);
                            }
                            yield return null;
                        }
                        input.scriptedMove = Vector2.zero;
                        if (bot.IsAlive) continue;
                        kills++;
                        seconds += Time.time - start;
                        clicks += used;
                    }
                    row.Append((N(distance, "0.#") + " m: " + (kills == 0 ? "-" : N(seconds / kills) + " s (" + N(clicks / kills) + ")" + (kills < rounds ? " " + kills + "/" + rounds : ""))).PadRight(26));
                }
                Line(row.ToString());
            }
            input.scripted = false;
            Blind(false);
        }

        // ------------------------------------------------------------------ the player against one bot

        /// <summary>
        /// Somebody who plays the way most people do walks up to one bot, clicks four times a second as soon as it is in reach, and runs
        /// from side to side meanwhile. Who is left standing? Scene: CombatTest.
        /// </summary>
        public static string Fight(string gun, string botGuns, int rounds)
        {
            return Begin("fight", FightJob(gun, botGuns.Split(','), rounds));
        }

        static IEnumerator FightJob(string gun, string[] botGuns, int rounds)
        {
            Blind(true);
            GameManager gm = GameManager.I;
            Soldier player = gm.player, bot = gm.bots[0];
            for (int i = 1; i < gm.bots.Length; i++) gm.bots[i].gameObject.SetActive(false);
            GameInput input = GameInput.I;
            input.scripted = true;
            gm.botRespawnDelay = 0.3f;
            gm.playerRespawnDelay = 0.3f;
            gm.botSpawnProtection = 0f;
            gm.spawnProtection = 0f;
            BotController brain = bot.GetComponent<BotController>();
            brain.role = BotRole.Hunter;
            BotController.Frozen = false;
            int botShots = 0;
            bot.holder.Shot += (w, d) => botShots++;
            Line("bots are " + BotRules.Level + ", player " + player.health.maxHealth + " health with " + gun + ", bot " + bot.health.maxHealth + " health");
            WeaponDefinition mine = LoadWeapon(gun);
            foreach (string name in botGuns)
            {
                WeaponDefinition his = LoadWeapon(name.Trim());
                if (his == null) continue;
                int won = 0, lost = 0;
                float left = 0f, length = 0f, firstShot = 0f, shots = 0f, dealt = 0f;
                int answered = 0;
                for (int r = 0; r < rounds; r++)
                {
                    int guard = 0;
                    while ((!bot.IsAlive || !player.IsAlive) && guard++ < 600) yield return null;
                    input.scriptedMove = Vector2.zero;
                    input.ClearQueues();
                    player.motor.Teleport(new Vector3(-16f, 0.05f, 9f));
                    bot.motor.Teleport(new Vector3(-4f, 0.05f, 9f));
                    player.holder.EquipUnlimited(mine);
                    bot.holder.EquipUnlimited(his);
                    player.health.invulnerable = bot.health.invulnerable = false;
                    player.health.ResetHealth();
                    bot.health.ResetHealth();
                    botShots = 0;
                    float start = Time.time, nextClick = 0f, inReach = -1f, first = -1f, flip = 0.6f, side = 1f;
                    while (bot.IsAlive && player.IsAlive && Time.time - start < 25f)
                    {
                        Vector3 to = MathUtil.Flat(bot.transform.position - player.transform.position);
                        float d = to.magnitude;
                        Vector3 dir = d > 0.01f ? to / d : Vector3.right;
                        Vector3 across = new Vector3(dir.z, 0f, -dir.x) * side;
                        bool reach = d <= mine.range * 0.95f;
                        if (reach && inReach < 0f) inReach = Time.time;
                        if (first < 0f && botShots > 0) first = Time.time;
                        if ((flip -= 0.02f) <= 0f)
                        {
                            side = -side;
                            flip = Random.Range(0.5f, 1.1f);
                        }
                        Vector3 move = reach ? across * 0.9f + dir * (d > mine.range * 0.75f ? 0.4f : -0.1f) : dir;
                        input.scriptedMove = new Vector2(move.x, move.z).normalized;
                        if (reach && Time.time >= nextClick)
                        {
                            nextClick = Time.time + 0.25f;
                            input.scriptedClick = true;
                        }
                        yield return null;
                    }
                    length += Time.time - start;
                    shots += botShots;
                    dealt += player.health.maxHealth - (player.IsAlive ? player.health.Current : 0f);
                    if (first >= 0f && inReach >= 0f)
                    {
                        answered++;
                        firstShot += first - inReach;
                    }
                    if (bot.IsAlive && !player.IsAlive) lost++;
                    else if (player.IsAlive && !bot.IsAlive)
                    {
                        won++;
                        left += player.health.Normalized;
                    }
                }
                Line(("  bot with " + name.Trim()).PadRight(28) + "player won " + won + ", lost " + lost + " of " + rounds
                    + "; health left when he won " + N(100f * left / Mathf.Max(1, won), "0") + "%, damage taken a fight " + N(dealt / rounds, "0")
                    + ", bot rounds fired " + N(shots / rounds) + ", first bot shot " + (answered > 0 ? N(firstShot / answered, "0.00") + " s after the player was in reach" : "never")
                    + ", " + N(length / rounds) + " s a fight");
            }
            input.scriptedMove = Vector2.zero;
            input.scripted = false;
            Blind(false);
        }

        static WeaponDefinition LoadWeapon(string name)
        {
            WeaponDefinition w = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(LSBuilder.WeaponDir + "/" + name + ".asset");
            if (w == null) Line("no gun called " + name);
            return w;
        }

        // ------------------------------------------------------------------ guns: bot against bot

        /// <summary>Two bots with one gun each fight in the open until one falls. Scene: CombatTest. Every pair plays <paramref name="rounds"/> rounds.</summary>
        public static string Duels(string guns, int rounds, float startDistance)
        {
            return Begin("duels", DuelJob(guns.Split(','), rounds, startDistance));
        }

        static IEnumerator DuelJob(string[] guns, int rounds, float startDistance)
        {
            Blind(true);
            FogRules.on = false;
            GameManager gm = GameManager.I;
            Soldier a = gm.bots[0], b = gm.bots[1];
            for (int i = 2; i < gm.bots.Length; i++) gm.bots[i].gameObject.SetActive(false);
            // the player watches from the far corner
            gm.player.health.invulnerable = true;
            gm.player.motor.Teleport(new Vector3(-24f, 0.1f, -15f));
            if (gm.player.targetable != null) gm.player.targetable.enabled = false;
            BotController.Frozen = false;
            a.team = Teams.Player;
            b.team = Teams.Enemy;
            foreach (Soldier s in new[] { a, b })
            {
                s.ApplyTeam();
                BotController c = s.GetComponent<BotController>();
                c.role = BotRole.Hunter;
                c.sightRange = 40f;
                c.loseRange = 60f;
            }
            var score = new Dictionary<string, float>();
            var played = new Dictionary<string, int>();
            foreach (string g in guns)
            {
                score[g] = 0f;
                played[g] = 0;
            }
            var table = new StringBuilder();
            for (int i = 0; i < guns.Length; i++)
            {
                for (int j = i + 1; j < guns.Length; j++)
                {
                    WeaponDefinition wa = LoadWeapon(guns[i]), wb = LoadWeapon(guns[j]);
                    if (wa == null || wb == null) continue;
                    int winsA = 0, winsB = 0;
                    float length = 0f;
                    for (int r = 0; r < rounds; r++)
                    {
                        int guard = 0;
                        while ((!a.IsAlive || !b.IsAlive) && guard++ < 600) yield return null;
                        // sides change every round
                        float flip = r % 2 == 0 ? 1f : -1f;
                        a.motor.Teleport(new Vector3(-startDistance * 0.5f * flip, 0.1f, 11f));
                        b.motor.Teleport(new Vector3(startDistance * 0.5f * flip, 0.1f, 11f));
                        a.health.ResetHealth();
                        b.health.ResetHealth();
                        a.holder.EquipUnlimited(wa);
                        b.holder.EquipUnlimited(wb);
                        a.health.invulnerable = b.health.invulnerable = false;
                        float start = Time.time;
                        while (a.IsAlive && b.IsAlive && Time.time - start < 40f) yield return null;
                        length += Time.time - start;
                        if (a.IsAlive && !b.IsAlive) winsA++;
                        else if (b.IsAlive && !a.IsAlive) winsB++;
                    }
                    score[guns[i]] += winsA;
                    score[guns[j]] += winsB;
                    played[guns[i]] += rounds;
                    played[guns[j]] += rounds;
                    table.AppendLine((guns[i] + " - " + guns[j]).PadRight(34) + winsA + " : " + winsB + "   " + N(length / rounds) + " s");
                }
            }
            Line("share of all duels won (" + rounds + " rounds a pair, start " + N(startDistance) + " m apart)");
            foreach (string g in guns.OrderByDescending(x => played[x] > 0 ? score[x] / played[x] : 0f))
                Line("  " + g.PadRight(18) + N(100f * score[g] / Mathf.Max(1, played[g]), "0") + "%");
            Line("");
            Line(table.ToString());
            Blind(false);
        }

        // ------------------------------------------------------------------ battle royale and gun race, bots only

        /// <summary>The bots play the open match to its end (the player's soldier is played by one, too). Scene: BattleRoyale or GunRace.</summary>
        public static string Alone(float seconds, bool fog)
        {
            return Begin("free for all", AloneJob(seconds, fog));
        }

        static IEnumerator AloneJob(float seconds, bool fog)
        {
            Blind(true);
            FogRules.on = fog;
            GameManager gm = GameManager.I;
            AutoPlay(gm.player, BotRole.Hunter);
            var by = new Dictionary<string, int>();
            int deaths = 0, inStorm = 0;
            float start = Time.time;
            var falls = new List<string>();
            RoyaleMatch royale = RoyaleMatch.I;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                gm.Fighter(i).Died += (s, d) =>
                {
                    deaths++;
                    if (d.pure) inStorm++;
                    string gun = d.pure ? "storm" : d.weapon != null ? d.weapon.name : "blast";
                    by[gun] = by.ContainsKey(gun) ? by[gun] + 1 : 1;
                    if (royale != null) falls.Add(N(Time.time - start, "0") + "s " + s.name + " (" + gun + ", vest " + s.VestLevel + " helmet " + s.HelmetLevel + ")");
                };
            }
            float next = 0f;
            int stuck = 0;
            var last = new Dictionary<Soldier, Vector3>();
            while (Time.time - start < seconds)
            {
                if (GameMode.I.Over) break;
                int alive = 0;
                for (int i = 0; i < gm.FighterCount; i++) if (gm.Fighter(i).IsAlive) alive++;
                if (royale != null && alive <= 1) break;
                if (Time.time >= next)
                {
                    next = Time.time + 20f;
                    int vests = 0, helmets = 0, guns = 0, wet = 0;
                    for (int i = 0; i < gm.FighterCount; i++)
                    {
                        Soldier s = gm.Fighter(i);
                        if (!s.IsAlive) continue;
                        if (s.VestLevel > 0) vests++;
                        if (s.HelmetLevel > 0) helmets++;
                        if (s.holder.weapon != null && s.holder.weapon.name != "Pistol") guns++;
                        if (s.motor.InWater) wet++;
                        Vector3 was;
                        if (last.TryGetValue(s, out was) && Vector3.Distance(was, s.transform.position) < 1f)
                        {
                            stuck++;
                            Line("    still: " + s.name + " at " + s.transform.position.ToString("0.0") + ", ground " + N(DestructibleTerrain.I.SampleHeight(s.transform.position)) + ", water " + s.motor.InWater + ", rail " + s.motor.OnRail + ", gun " + (s.holder.weapon != null ? s.holder.weapon.name : "-") + ", health " + N(s.health.Normalized, "0.00"));
                        }
                        last[s] = s.transform.position;
                    }
                    Line("  " + N(Time.time - start, "0") + " s: alive " + alive + (royale != null ? ", better gun " + guns + ", vest " + vests + ", helmet " + helmets + ", in water " + wet + ", crates left " + DestructibleProp.LootCrates.Count + ", storm radius " + N(royale.Radius, "0") : ", steps " + Steps(gm)));
                }
                yield return null;
            }
            Line(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ": over after " + N(Time.time - start, "0") + " s, deaths " + deaths + ", in the storm " + inStorm + ", seen standing still for 20 s: " + stuck);
            Line("  killed with: " + string.Join(", ", by.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value).ToArray()));
            if (falls.Count > 0) Line("  " + string.Join("; ", falls.ToArray()));
            if (GunRaceMatch.I != null) Line("  steps " + Steps(gm) + ", winner " + (GunRaceMatch.I.Winner != null ? GunRaceMatch.I.Winner.name : "nobody yet"));
            Blind(false);
        }

        static string Steps(GameManager gm)
        {
            GunRaceMatch m = GunRaceMatch.I;
            if (m == null) return "";
            var parts = new List<string>();
            for (int i = 0; i < gm.FighterCount; i++) parts.Add((m.StepOf(gm.Fighter(i)) + 1).ToString());
            return string.Join(" ", parts.ToArray());
        }

        /// <summary>The whole map from above, without fog: Temp/name.png.</summary>
        public static void MapShot(string name, float halfDepth)
        {
            bool fog = FogRules.on;
            FogRules.on = false;
            Step(30);
            var go = new GameObject("MapCamera");
            Camera c = go.AddComponent<Camera>();
            c.orthographic = true;
            c.transform.SetPositionAndRotation(new Vector3(0f, 60f, 0f), Quaternion.Euler(90f, 0f, 0f));
            c.farClipPlane = 100f;
            c.clearFlags = CameraClearFlags.SolidColor;
            var rt = new RenderTexture(1800, 1200, 24);
            c.targetTexture = rt;
            c.aspect = 1.5f;
            c.orthographicSize = halfDepth;
            c.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(1800, 1200, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, 1800, 1200), 0, 0);
            t.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp/" + name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
            Object.DestroyImmediate(go);
            rt.Release();
            FogRules.on = fog;
        }

        // ------------------------------------------------------------------ a whole flag match, bots only

        /// <summary>
        /// The bots play the open flag stage; the player's soldier is played by a bot too. Counts what happens to the flags.
        /// </summary>
        public static string FlagMatch(float seconds, bool fog)
        {
            return Begin("flag match", FlagJob(seconds, fog));
        }

        static IEnumerator FlagJob(float seconds, bool fog)
        {
            Blind(true);
            FogRules.on = fog;
            GameManager gm = GameManager.I;
            CtfMatch match = CtfMatch.I;
            if (match == null)
            {
                Line("no flag match in this scene");
                yield break;
            }
            match.scoreToWin = 999;
            AutoPlay(gm.player, BotRole.Attacker);
            var takes = new int[2];
            var captures = new int[2];
            var drops = new int[2];
            var last = new[] { Flag.State.Home, Flag.State.Home };
            var carrySum = new float[2];
            var carryStart = new float[2];
            int deaths = 0, nearFlag = 0;
            var by = new Dictionary<string, int>();
            for (int i = 0; i < gm.FighterCount; i++)
            {
                gm.Fighter(i).Died += (s, d) =>
                {
                    deaths++;
                    string gun = d.weapon != null ? d.weapon.name : "other";
                    by[gun] = by.ContainsKey(gun) ? by[gun] + 1 : 1;
                    // a thief who falls within 8 m of the flag he came for
                    Flag f = match.EnemyFlagOf(s.team);
                    if (f != null && Vector3.Distance(MathUtil.Flat(s.transform.position), MathUtil.Flat(f.HomePosition)) < 8f) nearFlag++;
                };
            }
            VehicleMission mission = VehicleMission.I;
            var claims = new int[2];
            var rides = new float[2];
            var towers = new float[2];
            int dropped = 0;
            VehicleMission.Phase phase = mission != null ? mission.Now : VehicleMission.Phase.Waiting;
            float start = Time.time;
            float firstTake = -1f, firstCapture = -1f;
            while (Time.time - start < seconds)
            {
                for (int t = 0; t < 2; t++)
                {
                    Flag f = match.flags[t];
                    int thief = 1 - t;
                    if (f.Current == last[t]) continue;
                    if (f.Current == Flag.State.Carried)
                    {
                        if (last[t] == Flag.State.Home) takes[thief]++;
                        carryStart[t] = Time.time;
                        if (firstTake < 0f) firstTake = Time.time - start;
                    }
                    if (last[t] == Flag.State.Carried)
                    {
                        carrySum[thief] += Time.time - carryStart[t];
                        if (f.Current == Flag.State.Dropped) drops[thief]++;
                        else if (firstCapture < 0f) firstCapture = Time.time - start;
                    }
                    last[t] = f.Current;
                }
                captures[0] = match.Score[0];
                captures[1] = match.Score[1];
                if (mission != null)
                {
                    if (mission.Now != phase)
                    {
                        phase = mission.Now;
                        if (phase == VehicleMission.Phase.Open) dropped++;
                        if (phase == VehicleMission.Phase.Claimed && mission.Current != null && mission.Current.OwnerTeam >= 0) claims[mission.Current.OwnerTeam]++;
                    }
                    if (mission.Current != null && mission.Current.Driver != null) rides[mission.Current.Driver.team] += 0.02f;
                }
                foreach (Watchtower w in Watchtower.All)
                {
                    if (w.Occupant != null) towers[w.Occupant.team] += 0.02f;
                }
                yield return null;
            }
            Line(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ", " + N(seconds, "0") + " s of game time, 3 bots against 3, fog " + (fog ? "on" : "off"));
            for (int t = 0; t < 2; t++)
                Line((t == 0 ? "  blue: " : "  red:  ") + takes[t] + " times the flag was taken, " + drops[t] + " times dropped, " + captures[t] + " captures");
            Line("  first taken after " + N(firstTake) + " s, first capture after " + N(firstCapture) + " s, deaths " + deaths + " (" + nearFlag + " of them thieves within 8 m of the flag)");
            if (mission != null)
                Line("  vehicles: " + dropped + " dropped, claimed by blue " + claims[0] + ", by red " + claims[1] + "; driven for " + N(rides[0], "0") + " s by blue, " + N(rides[1], "0") + " s by red");
            Line("  on a watchtower: blue " + N(towers[0], "0") + " s, red " + N(towers[1], "0") + " s");
            Line("  killed with: " + string.Join(", ", by.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value).ToArray()));
            var ranking = new List<FighterScore>();
            gm.Ranking(ranking);
            Line("  " + string.Join(", ", ranking.Select(r => r.who.name + " " + r.kills + "/" + r.deaths + "/" + r.flags).ToArray()) + "  (kills/deaths/flags)");
            Blind(false);
        }

        /// <summary>Let a bot play the player's soldier (for this play session only).</summary>
        public static void AutoPlay(Soldier player, BotRole role)
        {
            if (player == null) return;
            PlayerController pc = player.GetComponent<PlayerController>();
            if (pc != null) pc.enabled = false;
            BotController bot = player.GetComponent<BotController>();
            if (bot == null) bot = player.gameObject.AddComponent<BotController>();
            bot.role = role;
            // the numbers a bot has: its speed, and its share of the bullet damage
            player.isPlayer = false;
            player.motor.speed = 3.45f;
            player.holder.leadTargets = false;
        }
    }
}
