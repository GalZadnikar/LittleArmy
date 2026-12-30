using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.Horde
{
    public enum HordeButton { None, Split, More, Fewer, Demo, Mode, Area, Refill, Shadows, Restart, Scene, Enemies, Police, Army, Cars, Detail, Houses, Extra }

    /// <summary>
    /// Bare prototype HUD, built in code. In the test areas: zombie count, frame cost and the test buttons. In a stage: the size
    /// of the horde, the task with its bar, the alert with the police and army marks, and the screen at the end. In both: a row of
    /// switches to play without police, without army or without cars.
    /// Nothing here takes raycasts; <see cref="HordeInput"/> asks which button sits under a press.
    /// </summary>
    public class HordeHud : MonoBehaviour
    {
        public HordeManager horde;
        public HordeInput input;

        Canvas canvas;
        RectTransform safe;
        Text info;
        RectTransform stickBase, stickKnob;
        RectTransform splitButton, moreButton, fewerButton, demoButton, modeButton, areaButton, refillButton, shadowButton, restartButton, sceneButton, enemyButton, policeButton, armyButton, carButton, detailButton, housesButton;
        Image splitImage, demoImage, refillImage, shadowImage, enemyImage, policeImage, armyImage, carImage;
        Text splitLabel, modeLabel, areaLabel, moreLabel, detailLabel, housesLabel;
        readonly FrameTiming[] timing = new FrameTiming[1];
        float worst, shownWorst, cpu, gpu;
        float fps = 60f;
        float refresh;

        // stage
        Text count, task, taskPart, policeText, armyText, endTitle, endText;
        RectTransform taskFill, alertFill, endPanel, zombieIcon;
        Image taskImage, alertImage;
        int shownCount = -1;
        float grow;

        static readonly Color Green = new Color(0.33f, 0.95f, 0.42f, 0.9f);
        static readonly Color Orange = new Color(1f, 0.62f, 0.2f, 0.95f);
        static readonly Color Dark = new Color(0.05f, 0.07f, 0.1f, 0.6f);
        static readonly Color On = new Color(0.2f, 0.55f, 0.3f, 0.85f);

        /// <summary>A button for something that lives in a script of its own.</summary>
        class Extra
        {
            public string label;
            public Func<bool> on;
            public Action press;
            public RectTransform rect;
            public Image image;
        }

        readonly List<Extra> extras = new List<Extra>();
        Extra touched;
        int extraRow;

        bool InStage { get { return horde != null && horde.stage != null; } }

        void Start()
        {
            canvas = HordeUi.Screen("Horde HUD", transform, 0);
            safe = HordeUi.Safe(canvas);

            stickBase = HordeUi.Picture("Stick", canvas.transform, HordeUi.Disc, new Color(1f, 1f, 1f, 0.16f)).rectTransform;
            stickKnob = HordeUi.Picture("Knob", canvas.transform, HordeUi.Disc, new Color(1f, 1f, 1f, 0.55f)).rectTransform;
            stickBase.gameObject.SetActive(false);
            stickKnob.gameObject.SetActive(false);

            splitImage = HordeUi.Picture("Split", safe, HordeUi.Disc, Green);
            splitButton = splitImage.rectTransform;
            HordeUi.Place(splitButton, new Vector2(1f, 0f), Vector2.one * 0.5f, new Vector2(-190f, 190f), new Vector2(230f, 230f));
            splitLabel = HordeUi.Words("Label", splitButton, 40, TextAnchor.MiddleCenter, false);
            HordeUi.Stretch(splitLabel.rectTransform);
            splitLabel.color = new Color(0.03f, 0.1f, 0.05f);

            if (InStage) MakeStage();
            else MakeLab();
            // debug: green = they come, dark = switched off
            int row = InStage ? 1 : 2;
            enemyButton = MakeSmall("ENEMIES", 0, row, out enemyImage);
            policeButton = MakeSmall("POLICE", 1, row, out policeImage);
            armyButton = MakeSmall("ARMY", 2, row, out armyImage);
            carButton = MakeSmall("CARS", 3, row, out carImage);
            // on a phone: from the stage to the test areas and back
            Image unused;
            detailButton = MakeSmall("MODEL", 0, row + 1, out unused);
            detailLabel = detailButton.GetComponentInChildren<Text>();
            housesButton = MakeSmall("HOUSES", 1, row + 1, out unused);
            housesLabel = housesButton.GetComponentInChildren<Text>();
            extraRow = row + 1;
            moreLabel = moreButton.GetComponentInChildren<Text>();
            if (!Application.isEditor && SceneManager.sceneCountInBuildSettings > 1) sceneButton = MakeSmall(InStage ? "TEST\nAREAS" : "STAGE", 3, InStage ? 0 : 1, out unused);
        }

        /// <summary>One more button, next to HOUSES. Green while it is on.</summary>
        public void AddSwitch(string label, Func<bool> on, Action press)
        {
            extras.Add(new Extra { label = label, on = on, press = press });
        }

        /// <summary>The one that <see cref="ButtonAt"/> has just found.</summary>
        public void PressExtra()
        {
            if (touched != null) touched.press();
        }

        // ------------------------------------------------------------------ test areas

        void MakeLab()
        {
            Image unused;
            info = HordeUi.Words("Info", safe, 34, TextAnchor.UpperLeft, false);
            HordeUi.Place(info.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(900f, 140f));
            moreButton = MakeSmall("+100", 0, 0, out unused);
            fewerButton = MakeSmall("-100", 1, 0, out unused);
            demoButton = MakeSmall("DEMO", 2, 0, out demoImage);
            modeButton = MakeSmall("LEADER", 3, 0, out unused);
            modeLabel = modeButton.GetComponentInChildren<Text>();
            areaButton = MakeSmall("AREA", 0, 1, out unused);
            areaLabel = areaButton.GetComponentInChildren<Text>();
            refillButton = MakeSmall("REFILL", 1, 1, out refillImage);
            shadowButton = MakeSmall("SHADOWS", 2, 1, out shadowImage);
        }

        RectTransform MakeSmall(string label, int column, int row, out Image image)
        {
            image = HordeUi.Picture(label, safe, null, Dark);
            RectTransform rect = image.rectTransform;
            HordeUi.Place(rect, Vector2.one, new Vector2(1f, 1f), new Vector2(-30f - column * 150f, -30f - row * 90f), new Vector2(136f, 76f));
            Text text = HordeUi.Words("Label", rect, 23, TextAnchor.MiddleCenter, false);
            HordeUi.Stretch(text.rectTransform);
            text.text = label;
            return rect;
        }

        // ------------------------------------------------------------------ stage

        void MakeStage()
        {
            Image unused;
            restartButton = MakeSmall("RESTART", 0, 0, out unused);
            demoButton = MakeSmall("AUTO", 1, 0, out demoImage);
            moreButton = MakeSmall("+50", 2, 0, out unused);

            // the horde
            Image back = HordeUi.Picture("Horde", safe, HordeUi.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.7f));
            HordeUi.Place(back.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -28f), new Vector2(300f, 112f));
            zombieIcon = HordeUi.Picture("Zombie", back.transform, HordeUi.Zombie, Color.white).rectTransform;
            HordeUi.Place(zombieIcon, new Vector2(0f, 0.5f), Vector2.one * 0.5f, new Vector2(62f, 0f), new Vector2(86f, 86f));
            count = HordeUi.Words("Count", back.transform, 76, TextAnchor.MiddleLeft, false);
            HordeUi.Place(count.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(122f, 0f), new Vector2(10f, 10f));
            info = HordeUi.Words("Info", safe, 22, TextAnchor.LowerLeft, true);
            info.color = new Color(1f, 1f, 1f, 0.55f);
            HordeUi.Place(info.rectTransform, Vector2.zero, Vector2.zero, new Vector2(30f, 20f), new Vector2(10f, 10f));

            // the task
            const float Wide = 620f;
            task = HordeUi.Words("Task", safe, 36, TextAnchor.MiddleCenter, true);
            HordeUi.Place(task.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -42f), new Vector2(10f, 10f));
            task.text = horde.stage.task;
            taskFill = MakeBar("Task Bar", new Vector2(0f, -88f), new Vector2(Wide, 42f), out taskImage);
            taskPart = HordeUi.Words("Part", taskFill.parent, 30, TextAnchor.MiddleCenter, true);
            HordeUi.Stretch(taskPart.rectTransform);

            // the alert
            alertFill = MakeBar("Alert Bar", new Vector2(0f, -128f), new Vector2(Wide, 20f), out alertImage);
            policeText = MakeMark("POLICE", HordeSigns.Blue, horde.stage.policeAt / horde.stage.armyAt * 0.86f);
            armyText = MakeMark("ARMY", HordeSigns.Sand, 0.86f);

            // the end
            endPanel = HordeUi.Picture("End", canvas.transform, null, new Color(0.02f, 0.03f, 0.05f, 0.72f)).rectTransform;
            HordeUi.Stretch(endPanel);
            endTitle = HordeUi.Words("Title", endPanel, 150, TextAnchor.MiddleCenter, true);
            HordeUi.Place(endTitle.rectTransform, new Vector2(0.5f, 0.68f), Vector2.one * 0.5f, Vector2.zero, new Vector2(10f, 10f));
            endText = HordeUi.Words("Text", endPanel, 46, TextAnchor.MiddleCenter, true);
            endText.lineSpacing = 1.25f;
            HordeUi.Place(endText.rectTransform, new Vector2(0.5f, 0.36f), Vector2.one * 0.5f, Vector2.zero, new Vector2(10f, 10f));
            endPanel.gameObject.SetActive(false);
        }

        RectTransform MakeBar(string barName, Vector2 at, Vector2 size, out Image fillImage)
        {
            RectTransform back = HordeUi.Picture(barName, safe, HordeUi.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.8f)).rectTransform;
            HordeUi.Place(back, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), at, size);
            fillImage = HordeUi.Picture("Fill", back, HordeUi.Rounded, Orange);
            fillImage.pixelsPerUnitMultiplier = size.y < 30f ? 2.2f : 1.3f;
            RectTransform fill = fillImage.rectTransform;
            HordeUi.Stretch(fill, 4f);
            return fill;
        }

        Text MakeMark(string label, Color color, float part)
        {
            RectTransform mark = HordeUi.Picture(label, alertFill.parent, null, color).rectTransform;
            HordeUi.Place(mark, new Vector2(part, 0.5f), Vector2.one * 0.5f, Vector2.zero, new Vector2(5f, 30f));
            Text text = HordeUi.Words("Name", mark, 24, TextAnchor.MiddleCenter, true);
            HordeUi.Place(text.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(10f, 10f));
            text.text = label;
            return text;
        }

        /// <summary>Is the end screen up for long enough to be tapped away?</summary>
        public bool AtEnd { get { return InStage && !horde.stage.Playing && horde.stage.EndedFor > 1.6f; } }

        /// <summary>Which button is under this screen point.</summary>
        public HordeButton ButtonAt(Vector2 screen)
        {
            if (AtEnd) return HordeButton.Restart;
            if (Inside(splitButton, screen)) return HordeButton.Split;
            if (Inside(moreButton, screen)) return HordeButton.More;
            if (Inside(fewerButton, screen)) return HordeButton.Fewer;
            if (Inside(demoButton, screen)) return HordeButton.Demo;
            if (Inside(modeButton, screen)) return HordeButton.Mode;
            if (Inside(areaButton, screen)) return HordeButton.Area;
            if (Inside(refillButton, screen)) return HordeButton.Refill;
            if (Inside(shadowButton, screen)) return HordeButton.Shadows;
            if (Inside(restartButton, screen)) return HordeButton.Restart;
            if (Inside(sceneButton, screen)) return HordeButton.Scene;
            if (Inside(enemyButton, screen)) return HordeButton.Enemies;
            if (Inside(policeButton, screen)) return HordeButton.Police;
            if (Inside(armyButton, screen)) return HordeButton.Army;
            if (Inside(carButton, screen)) return HordeButton.Cars;
            if (Inside(detailButton, screen)) return HordeButton.Detail;
            if (Inside(housesButton, screen)) return HordeButton.Houses;
            foreach (Extra e in extras)
            {
                if (!Inside(e.rect, screen)) continue;
                touched = e;
                return HordeButton.Extra;
            }
            return HordeButton.None;
        }

        static bool Inside(RectTransform rect, Vector2 screen)
        {
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, null, Vector4.one * -7f); // no dead gaps between them
        }

        void LateUpdate()
        {
            if (horde == null || canvas == null) return;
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
                HordeUi.FitSafe(safe);
                shownWorst = worst;
                worst = 0f;
                string cost = Mathf.RoundToInt(fps) + " fps   slowest frame " + shownWorst.ToString("0") + " ms" + (InStage ? "   " : "\n") + "horde " + horde.SimMilliseconds.ToString("0.0") + (horde.measureFullCost ? " ms (full)" : " ms") +
                    (cpu > 0.01f ? "   cpu " + cpu.ToString("0.0") : "") + (gpu > 0.01f ? "   gpu " + gpu.ToString("0.0") : "");
                info.text = InStage ? cost : "ZOMBIES  " + horde.Count + "    CIVILIANS  " + horde.Civilians + "    LOST  " + horde.Lost + "\n" + cost;
                if (areaLabel != null) areaLabel.text = horde.AreaName;
                moreLabel.text = "+" + horde.MoreStep;
                detailLabel.text = "MODEL\n" + horde.detail.ToString().ToUpperInvariant();
                if (horde.buildings != null) housesLabel.text = horde.buildings.whole ? "HOUSES\nWHOLE" : "HOUSES\nPIECES";
            }

            splitLabel.text = horde.Split ? "RALLY" : "SPLIT";
            splitImage.color = horde.Split ? Orange : Green;
            if (refillImage != null) refillImage.color = horde.refill ? On : Dark;
            if (shadowImage != null) shadowImage.color = horde.realShadows ? On : Dark;
            if (modeLabel != null) modeLabel.text = horde.control == HordeControl.Leader ? "LEADER" : "GROUP";
            if (input != null) demoImage.color = input.demo ? On : Dark;
            enemyImage.color = horde.WithEnemies ? On : Dark;
            policeImage.color = horde.withPolice ? On : Dark;
            armyImage.color = horde.withArmy ? On : Dark;
            carImage.color = horde.withCars && horde.WithEnemies ? On : Dark;
            for (int i = 0; i < extras.Count; i++)
            {
                if (extras[i].rect == null) extras[i].rect = MakeSmall(extras[i].label, 2 + i, extraRow, out extras[i].image);
                extras[i].image.color = extras[i].on() ? On : Dark;
            }
            if (InStage) ShowStage();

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

        void ShowStage()
        {
            HordeStage stage = horde.stage;
            int now = horde.Count;
            if (now != shownCount)
            {
                if (now > shownCount) grow = 1f;
                shownCount = now;
                count.text = now.ToString();
                int need = stage.Goal != null ? stage.Goal.zombiesNeeded : 1;
                bool enough = now >= need;
                taskPart.text = enough ? "BIG ENOUGH! TAKE IT" : now + " / " + need;
                taskFill.anchorMax = new Vector2(Mathf.Clamp(now / (float)need, 0.03f, 1f), 1f);
                taskImage.color = enough ? Green : Orange;
            }
            grow = Mathf.MoveTowards(grow, 0f, Time.unscaledDeltaTime * 5f);
            zombieIcon.localScale = Vector3.one * (1f + 0.16f * grow);

            HordeUi.Show(alertFill.parent, horde.WithEnemies);
            // the last piece of the bar is for "more than enough"
            float alert = stage.Alert < stage.armyAt ? stage.Alert / stage.armyAt * 0.86f : 1f;
            alertFill.anchorMax = new Vector2(Mathf.Clamp(alert, 0.02f, 1f), 1f);
            alertImage.color = stage.Level == 0 ? new Color(0.75f, 0.75f, 0.8f, 0.9f) : (stage.Level == 1 ? HordeSigns.Blue : HordeSigns.Red);
            policeText.color = stage.Level >= 1 ? HordeSigns.Blue : new Color(0.7f, 0.75f, 0.85f, 0.7f);
            armyText.color = stage.Level >= 2 ? HordeSigns.Sand : new Color(0.85f, 0.8f, 0.7f, 0.7f);

            bool end = !stage.Playing && stage.EndedFor > (stage.State == HordeStage.StageState.Won ? 1.4f : 0.7f);
            if (end == endPanel.gameObject.activeSelf) return;
            endPanel.gameObject.SetActive(end);
            if (!end) return;
            bool won = stage.State == HordeStage.StageState.Won;
            endTitle.text = won ? "CITY OVERRUN" : "WIPED OUT";
            endTitle.color = won ? HordeSigns.Green : HordeSigns.Red;
            int seconds = Mathf.RoundToInt(stage.Seconds);
            endText.text = "Time  " + seconds / 60 + ":" + (seconds % 60).ToString("00") + "\nBiggest horde  " + stage.Biggest + "\nPeople turned  " + horde.Infected + "\nZombies lost  " + horde.Lost + "   (guns " + horde.LostToGuns + ", explosions " + horde.LostToBlasts + ", cars " + horde.LostToCars + ")\nBuildings taken  " + stage.BuildingsTaken + "\n\nTAP TO PLAY AGAIN";
        }
    }
}
