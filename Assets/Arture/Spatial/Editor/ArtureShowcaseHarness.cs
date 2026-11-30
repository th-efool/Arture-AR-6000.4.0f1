using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Arture.Calibration;
using Arture.Procedures;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Arture.Spatial.Editor
{
    /// <summary>
    /// Marketing-grade showcase renders (VR headset views + phone shots in a device mockup) of real features on real
    /// machines, in a dressed factory bay with cinematic light and post. Shot list: Docs/Showcase/SHOTLIST.md.
    /// Menu: Tools ▸ Arture ▸ Showcase ▸ Render Showcase Shots. Batch (needs a GPU):
    /// <c>-executeMethod Arture.Spatial.Editor.ArtureShowcaseHarness.RunBatch -shotsDir &lt;dir&gt;</c>.
    /// </summary>
    public static class ArtureShowcaseHarness
    {
        private const string Machines = "Assets/Resources/Machines/";
        private const int VrW = 2560, VrH = 1440, PhoneW = 1080, PhoneH = 2340;

        [MenuItem("Tools/Arture/Showcase/Render Showcase Shots")]
        public static void RunFromMenu() => Run(Path.GetFullPath("Docs/Showcase"));

        public static void RunBatch()
        {
            string dir = Path.GetFullPath("Docs/Showcase");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotsDir") dir = args[i + 1];
            int code = 0;
            try { Run(dir); }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            EditorApplication.Exit(code);
        }

        private sealed class Stage
        {
            public Camera Camera;
            public GameObject Machine;
            public MachineInteraction Interaction;
            public Bounds Bounds;
            public Volume Volume;
            public Vignette Vignette;
            public DepthOfField Dof;
            public GameObject Stand;
        }

        public static void Run(string dir)
        {
            // Showcase-quality pipeline for these renders only (HDR, long soft shadows, big shadow maps, MSAA): an
            // in-memory copy of the project's URP asset, restored afterwards so the app's settings never change.
            var originalQualityRp = QualitySettings.renderPipeline;
            var originalDefaultRp = GraphicsSettings.defaultRenderPipeline;
            RenderPipelineAsset showcaseRp = null;
            try
            {
                var source = originalQualityRp != null ? originalQualityRp : originalDefaultRp;
                if (source != null)
                {
                    showcaseRp = UnityEngine.Object.Instantiate(source);
                    showcaseRp.hideFlags = HideFlags.DontSave;
                    var so = new SerializedObject(showcaseRp);
                    void Set(string prop, Action<SerializedProperty> apply) { var p = so.FindProperty(prop); if (p != null) apply(p); }
                    Set("m_SupportsHDR", p => p.boolValue = true);
                    Set("m_ShadowDistance", p => p.floatValue = 22f);
                    Set("m_MainLightShadowmapResolution", p => p.intValue = 4096);
                    Set("m_MSAA", p => p.intValue = 4);
                    Set("m_SoftShadowQuality", p => p.intValue = 3);
                    Set("m_AdditionalLightsRenderingMode", p => p.intValue = 1);
                    Set("m_AdditionalLightShadowsSupported", p => p.boolValue = true);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    QualitySettings.renderPipeline = showcaseRp;
                }
                RunShots(dir);
            }
            finally
            {
                QualitySettings.renderPipeline = originalQualityRp;
                GraphicsSettings.defaultRenderPipeline = originalDefaultRp;
                if (showcaseRp != null) UnityEngine.Object.DestroyImmediate(showcaseRp);
            }
        }

        private static void RunShots(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var s = BuildSet();
            WarmUp(s);
            Load(s, "WaterPump", new Vector3(0f, 0.72f, 3f), 200f, stand: true);
            var pumpImage = LoadPumpImage();
            string pumpCredit = "Wikimedia Commons · CC BY-SA";
            if (pumpImage == null)
            {
                pumpImage = Still(s, s.Bounds.center + new Vector3(0.9f, 0.25f, -0.55f), s.Bounds.center, 1280, 800);
                pumpCredit = "Digital twin · ATR-DEMO-PUMP-001";
            }

            // ---------------------------------------------------------------- VR
            Texture2D hero = null, heroPhone = null;

            Load(s, "CncLathe", new Vector3(0f, 0f, 3.2f), 0f);
            Shot(s, dir, "01_vr_lathe_xray_answer", SpatialMedium.Headset, () => Eye(s, -20f, 2.2f, 1.65f, new Vector3(0.1f, 0.18f, 0f)), () =>
                s.Interaction.Machine_ShowAnswer(new JObject
                {
                    ["component"] = "ToolTurret",
                    ["answer"] = "The turret indexes the next tool into the cut. Before each shift, check every tool clamp is tight and blow chips off the turret face.\n\nRetrieved references:\nLathe_Operator_Manual.pdf · Page 42"
                }));

            Load(s, "WaterPump", new Vector3(0f, 0.72f, 3f), 200f, stand: true);
            Shot(s, dir, "02_vr_pump_water_path", SpatialMedium.Headset, () => Eye(s, -16f, 0.8f, 1.55f, new Vector3(0f, 0.16f, 0f)), () =>
            {
                SpatialTools.ComposeAsync(new JObject
                {
                    ["highlight"] = new JArray("SuctionFlange", "DischargeFlange", "PumpCasing"),
                    ["title"] = "Water path",
                    ["answer"] = "Water enters at the suction flange, the impeller throws it into the casing, and it leaves under pressure at the discharge flange.",
                    ["labels"] = new JArray("Inlet", "Outlet", "Casing"),
                    ["items"] = new JArray(new JObject { ["type"] = "link", ["component"] = "SuctionFlange", ["to"] = "DischargeFlange", ["variant"] = "flow" })
                }).GetAwaiter().GetResult();
                var media = SpatialPresenter.Instance.ShowMedia(new MediaSpec { Channel = SpatialChannels.Media, Caption = "Pump reference view", Items = { new MediaItem { Url = "local://sample" } } });
                if (media != null && pumpImage != null) media.ShowTexture(pumpImage, pumpCredit);
            });

            Load(s, "AirCompressor", new Vector3(0f, 0f, 3.2f), 0f);
            Shot(s, dir, "03_vr_compressor_safety", SpatialMedium.Headset, () => Eye(s, 24f, 1.75f, 1.65f, new Vector3(0f, 0.05f, 0f)), () =>
            {
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "hot", ["component"] = "CylinderHead" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "electrical", ["component"] = "PressureSwitch" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "twist", ["component"] = "DrainValve" });
                SpatialTools.ShowText(new JObject { ["title"] = "Depressurise first", ["text"] = "Switch off at the pressure switch and open the drain valve until the gauge reads zero.", ["type"] = "warning", ["component"] = "ReceiverTank" });
            });

            Load(s, "BeltConveyor", new Vector3(0f, 0f, 3.4f), 0f);
            Shot(s, dir, "04_vr_conveyor_walkthrough", SpatialMedium.Headset, () => Eye(s, -28f, 2.5f, 1.65f, new Vector3(0.2f, 0f, 0f)), () =>
            {
                s.Interaction.Machine_Highlight(new JObject
                {
                    ["components"] = new JArray("DriveDrum", "TailDrum", "IdlerRollers"),
                    ["labels"] = new JArray("Drive drum", "Tail drum", "Idlers"),
                    ["tags"] = true
                });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "link", ["variant"] = "arrow", ["component"] = "TailDrum", ["to"] = "DriveDrum", ["label"] = "Belt travel" });
            });

            // ---------------------------------------------------------------- VR: procedures + panel kinds
            // 09: a procedure mid-run. Real ProcedureHudSpatial panel on the left, the pinned step on the motor, a
            // hazard sign on the terminal box and a reference image, all placed by the live layout solver.
            Load(s, "WaterPump", new Vector3(0f, 0.72f, 3f), 200f, stand: true);
            GameObject hud = null;
            // Gaze near eye level (panels live there); the machine sits in the lower half of the frame.
            // Dense on purpose: procedure panel + pinned step + a question answered on top of it (x-ray group, drive
            // link, labels) + hazard sign, all live at once.
            hero = Shot(s, dir, "09_vr_pump_procedure_running", SpatialMedium.Headset, () => Eye(s, -14f, 0.95f, 1.6f, new Vector3(-0.38f, 0.38f, 0f)), () =>
            {
                hud = ProcedurePanel(SealProcedure(), new VoiceState { Connected = true, AgentSpeaking = true });
                s.Interaction.SetPinnedFocus("ElectricMotor", "Step 3/6 · Isolate the motor", "Lock out the supply at the isolator and test for dead at the terminal box.", "warning", "right");
                SpatialTools.ComposeAsync(new JObject
                {
                    ["highlight"] = new JArray("PumpCasing", "Impeller"),
                    ["title"] = "Where the seal sits",
                    ["answer"] = "Behind the impeller, inside the casing. The motor drives it through the coupling, so it stays locked out until step 6.",
                    ["labels"] = new JArray("Casing", "Impeller"),
                    ["keep_existing"] = true,
                    ["items"] = new JArray(
                        new JObject { ["type"] = "link", ["component"] = "ElectricMotor", ["to"] = "Impeller", ["variant"] = "arrow" },
                        new JObject { ["type"] = "sign", ["variant"] = "electrical", ["component"] = "MotorTerminalBox" })
                }).GetAwaiter().GetResult();
            }, keep: true);
            DestroyHud(ref hud);

            // 10: one question, every panel kind: cited answer card, a kept checklist note, a reference image of the
            // real part, and a web panel (opened in the device browser, with its own back/forward history).
            Load(s, "AirCompressor", new Vector3(0f, 0f, 3.2f), 0f);
            var switchStill = Still(s, s.Bounds.center + new Vector3(0.75f, 0.35f, -0.85f), s.Bounds.center + new Vector3(0f, 0.15f, 0f), 1280, 800);
            Shot(s, dir, "10_vr_compressor_panels", SpatialMedium.Headset, () => Eye(s, -14f, 2.4f, 1.65f, new Vector3(0.15f, 0.7f, 0f)), () =>
            {
                s.Interaction.Machine_ShowAnswer(new JObject
                {
                    ["component"] = "PressureSwitch",
                    ["answer"] = "The pressure switch starts the motor at 6 bar and stops it at 8 bar. If it short-cycles, check the unloader valve before touching the setpoints.\n\nRetrieved references:\nCompressor_Service_Manual.pdf · Page 23"
                });
                SpatialTools.ShowText(new JObject { ["title"] = "Daily checks", ["text"] = "1. Drain the receiver tank\n2. Check the oil sight glass\n3. Listen for leaks at the fittings", ["type"] = "info", ["placement"] = "reading", ["keep"] = true });
                var media = SpatialPresenter.Instance.ShowMedia(new MediaSpec { Channel = SpatialChannels.Media, Caption = "Pressure switch · as installed", Items = { new MediaItem { Url = "local://sample" } } });
                if (media != null && switchStill != null) media.ShowTexture(switchStill, "Digital twin · ATR-AIRCOMP-003");
                SpatialTools.OpenWeb(new JObject { ["youtube_search"] = "air compressor pressure switch adjustment", ["title"] = "Pressure switch adjustment", ["reason"] = "Video walk-through of setting cut-in and cut-out pressure." });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "link", ["variant"] = "flow", ["component"] = "CompressorPump", ["to"] = "ReceiverTank", ["label"] = "Compressed air" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "hot", ["component"] = "CylinderHead" });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "twist", ["component"] = "DrainValve" });
            });
            if (switchStill != null) UnityEngine.Object.DestroyImmediate(switchStill);

            // 11: the assistant proposes a stored procedure (pre-start card) and asks before opening an outside page.
            Load(s, "CncLathe", new Vector3(0f, 0f, 3.2f), 0f);
            Shot(s, dir, "11_vr_lathe_procedure_prestart", SpatialMedium.Headset, () => Eye(s, -6f, 2.5f, 1.65f, new Vector3(-0.35f, 0.5f, 0f)), () =>
            {
                hud = ProcedurePanel(LatheStartup(), new VoiceState { Connected = true, AgentSpeaking = true });
                s.Interaction.Machine_Highlight(new JObject
                {
                    ["components"] = new JArray("EmergencyStop", "Chuck", "ToolTurret"),
                    ["labels"] = new JArray("Step 1 · E-stop", "Step 2 · Chuck", "Step 3 · Turret"),
                    ["tags"] = true
                });
                SpatialTools.OpenWeb(new JObject { ["url"] = "https://www.machinerylubrication.com/Read/29115/way-oil-selection", ["reason"] = "Article on choosing way oil for the lathe slideways (step 5)." });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "press", ["component"] = "EmergencyStop" });
                SpatialTools.ShowText(new JObject { ["title"] = "Last run", ["text"] = "Fri 18:02 · all 7 steps passed · coolant topped up 2 L", ["type"] = "info", ["placement"] = "side" });
            });
            DestroyHud(ref hud);

            // 12: the run is done: summary with the logged POV snapshots, synced to the plant system.
            Load(s, "BeltConveyor", new Vector3(0f, 0f, 3.4f), 0f);
            var snaps = ConveyorSnapshots(s);
            Shot(s, dir, "12_vr_conveyor_procedure_summary", SpatialMedium.Headset, () => Eye(s, 24f, 2.4f, 1.62f, new Vector3(-0.9f, 0.6f, 0f)), () =>
            {
                hud = ProcedurePanel(ConveyorSummary(snaps), new VoiceState { Connected = true });
                s.Interaction.Machine_Highlight(new JObject
                {
                    ["components"] = new JArray("TailDrum", "BeltTensioner", "DriveDrum"),
                    ["labels"] = new JArray("Tail drum", "Tensioner · adjusted", "Drive drum"),
                    ["tags"] = true
                });
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "link", ["variant"] = "arrow", ["component"] = "TailDrum", ["to"] = "DriveDrum", ["label"] = "Belt travel" });
                SpatialTools.ShowText(new JObject { ["title"] = "Logged", ["text"] = "Belt ran 4 mm left of centre at the tail drum. Tensioner adjusted half a turn; tracking now central.", ["type"] = "info", ["component"] = "BeltTensioner" });
            });
            DestroyHud(ref hud);

            // ---------------------------------------------------------------- Mobile
            Load(s, "CncLathe", new Vector3(0f, 0f, 3.2f), 0f);
            var reticle = MarkerOnPlate(s, "ATR-CNC-LATHE-002", reticle: true);
            Shot(s, dir, "05_mobile_scan_to_summon", SpatialMedium.PhoneAR, () => Phone(s, new Vector3(-1.45f, 1.4f, 1.0f), new Vector3(-0.55f, 0.8f, 2.8f)), () =>
                Hud(s, AlignmentStatusHud.Mode.Tracking, "CNC lathe", 0.68f), phone: true);
            if (reticle != null) UnityEngine.Object.DestroyImmediate(reticle);

            Load(s, "AirCompressor", new Vector3(0f, 0f, 3.2f), 0f);
            MarkerOnPlate(s, "ATR-AIRCOMP-003", reticle: false);
            Shot(s, dir, "06_mobile_compressor_locked_answer", SpatialMedium.PhoneAR, () => Phone(s, new Vector3(0.55f, 1.25f, 2.05f), new Vector3(0.05f, 0.5f, 3.2f)), () =>
            {
                s.Interaction.Machine_ShowAnswer(new JObject
                {
                    ["component"] = "DrainValve",
                    ["answer"] = "Open the drain valve daily with the tank at low pressure to blow out condensed water. Water left in the tank rusts it from the inside."
                });
                Hud(s, AlignmentStatusHud.Mode.Confirm, "Air compressor");
            }, phone: true);

            Load(s, "WaterPump", new Vector3(0f, 0.72f, 3f), 200f, stand: true);
            heroPhone = Shot(s, dir, "07_mobile_pump_procedure_step", SpatialMedium.PhoneAR, () =>
            {
                Vector3 c = s.Bounds.center;
                Phone(s, c + new Vector3(0.35f, 0.45f, -1.15f), c + new Vector3(0f, -0.02f, 0f));
            }, () =>
            {
                s.Interaction.SetPinnedFocus("ElectricMotor", "Step 3/6 · Isolate the motor", "Lock out the supply at the isolator and test for dead at the terminal box.", "warning", "right");
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "arrow", ["variant"] = "tighten", ["component"] = "CouplingGuard", ["label"] = "Tighten" });
                Hud(s, AlignmentStatusHud.Mode.Aligned, "Demo water pump");
            }, phone: true, keep: true);

            Load(s, "BeltConveyor", new Vector3(0f, 0f, 3.4f), 0f);
            Shot(s, dir, "08_mobile_conveyor_estop", SpatialMedium.PhoneAR, () => Phone(s, new Vector3(0.35f, 1.3f, 1.95f), new Vector3(0.82f, 0.62f, 3.0f)), () =>
            {
                SpatialTools.ShowSymbol(new JObject { ["symbol"] = "hand", ["variant"] = "press", ["component"] = "EmergencyStop" });
                SpatialTools.ShowText(new JObject { ["title"] = "Test the E-stop", ["text"] = "Press at shift start: the belt must stop within one second. Twist to release.", ["type"] = "warning", ["component"] = "ControlBox" });
                Hud(s, AlignmentStatusHud.Mode.Aligned, "Belt conveyor");
            }, phone: true);

            if (hero != null && heroPhone != null) Hero(dir, hero, heroPhone);
            SpatialPresenter.MediumOverride = null;
            Debug.Log("[Showcase] Wrote shots to " + dir);
        }

        // ------------------------------------------------------------------ set

        private static Stage BuildSet()
        {
            var s = new Stage();
            // Mood: a dim, cool bay with a warm pool of work light on the machine, cool rim from the windows behind.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.27f, 0.31f, 0.38f);
            RenderSettings.ambientEquatorColor = new Color(0.17f, 0.18f, 0.21f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.07f, 0.08f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.13f, 0.15f, 0.19f);
            RenderSettings.fogStartDistance = 5f;
            RenderSettings.fogEndDistance = 21f;

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional; key.intensity = 0.95f; key.color = new Color(1f, 0.91f, 0.8f);
            key.transform.rotation = Quaternion.Euler(42f, -38f, 0f); key.shadows = LightShadows.Soft; key.shadowStrength = 0.8f;
            var rim = new GameObject("Rim").AddComponent<Light>();
            rim.type = LightType.Directional; rim.intensity = 0.95f; rim.color = new Color(0.5f, 0.7f, 1f);
            rim.transform.rotation = Quaternion.Euler(28f, 160f, 0f); rim.shadows = LightShadows.None;
            var spot = new GameObject("Work spot").AddComponent<Light>();
            spot.type = LightType.Spot; spot.intensity = 9f; spot.range = 10f; spot.spotAngle = 55f; spot.innerSpotAngle = 25f; spot.color = new Color(1f, 0.86f, 0.68f);
            spot.shadows = LightShadows.Soft;
            spot.transform.position = new Vector3(0.6f, 4.8f, 2.0f); spot.transform.LookAt(new Vector3(0f, 0.6f, 3.2f));
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Point; fill.intensity = 0.8f; fill.range = 5f; fill.color = new Color(0.62f, 0.72f, 0.92f);
            fill.transform.position = new Vector3(-2.2f, 1.6f, 1.2f);

            var concrete = Mat(new Color(0.16f, 0.165f, 0.175f), 0.05f, 0.55f);
            var wallLow = Mat(new Color(0.2f, 0.22f, 0.25f), 0f, 0.2f);
            var wallHigh = Mat(new Color(0.42f, 0.45f, 0.5f), 0f, 0.15f);
            var pillar = Mat(new Color(0.3f, 0.32f, 0.36f), 0.2f, 0.3f);
            var safety = Mat(new Color(0.95f, 0.75f, 0.06f), 0f, 0.4f);
            var black = Mat(new Color(0.05f, 0.05f, 0.06f), 0f, 0.3f);
            var window = Emissive(new Color(0.75f, 0.85f, 1f), 2.6f);
            var wood = Mat(new Color(0.55f, 0.4f, 0.24f), 0f, 0.2f);
            var card = Mat(new Color(0.62f, 0.48f, 0.32f), 0f, 0.15f);
            var cartRed = Mat(new Color(0.7f, 0.1f, 0.08f), 0.3f, 0.5f);
            var steel = Mat(new Color(0.6f, 0.62f, 0.65f), 0.8f, 0.5f);

            Block("Floor", new Vector3(0f, -0.01f, 4f), new Vector3(24f, 0.02f, 24f), concrete);
            // Floor slab seams for scale, ceiling with glowing light bars (they also show up in reflections).
            var seam = Mat(new Color(0.09f, 0.095f, 0.1f), 0f, 0.3f);
            for (int i = -6; i <= 6; i++)
            {
                Block("SeamX" + i, new Vector3(i * 1.8f, 0.0005f, 4f), new Vector3(0.008f, 0.002f, 24f), seam);
                Block("SeamZ" + i, new Vector3(0f, 0.0005f, 4f + i * 1.8f), new Vector3(24f, 0.002f, 0.008f), seam);
            }
            Block("Ceiling", new Vector3(0f, 6.1f, 3f), new Vector3(24f, 0.2f, 12f), Mat(new Color(0.1f, 0.11f, 0.13f), 0f, 0.2f));
            var bar = Emissive(new Color(1f, 0.95f, 0.88f), 3.2f);
            for (int z = 0; z < 3; z++) Block("LightBar" + z, new Vector3(0f, 5.95f, 1f + z * 2.2f), new Vector3(6f, 0.05f, 0.18f), bar);
            // Safety lines around the work cell.
            Block("LineFront", new Vector3(0f, 0.001f, 1.45f), new Vector3(4.6f, 0.004f, 0.08f), safety);
            Block("LineBack", new Vector3(0f, 0.001f, 4.95f), new Vector3(4.6f, 0.004f, 0.08f), safety);
            Block("LineLeft", new Vector3(-2.3f, 0.001f, 3.2f), new Vector3(0.08f, 0.004f, 3.58f), safety);
            Block("LineRight", new Vector3(2.3f, 0.001f, 3.2f), new Vector3(0.08f, 0.004f, 3.58f), safety);
            // Back wall, pillars, high windows.
            Block("WallLow", new Vector3(0f, 0.6f, 7f), new Vector3(24f, 1.2f, 0.2f), wallLow);
            Block("WallHigh", new Vector3(0f, 3.6f, 7f), new Vector3(24f, 4.8f, 0.2f), wallHigh);
            Block("WallLeft", new Vector3(-6.5f, 3f, 3f), new Vector3(0.2f, 6f, 10f), wallHigh);
            for (int i = -3; i <= 3; i++)
            {
                float x = i * 3f;
                Block("Pillar" + i, new Vector3(x, 3f, 6.75f), new Vector3(0.4f, 6f, 0.4f), pillar);
                for (int b = 0; b < 4; b++)
                    Block($"Hazard{i}_{b}", new Vector3(x, 0.1f + b * 0.2f, 6.54f), new Vector3(0.41f, 0.1f, 0.02f), b % 2 == 0 ? safety : black);
                if (i < 3) Block("Window" + i, new Vector3(x + 1.5f, 4.3f, 6.88f), new Vector3(1.9f, 1.1f, 0.02f), window);
            }
            for (int z = 0; z < 3; z++) Block("WindowL" + z, new Vector3(-6.38f, 4.3f, 0.5f + z * 3f), new Vector3(0.02f, 1.1f, 1.9f), window);
            // Props: pallet with crates (back left), tool cart (front right), bollards.
            Block("Pallet", new Vector3(-3.4f, 0.07f, 5.2f), new Vector3(1.2f, 0.14f, 1.0f), wood);
            Block("CrateA", new Vector3(-3.65f, 0.44f, 5.0f), new Vector3(0.55f, 0.6f, 0.5f), card);
            Block("CrateB", new Vector3(-3.1f, 0.39f, 5.35f), new Vector3(0.5f, 0.5f, 0.45f), card);
            Block("CrateC", new Vector3(-3.55f, 0.97f, 5.1f), new Vector3(0.45f, 0.46f, 0.42f), card);
            Block("Cart", new Vector3(3.1f, 0.5f, 2.6f), new Vector3(0.62f, 0.9f, 0.46f), cartRed);
            Block("CartTop", new Vector3(3.1f, 0.96f, 2.6f), new Vector3(0.66f, 0.03f, 0.5f), steel);
            for (int d = 0; d < 4; d++) Block("Drawer" + d, new Vector3(3.1f, 0.2f + d * 0.2f, 2.365f), new Vector3(0.5f, 0.012f, 0.01f), steel);
            foreach (float x in new[] { -2.6f, 2.6f })
            {
                var bollard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bollard.name = "Bollard";
                bollard.transform.position = new Vector3(x, 0.45f, 1.2f);
                bollard.transform.localScale = new Vector3(0.12f, 0.45f, 0.12f);
                bollard.GetComponent<MeshRenderer>().sharedMaterial = safety;
            }

            // Camera + post.
            var camGo = new GameObject("Showcase Camera");
            camGo.tag = "MainCamera";
            s.Camera = camGo.AddComponent<Camera>();
            s.Camera.clearFlags = CameraClearFlags.SolidColor;
            s.Camera.backgroundColor = RenderSettings.fogColor;
            s.Camera.nearClipPlane = 0.03f;
            s.Camera.farClipPlane = 60f;
            s.Camera.allowHDR = true;
            s.Camera.allowMSAA = true;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            var volGo = new GameObject("Post");
            s.Volume = volGo.AddComponent<Volume>();
            s.Volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(0.9f); bloom.intensity.Override(1.05f); bloom.scatter.Override(0.72f); bloom.tint.Override(new Color(1f, 0.92f, 0.85f));
            s.Vignette = profile.Add<Vignette>(true); s.Vignette.intensity.Override(0.3f); s.Vignette.smoothness.Override(0.45f);
            var color = profile.Add<ColorAdjustments>(true); color.postExposure.Override(0.45f); color.contrast.Override(18f); color.saturation.Override(10f);
            var split = profile.Add<SplitToning>(true); split.shadows.Override(new Color(0.36f, 0.45f, 0.6f)); split.highlights.Override(new Color(0.66f, 0.55f, 0.42f)); split.balance.Override(-10f);
            s.Dof = profile.Add<DepthOfField>(true); s.Dof.mode.Override(DepthOfFieldMode.Gaussian); s.Dof.gaussianStart.Override(5f); s.Dof.gaussianEnd.Override(13f); s.Dof.gaussianMaxRadius.Override(1.2f); s.Dof.highQualitySampling.Override(true);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.18f);
            s.Volume.sharedProfile = profile;

            s.Stand = Block("Stand", new Vector3(0f, 0.36f, 3f), new Vector3(1.1f, 0.72f, 0.7f), Mat(new Color(0.2f, 0.25f, 0.3f), 0.2f, 0.35f));
            s.Stand.SetActive(false);
            return s;
        }

        private static void Load(Stage s, string prefab, Vector3 position, float yaw, bool stand = false)
        {
            if (s.Machine != null) UnityEngine.Object.DestroyImmediate(s.Machine);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Machines + prefab + ".prefab");
            s.Machine = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            s.Machine.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            s.Interaction = s.Machine.GetComponent<MachineInteraction>();
            s.Interaction.ShowCards = true;
            s.Bounds = s.Interaction.GetMachineBounds() ?? new Bounds(position, Vector3.one);
            s.Stand.SetActive(stand);
        }

        /// <summary>Real marker print on the machine's MarkerPlate; optional orange tracking reticle around it.</summary>
        private static GameObject MarkerOnPlate(Stage s, string id, bool reticle)
        {
            var plate = s.Machine.transform.Find("MarkerPlate/Plate");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Arture/Calibration/Markers/{id}.png");
            if (plate == null || tex == null) return null;
            Vector3 front = plate.position - s.Machine.transform.forward * (Arture.Machines.Editor.MachineCatalogEditor.PlateHalfThickness(plate) + 0.0015f);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "MarkerPrint";
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(s.Machine.transform, true);
            quad.transform.SetPositionAndRotation(front, s.Machine.transform.rotation);
            quad.transform.localScale = new Vector3(0.2f, 0.2f, 1f);
            var m = Mat(Color.white, 0f, 0.25f);
            m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            quad.GetComponent<MeshRenderer>().sharedMaterial = m;
            if (!reticle) return null;

            var root = new GameObject("Reticle");
            var glow = Emissive(new Color(1f, 0.54f, 0.12f), 2.2f);
            float h = 0.125f, len = 0.05f, t = 0.008f;
            Vector3 right = s.Machine.transform.right, up = s.Machine.transform.up;
            Vector3 c = front - s.Machine.transform.forward * 0.004f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sy = (i & 2) == 0 ? -1f : 1f;
                Vector3 corner = c + right * sx * h + up * sy * h;
                var a = Block("RetH" + i, corner - right * sx * len * 0.5f, new Vector3(len, t, 0.002f), glow);
                var b = Block("RetV" + i, corner - up * sy * len * 0.5f, new Vector3(t, len, 0.002f), glow);
                a.transform.SetParent(root.transform, true); b.transform.SetParent(root.transform, true);
                a.transform.rotation = b.transform.rotation = s.Machine.transform.rotation;
            }
            return root;
        }

        private static void Hud(Stage s, AlignmentStatusHud.Mode mode, string machine, float progress = 0.6f)
        {
            var go = new GameObject("ShowcaseHud");
            go.AddComponent<AlignmentStatusHud>().RenderPreview(s.Camera, mode, machine, progress);
            Canvas.ForceUpdateCanvases();
        }

        // ------------------------------------------------------------------ procedure panel

        /// <summary>
        /// The real VR procedure panel (<see cref="ProcedureHudSpatial"/>) rendering a hand-built view model. Edit mode
        /// has no coroutines, so the panel is activated before Render (skips the fade-in tween) and shown at full alpha.
        /// </summary>
        private static GameObject ProcedurePanel(ProcedureViewModel vm, VoiceState voice)
        {
            var root = new GameObject("ShowcaseProcedureHud");
            var view = new ProcedureHudSpatial(root.transform, new ProcedureViewActions());
            var panel = root.transform.Find("Procedure Panel (Spatial)");
            if (panel == null) { Debug.LogWarning("[Showcase] procedure panel not found"); return root; }
            panel.gameObject.SetActive(true);
            view.Render(vm);
            view.Tick(voice, vm);
            foreach (var group in panel.GetComponentsInChildren<CanvasGroup>(false)) group.alpha = 1f;
            Canvas.ForceUpdateCanvases();
            foreach (var rt in panel.GetComponentsInChildren<RectTransform>(false)) UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(rt);
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)panel);
            Canvas.ForceUpdateCanvases();
            panel.GetComponent<SpatialFollower>()?.SnapToView();
            return root;
        }

        private static void DestroyHud(ref GameObject hud)
        {
            if (hud != null) UnityEngine.Object.DestroyImmediate(hud);
            hud = null;
        }

        private static StepViewModel Step(int i, string title, string instruction, string component, StepStatus status, StepVisual visual = StepVisual.Info, string caution = null) =>
            new StepViewModel { Index = i, Title = title, Instruction = instruction, Component = component, Status = status, Visual = visual, Caution = caution };

        private static ProcedureViewModel SealProcedure()
        {
            var vm = new ProcedureViewModel
            {
                State = ProcedureState.Running, RunId = "showcase-seal", Title = "Replace the mechanical seal",
                Estimate = "35–45 min", Difficulty = "Intermediate", KnowledgeSource = "Pump_Manual.pdf",
                Current = 2, Logging = true, DurationText = "12:48", Snapshots = 2, OperatorName = "Technician"
            };
            vm.Steps.Add(Step(0, "Close both flange valves", "Close the suction and discharge valves fully.", "SuctionFlange", StepStatus.Done));
            vm.Steps.Add(Step(1, "Drain the casing", "Open the drain plug and let the casing empty.", "PumpCasing", StepStatus.Done));
            vm.Steps.Add(Step(2, "Isolate the motor", "Lock out the supply at the isolator, then test for dead at the terminal box.", "ElectricMotor", StepStatus.Active, StepVisual.Warning, "Lock out at the isolator, not the start button."));
            vm.Steps.Add(Step(3, "Remove the coupling guard", "Undo the four guard bolts.", "CouplingGuard", StepStatus.Pending));
            vm.Steps.Add(Step(4, "Withdraw the impeller", "Unscrew the impeller nut and pull the impeller off the shaft.", "Impeller", StepStatus.Pending));
            vm.Steps.Add(Step(5, "Fit the new seal", "Fit the seal, refit the impeller and guard, then open the valves.", "PumpCasing", StepStatus.Pending));
            return Finish(vm);
        }

        private static ProcedureViewModel LatheStartup()
        {
            var vm = new ProcedureViewModel
            {
                State = ProcedureState.Proposed, RunId = "showcase-lathe", Title = "Daily lathe start-up check",
                Estimate = "8–10 min", Difficulty = "Beginner", KnowledgeSource = "Arture standard procedure library",
                Current = 0, Logging = true, OperatorName = "Shift technician", OperatorSubtitle = "Machine shop · cell 2", StartedText = "Mon 07:58"
            };
            vm.OperatorInitials = "ST";
            vm.Steps.Add(Step(0, "Test the emergency stop", "Press the E-stop; the spindle must not start.", "EmergencyStop", StepStatus.Pending));
            vm.Steps.Add(Step(1, "Check the chuck jaws", "Look for chips and cracks; check the jaws grip evenly.", "Chuck", StepStatus.Pending));
            vm.Steps.Add(Step(2, "Check the tool clamps", "Every tool in the turret is clamped tight.", "ToolTurret", StepStatus.Pending));
            vm.Steps.Add(Step(3, "Check coolant level", "Top up to the mark on the tank.", "CoolantTank", StepStatus.Pending));
            vm.Steps.Add(Step(4, "Oil the slideways", "Run the way-oil pump until oil shows on both ways.", "Carriage", StepStatus.Pending));
            vm.Steps.Add(Step(5, "Close the safety door", "The door interlock must click.", "SafetyDoor", StepStatus.Pending));
            vm.Steps.Add(Step(6, "Warm up the spindle", "Run the warm-up program for 5 minutes.", "Headstock", StepStatus.Pending));
            return Finish(vm);
        }

        private static ProcedureViewModel ConveyorSummary(List<string> snapshots)
        {
            var vm = new ProcedureViewModel
            {
                State = ProcedureState.Summary, RunId = "showcase-conveyor", Title = "Shift-start conveyor check",
                Estimate = "5–8 min", Difficulty = "Beginner", KnowledgeSource = "Arture standard procedure library",
                Current = 4, Outcome = ProcedureOutcome.Completed, DurationText = "6:12", Snapshots = snapshots.Count,
                Notes = 1, UploadState = "uploaded", OperatorName = "Technician"
            };
            vm.Steps.Add(Step(0, "Test the emergency stop", "", "EmergencyStop", StepStatus.Done));
            vm.Steps.Add(Step(1, "Check belt tracking", "", "TailDrum", StepStatus.Done));
            vm.Steps.Add(Step(2, "Check belt tension", "", "BeltTensioner", StepStatus.Done));
            vm.Steps.Add(Step(3, "Inspect idler rollers", "", "IdlerRollers", StepStatus.Done));
            vm.Steps.Add(Step(4, "Check the guards", "", "SideGuards", StepStatus.Done));
            vm.RecentSnapshotPaths.AddRange(snapshots);
            return Finish(vm);
        }

        private static ProcedureViewModel Finish(ProcedureViewModel vm)
        {
            vm.StepCount = vm.Steps.Count;
            vm.CurrentStep = vm.Current >= 0 && vm.Current < vm.Steps.Count ? vm.Steps[vm.Current] : null;
            foreach (var st in vm.Steps) if (st.Status == StepStatus.Done) vm.Done++;
            vm.Progress = vm.StepCount > 0 ? (float)vm.Done / vm.StepCount : 0f;
            if (string.IsNullOrEmpty(vm.OperatorInitials)) vm.OperatorInitials = "T";
            return vm;
        }

        /// <summary>Three "POV snapshots" of the conveyor (renders of the twin) written as JPGs for the summary thumbnails.</summary>
        private static List<string> ConveyorSnapshots(Stage s)
        {
            string snapDir = Path.GetFullPath("Temp/ShowcaseSnaps");
            Directory.CreateDirectory(snapDir);
            var c = s.Bounds.center;
            var views = new[]
            {
                (c + new Vector3(1.6f, 0.4f, -1.2f), c + new Vector3(0.9f, -0.1f, -0.2f)),
                (c + new Vector3(-1.9f, 0.5f, -1.0f), c + new Vector3(-1.2f, 0f, 0f)),
                (c + new Vector3(0.2f, 0.9f, -1.6f), c),
            };
            var paths = new List<string>();
            for (int i = 0; i < views.Length; i++)
            {
                var tex = Still(s, views[i].Item1, views[i].Item2, 640, 480);
                string path = Path.Combine(snapDir, $"snap_{i}.jpg");
                File.WriteAllBytes(path, tex.EncodeToJPG(85));
                UnityEngine.Object.DestroyImmediate(tex);
                paths.Add(path);
            }
            return paths;
        }

        // ------------------------------------------------------------------ cameras

        /// <summary>Headset eye: <paramref name="yaw"/> around the machine (negative = from the left), distance from the bounds centre.</summary>
        private static void Eye(Stage s, float yaw, float distance, float height, Vector3 lookOffset)
        {
            Vector3 c = s.Bounds.center;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            Vector3 pos = c + dir * (distance + Mathf.Max(s.Bounds.extents.x, s.Bounds.extents.z) * 0.5f);
            pos.y = height;
            s.Camera.transform.position = pos;
            s.Camera.transform.LookAt(c + lookOffset);
            s.Camera.fieldOfView = 72f;
            s.Vignette.intensity.Override(0.32f);
        }

        private static void Phone(Stage s, Vector3 pos, Vector3 target)
        {
            s.Camera.transform.position = pos;
            s.Camera.transform.LookAt(target);
            s.Camera.fieldOfView = 62f;
            s.Vignette.intensity.Override(0.16f);
        }

        // ------------------------------------------------------------------ capture

        private static Texture2D Shot(Stage s, string dir, string name, SpatialMedium medium, Action frame, Action populate, bool phone = false, bool keep = false)
        {
            s.Interaction.ClearPinnedFocus();
            s.Interaction.ClearAnswer();
            foreach (var h in UnityEngine.Object.FindObjectsByType<AlignmentStatusHud>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(h.gameObject);
            if (SpatialPresenter.Instance != null) UnityEngine.Object.DestroyImmediate(SpatialPresenter.Instance.gameObject);
            SpatialPresenter.MediumOverride = medium;

            frame();
            int w = phone ? PhoneW : VrW, h2 = phone ? PhoneH : VrH;
            var target = new RenderTexture(w, h2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            s.Camera.targetTexture = target;

            var presenter = SpatialPresenter.GetOrCreate(SceneManager.GetActiveScene());
            presenter.UseCaptureCamera(s.Camera);
            try { populate(); }
            catch (Exception ex) { Debug.LogException(ex); }
            for (int i = 0; i < 6; i++)
            {
                if (i >= 2) Thread.Sleep(450);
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

            // Render a few times: the first frames after a change settle shaders and post-processing history.
            for (int i = 0; i < 3; i++) s.Camera.Render();
            var tex = ReadBack(target);
            s.Camera.targetTexture = null;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);

            Texture2D output = phone ? PhoneMockup(tex) : tex;
            File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), output.EncodeToJPG(92));
            Debug.Log($"[Showcase] {name}: {presenter.Active.Count} indicators");
            SpatialTools.Dismiss(new JObject { ["all"] = true });
            if (phone && !keep) UnityEngine.Object.DestroyImmediate(tex);
            if (output != tex && !keep) UnityEngine.Object.DestroyImmediate(output);
            return keep ? output : null;
        }

        /// <summary>Renders the set once so shaders, shadows and post are ready before the first real shot.</summary>
        private static void WarmUp(Stage s)
        {
            // Environment reflections from the bay itself (windows, light bars, floor): metals and paint get real glints.
            var probeCam = new GameObject("ReflectionCapture").AddComponent<Camera>();
            probeCam.transform.position = new Vector3(0f, 1.3f, 3.0f);
            probeCam.nearClipPlane = 0.05f; probeCam.farClipPlane = 40f;
            probeCam.clearFlags = CameraClearFlags.SolidColor; probeCam.backgroundColor = RenderSettings.fogColor;
            var cube = new Cubemap(256, TextureFormat.RGBAHalf, true) { name = "ShowcaseReflections" };
            if (probeCam.RenderToCubemap(cube))
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = cube;
                RenderSettings.reflectionIntensity = 1f;
                DynamicGI.UpdateEnvironment();
            }
            UnityEngine.Object.DestroyImmediate(probeCam.gameObject);

            var rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32);
            s.Camera.targetTexture = rt;
            s.Camera.transform.position = new Vector3(0f, 1.65f, 0.5f);
            s.Camera.transform.LookAt(new Vector3(0f, 0.8f, 3.2f));
            for (int i = 0; i < 4; i++) s.Camera.Render();
            s.Camera.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        /// <summary>A clean still of the current machine (used as the "reference photo" in a media panel).</summary>
        private static Texture2D Still(Stage s, Vector3 pos, Vector3 target, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            s.Camera.targetTexture = rt;
            s.Camera.transform.position = pos;
            s.Camera.transform.LookAt(target);
            s.Camera.fieldOfView = 40f;
            for (int i = 0; i < 3; i++) s.Camera.Render();
            var tex = ReadBack(rt);
            s.Camera.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return tex;
        }

        private static Texture2D ReadBack(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        private static Texture2D Scaled(Texture2D src, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            src.filterMode = FilterMode.Bilinear;
            Graphics.Blit(src, rt);
            var t = ReadBack(rt);
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        // ------------------------------------------------------------------ compositing

        private static readonly Color BgTop = new Color(0.045f, 0.055f, 0.08f), BgBottom = new Color(0.07f, 0.13f, 0.18f);

        /// <summary>Phone screen in a dark device body on a gradient with a soft accent glow.</summary>
        private static Texture2D PhoneMockup(Texture2D screen)
        {
            const int W = 1600, H = 2800;
            var px = Background(W, H, new Vector2(W * 0.5f, H * 0.42f), 1100f);
            DrawPhone(px, W, H, screen, W * 0.5f, H * 0.5f, 0.95f);
            return ToTexture(px, W, H);
        }

        private static void Hero(string dir, Texture2D vr, Texture2D phoneMockup)
        {
            const int W = 3600, H = 1700;
            var px = Background(W, H, new Vector2(W * 0.4f, H * 0.5f), 1500f);
            // VR view: large rounded panel with a hairline border and soft shadow.
            int vw = 2560, vh = 1440, vx = 140, vy = (H - vh) / 2;
            Shadow(px, W, H, vx, vy, vw, vh, 48f, 60f, 0.55f);
            var vrPx = vr.GetPixels32();
            Paste(px, W, H, vrPx, vr.width, vr.height, vx, vy, 48f, new Color32(255, 255, 255, 40));
            // Phone mockup (already composed): crop to the phone, scale to fit the right side, overlapping the VR panel.
            var small = Scaled(phoneMockup, 900, 1575);
            var sp = small.GetPixels32();
            PasteMasked(px, W, H, sp, small.width, small.height, W - 900 - 60, (H - 1575) / 2);
            UnityEngine.Object.DestroyImmediate(small);
            var tex = ToTexture(px, W, H);
            File.WriteAllBytes(Path.Combine(dir, "00_hero_vr_and_mobile.jpg"), tex.EncodeToJPG(92));
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static Color32[] Background(int w, int h, Vector2 glowCentre, float glowRadius)
        {
            var px = new Color32[w * h];
            var glow = new Color(1f, 0.54f, 0.12f);
            for (int y = 0; y < h; y++)
            {
                Color row = Color.Lerp(BgBottom, BgTop, y / (float)(h - 1));
                for (int x = 0; x < w; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), glowCentre) / glowRadius;
                    float g = Mathf.Clamp01(1f - d);
                    px[y * w + x] = row + glow * (g * g * 0.13f);
                }
            }
            return px;
        }

        private static void DrawPhone(Color32[] px, int w, int h, Texture2D screen, float cx, float cy, float scale)
        {
            int sw = Mathf.RoundToInt(screen.width * scale), sh = Mathf.RoundToInt(screen.height * scale);
            const int bezel = 30;
            int bw = sw + bezel * 2, bh = sh + bezel * 2;
            int bx = Mathf.RoundToInt(cx - bw * 0.5f), by = Mathf.RoundToInt(cy - bh * 0.5f);
            Shadow(px, w, h, bx, by, bw, bh, 120f, 70f, 0.6f);
            FillRounded(px, w, h, bx - 4, by - 4, bw + 8, bh + 8, 124f, new Color(0.32f, 0.34f, 0.38f));  // metal rim
            FillRounded(px, w, h, bx, by, bw, bh, 120f, new Color(0.035f, 0.035f, 0.04f));                // body
            var scaled = Scaled(screen, sw, sh);
            Paste(px, w, h, scaled.GetPixels32(), sw, sh, bx + bezel, by + bezel, 92f, default);
            UnityEngine.Object.DestroyImmediate(scaled);
            // Punch-hole camera.
            FillRounded(px, w, h, Mathf.RoundToInt(cx - 15), by + bh - bezel - 52, 30, 30, 15f, new Color(0.02f, 0.02f, 0.025f));
            // Side buttons.
            FillRounded(px, w, h, bx + bw + 2, by + bh - 520, 10, 170, 5f, new Color(0.28f, 0.3f, 0.33f));
            FillRounded(px, w, h, bx + bw + 2, by + bh - 760, 10, 110, 5f, new Color(0.28f, 0.3f, 0.33f));
        }

        private static float RoundedCoverage(float x, float y, float rx, float ry, float rw, float rh, float r)
        {
            float qx = Mathf.Abs(x - (rx + rw * 0.5f)) - (rw * 0.5f - r);
            float qy = Mathf.Abs(y - (ry + rh * 0.5f)) - (rh * 0.5f - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            return Mathf.Clamp01(0.5f - outside);
        }

        private static void FillRounded(Color32[] px, int w, int h, int rx, int ry, int rw, int rh, float r, Color c)
        {
            for (int y = Mathf.Max(0, ry); y < Mathf.Min(h, ry + rh); y++)
            for (int x = Mathf.Max(0, rx); x < Mathf.Min(w, rx + rw); x++)
            {
                float a = RoundedCoverage(x + 0.5f, y + 0.5f, rx, ry, rw, rh, r);
                if (a <= 0f) continue;
                int i = y * w + x;
                px[i] = Color.Lerp(px[i], c, a);
            }
        }

        private static void Shadow(Color32[] px, int w, int h, int rx, int ry, int rw, int rh, float r, float blur, float strength)
        {
            int pad = (int)blur;
            for (int y = Mathf.Max(0, ry - pad - 30); y < Mathf.Min(h, ry + rh + pad); y++)
            for (int x = Mathf.Max(0, rx - pad); x < Mathf.Min(w, rx + rw + pad); x++)
            {
                float qx = Mathf.Abs(x - (rx + rw * 0.5f)) - (rw * 0.5f - r);
                float qy = Mathf.Abs(y + 30 - (ry + rh * 0.5f)) - (rh * 0.5f - r); // offset downwards
                float dist = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                float a = Mathf.Clamp01(1f - dist / blur) * strength;
                if (a <= 0f) continue;
                int i = y * w + x;
                px[i] = Color.Lerp(px[i], Color.black, a * a);
            }
        }

        private static void Paste(Color32[] dst, int w, int h, Color32[] src, int sw, int sh, int ox, int oy, float radius, Color32 border)
        {
            for (int y = 0; y < sh; y++)
            {
                int dy = oy + y;
                if (dy < 0 || dy >= h) continue;
                for (int x = 0; x < sw; x++)
                {
                    int dx = ox + x;
                    if (dx < 0 || dx >= w) continue;
                    float a = RoundedCoverage(x + 0.5f, y + 0.5f, 0, 0, sw, sh, radius);
                    if (a <= 0f) continue;
                    int i = dy * w + dx;
                    Color c = src[y * sw + x];
                    if (border.a > 0)
                    {
                        float inner = RoundedCoverage(x + 0.5f, y + 0.5f, 2, 2, sw - 4, sh - 4, radius - 2);
                        c = Color.Lerp(c, (Color)border, (1f - inner) * (border.a / 255f) * 4f);
                    }
                    dst[i] = Color.Lerp(dst[i], c, a);
                }
            }
        }

        /// <summary>Pastes a composed mockup, skipping its own background (keeps only the phone and its shadow).</summary>
        private static void PasteMasked(Color32[] dst, int w, int h, Color32[] src, int sw, int sh, int ox, int oy)
        {
            for (int y = 0; y < sh; y++)
            {
                int dy = oy + y;
                if (dy < 0 || dy >= h) continue;
                float t = y / (float)(sh - 1);
                Color bg = Color.Lerp(BgBottom, BgTop, t);
                for (int x = 0; x < sw; x++)
                {
                    int dx = ox + x;
                    if (dx < 0 || dx >= w) continue;
                    Color c = src[y * sw + x];
                    // Distance from the mockup background (gradient + faint glow): background pixels blend away.
                    float diff = Mathf.Abs(c.r - bg.r) + Mathf.Abs(c.g - bg.g) + Mathf.Abs(c.b - bg.b);
                    float a = Mathf.Clamp01((diff - 0.06f) * 8f);
                    int i = dy * w + dx;
                    dst[i] = Color.Lerp(dst[i], c, a);
                }
            }
        }

        private static Texture2D ToTexture(Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------------ helpers

        private static Material Mat(Color c, float metallic, float smoothness)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private static Material Emissive(Color c, float intensity)
        {
            var m = Mat(c, 0f, 0.5f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        private static GameObject Block(string name, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        private static Texture2D LoadPumpImage()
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
            catch (Exception ex) { Debug.LogWarning("[Showcase] pump image: " + ex.Message); }
            return null;
        }
    }
}
