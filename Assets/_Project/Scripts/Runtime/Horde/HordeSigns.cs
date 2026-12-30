using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// The signs that belong to places in the world: how big the horde must be for each building, the tall bar next to the one
    /// they are on, small numbers that pop up, big words, and arrows to cars that are on their way and, when nobody is in the
    /// picture, to the nearest people.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class HordeSigns : MonoBehaviour
    {
        public static readonly Color Green = new Color(0.5f, 1f, 0.42f);
        public static readonly Color Orange = new Color(1f, 0.66f, 0.2f);
        public static readonly Color Red = new Color(1f, 0.33f, 0.27f);
        public static readonly Color Blue = new Color(0.38f, 0.62f, 1f);
        public static readonly Color Sand = new Color(0.95f, 0.78f, 0.45f);
        static readonly Color Yellow = new Color(1f, 0.88f, 0.36f);
        static readonly Color Dark = new Color(0.05f, 0.06f, 0.09f, 0.82f);

        public HordeManager horde;
        [Tooltip("Show how many zombies each building needs.")]
        public bool showNeeds = true;

        class Label
        {
            public HordeBuildings.Site site;
            public CanvasGroup group;
            public RectTransform rect;
            public Image back;
            public RectTransform arrow;
            public Text need, gain;
            public int state = -1;
            public float bounce;
        }

        class Popup
        {
            public Text text;
            public Vector3 at;
            public float age = 99f, size;
        }

        class Pointer
        {
            public RectTransform rect;
            public Image image;
            public Text text;
            public float side;
        }

        struct Word { public string words; public Color color; public float seconds; }

        Canvas canvas;
        Camera view;
        readonly List<Label> labels = new List<Label>();
        readonly Popup[] popups = new Popup[10];
        readonly Pointer[] pointers = new Pointer[5];
        RectTransform bar, fill, mark;
        Image barBack, fillImage;
        Text barText, barTop;
        int shownTop = -1, shownPart = -1;
        float barFlash;
        HordeBuildings.Step lastStep;
        Text shout;
        float shoutAge = 99f, shoutFor;
        readonly Queue<Word> words = new Queue<Word>();
        float look, alone;
        Vector3 people;
        Rect area; // the screen without camera hole and round corners
        bool goalShown;
        Vector2 goalAt;

        void Start()
        {
            canvas = HordeUi.Screen("Horde Signs", transform, -1);

            if (horde != null && horde.buildings != null) foreach (HordeBuildings.Site site in horde.buildings.Sites) labels.Add(MakeLabel(site));

            barBack = HordeUi.Picture("Bar", canvas.transform, HordeUi.Rounded, Dark);
            bar = barBack.rectTransform;
            bar.pivot = new Vector2(0f, 0f);
            Image groove = HordeUi.Picture("Groove", bar, HordeUi.Rounded, new Color(1f, 1f, 1f, 0.1f));
            HordeUi.Stretch(groove.rectTransform, 6f);
            fillImage = HordeUi.Picture("Fill", groove.transform, HordeUi.Rounded, Color.white);
            fill = fillImage.rectTransform;
            fill.pivot = new Vector2(0.5f, 0f);
            mark = HordeUi.Picture("Best", groove.transform, null, new Color(1f, 1f, 1f, 0.9f)).rectTransform;
            barText = HordeUi.Words("Part", bar, 34, TextAnchor.MiddleLeft, true);
            HordeUi.Place(barText.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            barTop = HordeUi.Words("Need", bar, 40, TextAnchor.MiddleCenter, true);
            HordeUi.Place(barTop.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(10f, 10f));
            bar.gameObject.SetActive(false);

            for (int i = 0; i < popups.Length; i++)
            {
                popups[i] = new Popup { text = HordeUi.Words("Popup", canvas.transform, 46, TextAnchor.MiddleCenter, true) };
                popups[i].text.gameObject.SetActive(false);
            }
            for (int i = 0; i < pointers.Length; i++)
            {
                Pointer p = new Pointer { rect = new GameObject("Pointer", typeof(RectTransform)).GetComponent<RectTransform>() };
                p.rect.SetParent(canvas.transform, false);
                p.image = HordeUi.Picture("Arrow", p.rect, HordeUi.Arrow, Blue);
                p.image.rectTransform.sizeDelta = new Vector2(78f, 78f);
                p.text = HordeUi.Words("Who", p.rect, 28, TextAnchor.MiddleCenter, true);
                p.rect.gameObject.SetActive(false);
                pointers[i] = p;
            }
            shout = HordeUi.Words("Shout", canvas.transform, 104, TextAnchor.MiddleCenter, true);
            HordeUi.Place(shout.rectTransform, new Vector2(0.5f, 0.61f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            shout.gameObject.SetActive(false);
        }

        Label MakeLabel(HordeBuildings.Site site)
        {
            Label l = new Label { site = site };
            l.back = HordeUi.Picture("Need " + site.b.title, canvas.transform, HordeUi.Rounded, Dark);
            l.rect = l.back.rectTransform;
            l.group = l.back.gameObject.AddComponent<CanvasGroup>();
            bool big = site.b.goal;
            l.rect.sizeDelta = big ? new Vector2(176f, 72f) : new Vector2(126f, 54f);
            float icon = big ? 56f : 42f;
            RectTransform head = HordeUi.Picture("Icon", l.rect, HordeUi.Zombie, Color.white).rectTransform;
            HordeUi.Place(head, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(icon, icon));
            l.need = HordeUi.Words("Need", l.rect, big ? 48 : 36, TextAnchor.MiddleCenter, false);
            HordeUi.Stretch(l.need.rectTransform);
            l.need.rectTransform.offsetMin = new Vector2(icon + 6f, 0f);
            l.need.text = site.b.zombiesNeeded.ToString();
            l.gain = HordeUi.Words("Gain", l.rect, big ? 34 : 26, TextAnchor.MiddleCenter, true);
            HordeUi.Place(l.gain.rectTransform, new Vector2(0.5f, big ? 1f : 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, big ? 22f : -17f), new Vector2(10f, 10f));
            l.gain.text = big ? site.b.title : (site.b.people > 0 ? "+" + site.b.people + (site.b.peopleKind == 1 ? " COPS" : "") : "");
            l.gain.color = big ? Orange : new Color(1f, 0.88f, 0.5f);
            if (big)
            {
                l.arrow = HordeUi.Picture("Arrow", l.rect, HordeUi.Arrow, Orange).rectTransform;
                l.arrow.sizeDelta = new Vector2(54f, 54f);
            }
            return l;
        }

        /// <summary>Big words in the middle. Two at the same time come one after the other.</summary>
        public void Shout(string what, Color color, float seconds)
        {
            if (words.Count < 2) words.Enqueue(new Word { words = what, color = color, seconds = seconds });
        }

        /// <summary>A small text that rises from this place in the world.</summary>
        public void Pop(Vector3 at, string what, Color color, float size)
        {
            Popup oldest = popups[0];
            if (oldest == null) return;
            foreach (Popup p in popups) if (p.age > oldest.age) oldest = p;
            oldest.at = at;
            oldest.age = 0f;
            oldest.size = size;
            oldest.text.text = what;
            oldest.text.color = color;
        }

        void LateUpdate()
        {
            if (horde == null) return;
            if (view == null) view = Camera.main;
            if (view == null) return;
            float dt = Time.unscaledDeltaTime;
            area = Screen.safeArea;
            ShowLabels(dt);
            ShowBar(dt);
            ShowPopups(dt);
            ShowPointers(dt);
            ShowShout(dt);
        }

        // ------------------------------------------------------------------ buildings

        void ShowLabels(float dt)
        {
            float s = canvas.scaleFactor;
            bool playing = horde.stage == null || horde.stage.Playing;
            float2 focus = new float2(horde.LeaderPosition.x, horde.LeaderPosition.z);
            goalShown = false;
            foreach (Label l in labels)
            {
                HordeBuildings.Site site = l.site;
                // over the roof; on the front wall when the building is see-through because the horde is behind it
                float low = Mathf.Clamp01(site.fade / 0.5f);
                Vector3 at = view.WorldToScreenPoint(site.middle + Vector3.Lerp(Vector3.up * (site.b.Top + 1.4f), new Vector3(0f, site.b.size.y * 0.3f, -site.b.size.z * 0.5f), low));
                bool goal = site.b.goal;
                bool inside = at.z > 0f && at.x > -60f && at.x < Screen.width + 60f && at.y > -40f && at.y < Screen.height + (goal ? 500f * s : 60f);
                bool show = showNeeds && playing && site.Standing && site != horde.buildings.Attacked && inside;
                if (goal) show = GoalPlace(l, ref at, s, playing);
                HordeUi.Show(l.rect, show);
                if (!show) continue;
                if (goal) at.z = 0f;
                else if (horde.stage != null && Mathf.Abs(at.x - Screen.width * 0.5f) < 400f * s) at.y = Mathf.Min(at.y, Screen.height - 226f * s); // not behind the task
                at.z = 0f;
                l.rect.position = at;
                if (goal)
                {
                    goalShown = true;
                    goalAt = at;
                }

                int state = horde.Count >= site.b.zombiesNeeded ? 1 : 0;
                if (state != l.state)
                {
                    if (state == 1 && l.state == 0) l.bounce = 1f; // now they can
                    l.state = state;
                    l.back.color = state == 1 ? new Color(0.12f, 0.42f, 0.14f, 0.92f) : Dark;
                    l.need.color = state == 1 ? Color.white : new Color(1f, 0.56f, 0.5f);
                }
                l.bounce = Mathf.MoveTowards(l.bounce, 0f, dt * 1.2f);
                float far = Mathf.Clamp01((site.Outside(focus) - 12f) / 26f);
                l.group.alpha = goal ? 1f : Mathf.Lerp(1f, 0.6f, far);
                l.rect.localScale = Vector3.one * (Mathf.Lerp(1.08f, 0.82f, far) * (1f + 0.5f * l.bounce * Mathf.Abs(Mathf.Sin(l.bounce * 9f))));
            }
        }

        /// <summary>The goal is never lost from sight: when its roof is out of the picture its sign waits at the edge and points there.</summary>
        bool GoalPlace(Label l, ref Vector3 at, float s, bool playing)
        {
            if (!playing || !l.site.Standing || l.site == horde.buildings.Attacked) return false;
            float left = area.xMin + 160f * s, right = area.xMax - 160f * s, top = area.yMax - 330f * s, bottom = area.yMin + 120f * s;
            bool seen = at.z > 0f && at.x > left && at.x < right && at.y > bottom && at.y < top + 145f * s;
            HordeUi.Show(l.arrow, !seen);
            if (seen)
            {
                at.y = Mathf.Min(at.y, top + 90f * s);
                return true;
            }
            Vector3 to = Quaternion.Euler(0f, -view.transform.eulerAngles.y, 0f) * (l.site.middle - horde.LeaderPosition);
            Vector2 way = new Vector2(to.x, to.z).normalized, middle = new Vector2((left + right) * 0.5f, (top + bottom) * 0.5f);
            float reach = Mathf.Min((middle.x - left) / Mathf.Max(Mathf.Abs(way.x), 0.001f), (top - bottom) * 0.5f / Mathf.Max(Mathf.Abs(way.y), 0.001f));
            at = new Vector3(middle.x + way.x * reach, middle.y + way.y * reach, 0f);
            // around the sign, clear of the name above it
            l.arrow.anchoredPosition = way * Mathf.Min(122f / Mathf.Max(Mathf.Abs(way.x), 0.001f), (way.y > 0f ? 106f : 64f) / Mathf.Max(Mathf.Abs(way.y), 0.001f));
            l.arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-way.x, way.y) * Mathf.Rad2Deg);
            return true;
        }

        /// <summary>
        /// As tall as the building itself. While they climb it fills from the bottom, up to where this horde gets; when it is
        /// too small it stops there, flashes and drops. Once they are on top it empties again: that is what is left of the building.
        /// </summary>
        void ShowBar(float dt)
        {
            HordeBuildings.Site site = horde.buildings != null ? horde.buildings.Attacked : null;
            bool show = site != null && site.step != HordeBuildings.Step.Whole && site.step != HordeBuildings.Step.Gone;
            HordeUi.Show(bar, show);
            if (!show)
            {
                shownPart = -1;
                return;
            }
            float s = canvas.scaleFactor;
            Vector3 size = site.b.size;
            bool right = view.WorldToScreenPoint(site.middle + Vector3.right * (size.x * 0.5f)).x < Screen.width - 250f * s;
            Vector3 corner = site.middle + new Vector3((right ? 1f : -1f) * size.x * 0.5f, 0f, -size.z * 0.5f);
            Vector3 foot = view.WorldToScreenPoint(corner), head = view.WorldToScreenPoint(corner + Vector3.up * size.y);
            float tall = Mathf.Clamp((head.y - foot.y) / s, 170f, 800f);
            float wide = Mathf.Lerp(40f, 54f, Mathf.InverseLerp(200f, 560f, tall));
            bar.sizeDelta = new Vector2(wide, tall);
            float x = right ? Mathf.Max(foot.x, head.x) + 26f * s : Mathf.Min(foot.x, head.x) - (26f + wide) * s;
            bar.position = new Vector3(Mathf.Clamp(x, 20f * s, Screen.width - (wide + 20f) * s), Mathf.Clamp(foot.y, 30f * s, Screen.height - (tall + 250f) * s), 0f);

            bool taking = site.step == HordeBuildings.Step.Crush || site.step == HordeBuildings.Step.Fall;
            int need = site.b.zombiesNeeded;
            bool enough = taking || horde.Count >= need;
            bool failing = !enough && site.step != HordeBuildings.Step.Climb;
            if (site.step != lastStep)
            {
                if (site.step == HordeBuildings.Step.Strain || site.step == HordeBuildings.Step.Slip) barFlash = 1f;
                lastStep = site.step;
            }
            barFlash = Mathf.MoveTowards(barFlash, 0f, dt * 2.5f);

            float part = Mathf.Clamp01(taking ? site.left : site.peak);
            float shake = site.step == HordeBuildings.Step.Strain ? Mathf.Sin(Time.unscaledTime * 46f) * 0.012f : 0f;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(1f, Mathf.Clamp(part + shake, 0.03f, 1f));
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Color color = taking ? Orange : (enough ? Green : Color.Lerp(Orange, Red, 0.55f));
            fillImage.color = Color.Lerp(color, Color.white, barFlash * 0.8f);
            barBack.color = failing ? new Color(0.36f, 0.05f, 0.05f, 0.92f) : Dark;

            // how far the best try got
            bool best = !taking && site.best > 0.05f && site.best < 0.995f;
            HordeUi.Show(mark, best);
            if (best)
            {
                mark.anchorMin = new Vector2(0f, site.best);
                mark.anchorMax = new Vector2(1f, site.best);
                mark.offsetMin = new Vector2(-9f, -2f);
                mark.offsetMax = new Vector2(9f, 2f);
            }

            int percent = Mathf.RoundToInt(part * 100f);
            if (percent != shownPart)
            {
                shownPart = percent;
                barText.text = percent + "%";
            }
            barText.alignment = right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            barText.rectTransform.anchorMin = barText.rectTransform.anchorMax = new Vector2(right ? 1f : 0f, 0f);
            barText.rectTransform.anchoredPosition = new Vector2(right ? 12f : -22f, Mathf.Clamp(part * tall, 22f, tall - 14f));
            barText.color = color;

            int top = enough ? 0 : (failing ? 100000 + need - horde.Count : 200000 + horde.Count);
            if (top != shownTop)
            {
                shownTop = top;
                barTop.text = enough ? "" : (failing ? "NEED " + (need - horde.Count) + " MORE" : horde.Count + " / " + need);
            }
            barTop.color = failing ? Red : Color.white;
            barTop.rectTransform.localScale = Vector3.one * (failing ? 1.12f + 0.25f * barFlash : 0.9f);
        }

        // ------------------------------------------------------------------ popups, arrows, words

        void ShowPopups(float dt)
        {
            float s = canvas.scaleFactor;
            foreach (Popup p in popups)
            {
                p.age += dt;
                bool show = p.age < 1.1f;
                HordeUi.Show(p.text, show);
                if (!show) continue;
                Vector3 at = view.WorldToScreenPoint(p.at + Vector3.up * (p.age * 2.2f));
                at.z = 0f;
                at.x = Mathf.Clamp(at.x, 80f * s, Screen.width - 80f * s);
                at.y = Mathf.Clamp(at.y, 60f * s, Screen.height - 60f * s);
                p.text.rectTransform.position = at;
                float pop = p.age < 0.12f ? Mathf.Lerp(0.3f, 1.3f, p.age / 0.12f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((p.age - 0.12f) / 0.12f));
                p.text.rectTransform.localScale = Vector3.one * (p.size * pop * (1f - Mathf.Clamp01((p.age - 0.85f) / 0.25f)));
            }
        }

        void ShowPointers(float dt)
        {
            int used = 0;
            if (horde.stage != null && horde.stage.Playing)
            {
                foreach (HordeVehicles.Vehicle v in horde.vehicles.All)
                {
                    if (v.state != HordeVehicles.State.Drive || !v.arriving) continue;
                    Vector3 at = new Vector3(v.pos.x, 1f, v.pos.y);
                    if (!InPicture(at)) Point(ref used, at, v.truck ? Sand : Blue, v.truck ? "ARMY" : "POLICE", 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)));
                }
                look -= dt;
                if (look <= 0f)
                {
                    look = 0.25f;
                    alone = Lonely() ? alone + 0.25f : 0f;
                }
                if (alone > 0.7f && horde.stage.Seconds > 3f && horde.buildings.Attacked == null) Point(ref used, people, Yellow, "PEOPLE", 0.95f);
            }
            for (int i = 0; i < pointers.Length; i++) HordeUi.Show(pointers[i].rect, i < used);
        }

        bool InPicture(Vector3 world)
        {
            Vector3 on = view.WorldToScreenPoint(world);
            float edge = 110f * canvas.scaleFactor;
            return on.z > 0f && on.x > area.xMin + edge && on.x < area.xMax - edge && on.y > area.yMin + edge && on.y < area.yMax - edge;
        }

        /// <summary>Is there nobody to catch in the picture? Then 'people' is where the nearest ones are.</summary>
        bool Lonely()
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < horde.CivilianSlots; i++)
            {
                if (horde.HumanKind(i) != 0) continue;
                float2 p = horde.HumanPosition(i);
                Vector3 at = new Vector3(p.x, 0.5f, p.y);
                if (InPicture(at)) return false;
                float d = (at - horde.LeaderPosition).sqrMagnitude;
                if (d >= nearest) continue;
                nearest = d;
                people = at;
            }
            return nearest < float.MaxValue;
        }

        /// <summary>An arrow at the edge of the screen, the way it is from the horde. One is enough for two that come the same way.</summary>
        void Point(ref int used, Vector3 world, Color color, string what, float alpha)
        {
            if (used >= pointers.Length) return;
            float s = canvas.scaleFactor;
            Vector3 to = Quaternion.Euler(0f, -view.transform.eulerAngles.y, 0f) * (world - horde.LeaderPosition);
            Vector2 way = new Vector2(to.x, to.z).normalized;
            Vector2 half = new Vector2(area.width * 0.5f - 120f * s, area.height * 0.5f - 185f * s);
            float reach = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(way.x), 0.001f), half.y / Mathf.Max(Mathf.Abs(way.y), 0.001f));
            Vector2 at = area.center + way * reach + Vector2.down * (55f * s); // below the bars at the top
            Pointer p = pointers[used];
            if (goalShown) KeepClear(p, ref at, way, half, s);
            for (int i = 0; i < used; i++) if (((Vector2)pointers[i].rect.position - at).magnitude < 150f * s) return;
            used++;
            p.rect.position = at;
            p.image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-way.x, way.y) * Mathf.Rad2Deg);
            p.image.color = new Color(color.r, color.g, color.b, alpha);
            p.text.color = color;
            p.text.text = what;
            p.text.rectTransform.anchoredPosition = -way * (38f + Mathf.Abs(way.x) * p.text.preferredWidth * 0.5f + Mathf.Abs(way.y) * 16f);
        }

        /// <summary>An arrow never lies on the sign of the goal: it moves along the edge, to the side it came from.</summary>
        void KeepClear(Pointer p, ref Vector2 at, Vector2 way, Vector2 half, float s)
        {
            bool flat = Mathf.Abs(way.y) * half.x > Mathf.Abs(way.x) * half.y; // on the upper or lower edge
            Vector2 off = at - goalAt;
            float along = flat ? off.x : off.y, across = flat ? off.y : off.x, room = (flat ? 230f : 190f) * s;
            bool free = Mathf.Abs(along) >= room || Mathf.Abs(across) >= (flat ? 190f : 230f) * s;
            if (free || p.side == 0f) p.side = along < 0f ? -1f : 1f;
            if (free) return;
            float spot = (flat ? goalAt.x : goalAt.y) + p.side * room, least = flat ? area.xMin : area.yMin, most = flat ? area.xMax : area.yMax;
            if (spot < least + 110f * s || spot > most - 110f * s) spot -= 2f * p.side * room; // no room on that side
            if (flat) at.x = spot;
            else at.y = spot;
        }

        void ShowShout(float dt)
        {
            shoutAge += dt;
            if (words.Count > 0 && shoutAge > shoutFor)
            {
                Word w = words.Dequeue();
                shout.text = w.words;
                shout.color = w.color;
                shoutFor = w.seconds;
                shoutAge = 0f;
            }
            bool show = shoutAge < shoutFor;
            HordeUi.Show(shout, show);
            if (!show) return;
            float pop = shoutAge < 0.1f ? Mathf.Lerp(0.5f, 1.15f, shoutAge / 0.1f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((shoutAge - 0.1f) / 0.12f));
            shout.rectTransform.localScale = Vector3.one * (pop * (1f - 0.6f * Mathf.Clamp01((shoutAge - shoutFor + 0.18f) / 0.18f)));
        }
    }
}
