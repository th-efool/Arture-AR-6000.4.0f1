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

        /// <summary>Development build: shows the CAL calibration panel (Debug.isDebugBuild) for aligning the machine to its marker.</summary>
        [MenuItem("Tools/Arture/Build/Android Phone APK - calibration debug (development)", priority = 52)]
        public static void BuildPhoneCalibration() => Run(() => Build("Arture-phone-calibration.apk", BuildOptions.Development));

        [MenuItem("Tools/Arture/Build/Meta Quest APK (OpenXR)", priority = 51)]
        public static void BuildQuest()
        {
            Run(() =>
            {
                // The Quest switch applies OpenXR validation fixes (landscape only, Vulkan, min SDK, latency): remember the phone
                // values and put them back afterwards so phone builds stay portrait/GLES.
                int minSdk = (int)PlayerSettings.Android.minSdkVersion;
                var orientation = PlayerSettings.defaultInterfaceOrientation;
                bool useDefaultApis = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
                var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
                try
                {
                    ArtureQuestSetup.UseQuest();
                    if ((int)PlayerSettings.Android.minSdkVersion < 32) PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32; // Horizon OS
                    return Build("Arture-quest.apk");
                }
                finally
                {
                    PlayerSettings.defaultInterfaceOrientation = orientation;
                    PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, useDefaultApis);
                    if (!useDefaultApis) PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, apis);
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

        /// <summary>
        /// Unity's embedded SDK ships without cmdline-tools on some installs ("Android SDK not found"). If so and
        /// ANDROID_HOME / the default user SDK has them, point Unity at that SDK (JDK and NDK stay embedded).
        /// </summary>
        private static void EnsureAndroidSdk()
        {
            var settingsType = Type.GetType("UnityEditor.Android.AndroidExternalToolsSettings, UnityEditor.Android.Extensions");
            var prop = settingsType?.GetProperty("sdkRootPath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (prop == null) return;

            EnsureNdk(settingsType);
            string current = prop.GetValue(null) as string;
            if (!string.IsNullOrEmpty(current) && File.Exists(Path.Combine(current, "cmdline-tools", "latest", "bin", "sdkmanager.bat"))) return;

            string[] candidates =
            {
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
            };
            foreach (var c in candidates)
            {
                if (string.IsNullOrEmpty(c) || !File.Exists(Path.Combine(c, "cmdline-tools", "latest", "bin", "sdkmanager.bat"))) continue;
                prop.SetValue(null, c);
                Debug.Log("[ArtureBuild] Using Android SDK at " + c);
                return;
            }
            Debug.LogWarning("[ArtureBuild] No Android SDK with cmdline-tools found; the build will likely fail. Install them via Android Studio or Unity Hub.");
        }

        /// <summary>
        /// Some Unity installs have the Android SDK/JDK module but no NDK. Use the embedded NDK if present, otherwise
        /// the newest r27 NDK installed in the SDK (sdk/ndk/27.x, e.g. via sdkmanager "ndk;27.2.12479018").
        /// </summary>
        private static void EnsureNdk(Type settingsType)
        {
            var p = settingsType.GetProperty("ndkRootPath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (p == null) return;
            string current = p.GetValue(null) as string;
            if (!string.IsNullOrEmpty(current) && File.Exists(Path.Combine(current, "source.properties"))) return;

            string embedded = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer", "NDK");
            if (File.Exists(Path.Combine(embedded, "source.properties"))) { p.SetValue(null, embedded); return; }

            var sdkProp = settingsType.GetProperty("sdkRootPath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            string sdk = sdkProp?.GetValue(null) as string;
            string ndkDir = string.IsNullOrEmpty(sdk) ? null : Path.Combine(sdk, "ndk");
            if (ndkDir == null || !Directory.Exists(ndkDir)) return;
            string best = Directory.GetDirectories(ndkDir, "27.*").Where(d => File.Exists(Path.Combine(d, "source.properties"))).OrderByDescending(d => d).FirstOrDefault();
            if (best == null) return;
            p.SetValue(null, best);
            Debug.Log("[ArtureBuild] Using Android NDK at " + best);
        }

        private static bool Build(string fileName, BuildOptions buildOptions = BuildOptions.None)
        {
            EnsureAndroidSdk();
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
                options = buildOptions
            };
            EditorUserBuildSettings.buildAppBundle = false;
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[ArtureBuild] {fileName}: {s.result}, {s.totalSize / (1024f * 1024f):F1} MB, {s.totalErrors} errors, {s.totalTime:mm\\:ss}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
