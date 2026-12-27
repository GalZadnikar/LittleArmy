using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Hit stop, slow motion and the explosion flash light. All the small time/light tricks live here.</summary>
    public class GameFeel : MonoBehaviour
    {
        public static GameFeel I { get; private set; }
        /// <summary>Extra time scale from the debug panel (slow motion).</summary>
        public static float debugScale = 1f;

        [Tooltip("Point light reused for explosion flashes.")]
        public Light flashLight;
        public bool hitStopEnabled = true;

        float stopUntil;
        float slowUntil;
        float slowScale = 1f;

        float flashStart, flashDuration, flashIntensity;
        Vector3 flashPos;
        Color flashColor;
        float flashRange;

        static readonly int FlashPosId = Shader.PropertyToID("_LS_FlashPos");
        static readonly int FlashColorId = Shader.PropertyToID("_LS_FlashColor");

        void Awake()
        {
            I = this;
            if (flashLight != null) flashLight.enabled = false;
            Shader.SetGlobalVector(FlashPosId, new Vector4(0, -1000, 0, 1));
            Shader.SetGlobalVector(FlashColorId, Vector4.zero);
        }

        void OnDisable()
        {
            Time.timeScale = 1f;
            Shader.SetGlobalVector(FlashColorId, Vector4.zero);
        }

        /// <summary>Freeze the game for a few frames. Sells heavy hits.</summary>
        public static void HitStop(float duration)
        {
            if (I == null || !I.hitStopEnabled) return;
            I.stopUntil = Mathf.Max(I.stopUntil, Time.unscaledTime + duration);
        }

        public static void SlowMotion(float scale, float duration)
        {
            if (I == null) return;
            I.slowScale = scale;
            I.slowUntil = Time.unscaledTime + duration;
        }

        /// <summary>Short light flash at a world position (lights lit objects and the terrain shader).</summary>
        public static void Flash(Vector3 position, Color color, float intensity, float range, float duration)
        {
            if (I == null) return;
            if (I.flashDuration > 0f)
            {
                // a muzzle flash must not cut an explosion flash short
                float t = (Time.time - I.flashStart) / I.flashDuration;
                if (t < 1f && I.flashIntensity * (1f - t) * (1f - t) > intensity) return;
            }
            I.flashPos = position;
            I.flashColor = color;
            I.flashIntensity = intensity;
            I.flashRange = range;
            I.flashStart = Time.time;
            I.flashDuration = Mathf.Max(0.01f, duration);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float scale = 1f;
            if (now < slowUntil) scale = slowScale;
            if (now < stopUntil) scale = 0.02f;
            Time.timeScale = scale * debugScale;

            float t = (Time.time - flashStart) / Mathf.Max(0.01f, flashDuration);
            if (flashDuration > 0f && t < 1f)
            {
                float k = (1f - t) * (1f - t);
                if (flashLight != null)
                {
                    flashLight.enabled = true;
                    flashLight.transform.position = flashPos + Vector3.up * 1.5f;
                    flashLight.color = flashColor;
                    flashLight.intensity = flashIntensity * k;
                    flashLight.range = flashRange;
                }
                Shader.SetGlobalVector(FlashPosId, new Vector4(flashPos.x, flashPos.y + 1.2f, flashPos.z, Mathf.Max(0.1f, flashRange)));
                Shader.SetGlobalVector(FlashColorId, new Vector4(flashColor.r, flashColor.g, flashColor.b, 0f) * (flashIntensity * 0.12f * k));
            }
            else if (flashDuration > 0f)
            {
                flashDuration = 0f;
                if (flashLight != null) flashLight.enabled = false;
                Shader.SetGlobalVector(FlashColorId, Vector4.zero);
            }
        }
    }
}
