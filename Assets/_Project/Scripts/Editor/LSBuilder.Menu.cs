using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>The first screen (27 Dec 2026): cards for the game modes, PLAY, and a squad that stands behind them. Pictures from HitMaster's GUI pack.</summary>
    public static partial class LSBuilder
    {
        public const string MenuScenePath = Root + "/Scenes/Menu.unity";
        const string GameTitle = "LITTLE SOLDIERS";

        [MenuItem("LittleSoilders/Scenes/Build Menu", priority = 31)]
        public static void BuildMenuScene()
        {
            SceneRoots r = BeginNew(MenuScenePath);

            // ---- the camera: no GameCamera here, it just looks at the squad
            Camera cam = Camera.main;
            if (cam == null) cam = Object.FindFirstObjectByType<Camera>();
            GameCamera old = cam.GetComponent<GameCamera>();
            if (old != null) Object.DestroyImmediate(old);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("7CC4EE");
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 120f;
            cam.fieldOfView = 30f;
            // the squad stands in the upper half of the picture, the cards cover the lower one
            cam.transform.SetPositionAndRotation(new Vector3(0f, 3.1f, -11.4f), Quaternion.Euler(16.5f, 0f, 0f));

            Transform set = Child("Set", r.environment, Vector3.zero).transform;
            Lit("M_Menu_Ground", Hex("8FBF5A"), 0.05f, false);
            Lit("M_Menu_Hill", Hex("79AE4E"), 0.05f, false);
            Shape("Ground", "Cube", set, new Vector3(0f, -0.5f, 14f), Vector3.zero, new Vector3(120f, 1f, 60f), Mat("M_Menu_Ground"));
            Shape("HillA", "Sphere", set, new Vector3(-15f, -3.2f, 24f), Vector3.zero, new Vector3(30f, 12f, 16f), Mat("M_Menu_Hill"));
            Shape("HillB", "Sphere", set, new Vector3(16f, -4f, 28f), Vector3.zero, new Vector3(38f, 14f, 18f), Mat("M_Menu_Hill"));
            foreach (Vector3 t in new[] { new Vector3(-7.4f, 0f, 6f), new Vector3(-9.6f, 0f, 9f), new Vector3(8f, 0f, 7f), new Vector3(10.4f, 0f, 10f), new Vector3(5.6f, 0f, 12f), new Vector3(-4.8f, 0f, 13f) })
                MenuProp("Tree_Pine" + (1 + Mathf.Abs((int)(t.x * 3f)) % 3), set, t, t.x * 40f, 1f);
            MenuProp("Tank", set, new Vector3(4.6f, 0f, 3.4f), 205f, 0.8f);
            MenuProp("Crate_Supply", set, new Vector3(-4.6f, 0f, 1.4f), 24f, 1.1f);
            MenuProp("Barrel_Explosive", set, new Vector3(-5.8f, 0f, 2f), 0f, 1f);
            MenuSoldier(set, new Vector3(0f, 0f, 0f), 180f, 0, "w_ak47", 0);
            MenuSoldier(set, new Vector3(-1.75f, 0f, 0.8f), 166f, 4, "w_pkm", 0);
            MenuSoldier(set, new Vector3(1.75f, 0f, 0.8f), 194f, 3, "w_barret", 0);

            // ---- the canvas
            BuildEventSystem(r.ui);
            var canvasGo = new GameObject("Menu", typeof(RectTransform));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(r.ui, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            Transform root = canvasGo.transform;
            var menu = canvasGo.AddComponent<MainMenu>();
            var audio = canvasGo.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            menu.sound = audio;
            menu.click = Load<AudioClip>(AudioDir + "/ls_click.wav");
            menu.start = Load<AudioClip>(AudioDir + "/ls_stepup.wav");

            TextMeshProUGUI title = Txt("Title", root, GameTitle, 108f, Color.white, TextAlignmentOptions.Center);
            Put(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -16f), new Vector2(1500f, 130f));
            title.enableVertexGradient = true;
            title.colorGradient = new VertexGradient(Hex("FFF3B0"), Hex("FFF3B0"), Hex("FFB62E"), Hex("FFB62E"));
            TextMeshProUGUI version = Txt("Version", root, "", 20f, new Color(1f, 1f, 1f, 0.75f), TextAlignmentOptions.TopRight);
            Put(version.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -24f), new Vector2(240f, 30f));
            menu.version = version;

            // ---- a dark floor behind the cards, so they and the text read on any picture
            Image floor = Img("Floor", root, null, Hex("0F2A4A", 0.94f));
            floor.rectTransform.anchorMin = Vector2.zero;
            floor.rectTransform.anchorMax = new Vector2(1f, 0f);
            floor.rectTransform.pivot = new Vector2(0.5f, 0f);
            floor.rectTransform.sizeDelta = new Vector2(0f, 372f);
            Image lip = Img("Lip", floor.transform, null, Hex("FFC22E"));
            lip.rectTransform.anchorMin = new Vector2(0f, 1f);
            lip.rectTransform.anchorMax = Vector2.one;
            lip.rectTransform.pivot = new Vector2(0.5f, 1f);
            lip.rectTransform.sizeDelta = new Vector2(0f, 7f);

            // ---- the cards
            var modes = new[]
            {
                new MainMenu.Mode { id = "royale", scenes = new[] { "BattleRoyale" }, text = "12 soldiers, one life. Start with a pistol, break crates for better guns, vests and helmets, stay out of the storm." },
                new MainMenu.Mode { id = "race", scenes = new[] { "GunRace" }, text = "Everyone against everyone. A kill gives you the next gun, a death puts you one back. First through the whole list wins." },
                new MainMenu.Mode { id = "ctf", scenes = new[] { "Game", "GameFortress", "GameRiver" }, stageNames = new[] { "THREE LANES", "FORTRESS", "HIDDEN FLAG" }, firstStage = 2, text = "Three against three. Steal their flag and bring it home, three times." },
                new MainMenu.Mode { id = "practice", scenes = new[] { "CombatTest", "Experimental" }, stageNames = new[] { "COMBAT TEST", "EXPERIMENTAL" }, text = "Try things out, nobody wins. Combat test: guns and controls against a few bots. Experimental: every gun, tank and helicopter." },
            };
            string[] names = { "BATTLE\nROYALE", "GUN\nRACE", "CAPTURE\nTHE FLAG", "PRACTICE" };
            string[] frames = { "CardFrame03_Single_Orange", "CardFrame03_Single_Purple", "CardFrame03_Single_Blue", "CardFrame03_Single_Green" };
            string[] icons = { "Icon_Crown", "Icon_Battle", "Icon_Pictoicon_Flag_0", "Icon_Target" };
            const float W = 340f, H = 330f, Gap = 34f;
            RectTransform row = UiRect("Cards", root);
            Put(row, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 372f), new Vector2(modes.Length * (W + Gap) - Gap, H));
            for (int i = 0; i < modes.Length; i++)
            {
                Image card = Img("Card " + modes[i].id, row, Gui(frames[i]), Color.white, true, true);
                Put(card.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(W * 0.5f + i * (W + Gap), 0f), new Vector2(W, H));
                Image focus = Img("Focus", card.transform, Gui("CardFrame07_Focus"), Color.white, false, true);
                Stretch(focus.rectTransform, -28f);
                Image icon = Img("Icon", card.transform, Gui(icons[i]), Color.white);
                Put(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -112f), new Vector2(168f, 168f));
                icon.preserveAspect = true;
                TextMeshProUGUI name = Txt("Name", card.transform, names[i], 42f, Color.white, TextAlignmentOptions.Center);
                Put(name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(W - 26f, 104f));
                name.lineSpacing = -18f;
                name.enableAutoSizing = true;
                name.fontSizeMin = 26f;
                name.fontSizeMax = 42f;
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = card;
                button.transition = Selectable.Transition.None;
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(menu.PickMode), i);
                modes[i].card = card.rectTransform;
                modes[i].focus = focus.gameObject;
            }
            menu.modes = modes;

            // ---- under the cards: what it is, the stages if there are any, PLAY
            TextMeshProUGUI text = Txt("Description", root, "", 32f, Color.white, TextAlignmentOptions.TopLeft);
            text.rectTransform.anchorMin = new Vector2(0f, 0f);
            text.rectTransform.anchorMax = new Vector2(1f, 0f);
            text.rectTransform.pivot = new Vector2(0f, 1f);
            text.rectTransform.offsetMin = new Vector2(84f, 92f);
            text.rectTransform.offsetMax = new Vector2(-560f, 180f);
            text.textWrappingMode = TextWrappingModes.Normal;
            menu.description = text;
            RectTransform stages = UiRect("Stages", root);
            Put(stages, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(76f, 18f), new Vector2(900f, 76f));
            menu.stageRow = stages.gameObject;
            menu.stageButtons = new Button[3];
            menu.stageLabels = new TMP_Text[3];
            menu.stageBacks = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                Button b = GuiButton("Stage" + (i + 1), stages, "Button01_145_BlueGray", "STAGE", 27f, new Vector2(0f, 0.5f), new Vector2(145f + i * 300f, 0f), new Vector2(288f, 84f));
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(b.onClick, new UnityEngine.Events.UnityAction<int>(menu.PickStage), i);
                menu.stageButtons[i] = b;
                menu.stageLabels[i] = b.GetComponentInChildren<TextMeshProUGUI>();
                menu.stageBacks[i] = b.GetComponent<Image>();
            }
            menu.stageOn = Gui("Button01_145_Blue");
            menu.stageOff = Gui("Button01_145_BlueGray");
            Button play = GuiButton("Play", root, "Button01_195_Yellow", "PLAY", 82f, new Vector2(1f, 0f), new Vector2(-292f, 102f), new Vector2(440f, 158f));
            UnityEditor.Events.UnityEventTools.AddPersistentListener(play.onClick, new UnityEngine.Events.UnityAction(menu.Play));
            menu.play = (RectTransform)play.transform;

            // ---- DEBUG here too: every scene (also the modes that have no card), controls, fog, bots...
            BuildDebugPanel(root, canvasGo, null);
            foreach (string gone in new[] { "MenuButton", "BuildLabel" })
            {
                Transform t = root.Find(gone);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }
            RectTransform debugButton = (RectTransform)root.Find("DebugButton");
            debugButton.anchoredPosition = new Vector2(-36f, -58f);
            debugButton.sizeDelta = new Vector2(150f, 56f);

            Image fade = Img("Fade", root, null, Hex("0B1D35"));
            Stretch(fade.rectTransform);
            fade.raycastTarget = true;
            menu.fade = fade.gameObject.AddComponent<CanvasGroup>();
            menu.fade.alpha = 0f;
            menu.fade.blocksRaycasts = false;
            TextMeshProUGUI loading = Txt("Loading", fade.transform, "LOADING...", 64f, Color.white, TextAlignmentOptions.Center);
            Stretch(loading.rectTransform);
            menu.loading = loading;
            EndScene(r);
        }

        /// <summary>Only the looks of a prefab: no scripts, no physics.</summary>
        static GameObject MenuProp(string prefab, Transform parent, Vector3 at, float yaw, float scale)
        {
            GameObject src = Prefab(prefab);
            if (src == null) return null;
            var go = (GameObject)Object.Instantiate(src, parent);
            go.name = prefab;
            Strip(go);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            Transform ring = go.transform.Find("Ring");
            if (ring != null) Object.DestroyImmediate(ring.gameObject);
            return go;
        }

        static void Strip(GameObject go)
        {
            // twice: some components need others and cannot go first
            for (int pass = 0; pass < 2; pass++)
            {
                MonoBehaviour[] scripts = go.GetComponentsInChildren<MonoBehaviour>(true);
                // last added first: a script is always added after what it needs
                for (int i = scripts.Length - 1; i >= 0; i--) if (scripts[i] != null) Object.DestroyImmediate(scripts[i]);
                foreach (Joint j in go.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
                foreach (Rigidbody b in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(b);
                foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }
        }

        static void MenuSoldier(Transform parent, Vector3 at, float yaw, int look, string gun, int animSet)
        {
            Transform hand;
            GameObject[][] looks;
            GameObject holder = Child("Soldier " + gun, parent, at);
            holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            GameObject model = BuildSoldierModel(LookPrefabs("TTS_Camo_Jungle", "TTS_Camo_Jungle_"), holder.transform, out hand, out looks);
            if (model == null) return;
            foreach (GameObject[] l in looks) foreach (GameObject p in l) if (p != null) p.SetActive(false);
            foreach (GameObject p in looks[Mathf.Clamp(look, 0, looks.Length - 1)]) if (p != null) p.SetActive(true);
            for (int i = 0; hand != null && i < hand.childCount; i++) hand.GetChild(i).gameObject.SetActive(hand.GetChild(i).name == gun);
        }
    }
}
