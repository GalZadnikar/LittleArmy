using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Pooled damage numbers drawn on the HUD canvas. Hits that follow each other quickly on the same fighter add up to one number
    /// that jumps with every hit, so a burst reads as "312" instead of five small numbers. The killing hit turns it gold,
    /// a critical one orange with an exclamation mark.
    /// </summary>
    public class DamageNumbers : MonoBehaviour
    {
        public enum Style { Normal, Explosive, PlayerHurt, Heal, Armor }

        public static DamageNumbers I { get; private set; }

        public RectTransform layer;
        public TMP_FontAsset font;
        public Material fontMaterial;
        [Tooltip("Free texts (heal, revived): seconds on screen and how far they float up.")]
        public float lifetime = 0.8f;
        public float rise = 70f;
        public float baseSize = 40f;

        [Header("Adding up")]
        [Tooltip("Hits on the same fighter closer together than this add up to one number.")]
        public float addWindow = 0.6f;
        [Tooltip("Seconds the number takes to float away after that.")]
        public float leaveTime = 0.3f;
        [Tooltip("Where the number sits next to its fighter (canvas units, right and up). The player's own number is mirrored to the left.")]
        public Vector2 side = new Vector2(64f, -34f);

        public Color normalColor = Color.white;
        public Color explosiveColor = new Color(1f, 0.78f, 0.25f);
        public Color hurtColor = new Color(1f, 0.33f, 0.3f);
        public Color healColor = new Color(0.45f, 1f, 0.5f);
        [Tooltip("A vest stopped it.")]
        public Color armorColor = new Color(0.45f, 0.8f, 1f);
        public Color killColor = new Color(1f, 0.8f, 0.15f);
        [Tooltip("A critical hit: the number turns this color, jumps higher and gets an exclamation mark.")]
        public Color critColor = new Color(1f, 0.52f, 0.06f);

        class Item
        {
            public TextMeshProUGUI text;
            public RectTransform rect;
            public Vector3 world;
            public Vector2 offset;
            public float t;
            public float size;
            // adding number
            public bool adds;
            public Transform victim;
            public float height;
            public float sum;
            public bool hurt;
            public bool crit;
            public bool closed;
            public float lastHit;
            public float popStart;
            public float popFrom;
        }

        readonly List<Item> active = new List<Item>();
        readonly Stack<Item> free = new Stack<Item>();
        Camera cam;

        void Awake()
        {
            I = this;
        }

        /// <summary>
        /// A hit on something that can be hit again: adds to the number that is already up over it.
        /// <paramref name="height"/>: meters over its feet. <paramref name="kill"/>: this hit finished it.
        /// </summary>
        public static void Hit(Transform victim, float height, float amount, Style style, bool kill = false, bool crit = false)
        {
            if (I != null && victim != null && amount >= 0.5f) I.Add(victim, height, amount, style, kill, crit);
        }

        /// <summary>One number on its own that floats up from a spot.</summary>
        public static void Show(Vector3 world, float amount, Style style)
        {
            if (I == null || amount < 0.5f) return;
            I.Spawn(world, Mathf.RoundToInt(amount).ToString(), style, Mathf.Clamp(0.85f + amount / 900f, 0.85f, 1.7f));
        }

        public static void ShowText(Vector3 world, string text, Style style, float scale)
        {
            if (I != null) I.Spawn(world, text, style, scale);
        }

        Color ColorOf(Style style)
        {
            return style == Style.Explosive ? explosiveColor : style == Style.PlayerHurt ? hurtColor : style == Style.Heal ? healColor : style == Style.Armor ? armorColor : normalColor;
        }

        void Add(Transform victim, float height, float amount, Style style, bool kill, bool crit)
        {
            if (layer == null) return;
            // what happens under the fog of war stays there
            if (style != Style.PlayerHurt && FogOfWar.HiddenFromPlayer(victim.position)) return;
            bool hurt = style == Style.PlayerHurt;
            float now = Time.unscaledTime;
            Item it = null;
            for (int i = 0; i < active.Count; i++)
            {
                Item a = active[i];
                if (!a.adds || a.closed || a.victim != victim || a.hurt != hurt || now - a.lastHit > addWindow) continue;
                it = a;
                break;
            }
            bool fresh = it == null;
            if (fresh)
            {
                it = Take();
                it.adds = true;
                it.victim = victim;
                it.height = height;
                it.sum = 0f;
                it.hurt = hurt;
                it.crit = false;
                it.closed = false;
                it.offset = hurt ? new Vector2(-side.x, side.y) : side;
                it.world = victim.position + Vector3.up * height;
            }
            it.sum += amount;
            it.lastHit = now;
            it.popStart = now;
            // one critical round in a burst marks the whole number
            it.crit |= crit;
            it.popFrom = crit ? 2.3f : fresh ? 1.7f : 1.4f;
            it.size = Mathf.Clamp(0.95f + it.sum / 700f, 0.95f, 1.7f) * (kill ? 1.2f : 1f) * (it.crit ? 1.22f : 1f);
            it.text.text = Mathf.RoundToInt(it.sum) + (it.crit ? "!" : "");
            it.text.color = hurt ? ColorOf(style) : it.crit ? critColor : kill ? killColor : ColorOf(style);
            it.rect.SetAsLastSibling();
            // the body is about to fly off and come back somewhere else: leave the number where it happened
            if (kill) it.closed = true;
            Place(it);
        }

        void Spawn(Vector3 world, string content, Style style, float scale)
        {
            if (layer == null) return;
            if (style != Style.PlayerHurt && FogOfWar.HiddenFromPlayer(world)) return;
            Item it = Take();
            it.adds = false;
            it.victim = null;
            it.world = world;
            it.t = 0f;
            it.size = scale;
            it.offset = new Vector2(Random.Range(-28f, 28f), Random.Range(-8f, 14f));
            it.text.text = content;
            it.text.color = ColorOf(style);
            it.rect.SetAsLastSibling();
            Place(it);
        }

        Item Take()
        {
            Item it = free.Count > 0 ? free.Pop() : Create();
            it.text.gameObject.SetActive(true);
            active.Add(it);
            return it;
        }

        Item Create()
        {
            var go = new GameObject("Dmg", typeof(RectTransform));
            go.transform.SetParent(layer, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            if (fontMaterial != null) t.fontSharedMaterial = fontMaterial;
            t.fontSize = baseSize;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(260f, 70f);
            var it = new Item();
            it.text = t;
            it.rect = t.rectTransform;
            return it;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Item it = active[i];
                bool over;
                if (it.adds)
                {
                    if (!it.closed && it.victim != null && it.victim.gameObject.activeInHierarchy) it.world = it.victim.position + Vector3.up * it.height;
                    over = now - it.lastHit > addWindow + leaveTime;
                }
                else
                {
                    it.t += dt / lifetime;
                    over = it.t >= 1f;
                }
                if (over)
                {
                    it.text.gameObject.SetActive(false);
                    it.victim = null;
                    active.RemoveAt(i);
                    free.Push(it);
                    continue;
                }
                Place(it);
            }
        }

        void Place(Item it)
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(it.world);
            if (sp.z < 0f)
            {
                it.text.alpha = 0f;
                return;
            }
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, sp, null, out local);
            float lift, pop, alpha;
            if (it.adds)
            {
                float now = Time.unscaledTime;
                // every hit makes it jump, then it settles
                float p = Mathf.Clamp01((now - it.popStart) / 0.16f);
                pop = Mathf.Lerp(it.popFrom, 1f, 1f - (1f - p) * (1f - p));
                float leave = Mathf.Clamp01((now - it.lastHit - addWindow) / Mathf.Max(0.01f, leaveTime));
                lift = 46f * leave * leave;
                alpha = 1f - leave;
            }
            else
            {
                float t = it.t;
                lift = rise * (1f - (1f - t) * (1f - t));
                pop = t < 0.12f ? Mathf.Lerp(0.5f, 1.35f, t / 0.12f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((t - 0.12f) / 0.15f));
                alpha = t < 0.65f ? 1f : 1f - (t - 0.65f) / 0.35f;
            }
            it.rect.anchoredPosition = local + it.offset + new Vector2(0f, lift);
            it.rect.localScale = Vector3.one * (pop * it.size);
            it.text.alpha = alpha;
        }
    }
}
