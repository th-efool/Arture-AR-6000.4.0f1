using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Arture.Procedures;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace Arture.Spatial.Editor
{
    /// <summary>
    /// Renders the spatial indicators on the water pump to PNGs for visual review, through the real tool code paths,
    /// for both mediums (phone portrait, headset eye view). Menu: Tools ▸ Arture ▸ Spatial Snapshots, or batch:
    /// <c>-executeMethod Arture.Spatial.Editor.SpatialSnapshotHarness.RunBatch -shotsDir &lt;folder&gt;</c> (needs graphics, not -nographics).
    /// </summary>
    public static class SpatialSnapshotHarness
    {
        private const string PumpPrefab = "Assets/Resources/Machines/WaterPump.prefab";

        [MenuItem("Tools/Arture/Spatial Snapshots (render PNGs)")]
        public static void RunFromMenu() => Run(Path.GetFullPath("Temp/SpatialShots"));

        public static void RunBatch()
        {
            string dir = Path.GetFullPath("Temp/SpatialShots");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotsDir") dir = args[i + 1];
            int code = 0;
            try { Run(dir); }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            EditorApplication.Exit(code);
        }

        private sealed class Rig
        {
            public GameObject Pump;
            public MachineInteraction Machine;
            public Camera Camera;
            public RenderTexture Target;
            public Bounds PumpBounds;
        }

        public static void Run(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = BuildRig();
            var image = LoadSampleImage();

            // ---------------- phone portrait (handheld, 1.1 m from the pump)
            Shot(rig, dir, "phone_1_answer", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, () =>
            {
                rig.Machine.Machine_ShowAnswer(new JObject
                {
                    ["component"] = "Impeller",
                    ["answer"] = "The impeller spins with the shaft and flings water outward into the volute, turning speed into pressure. " +
                                 "Inspect the vane tips for erosion and the hub for cracks before refitting.\n\nRetrieved references:\nPump_Manual.pdf · Page 14"
                });
            });
            Shot(rig, dir, "phone_2_guidance", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, () =>
            {
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "electrical", ["component"] = "MotorTerminalBox" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "arrow", ["variant"] = "tighten", ["component"] = "CouplingGuard", ["label"] = "Tighten" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "press", ["component"] = "DischargeFlange" });
                SpatialTools.ShowText(new JObject { ["title"] = "Isolate first", ["text"] = "Switch off and lock the motor supply before opening the terminal box.", ["type"] = "warning", ["component"] = "MotorTerminalBox" });
            });
            Shot(rig, dir, "phone_3_media_confirm", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, () =>
            {
                var media = SpatialPresenter.Instance.ShowMedia(new MediaSpec { Channel = SpatialChannels.Media, Caption = "Closed impeller", Items = { new MediaItem { Url = "local://sample", Credit = "Sample image · Wikimedia Commons" } } });
                if (media != null && image != null) media.ShowTexture(image, "Sample image · CC BY-SA · Wikimedia Commons");
                SpatialTools.OpenWeb(new JObject { ["url"] = "https://www.example.com/pump-seal-guide", ["reason"] = "Step-by-step mechanical seal replacement guide." });
            });

            // ---------------- headset eye view (standing, 1.4 m from the pump on a stand)
            Shot(rig, dir, "headset_1_answer", SpatialMedium.Headset, 1920, 1080, 72f, HeadsetView, () =>
            {
                rig.Machine.Machine_ShowAnswer(new JObject
                {
                    ["component"] = "Impeller",
                    ["answer"] = "The impeller spins with the shaft and flings water outward into the volute, turning speed into pressure. " +
                                 "Inspect the vane tips for erosion and the hub for cracks before refitting.\n\nRetrieved references:\nPump_Manual.pdf · Page 14"
                });
            });
            Shot(rig, dir, "headset_2_guidance", SpatialMedium.Headset, 1920, 1080, 72f, HeadsetView, () =>
            {
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "electrical", ["component"] = "MotorTerminalBox" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "arrow", ["variant"] = "tighten", ["component"] = "CouplingGuard", ["label"] = "Tighten" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "press", ["component"] = "DischargeFlange" });
                SpatialTools.ShowText(new JObject { ["title"] = "Isolate first", ["text"] = "Switch off and lock the motor supply before opening the terminal box.", ["type"] = "warning", ["component"] = "MotorTerminalBox" });
            });
            Shot(rig, dir, "headset_3_media_confirm", SpatialMedium.Headset, 1920, 1080, 72f, HeadsetView, () =>
            {
                var media = SpatialPresenter.Instance.ShowMedia(new MediaSpec { Channel = SpatialChannels.Media, Caption = "Closed impeller", Items = { new MediaItem { Url = "local://sample" } } });
                if (media != null && image != null) media.ShowTexture(image, "Sample image · CC BY-SA · Wikimedia Commons");
                SpatialTools.OpenWeb(new JObject { ["url"] = "https://www.example.com/pump-seal-guide", ["reason"] = "Step-by-step mechanical seal replacement guide." });
            });
            Action compose = () =>
            {
                var r = SpatialTools.ComposeAsync(new JObject
                {
                    ["highlight"] = new JArray("SuctionFlange", "DischargeFlange", "PumpCasing"),
                    ["title"] = "Water path",
                    ["answer"] = "Water enters at the suction flange, the impeller throws it into the casing, and it leaves under pressure at the discharge flange.",
                    ["labels"] = new JArray("Inlet", "Outlet", "Casing"),
                    ["items"] = new JArray(
                        new JObject { ["type"] = "link", ["component"] = "SuctionFlange", ["to"] = "DischargeFlange", ["variant"] = "flow", ["label"] = "Flow" })
                }).GetAwaiter().GetResult();
                Debug.Log("[SpatialSnapshots] compose: " + r.ToString(Newtonsoft.Json.Formatting.None));
            };
            Shot(rig, dir, "phone_4_compose", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, compose);
            Shot(rig, dir, "headset_4_compose", SpatialMedium.Headset, 1920, 1080, 72f, HeadsetView, compose);
            Action procedureMulti = () =>
            {
                // A running step (motor), then a rich answer on top of it: everything must be visible at once.
                rig.Machine.SetPinnedFocus("ElectricMotor", "Step 2/5 · Isolate motor", "Switch off and lock the supply before opening the terminal box.", "warning", "right");
                SpatialTools.ComposeAsync(new JObject
                {
                    ["highlight"] = new JArray("PumpCasing", "Impeller"),
                    ["title"] = "Seal location",
                    ["answer"] = "The mechanical seal sits behind the impeller inside the casing.",
                    ["keep_existing"] = true,
                    ["items"] = new JArray(
                        new JObject { ["type"] = "text", ["title"] = "Before you open it", ["text"] = "Drain the casing and close both flange valves.", ["type_"] = "x" },
                        new JObject { ["type"] = "web", ["url"] = "https://www.example.com/seal-guide", ["reason"] = "Seal replacement guide." })
                }).GetAwaiter().GetResult();
                var media = SpatialPresenter.Instance.ShowMedia(new MediaSpec { Channel = SpatialChannels.Media, Caption = "Seal diagram", Items = { new MediaItem { Url = "local://sample" } } });
                if (media != null && image != null) media.ShowTexture(image, "Sample image · Wikimedia Commons");
            };
            GameObject calPanel = null;
            Shot(rig, dir, "calibration_panel", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, () =>
            {
                calPanel = new GameObject("CalibrationPanelPreview");
                var panel = calPanel.AddComponent<Arture.Calibration.CalibrationDebugPanel>();
                panel.UseCaptureCamera(rig.Camera, true);
                panel.RefreshNow();
            });
            if (calPanel != null) UnityEngine.Object.DestroyImmediate(calPanel);
            Shot(rig, dir, "phone_5_procedure_multi", SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, procedureMulti);
            Shot(rig, dir, "headset_5_procedure_multi", SpatialMedium.Headset, 1920, 1080, 72f, HeadsetView, procedureMulti);
            Shot(rig, dir, "closeup_link_tags", SpatialMedium.Headset, 1600, 1200, 50f, CloseView, () =>
            {
                rig.Machine.Machine_Highlight(new JObject { ["components"] = new JArray("ElectricMotor", "ShaftCoupling", "Impeller") });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "link", ["variant"] = "arrow", ["component"] = "ElectricMotor", ["to"] = "Impeller", ["label"] = "Torque" });
            });
            Shot(rig, dir, "closeup_symbols", SpatialMedium.Headset, 1600, 1200, 50f, CloseView, () =>
            {
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "stop", ["component"] = "ElectricMotor" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "arrow", ["variant"] = "push", ["component"] = "MotorTerminalBox" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "grab", ["component"] = "CouplingGuard" });
            });

            foreach (var mode in new[] { Arture.Calibration.AlignmentStatusHud.Mode.Searching, Arture.Calibration.AlignmentStatusHud.Mode.Tracking, Arture.Calibration.AlignmentStatusHud.Mode.Aligned })
            {
                GameObject hud = null;
                Shot(rig, dir, "hud_" + mode.ToString().ToLowerInvariant(), SpatialMedium.PhoneAR, 1080, 2340, 62f, PhoneView, () =>
                {
                    hud = new GameObject("AlignmentHudPreview");
                    hud.AddComponent<Arture.Calibration.AlignmentStatusHud>().RenderPreview(rig.Camera, mode, "Demo water pump");
                    Canvas.ForceUpdateCanvases();
                });
                if (hud != null) UnityEngine.Object.DestroyImmediate(hud);
            }

            MachineShots(rig, dir);

            SpatialPresenter.MediumOverride = null;
            Debug.Log("[SpatialSnapshots] Wrote shots to " + dir);
        }

        /// <summary>Every other catalog machine: overview, one highlighted part with its card, the marker plate.</summary>
        private static void MachineShots(Rig rig, string dir)
        {
            var catalog = Arture.Machines.Editor.MachineCatalogEditor.LoadCatalog();
            var pump = rig.Pump;
            var pumpMachine = rig.Machine;
            var pumpBounds = rig.PumpBounds;
            pump.SetActive(false);
            var stand = GameObject.Find("Stand");
            if (stand != null) stand.SetActive(false);

            var showcase = new Dictionary<string, (string part, string answer)>
            {
                ["CNC"] = ("ToolTurret", "The turret indexes the next tool into position. Check the tool clamps and clear chips from the turret face before each shift."),
                ["ReciprocatingAirCompressor"] = ("DrainValve", "Open the drain valve daily with the tank under low pressure to blow out condensed water; water in the tank causes rust from the inside."),
                ["BeltConveyor"] = ("BeltTensioner", "Turn both take-up screws by the same amount to tension the belt; adjust one side only to correct tracking."),
            };

            foreach (var e in catalog.Entries)
            {
                if (!e.HasPrefab || e.prefab.EndsWith("WaterPump")) continue;
                var prefab = Resources.Load<GameObject>(e.prefab);
                if (prefab == null) { Debug.LogError("[SpatialSnapshots] missing " + e.prefab); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = new Vector3(0f, 0f, 3.2f);
                go.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
                rig.Pump = go;
                rig.Machine = go.GetComponent<MachineInteraction>();
                rig.Machine.ShowCards = true;
                rig.PumpBounds = rig.Machine.GetMachineBounds() ?? new Bounds(go.transform.position, Vector3.one);
                string slug = e.machineId.ToLowerInvariant();

                Shot(rig, dir, $"machine_{slug}_overview", SpatialMedium.Headset, 1920, 1080, 72f, OverviewView, () => { });
                if (showcase.TryGetValue(e.machineType, out var demo))
                    Shot(rig, dir, $"machine_{slug}_answer", SpatialMedium.Headset, 1920, 1080, 72f, OverviewView, () =>
                        rig.Machine.Machine_ShowAnswer(new JObject { ["component"] = demo.part, ["answer"] = demo.answer }));
                Shot(rig, dir, $"machine_{slug}_plate", SpatialMedium.PhoneAR, 1080, 2340, 62f, r =>
                {
                    var plate = r.Pump.transform.Find("MarkerPlate/Plate");
                    Vector3 p = plate != null ? plate.position : r.PumpBounds.center;
                    r.Camera.transform.position = p + new Vector3(0.25f, 0.35f, -0.9f);
                    r.Camera.transform.LookAt(p);
                }, () => { });
                rig.Machine.ClearAnswer();
                UnityEngine.Object.DestroyImmediate(go);
            }

            rig.Pump = pump;
            rig.Machine = pumpMachine;
            rig.PumpBounds = pumpBounds;
            pump.SetActive(true);
            if (stand != null) stand.SetActive(true);
        }

        private static void OverviewView(Rig r)
        {
            Bounds b = r.PumpBounds;
            float size = Mathf.Max(b.size.x, b.size.y * 1.6f);
            r.Camera.transform.position = new Vector3(b.center.x - size * 0.35f, Mathf.Max(1.55f, b.max.y + 0.2f), b.center.z - size * 1.05f - 0.6f);
            r.Camera.transform.LookAt(b.center + new Vector3(0f, -0.05f, 0f));
        }

        // ------------------------------------------------------------------ rig

        private static Rig BuildRig()
        {
            var rig = new Rig();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.45f);

            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.shadows = LightShadows.Soft;

            // A plain workshop: floor, back wall, a stand. Stands in for the camera feed / passthrough.
            Block("Floor", new Vector3(0f, -0.01f, 2f), new Vector3(12f, 0.02f, 12f), new Color(0.33f, 0.34f, 0.35f));
            Block("Wall", new Vector3(0f, 2f, 5.2f), new Vector3(12f, 4f, 0.1f), new Color(0.56f, 0.55f, 0.52f));
            Block("WallLeft", new Vector3(-3.2f, 2f, 2f), new Vector3(0.1f, 4f, 8f), new Color(0.5f, 0.5f, 0.48f));
            Block("Stand", new Vector3(0f, 0.36f, 3f), new Vector3(1.1f, 0.72f, 0.7f), new Color(0.22f, 0.27f, 0.32f));

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PumpPrefab);
            rig.Pump = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rig.Pump.transform.position = new Vector3(0f, 0.72f, 3f);
            rig.Pump.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
            rig.Machine = rig.Pump.GetComponent<MachineInteraction>();
            if (rig.Machine == null) rig.Machine = rig.Pump.AddComponent<MachineInteraction>();
            rig.Machine.ShowCards = true;
            rig.PumpBounds = rig.Machine.GetMachineBounds() ?? new Bounds(rig.Pump.transform.position, Vector3.one * 0.5f);

            var camGo = new GameObject("Snapshot Camera");
            camGo.tag = "MainCamera";
            rig.Camera = camGo.AddComponent<Camera>();
            rig.Camera.clearFlags = CameraClearFlags.SolidColor;
            rig.Camera.backgroundColor = new Color(0.5f, 0.5f, 0.5f);
            rig.Camera.nearClipPlane = 0.05f;
            rig.Camera.allowHDR = false;
            rig.Camera.allowMSAA = true;
            return rig;
        }

        private static void Block(string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = size;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader) { color = color };
            mat.SetFloat("_Smoothness", 0.15f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void PhoneView(Rig r)
        {
            Vector3 c = r.PumpBounds.center;
            r.Camera.transform.position = c + new Vector3(0.35f, 0.45f, -1.15f);
            r.Camera.transform.LookAt(c + new Vector3(0f, -0.02f, 0f));
        }

        private static void HeadsetView(Rig r)
        {
            Vector3 c = r.PumpBounds.center;
            r.Camera.transform.position = new Vector3(c.x - 0.15f, 1.62f, c.z - 1.45f);
            r.Camera.transform.rotation = Quaternion.Euler(18f, 4f, 0f);
        }

        private static void CloseView(Rig r)
        {
            Vector3 c = r.PumpBounds.center;
            r.Camera.transform.position = c + new Vector3(0.25f, 0.35f, -0.85f);
            r.Camera.transform.LookAt(c);
        }

        // ------------------------------------------------------------------ shots

        private static void Shot(Rig rig, string dir, string name, SpatialMedium medium, int w, int h, float fov, Action<Rig> frame, Action populate)
        {
            // Fresh presenter per shot so the medium override applies.
            rig.Machine.ClearPinnedFocus();
            rig.Machine.ClearAnswer();
            if (SpatialPresenter.Instance != null) UnityEngine.Object.DestroyImmediate(SpatialPresenter.Instance.gameObject);
            SpatialPresenter.MediumOverride = medium;

            frame(rig);
            rig.Camera.fieldOfView = fov;
            if (rig.Target != null) { rig.Target.Release(); UnityEngine.Object.DestroyImmediate(rig.Target); }
            rig.Target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rig.Camera.targetTexture = rig.Target;

            var presenter = SpatialPresenter.GetOrCreate(SceneManager.GetActiveScene());
            presenter.UseCaptureCamera(rig.Camera);
            try { populate(); }
            catch (Exception ex) { Debug.LogException(ex); }

            // Layout settles over a few passes (content size → solver → leaders).
            for (int i = 0; i < 6; i++)
            {
                if (i >= 2) Thread.Sleep(450); // the solver keeps a slot for 0.4 s of real time; let it re-evaluate like live frames
                Canvas.ForceUpdateCanvases();
                foreach (var ind in presenter.Active)
                    if (ind is PanelIndicator p && p.Root != null)
                    {
                        foreach (var limiter in p.Root.GetComponentsInChildren<BodyHeightLimiter>()) limiter.Refresh();
                        SpatialStyle.ForceLayout(p.Root);
                    }
                presenter.RelayoutNow();
            }
            Canvas.ForceUpdateCanvases();

            rig.Camera.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rig.Target;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log($"[SpatialSnapshots] {name}: {presenter.Active.Count} indicators → {path}");
            SpatialTools.Dismiss(new JObject { ["all"] = true });
        }

        private static Texture2D LoadSampleImage()
        {
            const string url = "https://upload.wikimedia.org/wikipedia/commons/thumb/f/f4/Centrifugal_Pump.png/640px-Centrifugal_Pump.png";
            try
            {
                using (var req = UnityWebRequestTexture.GetTexture(url))
                {
                    req.SetRequestHeader("Api-User-Agent", "Arture-Spatial/1.0");
                    var op = req.SendWebRequest();
                    var start = DateTime.UtcNow;
                    while (!op.isDone && (DateTime.UtcNow - start).TotalSeconds < 15) Thread.Sleep(50);
                    if (req.result == UnityWebRequest.Result.Success) return DownloadHandlerTexture.GetContent(req);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[SpatialSnapshots] sample image: " + ex.Message); }

            // Offline fallback: a neutral gradient.
            var tex = new Texture2D(640, 400);
            for (int y = 0; y < 400; y++)
            for (int x = 0; x < 640; x++)
                tex.SetPixel(x, y, Color.Lerp(new Color(0.2f, 0.25f, 0.3f), new Color(0.55f, 0.6f, 0.65f), (x + y) / 1040f));
            tex.Apply();
            return tex;
        }
    }
}
