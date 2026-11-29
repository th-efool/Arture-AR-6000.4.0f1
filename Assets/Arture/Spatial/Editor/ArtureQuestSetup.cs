using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;

namespace Arture.Spatial.Editor
{
    /// <summary>
    /// Meta Quest target (Memory/05 §10). Quest and phones share the Android build target, and XR Plug-in Management
    /// keeps one loader list per target, so Android is switched between "Quest (OpenXR)" and "Phone (ARCore)".
    /// <list type="number">
    /// <item>Install Quest packages: Unity OpenXR, Unity OpenXR: Meta (AR Foundation on Quest: passthrough, planes,
    /// anchors) and XR Hands (bare-hand input for XRI). Package Manager picks the versions that match this editor.</item>
    /// <item>Enable Meta Quest OpenXR features (Quest support, Touch controllers, hand tracking, the Meta AR features).</item>
    /// <item>Switch Android to Quest or back to Phone before building.</item>
    /// </list>
    /// Batch mode: <c>-executeMethod Arture.Spatial.Editor.ArtureQuestSetup.InstallPackagesBatch</c>, then
    /// <c>-executeMethod Arture.Spatial.Editor.ArtureQuestSetup.ConfigureFeaturesBatch</c>.
    /// </summary>
    public static class ArtureQuestSetup
    {
        private static readonly string[] QuestPackages = { "com.unity.xr.openxr", "com.unity.xr.meta-openxr", "com.unity.xr.hands" };
        private const string OpenXRLoader = "UnityEngine.XR.OpenXR.OpenXRLoader";
        private const string ARCoreLoader = "UnityEngine.XR.ARCore.ARCoreLoader";

        private static AddAndRemoveRequest _request;
        private static bool _exitWhenDone;

        [MenuItem("Tools/Arture/Quest/1. Install Quest Packages", priority = 10)]
        public static void InstallPackages()
        {
            if (_request != null && !_request.IsCompleted) { Debug.Log("[ArtureQuestSetup] Install already running."); return; }
            Debug.Log("[ArtureQuestSetup] Adding " + string.Join(", ", QuestPackages));
            _request = Client.AddAndRemove(QuestPackages, null);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private const string BatchExitKey = "Arture.QuestSetup.ExitAfterInstall";

        public static void InstallPackagesBatch()
        {
            if (QuestPackagesPresent()) { Debug.Log("[ArtureQuestSetup] Quest packages already installed."); EditorApplication.Exit(0); return; }
            _exitWhenDone = true;
            // Adding packages recompiles and reloads the domain, which wipes statics; this flag survives the reload.
            SessionState.SetBool(BatchExitKey, true);
            InstallPackages();
        }

        [InitializeOnLoadMethod]
        private static void ExitAfterReloadIfBatchInstallFinished()
        {
            if (!SessionState.GetBool(BatchExitKey, false) || !QuestPackagesPresent()) return;
            SessionState.EraseBool(BatchExitKey);
            Debug.Log("[ArtureQuestSetup] Quest packages installed; exiting batch mode.");
            EditorApplication.delayCall += () => EditorApplication.Exit(0);
        }

        private static bool QuestPackagesPresent()
        {
            var installed = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p => p.name).ToArray();
            return QuestPackages.All(installed.Contains);
        }

        private static void Poll()
        {
            if (_request == null || !_request.IsCompleted) return;
            EditorApplication.update -= Poll;
            bool ok = _request.Status == StatusCode.Success;
            if (ok) Debug.Log("[ArtureQuestSetup] Installed: " + string.Join(", ", _request.Result.Where(p => QuestPackages.Contains(p.name)).Select(p => p.name + "@" + p.version)));
            else Debug.LogError("[ArtureQuestSetup] Package install failed: " + _request.Error?.message);
            if (_exitWhenDone) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tools/Arture/Quest/2. Enable Meta Quest OpenXR Features", priority = 11)]
        public static void ConfigureFeatures()
        {
            int changed = EnableQuestFeatures(out string report);
            Debug.Log($"[ArtureQuestSetup] Meta Quest features: {changed} enabled now.\n{report}");
        }

        public static void ConfigureFeaturesBatch()
        {
            int changed = -1;
            try { changed = EnableQuestFeatures(out string report); Debug.Log("[ArtureQuestSetup] " + report); }
            catch (Exception ex) { Debug.LogException(ex); }
            EditorApplication.Exit(changed >= 0 ? 0 : 1);
        }

        /// <summary>
        /// Logs every OpenXR project-validation issue for Android and applies the automatic fixes (the same as the
        /// "Fix All" button in Project Validation). Returns how many were fixed. Errors left over are logged.
        /// </summary>
        [MenuItem("Tools/Arture/Quest/Fix OpenXR Validation Issues")]
        public static int FixValidationIssues()
        {
            var issues = new System.Collections.Generic.List<UnityEngine.XR.OpenXR.Features.OpenXRFeature.ValidationRule>();
            UnityEditor.XR.OpenXR.OpenXRProjectValidation.GetCurrentValidationIssues(issues, BuildTargetGroup.Android);
            int fixedCount = 0;
            foreach (var rule in issues)
            {
                Debug.Log($"[ArtureQuestSetup] validation {(rule.error ? "ERROR" : "warning")}: {rule.message}");
                if (rule.fixIt != null && rule.fixItAutomatic)
                {
                    try { rule.fixIt(); fixedCount++; Debug.Log("[ArtureQuestSetup]   fixed: " + rule.fixItMessage); }
                    catch (Exception ex) { Debug.LogWarning("[ArtureQuestSetup]   fix failed: " + ex.Message); }
                }
                else if (rule.error) Debug.LogWarning("[ArtureQuestSetup]   needs manual fix: " + rule.fixItMessage);
            }
            AssetDatabase.SaveAssets();
            return fixedCount;
        }

        [MenuItem("Tools/Arture/Quest/Switch Android to Quest (OpenXR)", priority = 30)]
        public static void UseQuest()
        {
            var manager = AndroidManager();
            if (manager == null) return;
            XRPackageMetadataStore.RemoveLoader(manager, ARCoreLoader, BuildTargetGroup.Android);
            bool ok = XRPackageMetadataStore.AssignLoader(manager, OpenXRLoader, BuildTargetGroup.Android);
            EnableQuestFeatures(out _);
            FixValidationIssues();
            AssetDatabase.SaveAssets();
            Debug.Log(ok
                ? "[ArtureQuestSetup] Android now builds for Meta Quest (OpenXR). The spatial presenter and procedure HUD switch to the headset layout automatically."
                : "[ArtureQuestSetup] Could not assign the OpenXR loader. Run 'Install Quest Packages' first.");
        }

        [MenuItem("Tools/Arture/Quest/Switch Android to Phone (ARCore)", priority = 31)]
        public static void UsePhone()
        {
            var manager = AndroidManager();
            if (manager == null) return;
            XRPackageMetadataStore.RemoveLoader(manager, OpenXRLoader, BuildTargetGroup.Android);
            bool ok = XRPackageMetadataStore.AssignLoader(manager, ARCoreLoader, BuildTargetGroup.Android);
            AssetDatabase.SaveAssets();
            Debug.Log(ok ? "[ArtureQuestSetup] Android now builds for phones (ARCore)." : "[ArtureQuestSetup] Could not assign the ARCore loader.");
        }

        private static UnityEngine.XR.Management.XRManagerSettings AndroidManager()
        {
            var perTarget = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (perTarget == null || perTarget.Manager == null)
            {
                Debug.LogError("[ArtureQuestSetup] No XR Plug-in Management settings for Android. Open Project Settings ▸ XR Plug-in Management once.");
                return null;
            }
            return perTarget.Manager;
        }

        /// <summary>
        /// Enables the OpenXR features Quest needs, by type name (reflection keeps this file compiling before the
        /// OpenXR package is installed). Returns how many were switched on.
        /// </summary>
        private static int EnableQuestFeatures(out string report)
        {
            var settingsType = Type.GetType("UnityEngine.XR.OpenXR.OpenXRSettings, Unity.XR.OpenXR");
            if (settingsType == null) { report = "OpenXR is not installed yet (run step 1)."; return 0; }
            var get = settingsType.GetMethod("GetSettingsForBuildTargetGroup", BindingFlags.Public | BindingFlags.Static);
            var settings = get?.Invoke(null, new object[] { BuildTargetGroup.Android }) as UnityEngine.Object;
            if (settings == null) { report = "No OpenXR settings for Android yet. Open Project Settings ▸ XR Plug-in Management ▸ OpenXR once."; return 0; }

            var getFeatures = settingsType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "GetFeatures" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
            var features = getFeatures?.Invoke(settings, null) as Array;
            if (features == null) { report = "OpenXR settings returned no features."; return 0; }

            int changed = 0;
            var lines = new System.Text.StringBuilder();
            foreach (var f in features)
            {
                if (f == null) continue;
                var type = f.GetType();
                bool wanted =
                    type.Name == "MetaQuestFeature" ||
                    type.Name == "OculusTouchControllerProfile" ||
                    type.Name == "MetaQuestTouchPlusControllerProfile" ||
                    type.Name == "HandTracking" ||
                    type.Name == "MetaHandTrackingAim" ||
                    type.Name == "HandInteractionProfile" ||
                    (type.Namespace ?? "").StartsWith("UnityEngine.XR.OpenXR.Features.Meta", StringComparison.Ordinal);
                if (!wanted) continue;
                var enabledProp = type.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
                if (enabledProp == null) continue;
                bool was = (bool)enabledProp.GetValue(f);
                if (!was) { enabledProp.SetValue(f, true); changed++; EditorUtility.SetDirty((UnityEngine.Object)f); }
                lines.AppendLine($"  {(was ? "already on" : "enabled")}: {type.Name}");
            }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            report = lines.Length > 0 ? lines.ToString() : "No Meta features found (is com.unity.xr.meta-openxr installed?).";
            return changed;
        }
    }
}
