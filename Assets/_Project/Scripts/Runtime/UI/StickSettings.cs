using System.Globalization;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// How the two thumb sticks feel. Every number has a slider (in the combat test scene, and in every scene under
    /// DEBUG > CONTROLS) and is remembered on the device.
    /// </summary>
    public static class StickSettings
    {
        public sealed class Setting
        {
            public readonly string title;
            public readonly float min, max, normal;
            readonly string key;
            readonly bool degrees;
            float current;
            bool loaded;

            public Setting(string key, string title, bool degrees, float min, float max, float normal)
            {
                this.key = key;
                this.title = title;
                this.degrees = degrees;
                this.min = min;
                this.max = max;
                this.normal = normal;
            }

            public float Value
            {
                get
                {
                    if (!loaded)
                    {
                        loaded = true;
                        current = Mathf.Clamp(PlayerPrefs.GetFloat(key, normal), min, max);
                    }
                    return current;
                }
                set
                {
                    loaded = true;
                    current = Mathf.Clamp(value, min, max);
                    PlayerPrefs.SetFloat(key, current);
                }
            }

            /// <summary>"120%" or "8 deg".</summary>
            public string Text
            {
                get
                {
                    float v = Value;
                    return degrees ? v.ToString("0", CultureInfo.InvariantCulture) + " deg" : Mathf.RoundToInt(v * 100f) + "%";
                }
            }

            /// <summary>Read it from the device again the next time it is asked for.</summary>
            public void Forget()
            {
                loaded = false;
            }
        }

        /// <summary>Size of both sticks: how big they are drawn and how far the thumb travels.</summary>
        public static readonly Setting size = new Setting("ls_stick_size", "STICK SIZE", false, 0.7f, 1.5f, 1f);
        /// <summary>Move stick: at 200% you run at full speed after half the usual way.</summary>
        public static readonly Setting sensitivity = new Setting("ls_stick_sensitivity", "MOVE SENSITIVITY", false, 0.5f, 2f, 1f);
        /// <summary>Fire stick: how far (share of its radius) the thumb may slip and still make a click.</summary>
        public static readonly Setting clickZone = new Setting("ls_stick_click", "CLICK ZONE", false, 0.08f, 0.45f, 0.2f);
        /// <summary>Shots aimed by hand go at an enemy within this many degrees of the aim. 0 = no help.</summary>
        public static readonly Setting aimHelp = new Setting("ls_aim_help", "AIM HELP", true, 0f, 20f, 8f);

        /// <summary>In the order of the sliders.</summary>
        public static readonly Setting[] All = { size, sensitivity, clickZone, aimHelp };

        public static void ResetAll()
        {
            for (int i = 0; i < All.Length; i++) All[i].Value = All[i].normal;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            for (int i = 0; i < All.Length; i++) All[i].Forget();
        }
    }
}
