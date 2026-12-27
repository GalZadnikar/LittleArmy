using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Gun rules that can be switched while playing (debug panel, WEAPONS tab). Like the hole, fog and revive rules they last until the game is closed.</summary>
    public static class WeaponRules
    {
        /// <summary>
        /// Everyone starts with the pistol and falls back to it when a found gun is empty; better guns come from the map.
        /// Off = every class starts with its own gun (and never runs out of it).
        /// </summary>
        public static bool pistolStart = true;
        /// <summary>
        /// Off (the default since the night of 26 Dec: too much to watch in a game this fast): no gun ever runs dry. A found gun is his
        /// until he dies, there are no ammo boxes and no counts, and only the short reload between shots is left.
        /// On: a found gun has a fixed number of attacks, shown on its card, and is fed with ammo boxes.
        /// </summary>
        public static bool limitedAmmo = false;
        /// <summary>
        /// Share of a gun's bullet damage that bots do. The guns are strong so that the person playing feels them;
        /// this keeps the bots about as dangerous as they were before.
        /// </summary>
        public static float botBulletDamage = 0.55f;
        /// <summary>
        /// From high ground (2 m up: a plateau, a watchtower) guns reach this much farther, and less in between.
        /// The dashed circle around the player grows with it. 0 = no difference.
        /// </summary>
        public const float HighGroundRange = 0.2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            pistolStart = true;
            limitedAmmo = false;
            botBulletDamage = 0.55f;
        }
    }
}
