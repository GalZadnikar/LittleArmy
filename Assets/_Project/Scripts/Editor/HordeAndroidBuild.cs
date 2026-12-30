using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.HordeEditor
{
    /// <summary>
    /// Debug APK (development build) with only the zombie horde scenes: stage 1, which it starts with, and the test areas. It has
    /// its own app id and name, so it installs next to Little Army instead of over it. The scene list of the project is not
    /// changed, every player setting it touches is put back afterwards, the build number of the main game is left alone, and
    /// the project returns to the platform it was on. Should Unity freeze or be closed in the middle of a build, all of this
    /// is put back the next time the project is opened: the old values wait in a file until then.
    /// </summary>
    public static class HordeAndroidBuild
    {
        public const string ApkPath = "Builds/apk_ZombieHorde_debug.apk";
        public const string ResultPath = "Logs/horde_apk_result.txt";
        const string OldValuesPath = "Logs/horde_apk_old_values.txt";
        const string AppId = "com.dawnofplay.zombiehorde";
        const string AppName = "Zombie Horde Test";
        const string StepKey = "horde_apk_step";
        const string ReturnKey = "horde_apk_return";
        static double calmSince;

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            if (SessionState.GetInt(StepKey, 0) == 1)
            {
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android) WaitForCalm();
            }
            else if (File.Exists(Full(OldValuesPath))) EditorApplication.update += CleanUp; // not delayCall: that waits until Unity is in front
        }

        /// <summary>The build starts when the editor has had nothing to do for three seconds, not in the middle of loading after the switch.</summary>
        static void WaitForCalm()
        {
            calmSince = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Calm;
            EditorApplication.update += Calm;
        }

        static void Calm()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) calmSince = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - calmSince < 3.0) return;
            EditorApplication.update -= Calm;
            Continue();
        }

        [MenuItem("Tools/Zombie Horde/Build Android Debug APK")]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Zombie horde APK: stop play mode first.");
                return;
            }
            Note("started");
            if (File.Exists(Full(OldValuesPath))) PutBack(); // left over from a build that was interrupted
            SessionState.SetInt(ReturnKey, (int)EditorUserBuildSettings.activeBuildTarget);
            SessionState.SetInt(StepKey, 1);
            Remember(EditorUserBuildSettings.activeBuildTarget);
            // URP keeps only the shaders of the active platform, so the project has to be on Android while it builds
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Note("switching the project to Android");
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(NamedBuildTarget.Android, BuildTarget.Android))
                {
                    SessionState.EraseInt(StepKey);
                    File.Delete(Full(OldValuesPath));
                    Note("FAILED: could not switch to Android");
                    return;
                }
                WaitForCalm(); // usually the scripts reload first and Resume carries on instead
                return;
            }
            WaitForCalm();
        }

        /// <summary>Writes down what a build is about to change, and which Unity does it.</summary>
        static void Remember(BuildTarget platform)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(OldValuesPath)));
            File.WriteAllLines(Full(OldValuesPath), new[]
            {
                System.Diagnostics.Process.GetCurrentProcess().Id.ToString(), platform.ToString(), PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                PlayerSettings.productName, PlayerSettings.enableFrameTimingStats.ToString(), EditorUserBuildSettings.buildAppBundle.ToString(),
            });
        }

        /// <summary>Puts the settings back the way they were before the build.</summary>
        static void PutBack()
        {
            string[] old = File.ReadAllLines(Full(OldValuesPath));
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, old[2]);
            PlayerSettings.productName = old[3];
            PlayerSettings.enableFrameTimingStats = bool.Parse(old[4]);
            EditorUserBuildSettings.buildAppBundle = bool.Parse(old[5]);
            AssetDatabase.SaveAssets();
            File.Delete(Full(OldValuesPath));
        }

        /// <summary>The last build never came to its end, Unity froze or was closed: put everything back now.</summary>
        static void CleanUp()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer) return;
            EditorApplication.update -= CleanUp;
            if (!File.Exists(Full(OldValuesPath))) return;
            string[] old = File.ReadAllLines(Full(OldValuesPath));
            if (StillRuns(int.Parse(old[0]))) return;
            PutBack();
            Note("the last build was interrupted, the settings of the project are put back");
            Debug.LogWarning("Zombie horde APK: Unity was closed or froze during the last build. App id, name and platform of the project are put back now.");
            BuildTarget back = (BuildTarget)System.Enum.Parse(typeof(BuildTarget), old[1]);
            if (back != EditorUserBuildSettings.activeBuildTarget) EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(back), back);
        }

        /// <summary>Is the other Unity that started the build still there?</summary>
        static bool StillRuns(int id)
        {
            if (id == System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            try
            {
                System.Diagnostics.Process other = System.Diagnostics.Process.GetProcessById(id);
                return !other.HasExited && other.ProcessName == "Unity";
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        static string Full(string path)
        {
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), path);
        }

        static void Continue()
        {
            if (SessionState.GetInt(StepKey, 0) != 1) return;
            SessionState.EraseInt(StepKey);
            string result = "FAILED";
            try
            {
                Note("building");
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppId);
                PlayerSettings.productName = AppName;
                PlayerSettings.enableFrameTimingStats = true; // CPU and GPU time on the HUD
                EditorUserBuildSettings.buildAppBundle = false;
                string full = Full(ApkPath);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { HordeStageBuilder.ScenePath, HordeSceneBuilder.ScenePath },
                    locationPathName = full,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.Development,
                });
                BuildSummary sum = report.summary;
                bool good = sum.result == BuildResult.Succeeded && File.Exists(full);
                result = sum.result + (good ? ", " + (new FileInfo(full).Length / 1048576f).ToString("0.0") + " MB, " : ", errors " + sum.totalErrors + ", ") + sum.totalTime.TotalMinutes.ToString("0.0") + " min, " + full;
            }
            catch (System.Exception e)
            {
                result = "FAILED: " + e.Message;
            }
            finally
            {
                PutBack();
            }
            Note("done: " + result);
            Debug.Log("Zombie horde APK " + result);
            BuildTarget back = (BuildTarget)SessionState.GetInt(ReturnKey, (int)BuildTarget.Android);
            if (back != BuildTarget.Android) EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(back), back);
        }

        static void Note(string text)
        {
            string file = Full(ResultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, System.DateTime.Now.ToString("HH:mm:ss") + " " + text);
        }
    }
}
