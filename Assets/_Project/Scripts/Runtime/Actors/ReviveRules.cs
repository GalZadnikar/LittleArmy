using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// "Downed" rules, switched from the debug panel (REVIVE tab). Static, so they survive arena resets and scene switches.
    /// With it on, a fighter who still has a teammate on his feet does not die at zero health: he goes down, can only crawl,
    /// and a teammate standing in his circle long enough gets him back up. Otherwise he bleeds out, is finished off, or gives up.
    /// </summary>
    public static class ReviveRules
    {
        public static bool on;
        /// <summary>Seconds a teammate has to stay in the circle.</summary>
        public static float reviveTime = 3f;
        /// <summary>Seconds a downed fighter lasts without help.</summary>
        public static float bleedOut = 15f;

        /// <summary>Size of the circle around a downed fighter, in meters.</summary>
        public const float Radius = 2.4f;
        /// <summary>Crawling speed as a share of the normal speed.</summary>
        public const float CrawlSpeed = 0.22f;
        /// <summary>Health a downed fighter has left, as a share of his maximum. Enemies can still finish him.</summary>
        public const float DownedHealth = 0.35f;
        /// <summary>Health he gets back up with.</summary>
        public const float ReviveHealth = 0.45f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            on = false;
            reviveTime = 3f;
            bleedOut = 15f;
        }
    }
}
