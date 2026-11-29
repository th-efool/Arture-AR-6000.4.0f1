using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Arture.Calibration.Editor;
using UnityEditor;
using UnityEngine;

namespace Arture.Machines.Editor
{
    /// <summary>
    /// Editor side of the machine catalog (<c>Assets/Resources/MachineCatalog.json</c>):
    /// <list type="bullet">
    /// <item><b>Tools ▸ Arture ▸ Machines ▸ Add Selected Prefab</b>: one click from a machine prefab to a recognisable,
    /// summonable machine (moves it under Resources/Machines if needed, writes the entry, makes its marker).</item>
    /// <item><b>Validate Catalog</b> (batch: <c>-executeMethod Arture.Machines.Editor.MachineCatalogEditor.ValidateBatch</c>):
    /// every entry has a loadable prefab with matching id, a known type, assigned parts, a calibration and a marker.</item>
    /// </list>
    /// </summary>
    public static class MachineCatalogEditor
    {
        public const string CatalogPath = "Assets/Resources/MachineCatalog.json";
        private const string MachinesFolder = "Assets/Resources/Machines";
        private const string LibraryPath = "Assets/Arture/Calibration/ArtureMarkers.asset";
        private const string CalibrationsPath = "Assets/Resources/MachineCalibrations.json";

        public static MachineCatalog LoadCatalog() =>
            MachineCatalog.Parse(File.Exists(CatalogPath) ? File.ReadAllText(CatalogPath) : "");

        public static void SaveCatalog(MachineCatalog catalog)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            File.WriteAllText(CatalogPath, catalog.ToJson() + "\n");
            AssetDatabase.ImportAsset(CatalogPath);
        }

        // ------------------------------------------------------------------ add

        [MenuItem("Tools/Arture/Machines/Add Selected Prefab To Catalog")]
        public static void AddSelected()
        {
            var prefab = Selection.activeObject as GameObject;
            string path = prefab != null ? AssetDatabase.GetAssetPath(prefab) : null;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Add machine", "Select a machine prefab in the Project window first.", "OK");
                return;
            }
            string result = AddPrefab(path, interactive: true);
            if (result != null) EditorUtility.DisplayDialog("Add machine", result, "OK");
        }

        [MenuItem("Tools/Arture/Machines/Add Selected Prefab To Catalog", true)]
        private static bool AddSelectedValidate() => Selection.activeObject is GameObject go && AssetDatabase.GetAssetPath(go).EndsWith(".prefab");

        /// <summary>Adds (or updates) the catalog entry for a prefab. Returns a human summary, or null when cancelled.</summary>
        public static string AddPrefab(string prefabPath, bool interactive)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var profile = prefab != null ? prefab.GetComponent<MachineProfile>() : null;
            if (profile == null) return "The prefab root needs a MachineProfile (and MachineInteraction). Add them, assign the parts, then try again.";
            if (prefab.GetComponent<MachineInteraction>() == null) return "The prefab root needs a MachineInteraction component.";
            if (string.IsNullOrWhiteSpace(profile.MachineID)) return "Set MachineProfile.MachineID (the asset code, e.g. ATR-CNC-002) first.";

            string resourcesPath = ResourcesPathOf(prefabPath);
            if (resourcesPath == null)
            {
                string target = $"{MachinesFolder}/{Path.GetFileName(prefabPath)}";
                if (interactive && !EditorUtility.DisplayDialog("Add machine",
                        $"The app loads machine models from a Resources folder.\n\nMove\n{prefabPath}\nto\n{target}?\n(References stay intact.)", "Move", "Cancel"))
                    return null;
                Directory.CreateDirectory(MachinesFolder);
                AssetDatabase.Refresh();
                string error = AssetDatabase.MoveAsset(prefabPath, target);
                if (!string.IsNullOrEmpty(error)) return "Could not move the prefab: " + error;
                prefabPath = target;
                resourcesPath = ResourcesPathOf(prefabPath);
            }

            var catalog = LoadCatalog();
            var existing = catalog.Get(profile.MachineID);
            var entry = existing ?? new MachineCatalogEntry();
            entry.machineId = profile.MachineID.Trim();
            if (string.IsNullOrWhiteSpace(entry.displayName)) entry.displayName = string.IsNullOrWhiteSpace(profile.Name) ? prefab.name : profile.Name;
            entry.machineType = profile.MachineType.ToString();
            entry.prefab = resourcesPath;
            if (existing == null) entry.authoredScale = 1f;
            catalog.Add(entry);
            SaveCatalog(catalog);

            string ids = ArtureMarkerTool.SetupAll();
            return $"{entry.Label} ({entry.machineId}) is in the catalog.\n\nMarkers set up for: {ids}.\nPrint Builds/Markers/{entry.machineId}-print.png at {entry.markerWidthMeters * 100:0} cm wide." +
                   "\n\nIf the model needs a size factor (like the pump's ×3), set authoredScale in MachineCatalog.json.";
        }

        /// <summary>"Assets/Resources/Machines/Pump.prefab" → "Machines/Pump"; null when not under a Resources folder.</summary>
        public static string ResourcesPathOf(string assetPath)
        {
            string p = (assetPath ?? "").Replace('\\', '/');
            int i = p.LastIndexOf("/Resources/", StringComparison.Ordinal);
            if (i < 0) return null;
            string rel = p.Substring(i + "/Resources/".Length);
            return Path.ChangeExtension(rel, null).Replace('\\', '/');
        }

        // ------------------------------------------------------------------ scene → prefab

        [MenuItem("Tools/Arture/Machines/Apply Scene Machine Components To Prefabs")]
        public static void ApplySceneComponentsMenu()
        {
            EditorUtility.DisplayDialog("Machines", ApplySceneComponents(), "OK");
        }

        public static void ApplySceneComponentsBatch()
        {
            int code = 0;
            try { Debug.Log("[MachineCatalog] " + ApplySceneComponents()); }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>
        /// Machines summoned at runtime come from the prefab, so components added only on the scene instance (e.g. the
        /// pump's MachineInteraction) must live on the prefab. Applies such added root components in the sample scene.
        /// </summary>
        public static string ApplySceneComponents()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            var applied = new List<string>();
            foreach (var profile in UnityEngine.Object.FindObjectsByType<MachineProfile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var root = profile.gameObject;
                if (!PrefabUtility.IsPartOfPrefabInstance(root)) continue;
                string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
                foreach (var added in PrefabUtility.GetAddedComponents(root))
                {
                    if (added.instanceComponent == null || added.instanceComponent.gameObject != root) continue;
                    PrefabUtility.ApplyAddedComponent(added.instanceComponent, prefabPath, InteractionMode.AutomatedAction);
                    applied.Add($"{added.instanceComponent.GetType().Name} → {prefabPath}");
                }
            }
            if (applied.Count > 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
            return applied.Count == 0 ? "Nothing to apply: prefabs already carry their components." : "Applied: " + string.Join("; ", applied);
        }

        // ------------------------------------------------------------------ validate

        [MenuItem("Tools/Arture/Machines/Validate Catalog")]
        public static void ValidateMenu()
        {
            var problems = Validate(out string report);
            Debug.Log(report);
            EditorUtility.DisplayDialog("Machine catalog", problems == 0 ? "All machines look good.\n\n" + report : $"{problems} problem(s):\n\n{report}", "OK");
        }

        public static void ValidateBatch()
        {
            int problems;
            try
            {
                problems = Validate(out string report);
                Debug.Log(report);
            }
            catch (Exception ex) { Debug.LogException(ex); problems = 1; }
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        /// <summary>Returns the number of problems; <paramref name="report"/> lists [OK]/[FAIL] lines.</summary>
        public static int Validate(out string report)
        {
            var sb = new StringBuilder("[MachineCatalog] Validation\n");
            int problems = 0;
            void Check(bool ok, string what) { sb.Append(ok ? "[OK]   " : "[FAIL] ").Append(what).Append('\n'); if (!ok) problems++; }

            var catalog = LoadCatalog();
            Check(catalog.Count > 0, $"{CatalogPath} has machines ({catalog.Count})");
            var library = AssetDatabase.LoadAssetAtPath<UnityEngine.XR.ARSubsystems.XRReferenceImageLibrary>(LibraryPath);
            string calibrations = File.Exists(CalibrationsPath) ? File.ReadAllText(CalibrationsPath) : "";

            foreach (var e in catalog.Entries)
            {
                string tag = $"{e.machineId}:";
                Check(MachineDefinitions.TryParseMachineType(e.machineType, out var type), $"{tag} machineType '{e.machineType}' is a MachineType");
                if (e.HasPrefab)
                {
                    var prefab = Resources.Load<GameObject>(e.prefab);
                    Check(prefab != null, $"{tag} prefab Resources/{e.prefab} loads");
                    if (prefab != null)
                    {
                        var profile = prefab.GetComponent<MachineProfile>();
                        Check(profile != null && prefab.GetComponent<MachineInteraction>() != null, $"{tag} prefab root has MachineProfile + MachineInteraction");
                        if (profile != null)
                        {
                            Check(string.Equals(profile.MachineID?.Trim(), e.machineId, StringComparison.OrdinalIgnoreCase), $"{tag} prefab MachineID '{profile.MachineID}' matches");
                            Check(profile.MachineType == type, $"{tag} prefab MachineType {profile.MachineType} matches the catalog");
                            int missing = (profile.Components ?? Array.Empty<MachineComponent>()).Count(c => c == null || c.GameObjectRef == null);
                            Check(missing == 0, $"{tag} every component has a GameObjectRef ({missing} missing)");
                        }
                    }
                }
                else
                {
                    sb.Append("[INFO] ").Append(tag).Append(" no prefab: must be placed in the scene.\n");
                }
                bool inLibrary = false;
                if (library != null) for (int i = 0; i < library.count; i++) if (string.Equals(library[i].name, e.machineId, StringComparison.OrdinalIgnoreCase)) inLibrary = true;
                Check(inLibrary, $"{tag} has a marker in ArtureMarkers.asset (run Set Up Marker Tracking)");
                Check(calibrations.IndexOf("\"" + e.machineId + "\"", StringComparison.OrdinalIgnoreCase) >= 0, $"{tag} has a calibration default");
            }
            report = sb.ToString();
            return problems;
        }
    }
}
