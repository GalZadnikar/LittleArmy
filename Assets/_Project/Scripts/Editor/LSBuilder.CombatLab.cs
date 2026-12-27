using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// The combat test scene: flat ground, a few walls, enemies that stand still until you let them go, and buttons on the screen
    /// for the enemies, the four controls, the four main guns and the sticks. No tank, no helicopter, no pickups.
    /// Also the stick slider, which the CONTROLS tab of the debug panel uses in every scene.
    /// </summary>
    public static partial class LSBuilder
    {
        public const string CombatScenePath = Root + "/Scenes/CombatTest.unity";
        static readonly string[] LabGuns = { "Pistol", "Shotgun", "Rifle", "Sniper" };

        [MenuItem("LittleSoilders/Scenes/Build Combat Test", priority = 36)]
        public static void BuildCombatTestScene()
        {
            // starts as a copy of the sandbox, like every other scene (same lighting and camera rig)
            if (!File.Exists(CombatScenePath) && !AssetDatabase.CopyAsset(ExperimentalScenePath, CombatScenePath)) return;
            // last in the build list, so it shows up behind the levels on the SCENES tab
            if (!EditorBuildSettings.scenes.Any(s => s.path == CombatScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(CombatScenePath, true) }).ToArray();

            SceneRoots r = BeginScene(CombatScenePath);
            GameCamera gameCamera = BuildCamera(r.cameras);
            // the buttons cover the top of the screen: look a little farther up, so the fight sits below them
            gameCamera.focusOffset = new Vector3(0f, 0f, 1.1f);
            gameCamera.presets[0].focusOffset = gameCamera.focusOffset;
            DestructibleTerrain terrain = BuildTerrain(r.environment, new TerrainStamp[0]);
            GameManager gm = BuildManagers(r.managers, r.dynamic);
            // a test is about shooting, not about waiting: everyone is back at once, on the same spot
            gm.playerRespawnDelay = 1.5f;
            gm.botRespawnDelay = 1.6f;
            gm.homeScatter = 0f;
            gm.botSpawnProtection = 0.2f;
            // they always come back with the same small gun, and leave none on the ground
            gm.botWeapons = new WeaponDefinition[0];
            GiveGrenades(gm);
            gm.superChargeTime = 4f;

            Transform walls = Child("Walls", r.environment, Vector3.zero).transform;
            Transform props = Child("Props", r.environment, Vector3.zero).transform;
            Transform spawns = Child("SpawnPoints", r.gameplay, Vector3.zero).transform;
            Transform fighters = Child("Fighters", r.gameplay, Vector3.zero).transform;

            // two walls to shoot around, two barrels to see that a click leaves them alone
            PlaceWall("CarvableWall", walls, terrain, 3.6f, 5.6f, 90f, 4f, "Cover");
            PlaceWall("CarvableWall_Blue", walls, terrain, -10.5f, -5.5f, 0f, 4f, "Cover at the start");
            Place("Barrel_Explosive", props, terrain, -6.2f, -3.4f, 20f);
            Place("Barrel_Explosive", props, terrain, 5.4f, -7.4f, 70f);
            // and what nothing breaks, what falls over, and what you can climb
            SteelWall(walls, terrain, -13.4f, 4.6f, 90f, 4f, "Steel wall");
            // (the north, z 6 to 14, stays empty: LSPlaytest measures the guns there)
            TowerAt(props, terrain, -15f, -3.4f, 90f, "Watchtower");
            TreeAt(props, terrain, -14.6f, -9.4f);
            TreeAt(props, terrain, -12.2f, -11f);
            TreeAt(props, terrain, 9.4f, -3f);

            Transform playerSpawn = SpawnPoint(spawns, "PlayerSpawn", -8f, 0f, 90f);
            GameObject player = Place("Soldier_Player", fighters, terrain, -8f, 0f, 90f, "Player");

            // near, middle and far from where you start; three in one line for the bullets that go through; one behind cover
            float[,] at = { { -4.4f, 2f }, { -1.4f, -2.4f }, { 1.6f, 1.4f }, { 3.6f, -5f }, { 5f, -5f }, { 6.4f, -5f }, { 5.6f, 5.6f } };
            var bots = new List<Soldier>();
            var botSpawns = new List<Transform>();
            for (int i = 0; i < at.GetLength(0); i++)
            {
                Transform sp = SpawnPoint(spawns, "BotSpawn" + (i + 1), at[i, 0], at[i, 1], -90f);
                botSpawns.Add(sp);
                Soldier s = PlaceBot("Soldier_Bot", fighters, terrain, sp, "BOT " + (i + 1), BotRole.Free, Teams.Enemy);
                if (s == null) continue;
                s.startWeapon = Weapon("Pistol");
                Keep(s);
                // let go, only the ones close by join the fight
                BotController bot = s.GetComponent<BotController>();
                bot.sightRange = 9f;
                bot.loseRange = 12f;
                bot.wanderRadius = 2.5f;
                Keep(bot);
                bots.Add(s);
            }

            WirePlayerAim(r.gameplay, player);
            gm.player = player != null ? player.GetComponent<Soldier>() : null;
            gm.bots = bots.ToArray();
            gm.playerSpawn = playerSpawn;
            gm.botSpawns = botSpawns.ToArray();
            FocusCamera(gameCamera, player);
            BuildHud(r.ui, gm);
            BuildLabPanel(r.ui.Find("HUD"));
            EndScene(r);
        }

        // ------------------------------------------------------------------ the buttons on the screen

        static Image LabButton(Transform parent, string label, float x, float y, float w, float h, UnityEngine.Events.UnityAction<int> call, int argument, out TextMeshProUGUI text)
        {
            Button button;
            Image back = DebugButton(parent, label, x, y, w, h, out button);
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, call, argument);
            text = Shrinking(back);
            return back;
        }

        static Image LabButton(Transform parent, string label, float x, float y, float w, float h, UnityEngine.Events.UnityAction call, out TextMeshProUGUI text)
        {
            Button button;
            Image back = DebugButton(parent, label, x, y, w, h, out button);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, call);
            text = Shrinking(back);
            return back;
        }

        /// <summary>The label of a button, set to shrink until it fits.</summary>
        static TextMeshProUGUI Shrinking(Image button)
        {
            TextMeshProUGUI t = button.GetComponentInChildren<TextMeshProUGUI>();
            t.enableAutoSizing = true;
            t.fontSizeMin = 14f;
            t.fontSizeMax = 25f;
            t.margin = new Vector4(8f, 0f, 8f, 0f);
            return t;
        }

        static void BuildLabPanel(Transform root)
        {
            if (root == null) return;
            var lab = root.gameObject.AddComponent<CombatLab>();
            TextMeshProUGUI text;

            // between the health bar (left) and the RESET / DEBUG buttons (right)
            RectTransform panel = UiRect("CombatLab", root);
            Put(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(584f, -24f), new Vector2(1076f, 210f));
            const float H = 62f, Gap = 10f;

            // first row: the enemies and the controls
            lab.enemyButton = LabButton(panel, "ENEMIES STAND STILL", 0f, 0f, 292f, H, new UnityEngine.Events.UnityAction(lab.ToggleEnemies), out text);
            lab.enemyLabel = text;
            lab.controlButtons = new Image[ControlRules.Count];
            float x = 292f + Gap * 2f;
            float w = (1076f - x - Gap * (ControlRules.Count - 1)) / ControlRules.Count;
            for (int i = 0; i < ControlRules.Count; i++)
                lab.controlButtons[i] = LabButton(panel, ControlRules.Title((ControlScheme)i), x + i * (w + Gap), 0f, w, H, new UnityEngine.Events.UnityAction<int>(lab.SetControls), i, out text);

            // second row: the sticks and the guns
            lab.stickButton = LabButton(panel, "STICKS", 0f, H + Gap, 292f, H, new UnityEngine.Events.UnityAction(lab.ToggleSticks), out text);
            lab.gunButtons = new Image[LabGuns.Length];
            lab.guns = LabGuns.Select(Weapon).ToArray();
            w = (1076f - x - Gap * (LabGuns.Length - 1)) / LabGuns.Length;
            for (int i = 0; i < LabGuns.Length; i++)
                lab.gunButtons[i] = LabButton(panel, lab.guns[i].displayName.ToUpperInvariant(), x + i * (w + Gap), H + Gap, w, H, new UnityEngine.Events.UnityAction<int>(lab.TakeGun), i, out text);

            // how the control works, and how long the last kill took
            TextMeshProUGUI help = Txt("Help", panel, "", 24f, Color.white, TextAlignmentOptions.Left);
            Put(help.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -(H + Gap) * 2f), new Vector2(1076f, 32f));
            help.enableAutoSizing = true;
            help.fontSizeMin = 16f;
            help.fontSizeMax = 24f;
            lab.help = help;
            TextMeshProUGUI kill = Txt("LastKill", panel, "", 24f, Hex("FFD24A"), TextAlignmentOptions.Left);
            Put(kill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -(H + Gap) * 2f - 32f), new Vector2(1076f, 32f));
            lab.killText = kill;

            // the sliders, folded away until they are wanted
            Image sticks = Img("Sticks", panel, UiSprite("Rounded"), new Color(0.05f, 0.06f, 0.09f, 0.93f), true, true);
            Put(sticks.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -(H + Gap) * 2f), new Vector2(1076f, 150f));
            for (int i = 0; i < StickSettings.All.Length; i++) StickSlider(sticks.transform, i, 24f + (i % 2) * 462f, 14f + (i / 2) * 62f, 440f);
            LabButton(sticks.transform, "NORMAL", 950f, 16f, 110f, 116f, new UnityEngine.Events.UnityAction(lab.ResetSticks), out text);
            lab.stickPanel = sticks.gameObject;
            sticks.gameObject.SetActive(false);

            // the debug panel opens on top of all this
            Transform debugPanel = root.Find("DebugPanel");
            if (debugPanel != null) panel.SetSiblingIndex(debugPanel.GetSiblingIndex());

            Hud hud = root.GetComponent<Hud>();
            if (hud == null) return;
            if (hud.hintText != null)
                hud.hintText.text = "WASD move (SHIFT = walk)     SPACE fire     LEFT MOUSE aim + fire     X other gun     P enemies     1-4 guns     TAB controls     R reset";
            // the big messages move down, out of the way of the buttons
            if (hud.toastGroup != null) ((RectTransform)hud.toastGroup.transform).anchoredPosition = new Vector2(0f, -330f);
            if (hud.killGroup != null) ((RectTransform)hud.killGroup.transform).anchoredPosition = new Vector2(0f, -336f);
        }

        // ------------------------------------------------------------------ a slider for one stick setting

        /// <summary>Name, slider and value in one line. <paramref name="index"/>: which entry of StickSettings.All.</summary>
        static void StickSlider(Transform parent, int index, float x, float y, float width)
        {
            StickSettings.Setting setting = StickSettings.All[index];
            Sprite rounded = UiSprite("Rounded"), circle = UiSprite("Circle");
            RectTransform row = UiRect("Slider " + setting.title, parent);
            Put(row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(width, 54f));
            TextMeshProUGUI title = Txt("Title", row, setting.title, 20f, new Color(1f, 1f, 1f, 0.85f), TextAlignmentOptions.Left);
            Put(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(182f, 40f));
            title.enableAutoSizing = true;
            title.fontSizeMin = 14f;
            title.fontSizeMax = 20f;
            TextMeshProUGUI value = Txt("Value", row, "", 22f, Hex("FFD24A"), TextAlignmentOptions.Right);
            Put(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(82f, 40f));

            // the whole height of the line catches the finger, not only the thin bar
            Image area = Img("Bar", row, null, new Color(0f, 0f, 0f, 0f), true);
            area.rectTransform.anchorMin = Vector2.zero;
            area.rectTransform.anchorMax = Vector2.one;
            area.rectTransform.offsetMin = new Vector2(208f, 0f);
            area.rectTransform.offsetMax = new Vector2(-90f, 0f);
            Image back = Img("Back", area.transform, rounded, new Color(1f, 1f, 1f, 0.18f), false, true);
            Line(back.rectTransform, 14f);
            RectTransform fillArea = UiRect("FillArea", area.transform);
            Line(fillArea, 14f);
            Image fill = Img("Fill", fillArea, rounded, new Color(1f, 0.62f, 0.15f, 1f), false, true);
            Stretch(fill.rectTransform);
            RectTransform handleArea = UiRect("HandleArea", area.transform);
            Line(handleArea, 38f);
            Image handle = Img("Handle", handleArea, circle, Color.white, true);
            handle.rectTransform.sizeDelta = new Vector2(38f, 0f);

            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = setting.min;
            slider.maxValue = setting.max;
            slider.value = setting.normal;

            var s = row.gameObject.AddComponent<SettingSlider>();
            s.index = index;
            s.slider = slider;
            s.title = title;
            s.value = value;
        }

        /// <summary>A bar across the middle of its parent.</summary>
        static void Line(RectTransform r, float height)
        {
            r.anchorMin = new Vector2(0f, 0.5f);
            r.anchorMax = new Vector2(1f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(0f, -height * 0.5f);
            r.offsetMax = new Vector2(0f, height * 0.5f);
        }
    }
}
