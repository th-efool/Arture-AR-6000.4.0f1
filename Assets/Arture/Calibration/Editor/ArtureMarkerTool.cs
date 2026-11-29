using System;
using System.IO;
using System.Linq;
using Arture.Calibration;
using Arture.Machines.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Arture.Calibration.Editor
{
    /// <summary>
    /// Builds everything marker alignment needs:
    /// the printable marker (a QR code in a high-contrast feature border: plain QR codes track poorly), the AR reference image
    /// library, the <see cref="MarkerAlignment"/> object in the scene, and a defaults file for calibrations.
    /// Menu: Tools ▸ Arture ▸ Calibration ▸ Set Up Marker Tracking. Batch: -executeMethod Arture.Calibration.Editor.ArtureMarkerTool.SetupBatch.
    /// </summary>
    public static class ArtureMarkerTool
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string MarkerFolder = "Assets/Arture/Calibration/Markers";
        private const string LibraryPath = "Assets/Arture/Calibration/ArtureMarkers.asset";
        private const string DefaultsPath = "Assets/Resources/MachineCalibrations.json";
        private const string PrintFolder = "Builds/Markers";
        private const float DefaultMarkerWidth = 0.20f; // metres, printed width

        [MenuItem("Tools/Arture/Calibration/Set Up Marker Tracking")]
        public static void SetupMenu()
        {
            string ids = SetupAll();
            EditorUtility.DisplayDialog("Marker tracking set up",
                $"Machines: {ids}\n\nPrint each {PrintFolder}/<id>-print.png at its markerWidthMeters (default {DefaultMarkerWidth * 100:0} cm) wide, edge to edge, " +
                "and fix it flat on that machine. Then use the CAL panel in a development build to dial each machine onto the real one.", "OK");
        }

        public static void SetupBatch()
        {
            int code = 0;
            try { Debug.Log("[ArtureMarker] Set up for " + SetupAll()); }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>
        /// One marker per machine: every entry of <c>Resources/MachineCatalog.json</c> plus any machine placed in the scene.
        /// Renders markers, fills the reference library (image name = machine id, physical size = markerWidthMeters),
        /// wires the scene, adds missing calibration defaults and exports the printables. Returns the ids, comma separated.
        /// </summary>
        public static string SetupAll()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var machines = MachineCatalogEditor.LoadCatalog().Entries.Select(e => (id: e.machineId, width: e.markerWidthMeters)).ToList();
            foreach (var profile in UnityEngine.Object.FindObjectsByType<MachineProfile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string id = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID.Trim() : null;
                if (id != null && !machines.Any(m => string.Equals(m.id, id, StringComparison.OrdinalIgnoreCase))) machines.Add((id, DefaultMarkerWidth));
            }
            if (machines.Count == 0) machines.Add(("ATR-DEMO-PUMP-001", DefaultMarkerWidth));

            XRReferenceImageLibrary library = null;
            foreach (var (id, width) in machines)
            {
                Texture2D marker = CreateMarkerAsset(id, width);
                library = CreateOrUpdateLibrary(id, marker, width);
                EnsureDefaultsEntry(id, width);
                ExportPrintable(id);
            }
            AddAlignmentToScene(scene, library);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return string.Join(", ", machines.Select(m => m.id));
        }

        // ------------------------------------------------------------------ marker image

        /// <summary>QR code (payload names the machine) centred in a seeded, high-contrast pattern ARCore/ARKit can lock onto.</summary>
        public static Texture2D RenderMarker(string machineId, int size = 1024)
        {
            var px = new Color32[size * size];
            var rng = new System.Random(StableHash(machineId));
            var light = new Color32(236, 236, 236, 255);
            for (int i = 0; i < px.Length; i++) px[i] = light;

            // Feature pattern: many overlapping rectangles in four greys + diagonal bands, then a darker frame.
            Color32[] greys = { new Color32(20, 20, 24, 255), new Color32(88, 92, 104, 255), new Color32(160, 164, 176, 255), new Color32(246, 246, 246, 255) };
            for (int n = 0; n < 420; n++)
            {
                int w = rng.Next(18, 150), h = rng.Next(18, 150);
                int x = rng.Next(-w / 2, size - w / 2), y = rng.Next(-h / 2, size - h / 2);
                Fill(px, size, x, y, w, h, greys[rng.Next(greys.Length)]);
            }
            for (int band = 0; band < 14; band++)
            {
                int offset = rng.Next(-size, size);
                int thick = rng.Next(10, 44);
                var c = greys[rng.Next(2)];
                for (int y = 0; y < size; y++)
                {
                    int x0 = y + offset;
                    for (int t = 0; t < thick; t++) Set(px, size, x0 + t, y, c);
                }
            }
            Frame(px, size, 0, 0, size, size, 26, greys[0]);

            // Quiet zone + QR in the middle.
            int zone = (int)(size * 0.60f);
            int zx = (size - zone) / 2, zy = (size - zone) / 2;
            Fill(px, size, zx, zy, zone, zone, new Color32(255, 255, 255, 255));
            bool[,] qr = QrEncoder.Encode(Arture.Machines.MachineCatalog.MarkerPayload(machineId));
            int modules = qr.GetLength(0);
            int perModule = Mathf.Max(1, (int)(zone * 0.90f) / (modules + 0)); // whole pixels per module, quiet zone = the white margin
            int qrPixels = perModule * modules;
            int qx = zx + (zone - qrPixels) / 2, qy = zy + (zone - qrPixels) / 2;
            var dark = new Color32(0, 0, 0, 255);
            for (int my = 0; my < modules; my++)
            for (int mx = 0; mx < modules; mx++)
                if (qr[my, mx]) Fill(px, size, qx + mx * perModule, qy + (modules - 1 - my) * perModule, perModule, perModule, dark); // row 0 is the top

            // "TOP" triangle above the code so the print is mounted the right way up (+Z of the marker frame points here).
            int cx = size / 2, topY = size - 34;
            Fill(px, size, cx - 90, topY - 150, 180, 150, new Color32(250, 250, 250, 255)); // clean backing so the arrow always reads
            for (int row = 0; row < 90; row++)
            {
                int half = (int)(row * 0.55f);
                for (int x = cx - half; x <= cx + half; x++) Set(px, size, x, topY - row, greys[0]);
            }
            Fill(px, size, cx - 6, topY - 120, 12, 36, greys[0]);

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateMarkerAsset(string machineId, float widthMeters)
        {
            Directory.CreateDirectory(MarkerFolder);
            string path = $"{MarkerFolder}/{machineId}.png";
            var tex = RenderMarker(machineId);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.isReadable = true;                 // the AR image tools read the source pixels
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ library, scene, defaults

        private static XRReferenceImageLibrary CreateOrUpdateLibrary(string machineId, Texture2D texture, float widthMeters)
        {
            var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (library == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
                library = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            int index = -1;
            for (int i = 0; i < library.count; i++) if (library[i].name == machineId) index = i;
            if (index < 0) { library.Add(); index = library.count - 1; }

            library.SetName(index, machineId);
            library.SetTexture(index, texture, true);
            library.SetSpecifySize(index, true);
            library.SetSize(index, new Vector2(widthMeters, widthMeters));
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        private static void AddAlignmentToScene(UnityEngine.SceneManagement.Scene scene, XRReferenceImageLibrary library)
        {
            var existing = UnityEngine.Object.FindAnyObjectByType<MarkerAlignment>();
            GameObject go = existing != null ? existing.gameObject : new GameObject("Marker Alignment");
            var alignment = go.GetComponent<MarkerAlignment>() ?? go.AddComponent<MarkerAlignment>();
            var so = new SerializedObject(alignment);
            so.FindProperty("library").objectReferenceValue = library;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>Adds an identity calibration for a machine that has none yet; never touches tuned entries.</summary>
        private static void EnsureDefaultsEntry(string machineId, float widthMeters)
        {
            var root = File.Exists(DefaultsPath)
                ? (Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(DefaultsPath)))
                : new Newtonsoft.Json.Linq.JObject { ["schemaVersion"] = 1, ["machines"] = new Newtonsoft.Json.Linq.JArray() };
            // Assigning a token that already has a parent stores a copy: only assign a new array.
            if (!(root["machines"] is Newtonsoft.Json.Linq.JArray list)) { list = new Newtonsoft.Json.Linq.JArray(); root["machines"] = list; }
            if (list.Any(t => string.Equals((string)t["machineId"], machineId, StringComparison.OrdinalIgnoreCase)))
            {
                AssetDatabase.ImportAsset(DefaultsPath);
                return;
            }
            list.Add(new Newtonsoft.Json.Linq.JObject
            {
                ["machineId"] = machineId,
                ["posX"] = 0.0, ["posY"] = 0.0, ["posZ"] = 0.0,
                ["rotX"] = 0.0, ["rotY"] = 0.0, ["rotZ"] = 0.0,
                ["scale"] = 1.0,
                ["markerWidthMeters"] = Math.Round(widthMeters, 3)
            });
            Directory.CreateDirectory(Path.GetDirectoryName(DefaultsPath));
            File.WriteAllText(DefaultsPath, root.ToString(Newtonsoft.Json.Formatting.Indented) + "\n");
            AssetDatabase.ImportAsset(DefaultsPath);
        }

        private static void ExportPrintable(string machineId)
        {
            Directory.CreateDirectory(PrintFolder);
            var tex = RenderMarker(machineId, 2048);
            File.WriteAllBytes($"{PrintFolder}/{machineId}-print.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        // ------------------------------------------------------------------ pixel helpers

        private static void Fill(Color32[] px, int size, int x, int y, int w, int h, Color32 c)
        {
            for (int yy = Mathf.Max(0, y); yy < Mathf.Min(size, y + h); yy++)
            for (int xx = Mathf.Max(0, x); xx < Mathf.Min(size, x + w); xx++)
                px[yy * size + xx] = c;
        }

        private static void Set(Color32[] px, int size, int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < size && y < size) px[y * size + x] = c;
        }

        private static void Frame(Color32[] px, int size, int x, int y, int w, int h, int thickness, Color32 c)
        {
            Fill(px, size, x, y, w, thickness, c); Fill(px, size, x, y + h - thickness, w, thickness, c);
            Fill(px, size, x, y, thickness, h, c); Fill(px, size, x + w - thickness, y, thickness, h, c);
        }

        private static int StableHash(string s)
        {
            unchecked { int h = 17; foreach (char c in s ?? "") h = h * 31 + c; return h; }
        }
    }
}
