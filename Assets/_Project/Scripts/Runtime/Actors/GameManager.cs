using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>What one fighter has done in this match (the leaderboard).</summary>
    public class FighterScore
    {
        public Soldier who;
        public int kills, deaths, flags;
        /// <summary>What counts in this mode: kills, or how far he is in the gun race.</summary>
        public int Points { get { return GameMode.I != null ? GameMode.I.PointsOf(who, kills) : kills; } }
    }

    /// <summary>Round glue: respawns, weapon drops, loot, kill count.</summary>
    [DefaultExecutionOrder(-80)]
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        [Header("Fighters")]
        public Soldier player;
        [Tooltip("Every other fighter, friend or foe.")]
        public Soldier[] bots = new Soldier[0];
        public Transform playerSpawn;
        public Transform[] botSpawns = new Transform[0];

        [Header("Weapons")]
        public WeaponDefinition starterWeapon;
        [Tooltip("The weak gun everyone starts with and falls back to while the pistol-start rule is on (debug panel, WEAPONS tab).")]
        public WeaponDefinition pistol;
        public WeaponDefinition[] botWeapons = new WeaponDefinition[0];
        public WeaponDefinition[] lootTable = new WeaponDefinition[0];
        public WeaponPickup pickupPrefab;
        public AmmoPickup ammoPrefab;
        [Tooltip("Chance that a broken wooden crate leaves an ammo box.")]
        [Range(0f, 1f)] public float crateAmmoChance = 0.4f;
        [Tooltip("One-time item a broken wooden crate can leave instead (hand grenade).")]
        public WeaponDefinition crateItem;
        [Range(0f, 1f)] public float crateItemChance = 0.25f;
        public Transform dynamicRoot;

        [Header("Loot crates")]
        [Tooltip("Chance that a loot crate is empty.")]
        [Range(0f, 1f)] public float lootNothing = 0f;
        [Tooltip("Chance that it leaves an ammo box instead of a gun.")]
        [Range(0f, 1f)] public float lootAmmo = 0f;
        [Tooltip("Vests and helmets: the prefab of the pickup. Empty = there are none in this scene.")]
        public GearPickup gearPrefab;
        [Tooltip("Chance that a crate leaves a vest or a helmet instead of a gun...")]
        [Range(0f, 1f)] public float lootGear = 0f;
        [Tooltip("...and that it leaves a second thing as well.")]
        [Range(0f, 1f)] public float lootSecond = 0f;
        [Tooltip("How often a vest or helmet is light, combat, heavy.")]
        public float[] gearWeight = { 60f, 30f, 10f };
        [Tooltip("Planks that fly when a loot crate bursts.")]
        public Material plankMaterial;
        [Tooltip("How often a gun of tier 1, 2, 3, 4 comes out of a loot crate, weighed against each other gun of the loot table. Empty = every gun equally often.")]
        public float[] lootTierWeight = new float[0];

        [Header("Classes")]
        [Tooltip("Every kind of soldier the player can be, in the order of the CLASS tab on the debug panel.")]
        public SoldierClass[] classes = new SoldierClass[0];
        [Tooltip("Off = everyone starts with the scene's starter gun and classes only bring their traits (buried loot).")]
        public bool classGuns = true;
        [Tooltip("The bomb of classes that carry one in every game mode (engineer).")]
        public WeaponDefinition classBomb;

        [Header("The bomb button: a hand grenade, or dynamite")]
        [Tooltip("Lobbed explosive every fighter can throw when it is charged. Empty = this scene has none (engineers still carry their dynamite).")]
        public WeaponDefinition superWeapon;
        [Tooltip("Seconds to charge it by just waiting.")]
        public float superChargeTime = 12f;
        [Tooltip("Charge gained per point of damage dealt to enemies. 0 = only waiting helps.")]
        public float superChargePerDamage = 0.0011f;
        [Tooltip("How far it is charged when a fighter comes to life (1 = ready at once).")]
        [Range(0f, 1f)] public float superStartCharge = 0f;

        [Header("Ground rules of this scene")]
        [Tooltip("What a hole means when this scene is opened. Changes made on the debug panel are kept until another scene is loaded.")]
        public HoleMode defaultHoleMode = HoleMode.Slopes;
        public float defaultDigDepth = 1.5f;
        public float defaultLiquidDepth = 0.6f;

        [Header("Timing")]
        public float playerRespawnDelay = 2.4f;
        public float botRespawnDelay = 5f;
        [Tooltip("Bots with a home come back this close to it (meters). 0 = exactly there.")]
        public float homeScatter = 1.2f;
        public float spawnProtection = 1.6f;
        [Tooltip("Seconds a bot cannot be hurt after it came back.")]
        public float botSpawnProtection = 0.8f;

        public int Kills { get; private set; }
        public int Deaths { get; private set; }
        /// <summary>Kills of the person playing that followed each other within a few seconds (1 = a single kill).</summary>
        public int Streak { get; private set; }

        [Tooltip("Seconds between two kills that still count as a double kill.")]
        public float streakWindow = 4.5f;
        float lastKillTime = -99f;

        static string lastScene;
        /// <summary>True when the scene that just loaded is a different one than before (not an arena reset).</summary>
        public static bool SceneChanged { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            lastScene = null;
        }

        void Awake()
        {
            I = this;
            // coming from another scene: start with this scene's own ground rules.
            // Same scene again (arena reset): keep whatever was set on the debug panel.
            string scene = gameObject.scene.name;
            SceneChanged = scene != lastScene;
            if (SceneChanged)
            {
                lastScene = scene;
                HoleRules.mode = defaultHoleMode;
                HoleRules.digDepth = defaultDigDepth;
                HoleRules.liquidDepth = defaultLiquidDepth;
                HoleRules.waterDamagePerSecond = 0f;
                HoleRules.Apply();
            }
            // the person playing brings the class and upgrades chosen in the meta game (for now: the CLASS debug tab)
            SoldierClass chosen = PlayerClass;
            if (player != null && chosen != null)
            {
                player.soldierClass = chosen;
                player.classPicks = ClassLoadout.Picks(chosen);
            }
        }

        /// <summary>The class the person playing has picked, or null when this scene has no classes.</summary>
        public SoldierClass PlayerClass
        {
            get
            {
                if (classes == null || classes.Length == 0) return null;
                return classes[Mathf.Clamp(ClassLoadout.PlayerClass, 0, classes.Length - 1)];
            }
        }

        /// <summary>Re-read class and upgrade choices and apply them to the player right away.</summary>
        public void ApplyPlayerClass()
        {
            SoldierClass chosen = PlayerClass;
            if (player == null || chosen == null) return;
            player.SetClass(chosen, ClassLoadout.Picks(chosen));
        }

        /// <summary>Every fighter of the scene: the player first, then the bots.</summary>
        public int FighterCount { get { return bots.Length + (player != null ? 1 : 0); } }
        public Soldier Fighter(int index)
        {
            if (player != null)
            {
                if (index == 0) return player;
                index--;
            }
            return index >= 0 && index < bots.Length ? bots[index] : null;
        }

        // ------------------------------------------------------------------ the leaderboard

        readonly List<FighterScore> scores = new List<FighterScore>();

        /// <summary>The numbers of one fighter (they start at zero when he is asked for the first time).</summary>
        public FighterScore ScoreOf(Soldier s)
        {
            if (s == null) return null;
            for (int i = 0; i < scores.Count; i++)
            {
                if (scores[i].who == s) return scores[i];
            }
            var fresh = new FighterScore();
            fresh.who = s;
            scores.Add(fresh);
            return fresh;
        }

        /// <summary>Every fighter, the best one first: most kills, then most flags, then fewest deaths; the person playing wins a tie.</summary>
        public void Ranking(List<FighterScore> into)
        {
            into.Clear();
            for (int i = 0; i < FighterCount; i++)
            {
                Soldier s = Fighter(i);
                if (s != null) into.Add(ScoreOf(s));
            }
            // by hand and stable: equal fighters must not swap places from one frame to the next
            for (int i = 1; i < into.Count; i++)
            {
                FighterScore x = into[i];
                int k = i - 1;
                while (k >= 0 && Better(x, into[k]))
                {
                    into[k + 1] = into[k];
                    k--;
                }
                into[k + 1] = x;
            }
        }

        static bool Better(FighterScore a, FighterScore b)
        {
            int pa = a.Points, pb = b.Points;
            if (pa != pb) return pa > pb;
            if (a.flags != b.flags) return a.flags > b.flags;
            return a.deaths < b.deaths;
        }

        /// <summary>He brought a flag home.</summary>
        public void CountFlag(Soldier s)
        {
            if (s != null) ScoreOf(s).flags++;
        }

        void CountKill(Soldier victim, DamageInfo info)
        {
            ScoreOf(victim).deaths++;
            Soldier killer = Killer(info);
            if (killer != null && killer != victim && killer.team != victim.team) ScoreOf(killer).kills++;
        }

        void Start()
        {
            if (player != null) player.Died += OnPlayerDied;
            foreach (Soldier b in bots)
            {
                if (b != null) b.Died += OnBotDied;
            }
        }

        /// <summary>Reload the scene: fresh ground, walls, barrels and fighters. Bound to R and to the HUD button.</summary>
        /// <summary>The start-gun rule was switched: everyone still holding a starter gun gets the new one.</summary>
        public void RefreshStarters()
        {
            for (int i = 0; i < FighterCount; i++)
            {
                Soldier s = Fighter(i);
                if (s != null) s.RefreshStarter();
            }
        }

        public void ResetArena()
        {
            Time.timeScale = 1f;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) UnityEngine.SceneManagement.SceneManager.LoadScene(scene.buildIndex);
            else UnityEngine.SceneManagement.SceneManager.LoadScene(scene.name);
        }

        // ------------------------------------------------------------------ pickups

        /// <summary><paramref name="ammo"/>: attacks left in the gun; negative = full.</summary>
        public WeaponPickup SpawnPickup(WeaponDefinition def, Vector3 position, Vector3 popFrom, int ammo = -1)
        {
            if (def == null || pickupPrefab == null) return null;
            WeaponPickup p = Instantiate(pickupPrefab, popFrom, Quaternion.identity, dynamicRoot);
            p.ammo = ammo;
            p.Setup(def, position, true, popFrom);
            return p;
        }

        public void SpawnAmmo(Vector3 position)
        {
            if (ammoPrefab == null || !WeaponRules.limitedAmmo) return;
            AmmoPickup a = Instantiate(ammoPrefab, position, Quaternion.identity, dynamicRoot);
            a.respawns = false;
        }

        /// <summary>Plain wooden crates sometimes leave ammo.</summary>
        public void DropCrateAmmo(Vector3 position)
        {
            float roll = Random.value;
            if (crateItem != null && roll < crateItemChance) SpawnPickup(crateItem, position, position + Vector3.up * 0.6f);
            else if (roll < crateItemChance + crateAmmoChance) SpawnAmmo(position);
        }

        public void DropLoot(WeaponDefinition fixedLoot, Vector3 position)
        {
            WeaponDefinition def = fixedLoot;
            if (def == null)
            {
                // a crate is a gamble: nothing, ammo, or a gun (the better the gun, the less often)
                float roll = Random.value;
                if (roll < lootNothing)
                {
                    DamageNumbers.ShowText(position + Vector3.up * 1.4f, "EMPTY", DamageNumbers.Style.Normal, 0.9f);
                    return;
                }
                if (WeaponRules.limitedAmmo && roll < lootNothing + lootAmmo)
                {
                    SpawnAmmo(position);
                    return;
                }
                def = PickLoot();
            }
            if (def != null) SpawnPickup(def, position, position + Vector3.up * 0.6f);
        }

        /// <summary>One thing that is in a loot crate: a gun, or a vest or a helmet.</summary>
        public struct Loot
        {
            public WeaponDefinition gun;
            public bool isGear;
            public GearKind kind;
            public int level;
            /// <summary>1 to 4: how loud the crate is about it.</summary>
            public int Tier { get { return isGear ? level + 1 : gun != null ? gun.tier : 0; } }
            public Color Color { get { return isGear ? GearRules.ColorOf(level) : gun != null ? gun.tierColor : Color.white; } }
        }

        /// <summary>What is in this crate? An empty list is an empty crate.</summary>
        public void RollLoot(WeaponDefinition fixedLoot, List<Loot> into)
        {
            into.Clear();
            if (fixedLoot != null)
            {
                into.Add(new Loot { gun = fixedLoot });
                return;
            }
            if (Random.value < lootNothing) return;
            bool gear = gearPrefab != null && Random.value < lootGear;
            into.Add(gear ? RollGear() : new Loot { gun = PickLoot() });
            // the second one is of the other kind
            if (gearPrefab != null && Random.value < lootSecond) into.Add(gear ? new Loot { gun = PickLoot() } : RollGear());
            into.RemoveAll(l => !l.isGear && l.gun == null);
        }

        Loot RollGear()
        {
            float total = 0f;
            for (int i = 0; i < gearWeight.Length; i++) total += gearWeight[i];
            float pick = Random.value * total;
            int level = 1;
            for (int i = 0; i < gearWeight.Length; i++)
            {
                level = i + 1;
                pick -= gearWeight[i];
                if (pick <= 0f) break;
            }
            return new Loot { isGear = true, kind = Random.value < 0.5f ? GearKind.Vest : GearKind.Helmet, level = level };
        }

        /// <summary><paramref name="points"/>: what is left of a used vest; negative = new.</summary>
        public GearPickup SpawnGear(GearKind kind, int level, float points, Vector3 position, Vector3 popFrom)
        {
            if (gearPrefab == null || level <= 0) return null;
            GearPickup g = Instantiate(gearPrefab, popFrom, Quaternion.identity, dynamicRoot);
            g.Setup(kind, level, points, position, popFrom);
            return g;
        }

        /// <summary>Whoever falls leaves what he wore.</summary>
        void DropGear(Soldier s)
        {
            if (gearPrefab == null || s == null) return;
            Vector3 p = s.transform.position, from = p + Vector3.up * 0.9f;
            float turn = Random.Range(0f, 360f);
            if (s.HelmetLevel > 0) SpawnGear(GearKind.Helmet, s.HelmetLevel, -1f, p + Quaternion.Euler(0f, turn, 0f) * Vector3.forward * 1.5f, from);
            if (s.VestLevel > 0 && s.Armor > 20f) SpawnGear(GearKind.Vest, s.VestLevel, s.Armor, p + Quaternion.Euler(0f, turn + 130f, 0f) * Vector3.forward * 1.5f, from);
        }

        float LootWeight(WeaponDefinition def)
        {
            if (def == null) return 0f;
            if (lootTierWeight == null || lootTierWeight.Length == 0) return 1f;
            return Mathf.Max(0f, lootTierWeight[Mathf.Clamp(def.tier - 1, 0, lootTierWeight.Length - 1)]);
        }

        /// <summary>A gun from the loot table, by its weight; not the one the player holds, when there is a choice.</summary>
        WeaponDefinition PickLoot()
        {
            if (lootTable.Length == 0) return null;
            WeaponDefinition def = null;
            for (int tries = 0; tries < 4; tries++)
            {
                float total = 0f;
                for (int i = 0; i < lootTable.Length; i++) total += LootWeight(lootTable[i]);
                if (total <= 0f) return lootTable[Random.Range(0, lootTable.Length)];
                float pick = Random.value * total;
                for (int i = 0; i < lootTable.Length; i++)
                {
                    pick -= LootWeight(lootTable[i]);
                    if (pick > 0f && i < lootTable.Length - 1) continue;
                    def = lootTable[i];
                    break;
                }
                if (player == null || player.holder.weapon != def) break;
            }
            return def;
        }

        // ------------------------------------------------------------------ deaths

        /// <summary>Did the player (on foot or in the tank) cause this?</summary>
        bool ByPlayer(DamageInfo info)
        {
            if (info.source == null || player == null) return false;
            if (info.source == player.gameObject) return true;
            Vehicle vehicle = info.source.GetComponent<Vehicle>();
            return vehicle != null && vehicle.Driver == player;
        }

        /// <summary>Whoever did this damage: the fighter himself, or the driver of the vehicle it came from.</summary>
        public static Soldier Killer(DamageInfo info)
        {
            if (info.source == null) return null;
            Soldier s = info.source.GetComponent<Soldier>();
            if (s != null) return s;
            Vehicle vehicle = info.source.GetComponent<Vehicle>();
            return vehicle != null ? vehicle.Driver : null;
        }

        /// <summary>One line for the list of who killed whom.</summary>
        void Announce(Soldier victim, DamageInfo info)
        {
            if (Hud.I == null || victim == null) return;
            Soldier killer = Killer(info);
            string how = info.weapon != null ? info.weapon.displayName.ToUpperInvariant() : (info.explosive ? "BLAST" : "");
            string who = victim.isPlayer ? "YOU" : victim.displayName;
            if (killer != null && killer != victim) Hud.I.Feed(killer.isPlayer ? "YOU" : killer.displayName, killer.team, who, victim.team, how);
            else Hud.I.Feed("", Teams.Neutral, who, victim.team, "");
        }

        void OnBotDied(Soldier bot, DamageInfo info)
        {
            CountKill(bot, info);
            if (ByPlayer(info) && bot.team != player.team)
            {
                Kills++;
                Streak = Time.time - lastKillTime < streakWindow ? Streak + 1 : 1;
                lastKillTime = Time.time;
                // a kill has to land: the game holds its breath, the view jumps in, and the line says who it was
                GameFeel.HitStop(0.08f);
                GameFeel.SlowMotion(0.45f, 0.24f);
                GameCamera.Shake(0.28f);
                GameCamera.FovPunch(-1.5f);
                Sfx.Play(SfxId.Kill, bot.transform.position, 1f, 1f + Mathf.Min(Streak - 1, 4) * 0.08f);
                if (Hud.I != null) Hud.I.Kill(bot.displayName, Streak);
            }
            Announce(bot, info);
            DropGear(bot);
            // he leaves his gun behind with what was left in it (a class gun, which never runs dry, comes full)
            if (bot.LeavesGun)
            {
                WeaponDefinition w = bot.holder.weapon;
                int left = bot.holder.Reserve;
                Vector2 r = Random.insideUnitCircle * 1.2f;
                SpawnPickup(w, bot.transform.position + new Vector3(r.x, 0f, r.y), bot.transform.position + Vector3.up * 0.8f, left);
            }
            if (GameMode.I != null) GameMode.I.OnSoldierDied(bot, info);
            if (GameMode.I == null || GameMode.I.RespawnsEnabled) StartCoroutine(RespawnBot(bot));
        }

        IEnumerator RespawnBot(Soldier bot)
        {
            yield return new WaitForSeconds(botRespawnDelay);
            if (bot == null) yield break;
            while (GameMode.I != null && GameMode.I.Over) yield return null;
            Transform picked = GameMode.I != null ? GameMode.I.PickSpawn(bot) : null;
            Transform spawn = picked != null ? picked : bot.homeSpawn != null ? bot.homeSpawn : PickBotSpawn();
            Vector3 pos = spawn != null ? spawn.position : bot.transform.position;
            if (picked != null || bot.homeSpawn != null) pos = FreeSpot(pos, homeScatter, bot);
            Quaternion rot = spawn != null ? spawn.rotation : bot.transform.rotation;
            if (DestructibleTerrain.I != null) pos.y = DestructibleTerrain.I.SampleHeight(pos) + 0.1f;
            WeaponDefinition w = botWeapons.Length > 0 ? botWeapons[Random.Range(0, botWeapons.Length)] : bot.startWeapon;
            bot.Respawn(pos, rot, w, botSpawnProtection);
        }

        /// <summary>A spot next to a spawn point where nothing and nobody stands.</summary>
        Vector3 FreeSpot(Vector3 center, float scatter, Soldier who)
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            float ground = terrain != null ? terrain.SampleHeight(center) : center.y;
            for (int tries = 0; tries < 10; tries++)
            {
                Vector2 r = Random.insideUnitCircle * (scatter * (1f + tries * 0.15f));
                Vector3 p = center + new Vector3(r.x, 0f, r.y);
                if (terrain != null)
                {
                    p.y = terrain.SampleHeight(p);
                    if (Mathf.Abs(p.y - ground) > 0.8f || terrain.IsHazard(p.x, p.z)) continue;
                }
                if (Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.3f, 0.5f, GameLayers.StructureMask | GameLayers.VehicleMask, QueryTriggerInteraction.Ignore)) continue;
                bool taken = false;
                for (int i = 0; i < FighterCount && !taken; i++)
                {
                    Soldier s = Fighter(i);
                    taken = s != null && s != who && s.IsAlive && MathUtil.Flat(s.transform.position - p).sqrMagnitude < 1f;
                }
                if (!taken) return p;
            }
            return center;
        }

        Transform PickBotSpawn()
        {
            if (botSpawns.Length == 0) return null;
            Vector3 p = player != null ? player.transform.position : Vector3.zero;
            // any spawn far enough from the player, else the farthest
            Transform best = null;
            float bestDist = -1f;
            int start = Random.Range(0, botSpawns.Length);
            for (int i = 0; i < botSpawns.Length; i++)
            {
                Transform s = botSpawns[(start + i) % botSpawns.Length];
                if (s == null) continue;
                float d = Vector3.Distance(MathUtil.Flat(s.position), MathUtil.Flat(p));
                if (d > 14f) return s;
                if (d > bestDist)
                {
                    bestDist = d;
                    best = s;
                }
            }
            return best;
        }

        void OnPlayerDied(Soldier s, DamageInfo info)
        {
            CountKill(s, info);
            Deaths++;
            Streak = 0;
            GameFeel.SlowMotion(0.35f, 0.7f);
            GameCamera.Shake(0.5f);
            Announce(s, info);
            DropGear(s);
            if (GameMode.I != null) GameMode.I.OnSoldierDied(s, info);
            if (GameMode.I != null && !GameMode.I.RespawnsEnabled) return;
            if (Hud.I != null && (GameMode.I == null || !GameMode.I.Over))
            {
                Soldier killer = Killer(info);
                Hud.I.Toast(killer != null && killer != s ? "KILLED BY " + killer.displayName : "YOU DIED", new Color(1f, 0.35f, 0.3f));
            }
            StartCoroutine(RespawnPlayer());
        }

        IEnumerator RespawnPlayer()
        {
            yield return new WaitForSecondsRealtime(playerRespawnDelay);
            if (player == null || (GameMode.I != null && GameMode.I.Over)) yield break;
            Transform picked = GameMode.I != null ? GameMode.I.PickSpawn(player) : null;
            Transform spawn = picked != null ? picked : player.homeSpawn != null ? player.homeSpawn : playerSpawn;
            Vector3 pos = spawn != null ? spawn.position : Vector3.zero;
            if (picked != null) pos = FreeSpot(pos, homeScatter, player);
            Quaternion rot = spawn != null ? spawn.rotation : Quaternion.identity;
            if (DestructibleTerrain.I != null) pos.y = DestructibleTerrain.I.SampleHeight(pos) + 0.1f;
            player.Respawn(pos, rot, starterWeapon, spawnProtection);
            if (GameCamera.I != null)
            {
                GameCamera.I.SetTarget(player.transform, false);
                GameCamera.I.SetZoom(1f);
            }
        }
    }
}
