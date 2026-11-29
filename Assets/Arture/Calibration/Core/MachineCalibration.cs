using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace Arture.Calibration
{
    /// <summary>
    /// Where a machine model sits relative to its marker, in the marker's frame
    /// (origin = marker centre, +Y out of the surface, +Z toward the marker's top edge, +X to its right).
    /// </summary>
    [Serializable]
    public sealed class MachineCalibration
    {
        public string machineId = "";
        /// <summary>Metres, marker frame.</summary>
        public float posX, posY, posZ;
        /// <summary>Degrees, applied after the marker rotation (Unity Euler order Z, X, Y).</summary>
        public float rotX, rotY, rotZ;
        /// <summary>Uniform size multiplier on the machine's own authored scale.</summary>
        public float scale = 1f;
        /// <summary>Printed width of the marker in metres (the reference image's physical size).</summary>
        public float markerWidthMeters = 0.2f;

        public MachineCalibration Clone() => (MachineCalibration)MemberwiseClone();

        public bool IsIdentity =>
            Math.Abs(posX) < 1e-6f && Math.Abs(posY) < 1e-6f && Math.Abs(posZ) < 1e-6f &&
            Math.Abs(rotX) < 1e-6f && Math.Abs(rotY) < 1e-6f && Math.Abs(rotZ) < 1e-6f && Math.Abs(scale - 1f) < 1e-6f;

        /// <summary>Keeps values sane after loading a file someone edited by hand.</summary>
        public void Normalize()
        {
            posX = Clean(posX, 0f); posY = Clean(posY, 0f); posZ = Clean(posZ, 0f);
            rotX = Clean(rotX, 0f); rotY = Clean(rotY, 0f); rotZ = Clean(rotZ, 0f);
            scale = Clamp(Clean(scale, 1f), 0.05f, 20f);
            markerWidthMeters = Clamp(Clean(markerWidthMeters, 0.2f), 0.02f, 3f);
            posX = Clamp(posX, -50f, 50f); posY = Clamp(posY, -50f, 50f); posZ = Clamp(posZ, -50f, 50f);
            machineId = machineId ?? "";
        }

        private static float Clean(float v, float fallback) => float.IsNaN(v) || float.IsInfinity(v) ? fallback : v;
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        public string Summary() => string.Format(CultureInfo.InvariantCulture,
            "pos ({0:0.000}, {1:0.000}, {2:0.000}) m · rot ({3:0.0}, {4:0.0}, {5:0.0})° · scale {6:0.000}", posX, posY, posZ, rotX, rotY, rotZ, scale);
    }

    /// <summary>
    /// Calibrations per machine id. Two layers: shipped defaults (a JSON asset in the app) and overrides saved on the device
    /// (what the debug panel writes). Overrides win. <see cref="ExportJson"/> produces the shipped-defaults format, so a tuned
    /// override can be pasted into the defaults file and become the default for everyone.
    /// </summary>
    public sealed class CalibrationStore
    {
        private sealed class FileShape
        {
            public int schemaVersion = 1;
            public List<MachineCalibration> machines = new List<MachineCalibration>();
        }

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings { Formatting = Formatting.Indented };

        private readonly string _overridePath;
        private readonly Dictionary<string, MachineCalibration> _defaults = new Dictionary<string, MachineCalibration>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, MachineCalibration> _overrides = new Dictionary<string, MachineCalibration>(StringComparer.OrdinalIgnoreCase);

        public CalibrationStore(string overridePath, string defaultsJson)
        {
            _overridePath = overridePath ?? throw new ArgumentNullException(nameof(overridePath));
            Load(defaultsJson, _defaults);
            if (File.Exists(_overridePath))
            {
                try { Load(File.ReadAllText(_overridePath), _overrides); }
                catch (Exception) { _overrides.Clear(); } // a corrupt file must never block the app
            }
        }

        private static void Load(string json, Dictionary<string, MachineCalibration> into)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            FileShape shape;
            try { shape = JsonConvert.DeserializeObject<FileShape>(json); }
            catch (Exception) { return; }
            if (shape?.machines == null) return;
            foreach (var m in shape.machines)
            {
                if (m == null || string.IsNullOrWhiteSpace(m.machineId)) continue;
                m.Normalize();
                into[m.machineId.Trim()] = m;
            }
        }

        public bool HasOverride(string machineId) => !string.IsNullOrWhiteSpace(machineId) && _overrides.ContainsKey(machineId.Trim());
        public bool HasDefault(string machineId) => !string.IsNullOrWhiteSpace(machineId) && _defaults.ContainsKey(machineId.Trim());

        /// <summary>The calibration to use: override, else default, else identity (the machine sits at the marker centre).</summary>
        public MachineCalibration Get(string machineId)
        {
            string id = (machineId ?? "").Trim();
            if (_overrides.TryGetValue(id, out var o)) return o.Clone();
            if (_defaults.TryGetValue(id, out var d)) return d.Clone();
            return new MachineCalibration { machineId = id };
        }

        /// <summary>Saves this calibration on the device as the machine's default.</summary>
        public void SaveOverride(MachineCalibration calibration)
        {
            if (calibration == null || string.IsNullOrWhiteSpace(calibration.machineId)) return;
            var copy = calibration.Clone();
            copy.Normalize();
            _overrides[copy.machineId.Trim()] = copy;
            Persist();
        }

        public bool ClearOverride(string machineId)
        {
            bool removed = !string.IsNullOrWhiteSpace(machineId) && _overrides.Remove(machineId.Trim());
            if (removed) Persist();
            return removed;
        }

        /// <summary>JSON in the shipped-defaults format for one machine (what to paste into the defaults asset).</summary>
        public string ExportJson(MachineCalibration calibration)
        {
            var shape = new FileShape();
            if (calibration != null) shape.machines.Add(calibration);
            return JsonConvert.SerializeObject(shape, JsonSettings);
        }

        private void Persist()
        {
            var shape = new FileShape();
            shape.machines.AddRange(_overrides.Values);
            string dir = Path.GetDirectoryName(_overridePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _overridePath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(shape, JsonSettings));
            if (File.Exists(_overridePath)) File.Replace(tmp, _overridePath, null);
            else File.Move(tmp, _overridePath);
        }
    }
}
