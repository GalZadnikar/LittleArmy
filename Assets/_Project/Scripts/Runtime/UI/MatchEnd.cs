using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>When a match is over: how it went, and where to go from here (again, or back to the menu). Without a tap the next round starts by itself.</summary>
    public class MatchEnd : MonoBehaviour
    {
        public CanvasGroup group;
        [Tooltip("Ribbon with the result; only for modes that have one (GameMode.ResultTitle).")]
        public RectTransform ribbon;
        public Image ribbonImage;
        public Sprite wonRibbon, lostRibbon;
        public TMP_Text title, line;
        public TMP_Text again;

        float shownAt = -1f;

        void Awake()
        {
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
        }

        void Update()
        {
            GameMode mode = GameMode.I;
            bool over = mode != null && mode.Over;
            if (over && shownAt < 0f)
            {
                shownAt = Time.unscaledTime;
                bool has = !string.IsNullOrEmpty(mode.ResultTitle);
                ribbon.gameObject.SetActive(has);
                if (has)
                {
                    title.text = mode.ResultTitle;
                    line.text = mode.ResultLine;
                    ribbonImage.sprite = mode.Won ? wonRibbon : lostRibbon;
                }
            }
            if (!over) shownAt = -1f;
            float t = over ? Time.unscaledTime - shownAt : 0f;
            group.alpha = Mathf.MoveTowards(group.alpha, over && t > 0.7f ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            bool on = group.alpha > 0.6f;
            if (group.blocksRaycasts != on) group.blocksRaycasts = group.interactable = on;
            if (!over) return;
            float pop = Mathf.Clamp01((t - 0.7f) / 0.28f);
            ribbon.localScale = Vector3.one * (pop < 1f ? Mathf.Lerp(1.7f, 0.95f, pop) : Mathf.Lerp(0.95f, 1f, Mathf.Clamp01((t - 0.98f) / 0.12f)));
            if (again != null)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(mode.restartDelay - t));
                again.text = "PLAY AGAIN  " + left;
            }
        }

        public void Again()
        {
            if (GameManager.I != null) GameManager.I.ResetArena();
        }

        public void Menu()
        {
            MainMenu.Open();
        }
    }
}
