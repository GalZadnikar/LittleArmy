using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>One of the two gun cards at the bottom of the screen.</summary>
    [System.Serializable]
    public class WeaponSlotUi
    {
        public RectTransform root;
        public CanvasGroup group;
        [Tooltip("The card itself; tinted when it is the gun in the hands.")]
        public Image back;
        [Tooltip("Bright outline of the gun in the hands.")]
        public Image frame;
        [Tooltip("Stripe in the gun's tier color.")]
        public Image tier;
        public Image icon;
        public TMP_Text title;
        [Tooltip("Attacks left in a found gun.")]
        public TMP_Text count;
        [Tooltip("Shown instead of the number for the gun that never runs dry (only when the others can).")]
        public GameObject infinity;
        [Tooltip("Where the picture sits next to a count...")]
        public Vector4 iconCounted = new Vector4(6f, -3f, 122f, 61f);
        [Tooltip("...and with nothing to count: x, y, width, height.")]
        public Vector4 iconAlone = new Vector4(16f, -3f, 164f, 66f);
        [Tooltip("Shown on the gun on the back: tap to take it.")]
        public GameObject swapHint;
        public GameObject[] pips = new GameObject[0];
        public RectTransform[] pipFills = new RectTransform[0];
        public Image[] pipImages = new Image[0];

        [System.NonSerialized] public WeaponDefinition shown;
        [System.NonSerialized] public int shownCount = -99;
        [System.NonSerialized] public int shownRule = -1;
        [System.NonSerialized] public bool shownEmpty;
        [System.NonSerialized] public float punch, punchVel, lift;
    }

    /// <summary>
    /// Screen HUD: player health, the two guns and their ammo, the context action button, toasts, the kill line,
    /// who killed whom, and the hurt flash.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        public static Hud I { get; private set; }

        [Header("Health")]
        public RectTransform hpFill;
        public RectTransform hpGhost;
        public Image hpFillImage;
        public TMP_Text hpText;
        public TMP_Text nameText;

        [Header("Weapon (old pill at the top left; empty since the gun cards took over)")]
        public TMP_Text weaponName;
        public Image weaponTier;
        public GameObject[] ammoPips;
        public RectTransform[] ammoFills;

        [Header("Gun cards (bottom center): left = your own gun, right = the gun you found")]
        public WeaponSlotUi[] slots = new WeaponSlotUi[0];
        public Color slotActive = new Color(0.16f, 0.18f, 0.24f, 0.96f);
        public Color slotIdle = new Color(0.07f, 0.08f, 0.11f, 0.72f);
        public Color slotFrame = new Color(1f, 0.82f, 0.25f, 1f);
        public Color pipColor = new Color(1f, 0.62f, 0.15f, 1f);
        public Color pipLoading = new Color(0.62f, 0.56f, 0.5f, 1f);

        [Header("Kills")]
        [Tooltip("Line under the big messages: ELIMINATED + who, DOUBLE KILL...")]
        public CanvasGroup killGroup;
        public TMP_Text killTitle;
        public TMP_Text killName;
        [Tooltip("Who killed whom, newest on top.")]
        public TMP_Text[] feedLines = new TMP_Text[0];
        public float feedTime = 5f;

        [Header("Action button")]
        public CanvasGroup actionGroup;
        public RectTransform actionRect;
        public TMP_Text actionLabel;

        [Header("Fire stick")]
        public Image fireKnob;
        public Image fireRing;
        [Tooltip("Crosshair on the knob; hidden while a number is shown.")]
        public Graphic fireIcon;
        [Tooltip("Number on the knob: rounds left in the magazine, or the seconds until an empty gun can fire again.")]
        public TMP_Text fireCountdown;

        [Header("Bomb button (hidden when the scene has no bomb)")]
        public CanvasGroup superGroup;
        public RectTransform superRect;
        public Image superFill;
        public Image superBack;
        [Tooltip("What is thrown: its picture and its name.")]
        public Image superIcon;
        public TMP_Text superLabel;
        [Tooltip("Seconds until the next one, over the picture.")]
        public TMP_Text superCount;
        public Sprite grenadeIcon;
        public Sprite bombIcon;
        public Color superReady = new Color(1f, 0.45f, 0.15f, 1f);
        public Color superCharging = new Color(0.3f, 0.32f, 0.38f, 1f);

        [Header("Downed (only with the revive option on)")]
        public CanvasGroup downedGroup;
        public TMP_Text downedTitle;
        public TMP_Text downedStatus;
        [Tooltip("Runs down while bleeding out, fills up while a teammate revives.")]
        public Image downedBar;
        public Color downedBleed = new Color(1f, 0.42f, 0.3f, 1f);
        public Color downedHelp = new Color(0.45f, 0.95f, 0.5f, 1f);

        [Header("Game mode panel (top center; hidden when a mode shows nothing)")]
        public GameObject modePanel;
        public TMP_Text modeTitle;
        public TMP_Text modeStatus;
        public Color fireReady = new Color(1f, 0.36f, 0.3f, 1f);
        public Color fireEmpty = new Color(0.5f, 0.5f, 0.55f, 1f);

        [Header("Messages")]
        public TMP_Text toast;
        public CanvasGroup toastGroup;
        public TMP_Text killsText;
        public Image hurtVignette;
        public CanvasGroup hintGroup;
        public TMP_Text hintText;

        [Header("Capture the flag (hidden when the scene has no match)")]
        public GameObject ctfPanel;
        public TMP_Text ctfBlueScore;
        public TMP_Text ctfRedScore;
        public TMP_Text ctfStatus;
        [Tooltip("The two flag icons next to the score: they blink while that flag is away from home.")]
        public Image ctfBlueFlag;
        public Image ctfRedFlag;
        [Tooltip("Marker that points at what to go for: the enemy flag, or home when you carry it.")]
        public RectTransform goalMarker;
        public RectTransform goalPointer;
        public TMP_Text goalText;
        public Image goalImage;
        [Header("Vehicle mission")]
        [Tooltip("Marker that points at the tank or helicopter that can be claimed.")]
        public RectTransform missionMarker;
        public RectTransform missionPointer;
        public TMP_Text missionText;
        public Image missionImage;
        public Image missionIcon;
        public Sprite tankIcon;
        public Sprite helicopterIcon;

        [Header("Our own flag")]
        [Tooltip("Marker that points at our own flag when it is not at home.")]
        public RectTransform ownMarker;
        public RectTransform ownPointer;
        public TMP_Text ownText;

        public Color hpColor = new Color(0.35f, 0.9f, 0.4f);
        public Color hpLowColor = new Color(1f, 0.35f, 0.3f);
        public Color tankColor = new Color(0.35f, 0.7f, 1f);

        PlayerController player;
        int shownDowned = -2;
        float ghost = 1f;
        float toastTime = 99f;
        float hurt;
        float actionShown;
        string lastPrompt;
        WeaponDefinition shownWeapon;
        string shownName;
        float weaponPunch, weaponPunchVel;
        float hpPunch, hpPunchVel;
        float lastHp = -1f;
        int shownKills = -1;
        int shownReserve = -99;
        int shownRounds = -1;
        string modeTitleText = "", modeStatusText = "";
        bool modeDirty = true;
        float superPunch, superPunchVel;
        bool superWasReady;
        WeaponDefinition shownSuper;
        int shownSuperWait = -1;
        int shownBlue = -1, shownRed = -1;
        string shownStatus;
        Camera cam;
        RectTransform canvasRect;
        float scorePunch, scorePunchVel;
        float killTime = 99f;
        float killsPunch, killsPunchVel;
        readonly float[] feedAge = new float[8];
        int handsSlot;
        static readonly Color TeamBlue = new Color(0.45f, 0.78f, 1f), TeamRed = new Color(1f, 0.42f, 0.36f);

        /// <summary>The color a fighter's name is written in: blue for the player's side, red for the others.</summary>
        public static Color TeamColor(int team)
        {
            Soldier player = GameManager.I != null ? GameManager.I.player : null;
            int mine = player != null ? player.team : Teams.Player;
            return team == mine ? TeamBlue : TeamRed;
        }

        void Awake()
        {
            I = this;
            if (toastGroup != null) toastGroup.alpha = 0f;
            if (hurtVignette != null) hurtVignette.color = new Color(1f, 0.1f, 0.05f, 0f);
            if (actionGroup != null) actionGroup.alpha = 0f;
            if (killGroup != null) killGroup.alpha = 0f;
            for (int i = 0; i < feedAge.Length; i++) feedAge[i] = 99f;
            for (int i = 0; i < feedLines.Length; i++)
            {
                if (feedLines[i] != null) feedLines[i].text = "";
            }
        }

        // ------------------------------------------------------------------ kills

        /// <summary>The person playing killed somebody: a line of its own, so it never wipes out a flag message.</summary>
        public void Kill(string victim, int streak)
        {
            if (killTitle == null) return;
            killTitle.text = streak >= 4 ? "RAMPAGE!" : streak == 3 ? "TRIPLE KILL!" : streak == 2 ? "DOUBLE KILL!" : "ELIMINATED";
            killTitle.color = streak >= 2 ? new Color(1f, 0.55f, 0.2f) : new Color(1f, 0.85f, 0.3f);
            if (killName != null) killName.text = victim;
            killTime = 0f;
            killsPunchVel += 12f;
        }

        /// <summary>One line of the "who killed whom" list.</summary>
        public void Feed(string killer, int killerTeam, string victim, int victimTeam, string how)
        {
            if (feedLines.Length == 0) return;
            for (int i = feedLines.Length - 1; i > 0; i--)
            {
                if (feedLines[i] == null || feedLines[i - 1] == null) continue;
                feedLines[i].text = feedLines[i - 1].text;
                feedAge[i] = feedAge[i - 1];
            }
            if (feedLines[0] == null) return;
            string a = "<color=#" + ColorUtility.ToHtmlStringRGB(TeamColor(killerTeam)) + ">" + killer + "</color>";
            string b = "<color=#" + ColorUtility.ToHtmlStringRGB(TeamColor(victimTeam)) + ">" + victim + "</color>";
            feedLines[0].text = string.IsNullOrEmpty(killer) ? b + "  <size=80%><color=#FFFFFFB0>DIED</color></size>"
                : a + "  <size=80%><color=#FFFFFFB0>" + (string.IsNullOrEmpty(how) ? ">" : how) + "</color></size>  " + b;
            feedAge[0] = 0f;
        }

        /// <summary>A tap on a gun card: the one that is not in the hands is taken.</summary>
        public void TapSlot(int index)
        {
            if (index == handsSlot || GameInput.I == null) return;
            GameInput.I.PressSwap();
        }

        public void Toast(string message, Color color)
        {
            if (toast == null) return;
            toast.text = message;
            toast.color = color;
            toastTime = 0f;
        }

        /// <summary>Text of the game mode panel (score, timer, what to do). Empty title hides the panel.</summary>
        public void SetMode(string title, string status)
        {
            if (title == modeTitleText && status == modeStatusText) return;
            modeTitleText = title ?? "";
            modeStatusText = status ?? "";
            modeDirty = true;
        }

        public void HurtFlash(float amount)
        {
            hurt = Mathf.Clamp01(Mathf.Max(hurt, 0.25f + amount * 0.6f));
        }

        // ------------------------------------------------------------------ capture the flag

        void UpdateCtf(Soldier soldier, float dt)
        {
            CtfMatch match = CtfMatch.I;
            bool on = match != null;
            if (ctfPanel != null && ctfPanel.activeSelf != on) ctfPanel.SetActive(on);
            if (!on)
            {
                RoyaleMatch royale = RoyaleMatch.I;
                bool lost = royale != null && !royale.Over && soldier.IsAlive && MathUtil.Flat(soldier.transform.position - royale.NextCenter).magnitude > royale.NextRadius
                    && (royale.Moving || royale.Left < 20f || royale.Outside(soldier.transform.position) > 0f);
                if (lost)
                {
                    // the nearest place inside the next circle
                    Vector3 to = MathUtil.Flat(royale.NextCenter - soldier.transform.position);
                    Vector3 safe = soldier.transform.position + to.normalized * (to.magnitude - royale.NextRadius * 0.85f);
                    PlaceMarker(goalMarker, goalPointer, goalText, safe + Vector3.up * 1.5f, "SAFE", soldier.transform.position, true);
                    if (goalImage != null) goalImage.color = new Color(0.6f, 0.4f, 1f);
                }
                else if (goalMarker != null && goalMarker.gameObject.activeSelf) goalMarker.gameObject.SetActive(false);
                if (ownMarker != null && ownMarker.gameObject.activeSelf) ownMarker.gameObject.SetActive(false);
                return;
            }

            int blue = match.Score[Teams.Player], red = match.Score[Teams.Enemy];
            if (blue != shownBlue || red != shownRed)
            {
                if (shownBlue >= 0) scorePunchVel += 10f;
                shownBlue = blue;
                shownRed = red;
                if (ctfBlueScore != null) ctfBlueScore.text = blue.ToString();
                if (ctfRedScore != null) ctfRedScore.text = red.ToString();
            }
            scorePunch = MathUtil.Spring(scorePunch, 0f, ref scorePunchVel, 300f, 18f, dt);
            if (ctfPanel != null) ctfPanel.transform.localScale = Vector3.one * (1f + scorePunch * 0.08f);

            Flag theirs = match.EnemyFlagOf(soldier.team), ours = match.FlagOf(soldier.team);
            if (theirs == null || ours == null) return;

            string status;
            if (match.Over) status = "";
            else if (soldier.CarryingFlag) status = "TAKE IT HOME!";
            else if (ours.Current == Flag.State.Carried) status = "STOP THE THIEF!";
            else if (ours.Current == Flag.State.Dropped) status = "TOUCH OUR FLAG TO RETURN IT";
            else if (theirs.Current == Flag.State.Carried) status = "COVER THE CARRIER";
            else status = match.Knows(soldier.team) ? "GRAB THE RED FLAG" : "FIND THE RED FLAG";
            if (status != shownStatus)
            {
                shownStatus = status;
                if (ctfStatus != null) ctfStatus.text = status;
            }

            // the flag icons next to the score: steady at home, blinking while carried, dim while it lies on the ground
            Blink(ctfBlueFlag, match.FlagOf(Teams.Player));
            Blink(ctfRedFlag, match.FlagOf(Teams.Enemy));

            // what to go for
            bool alive = soldier.health.IsAlive && !match.Over;
            Vector3 goal = soldier.CarryingFlag ? match.BasePosition(soldier.team) : theirs.transform.position;
            string goalLabel = soldier.CarryingFlag ? "HOME" : "FLAG";
            // their flag has no marker until somebody of the team has seen where it stands
            PlaceMarker(goalMarker, goalPointer, goalText, goal + Vector3.up * 2.6f, goalLabel, soldier.transform.position, alive && (soldier.CarryingFlag || match.Knows(soldier.team)));
            if (goalImage != null) goalImage.color = soldier.CarryingFlag ? new Color(0.35f, 0.7f, 1f) : new Color(1f, 0.35f, 0.3f);

            // our flag, when it is not safe at home
            bool ownAway = ours.Current != Flag.State.Home;
            string ownLabel = ours.Current == Flag.State.Carried ? "THIEF" : "OUR FLAG " + Mathf.CeilToInt(ours.ReturnIn);
            PlaceMarker(ownMarker, ownPointer, ownText, ours.transform.position + Vector3.up * 2.6f, ownLabel, soldier.transform.position, alive && ownAway);
        }

        /// <summary>Where the tank or the helicopter is, whose it is becoming and how far they are.</summary>
        void UpdateMission(Soldier soldier)
        {
            VehicleMission m = VehicleMission.I;
            bool show = m != null && m.Active && soldier.CanAct && (GameMode.I == null || !GameMode.I.Over);
            if (missionMarker == null) return;
            if (!show)
            {
                if (missionMarker.gameObject.activeSelf) missionMarker.gameObject.SetActive(false);
                return;
            }
            string label = m.Name;
            Color c = VehicleMission.TeamColor(Teams.Neutral);
            if (m.Now == VehicleMission.Phase.Open)
            {
                bool mine = m.ClaimTeam == soldier.team;
                int percent = Mathf.FloorToInt(m.Progress * 100f);
                if (m.Contested) label = "FIGHT FOR THE " + m.Name;
                else if (m.ClaimTeam != Teams.Neutral && percent > 0) label = (mine ? "YOURS " : "THEIRS ") + percent + "%";
                c = VehicleMission.TeamColor(m.ClaimTeam);
                if (m.Claiming && !mine) c = Color.Lerp(c, Color.white, 0.35f + 0.35f * Mathf.Sin(Time.unscaledTime * 12f));
            }
            else if (m.Now == VehicleMission.Phase.Claimed && m.Current != null) c = VehicleMission.TeamColor(m.Current.OwnerTeam);
            PlaceMarker(missionMarker, missionPointer, missionText, m.Spot + Vector3.up * 4.2f, label, soldier.transform.position, true, m.radius + 1f);
            if (missionImage != null) missionImage.color = c;
            Sprite picture = m.Flies ? helicopterIcon : tankIcon;
            if (missionIcon != null && picture != null && missionIcon.sprite != picture) missionIcon.sprite = picture;
        }

        static void Blink(Image icon, Flag flag)
        {
            if (icon == null || flag == null) return;
            Color c = icon.color;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
            c.a = flag.Current == Flag.State.Home ? 1f : flag.Current == Flag.State.Carried ? Mathf.Lerp(0.25f, 1f, pulse) : 0.4f;
            icon.color = c;
            icon.rectTransform.localScale = new Vector3(Mathf.Sign(icon.rectTransform.localScale.x) * (flag.Current == Flag.State.Carried ? 1f + pulse * 0.15f : 1f), flag.Current == Flag.State.Carried ? 1f + pulse * 0.15f : 1f, 1f);
        }

        // ------------------------------------------------------------------ gun cards

        /// <summary>
        /// The two guns he carries. His own gun (it never runs dry) has the left card, the found gun the right one,
        /// so each stays where the thumb expects it; the one in the hands is lit and a little bigger.
        /// </summary>
        void UpdateSlots(Soldier soldier, Vehicle vehicle, float dt)
        {
            if (slots == null || slots.Length < 2) return;
            // in a tank or a helicopter the left card is the vehicle's gun and there is no second one
            bool riding = vehicle != null && vehicle.holder != null;
            WeaponHolder h = riding ? vehicle.holder : soldier.holder;
            bool show = (riding || !soldier.InVehicle) && soldier.health.IsAlive && !soldier.Downed && h.weapon != null;
            bool handsLeft = riding || h.Unlimited || (!h.HasOther && h.HoldingConsumable);
            handsSlot = handsLeft ? 0 : 1;
            for (int i = 0; i < 2; i++)
            {
                WeaponSlotUi s = slots[i];
                if (s == null || s.root == null) continue;
                bool hands = i == handsSlot;
                WeaponDefinition w = hands ? h.weapon : (riding ? null : h.OtherWeapon);
                bool empty = w == null;
                // (gun race: there is only ever one gun)
                bool visible = show && (hands || (!riding && soldier.holder.twoGuns));
                if (s.group != null)
                {
                    s.group.alpha = Mathf.MoveTowards(s.group.alpha, visible ? 1f : 0f, dt * 8f);
                    // a card that is not shown must not swallow taps
                    if (s.group.blocksRaycasts != visible) s.group.blocksRaycasts = visible;
                }
                // guns that never run dry have no number, and then the picture has the whole card
                bool counted = WeaponRules.limitedAmmo;
                if (s.shownRule != (counted ? 1 : 0))
                {
                    s.shownRule = counted ? 1 : 0;
                    s.shownCount = -99;
                    if (s.icon != null)
                    {
                        Vector4 at = counted ? s.iconCounted : s.iconAlone;
                        s.icon.rectTransform.anchoredPosition = new Vector2(at.x, at.y);
                        s.icon.rectTransform.sizeDelta = new Vector2(at.z, at.w);
                    }
                }
                int count = empty ? -2 : !counted ? -1 : (hands ? h.Reserve : h.OtherReserve);
                if (w != s.shown || empty != s.shownEmpty)
                {
                    if (w != s.shown && !empty) s.punchVel += 9f;
                    s.shown = w;
                    s.shownEmpty = empty;
                    s.shownCount = -99;
                    if (s.title != null) s.title.text = empty ? (i == 0 ? "" : "FIND A GUN") : w.displayName.ToUpperInvariant();
                    if (s.icon != null)
                    {
                        s.icon.enabled = !empty && w.icon != null;
                        if (!empty && w.icon != null) s.icon.sprite = w.icon;
                    }
                    if (s.tier != null) s.tier.color = empty ? new Color(1f, 1f, 1f, 0.12f) : w.tierColor;
                }
                if (count != s.shownCount)
                {
                    if (s.shownCount > -2 && count > s.shownCount) s.punchVel += 6f;
                    s.shownCount = count;
                    if (s.count != null) s.count.text = empty || count < 0 ? "" : count.ToString();
                    if (s.infinity != null) s.infinity.SetActive(counted && !empty && count < 0);
                }
                if (s.count != null && !empty) s.count.color = count >= 0 && w.reserveShots > 1 && count <= Mathf.Max(1, w.reserveShots / 4) ? new Color(1f, 0.5f, 0.4f) : Color.white;

                int bars = empty ? 0 : (hands ? h.MaxBars : h.OtherMaxBars);
                for (int p = 0; p < s.pips.Length; p++)
                {
                    bool on = p < bars;
                    if (s.pips[p] != null && s.pips[p].activeSelf != on) s.pips[p].SetActive(on);
                    if (!on) continue;
                    float fill = hands ? h.BarFill(p) : h.OtherBarFill(p);
                    if (p < s.pipFills.Length && s.pipFills[p] != null) SetFill(s.pipFills[p], fill);
                    if (p < s.pipImages.Length && s.pipImages[p] != null) s.pipImages[p].color = fill >= 0.999f ? pipColor : pipLoading;
                }

                // the gun in the hands: lit, bigger, a little higher
                s.lift = Mathf.MoveTowards(s.lift, hands && !empty ? 1f : 0f, dt * 9f);
                s.punch = MathUtil.Spring(s.punch, 0f, ref s.punchVel, 300f, 18f, dt);
                if (s.back != null) s.back.color = Color.Lerp(slotIdle, slotActive, s.lift);
                if (s.frame != null)
                {
                    Color fc = slotFrame;
                    fc.a = s.lift;
                    s.frame.color = fc;
                }
                if (s.icon != null) s.icon.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.55f, 1f, s.lift));
                if (s.title != null) s.title.color = new Color(1f, 1f, 1f, empty ? 0.45f : Mathf.Lerp(0.7f, 1f, s.lift));
                if (s.swapHint != null)
                {
                    bool hint = !hands && !empty;
                    if (s.swapHint.activeSelf != hint) s.swapHint.SetActive(hint);
                }
                s.root.localScale = Vector3.one * (Mathf.Lerp(0.9f, 1.04f, s.lift) + s.punch * 0.07f);
            }
        }

        /// <summary>Put a marker over a world point, or pin it to the screen edge with its pointer aimed at the point.</summary>
        void PlaceMarker(RectTransform marker, RectTransform pointer, TMP_Text text, Vector3 world, string label, Vector3 from, bool show, float near = 0f)
        {
            if (marker == null) return;
            if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
            if (!show) return;
            if (cam == null) cam = Camera.main;
            if (canvasRect == null) canvasRect = (RectTransform)marker.parent;
            if (cam == null) return;

            Vector3 sp = cam.WorldToScreenPoint(world);
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 p = new Vector2(sp.x, sp.y);
            if (sp.z < 0f) p = center - (p - center); // behind the camera: mirror
            // stay clear of the map and the move stick on the left, of the score at the top and of the buttons on the right
            float sx = Screen.width, sy = Screen.height;
            Vector2 lo = new Vector2(sx * 0.21f, sy * 0.17f), hi = new Vector2(sx * 0.74f, sy * 0.78f);
            Vector2 offset = p - center;
            bool off = sp.z < 0f || p.x < lo.x || p.x > hi.x || p.y < lo.y || p.y > hi.y;
            if (off)
            {
                float kx = Mathf.Abs(offset.x) > 1f ? (offset.x > 0f ? hi.x - center.x : center.x - lo.x) / Mathf.Abs(offset.x) : 1000f;
                float ky = Mathf.Abs(offset.y) > 1f ? (offset.y > 0f ? hi.y - center.y : center.y - lo.y) / Mathf.Abs(offset.y) : 1000f;
                p = center + offset * Mathf.Min(1f, Mathf.Min(kx, ky));
            }
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, p, null, out local);
            marker.anchoredPosition = local;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.05f;
            marker.localScale = Vector3.one * pulse;
            if (pointer != null)
            {
                // on screen the pointer hangs under the marker, off screen it aims at the target
                float angle = off ? Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg : -90f;
                pointer.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
            if (text != null)
            {
                // there already: the distance would only be in the way
                int meters = Mathf.RoundToInt(Vector3.Distance(MathUtil.Flat(world), MathUtil.Flat(from)));
                text.text = meters > near ? label + "  " + meters + "m" : label;
            }
        }

        static void SetFill(RectTransform r, float v)
        {
            if (r != null) r.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (player == null) return;

            Soldier soldier = player.Soldier;
            Vehicle tank = player.Vehicle;
            Health health = tank != null ? tank.health : soldier.health;
            WeaponHolder holder = tank != null ? tank.holder : soldier.holder;

            // ---- health
            float v = health.Normalized;
            if (lastHp >= 0f && v < lastHp - 0.001f) hpPunchVel += 6f;
            lastHp = v;
            SetFill(hpFill, v);
            if (ghost < v) ghost = v;
            else ghost = Mathf.MoveTowards(ghost, v, dt * 0.6f);
            SetFill(hpGhost, ghost);
            if (hpFillImage != null) hpFillImage.color = tank != null ? tankColor : Color.Lerp(hpLowColor, hpColor, Mathf.Clamp01((v - 0.15f) / 0.35f));
            if (hpText != null) hpText.text = Mathf.CeilToInt(health.Current) + " / " + Mathf.RoundToInt(health.maxHealth);
            if (nameText != null)
            {
                // on foot: who you are = your class
                string shown = tank != null ? tank.displayName : (soldier.soldierClass != null ? soldier.soldierClass.displayName.ToUpperInvariant() : soldier.displayName);
                if (shown != shownName)
                {
                    shownName = shown;
                    nameText.text = shown;
                }
            }
            hpPunch = MathUtil.Spring(hpPunch, 0f, ref hpPunchVel, 320f, 20f, dt);
            if (hpFill != null && hpFill.parent != null) hpFill.parent.localScale = Vector3.one * (1f + hpPunch * 0.05f);

            UpdateSlots(soldier, tank, dt);

            // ---- weapon
            WeaponDefinition w = holder.weapon;
            int left = holder.RunsDry ? holder.Reserve : -1;
            if (w != shownWeapon || left != shownReserve)
            {
                if (w != shownWeapon) weaponPunchVel += 9f;
                else if (left > shownReserve) weaponPunchVel += 5f;
                shownWeapon = w;
                shownReserve = left;
                // guns with limited ammo show how many attacks are left
                if (weaponName != null) weaponName.text = w != null ? w.displayName.ToUpperInvariant() + (left >= 0 ? "  x" + left : "") : "";
                if (weaponTier != null) weaponTier.color = w != null ? w.tierColor : Color.gray;
            }
            weaponPunch = MathUtil.Spring(weaponPunch, 0f, ref weaponPunchVel, 300f, 18f, dt);
            if (weaponTier != null) weaponTier.rectTransform.localScale = Vector3.one * (1f + weaponPunch * 0.08f);

            if (ammoPips != null && w != null)
            {
                for (int i = 0; i < ammoPips.Length; i++)
                {
                    bool on = i < holder.MaxBars;
                    if (ammoPips[i].activeSelf != on) ammoPips[i].SetActive(on);
                    if (on && ammoFills != null && i < ammoFills.Length) SetFill(ammoFills[i], holder.BarFill(i));
                }
            }
            bool ready = holder.HasAmmo;
            if (fireKnob != null) fireKnob.color = Color.Lerp(fireKnob.color, ready ? fireReady : fireEmpty, dt * 14f);
            bool magazine = holder.UsesMagazine;
            if (fireRing != null && w != null)
            {
                if (magazine) fireRing.fillAmount = holder.Reloading ? holder.ReloadProgress : holder.Rounds / (float)Mathf.Max(1, holder.MagazineMax);
                else fireRing.fillAmount = holder.Ammo >= holder.MaxBars ? 1f : (holder.Ammo + holder.ReloadProgress) / Mathf.Max(1, holder.MaxBars);
            }
            // empty gun: count the reload down on the knob. A magazine: how many rounds are left in it
            bool counting = w != null && !ready && holder.Reserve != 0;
            bool number = counting || magazine;
            if (fireCountdown != null)
            {
                if (fireCountdown.gameObject.activeSelf != number) fireCountdown.gameObject.SetActive(number);
                if (counting)
                {
                    shownRounds = -1;
                    fireCountdown.text = holder.ReloadRemaining.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (magazine && shownRounds != holder.Rounds)
                {
                    shownRounds = holder.Rounds;
                    fireCountdown.text = shownRounds.ToString();
                }
                else if (!number) shownRounds = -1;
            }
            if (fireIcon != null && fireIcon.enabled == number) fireIcon.enabled = !number;

            // ---- bomb button
            if (superGroup != null)
            {
                bool has = soldier.HasSuper && tank == null && !soldier.Downed;
                superGroup.alpha = Mathf.MoveTowards(superGroup.alpha, has ? 1f : 0f, dt * 8f);
                superGroup.blocksRaycasts = has;
                superGroup.interactable = has;
                if (has)
                {
                    bool charged = soldier.SuperCharge >= 1f;
                    if (charged && !superWasReady) superPunchVel += 10f;
                    superWasReady = charged;
                    WeaponDefinition thrown = soldier.SuperWeapon;
                    if (thrown != shownSuper)
                    {
                        shownSuper = thrown;
                        bool grenade = thrown != null && thrown.fuseTime > 0f;
                        if (superIcon != null) superIcon.sprite = grenade && grenadeIcon != null ? grenadeIcon : bombIcon;
                        if (superLabel != null) superLabel.text = thrown != null ? thrown.displayName.ToUpperInvariant() : "";
                    }
                    int wait = charged ? 0 : Mathf.CeilToInt(soldier.SuperWait);
                    if (wait != shownSuperWait)
                    {
                        shownSuperWait = wait;
                        if (superCount != null) superCount.text = wait > 0 ? wait.ToString() : "";
                        if (superIcon != null) superIcon.color = new Color(1f, 1f, 1f, wait > 0 ? 0.3f : 0.95f);
                    }
                    if (superFill != null) superFill.fillAmount = soldier.SuperCharge;
                    if (superBack != null) superBack.color = Color.Lerp(superBack.color, charged ? superReady : superCharging, dt * 12f);
                    superPunch = MathUtil.Spring(superPunch, 0f, ref superPunchVel, 300f, 16f, dt);
                    float pulse = charged ? 1f + Mathf.Sin(Time.unscaledTime * 7f) * 0.05f : 0.9f;
                    if (superRect != null) superRect.localScale = Vector3.one * (pulse + superPunch * 0.08f);
                }
            }

            // ---- downed: what is happening and the way out
            if (downedGroup != null)
            {
                bool down = tank == null && soldier.Downed;
                downedGroup.alpha = Mathf.MoveTowards(downedGroup.alpha, down ? 1f : 0f, dt * 8f);
                downedGroup.blocksRaycasts = down;
                downedGroup.interactable = down;
                if (down)
                {
                    bool helped = soldier.ReviveProgress > 0.01f;
                    int secs = Mathf.CeilToInt(soldier.BleedLeft);
                    int state = helped ? -1 : secs;
                    if (state != shownDowned)
                    {
                        shownDowned = state;
                        if (downedStatus != null) downedStatus.text = helped ? "A TEAMMATE IS GETTING YOU UP" : "CRAWL TO A TEAMMATE   " + secs + "s";
                    }
                    if (downedBar != null)
                    {
                        downedBar.fillAmount = helped ? soldier.ReviveProgress : Mathf.Clamp01(soldier.BleedLeft / Mathf.Max(0.1f, ReviveRules.bleedOut));
                        downedBar.color = helped ? downedHelp : downedBleed;
                    }
                }
                else shownDowned = -2;
            }

            // ---- game mode panel
            if (modeDirty)
            {
                modeDirty = false;
                bool showMode = modeTitleText.Length > 0 || modeStatusText.Length > 0;
                if (modePanel != null && modePanel.activeSelf != showMode) modePanel.SetActive(showMode);
                if (modeTitle != null) modeTitle.text = modeTitleText;
                if (modeStatus != null) modeStatus.text = modeStatusText;
            }

            // ---- action button
            IInteractable it = soldier.health.IsAlive ? player.CurrentInteractable : null;
            bool show = it != null;
            actionShown = Mathf.MoveTowards(actionShown, show ? 1f : 0f, dt * 8f);
            if (actionGroup != null)
            {
                actionGroup.alpha = actionShown;
                actionGroup.blocksRaycasts = show;
                actionGroup.interactable = show;
            }
            if (show)
            {
                string prompt = it.Prompt;
                if (prompt != lastPrompt)
                {
                    lastPrompt = prompt;
                    if (actionLabel != null) actionLabel.text = prompt;
                }
            }
            if (actionRect != null)
            {
                float pulse = show ? 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.04f : 1f;
                actionRect.localScale = Vector3.one * (Mathf.Lerp(0.6f, 1f, actionShown) * pulse);
            }

            // ---- toast
            if (toastGroup != null)
            {
                // the kill line and a toast share the middle of the screen: the kill line goes first.
                // A toast that was already up makes room; one that arrives during the kill line waits for it.
                bool killLine = killGroup != null && killTime < 1.5f;
                if (killLine && toastTime > 0.3f) toastTime = 99f;
                if (!killLine) toastTime += dt;
                float a = killLine ? 0f : toastTime < 1.5f ? 1f : Mathf.Clamp01(1f - (toastTime - 1.5f) / 0.4f);
                toastGroup.alpha = a;
                float pop = toastTime < 0.1f ? Mathf.Lerp(1.6f, 0.95f, toastTime / 0.1f) : Mathf.Lerp(0.95f, 1f, Mathf.Clamp01((toastTime - 0.1f) / 0.1f));
                toastGroup.transform.localScale = Vector3.one * pop;
            }

            // ---- kills
            if (killsText != null && GameManager.I != null && GameManager.I.Kills != shownKills)
            {
                shownKills = GameManager.I.Kills;
                killsText.text = shownKills.ToString();
            }
            killsPunch = MathUtil.Spring(killsPunch, 0f, ref killsPunchVel, 300f, 16f, dt);
            if (killsText != null) killsText.rectTransform.localScale = Vector3.one * (1f + killsPunch * 0.12f);
            if (killGroup != null)
            {
                killTime += dt;
                killGroup.alpha = killTime < 1.3f ? 1f : Mathf.Clamp01(1f - (killTime - 1.3f) / 0.35f);
                // it slams in big and settles
                float pop = killTime < 0.09f ? Mathf.Lerp(1.9f, 0.94f, killTime / 0.09f) : Mathf.Lerp(0.94f, 1f, Mathf.Clamp01((killTime - 0.09f) / 0.1f));
                killGroup.transform.localScale = Vector3.one * pop;
            }
            for (int i = 0; i < feedLines.Length && i < feedAge.Length; i++)
            {
                if (feedLines[i] == null) continue;
                feedAge[i] += dt;
                feedLines[i].alpha = Mathf.Clamp01((feedTime - feedAge[i]) / 0.5f);
            }

            UpdateCtf(soldier, dt);
            UpdateMission(soldier);

            // ---- hurt vignette (also stays faintly visible on low health)
            hurt = Mathf.MoveTowards(hurt, 0f, dt * 1.6f);
            if (hurtVignette != null)
            {
                float low = soldier.health.IsAlive && tank == null ? Mathf.Clamp01((0.3f - v) / 0.3f) * (0.25f + 0.1f * Mathf.Sin(Time.unscaledTime * 5f)) : 0f;
                Color c = hurtVignette.color;
                c.a = Mathf.Max(hurt * 0.55f, low);
                hurtVignette.color = c;
            }

            // ---- desktop hint
            if (hintGroup != null)
            {
                bool desktop = !Application.isMobilePlatform;
                hintGroup.alpha = Mathf.MoveTowards(hintGroup.alpha, desktop ? 0.75f : 0f, dt * 2f);
            }
        }
    }
}
