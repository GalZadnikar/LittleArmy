using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Keeps loose rubble under a budget: every piece has a lifetime, then shrinks away. Oldest pieces go first when over the cap.</summary>
    public class DebrisManager : MonoBehaviour
    {
        public static int maxPieces = 140;
        const float ShrinkTime = 0.35f;

        struct Piece
        {
            public GameObject go;
            public float dieAt;
            public Vector3 scale;
        }

        static DebrisManager instance;
        readonly List<Piece> pieces = new List<Piece>(256);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
        }

        public static void Register(GameObject go, float lifetime)
        {
            if (go == null) return;
            if (instance == null)
            {
                var host = new GameObject("[Debris]");
                instance = host.AddComponent<DebrisManager>();
            }
            Piece p = new Piece();
            p.go = go;
            p.dieAt = Time.time + lifetime;
            p.scale = go.transform.localScale;
            instance.pieces.Add(p);

            int over = instance.pieces.Count - maxPieces;
            for (int i = 0; i < over && i < instance.pieces.Count; i++)
            {
                Piece old = instance.pieces[i];
                if (old.dieAt > Time.time) old.dieAt = Time.time;
                instance.pieces[i] = old;
            }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                Piece p = pieces[i];
                if (p.go == null)
                {
                    pieces.RemoveAt(i);
                    continue;
                }
                float over = now - p.dieAt;
                if (over < 0f) continue;
                if (over >= ShrinkTime)
                {
                    Destroy(p.go);
                    pieces.RemoveAt(i);
                    continue;
                }
                p.go.transform.localScale = p.scale * (1f - over / ShrinkTime);
            }
        }
    }
}
