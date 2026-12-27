using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The slider next to the map: up = closer to your soldier, down = farther away. It belongs to the camera in use (DEBUG > CAMERA):
    /// every variant remembers its own setting on the device. It is pale while nobody touches it. A small mark shows the normal distance,
    /// and the slider catches there.
    /// </summary>
    public class ZoomSlider : MonoBehaviour
    {
        public Slider slider;
        public CanvasGroup group;
        [Tooltip("Mark at the normal distance.")]
        public RectTransform normalMark;

        float touchedAt = -9f;
        int shownCamera = -1;
        bool saved = true;

        void Start()
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.onValueChanged.AddListener(OnMoved);
            Read();
        }

        static float ToZoom(float v) { return Mathf.Lerp(GameCamera.FarZoom, GameCamera.NearZoom, v); }
        static float ToSlider(float z) { return Mathf.InverseLerp(GameCamera.FarZoom, GameCamera.NearZoom, z); }

        void Read()
        {
            if (GameCamera.I == null) return;
            shownCamera = GameCamera.PresetIndex;
            slider.SetValueWithoutNotify(ToSlider(GameCamera.I.OwnZoom));
            if (normalMark != null)
            {
                float n = ToSlider(1f);
                normalMark.anchorMin = new Vector2(normalMark.anchorMin.x, n);
                normalMark.anchorMax = new Vector2(normalMark.anchorMax.x, n);
            }
        }

        void OnMoved(float v)
        {
            float n = ToSlider(1f);
            if (Mathf.Abs(v - n) < 0.035f)
            {
                v = n;
                slider.SetValueWithoutNotify(n);
            }
            touchedAt = Time.unscaledTime;
            saved = false;
            if (GameCamera.I != null) GameCamera.I.OwnZoom = ToZoom(v);
        }

        void Update()
        {
            if (shownCamera != GameCamera.PresetIndex) Read();
            if (touchedAt > 0f && Time.unscaledTime - touchedAt > 0.5f && !saved)
            {
                // written to the device once the thumb is off: a phone may close the game without asking
                saved = true;
                PlayerPrefs.Save();
            }
            if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, Time.unscaledTime - touchedAt < 1.2f ? 1f : 0.55f, Time.unscaledDeltaTime * 4f);
        }
    }
}
