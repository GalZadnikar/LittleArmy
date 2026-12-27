using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The buttons of the combat test scene: stop and start the enemies, switch controls and guns, open the stick sliders,
    /// and a line that says how many clicks (or shots) and how long the last kill took.
    /// Keys: P = enemies, 1-4 = guns, Tab = next control.
    /// (X swaps the two guns in every scene; the gun buttons here put the gun in the hand that is out.)
    /// </summary>
    public class CombatLab : MonoBehaviour
    {
        [Header("Enemies")]
        public Image enemyButton;
        public TMP_Text enemyLabel;

        [Header("Controls (in the order of ControlScheme)")]
        public Image[] controlButtons = new Image[0];
        public TMP_Text help;

        [Header("Guns")]
        public Image[] gunButtons = new Image[0];
        public WeaponDefinition[] guns = new WeaponDefinition[0];

        [Header("Sticks")]
        public Image stickButton;
        public GameObject stickPanel;

        [Header("Last kill")]
        public TMP_Text killText;

        public Color selected = new Color(1f, 0.8f, 0.2f, 1f);
        public Color normal = new Color(0.2f, 0.22f, 0.28f, 0.95f);
        public Color standing = new Color(0.2f, 0.62f, 0.34f, 1f);
        public Color fighting = new Color(0.86f, 0.27f, 0.2f, 1f);

        // kept over an arena reset
        static bool enemiesFight;
        static int gun;

        class Fight
        {
            public float first, last;
            public int firstAttack;
        }

        readonly Dictionary<Soldier, Fight> fights = new Dictionary<Soldier, Fight>();
        Soldier player;
        bool gunGiven;
        int attacks;
        float lastShot = -9f;
        int shownScheme = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            enemiesFight = false;
            gun = 0;
        }

        void Awake()
        {
            BotController.Frozen = !enemiesFight;
            if (stickPanel != null) stickPanel.SetActive(false);
            if (killText != null) killText.text = "";
        }

        void OnDestroy()
        {
            // the other scenes start with moving bots
            BotController.Frozen = false;
        }

        void Start()
        {
            GameManager gm = GameManager.I;
            if (gm == null) return;
            player = gm.player;
            if (player != null)
            {
                player.holder.Shot += OnShot;
                player.Respawned += OnPlayerRespawned;
            }
            foreach (Soldier bot in gm.bots)
            {
                if (bot == null) continue;
                Soldier b = bot;
                b.health.Damaged += info => OnHit(b, info);
                b.health.Died += info => OnKill(b, info);
            }
        }

        // ------------------------------------------------------------------ buttons

        public void ToggleEnemies()
        {
            BotController.Frozen = !BotController.Frozen;
        }

        public void SetControls(int scheme)
        {
            ControlRules.Scheme = (ControlScheme)Mathf.Clamp(scheme, 0, ControlRules.Count - 1);
            if (GameInput.I != null) GameInput.I.ClearQueues();
        }

        public void TakeGun(int index)
        {
            if (index < 0 || index >= guns.Length) return;
            gun = index;
            gunGiven = false;
        }

        public void ToggleSticks()
        {
            if (stickPanel != null) stickPanel.SetActive(!stickPanel.activeSelf);
        }

        public void ResetSticks()
        {
            StickSettings.ResetAll();
        }

        // ------------------------------------------------------------------ how long a kill takes

        void OnPlayerRespawned(Soldier s)
        {
            gunGiven = false;
        }

        void OnShot(WeaponDefinition def, Vector3 dir)
        {
            // the rounds of one burst are one click; in a magazine every round counts
            float gap = player.holder.UsesMagazine ? 0f : Mathf.Max(0.1f, def.burstInterval * 1.6f);
            if (Time.time - lastShot >= gap) attacks++;
            lastShot = Time.time;
        }

        bool Mine(DamageInfo info)
        {
            return player != null && info.source == player.gameObject;
        }

        void OnHit(Soldier bot, DamageInfo info)
        {
            if (!Mine(info)) return;
            Fight f;
            if (!fights.TryGetValue(bot, out f))
            {
                f = new Fight();
                f.last = -99f;
                fights[bot] = f;
            }
            if (Time.time - f.last > 3f)
            {
                f.first = Time.time;
                f.firstAttack = attacks;
            }
            f.last = Time.time;
        }

        void OnKill(Soldier bot, DamageInfo info)
        {
            Fight f;
            if (!Mine(info) || !fights.TryGetValue(bot, out f)) return;
            int used = Mathf.Max(1, attacks - f.firstAttack + 1);
            float seconds = Time.time - f.first;
            fights.Remove(bot);
            if (killText == null) return;
            string unit = player.holder.UsesMagazine ? (used == 1 ? " shot" : " shots") : (used == 1 ? " click" : " clicks");
            killText.text = "LAST KILL:  " + used + unit + ",  " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s after the first hit";
        }

        // ------------------------------------------------------------------ update

        static void Mark(Image[] buttons, int index, Color on, Color off)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null) buttons[i].color = i == index ? on : off;
            }
        }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.pKey.wasPressedThisFrame) ToggleEnemies();
                if (kb.tabKey.wasPressedThisFrame) SetControls(((int)ControlRules.Scheme + 1) % ControlRules.Count);
                if (kb.digit1Key.wasPressedThisFrame) TakeGun(0);
                if (kb.digit2Key.wasPressedThisFrame) TakeGun(1);
                if (kb.digit3Key.wasPressedThisFrame) TakeGun(2);
                if (kb.digit4Key.wasPressedThisFrame) TakeGun(3);
            }

            if (!gunGiven && player != null && player.CanAct && player.holder.weapon != null && gun < guns.Length && guns[gun] != null)
            {
                gunGiven = true;
                player.holder.EquipUnlimited(guns[gun]);
            }

            enemiesFight = !BotController.Frozen;
            if (enemyButton != null) enemyButton.color = enemiesFight ? fighting : standing;
            if (enemyLabel != null) enemyLabel.text = enemiesFight ? "ENEMIES FIGHT" : "ENEMIES STAND STILL";

            int scheme = (int)ControlRules.Scheme;
            Mark(controlButtons, scheme, selected, normal);
            if (scheme != shownScheme)
            {
                shownScheme = scheme;
                if (help != null) help.text = ControlRules.Help(ControlRules.Scheme);
            }
            Mark(gunButtons, player != null ? System.Array.IndexOf(guns, player.holder.weapon) : gun, selected, normal);
            // the sliders open over the two lines of text
            bool sliders = stickPanel != null && stickPanel.activeSelf;
            if (stickButton != null) stickButton.color = sliders ? selected : normal;
            if (help != null) help.enabled = !sliders;
            if (killText != null) killText.enabled = !sliders;
        }
    }
}
