using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Try-it-out panel (DEBUG button on the HUD): tabs with buttons that switch game concepts live.
    /// SCENES: jump to any prepared scene (the four modes, the Experimental test yard) and to the levels made with the Level Builder.
    /// CONTROLS: how shooting works (Click + run, Click, Stop and shoot, Run and gun), and sliders for the sticks.
    /// HOLES: what a hole in the ground means (slopes / water / lava / regrow), how deep things can dig.
    /// FOG: fog of war on / off, how far you see, how long a blast keeps the fog open, whether bullets cut a path.
    /// REVIVE: downed instead of dead while a teammate is standing; how long a revive takes, how long until bleeding out.
    /// CAMERA: camera variants. WEAPONS: put any gun in your hands, refill ammo, charge the bomb, start-gun rule.
    /// CLASS: which kind of soldier you are, and the choices of that class's upgrade tree (saved between sessions).
    /// CHEATS: god mode, freeze bots, slow motion, reset.
    /// </summary>
    public class DebugPanel : MonoBehaviour
    {
        public GameObject panel;
        public GameObject[] pages;
        public Image[] tabButtons;
        public TMP_Text description;

        [Header("Buttons that show a selected state")]
        public Image[] holeModeButtons;
        public Image[] digDepthButtons;
        public float[] digDepthValues = { 0.7f, 1.1f, 1.5f };
        public Image[] liquidDepthButtons;
        public float[] liquidDepthValues = { 0.35f, 0.6f, 0.9f };
        public Image[] bulletDigButtons;
        public Image[] fogButtons;
        public Image[] fogViewButtons;
        public float[] fogViewValues = { 6f, 8f, 9f, 10f, 12f };
        public Image[] fogBlastButtons;
        public float[] fogBlastValues = { 3f, 6f, 12f };
        [Tooltip("ON, OFF")]
        public Image[] fogBulletButtons;
        [Tooltip("OFF, ON")]
        public Image[] reviveButtons;
        public Image[] reviveTimeButtons;
        public float[] reviveTimeValues = { 1.5f, 3f, 5f };
        public Image[] bleedButtons;
        public float[] bleedValues = { 8f, 15f, 30f };
        public Image[] cameraButtons;
        public Image[] classButtons;
        public TMP_Text classTrait;
        [Tooltip("Two per step of the upgrade tree: A, B, A, B...")]
        public Image[] upgradeButtons;
        public TMP_Text[] upgradeLabels;
        public Image[] modeButtons;
        [Tooltip("Small text under the DEBUG button: version and build number of this build.")]
        public TMP_Text buildText;
        [Tooltip("EASY, NORMAL, HARD.")]
        public Image[] botButtons;
        [Tooltip("Shown when there are no levels yet.")]
        public TMP_Text levelName;
        [Tooltip("One button per level made with the Level Builder (a page of them; < and > show the rest).")]
        public Image[] levelSlots;
        public TMP_Text[] levelSlotLabels;
        public GameObject levelPrev;
        public GameObject levelNext;
        [Tooltip("One per control, in the order of ControlScheme.")]
        public Image[] controlButtons;
        public TMP_Text controlNote;
        public Image godButton;
        public Image freezeButton;
        public Image slowButton;
        [Tooltip("PISTOL, CLASS GUN")]
        public Image[] startGunButtons;
        [Tooltip("ENDLESS, LIMITED")]
        public Image[] ammoButtons;

        public WeaponDefinition[] weapons = new WeaponDefinition[0];
        public Color selected = new Color(1f, 0.8f, 0.2f, 1f);
        public Color normal = new Color(0.2f, 0.22f, 0.28f, 0.95f);

        static bool god;
        static bool slow;
        int tab;
        int levelPage;
        /// <summary>Scenes before this build index are the built-in ones; everything after is a Level Builder level.</summary>
        // the build list starts with the menu, the three capture-the-flag stages and the six other modes; the levels come after
        const int FirstLevel = 10, FirstMode = 1;

        static readonly string[] ModeText =
        {
            "SLOPES: every hole is a walkable bowl. A second hit in the same spot widens it instead of drilling a shaft.",
            "WATER: holes deeper than the water line fill up. You can wade through; the deeper it is, the slower you get.",
            "LAVA: deep holes show lava. You can run through, but it burns fast. Bots walk around it.",
            "REGROW: the ground grows back a few seconds after it was hit, so the map never wears out."
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            god = false;
            slow = false;
            GameFeel.debugScale = 1f;
        }

        void Start()
        {
            if (panel != null) panel.SetActive(false);
            if (buildText != null)
            {
                TextAsset label = Resources.Load<TextAsset>("BuildLabel");
                build = label != null ? label.text.Trim() : "";
                buildText.text = build;
            }
            int here = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex;
            if (here >= FirstLevel) levelPage = (here - FirstLevel) / SlotCount;
            ShowTab(0);
            Refresh();
        }

        void Update()
        {
            // spawn protection switches invulnerability off again, so keep god mode applied
            if (god && GameManager.I != null && GameManager.I.player != null) GameManager.I.player.health.invulnerable = true;
            CountFrames();
        }

        string build = "";
        int frames;
        float framesSince, slowest;

        /// <summary>
        /// Next to the build number, once a second: frames a second, and what it would be if every frame took as long as the slowest
        /// one. To compare settings on a phone (the fog looks, for example).
        /// </summary>
        void CountFrames()
        {
            if (buildText == null) return;
            frames++;
            slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
            float time = Time.unscaledTime - framesSince;
            if (time < 1f) return;
            buildText.text = build + "   " + Mathf.RoundToInt(frames / time) + " fps (low " + Mathf.RoundToInt(1f / Mathf.Max(0.0001f, slowest)) + ")";
            framesSince = Time.unscaledTime;
            frames = 0;
            slowest = 0f;
        }

        public void Toggle()
        {
            if (panel == null) return;
            panel.SetActive(!panel.activeSelf);
            Refresh();
        }

        public void ShowTab(int index)
        {
            tab = index;
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null) pages[i].SetActive(i == index);
            }
            Refresh();
        }

        // ------------------------------------------------------------------ holes

        public void SetHoleMode(int mode)
        {
            HoleRules.mode = (HoleMode)mode;
            HoleRules.Apply();
            if (Hud.I != null) Hud.I.Toast(((HoleMode)mode).ToString().ToUpperInvariant(), selected);
            Refresh();
        }

        public void SetDigDepth(float depth)
        {
            HoleRules.digDepth = depth;
            HoleRules.Apply();
            Refresh();
        }

        public void SetLiquidDepth(float depth)
        {
            HoleRules.liquidDepth = depth;
            HoleRules.Apply();
            Refresh();
        }

        public void SetBulletsDig(bool on)
        {
            HoleRules.bulletsDig = on;
            Refresh();
        }

        // ------------------------------------------------------------------ fog of war

        public void SetFog(bool on)
        {
            FogRules.on = on;
            if (Hud.I != null) Hud.I.Toast(on ? "FOG OF WAR" : "FOG OFF", selected);
            Refresh();
        }

        /// <summary>0 = the thick smog, 1 = the same smog, see-through, 2 = no smog, the unseen part is only darker.</summary>
        public void SetFogLook(int look)
        {
            FogRules.look = (FogLook)look;
            FogRules.on = true;
            if (Hud.I != null) Hud.I.Toast(FogRules.look == FogLook.Smog ? "FOG: SMOG" : FogRules.look == FogLook.Thin ? "FOG: THIN" : "FOG: DARK", selected);
            Refresh();
        }

        public void SetFogView(float radius)
        {
            FogRules.viewRadius = radius;
            Refresh();
        }

        public void SetFogBlast(float seconds)
        {
            FogRules.blastClearTime = seconds;
            Refresh();
        }

        public void SetFogBullets(bool on)
        {
            FogRules.bulletsClear = on;
            Refresh();
        }

        // ------------------------------------------------------------------ downed + revive

        public void SetRevive(bool on)
        {
            ReviveRules.on = on;
            if (Hud.I != null) Hud.I.Toast(on ? "REVIVE ON" : "REVIVE OFF", selected);
            Refresh();
        }

        public void SetReviveTime(float seconds)
        {
            ReviveRules.reviveTime = seconds;
            Refresh();
        }

        public void SetBleedOut(float seconds)
        {
            ReviveRules.bleedOut = seconds;
            Refresh();
        }

        /// <summary>Put the player on the ground to try crawling, being revived and giving up.</summary>
        public void KnockPlayerDown()
        {
            GameManager gm = GameManager.I;
            if (gm == null || gm.player == null) return;
            if (!ReviveRules.on) SetRevive(true);
            if (!gm.player.KnockDown() && Hud.I != null) Hud.I.Toast("NO TEAMMATE STANDING", normal);
        }

        /// <summary>Put the nearest teammate on the ground to try reviving him.</summary>
        public void KnockAllyDown()
        {
            GameManager gm = GameManager.I;
            if (gm == null || gm.player == null) return;
            if (!ReviveRules.on) SetRevive(true);
            Soldier best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == gm.player || s.team != gm.player.team || !s.CanAct) continue;
                float d = (s.transform.position - gm.player.transform.position).sqrMagnitude;
                if (d >= bestD) continue;
                bestD = d;
                best = s;
            }
            if (best == null || !best.KnockDown())
            {
                if (Hud.I != null) Hud.I.Toast("NO TEAMMATE IN THIS MODE", normal);
            }
        }

        // ------------------------------------------------------------------ camera

        public void SetCamera(int preset)
        {
            if (GameCamera.I == null) return;
            GameCamera.I.ApplyPreset(preset);
            Refresh();
        }

        // ------------------------------------------------------------------ class + upgrade tree

        public void SetClass(int index)
        {
            GameManager gm = GameManager.I;
            if (gm == null || gm.classes == null || index < 0 || index >= gm.classes.Length) return;
            ClassLoadout.PlayerClass = index;
            gm.ApplyPlayerClass();
            if (Hud.I != null) Hud.I.Toast(gm.classes[index].displayName.ToUpperInvariant(), gm.classes[index].color);
            Refresh();
        }

        /// <summary><paramref name="code"/> = step * 2 + option (0 = A, 1 = B). Tapping the option that is already taken gives it back.</summary>
        public void PickUpgrade(int code)
        {
            GameManager gm = GameManager.I;
            SoldierClass c = gm != null ? gm.PlayerClass : null;
            if (c == null) return;
            int step = code / 2, option = code % 2;
            if (c.tree == null || step >= c.tree.Length) return;
            int current = ClassLoadout.GetPick(c.id, step);
            ClassLoadout.SetPick(c.id, step, current == option ? -1 : option);
            gm.ApplyPlayerClass();
            Refresh();
        }

        void RefreshClass()
        {
            GameManager gm = GameManager.I;
            SoldierClass c = gm != null ? gm.PlayerClass : null;
            int index = c != null ? System.Array.IndexOf(gm.classes, c) : -1;
            Mark(classButtons, index, selected, normal);
            if (classTrait != null) classTrait.text = c != null ? "<b>" + c.displayName.ToUpperInvariant() + "</b>  " + c.trait : "";
            if (upgradeButtons == null) return;
            for (int code = 0; code < upgradeButtons.Length; code++)
            {
                if (upgradeButtons[code] == null) continue;
                int step = code / 2, option = code % 2;
                UpgradeOption o = c != null && c.tree != null && step < c.tree.Length && c.tree[step] != null ? c.tree[step].Option(option) : null;
                upgradeButtons[code].gameObject.SetActive(o != null);
                if (o == null) continue;
                bool taken = ClassLoadout.GetPick(c.id, step) == option;
                upgradeButtons[code].color = taken ? selected : normal;
                if (upgradeLabels != null && code < upgradeLabels.Length && upgradeLabels[code] != null)
                    upgradeLabels[code].text = "<b>" + o.name.ToUpperInvariant() + "</b>   <size=82%>" + o.effect + "</size>";
            }
        }

        // ------------------------------------------------------------------ weapons + cheats

        /// <summary>On: everyone starts with the pistol and falls back to it. Off: every class starts with its own gun.</summary>
        public void SetPistolStart(bool on)
        {
            WeaponRules.pistolStart = on;
            if (GameManager.I != null) GameManager.I.RefreshStarters();
            if (Hud.I != null) Hud.I.Toast(on ? "PISTOL START" : "CLASS GUNS", selected);
            Refresh();
        }

        public void GiveWeapon(int index)
        {
            GameManager gm = GameManager.I;
            if (gm == null || gm.player == null || index < 0 || index >= weapons.Length || weapons[index] == null) return;
            if (gm.player.CanAct) gm.player.GiveWeapon(weapons[index]);
        }

        /// <summary>On: found guns have a fixed number of attacks and need ammo boxes. Off: no gun ever runs dry.</summary>
        public void SetLimitedAmmo(bool on)
        {
            WeaponRules.limitedAmmo = on;
            GameManager gm = GameManager.I;
            // start full, not with whatever was left when it was last counted
            if (on && gm != null && gm.player != null) gm.player.holder.AddReserveAny(1f);
            if (Hud.I != null) Hud.I.Toast(on ? "LIMITED AMMO" : "GUNS NEVER RUN DRY", selected);
            Refresh();
        }

        public void ChargeBomb()
        {
            GameManager gm = GameManager.I;
            if (gm != null && gm.player != null) gm.player.AddSuperCharge(1f);
        }

        public void ToggleGod()
        {
            god = !god;
            GameManager gm = GameManager.I;
            if (gm != null && gm.player != null) gm.player.health.invulnerable = god;
            Refresh();
        }

        public void SetBotLevel(int level)
        {
            BotRules.Level = (BotLevel)Mathf.Clamp(level, 0, 2);
            GameManager gm = GameManager.I;
            for (int i = 0; gm != null && i < gm.bots.Length; i++)
            {
                // the level decides how much health they have, too
                if (gm.bots[i] != null && gm.bots[i].IsAlive) gm.bots[i].ApplyClass(false);
            }
            Refresh();
        }

        public void ToggleFreezeBots()
        {
            BotController.Frozen = !BotController.Frozen;
            Refresh();
        }

        public void ToggleSlowMotion()
        {
            slow = !slow;
            GameFeel.debugScale = slow ? 0.3f : 1f;
            Refresh();
        }

        public void ResetArena()
        {
            if (GameManager.I != null) GameManager.I.ResetArena();
        }

        /// <summary>One of the mode buttons: 0 to 2 = the capture-the-flag stages, then the other modes.</summary>
        public void LoadMode(int index)
        {
            LoadScene(FirstMode + index);
        }

        public void OpenMenu()
        {
            MainMenu.Open();
        }

        /// <summary>Jump to another scene of the build list.</summary>
        public void LoadScene(int buildIndex)
        {
            if (buildIndex < 0 || buildIndex >= UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings) return;
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(buildIndex);
        }

        // ------------------------------------------------------------------ levels made with the Level Builder

        static int LevelCount { get { return Mathf.Max(0, UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings - FirstLevel); } }

        /// <summary>Flip through the pages of level buttons: -1 = previous, 1 = next.</summary>
        public void StepLevel(int step)
        {
            int pages = LevelPages;
            if (pages <= 0) return;
            levelPage = ((levelPage + step) % pages + pages) % pages;
            Refresh();
        }

        /// <summary>Open the level on this button of the page that is showing.</summary>
        public void PlayLevelSlot(int slot)
        {
            int index = levelPage * SlotCount + slot;
            if (index >= 0 && index < LevelCount) LoadScene(FirstLevel + index);
        }

        int SlotCount { get { return levelSlots != null && levelSlots.Length > 0 ? levelSlots.Length : 1; } }
        int LevelPages { get { return Mathf.CeilToInt(LevelCount / (float)SlotCount); } }

        void RefreshLevels()
        {
            int count = LevelCount;
            int here = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex;
            int pages = LevelPages;
            levelPage = Mathf.Clamp(levelPage, 0, Mathf.Max(0, pages - 1));
            if (levelName != null)
            {
                bool none = count == 0;
                if (levelName.gameObject.activeSelf != none) levelName.gameObject.SetActive(none);
                if (none) levelName.text = "none yet  (Unity menu: LittleSoilders > Level Builder)";
            }
            if (levelSlots != null)
            {
                for (int i = 0; i < levelSlots.Length; i++)
                {
                    if (levelSlots[i] == null) continue;
                    int index = levelPage * SlotCount + i;
                    bool on = index < count;
                    if (levelSlots[i].gameObject.activeSelf != on) levelSlots[i].gameObject.SetActive(on);
                    if (!on) continue;
                    levelSlots[i].color = here == FirstLevel + index ? selected : normal;
                    if (levelSlotLabels != null && i < levelSlotLabels.Length && levelSlotLabels[i] != null)
                        levelSlotLabels[i].text = NiceName(UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(FirstLevel + index));
                }
            }
            if (levelPrev != null && levelPrev.activeSelf != pages > 1) levelPrev.SetActive(pages > 1);
            if (levelNext != null && levelNext.activeSelf != pages > 1) levelNext.SetActive(pages > 1);
        }

        /// <summary>"Assets/.../HighGround.unity" becomes "HIGH GROUND".</summary>
        static string NiceName(string scenePath)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(scenePath);
            if (string.IsNullOrEmpty(name)) return "?";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_' || c == '-') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]) && name[i - 1] != ' ' && name[i - 1] != '_') sb.Append(' ');
                sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ controls

        /// <summary>0 = Click, 1 = Stop and shoot, 2 = Run and gun. Remembered on the device.</summary>
        public void SetControls(int scheme)
        {
            ControlRules.Scheme = (ControlScheme)Mathf.Clamp(scheme, 0, ControlRules.Count - 1);
            if (GameInput.I != null) GameInput.I.ClearQueues();
            if (Hud.I != null) Hud.I.Toast(ControlRules.Title(ControlRules.Scheme), selected);
            Refresh();
        }

        /// <summary>Put the stick sliders back to where they started.</summary>
        public void ResetSticks()
        {
            StickSettings.ResetAll();
        }

        // ------------------------------------------------------------------ visuals

        static void Mark(Image[] buttons, int index, Color on, Color off)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null) buttons[i].color = i == index ? on : off;
            }
        }

        static int Nearest(float[] values, float v)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
            {
                if (Mathf.Abs(values[i] - v) < Mathf.Abs(values[best] - v)) best = i;
            }
            return best;
        }

        void Refresh()
        {
            Mark(tabButtons, tab, selected, normal);
            Mark(holeModeButtons, (int)HoleRules.mode, selected, normal);
            Mark(digDepthButtons, Nearest(digDepthValues, HoleRules.digDepth), selected, normal);
            Mark(liquidDepthButtons, Nearest(liquidDepthValues, HoleRules.liquidDepth), selected, normal);
            Mark(bulletDigButtons, HoleRules.bulletsDig ? 0 : 1, selected, normal);
            Mark(fogButtons, FogRules.on ? 1 + (int)FogRules.look : 0, selected, normal);
            if (fogViewButtons != null) Mark(fogViewButtons, Nearest(fogViewValues, FogRules.viewRadius), selected, normal);
            if (fogBlastButtons != null) Mark(fogBlastButtons, Nearest(fogBlastValues, FogRules.blastClearTime), selected, normal);
            Mark(fogBulletButtons, FogRules.bulletsClear ? 0 : 1, selected, normal);
            Mark(reviveButtons, ReviveRules.on ? 1 : 0, selected, normal);
            Mark(reviveTimeButtons, Nearest(reviveTimeValues, ReviveRules.reviveTime), selected, normal);
            Mark(bleedButtons, Nearest(bleedValues, ReviveRules.bleedOut), selected, normal);
            Mark(cameraButtons, GameCamera.PresetIndex, selected, normal);
            RefreshClass();
            Mark(modeButtons, UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex - FirstMode, selected, normal);
            RefreshLevels();
            Mark(controlButtons, (int)ControlRules.Scheme, selected, normal);
            if (controlNote != null)
                controlNote.text = ControlRules.Help(ControlRules.Scheme) + "\nBazooka and grenades, in every one of them: drag, let go = shoot, back to the middle = cancel.";
            Mark(startGunButtons, WeaponRules.pistolStart ? 0 : 1, selected, normal);
            Mark(ammoButtons, WeaponRules.limitedAmmo ? 1 : 0, selected, normal);
            if (botButtons != null && botButtons.Length > 0) Mark(botButtons, (int)BotRules.Level, selected, normal);
            if (godButton != null) godButton.color = god ? selected : normal;
            if (freezeButton != null) freezeButton.color = BotController.Frozen ? selected : normal;
            if (slowButton != null) slowButton.color = slow ? selected : normal;
            if (description != null) description.text = ModeText[Mathf.Clamp((int)HoleRules.mode, 0, ModeText.Length - 1)];
        }
    }
}
