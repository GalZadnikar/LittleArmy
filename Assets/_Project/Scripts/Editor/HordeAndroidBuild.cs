using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>
    /// Test APK with only the zombie horde scene. It has its own app id and name, so it installs next to Little Army instead of
    /// over it. Every player setting it touches is put back afterwards, the build number of the main game is left alone, and the
    /// project returns to the platform it was on.
    /// </summary>
    public static class HordeAndroidBuild
    {
        public const string ApkPath = "Builds/apk_ZombieHorde_test.apk";
        public const string ResultPath = "Logs/horde_apk_result.txt";
        const string AppId = "com.dawnofplay.zombiehorde";
        const string AppName = "Zombie Horde Test";
        const string StepKey = "horde_apk_step";
        const string ReturnKey = "horde_apk_return";

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (SessionState.GetInt(StepKey, 0) == 1 && EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
            {
                EditorApplication.delayCall += Continue;
            }
        }

        [MenuItem("Tools/Zombie Horde/Build Android Test APK")]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Zombie horde APK: stop play mode first.");
                return;
            }
            Note("started");
            SessionState.SetInt(ReturnKey, (int)EditorUserBuildSettings.activeBuildTarget);
            SessionState.SetInt(StepKey, 1);
            // URP keeps only the shaders of the active platform, so the project has to be on Android while it builds
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Note("switching the project to Android");
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(NamedBuildTarget.Android, BuildTarget.Android))
                {
                    SessionState.EraseInt(StepKey);
                    Note("FAILED: could not switch to Android");
                }
                EditorApplication.delayCall += Continue; // usually the scripts reload first and Resume carries on instead
                return;
            }
            EditorApplication.delayCall += Continue;
        }

        static void Continue()
        {
            if (SessionState.GetInt(StepKey, 0) != 1) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Continue;
                return;
            }
            SessionState.EraseInt(StepKey);
            string result = "FAILED";
            NamedBuildTarget android = NamedBuildTarget.Android;
            string id = PlayerSettings.GetApplicationIdentifier(android);
            string product = PlayerSettings.productName;
            bool timing = PlayerSettings.enableFrameTimingStats;
            bool bundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                Note("building");
                PlayerSettings.SetApplicationIdentifier(android, AppId);
                PlayerSettings.productName = AppName;
                PlayerSettings.enableFrameTimingStats = true; // CPU and GPU time on the HUD
                EditorUserBuildSettings.buildAppBundle = false;
                string full = Path.Combine(Path.GetDirectoryName(Application.dataPath), ApkPath);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { HordeSceneBuilder.ScenePath },
                    locationPathName = full,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None,
                });
                BuildSummary sum = report.summary;
                result = sum.result + ", errors " + sum.totalErrors + ", " + (sum.totalSize / 1048576f).ToString("0.0") + " MB, " + sum.totalTime.TotalMinutes.ToString("0.0") + " min, " + full;
            }
            catch (System.Exception e)
            {
                result = "FAILED: " + e.Message;
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(android, id);
                PlayerSettings.productName = product;
                PlayerSettings.enableFrameTimingStats = timing;
                EditorUserBuildSettings.buildAppBundle = bundle;
                AssetDatabase.SaveAssets();
            }
            Note("done: " + result);
            Debug.Log("Zombie horde APK " + result);
            BuildTarget back = (BuildTarget)SessionState.GetInt(ReturnKey, (int)BuildTarget.Android);
            if (back != BuildTarget.Android) EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(back), back);
        }

        static void Note(string text)
        {
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), ResultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, System.DateTime.Now.ToString("HH:mm:ss") + " " + text);
        }
    }
}
