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

        /// <summary>Half the plate's depth in its own space (mesh bounds × scale), whatever mesh it uses.</summary>
        public static float PlateHalfThickness(Transform plate)
        {
            var mf = plate.GetComponent<MeshFilter>();
            float meshHalf = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.extents.z : 0.5f;
            return meshHalf * plate.localScale.z;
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
            if (Application.isBatchMode) RuntimeChecks(catalog, Check, sb);
            else sb.Append("[INFO] Runtime summon checks run in batch mode only (they use a scratch scene).\n");

            report = sb.ToString();
            return problems;
        }

        /// <summary>
        /// Summons every machine in a scratch scene the way the app does, switches between them, highlights every part,
        /// and checks that the default calibration with a marker on the machine's MarkerPlate rebuilds the authored pose.
        /// </summary>
        private static void RuntimeChecks(MachineCatalog catalog, Action<bool, string> check, StringBuilder sb)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            string savedLast = PlayerPrefs.GetString("arture.machines.last", "");
            try
            {
                var cam = new GameObject("Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
                MachineSummoner.OverrideCatalog(catalog);
                var summoner = MachineSummoner.GetOrCreate();
                var calibrations = new Arture.Calibration.CalibrationStore(Path.Combine(Path.GetTempPath(), "arture_validate_cal.json"),
                    File.Exists(CalibrationsPath) ? File.ReadAllText(CalibrationsPath) : "");
                var seen = new Dictionary<string, MachineInteraction>();

                foreach (var e in catalog.Entries.Where(x => x.HasPrefab))
                {
                    string tag = $"{e.machineId} (runtime):";
                    var m = summoner.Summon(MachineCatalog.MarkerPayload(e.machineId), false, out string err);
                    check(m != null, $"{tag} summoned from its QR payload {(err != null ? "(" + err + ")" : "")}");
                    if (m == null) continue;
                    seen[e.machineId] = m;
                    int enabled = UnityEngine.Object.FindObjectsByType<MachineInteraction>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                    check(enabled == 1 && UnityEngine.Object.FindAnyObjectByType<MachineInteraction>() == m && summoner.ActiveId == e.machineId,
                        $"{tag} it is the only enabled machine ({enabled} enabled)");

                    var comps = m.Machine_GetComponents(new Newtonsoft.Json.Linq.JObject());
                    var list = comps["components"] as Newtonsoft.Json.Linq.JArray;
                    int expected = MachineDefinitions.TryParseMachineType(e.machineType, out var type) ? Enum.GetValues(MachineDefinitions.GetComponentEnumType(type)).Length : -1;
                    check(list != null && list.Count == expected && list.All(c => c.Value<bool>("canHighlight")),
                        $"{tag} Machine_GetComponents lists {list?.Count} highlightable parts (expected {expected})");

                    int highlighted = 0;
                    var failedParts = new List<string>();
                    foreach (var c in list ?? new Newtonsoft.Json.Linq.JArray())
                    {
                        string part = c.Value<string>("component");
                        var r = m.Machine_ShowAnswer(new Newtonsoft.Json.Linq.JObject { ["component"] = part, ["answer"] = "Validation." });
                        if (r.Value<bool?>("highlighted") == true) highlighted++; else failedParts.Add(part);
                        m.ClearAnswer();
                    }
                    check(failedParts.Count == 0, $"{tag} every part highlights ({highlighted}/{list?.Count}{(failedParts.Count > 0 ? "; failed: " + string.Join(", ", failedParts) : "")})");

                    // Default calibration: a marker on the plate must put the model back at its authored pose.
                    var plate = m.transform.Find("MarkerPlate/Plate");
                    if (plate != null)
                    {
                        var authoredPos = m.transform.position;
                        var authoredRot = m.transform.rotation;
                        Vector3 plateFront = m.transform.InverseTransformPoint(plate.position) - new Vector3(0f, 0f, PlateHalfThickness(plate));
                        var local = ArtureMachineFactory.PlateMarkerPose(plateFront);
                        var markerWorld = new Pose(m.transform.TransformPoint(local.position), m.transform.rotation * local.rotation);
                        Arture.Calibration.MarkerAlignment.Compose(markerWorld, calibrations.Get(e.machineId), m.transform.localScale, out var pos, out var rot, out _);
                        float dp = Vector3.Distance(pos, authoredPos), da = Quaternion.Angle(rot, authoredRot);
                        check(dp < 0.002f && da < 0.1f, $"{tag} marker on its plate + default calibration lands on the model (Δ {dp * 1000f:0.0} mm, {da:0.00}°)");
                    }
                    else sb.Append("[INFO] ").Append(tag).Append(" no MarkerPlate (calibrate with the CAL panel).\n");
                }

                // Switching back reuses the parked instance, and every alias/spoken name resolves.
                foreach (var kv in seen)
                {
                    var again = summoner.Summon(kv.Key, false, out _);
                    check(again == kv.Value, $"{kv.Key} (runtime): switching back reuses the same instance");
                    var e = catalog.Get(kv.Key);
                    check(MachineSummoner.Resolve(e.displayName) == e && e.aliases.All(a => MachineSummoner.Resolve(a) == e),
                        $"{kv.Key} (runtime): display name and aliases resolve");
                }
                check(summoner.Summon("no-such-machine", false, out string unknownErr) == null && !string.IsNullOrEmpty(unknownErr),
                    $"unknown machine is refused with a message ('{unknownErr}')");
            }
            finally
            {
                MachineSummoner.OverrideCatalog(null);
                if (string.IsNullOrEmpty(savedLast)) PlayerPrefs.DeleteKey("arture.machines.last"); else PlayerPrefs.SetString("arture.machines.last", savedLast);
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            }
        }
    }
}
