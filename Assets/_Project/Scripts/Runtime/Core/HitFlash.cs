using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The whole model turns plain white for a few frames when it is hit. It wears another material for that moment, so this works
    /// whatever the model is made of. (It used to work through the emission keyword of the materials. Unity drops that keyword from
    /// materials whose emission is black, and then nothing flashed.)
    /// </summary>
    public class HitFlash : MonoBehaviour
    {
        public Renderer[] renderers;
        [Tooltip("Plain material (LittleSoilders/Flash shader) the model wears while it flashes.")]
        public Material flashMaterial;
        public Color flashColor = Color.white;
        [Tooltip("Brightness. The game's tonemapper needs about 4 for a real white.")]
        public float intensity = 4f;
        [Tooltip("Short, so that every bullet of a burst is a flash of its own.")]
        public float duration = 0.045f;

        Material[][] normal;
        Material[][] plain;
        Material worn;
        float until;
        bool active;
        /// <summary>The model is wearing the flash material right now: leave its materials alone until it is over.</summary>
        public bool Flashing { get { return active; } }
        static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");

        public void Collect()
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r);
            }
            renderers = list.ToArray();
        }

        public void Flash(float strength = 1f)
        {
            Flash(flashColor, strength, duration);
        }

        public void Flash(Color color, float strength, float seconds)
        {
            if (renderers == null || flashMaterial == null) return;
            if (worn == null)
            {
                worn = new Material(flashMaterial);
                normal = new Material[renderers.Length][];
                plain = new Material[renderers.Length][];
            }
            worn.SetColor(FlashColorId, color * (intensity * strength));
            until = Time.unscaledTime + seconds;
            if (active) return;
            active = true;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                normal[i] = null;
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                normal[i] = r.sharedMaterials;
                if (plain[i] == null || plain[i].Length != normal[i].Length)
                {
                    plain[i] = new Material[normal[i].Length];
                    for (int k = 0; k < plain[i].Length; k++) plain[i][k] = worn;
                }
                r.sharedMaterials = plain[i];
            }
        }

        void Restore()
        {
            active = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && normal[i] != null) renderers[i].sharedMaterials = normal[i];
                normal[i] = null;
            }
        }

        void Update()
        {
            if (active && Time.unscaledTime >= until) Restore();
        }

        void OnDisable()
        {
            if (active) Restore();
        }

        void OnDestroy()
        {
            if (worn != null) Destroy(worn);
        }
    }
}
