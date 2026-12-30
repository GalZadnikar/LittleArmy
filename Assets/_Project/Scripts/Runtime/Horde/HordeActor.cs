using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>What a figure can do, in the order of <see cref="HordeActor.moves"/>.</summary>
    public enum HordeMove { Idle, Walk, Run, Act, Fall }

    /// <summary>
    /// A character for the crowd. There are no bones in the game: where every corner of its mesh is at every moment of every move
    /// stands in two small pictures, a column for each corner and a row for each moment, and the shader LittleSoilders/HordeActor
    /// reads it from there. Made by Tools > Zombie Horde > Bake Characters.
    /// </summary>
    [PreferBinarySerialization]
    public class HordeActor : ScriptableObject
    {
        [System.Serializable]
        public struct Move
        {
            public string clip;
            [Tooltip("Its rows in the pictures.")]
            public int first, rows;
            public float seconds;
        }

        public Mesh mesh;
        [Tooltip("The same corners with about half the triangles, for big hordes.")]
        public Mesh light;
        [Tooltip("...and with about a quarter of them, for huge ones.")]
        public Mesh tiny;
        public Material material;
        public Move[] moves = new Move[0];
        [Tooltip("Rows of the pictures, all moves together.")]
        public int rows;

        /// <summary>x = where the move begins in the pictures, y = how far it goes, both as a share of their height. z = its seconds.</summary>
        public Vector4 Span(HordeMove move)
        {
            int i = Mathf.Min((int)move, moves.Length - 1);
            if (i < 0 || rows <= 0) return new Vector4(0f, 0f, 1f, 0f);
            return new Vector4((moves[i].first + 0.5f) / rows, (moves[i].rows - 1f) / rows, Mathf.Max(moves[i].seconds, 0.01f), 0f);
        }

        /// <summary>The row of one moment. part = 0..1 of the move.</summary>
        public float At(HordeMove move, float part)
        {
            Vector4 s = Span(move);
            return s.x + s.y * Mathf.Clamp01(part);
        }
    }
}
