using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Phone and tablet only, once at startup: ask for 60 frames a second (Unity's default on mobile is 30), keep the screen on,
    /// and pick the render resolution from the size of the screen. A 1080p phone renders at about 93 % (sharper than the fixed
    /// 80 % of the Mobile pipeline asset), a 1440p phone at 70 % (about 1000 lines: the extra pixels cost a lot and show little
    /// on a phone). Nothing here runs in the editor or on desktop.
    /// </summary>
    public static class MobileSetup
    {
        /// <summary>Frames per second asked for on mobile.</summary>
        public const int FrameRate = 60;
        /// <summary>Lines rendered across the short side of the screen, at most.</summary>
        public const float TargetShortSide = 1000f;
        public const float MinRenderScale = 0.7f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            if (!Application.isMobilePlatform) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = FrameRate;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            float shortSide = Mathf.Min(Screen.width, Screen.height);
            if (shortSide > 1f) urp.renderScale = Mathf.Clamp(TargetShortSide / shortSide, MinRenderScale, 1f);
        }
    }
}
