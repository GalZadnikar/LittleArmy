using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum TerrainShapeKind
    {
        /// <summary>Rectangular high ground with steep sides: play on top, get up by ladder or lift.</summary>
        Plateau = 0,
        /// <summary>Round high ground with steep sides.</summary>
        RoundPlateau = 1,
        /// <summary>A hill you can walk up.</summary>
        Hill = 2,
        /// <summary>Solid rock: cover that cannot be dug away.</summary>
        Rock = 3,
        /// <summary>A hole in the ground.</summary>
        Pit = 4
    }

    /// <summary>
    /// A piece of ground shape as an object: put it under the Terrain, move and turn it like anything else, and the
    /// ground rebuilds around it. Local X is the length, local Z the width. The Level Builder window places these.
    /// At play time it does nothing: the terrain reads it once when it builds.
    /// </summary>
    [ExecuteAlways]
    public class TerrainShape : MonoBehaviour
    {
        public TerrainShapeKind kind = TerrainShapeKind.Plateau;
        [Tooltip("Length (local X) and width (local Z) in meters. Round shapes use the length as their diameter.")]
        public Vector2 size = new Vector2(10f, 7f);
        [Tooltip("How high the top is, in meters (how deep, for a pit).")]
        public float height = 2.2f;
        [Tooltip("Width of the slope around the flat top. Plateaus want it narrow (a cliff), hills wide.")]
        public float edge = 0.5f;

        public TerrainStamp ToStamp()
        {
            var s = new TerrainStamp();
            s.name = name;
            Vector3 pos = transform.position;
            Vector3 right3 = MathUtil.Flat(transform.right);
            Vector2 u = right3.sqrMagnitude > 0.0001f ? new Vector2(right3.x, right3.z).normalized : Vector2.right;
            Vector2 p = new Vector2(pos.x, pos.z);
            float len = Mathf.Max(0.5f, size.x), wid = Mathf.Max(0.5f, size.y);
            float h = Mathf.Abs(height);
            switch (kind)
            {
                case TerrainShapeKind.Plateau:
                    s.box = true;
                    s.a = p - u * (len * 0.5f);
                    s.b = p + u * (len * 0.5f);
                    s.radius = wid * 0.5f;
                    s.height = h;
                    s.edge = Mathf.Clamp(edge, 0.3f, 1.2f);
                    break;
                case TerrainShapeKind.RoundPlateau:
                    s.a = p;
                    s.b = p;
                    s.radius = len * 0.5f;
                    s.height = h;
                    s.edge = Mathf.Clamp(edge, 0.3f, 1.2f);
                    break;
                case TerrainShapeKind.Hill:
                    s.a = p;
                    s.b = p;
                    s.gentle = true;
                    s.height = h;
                    // wide enough to walk up
                    s.edge = Mathf.Max(edge, h * 2.4f);
                    s.radius = Mathf.Max(0.5f, len * 0.5f - s.edge);
                    break;
                case TerrainShapeKind.Rock:
                    s.solid = true;
                    s.a = p - u * Mathf.Max(0f, (len - wid) * 0.5f);
                    s.b = p + u * Mathf.Max(0f, (len - wid) * 0.5f);
                    s.radius = wid * 0.5f;
                    s.height = h;
                    s.edge = Mathf.Clamp(edge, 0.4f, 1.5f);
                    break;
                default:
                    s.a = p;
                    s.b = p;
                    s.radius = len * 0.5f;
                    s.height = -h;
                    s.edge = Mathf.Max(edge, 1.2f);
                    break;
            }
            return s;
        }

#if UNITY_EDITOR
        void RequestRebuild()
        {
            if (Application.isPlaying) return;
            DestructibleTerrain terrain = GetComponentInParent<DestructibleTerrain>();
            if (terrain != null) terrain.RebuildSoon();
        }

        void OnEnable()
        {
            RequestRebuild();
        }

        void OnDisable()
        {
            if (Application.isPlaying) return;
            // the object may be on its way out: ask the terrain it sat under
            DestructibleTerrain terrain = transform.parent != null ? transform.parent.GetComponentInParent<DestructibleTerrain>() : null;
            if (terrain != null) terrain.RebuildSoon();
        }

        void OnValidate()
        {
            RequestRebuild();
        }

        void Update()
        {
            if (Application.isPlaying || !transform.hasChanged) return;
            transform.hasChanged = false;
            RequestRebuild();
        }

        void OnDrawGizmos()
        {
            Gizmos.color = kind == TerrainShapeKind.Pit ? new Color(0.9f, 0.4f, 0.2f, 0.9f) : new Color(1f, 0.85f, 0.2f, 0.9f);
            float top = kind == TerrainShapeKind.Pit ? 0.1f : Mathf.Abs(height) + 0.05f;
            Vector3 c = new Vector3(transform.position.x, transform.position.y + top, transform.position.z);
            Vector3 r = MathUtil.Flat(transform.right).normalized, f = MathUtil.Flat(transform.forward).normalized;
            bool round = kind == TerrainShapeKind.RoundPlateau || kind == TerrainShapeKind.Hill || kind == TerrainShapeKind.Pit;
            if (round)
            {
                float rad = size.x * 0.5f;
                Vector3 prev = c + r * rad;
                for (int i = 1; i <= 32; i++)
                {
                    float a = i / 32f * Mathf.PI * 2f;
                    Vector3 next = c + (r * Mathf.Cos(a) + f * Mathf.Sin(a)) * rad;
                    Gizmos.DrawLine(prev, next);
                    prev = next;
                }
            }
            else
            {
                Vector3 hx = r * (size.x * 0.5f), hz = f * (size.y * 0.5f);
                Gizmos.DrawLine(c - hx - hz, c + hx - hz);
                Gizmos.DrawLine(c + hx - hz, c + hx + hz);
                Gizmos.DrawLine(c + hx + hz, c - hx + hz);
                Gizmos.DrawLine(c - hx + hz, c - hx - hz);
            }
            Gizmos.DrawLine(new Vector3(c.x, transform.position.y, c.z), c);
        }
#endif
    }
}
