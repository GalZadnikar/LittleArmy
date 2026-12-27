using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>Health bars (and the player's ammo bars) that float over fighters, the tank and dummies, drawn on the HUD canvas.</summary>
    [DefaultExecutionOrder(-90)]
    public class WorldBars : MonoBehaviour
    {
        public static WorldBars I { get; private set; }

        public RectTransform layer;
        public Sprite barSprite;
        public TMP_FontAsset font;
        public Material fontMaterial;
        public Color playerColor = new Color(0.35f, 0.9f, 0.4f);
        [Tooltip("Teammates: blue, so the green bar is always you.")]
        public Color allyColor = new Color(0.3f, 0.68f, 1f);
        public Color enemyColor = new Color(1f, 0.32f, 0.3f);
        [Tooltip("Names of teammates and of enemies.")]
        public Color allyName = new Color(0.72f, 0.88f, 1f);
        public Color enemyName = new Color(1f, 0.78f, 0.74f);
        public Color neutralColor = new Color(1f, 0.75f, 0.3f);
        public Color backColor = new Color(0.07f, 0.08f, 0.1f, 0.85f);
        public Color ammoColor = new Color(1f, 0.62f, 0.15f);
        [Tooltip("A bar (or magazine) that is still being loaded.")]
        public Color loadingColor = new Color(0.62f, 0.56f, 0.5f);
        [Tooltip("The trigger was pulled on an empty gun.")]
        public Color emptyColor = new Color(1f, 0.2f, 0.15f);
        public Vector2 barSize = new Vector2(112f, 15f);

        class Bar
        {
            public RectTransform root;
            public CanvasGroup group;
            public RectTransform fill, ghost;
            // the vest: a thin bar on top of the health, made when he wears one for the first time
            public RectTransform armor, armorFill;
            public Image armorImage;
            public Image fillImage;
            public TextMeshProUGUI label;
            public Transform target;
            public float height;
            public Health health;
            public Soldier soldier;
            public Vehicle tank;
            public bool colorByTeam;
            public TextMeshProUGUI reload;
            public WeaponHolder holder;
            public PlayerController player;
            public Image[] pipImages, pipBacks;
            public RectTransform[] pipFills;
            public GameObject[] pips;
            public float ghostValue = 1f;
            public bool hideWhenFull;
            public int labelState;
            public float shownUntil;
            // what he says right now
            public RectTransform bubble;
            public CanvasGroup bubbleGroup;
            public TextMeshProUGUI bubbleText;
            public float sayUntil, saidAt;
        }

        readonly List<Bar> bars = new List<Bar>();
        Camera cam;

        void Awake()
        {
            I = this;
        }

        public void Register(Soldier s)
        {
            Bar b = Create(s.transform, s.health, 2.55f, s.isPlayer ? 1.15f : 1f);
            b.soldier = s;
            b.label.text = s.displayName;
            if (s.isPlayer)
            {
                b.holder = s.holder;
                b.player = s.GetComponent<PlayerController>();
                BuildPips(b);
                // reload countdown under the ammo bars
                var go = new GameObject("Reload", typeof(RectTransform));
                go.transform.SetParent(b.root, false);
                b.reload = go.AddComponent<TextMeshProUGUI>();
                if (font != null) b.reload.font = font;
                if (fontMaterial != null) b.reload.fontSharedMaterial = fontMaterial;
                b.reload.fontSize = 22f;
                b.reload.alignment = TextAlignmentOptions.Top;
                b.reload.color = new Color(1f, 0.75f, 0.3f);
                b.reload.raycastTarget = false;
                b.reload.textWrappingMode = TextWrappingModes.NoWrap;
                RectTransform rr = b.reload.rectTransform;
                rr.anchorMin = new Vector2(0.5f, 0f);
                rr.anchorMax = new Vector2(0.5f, 0f);
                rr.pivot = new Vector2(0.5f, 1f);
                rr.anchoredPosition = new Vector2(0f, -20f);
                rr.sizeDelta = new Vector2(260f, 30f);
                go.SetActive(false);
            }
        }

        public void Register(Vehicle v)
        {
            Bar b = Create(v.transform, v.health, v.barHeight, 1.35f);
            b.tank = v;
            b.label.text = v.displayName;
        }

        /// <summary>A health bar over any object (bunker core): green for the player's team, red for the others.</summary>
        public void RegisterObject(Transform target, Health health, float height, string label)
        {
            Bar b = Create(target, health, height, 1.5f);
            b.colorByTeam = true;
            b.label.text = label;
        }

        public void Register(TargetDummy d)
        {
            Bar b = Create(d.transform, d.Health, 2.35f, 1f);
            b.label.text = "DUMMY";
        }

        /// <summary>A speech bubble over a fighter for a moment.</summary>
        public void Say(Soldier who, string text, float seconds)
        {
            Bar b = null;
            for (int i = 0; i < bars.Count; i++)
            {
                if (bars[i].soldier == who) b = bars[i];
            }
            if (b == null) return;
            if (b.bubble == null) BuildBubble(b);
            b.bubbleText.text = text;
            b.bubble.sizeDelta = new Vector2(b.bubbleText.GetPreferredValues(text).x + 30f, 42f);
            b.saidAt = Time.unscaledTime;
            b.sayUntil = Time.unscaledTime + seconds;
            b.bubble.SetAsLastSibling();
        }

        void BuildBubble(Bar b)
        {
            Image back = NewImage("Bubble", b.root, new Color(1f, 1f, 1f, 0.96f));
            b.bubble = back.rectTransform;
            b.bubble.anchorMin = b.bubble.anchorMax = new Vector2(0.5f, 1f);
            b.bubble.pivot = new Vector2(0.5f, 0f);
            b.bubble.anchoredPosition = new Vector2(0f, 42f);
            b.bubbleGroup = back.gameObject.AddComponent<CanvasGroup>();
            b.bubbleGroup.blocksRaycasts = false;
            b.bubbleGroup.interactable = false;
            // the little point at the bottom
            var tail = new GameObject("Tail", typeof(RectTransform));
            tail.transform.SetParent(b.bubble, false);
            var point = tail.AddComponent<Image>();
            point.color = back.color;
            point.raycastTarget = false;
            RectTransform tr = point.rectTransform;
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0f);
            tr.sizeDelta = new Vector2(13f, 13f);
            tr.anchoredPosition = new Vector2(0f, 1f);
            tr.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(b.bubble, false);
            b.bubbleText = go.AddComponent<TextMeshProUGUI>();
            if (font != null) b.bubbleText.font = font;
            b.bubbleText.fontSize = 24f;
            b.bubbleText.color = new Color(0.09f, 0.11f, 0.17f);
            b.bubbleText.alignment = TextAlignmentOptions.Center;
            b.bubbleText.raycastTarget = false;
            b.bubbleText.textWrappingMode = TextWrappingModes.NoWrap;
            Stretch(b.bubbleText.rectTransform, 0f);
        }

        static void UpdateBubble(Bar b)
        {
            if (b.bubble == null) return;
            float now = Time.unscaledTime;
            bool on = now < b.sayUntil;
            if (b.bubble.gameObject.activeSelf != on) b.bubble.gameObject.SetActive(on);
            if (!on) return;
            // pops up a little too big, fades out at the end
            float t = now - b.saidAt;
            float size = t < 0.12f ? Mathf.Lerp(0.4f, 1.15f, t / 0.12f) : Mathf.Lerp(1.15f, 1f, (t - 0.12f) / 0.1f);
            b.bubble.localScale = Vector3.one * size;
            b.bubbleGroup.alpha = Mathf.Clamp01((b.sayUntil - now) / 0.25f);
        }

        Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = barSprite;
            img.type = barSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static void Stretch(RectTransform r, float pad)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(pad, pad);
            r.offsetMax = new Vector2(-pad, -pad);
        }

        Bar Create(Transform target, Health health, float height, float scale)
        {
            var b = new Bar();
            b.target = target;
            b.health = health;
            b.height = height;

            var rootGo = new GameObject("Bar_" + target.name, typeof(RectTransform));
            rootGo.transform.SetParent(layer, false);
            b.root = (RectTransform)rootGo.transform;
            b.root.sizeDelta = barSize * scale;
            b.group = rootGo.AddComponent<CanvasGroup>();
            b.group.blocksRaycasts = false;
            b.group.interactable = false;

            Image back = NewImage("Back", b.root, backColor);
            Stretch(back.rectTransform, -3f);

            Image ghost = NewImage("Ghost", b.root, new Color(1f, 1f, 1f, 0.9f));
            b.ghost = ghost.rectTransform;
            Stretch(b.ghost, 0f);

            b.fillImage = NewImage("Fill", b.root, neutralColor);
            b.fill = b.fillImage.rectTransform;
            Stretch(b.fill, 0f);

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(b.root, false);
            b.label = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) b.label.font = font;
            if (fontMaterial != null) b.label.fontSharedMaterial = fontMaterial;
            b.label.fontSize = 19f * scale;
            b.label.alignment = TextAlignmentOptions.Bottom;
            b.label.raycastTarget = false;
            b.label.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform lr = b.label.rectTransform;
            lr.anchorMin = new Vector2(0.5f, 1f);
            lr.anchorMax = new Vector2(0.5f, 1f);
            lr.pivot = new Vector2(0.5f, 0f);
            lr.anchoredPosition = new Vector2(0f, 3f);
            lr.sizeDelta = new Vector2(260f, 30f);

            bars.Add(b);
            return b;
        }

        void UpdateArmor(Bar b)
        {
            if (b.armor == null)
            {
                Image back = NewImage("Armor", b.root, backColor);
                b.armor = back.rectTransform;
                b.armor.anchorMin = new Vector2(0f, 1f);
                b.armor.anchorMax = new Vector2(1f, 1f);
                b.armor.pivot = new Vector2(0.5f, 0f);
                b.armor.anchoredPosition = new Vector2(0f, 1f);
                b.armor.sizeDelta = new Vector2(6f, 9f);
                b.armorImage = NewImage("Fill", b.armor, Color.white);
                b.armorFill = b.armorImage.rectTransform;
                Stretch(b.armorFill, 2f);
            }
            float max = b.soldier.ArmorMax;
            bool on = max > 0f && b.soldier.Armor > 0f;
            if (b.armor.gameObject.activeSelf != on) b.armor.gameObject.SetActive(on);
            b.label.rectTransform.anchoredPosition = new Vector2(0f, on ? 11f : 3f);
            if (!on) return;
            b.armorImage.color = GearRules.ColorOf(b.soldier.VestLevel);
            SetFill(b.armorFill, b.soldier.Armor / max);
        }

        void BuildPips(Bar b)
        {
            const int Max = 6;
            b.pips = new GameObject[Max];
            b.pipFills = new RectTransform[Max];
            b.pipImages = new Image[Max];
            b.pipBacks = new Image[Max];
            for (int i = 0; i < Max; i++)
            {
                Image back = NewImage("Pip" + i, b.root, backColor);
                back.rectTransform.anchorMin = new Vector2(0f, 0f);
                back.rectTransform.anchorMax = new Vector2(0f, 0f);
                back.rectTransform.pivot = new Vector2(0f, 1f);
                Image fill = NewImage("Fill", back.transform, ammoColor);
                Stretch(fill.rectTransform, 2.5f);
                b.pips[i] = back.gameObject;
                b.pipFills[i] = fill.rectTransform;
                b.pipImages[i] = fill;
                b.pipBacks[i] = back;
            }
        }

        static void SetFill(RectTransform r, float v)
        {
            r.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
        }

        void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null || layer == null) return;
            float dt = Time.unscaledDeltaTime;

            for (int i = bars.Count - 1; i >= 0; i--)
            {
                Bar b = bars[i];
                if (b.target == null || b.health == null)
                {
                    if (b.root != null) Destroy(b.root.gameObject);
                    bars.RemoveAt(i);
                    continue;
                }

                bool show = b.health.IsAlive && b.target.gameObject.activeInHierarchy;
                Color color = neutralColor;
                if (b.soldier != null)
                {
                    if ((!b.soldier.CanAct && !b.soldier.Downed) || b.soldier.HiddenFromPlayer) show = false;
                    bool friend = b.soldier.OnPlayersSide;
                    color = b.soldier.isPlayer ? playerColor : (friend ? allyColor : enemyColor);
                    Color nameColor = b.soldier.isPlayer ? Color.white : (friend ? allyName : enemyName);
                    if (b.soldier.Downed)
                    {
                        // down: the label counts the seconds he has left, or says that help is there
                        bool helped = b.soldier.ReviveProgress > 0.01f;
                        int secs = Mathf.CeilToInt(b.soldier.BleedLeft);
                        int state = helped ? 99 : 100 + secs;
                        if (state != b.labelState)
                        {
                            b.labelState = state;
                            b.label.text = helped ? "REVIVING" : "DOWN  " + secs;
                            b.label.color = helped ? new Color(0.5f, 1f, 0.55f) : new Color(1f, 0.6f, 0.25f);
                        }
                        color = new Color(1f, 0.6f, 0.25f);
                    }
                    else if (b.soldier.isPlayer || b.soldier.CarryingFlag)
                    {
                        // 0 = name, 1 = hidden in grass, 2 = flag carrier
                        int state = b.soldier.CarryingFlag ? 2 : (b.soldier.Concealed ? 1 : 0);
                        if (state != b.labelState)
                        {
                            b.labelState = state;
                            b.label.text = state == 2 ? "FLAG" : (state == 1 ? "HIDDEN" : b.soldier.displayName);
                            b.label.color = state == 2 ? new Color(1f, 0.85f, 0.3f) : (state == 1 ? new Color(0.55f, 1f, 0.5f) : nameColor);
                        }
                    }
                    else if (b.labelState != 0 || b.label.color != nameColor)
                    {
                        b.labelState = 0;
                        b.label.text = b.soldier.displayName;
                        b.label.color = nameColor;
                    }
                }
                else if (b.colorByTeam)
                {
                    color = b.health.team == Teams.Player ? playerColor : (b.health.team == Teams.Neutral ? neutralColor : enemyColor);
                    if (b.health.team != Teams.Player && FogOfWar.HiddenFromPlayer(b.target.position)) show = false;
                }
                else if (b.tank != null)
                {
                    if (b.tank.IsWreck) show = false;
                    color = b.tank.IsOccupied ? (b.tank.health.team == Teams.Player ? playerColor : enemyColor) : neutralColor;
                    if (!b.tank.IsOccupied && b.health.Normalized > 0.999f) show = false;
                    if (FogOfWar.HiddenFromPlayer(b.target.position)) show = false;
                }
                else if (FogOfWar.HiddenFromPlayer(b.target.position))
                {
                    // dummies and anything else under the fog
                    show = false;
                }

                UpdateBubble(b);
                float v = b.health.Normalized;
                Vector3 sp = cam.WorldToScreenPoint(b.target.position + Vector3.up * b.height);
                if (sp.z < 0f) show = false;

                float alpha = Mathf.MoveTowards(b.group.alpha, show ? 1f : 0f, dt * 8f);
                b.group.alpha = alpha;
                if (alpha <= 0f) continue;

                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, sp, null, out local);
                b.root.anchoredPosition = local;

                b.fillImage.color = color;
                SetFill(b.fill, v);
                if (b.ghostValue < v) b.ghostValue = v;
                else b.ghostValue = Mathf.MoveTowards(b.ghostValue, v, dt * 0.7f);
                SetFill(b.ghost, b.ghostValue);

                if (b.soldier != null && (b.armor != null || b.soldier.ArmorMax > 0f)) UpdateArmor(b);

                WeaponHolder holder = b.holder;
                if (b.tank != null && b.tank.IsOccupied && b.tank.Driver.isPlayer) holder = null;
                if (b.reload != null)
                {
                    // big guns and empty guns say how long until the next shot
                    bool counting = holder != null && holder.weapon != null && holder.Reserve != 0 && holder.ReloadRemaining > 0f && (!holder.HasAmmo || holder.weapon.heavy);
                    if (b.reload.gameObject.activeSelf != counting) b.reload.gameObject.SetActive(counting);
                    if (counting) b.reload.text = (holder.HasAmmo ? "" : "RELOAD ") + holder.ReloadRemaining.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s";
                }
                if (b.pips != null)
                {
                    int max = holder != null && holder.weapon != null ? Mathf.Min(holder.MaxBars, b.pips.Length) : 0;
                    // a click on an empty gun: the empty bars flash red and jump
                    float denied = b.player != null ? 1f - Mathf.Clamp01((Time.time - b.player.EmptyClickTime) / 0.28f) : 0f;
                    Color backNow = Color.Lerp(backColor, emptyColor, denied);
                    float jump = Mathf.Sin(denied * Mathf.PI * 4f) * 4f * denied;
                    float gap = 4f;
                    float w = max > 0 ? (b.root.sizeDelta.x + 6f - gap * (max - 1)) / max : 0f;
                    for (int p = 0; p < b.pips.Length; p++)
                    {
                        bool on = p < max;
                        if (b.pips[p].activeSelf != on) b.pips[p].SetActive(on);
                        if (!on) continue;
                        RectTransform pr = (RectTransform)b.pips[p].transform;
                        pr.sizeDelta = new Vector2(w, 11f);
                        pr.anchoredPosition = new Vector2(-3f + p * (w + gap) + jump, -6f);
                        SetFill(b.pipFills[p], holder.BarFill(p));
                        b.pipBacks[p].color = backNow;
                        bool loading = holder.UsesMagazine ? holder.Reloading : p >= holder.Ammo && !holder.Bursting;
                        b.pipImages[p].color = loading ? loadingColor : ammoColor;
                    }
                }
            }
        }
    }
}
