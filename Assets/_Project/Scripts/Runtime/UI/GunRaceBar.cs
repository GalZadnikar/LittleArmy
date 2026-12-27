using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Gun race: the list of guns at the top of the screen as a progress bar. Done guns are gold, yours is big and blue, the rest is still gray.
    /// A red pin shows how far the best of the others is.
    /// </summary>
    public class GunRaceBar : MonoBehaviour
    {
        [System.Serializable]
        public class Slot
        {
            public RectTransform root;
            public Image back, icon;
            public GameObject check;
            [System.NonSerialized] public float punch, vel, size;
        }

        public Slot[] slots = new Slot[0];
        public RectTransform fill;
        public RectTransform rival;
        public TMP_Text rivalName, gunName, count;
        public Color done = new Color(1f, 0.76f, 0.2f, 1f), now = new Color(0.2f, 0.62f, 1f, 1f), open = new Color(0.36f, 0.42f, 0.54f, 0.95f);

        int shown = -1;
        float fillNow, rivalNow = -1f;
        bool ready;

        void Update()
        {
            GunRaceMatch m = GunRaceMatch.I;
            Soldier me = GameManager.I != null ? GameManager.I.player : null;
            if (m == null || me == null || slots.Length == 0) return;
            float dt = Time.unscaledDeltaTime;
            if (!ready)
            {
                ready = true;
                for (int i = 0; i < slots.Length && i < m.guns.Length; i++) slots[i].icon.sprite = m.guns[i].icon;
            }
            int step = m.Over && m.Won ? m.guns.Length : m.StepOf(me);
            if (step != shown)
            {
                if (shown >= 0 && step < slots.Length) slots[step].vel += step > shown ? 16f : -10f;
                shown = step;
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i].back.color = i < step ? done : i == step ? now : open;
                    slots[i].icon.color = i <= step ? Color.white : new Color(1f, 1f, 1f, 0.8f);
                    if (slots[i].check != null) slots[i].check.SetActive(i < step);
                }
                int g = Mathf.Min(step, m.guns.Length - 1);
                if (gunName != null) gunName.text = m.guns[g].displayName.ToUpperInvariant();
                if (count != null) count.text = (g + 1) + "/" + m.guns.Length;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                Slot s = slots[i];
                s.punch = MathUtil.Spring(s.punch, 0f, ref s.vel, 260f, 13f, dt);
                s.size = Mathf.MoveTowards(s.size, i == step ? 1f : 0f, dt * 6f);
                s.root.localScale = Vector3.one * (1f + 0.26f * s.size + 0.16f * s.punch);
            }
            float want = slots.Length > 1 ? Mathf.Clamp01(step / (float)(slots.Length - 1)) : 0f;
            fillNow = Mathf.Lerp(fillNow, want, 1f - Mathf.Exp(-9f * dt));
            if (fill != null) fill.anchorMax = new Vector2(fillNow, 1f);
            if (rival == null) return;
            int far;
            Soldier lead = m.Leader(me, out far);
            bool pin = lead != null && far >= 0;
            if (rival.gameObject.activeSelf != pin) rival.gameObject.SetActive(pin);
            if (!pin) return;
            float x = ((RectTransform)slots[Mathf.Min(far, slots.Length - 1)].root).anchoredPosition.x;
            rivalNow = rivalNow < 0f && rival.anchoredPosition.x == 0f ? x : Mathf.Lerp(rival.anchoredPosition.x, x, 1f - Mathf.Exp(-9f * dt));
            rival.anchoredPosition = new Vector2(rivalNow, rival.anchoredPosition.y);
            if (rivalName != null && rivalName.text != lead.displayName) rivalName.text = lead.displayName;
        }
    }
}
