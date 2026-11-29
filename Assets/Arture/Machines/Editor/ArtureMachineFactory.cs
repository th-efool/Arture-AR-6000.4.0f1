using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Arture.Machines.Editor
{
    /// <summary>
    /// Builds the demo machine models that ship with the app (original, procedural, real scale in metres) and registers them:
    /// <list type="bullet">
    /// <item><b>ATR-CNC-LATHE-002</b> CNC turning centre (<see cref="MachineType.CNC"/>, 13 parts).</item>
    /// <item><b>ATR-AIRCOMP-003</b> reciprocating air compressor on a horizontal tank (14 parts).</item>
    /// <item><b>ATR-CONV-004</b> 3 m belt conveyor with gearmotor drive (12 parts).</item>
    /// </list>
    /// Each part is a direct child of the root (one GameObject per <c>MachineDefinitions</c> enum value), so highlighting and
    /// x-ray work exactly like the pump. Every model carries a white <c>MarkerPlate</c> on its front showing where to stick the
    /// printed marker; the default calibration written to <c>MachineCalibrations.json</c> is derived from that plate, so a
    /// marker stuck there aligns the model with no tuning. Machine front = -Z, up = +Y, origin = floor centre.
    /// Menu: Tools ▸ Arture ▸ Machines ▸ Build Demo Machines. Batch: <c>-executeMethod Arture.Machines.Editor.ArtureMachineFactory.BuildAllBatch</c>.
    /// </summary>
    public static class ArtureMachineFactory
    {
        private const string MaterialFolder = "Assets/Arture/Machines/Models/Materials";
        private const string PrefabFolder = "Assets/Resources/Machines";
        private const string CalibrationsPath = "Assets/Resources/MachineCalibrations.json";
        private const float MarkerPlateSize = 0.24f; // a 20 cm print plus a 2 cm white margin

        private sealed class Spec
        {
            public string Id, DisplayName, PrefabName, Location;
            public MachineType Type;
            public string[] Aliases;
            public Func<Builder, Vector3> Build; // returns the marker plate's front-face centre (machine space)
        }

        private static readonly Spec[] Specs =
        {
            new Spec { Id = "ATR-CNC-LATHE-002", DisplayName = "CNC lathe", PrefabName = "CncLathe", Type = MachineType.CNC,
                Aliases = new[] { "CNC", "lathe", "turning centre", "turning center", "CNC two" }, Location = "Machine shop, cell 2", Build = BuildLathe },
            new Spec { Id = "ATR-AIRCOMP-003", DisplayName = "Air compressor", PrefabName = "AirCompressor", Type = MachineType.ReciprocatingAirCompressor,
                Aliases = new[] { "compressor", "air compressor", "receiver tank" }, Location = "Utility room", Build = BuildCompressor },
            new Spec { Id = "ATR-CONV-004", DisplayName = "Belt conveyor", PrefabName = "BeltConveyor", Type = MachineType.BeltConveyor,
                Aliases = new[] { "conveyor", "belt conveyor", "line conveyor" }, Location = "Packing line 1", Build = BuildConveyor },
        };

        [MenuItem("Tools/Arture/Machines/Build Demo Machines (CNC lathe, compressor, conveyor)")]
        public static void BuildAllMenu()
        {
            string summary = BuildAll();
            EditorUtility.DisplayDialog("Demo machines", summary, "OK");
        }

        public static void BuildAllBatch()
        {
            int code = 0;
            try { Debug.Log("[ArtureMachineFactory] " + BuildAll()); }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            EditorApplication.Exit(code);
        }

        public static string BuildAll()
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(PrefabFolder);
            MeshLibrary.Begin();
            var catalog = MachineCatalogEditor.LoadCatalog();
            var lines = new List<string>();

            foreach (var spec in Specs)
            {
                var b = new Builder(spec.PrefabName);
                Vector3 plate = spec.Build(b);
                b.MarkerPlate(plate);
                string path = $"{PrefabFolder}/{spec.PrefabName}.prefab";
                b.SaveAsPrefab(path, spec.Id, spec.DisplayName, spec.Type);

                var entry = catalog.Get(spec.Id) ?? new MachineCatalogEntry();
                entry.machineId = spec.Id;
                entry.displayName = spec.DisplayName;
                entry.machineType = spec.Type.ToString();
                entry.prefab = MachineCatalogEditor.ResourcesPathOf(path);
                entry.authoredScale = 1f;
                entry.markerWidthMeters = 0.20f;
                entry.location = spec.Location;
                entry.aliases = spec.Aliases.ToList();
                catalog.Add(entry);

                WriteCalibration(spec.Id, PlateCalibration(plate));
                lines.Add($"{spec.DisplayName} ({spec.Id}): {b.PartCount} parts → {path}");
            }

            MachineCatalogEditor.SaveCatalog(catalog);
            AssetDatabase.SaveAssets();
            string ids = Arture.Calibration.Editor.ArtureMarkerTool.SetupAll();
            lines.Add("Markers: " + ids);
            return string.Join("\n", lines);
        }

        // ------------------------------------------------------------------ calibration from the marker plate

        /// <summary>
        /// Calibration that puts the machine back where it was built when a marker is stuck on the plate (front face, facing -Z,
        /// TOP up). Marker frame there: +Y = machine -Z, +Z = machine +Y, +X = machine +X, i.e. machine = marker × Rx(90°).
        /// Offset p (marker frame) = -(Rx(90°) × plateCentre).
        /// </summary>
        public static (Vector3 pos, Vector3 rot) PlateCalibration(Vector3 plateFrontCentre)
        {
            var r = Quaternion.Euler(90f, 0f, 0f);
            return (-(r * plateFrontCentre), new Vector3(90f, 0f, 0f));
        }

        /// <summary>Marker pose (machine space) for a print on the plate: the inverse of <see cref="PlateCalibration"/>.</summary>
        public static Pose PlateMarkerPose(Vector3 plateFrontCentre) => new Pose(plateFrontCentre, Quaternion.Inverse(Quaternion.Euler(90f, 0f, 0f)));

        private static void WriteCalibration(string id, (Vector3 pos, Vector3 rot) cal)
        {
            var root = File.Exists(CalibrationsPath) ? JObject.Parse(File.ReadAllText(CalibrationsPath)) : new JObject { ["schemaVersion"] = 1 };
            // Note: assigning a token that already has a parent stores a copy, so only assign a new array.
            if (!(root["machines"] is JArray list)) { list = new JArray(); root["machines"] = list; }
            var existing = list.OfType<JObject>().FirstOrDefault(t => string.Equals((string)t["machineId"], id, StringComparison.OrdinalIgnoreCase));
            if (existing != null) list.Remove(existing);
            list.Add(new JObject
            {
                ["machineId"] = id,
                ["posX"] = R(cal.pos.x), ["posY"] = R(cal.pos.y), ["posZ"] = R(cal.pos.z),
                ["rotX"] = R(cal.rot.x), ["rotY"] = R(cal.rot.y), ["rotZ"] = R(cal.rot.z),
                ["scale"] = 1.0,
                ["markerWidthMeters"] = 0.2
            });
            File.WriteAllText(CalibrationsPath, root.ToString(Newtonsoft.Json.Formatting.Indented) + "\n");
            AssetDatabase.ImportAsset(CalibrationsPath);
        }

        private static double R(float v) => Math.Round(v, 4);

        // ------------------------------------------------------------------ CNC lathe (≈2.3 × 1.9 × 1.5 m)

        private static Vector3 BuildLathe(Builder b)
        {
            var paint = b.Mat("Lathe_Paint", new Color(0.82f, 0.84f, 0.85f), 0.1f, 0.45f);
            var accent = b.Mat("Lathe_Accent", new Color(0.13f, 0.36f, 0.58f), 0.1f, 0.5f);
            var steel = b.Mat("Steel", new Color(0.72f, 0.74f, 0.76f), 0.85f, 0.62f);
            var dark = b.Mat("DarkSteel", new Color(0.22f, 0.23f, 0.25f), 0.6f, 0.4f);
            var window = b.Mat("Window", new Color(0.55f, 0.68f, 0.74f), 0.0f, 0.9f);
            var screen = b.Mat("Screen", new Color(0.05f, 0.12f, 0.22f), 0.0f, 0.85f);
            var red = b.Mat("SafetyRed", new Color(0.85f, 0.08f, 0.07f), 0.0f, 0.55f);
            var yellow = b.Mat("SafetyYellow", new Color(0.98f, 0.78f, 0.05f), 0.0f, 0.45f);
            var black = b.Mat("Rubber", new Color(0.06f, 0.06f, 0.07f), 0.0f, 0.25f);
            var coolant = b.Mat("Lathe_Tank", new Color(0.18f, 0.42f, 0.30f), 0.2f, 0.45f);

            // Bed: plinth + hardened guideways.
            var bed = b.Part("Bed");
            b.Box(bed, "Plinth", new Vector3(0f, 0.4f, 0f), new Vector3(2.2f, 0.8f, 0.9f), paint);
            b.Box(bed, "PlinthKick", new Vector3(0f, 0.04f, -0.02f), new Vector3(2.24f, 0.08f, 0.9f), dark);
            b.Box(bed, "WayFront", new Vector3(0f, 0.83f, -0.12f), new Vector3(1.9f, 0.06f, 0.09f), steel);
            b.Box(bed, "WayBack", new Vector3(0f, 0.83f, 0.16f), new Vector3(1.9f, 0.06f, 0.09f), steel);

            var tray = b.Part("ChipTray");
            b.Box(tray, "Tray", new Vector3(0.1f, 0.815f, -0.33f), new Vector3(1.5f, 0.03f, 0.2f), dark);
            b.Box(tray, "Lip", new Vector3(0.1f, 0.845f, -0.43f), new Vector3(1.5f, 0.05f, 0.015f), dark);

            var head = b.Part("Headstock");
            b.Box(head, "Housing", new Vector3(-0.78f, 1.09f, 0.02f), new Vector3(0.48f, 0.52f, 0.6f), accent);
            b.Box(head, "Cap", new Vector3(-0.78f, 1.37f, 0.02f), new Vector3(0.46f, 0.04f, 0.56f), paint);

            var spindle = b.Part("Spindle");
            b.Cyl(spindle, "Nose", new Vector3(-0.5f, 1.12f, 0f), 0.095f, 0.1f, 'x', steel);
            b.Cyl(spindle, "Flange", new Vector3(-0.53f, 1.12f, 0f), 0.12f, 0.03f, 'x', dark);

            var chuck = b.Part("Chuck");
            b.Cyl(chuck, "Body", new Vector3(-0.39f, 1.12f, 0f), 0.16f, 0.12f, 'x', steel);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                var p = new Vector3(-0.32f, 1.12f + Mathf.Sin(a) * 0.09f, Mathf.Cos(a) * 0.09f);
                b.Box(chuck, "Jaw" + (i + 1), p, new Vector3(0.05f, 0.05f, 0.05f), dark, new Vector3(-i * 120f, 0f, 0f));
            }
            b.Cyl(b.Group("Workpiece"), "Bar", new Vector3(0.03f, 1.12f, 0f), 0.035f, 0.72f, 'x', steel);

            var tail = b.Part("Tailstock");
            b.Box(tail, "Body", new Vector3(0.68f, 1.0f, 0.02f), new Vector3(0.3f, 0.3f, 0.36f), accent);
            b.Cyl(tail, "Quill", new Vector3(0.47f, 1.12f, 0f), 0.045f, 0.16f, 'x', steel);
            b.Cyl(tail, "Handwheel", new Vector3(0.85f, 1.12f, 0f), 0.08f, 0.02f, 'x', dark);

            var carriage = b.Part("Carriage");
            b.Box(carriage, "Saddle", new Vector3(0.18f, 0.9f, -0.02f), new Vector3(0.42f, 0.08f, 0.5f), paint);
            b.Box(carriage, "CrossSlide", new Vector3(0.18f, 0.97f, -0.12f), new Vector3(0.3f, 0.06f, 0.3f), dark);

            var turret = b.Part("ToolTurret");
            b.Cyl(turret, "Disc", new Vector3(0.18f, 1.06f, -0.2f), 0.14f, 0.1f, 'y', steel);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                b.Box(turret, "Tool" + (i + 1), new Vector3(0.18f, 1.06f, -0.2f) + dir * 0.15f, new Vector3(0.035f, 0.035f, 0.07f), dark, new Vector3(0f, a, 0f));
            }

            // Enclosure (not a part): back, top, sides, fixed front panels.
            var enc = b.Group("Enclosure");
            b.Box(enc, "Back", new Vector3(0f, 1.32f, 0.44f), new Vector3(2.2f, 1.04f, 0.03f), paint);
            b.Box(enc, "Top", new Vector3(0f, 1.85f, 0f), new Vector3(2.2f, 0.04f, 0.92f), paint);
            b.Box(enc, "Left", new Vector3(-1.09f, 1.32f, 0f), new Vector3(0.03f, 1.04f, 0.9f), paint);
            b.Box(enc, "Right", new Vector3(1.09f, 1.32f, 0f), new Vector3(0.03f, 1.04f, 0.9f), paint);
            b.Box(enc, "FrontLeft", new Vector3(-0.8f, 1.32f, -0.44f), new Vector3(0.6f, 1.04f, 0.03f), paint);
            b.Box(enc, "FrontRight", new Vector3(0.845f, 1.32f, -0.44f), new Vector3(0.49f, 1.04f, 0.03f), paint);
            b.Box(enc, "Stripe", new Vector3(0f, 1.78f, -0.455f), new Vector3(2.2f, 0.06f, 0.01f), accent);

            var door = b.Part("SafetyDoor");
            b.Box(door, "Frame", new Vector3(0.05f, 1.32f, -0.47f), new Vector3(1.1f, 1.0f, 0.03f), paint);
            b.Box(door, "Window", new Vector3(0.1f, 1.38f, -0.488f), new Vector3(0.78f, 0.52f, 0.01f), window);
            b.Box(door, "Handle", new Vector3(-0.4f, 1.3f, -0.51f), new Vector3(0.03f, 0.32f, 0.04f), dark);

            var panel = b.Part("ControlPanel");
            b.Box(panel, "Pendant", new Vector3(0.83f, 1.35f, -0.5f), new Vector3(0.36f, 0.62f, 0.07f), dark);
            b.Box(panel, "Display", new Vector3(0.83f, 1.5f, -0.538f), new Vector3(0.28f, 0.2f, 0.01f), screen);
            for (int r = 0; r < 3; r++)
            for (int c = 0; c < 4; c++)
                b.Box(panel, $"Key{r}{c}", new Vector3(0.73f + c * 0.065f, 1.33f - r * 0.05f, -0.538f), new Vector3(0.045f, 0.03f, 0.01f), paint);
            b.Cyl(panel, "CycleStart", new Vector3(0.75f, 1.13f, -0.54f), 0.022f, 0.02f, 'z', b.Mat("Indicator_Green", new Color(0.1f, 0.7f, 0.25f), 0f, 0.6f));

            var estop = b.Part("EmergencyStop");
            b.Cyl(estop, "Collar", new Vector3(0.92f, 1.13f, -0.54f), 0.04f, 0.012f, 'z', yellow);
            b.Cyl(estop, "Mushroom", new Vector3(0.92f, 1.13f, -0.56f), 0.03f, 0.03f, 'z', red);

            var tank = b.Part("CoolantTank");
            b.Box(tank, "Tank", new Vector3(0.55f, 0.2f, 0.68f), new Vector3(0.7f, 0.4f, 0.42f), coolant);
            b.Box(tank, "Lid", new Vector3(0.55f, 0.41f, 0.68f), new Vector3(0.72f, 0.02f, 0.44f), dark);

            var pump = b.Part("CoolantPump");
            b.Cyl(pump, "Motor", new Vector3(0.4f, 0.53f, 0.68f), 0.07f, 0.22f, 'y', accent);
            b.Cyl(pump, "Riser", new Vector3(0.4f, 0.95f, 0.5f), 0.015f, 0.85f, 'y', black);

            // Marker plate: front of the plinth, left of the chip tray.
            return new Vector3(-0.62f, 0.45f, -0.45f);
        }

        // ------------------------------------------------------------------ air compressor (≈1.6 × 1.2 × 0.6 m)

        private static Vector3 BuildCompressor(Builder b)
        {
            var red = b.Mat("Compressor_Paint", new Color(0.74f, 0.12f, 0.1f), 0.15f, 0.55f);
            var iron = b.Mat("CastIron", new Color(0.26f, 0.27f, 0.29f), 0.5f, 0.35f);
            var alu = b.Mat("Aluminium", new Color(0.78f, 0.79f, 0.8f), 0.8f, 0.5f);
            var motorBlue = b.Mat("Motor_Blue", new Color(0.16f, 0.3f, 0.52f), 0.2f, 0.5f);
            var yellow = b.Mat("SafetyYellow", new Color(0.98f, 0.78f, 0.05f), 0.0f, 0.45f);
            var brass = b.Mat("Brass", new Color(0.8f, 0.62f, 0.25f), 0.9f, 0.6f);
            var copper = b.Mat("Copper", new Color(0.78f, 0.45f, 0.25f), 0.9f, 0.55f);
            var black = b.Mat("Rubber", new Color(0.06f, 0.06f, 0.07f), 0.0f, 0.25f);
            var white = b.Mat("GaugeFace", new Color(0.95f, 0.95f, 0.93f), 0.0f, 0.6f);
            var dark = b.Mat("DarkSteel", new Color(0.22f, 0.23f, 0.25f), 0.6f, 0.4f);

            var tank = b.Part("ReceiverTank");
            b.Cyl(tank, "Shell", new Vector3(0f, 0.4f, 0f), 0.26f, 1.2f, 'x', red);
            b.Sphere(tank, "EndLeft", new Vector3(-0.6f, 0.4f, 0f), new Vector3(0.2f, 0.52f, 0.52f), red);
            b.Sphere(tank, "EndRight", new Vector3(0.6f, 0.4f, 0f), new Vector3(0.2f, 0.52f, 0.52f), red);
            b.Box(tank, "Saddle", new Vector3(0f, 0.675f, 0f), new Vector3(1.0f, 0.025f, 0.42f), dark);

            var feet = b.Part("MountingFeet");
            foreach (float x in new[] { -0.42f, 0.42f })
            {
                b.Box(feet, "Foot" + (x < 0 ? "L" : "R"), new Vector3(x, 0.08f, 0f), new Vector3(0.08f, 0.16f, 0.5f), dark);
                b.Box(feet, "Pad" + (x < 0 ? "L" : "R"), new Vector3(x, 0.01f, 0f), new Vector3(0.12f, 0.02f, 0.54f), black);
            }

            var motor = b.Part("ElectricMotor");
            b.Cyl(motor, "Frame", new Vector3(-0.3f, 0.83f, 0.06f), 0.12f, 0.36f, 'x', motorBlue);
            b.Cyl(motor, "FanCover", new Vector3(-0.5f, 0.83f, 0.06f), 0.11f, 0.06f, 'x', dark);
            b.Box(motor, "TerminalBox", new Vector3(-0.3f, 0.97f, 0.06f), new Vector3(0.12f, 0.06f, 0.1f), motorBlue);
            b.Box(motor, "Base", new Vector3(-0.3f, 0.705f, 0.06f), new Vector3(0.3f, 0.03f, 0.22f), dark);

            var pumpPart = b.Part("CompressorPump");
            b.Box(pumpPart, "Crankcase", new Vector3(0.24f, 0.8f, 0.04f), new Vector3(0.3f, 0.22f, 0.24f), iron);
            foreach (float x in new[] { 0.17f, 0.31f })
            {
                b.Cyl(pumpPart, "Cylinder" + x.ToString("0.00", CultureInfo.InvariantCulture), new Vector3(x, 1.0f, 0.04f), 0.065f, 0.2f, 'y', iron);
                for (int f = 0; f < 4; f++)
                    b.Cyl(pumpPart, $"Fin{x:0.00}_{f}", new Vector3(x, 0.93f + f * 0.045f, 0.04f), 0.085f, 0.01f, 'y', iron);
            }

            var heads = b.Part("CylinderHead");
            foreach (float x in new[] { 0.17f, 0.31f })
                b.Box(heads, "Head" + x.ToString("0.00", CultureInfo.InvariantCulture), new Vector3(x, 1.125f, 0.04f), new Vector3(0.13f, 0.05f, 0.15f), alu);

            var filter = b.Part("AirIntakeFilter");
            foreach (float x in new[] { 0.17f, 0.31f })
                b.Cyl(filter, "Filter" + x.ToString("0.00", CultureInfo.InvariantCulture), new Vector3(x, 1.19f, -0.02f), 0.045f, 0.06f, 'y', black);

            var fly = b.Part("Flywheel");
            b.Cyl(fly, "Wheel", new Vector3(0.24f, 0.82f, 0.22f), 0.19f, 0.04f, 'z', iron);
            b.Cyl(fly, "MotorPulley", new Vector3(-0.3f, 0.83f, 0.22f), 0.05f, 0.04f, 'z', iron);

            var guard = b.Part("BeltGuard");
            b.Box(guard, "Guard", new Vector3(-0.03f, 0.83f, 0.27f), new Vector3(0.78f, 0.46f, 0.05f), yellow);

            var cooler = b.Part("Aftercooler");
            b.Cyl(cooler, "Tube", new Vector3(0.5f, 0.96f, 0.1f), 0.014f, 0.34f, 'x', copper);
            for (int f = 0; f < 8; f++)
                b.Cyl(cooler, "Fin" + f, new Vector3(0.36f + f * 0.035f, 0.96f, 0.1f), 0.03f, 0.006f, 'x', copper);
            b.Cyl(cooler, "Drop", new Vector3(0.67f, 0.82f, 0.1f), 0.014f, 0.28f, 'y', copper);

            var sw = b.Part("PressureSwitch");
            b.Box(sw, "Body", new Vector3(0.56f, 0.71f, -0.1f), new Vector3(0.11f, 0.13f, 0.08f), dark);
            b.Cyl(sw, "Knob", new Vector3(0.56f, 0.8f, -0.1f), 0.025f, 0.04f, 'y', b.Mat("SafetyRed", new Color(0.85f, 0.08f, 0.07f), 0f, 0.55f));

            var gauge = b.Part("PressureGauge");
            b.Cyl(gauge, "Case", new Vector3(0.43f, 0.76f, -0.14f), 0.05f, 0.03f, 'z', dark);
            b.Cyl(gauge, "Face", new Vector3(0.43f, 0.76f, -0.157f), 0.042f, 0.004f, 'z', white);

            var safety = b.Part("SafetyValve");
            b.Cyl(safety, "Body", new Vector3(0.45f, 0.72f, 0.12f), 0.018f, 0.07f, 'y', brass);
            b.Cyl(safety, "Ring", new Vector3(0.45f, 0.76f, 0.12f), 0.026f, 0.01f, 'y', brass);

            var drain = b.Part("DrainValve");
            b.Cyl(drain, "Body", new Vector3(0f, 0.115f, 0f), 0.014f, 0.05f, 'y', brass);
            b.Box(drain, "Lever", new Vector3(0.03f, 0.1f, 0f), new Vector3(0.06f, 0.008f, 0.012f), brass);

            var outlet = b.Part("OutletValve");
            b.Cyl(outlet, "Body", new Vector3(0.75f, 0.4f, 0f), 0.024f, 0.09f, 'x', brass);
            b.Box(outlet, "Handle", new Vector3(0.77f, 0.45f, 0f), new Vector3(0.015f, 0.08f, 0.015f), b.Mat("SafetyRed", new Color(0.85f, 0.08f, 0.07f), 0f, 0.55f));

            // Marker plate: flat bracket on the front of the tank, at axle height.
            return new Vector3(-0.15f, 0.4f, -0.275f);
        }

        // ------------------------------------------------------------------ belt conveyor (3.1 × 1.0 × 1.0 m)

        private static Vector3 BuildConveyor(Builder b)
        {
            var blue = b.Mat("Conveyor_Paint", new Color(0.12f, 0.32f, 0.6f), 0.2f, 0.45f);
            var steel = b.Mat("Steel", new Color(0.72f, 0.74f, 0.76f), 0.85f, 0.62f);
            var dark = b.Mat("DarkSteel", new Color(0.22f, 0.23f, 0.25f), 0.6f, 0.4f);
            var black = b.Mat("Rubber", new Color(0.06f, 0.06f, 0.07f), 0.0f, 0.25f);
            var beltMat = b.Mat("Belt", new Color(0.14f, 0.15f, 0.16f), 0.0f, 0.3f);
            var yellow = b.Mat("SafetyYellow", new Color(0.98f, 0.78f, 0.05f), 0.0f, 0.45f);
            var red = b.Mat("SafetyRed", new Color(0.85f, 0.08f, 0.07f), 0f, 0.55f);
            var grey = b.Mat("Enclosure_Grey", new Color(0.62f, 0.64f, 0.66f), 0.1f, 0.45f);
            var green = b.Mat("Indicator_Green", new Color(0.1f, 0.7f, 0.25f), 0f, 0.6f);

            var frame = b.Part("Frame");
            foreach (float z in new[] { -0.34f, 0.34f })
                b.Box(frame, "Channel" + (z < 0 ? "Front" : "Back"), new Vector3(0f, 0.76f, z), new Vector3(3.0f, 0.16f, 0.05f), blue);
            for (int i = 0; i < 4; i++)
                b.Box(frame, "Cross" + i, new Vector3(-1.2f + i * 0.8f, 0.635f, 0f), new Vector3(0.05f, 0.05f, 0.64f), blue);

            var legs = b.Part("SupportLegs");
            foreach (float x in new[] { -1.25f, 1.25f })
            foreach (float z in new[] { -0.34f, 0.34f })
            {
                string n = (x < 0 ? "T" : "H") + (z < 0 ? "F" : "B");
                b.Box(legs, "Leg" + n, new Vector3(x, 0.34f, z), new Vector3(0.06f, 0.68f, 0.06f), blue);
                b.Box(legs, "Foot" + n, new Vector3(x, 0.01f, z), new Vector3(0.14f, 0.02f, 0.14f), dark);
            }
            foreach (float x in new[] { -1.25f, 1.25f })
                b.Box(legs, "Brace" + (x < 0 ? "T" : "H"), new Vector3(x, 0.25f, 0f), new Vector3(0.04f, 0.04f, 0.64f), blue);

            var drive = b.Part("DriveDrum");
            b.Cyl(drive, "Drum", new Vector3(1.45f, 0.78f, 0f), 0.1f, 0.6f, 'z', steel);
            var tail = b.Part("TailDrum");
            b.Cyl(tail, "Drum", new Vector3(-1.45f, 0.78f, 0f), 0.09f, 0.6f, 'z', steel);

            var belt = b.Part("Belt");
            b.Box(belt, "CarryRun", new Vector3(0f, 0.886f, 0f), new Vector3(2.9f, 0.012f, 0.56f), beltMat);
            b.Box(belt, "ReturnRun", new Vector3(0f, 0.672f, 0f), new Vector3(2.9f, 0.012f, 0.56f), beltMat);
            b.Cyl(belt, "WrapHead", new Vector3(1.45f, 0.78f, 0f), 0.106f, 0.56f, 'z', beltMat);
            b.Cyl(belt, "WrapTail", new Vector3(-1.45f, 0.78f, 0f), 0.096f, 0.56f, 'z', beltMat);

            var idlers = b.Part("IdlerRollers");
            for (int i = 0; i < 8; i++)
                b.Cyl(idlers, "Roller" + (i + 1), new Vector3(-1.2f + i * (2.4f / 7f), 0.84f, 0f), 0.04f, 0.6f, 'z', steel);

            var gearbox = b.Part("Gearbox");
            b.Box(gearbox, "Housing", new Vector3(1.45f, 0.78f, 0.47f), new Vector3(0.22f, 0.24f, 0.2f), dark);

            var motor = b.Part("DriveMotor");
            b.Cyl(motor, "Frame", new Vector3(1.45f, 0.78f, 0.74f), 0.1f, 0.34f, 'z', blue);
            b.Cyl(motor, "FanCover", new Vector3(1.45f, 0.78f, 0.93f), 0.095f, 0.05f, 'z', dark);
            b.Box(motor, "TerminalBox", new Vector3(1.45f, 0.9f, 0.72f), new Vector3(0.1f, 0.05f, 0.1f), blue);

            var tensioner = b.Part("BeltTensioner");
            foreach (float z in new[] { -0.385f, 0.385f })
            {
                b.Box(tensioner, "Block" + (z < 0 ? "F" : "B"), new Vector3(-1.45f, 0.78f, z), new Vector3(0.1f, 0.1f, 0.04f), dark);
                b.Cyl(tensioner, "Screw" + (z < 0 ? "F" : "B"), new Vector3(-1.3f, 0.78f, z), 0.012f, 0.26f, 'x', steel);
            }

            var guards = b.Part("SideGuards");
            foreach (float z in new[] { -0.31f, 0.31f })
                b.Box(guards, "Guard" + (z < 0 ? "Front" : "Back"), new Vector3(0f, 0.95f, z), new Vector3(2.6f, 0.11f, 0.012f), yellow);

            var box = b.Part("ControlBox");
            b.Box(box, "Enclosure", new Vector3(0.9f, 0.55f, -0.43f), new Vector3(0.26f, 0.32f, 0.14f), grey);
            b.Box(box, "Bracket", new Vector3(0.9f, 0.7f, -0.38f), new Vector3(0.06f, 0.06f, 0.08f), dark);
            b.Cyl(box, "Start", new Vector3(0.84f, 0.5f, -0.505f), 0.02f, 0.02f, 'z', green);

            var estop = b.Part("EmergencyStop");
            b.Cyl(estop, "Collar", new Vector3(0.94f, 0.6f, -0.505f), 0.036f, 0.012f, 'z', yellow);
            b.Cyl(estop, "Mushroom", new Vector3(0.94f, 0.6f, -0.525f), 0.028f, 0.03f, 'z', red);

            // Marker plate: on a bracket under the front channel, left of centre.
            b.Box(b.Group("MarkerBracket"), "Bracket", new Vector3(-0.4f, 0.62f, -0.355f), new Vector3(0.06f, 0.12f, 0.02f), dark);
            return new Vector3(-0.4f, 0.55f, -0.375f);
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>
        /// Generated meshes (rounded boxes, chamfered cylinders) at real size, shared by dimension and stored as sub-assets
        /// of one file so prefabs can reference them. Rebuilt from scratch on every factory run.
        /// </summary>
        private static class MeshLibrary
        {
            private const string Path = "Assets/Arture/Machines/Models/MachineMeshes.asset";
            private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

            public static void Begin()
            {
                Cache.Clear();
                AssetDatabase.DeleteAsset(Path);
                var root = new Mesh { name = "MachineMeshes" };
                AssetDatabase.CreateAsset(root, Path);
            }

            private static Mesh Store(string key, Func<Mesh> make)
            {
                if (Cache.TryGetValue(key, out var m) && m != null) return m;
                m = make();
                m.name = key;
                m.RecalculateBounds();
                AssetDatabase.AddObjectToAsset(m, Path);
                Cache[key] = m;
                return m;
            }

            public static Mesh RoundedBox(Vector3 size)
            {
                float r = Mathf.Min(0.014f, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.22f);
                string key = string.Format(CultureInfo.InvariantCulture, "box_{0:0.####}_{1:0.####}_{2:0.####}", size.x, size.y, size.z);
                return Store(key, () => BuildRoundedBox(size * 0.5f, r, 3));
            }

            public static Mesh ChamferedCylinder(float radius, float length)
            {
                float b = Mathf.Min(0.006f, Mathf.Min(radius, length * 0.5f) * 0.2f);
                string key = string.Format(CultureInfo.InvariantCulture, "cyl_{0:0.####}_{1:0.####}", radius, length);
                return Store(key, () => BuildCylinder(radius, length, b, 40));
            }

            /// <summary>Six subdivided faces; points near edges are pulled onto quarter-circle bevels of radius <paramref name="r"/>.</summary>
            private static Mesh BuildRoundedBox(Vector3 h, float r, int steps)
            {
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var uvs = new List<Vector2>();
                var tris = new List<int>();
                Vector3 inner = new Vector3(h.x - r, h.y - r, h.z - r);

                // Coordinates along one axis: bevel arc steps at each end, flat in between.
                float[] Axis(float half, float innerHalf)
                {
                    var list = new List<float>();
                    for (int k = 0; k <= steps; k++) list.Add(-innerHalf - r * Mathf.Cos(k / (float)steps * Mathf.PI * 0.5f));
                    for (int k = steps; k >= 0; k--) list.Add(innerHalf + r * Mathf.Cos(k / (float)steps * Mathf.PI * 0.5f));
                    return list.ToArray();
                }

                var faces = new (Vector3 n, Vector3 u, Vector3 v)[]
                {
                    (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.back, Vector3.up),
                    (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.right, Vector3.back),
                    (Vector3.forward, Vector3.left, Vector3.up), (Vector3.back, Vector3.right, Vector3.up),
                };
                foreach (var f in faces)
                {
                    float hu = Mathf.Abs(Vector3.Dot(h, f.u)), hv = Mathf.Abs(Vector3.Dot(h, f.v)), hn = Mathf.Abs(Vector3.Dot(h, f.n));
                    float iu = Mathf.Abs(Vector3.Dot(inner, f.u)), iv = Mathf.Abs(Vector3.Dot(inner, f.v));
                    var us = Axis(hu, iu);
                    var vs = Axis(hv, iv);
                    int start = verts.Count;
                    for (int j = 0; j < vs.Length; j++)
                    for (int i = 0; i < us.Length; i++)
                    {
                        Vector3 p = f.n * hn + f.u * us[i] + f.v * vs[j];
                        Vector3 q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        Vector3 d = p - q;
                        Vector3 n = d.sqrMagnitude > 1e-12f ? d.normalized : f.n;
                        verts.Add(q + n * r);
                        norms.Add(n);
                        uvs.Add(new Vector2((us[i] + hu) / (2f * hu), (vs[j] + hv) / (2f * hv)));
                    }
                    int w = us.Length;
                    for (int j = 0; j < vs.Length - 1; j++)
                    for (int i = 0; i < w - 1; i++)
                    {
                        int a = start + j * w + i, b2 = a + 1, c = a + w, d = c + 1;
                        tris.Add(a); tris.Add(c); tris.Add(b2);
                        tris.Add(b2); tris.Add(c); tris.Add(d);
                    }
                }
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                FixWinding(mesh);
                mesh.RecalculateTangents();
                return mesh;
            }

            /// <summary>Y-axis cylinder: flat caps, chamfered rims (separate cap normals), smooth sides.</summary>
            private static Mesh BuildCylinder(float r, float len, float b, int sides)
            {
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var uvs = new List<Vector2>();
                var tris = new List<int>();
                float y0 = -len * 0.5f, y1 = len * 0.5f;

                // Side rings: bottom chamfer, bottom edge, top edge, top chamfer (smooth normals between).
                var profile = new (float rad, float y, Vector2 n)[]
                {
                    (r - b, y0, new Vector2(0.38f, -0.92f)),
                    (r, y0 + b, new Vector2(1f, 0f)),
                    (r, y1 - b, new Vector2(1f, 0f)),
                    (r - b, y1, new Vector2(0.38f, 0.92f)),
                };
                int ringStart = verts.Count;
                for (int p = 0; p < profile.Length; p++)
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(dir * profile[p].rad + Vector3.up * profile[p].y);
                    norms.Add((dir * profile[p].n.x + Vector3.up * profile[p].n.y).normalized);
                    uvs.Add(new Vector2(s / (float)sides, p / 3f));
                }
                int w = sides + 1;
                for (int p = 0; p < profile.Length - 1; p++)
                for (int s = 0; s < sides; s++)
                {
                    int a = ringStart + p * w + s, b2 = a + 1, c = a + w, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b2);
                    tris.Add(b2); tris.Add(c); tris.Add(d);
                }
                // Caps.
                foreach (var (y, up) in new[] { (y0, -1f), (y1, 1f) })
                {
                    int centre = verts.Count;
                    verts.Add(new Vector3(0f, y, 0f)); norms.Add(Vector3.up * up); uvs.Add(new Vector2(0.5f, 0.5f));
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s / (float)sides * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * (r - b), y, Mathf.Sin(a) * (r - b)));
                        norms.Add(Vector3.up * up);
                        uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
                    }
                    for (int s = 0; s < sides; s++) { tris.Add(centre); tris.Add(centre + 1 + s); tris.Add(centre + 2 + s); }
                }
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                FixWinding(mesh);
                mesh.RecalculateTangents();
                return mesh;
            }

            /// <summary>Makes every triangle's winding agree with its vertex normals (outward faces render, back faces cull).</summary>
            private static void FixWinding(Mesh mesh)
            {
                var v = mesh.vertices;
                var n = mesh.normals;
                var t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Vector3 avg = n[t[i]] + n[t[i + 1]] + n[t[i + 2]];
                    if (Vector3.Dot(face, avg) < 0f) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
                }
                mesh.triangles = t;
            }
        }

        // ------------------------------------------------------------------ builder

        private sealed class Builder
        {
            public readonly Transform Root;
            private readonly Dictionary<string, Transform> _parts = new Dictionary<string, Transform>();
            private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

            public int PartCount => _parts.Count;

            public Builder(string name)
            {
                Root = new GameObject(name).transform;
            }

            public Transform Part(string enumName)
            {
                var t = Group(enumName);
                _parts[enumName] = t;
                return t;
            }

            public Transform Group(string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(Root, false);
                return t;
            }

            public Material Mat(string name, Color color, float metallic, float smoothness)
            {
                if (Materials.TryGetValue(name, out var cached) && cached != null) return cached;
                string path = $"{MaterialFolder}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.shader = shader;
                mat.SetColor("_BaseColor", color);
                mat.color = color;
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                Materials[name] = mat;
                return mat;
            }

            /// <summary>Box with softly bevelled edges (real size mesh, so bevels never stretch).</summary>
            public GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material m, Vector3 euler = default)
            {
                var go = MeshObject(parent, name, MeshLibrary.RoundedBox(size), m);
                go.transform.localPosition = center;
                go.transform.localRotation = Quaternion.Euler(euler);
                return go;
            }

            /// <summary>Smooth 40-sided cylinder of <paramref name="radius"/> and <paramref name="length"/> along the given axis, chamfered rims.</summary>
            public GameObject Cyl(Transform parent, string name, Vector3 center, float radius, float length, char axis, Material m)
            {
                var go = MeshObject(parent, name, MeshLibrary.ChamferedCylinder(radius, length), m);
                go.transform.localPosition = center;
                go.transform.localRotation = axis == 'x' ? Quaternion.Euler(0f, 0f, 90f) : axis == 'z' ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                return go;
            }

            private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material m)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                return go;
            }

            public GameObject Sphere(Transform parent, string name, Vector3 center, Vector3 size, Material m)
            {
                var go = Primitive(PrimitiveType.Sphere, parent, name, m);
                go.transform.localPosition = center;
                go.transform.localScale = size;
                return go;
            }

            private static GameObject Primitive(PrimitiveType type, Transform parent, string name, Material m)
            {
                var go = GameObject.CreatePrimitive(type);
                go.name = name;
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                return go;
            }

            /// <summary>White plate with a dark outline on the machine front: where the 20 cm marker print goes.</summary>
            public void MarkerPlate(Vector3 frontCentre)
            {
                var g = Group("MarkerPlate");
                var white = Mat("MarkerPlate_White", new Color(0.96f, 0.96f, 0.95f), 0f, 0.3f);
                var edge = Mat("MarkerPlate_Edge", new Color(0.1f, 0.1f, 0.11f), 0f, 0.3f);
                const float t = 0.006f;
                Box(g, "Plate", frontCentre + new Vector3(0f, 0f, t * 0.5f), new Vector3(MarkerPlateSize, MarkerPlateSize, t), white);
                float s = MarkerPlateSize, e = 0.008f;
                Box(g, "EdgeTop", frontCentre + new Vector3(0f, s * 0.5f - e * 0.5f, -0.0005f), new Vector3(s, e, 0.002f), edge);
                Box(g, "EdgeBottom", frontCentre + new Vector3(0f, -s * 0.5f + e * 0.5f, -0.0005f), new Vector3(s, e, 0.002f), edge);
                Box(g, "EdgeLeft", frontCentre + new Vector3(-s * 0.5f + e * 0.5f, 0f, -0.0005f), new Vector3(e, s, 0.002f), edge);
                Box(g, "EdgeRight", frontCentre + new Vector3(s * 0.5f - e * 0.5f, 0f, -0.0005f), new Vector3(e, s, 0.002f), edge);
                // TOP arrow so the print goes on the right way up.
                Box(g, "TopTick", frontCentre + new Vector3(0f, s * 0.5f - 0.02f, -0.0005f), new Vector3(0.03f, 0.012f, 0.002f), edge);
            }

            public void SaveAsPrefab(string path, string id, string displayName, MachineType type)
            {
                var profile = Root.gameObject.AddComponent<MachineProfile>();
                profile.MachineID = id;
                profile.Name = displayName;
                profile.MachineType = type;
                var enumType = MachineDefinitions.GetComponentEnumType(type);
                var values = Enum.GetValues(enumType);
                var comps = new MachineComponent[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    var v = (Enum)values.GetValue(i);
                    var c = new MachineComponent(Convert.ToInt32(v));
                    if (!_parts.TryGetValue(v.ToString(), out var t))
                        throw new InvalidOperationException($"{displayName}: no geometry for part {v}.");
                    c.GameObjectRef = t.gameObject;
                    c.ComponentDescription = MachineDefinitions.GetComponentDescription(v);
                    comps[i] = c;
                }
                var extra = _parts.Keys.Where(k => !Enum.GetNames(enumType).Contains(k)).ToList();
                if (extra.Count > 0) throw new InvalidOperationException($"{displayName}: parts not in {enumType.Name}: {string.Join(", ", extra)}");
                profile.Components = comps;
                Root.gameObject.AddComponent<MachineInteraction>();

                PrefabUtility.SaveAsPrefabAsset(Root.gameObject, path, out bool ok);
                UnityEngine.Object.DestroyImmediate(Root.gameObject);
                if (!ok) throw new InvalidOperationException("Could not save " + path);
            }
        }
    }
}
