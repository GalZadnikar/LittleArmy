using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum BotLevel
    {
        Easy = 0,
        Normal = 1,
        Hard = 2
    }

    /// <summary>
    /// How good the bots are. Chosen on the debug panel (CHEATS tab, row BOTS ARE) and remembered on the device.
    /// Easy: slow to react, poor aim, weak bullets, fights to the death. Normal: backs off for a moment to heal when badly hurt.
    /// Hard: quick, accurate, leads its shots, hits harder, backs off sooner.
    /// </summary>
    public static class BotRules
    {
        /// <summary>Chance that a bot notices an enemy grenade next to it and runs.</summary>
        public static float GrenadeSense { get { return Level == BotLevel.Easy ? 0.35f : Level == BotLevel.Hard ? 0.95f : 0.7f; } }

        const string Key = "ls_bot_level";
        static bool loaded;
        static BotLevel level = BotLevel.Normal;

        public static BotLevel Level
        {
            get { Load(); return level; }
            set
            {
                Load();
                if (level == value) return;
                level = value;
                PlayerPrefs.SetInt(Key, (int)value);
                PlayerPrefs.Save();
            }
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            level = (BotLevel)Mathf.Clamp(PlayerPrefs.GetInt(Key, (int)BotLevel.Normal), 0, 2);
        }

        static float Pick(float easy, float normal, float hard)
        {
            BotLevel l = Level;
            return l == BotLevel.Easy ? easy : l == BotLevel.Hard ? hard : normal;
        }

        // 27 Dec 2026, the user: "sometimes they dont shoot enough when i am in range and they dont present a challenge". Measured before
        // (LSPlaytest.Fight, pistol): the player won 48 of 48 fights with 57 to 78% of his health left.

        /// <summary>Time from seeing somebody to the first shot, times this.</summary>
        public static float Reaction { get { return Pick(1.3f, 0.6f, 0.35f); } }
        /// <summary>The bot's aim error, times this.</summary>
        public static float AimError { get { return Pick(1.5f, 0.75f, 0.4f); } }
        /// <summary>The pause between two attacks, times this. A bot with rounds in the gun keeps shooting.</summary>
        public static float Pause { get { return Pick(1f, 0.2f, 0.08f); } }
        /// <summary>How much of a moving target's way the bot aims ahead (0 = at where it is, 1 = at where it will be).</summary>
        public static float Lead { get { return Pick(0.3f, 0.75f, 1f); } }
        /// <summary>Share of a bullet gun's damage a bot does (the guns are tuned for the person playing).</summary>
        public static float BulletDamage { get { return Pick(0.45f, 0.7f, 1f); } }
        /// <summary>The same for a bot behind the gun of a vehicle: the helicopter was too strong already.</summary>
        public static float VehicleDamage { get { return Pick(0.4f, 0.55f, 0.75f); } }
        /// <summary>The pause between the bursts of a vehicle, times this.</summary>
        public static float VehiclePause { get { return Pick(1.5f, 1f, 0.6f); } }
        /// <summary>A bot's health, times this.</summary>
        public static float Health { get { return Pick(1f, 1.15f, 1.4f); } }
        /// <summary>How fast the rounds of a running burst swing after somebody who runs (degrees a second). 0 = they all go to one spot.</summary>
        public static float FollowTurn { get { return Pick(0f, 70f, 130f); } }
        /// <summary>Seconds between two changes of direction in a fight, times this.</summary>
        public static float Strafe { get { return Pick(1.2f, 0.55f, 0.4f); } }
        /// <summary>Below this share of its health a bot breaks off toward home until it heals, then comes back. 0 = never.</summary>
        public static float RetreatAt { get { return Pick(0f, 0.3f, 0.42f); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            loaded = false;
        }
    }
}
