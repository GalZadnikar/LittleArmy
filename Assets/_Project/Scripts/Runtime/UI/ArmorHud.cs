using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Under the health bar in battle royale: what is left of the vest, and which vest and helmet you wear.</summary>
    public class ArmorHud : MonoBehaviour
    {
        public RectTransform fill;
        public Image fillImage;
        public TMP_Text points;
        public Image vest, helmet;
        public TMP_Text helmetText;

        int vestShown = -1, helmetShown = -1, pointsShown = -1;
        float punch, vel, last;

        void Update()
        {
            Soldier s = GameManager.I != null ? GameManager.I.player : null;
            if (s == null) return;
            float max = s.ArmorMax;
            if (Mathf.Abs(s.Armor - last) > 0.5f) vel += s.Armor < last ? 5f : 10f;
            last = s.Armor;
            fill.anchorMax = new Vector2(max > 0f ? Mathf.Clamp01(s.Armor / max) : 0f, 1f);
            if (s.VestLevel != vestShown)
            {
                vestShown = s.VestLevel;
                Color c = vestShown > 0 ? GearRules.ColorOf(vestShown) : new Color(1f, 1f, 1f, 0.22f);
                fillImage.color = c;
                vest.color = c;
            }
            int now = Mathf.CeilToInt(s.Armor);
            if (now != pointsShown)
            {
                pointsShown = now;
                points.text = now > 0 ? now.ToString() : "NO VEST";
            }
            if (s.HelmetLevel != helmetShown)
            {
                helmetShown = s.HelmetLevel;
                helmet.color = helmetShown > 0 ? GearRules.ColorOf(helmetShown) : new Color(1f, 1f, 1f, 0.22f);
                helmetText.text = helmetShown > 0 ? "-" + Mathf.RoundToInt(GearRules.HelmetCut(helmetShown) * 100f) + "%" : "";
                vel += 10f;
            }
            punch = MathUtil.Spring(punch, 0f, ref vel, 300f, 18f, Time.unscaledDeltaTime);
            transform.localScale = Vector3.one * (1f + punch * 0.05f);
        }
    }
}
