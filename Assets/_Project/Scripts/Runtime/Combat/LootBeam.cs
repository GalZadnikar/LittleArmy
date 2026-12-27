using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The column of light over something good that lies on the ground. It shoots up when the thing lands, in the color of how rare it is:
    /// the rarer, the higher and the wider. Common things have none.
    /// </summary>
    public class LootBeam : MonoBehaviour
    {
        public Renderer beam;
        [Tooltip("Width and height for tier 1, 2, 3, 4.")]
        public Vector2[] sizes = { Vector2.zero, new Vector2(0.9f, 2.6f), new Vector2(1.3f, 4.4f), new Vector2(1.7f, 6.4f) };

        float since = -1f;
        Vector2 size;
        Color color;
        MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            if (since < 0f && beam != null) beam.gameObject.SetActive(false);
        }

        public void Show(Color c, int tier)
        {
            size = sizes.Length == 0 ? Vector2.zero : sizes[Mathf.Clamp(tier - 1, 0, sizes.Length - 1)];
            color = c;
            since = Time.time;
            if (beam != null) beam.gameObject.SetActive(size.y > 0f);
        }

        public void Hide()
        {
            since = -1f;
            if (beam != null) beam.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (since < 0f || beam == null || size.y <= 0f) return;
            float t = Time.time - since;
            // up in a moment, a little too high, then it settles and breathes
            float grow = t < 0.16f ? Mathf.SmoothStep(0f, 1.35f, t / 0.16f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((t - 0.16f) / 0.3f));
            float flare = Mathf.Lerp(2.2f, 1f, Mathf.Clamp01(t / 0.45f));
            Transform b = beam.transform;
            b.localScale = new Vector3(size.x * Mathf.Lerp(1.8f, 1f, Mathf.Clamp01(t / 0.4f)), size.y * grow, 1f);
            b.position = transform.position + Vector3.up * (size.y * grow * 0.5f);
            // a flat card that turns around its own axis to face the view
            if (GameCamera.I != null)
            {
                Vector3 f = MathUtil.Flat(GameCamera.I.transform.forward);
                if (f.sqrMagnitude > 0.001f) b.rotation = Quaternion.LookRotation(f.normalized);
            }
            if (block == null) block = new MaterialPropertyBlock();
            // the tonemapper needs about 3 for a full color
            Color c = color * (2.6f * flare);
            c.a = (0.55f + 0.1f * Mathf.Sin(Time.time * 3.1f)) * Mathf.Min(1.6f, flare);
            block.SetColor(BaseColorId, c);
            beam.SetPropertyBlock(block);
        }
    }
}
