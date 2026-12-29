using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    public enum HordeButton { None, Split, More, Fewer, Demo, Mode, Area, Refill, Shadows }

    /// <summary>
    /// Bare prototype HUD, built in code: zombie count and frame cost, the stick, a big SPLIT / RALLY button and three small
    /// test buttons. Nothing here takes raycasts; <see cref="HordeInput"/> asks which button sits under a press.
    /// </summary>
    public class HordeHud : MonoBehaviour
    {
        public HordeManager horde;
        public HordeInput input;

        Canvas canvas;
        Text info;
        RectTransform stickBase, stickKnob;
        RectTransform splitButton, moreButton, fewerButton, demoButton, modeButton, areaButton, refillButton, shadowButton;
        Image splitImage, demoImage, refillImage, shadowImage;
        Text splitLabel, modeLabel, areaLabel;
        readonly FrameTiming[] timing = new FrameTiming[1];
        float worst, shownWorst, cpu, gpu;
        Sprite disc;
        float fps = 60f;
        float refresh;

        static readonly Color Green = new Color(0.33f, 0.95f, 0.42f, 0.9f);
        static readonly Color Orange = new Color(1f, 0.62f, 0.2f, 0.95f);
        static readonly Color Dark = new Color(0.05f, 0.07f, 0.1f, 0.6f);

        void Awake()
        {
            disc = MakeDisc();
            GameObject go = new GameObject("Horde HUD", typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            info = MakeText("Info", canvas.transform, 34, TextAnchor.UpperLeft);
            Place(info.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(900f, 140f));

            stickBase = MakeImage("Stick", canvas.transform, new Color(1f, 1f, 1f, 0.16f)).rectTransform;
            stickKnob = MakeImage("Knob", canvas.transform, new Color(1f, 1f, 1f, 0.55f)).rectTransform;
            stickBase.gameObject.SetActive(false);
            stickKnob.gameObject.SetActive(false);

            splitImage = MakeImage("Split", canvas.transform, Green);
            splitButton = splitImage.rectTransform;
            Place(splitButton, new Vector2(1f, 0f), new Vector2(-190f, 190f), new Vector2(230f, 230f));
            splitLabel = MakeText("Label", splitButton, 40, TextAnchor.MiddleCenter);
            Stretch(splitLabel.rectTransform);
            splitLabel.color = new Color(0.03f, 0.1f, 0.05f);

            moreButton = MakeSmall("+100", new Vector2(-70f, -60f), out _);
            fewerButton = MakeSmall("-100", new Vector2(-220f, -60f), out _);
            demoButton = MakeSmall("DEMO", new Vector2(-370f, -60f), out demoImage);
            modeButton = MakeSmall("LEADER", new Vector2(-520f, -60f), out _);
            modeLabel = modeButton.GetComponentInChildren<Text>();
            areaButton = MakeSmall("AREA", new Vector2(-70f, -150f), out _);
            areaLabel = areaButton.GetComponentInChildren<Text>();
            refillButton = MakeSmall("REFILL", new Vector2(-220f, -150f), out refillImage);
            shadowButton = MakeSmall("SHADOWS", new Vector2(-370f, -150f), out shadowImage);
        }

        RectTransform MakeSmall(string label, Vector2 offset, out Image image)
        {
            image = MakeImage(label, canvas.transform, Dark);
            image.sprite = null;
            RectTransform rect = image.rectTransform;
            Place(rect, new Vector2(1f, 1f), offset + new Vector2(-30f, 0f), new Vector2(136f, 76f));
            Text text = MakeText("Label", rect, 25, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);
            text.text = label;
            return rect;
        }

        /// <summary>Which button is under this screen point.</summary>
        public HordeButton ButtonAt(Vector2 screen)
        {
            if (Inside(splitButton, screen)) return HordeButton.Split;
            if (Inside(moreButton, screen)) return HordeButton.More;
            if (Inside(fewerButton, screen)) return HordeButton.Fewer;
            if (Inside(demoButton, screen)) return HordeButton.Demo;
            if (Inside(modeButton, screen)) return HordeButton.Mode;
            if (Inside(areaButton, screen)) return HordeButton.Area;
            if (Inside(refillButton, screen)) return HordeButton.Refill;
            if (Inside(shadowButton, screen)) return HordeButton.Shadows;
            return HordeButton.None;
        }

        static bool Inside(RectTransform rect, Vector2 screen)
        {
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, null);
        }

        void LateUpdate()
        {
            if (horde == null) return;
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f), 0.05f);
            refresh -= Time.unscaledDeltaTime;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                cpu = Mathf.Lerp(cpu, (float)timing[0].cpuMainThreadFrameTime, 0.05f);
                gpu = Mathf.Lerp(gpu, (float)timing[0].gpuFrameTime, 0.05f);
            }
            if (refresh <= 0f)
            {
                refresh = 0.5f;
                shownWorst = worst;
                worst = 0f;
                info.text = "ZOMBIES  " + horde.Count + "    CIVILIANS  " + horde.Civilians + "    LOST  " + horde.Lost + "\n" +
                    Mathf.RoundToInt(fps) + " fps   slowest frame " + shownWorst.ToString("0") + " ms\nhorde " + horde.SimMilliseconds.ToString("0.0") + (horde.measureFullCost ? " ms (full)" : " ms") +
                    (cpu > 0.01f ? "   cpu " + cpu.ToString("0.0") : "") + (gpu > 0.01f ? "   gpu " + gpu.ToString("0.0") : "");
                areaLabel.text = horde.AreaName;
            }

            splitLabel.text = horde.Split ? "RALLY" : "SPLIT";
            refillImage.color = horde.refill ? new Color(0.2f, 0.55f, 0.3f, 0.85f) : Dark;
            shadowImage.color = horde.realShadows ? new Color(0.2f, 0.55f, 0.3f, 0.85f) : Dark;
            modeLabel.text = horde.control == HordeControl.Leader ? "LEADER" : "GROUP";
            splitImage.color = horde.Split ? Orange : Green;
            if (input != null) demoImage.color = input.demo ? new Color(0.2f, 0.55f, 0.3f, 0.85f) : Dark;

            bool held = input != null && input.StickHeld;
            stickBase.gameObject.SetActive(held);
            stickKnob.gameObject.SetActive(held);
            if (held)
            {
                float radius = Mathf.Max(20f, input.stickRadius * Screen.height);
                float scale = Mathf.Max(canvas.scaleFactor, 0.01f);
                stickBase.sizeDelta = Vector2.one * (radius * 2.3f / scale);
                stickKnob.sizeDelta = Vector2.one * (radius * 0.9f / scale);
                stickBase.position = input.StickOrigin;
                stickKnob.position = input.StickPosition;
            }
        }

        // ------------------------------------------------------------------ building blocks

        Image MakeImage(string objectName, Transform parent, Color color)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = disc;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        Text MakeText(string objectName, Transform parent, int size, TextAnchor anchor)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor.x > 0.5f ? new Vector2(1f, anchor.y) : new Vector2(0f, anchor.y);
            if (size.x == size.y) rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static Sprite MakeDisc()
        {
            const int Size = 128;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.name = "HordeDisc";
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[Size * Size];
            float half = Size * 0.5f;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half));
                    float a = Mathf.Clamp01(half - 1f - d);
                    pixels[y * Size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
