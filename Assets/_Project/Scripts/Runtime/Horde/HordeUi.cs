using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>Small helpers to build the prototype's screens in code, and the few pictures they need, drawn in code too.</summary>
    public static class HordeUi
    {
        public static Canvas Screen(string name, Transform parent, int order)
        {
            GameObject go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            return canvas;
        }

        /// <summary>The part of the screen that no camera hole and no round corner covers. Call FitSafe now and then, a phone can still turn.</summary>
        public static RectTransform Safe(Canvas canvas)
        {
            RectTransform rect = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(canvas.transform, false);
            Stretch(rect);
            FitSafe(rect);
            return rect;
        }

        public static void FitSafe(RectTransform rect)
        {
            Rect safe = UnityEngine.Screen.safeArea;
            Vector2 size = new Vector2(Mathf.Max(UnityEngine.Screen.width, 1), Mathf.Max(UnityEngine.Screen.height, 1));
            Vector2 min = safe.min / size, max = safe.max / size;
            if (rect.anchorMin == min && rect.anchorMax == max) return;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        public static Image Picture(string name, Transform parent, Sprite sprite, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Words(string name, Transform parent, int size, TextAnchor anchor, bool outlined)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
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
            if (!outlined) return text;
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0.03f, 0.05f, 0.06f, 0.95f);
            outline.effectDistance = Vector2.one * Mathf.Max(2f, size * 0.05f);
            return text;
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }

        public static void Stretch(RectTransform rect, float margin = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(margin, margin);
            rect.offsetMax = new Vector2(-margin, -margin);
        }

        public static void Show(Component what, bool on)
        {
            if (what.gameObject.activeSelf != on) what.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ pictures

        static Sprite disc, rounded, arrow, zombie, person;

        public static Sprite Disc { get { if (disc == null) disc = Draw("HordeDisc", 128, 0, (x, y) => White(1f - Mathf.Clamp01(new Vector2(x, y).magnitude * 64f - 62f))); return disc; } }

        /// <summary>A box with round corners that can be stretched.</summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded == null) rounded = Draw("HordeRounded", 48, 18, (x, y) =>
                {
                    Vector2 q = new Vector2(Mathf.Max(Mathf.Abs(x) - 0.3f, 0f), Mathf.Max(Mathf.Abs(y) - 0.3f, 0f));
                    return White(1f - Mathf.Clamp01(q.magnitude * 24f - 15.6f));
                });
                return rounded;
            }
        }

        /// <summary>Points up, with a deep notch at the back so it is clear which way.</summary>
        public static Sprite Arrow { get { if (arrow == null) arrow = Draw("HordeArrow", 64, 0, (x, y) => White(Mathf.Clamp01((0.95f - y - Mathf.Abs(x) * 2.5f) * 12f) * Mathf.Clamp01((y + 0.3f + Mathf.Abs(x) * 0.8f) * 16f))); return arrow; } }

        public static Sprite Zombie { get { if (zombie == null) zombie = Draw("HordeZombie", 64, 0, (x, y) => Head(x, y, new Color(0.45f, 0.85f, 0.42f), true)); return zombie; } }

        public static Sprite Person { get { if (person == null) person = Draw("HordePerson", 64, 0, (x, y) => Head(x, y, new Color(1f, 0.84f, 0.32f), false)); return person; } }

        static Color White(float alpha)
        {
            return new Color(1f, 1f, 1f, alpha);
        }

        static Color Head(float x, float y, Color skin, bool dead)
        {
            float r = new Vector2(x, y).magnitude;
            Color ink = new Color(0.06f, 0.1f, 0.08f);
            Color c = Color.Lerp(skin, ink, Mathf.Clamp01((r - 0.78f) * 18f));
            float left = new Vector2(x + 0.32f, y - 0.12f).magnitude, right = new Vector2(x - 0.32f, y - 0.12f).magnitude;
            if (dead && left < 0.24f) c = Color.white;
            if (left < (dead ? 0.1f : 0.13f) || right < (dead ? 0.17f : 0.13f)) c = ink;
            if (Mathf.Abs(y + (dead ? 0.38f : 0.3f) - (dead ? 0f : x * x * 0.6f)) < 0.07f && Mathf.Abs(x) < 0.36f) c = ink;
            c.a = 1f - Mathf.Clamp01((r - 0.94f) * 24f);
            return c;
        }

        static Sprite Draw(string name, int size, float border, System.Func<float, float, Color> pixel)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) pixels[y * size + x] = pixel((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
        }
    }
}
