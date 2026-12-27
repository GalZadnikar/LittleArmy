using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Who has killed how many. A short list in the corner is always there, the best on top, your own row lit up; rows change places
    /// as the match goes on. A tap opens the whole board (kills, deaths, flags), and it opens by itself when the match is over.
    /// The numbers come from the GameManager.
    /// </summary>
    public class Leaderboard : MonoBehaviour
    {
        [System.Serializable]
        public class Row
        {
            public RectTransform root;
            public Image back;
            [Tooltip("Stripe in the color of the team.")]
            public Image stripe;
            public TMP_Text rank;
            public TMP_Text title;
            public TMP_Text kills;
            public TMP_Text deaths;
            public TMP_Text flags;

            [System.NonSerialized] public FighterScore shown;
            [System.NonSerialized] public int shownKills = -1, shownDeaths = -1, shownFlags = -1, shownRank = -1;
            [System.NonSerialized] public float punch, punchVel, y;
            [System.NonSerialized] public bool placed;
        }

        [Header("The short list")]
        public Row[] rows = new Row[0];
        [Tooltip("Dark plate behind the list; as high as the list is long.")]
        public RectTransform plate;
        public float rowHeight = 29f;
        public float headHeight = 30f;

        [Header("The whole board")]
        public CanvasGroup board;
        public TMP_Text boardTitle;
        public Row[] boardRows = new Row[0];
        public float boardRowHeight = 58f;
        [Tooltip("Flags only count where there are flags.")]
        public GameObject flagsHead;
        [Tooltip("KILLS, or whatever this mode counts.")]
        public TMP_Text[] pointHeads = new TMP_Text[0];

        public Color ownBack = new Color(1f, 0.78f, 0.2f, 0.34f);
        public Color otherBack = new Color(1f, 1f, 1f, 0.05f);

        bool open;
        readonly List<FighterScore> order = new List<FighterScore>();

        void Awake()
        {
            if (board != null)
            {
                board.alpha = 0f;
                board.blocksRaycasts = false;
                board.interactable = false;
            }
        }

        /// <summary>A tap on the list, or on the open board.</summary>
        public void Toggle()
        {
            open = !open;
        }

        void Update()
        {
            GameManager gm = GameManager.I;
            if (gm == null) return;
            float dt = Time.unscaledDeltaTime;
            gm.Ranking(order);
            int count = Mathf.Min(order.Count, rows.Length);
            // more fighters than rows: the last row is always the person playing if he is not among the first
            int own = order.FindIndex(s => s.who != null && s.who.isPlayer);
            for (int i = 0; i < rows.Length; i++) Hide(rows[i], i >= count);
            for (int i = 0; i < count; i++)
            {
                int place = i == count - 1 && own >= count ? own : i;
                Row r = RowOf(rows, count, order[place], i);
                Fill(r, order[place], place, headHeight + i * rowHeight, dt);
            }
            if (plate != null) plate.sizeDelta = new Vector2(plate.sizeDelta.x, headHeight + count * rowHeight + 8f);

            for (int i = 0; i < pointHeads.Length; i++)
            {
                string h = GameMode.I != null ? GameMode.I.PointsName : "KILLS";
                if (pointHeads[i] != null && pointHeads[i].text != h) pointHeads[i].text = h;
            }

            if (board == null) return;
            bool over = GameMode.I != null && GameMode.I.Over;
            bool show = open || over;
            board.alpha = Mathf.MoveTowards(board.alpha, show ? 1f : 0f, dt * (over ? 1.6f : 8f));
            if (board.blocksRaycasts != show) board.blocksRaycasts = board.interactable = show;
            if (board.alpha <= 0f) return;
            bool flags = CtfMatch.I != null;
            if (flagsHead != null && flagsHead.activeSelf != flags) flagsHead.SetActive(flags);
            if (boardTitle != null) boardTitle.text = over ? "FINAL SCORES" : "SCORES";
            int all = Mathf.Min(order.Count, boardRows.Length);
            // as high as the list is long
            RectTransform sheet = (RectTransform)board.transform;
            sheet.sizeDelta = new Vector2(sheet.sizeDelta.x, 94f + all * boardRowHeight);
            for (int i = 0; i < boardRows.Length; i++) Hide(boardRows[i], i >= all);
            for (int i = 0; i < all; i++)
            {
                // the same rule as in the short list: the person playing is always on it
                int place = i == all - 1 && own >= all ? own : i;
                Row r = RowOf(boardRows, all, order[place], i);
                Fill(r, order[place], place, i * boardRowHeight, dt);
                if (r.flags != null && r.flags.gameObject.activeSelf != flags) r.flags.gameObject.SetActive(flags);
            }
        }

        static void Hide(Row r, bool hide)
        {
            if (r == null || r.root == null || r.root.gameObject.activeSelf == !hide) return;
            r.root.gameObject.SetActive(!hide);
            r.placed = false;
            r.shown = null;
        }

        /// <summary>A fighter keeps his row, so it can be seen moving up; a fighter without one gets a free one.</summary>
        static Row RowOf(Row[] all, int count, FighterScore score, int wanted)
        {
            for (int i = 0; i < count; i++)
            {
                if (all[i].shown == score) return all[i];
            }
            for (int i = 0; i < count; i++)
            {
                if (all[i].shown == null) return Take(all[i], score);
            }
            return Take(all[wanted], score);
        }

        static Row Take(Row r, FighterScore score)
        {
            r.shown = score;
            r.shownKills = r.shownDeaths = r.shownFlags = r.shownRank = -1;
            r.placed = false;
            return r;
        }

        void Fill(Row r, FighterScore s, int place, float y, float dt)
        {
            if (r == null || r.root == null || s.who == null) return;
            bool me = s.who.isPlayer;
            if (r.title != null)
            {
                string n = me ? "YOU" : s.who.displayName;
                if (r.title.text != n) r.title.text = n;
                r.title.color = me ? Color.white : Color.Lerp(Hud.TeamColor(s.who.team), Color.white, 0.25f);
            }
            if (r.stripe != null) r.stripe.color = Hud.TeamColor(s.who.team);
            if (r.back != null) r.back.color = me ? ownBack : otherBack;
            if (r.rank != null && r.shownRank != place)
            {
                r.shownRank = place;
                r.rank.text = (place + 1).ToString();
            }
            int points = s.Points;
            if (r.shownKills != points)
            {
                if (r.shownKills >= 0) r.punchVel += 13f;
                r.shownKills = points;
                if (r.kills != null) r.kills.text = points.ToString();
            }
            if (r.deaths != null && r.shownDeaths != s.deaths)
            {
                r.shownDeaths = s.deaths;
                r.deaths.text = s.deaths.ToString();
            }
            if (r.flags != null && r.shownFlags != s.flags)
            {
                r.shownFlags = s.flags;
                r.flags.text = s.flags.ToString();
            }
            r.punch = MathUtil.Spring(r.punch, 0f, ref r.punchVel, 300f, 17f, dt);
            if (r.kills != null) r.kills.rectTransform.localScale = Vector3.one * (1f + r.punch * 0.16f);
            r.y = r.placed ? Mathf.Lerp(r.y, y, 1f - Mathf.Exp(-10f * dt)) : y;
            r.placed = true;
            r.root.anchoredPosition = new Vector2(r.root.anchoredPosition.x, -r.y);
        }
    }
}
