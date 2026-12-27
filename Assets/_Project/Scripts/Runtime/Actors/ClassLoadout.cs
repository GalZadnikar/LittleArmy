using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// What the person playing has chosen in the meta game: which class, and which option at every step of that class's
    /// upgrade tree. Saved in PlayerPrefs, so it survives restarts. For now the debug panel (CLASS tab) is the only screen
    /// that changes it; a real meta screen would call the same methods and add the cost / unlock rules.
    /// </summary>
    public static class ClassLoadout
    {
        const string ClassKey = "ls_class";
        const string PickKey = "ls_pick_";

        /// <summary>Index into GameManager.classes.</summary>
        public static int PlayerClass
        {
            get { return PlayerPrefs.GetInt(ClassKey, 0); }
            set { PlayerPrefs.SetInt(ClassKey, Mathf.Max(0, value)); }
        }

        /// <summary>Option taken at a step of a class's tree: 0 = A, 1 = B, -1 = nothing yet.</summary>
        public static int GetPick(string classId, int tier)
        {
            return PlayerPrefs.GetInt(PickKey + classId + "_" + tier, -1);
        }

        public static void SetPick(string classId, int tier, int option)
        {
            PlayerPrefs.SetInt(PickKey + classId + "_" + tier, Mathf.Clamp(option, -1, 1));
        }

        public static int[] Picks(SoldierClass c)
        {
            if (c == null || c.tree == null) return new int[0];
            int[] picks = new int[c.tree.Length];
            for (int i = 0; i < picks.Length; i++) picks[i] = GetPick(c.id, i);
            return picks;
        }
    }
}
