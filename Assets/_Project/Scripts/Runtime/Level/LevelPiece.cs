using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Marks an object the Level Builder placed, so it can find, mirror, re-seat and erase its own pieces and nothing else.</summary>
    public class LevelPiece : MonoBehaviour
    {
        [Tooltip("Which entry of the Level Builder palette this is.")]
        public string piece;
        [Tooltip("Keep it sitting on the ground when the ground changes in the editor.")]
        public bool sitOnGround = true;
    }
}
