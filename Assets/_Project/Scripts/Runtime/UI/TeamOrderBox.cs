using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The text box under the map: it says what the team is doing. A tap opens a few big buttons (follow me, hold this spot, get
    /// their flag...), a tap on one of them gives the order; the team answers in speech bubbles. Closes by itself after a while.
    /// Desktop: T opens it, 1 to 6 pick. Hidden when he fights alone.
    /// </summary>
    public class TeamOrderBox : MonoBehaviour
    {
        [System.Serializable]
        public class Choice
        {
            public TeamOrder order;
            [Tooltip("On the button, and what he shouts.")]
            public string text = "FOLLOW ME";
            [Tooltip("What the text box says while the order stands.")]
            public string status = "TEAM FOLLOWS YOU";
            public GameObject root;
            public Image back;
            public TMP_Text label;
            [Tooltip("What the teammates answer, one of these.")]
            public string[] answers = new string[0];
        }

        public CanvasGroup box;
        public Image boxBack;
        public TMP_Text boxText;
        public CanvasGroup panel;
        public Choice[] choices = new Choice[0];
        [Tooltip("What the text box says without an order.")]
        public string idleText = "TELL YOUR TEAM";
        [Tooltip("Seconds the buttons stay open when nothing is picked.")]
        public float openFor = 7f;
        public Color idleColor = new Color(0.07f, 0.08f, 0.11f, 0.78f);
        public Color orderColor = new Color(0.12f, 0.42f, 0.78f, 0.92f);
        public Color choiceColor = new Color(0.17f, 0.2f, 0.27f, 0.97f);

        bool open;
        float closeAt;
        string shown;

        void Awake()
        {
            TeamOrders.Clear();
            Show(panel, 0f, false);
            Show(box, 0f, false);
        }

        static void Show(CanvasGroup g, float alpha, bool on)
        {
            if (g == null) return;
            g.alpha = alpha;
            if (g.blocksRaycasts != on) g.blocksRaycasts = g.interactable = on;
        }

        static bool HasMates()
        {
            GameManager gm = GameManager.I;
            if (gm == null || gm.player == null) return false;
            for (int i = 0; i < gm.bots.Length; i++)
            {
                if (gm.bots[i] != null && gm.bots[i].team == gm.player.team) return true;
            }
            return false;
        }

        public void Toggle()
        {
            open = !open;
            closeAt = Time.unscaledTime + openFor;
        }

        /// <summary>One of the buttons.</summary>
        public void Pick(int index)
        {
            if (index < 0 || index >= choices.Length || !Offered(choices[index])) return;
            Choice c = choices[index];
            open = false;
            GameManager gm = GameManager.I;
            if (gm == null || gm.player == null) return;
            TeamOrders.Give(c.order);
            Sfx.Play(SfxId.Pickup, gm.player.transform.position, 0.6f, 1.45f);
            if (WorldBars.I != null) WorldBars.I.Say(gm.player, TextOf(c) + "!", 1.6f);
            StopAllCoroutines();
            StartCoroutine(Answer(c));
        }

        IEnumerator Answer(Choice c)
        {
            GameManager gm = GameManager.I;
            int first = Random.Range(0, 8);
            yield return new WaitForSeconds(0.35f);
            for (int i = 0, n = 0; i < gm.bots.Length; i++)
            {
                Soldier s = gm.bots[i];
                if (s == null || s.team != gm.player.team || !s.IsAlive || c.answers.Length == 0) continue;
                if (WorldBars.I != null) WorldBars.I.Say(s, c.answers[(first + n++) % c.answers.Length], 1.8f);
                Sfx.Play(SfxId.Pickup, s.transform.position, 0.35f, Random.Range(1.6f, 1.8f));
                yield return new WaitForSeconds(Random.Range(0.2f, 0.4f));
            }
        }

        /// <summary>Is there anything behind this button right now?</summary>
        static bool Offered(Choice c)
        {
            if (c == null) return false;
            switch (c.order)
            {
                case TeamOrder.Defend: return CtfMatch.I != null;
                case TeamOrder.Vehicle: return VehicleMission.I != null && VehicleMission.I.CanBeOrdered;
                default: return true;
            }
        }

        static string TextOf(Choice c)
        {
            if (c.order == TeamOrder.Vehicle && VehicleMission.I != null) return "TAKE THE " + VehicleMission.I.Name;
            if (c.order == TeamOrder.Attack && CtfMatch.I == null) return "ATTACK";
            return c.text;
        }

        void Update()
        {
            GameManager gm = GameManager.I;
            float dt = Time.unscaledDeltaTime;
            bool there = HasMates() && !(GameMode.I != null && GameMode.I.Over);
            if (!there) open = false;
            if (box != null) Show(box, Mathf.MoveTowards(box.alpha, there ? 1f : 0f, dt * 6f), there);

            Keyboard kb = Keyboard.current;
            if (kb != null && there)
            {
                if (kb.tKey.wasPressedThisFrame) Toggle();
                for (int i = 0; open && i < choices.Length && i < 9; i++)
                {
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) Pick(i);
                }
            }
            if (open && Time.unscaledTime > closeAt) open = false;
            if (panel != null) Show(panel, Mathf.MoveTowards(panel.alpha, open ? 1f : 0f, dt * 9f), open);

            string text = idleText;
            for (int i = 0; i < choices.Length; i++)
            {
                Choice c = choices[i];
                bool now = c.order == TeamOrders.Current && c.order != TeamOrder.Free;
                if (now) text = c.order == TeamOrder.Vehicle && VehicleMission.I != null ? "TEAM GOES FOR THE " + VehicleMission.I.Name : c.status;
                if (!open) continue;
                bool offered = Offered(c);
                if (c.root != null && c.root.activeSelf != offered) c.root.SetActive(offered);
                if (!offered) continue;
                if (c.label != null)
                {
                    string t = TextOf(c);
                    if (c.label.text != t) c.label.text = t;
                }
                if (c.back != null) c.back.color = now ? orderColor : choiceColor;
            }
            if (boxText != null && shown != text)
            {
                shown = text;
                boxText.text = text;
            }
            if (boxBack != null) boxBack.color = Color.Lerp(boxBack.color, open || TeamOrders.Current != TeamOrder.Free ? orderColor : idleColor, dt * 10f);
        }
    }
}
