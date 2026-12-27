using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>The first screen: pick a game mode, press PLAY. What was picked last is remembered on the device.</summary>
    public class MainMenu : MonoBehaviour
    {
        public const string SceneName = "Menu";
        const string ModeKey = "ls_menu_mode", StageKey = "ls_menu_stage";

        [System.Serializable]
        public class Mode
        {
            public string id;
            [TextArea] public string text;
            [Tooltip("One scene, or one per stage.")]
            public string[] scenes = new string[0];
            public string[] stageNames = new string[0];
            [Tooltip("The stage that is picked the first time.")]
            public int firstStage;
            public RectTransform card;
            public GameObject focus;
        }

        public Mode[] modes = new Mode[0];
        public TMP_Text description;
        public GameObject stageRow;
        public Button[] stageButtons = new Button[0];
        public TMP_Text[] stageLabels = new TMP_Text[0];
        public Image[] stageBacks = new Image[0];
        public Sprite stageOn, stageOff;
        public RectTransform play;
        public CanvasGroup fade;
        public TMP_Text loading;
        public TMP_Text version;
        public AudioSource sound;
        public AudioClip click, start;

        int mode, stage;
        bool leaving;
        float playPunch, playVel;

        /// <summary>Back to the menu from anywhere.</summary>
        public static void Open()
        {
            Time.timeScale = 1f;
            if (Application.CanStreamedLevelBeLoaded(SceneName)) SceneManager.LoadScene(SceneName);
        }

        void Start()
        {
            Time.timeScale = 1f;
            mode = 0;
            string last = PlayerPrefs.GetString(ModeKey, "");
            for (int i = 0; i < modes.Length; i++) if (modes[i].id == last) mode = i;
            stage = StageOf(modes[mode]);
            if (fade != null) fade.alpha = 1f;
            if (loading != null) loading.gameObject.SetActive(false);
            TextAsset label = Resources.Load<TextAsset>("BuildLabel");
            if (version != null) version.text = label != null ? label.text.Trim() : "";
            for (int i = 0; i < modes.Length; i++)
                if (modes[i].card != null) modes[i].card.localScale = Vector3.one * (i == mode ? 1.07f : 0.97f);
            Refresh();
        }

        /// <summary>Every mode remembers its own stage.</summary>
        static int StageOf(Mode m)
        {
            return PlayerPrefs.GetInt(StageKey + "_" + m.id, m.firstStage);
        }

        public void PickMode(int index)
        {
            if (leaving || index < 0 || index >= modes.Length) return;
            // a second tap on the same card plays it
            if (index == mode && Time.unscaledTime - pickedAt < 0.4f)
            {
                Play();
                return;
            }
            pickedAt = Time.unscaledTime;
            mode = index;
            stage = StageOf(modes[mode]);
            PlayerPrefs.SetString(ModeKey, modes[mode].id);
            Sound(click);
            Refresh();
        }
        float pickedAt = -9f;

        public void PickStage(int index)
        {
            if (leaving) return;
            stage = index;
            PlayerPrefs.SetInt(StageKey + "_" + modes[mode].id, stage);
            Sound(click);
            Refresh();
        }

        void Sound(AudioClip c)
        {
            if (sound != null && c != null) sound.PlayOneShot(c);
        }

        void Refresh()
        {
            Mode m = modes[mode];
            for (int i = 0; i < modes.Length; i++) if (modes[i].focus != null) modes[i].focus.SetActive(i == mode);
            if (description != null) description.text = m.text;
            bool many = m.scenes.Length > 1;
            if (stageRow != null) stageRow.SetActive(many);
            for (int i = 0; many && i < stageButtons.Length; i++)
            {
                bool there = i < m.scenes.Length;
                stageButtons[i].gameObject.SetActive(there);
                if (!there) continue;
                stageLabels[i].text = m.stageNames[i];
                stageBacks[i].sprite = i == Mathf.Clamp(stage, 0, m.scenes.Length - 1) ? stageOn : stageOff;
            }
        }

        public void Play()
        {
            if (leaving) return;
            leaving = true;
            playVel = 9f;
            Sound(start);
            PlayerPrefs.Save();
            Mode m = modes[mode];
            StartCoroutine(Go(m.scenes[m.scenes.Length > 1 ? Mathf.Clamp(stage, 0, m.scenes.Length - 1) : 0]));
        }

        IEnumerator Go(string scene)
        {
            float t = 0f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / 0.25f;
                fade.alpha = Mathf.Clamp01(t);
                yield return null;
            }
            loading.gameObject.SetActive(true);
            yield return null;
            yield return null;
            SceneManager.LoadScene(scene);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (!leaving && fade != null && fade.alpha > 0f) fade.alpha = Mathf.MoveTowards(fade.alpha, 0f, dt * 3f);
            if (fade != null) fade.blocksRaycasts = leaving;
            for (int i = 0; i < modes.Length; i++)
            {
                if (modes[i].card == null) continue;
                float want = i == mode ? 1.07f : 0.97f;
                modes[i].card.localScale = Vector3.one * Mathf.Lerp(modes[i].card.localScale.x, want, 1f - Mathf.Exp(-16f * dt));
            }
            playPunch = MathUtil.Spring(playPunch, 0f, ref playVel, 260f, 14f, dt);
            if (play != null) play.localScale = Vector3.one * (1f + 0.025f * Mathf.Sin(Time.unscaledTime * 3.4f) + playPunch * 0.1f);
        }
    }
}
