using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    public static partial class LSBuilder
    {
        /// <summary>
        /// Name of the phone build: apk_LittleSolders_v{version}b{build}, for example apk_LittleSolders_v1b1.
        /// Version = Player Settings > Version, build = the Android bundle version code, which counts up by one after
        /// every build that succeeded: the next one is b2, then b3...
        /// </summary>
        public static string ApkName
        {
            get { return "apk_LittleSolders_v" + PlayerSettings.bundleVersion + "b" + PlayerSettings.Android.bundleVersionCode; }
        }

        /// <summary>Where the phone build goes, next to the Assets folder.</summary>
        public static string ApkPath { get { return "Builds/" + ApkName + ".apk"; } }

        /// <summary>Read by the game and shown under the DEBUG button, so a screenshot tells which build it came from.</summary>
        const string BuildLabelPath = Root + "/Resources/BuildLabel.txt";

        const string ResumeKey = "ls_build_apk_after_switch";

        [InitializeOnLoadMethod]
        static void ResumeApkBuild()
        {
            if (!SessionState.GetBool(ResumeKey, false) || EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
            SessionState.EraseBool(ResumeKey);
            EditorApplication.delayCall += BuildAndroidApkMenu;
        }

        [MenuItem("LittleSoilders/Build Android APK")]
        public static void BuildAndroidApkMenu()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android && !EditorApplication.isPlaying)
            {
                // the switch reloads the scripts; ResumeApkBuild carries on afterwards
                SessionState.SetBool(ResumeKey, true);
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android)) SessionState.EraseBool(ResumeKey);
                return;
            }
            string report = BuildAndroidApk();
            Debug.Log("[LittleSoilders] " + report);
            EditorUtility.DisplayDialog("LittleSoilders", report, "OK");
        }

        /// <summary>
        /// Builds the APK (see <see cref="ApkName"/>) from the scenes of the build list (every mode, the Experimental scene and the
        /// Level Builder levels, so all of them can be reached from the SCENES tab on the phone).
        /// Unity switches the project to Android for this. Returns one line saying how it went.
        /// </summary>
        public static string BuildAndroidApk()
        {
            if (EditorApplication.isPlaying) return "Stop play mode first.";
            // URP picks the pipeline asset (and strips shaders) for the ACTIVE platform. Building for Android while the editor is on
            // Windows ships the PC pipeline's shaders only, and the phone shows nothing but the grey camera background.
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return "Switch the project to Android first (the menu item does it).";
            string root = Path.GetDirectoryName(Application.dataPath);
            string apk = ApkPath;
            string full = Path.Combine(root, apk);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            Directory.CreateDirectory(Path.GetDirectoryName(BuildLabelPath));
            File.WriteAllText(BuildLabelPath, "v" + PlayerSettings.bundleVersion + " b" + PlayerSettings.Android.bundleVersionCode);
            AssetDatabase.ImportAsset(BuildLabelPath);
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            EditorUserBuildSettings.buildAppBundle = false;
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = full,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary sum = report.summary;
            if (sum.result != BuildResult.Succeeded) return "Android build " + sum.result + ": " + sum.totalErrors + " errors (see the Console).";
            // the next build gets the next number
            PlayerSettings.Android.bundleVersionCode++;
            AssetDatabase.SaveAssets();
            return "Android build OK: " + apk + ", " + (sum.totalSize / (1024f * 1024f)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB, " +
                   sum.totalTime.TotalMinutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " min, " + scenes.Length + " scenes.";
        }
    }
}
