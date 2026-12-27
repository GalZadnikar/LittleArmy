using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// How shooting works on foot. Switched on the debug panel (CONTROLS tab) or in the combat test scene, remembered on the device.
    /// Bazooka, grenades and other explosives work the same in all of them: drag and let go, or click for the nearest enemy.
    /// </summary>
    public enum ControlScheme
    {
        /// <summary>
        /// The default. Click with a price for running: a click is one burst at the enemy with the ring, holding keeps firing,
        /// drag and let go = one aimed burst. Running makes the gun spray wide, standing still pulls it tight. Ammo: bars.
        /// </summary>
        ClickAndRun = 0,
        /// <summary>
        /// Brawl Stars style. A click is one burst at the enemy with the ring, also while running, always as tight as the gun is.
        /// Holding keeps firing. Drag and let go = one aimed burst, back to the middle = cancel. Ammo: bars.
        /// </summary>
        Click = 1,
        /// <summary>
        /// Squad Alpha style. Running = the gun is silent. Standing still or walking slowly = it fires at the enemy with the ring by itself.
        /// The fire stick picks the target: drag toward another enemy, or shoot that way when nobody is there. Ammo: a magazine.
        /// </summary>
        StopAndShoot = 2,
        /// <summary>
        /// Hold the fire button to shoot the enemy with the ring, also while running; drag to switch to another.
        /// Running sprays wide, standing still is tight. Ammo: a magazine.
        /// </summary>
        RunAndGun = 3
    }

    public static class ControlRules
    {
        // a new key whenever the numbers change their meaning: v3 = Click + run added in front, and it is what a fresh install starts with
        const string Key = "ls_controls_v3";
        public const int Count = 4;

        static bool loaded;
        static ControlScheme scheme;

        public static ControlScheme Scheme
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    scheme = (ControlScheme)Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, Count - 1);
                }
                return scheme;
            }
            set
            {
                loaded = true;
                scheme = value;
                PlayerPrefs.SetInt(Key, (int)value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Bullet guns use a magazine (all rounds, then one long reload) instead of ammo bars.</summary>
        public static bool UsesMagazine { get { return Scheme == ControlScheme.StopAndShoot || Scheme == ControlScheme.RunAndGun; } }

        /// <summary>A click is an attack (both Click controls); in the other two the fire stick only picks and holds.</summary>
        public static bool Clicks(ControlScheme s)
        {
            return s == ControlScheme.Click || s == ControlScheme.ClickAndRun;
        }

        public static string Title(ControlScheme s)
        {
            switch (s)
            {
                case ControlScheme.ClickAndRun: return "CLICK + RUN";
                case ControlScheme.Click: return "CLICK";
                case ControlScheme.StopAndShoot: return "STOP AND SHOOT";
                default: return "RUN AND GUN";
            }
        }

        /// <summary>One line on how to play it, for the thumb on the right.</summary>
        public static string Help(ControlScheme s)
        {
            switch (s)
            {
                case ControlScheme.ClickAndRun:
                    return "Tap = one burst at the ring. Drag and let go = aimed burst. It fires when the thumb lifts. Running = wide, standing = tight.";
                case ControlScheme.Click:
                    return "Tap = one burst at the ring. Drag and let go = aimed burst. It fires when the thumb lifts.";
                case ControlScheme.StopAndShoot:
                    return "Stand still or walk slowly = shoots by itself. Drag = pick a target. Tap = next target.";
                default:
                    return "Tap = a short spray at the ring. Drag and let go = that way. It fires when the thumb lifts. Running = wide.";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            loaded = false;
        }
    }
}
