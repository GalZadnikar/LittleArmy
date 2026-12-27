using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>A slider for one number of <see cref="StickSettings"/>. The same number can have a slider in several places.</summary>
    public class SettingSlider : MonoBehaviour
    {
        [Tooltip("Which entry of StickSettings.All it changes.")]
        public int index;
        public Slider slider;
        public TMP_Text title;
        public TMP_Text value;

        StickSettings.Setting setting;
        float shown = float.NaN;

        void Awake()
        {
            setting = StickSettings.All[Mathf.Clamp(index, 0, StickSettings.All.Length - 1)];
            if (title != null) title.text = setting.title;
            if (slider == null) return;
            slider.minValue = setting.min;
            slider.maxValue = setting.max;
            slider.SetValueWithoutNotify(setting.Value);
            slider.onValueChanged.AddListener(OnMoved);
        }

        void OnMoved(float v)
        {
            setting.Value = v;
        }

        void Update()
        {
            float v = setting.Value;
            if (v == shown) return;
            shown = v;
            if (slider != null) slider.SetValueWithoutNotify(v);
            if (value != null) value.text = setting.Text;
        }
    }
}
