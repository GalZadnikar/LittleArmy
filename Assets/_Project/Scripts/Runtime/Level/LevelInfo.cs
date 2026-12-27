using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum LevelMode
    {
        /// <summary>No rules: fighters respawn, nothing is counted.</summary>
        Sandbox = 0,
        /// <summary>Two teams, kills count.</summary>
        TeamDeathmatch = 1,
        /// <summary>Two teams, two flags.</summary>
        CaptureTheFlag = 2,
        /// <summary>Everyone alone, the water rises.</summary>
        FloodRoyale = 3
    }

    /// <summary>
    /// The settings of a level made with the Level Builder. It sits on the "Level" object of the scene; the builder reads it
    /// whenever it sets up the scene's managers and HUD, so these survive a "Build Everything".
    /// </summary>
    public class LevelInfo : MonoBehaviour
    {
        public LevelMode mode = LevelMode.TeamDeathmatch;
        [Tooltip("Kills (team deathmatch) or captures (capture the flag) to win.")]
        public int scoreToWin = 8;
        [Tooltip("Every fighter carries the chargeable bomb.")]
        public bool bomb;
        public HoleMode holes = HoleMode.Slopes;
        [Tooltip("Everyone starts with the rifle and classes only bring their traits.")]
        public bool rifleStart;
    }
}
