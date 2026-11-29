using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Arture.Spatial.Editor
{
    /// <summary>
    /// Android builds. Phone = ARCore (the default Android setup). Quest = OpenXR + Meta, built by temporarily switching
    /// the Android loader and min SDK, then restoring the phone setup so the project stays phone-ready.
    /// Batch: <c>-executeMethod Arture.Spatial.Editor.ArtureBuild.BuildPhone</c> / <c>.BuildQuest</c>. Output: Builds/Android/.
    /// </summary>
    public static class ArtureBuild
    {
        private const string OutDir = "Builds/Android";

        [MenuItem("Tools/Arture/Build/Android Phone APK (ARCore)", priority = 50)]
        public static void BuildPhone() => Run(() => Build("Arture-phone.apk"));

        [MenuItem("Tools/Arture/Build/Meta Quest APK (OpenXR)", priority = 51)]
        public static void BuildQuest()
        {
            Run(() =>
            {
                int minSdk = (int)PlayerSettings.Android.minSdkVersion;
                try
                {
                    ArtureQuestSetup.UseQuest();
                    if ((int)PlayerSettings.Android.minSdkVersion < 32) PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32; // Horizon OS
                    return Build("Arture-quest.apk");
                }
                finally
                {
                    PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)minSdk;
                    ArtureQuestSetup.UsePhone();
                    AssetDatabase.SaveAssets();
                }
            });
        }

        private static void Run(Func<bool> build)
        {
            bool ok = false;
            try { ok = build(); }
            catch (Exception ex) { Debug.LogException(ex); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Build(string fileName)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            Directory.CreateDirectory(OutDir);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(OutDir, fileName),
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            EditorUserBuildSettings.buildAppBundle = false;
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[ArtureBuild] {fileName}: {s.result}, {s.totalSize / (1024f * 1024f):F1} MB, {s.totalErrors} errors, {s.totalTime:mm\\:ss}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
