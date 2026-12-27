using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum GearKind { Vest, Helmet }

    /// <summary>
    /// Vests and helmets, three levels of each (27 Dec 2026, battle royale). A vest is a second bar that takes the hits first and does not
    /// grow back. A helmet takes a share off every hit, for as long as he lives. Neither helps against the storm.
    /// </summary>
    public static class GearRules
    {
        static readonly float[] Points = { 0f, 250f, 450f, 700f };
        static readonly float[] Cut = { 0f, 0.1f, 0.2f, 0.3f };
        static readonly Color[] Colors = { Color.white, new Color(0.36f, 0.89f, 0.42f), new Color(0.3f, 0.71f, 1f), new Color(1f, 0.78f, 0.24f) };
        static readonly string[] Words = { "", "LIGHT", "COMBAT", "HEAVY" };

        public static float VestPoints(int level) { return Points[Mathf.Clamp(level, 0, 3)]; }
        /// <summary>Share of every hit a helmet takes away.</summary>
        public static float HelmetCut(int level) { return Cut[Mathf.Clamp(level, 0, 3)]; }
        public static Color ColorOf(int level) { return Colors[Mathf.Clamp(level, 0, 3)]; }
        public static string Name(GearKind kind, int level) { return Words[Mathf.Clamp(level, 0, 3)] + (kind == GearKind.Vest ? " VEST" : " HELMET"); }
    }
}
