using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Arture.Machines
{
    /// <summary>One machine the app knows: how to recognise it (marker / QR payload / aliases) and how to summon it (prefab).</summary>
    [Serializable]
    public sealed class MachineCatalogEntry
    {
        /// <summary>Asset code. Also the AR reference image name and the id inside the printed QR (<c>arture:marker:&lt;id&gt;</c>).</summary>
        public string machineId = "";
        /// <summary>What workers call it ("Demo water pump"). Shown in the HUD and spoken by the assistant.</summary>
        public string displayName = "";
        /// <summary><c>MachineType</c> enum name (component vocabulary), e.g. "CentrifugalWaterPump".</summary>
        public string machineType = "";
        /// <summary>Resources path of the prefab (no extension), e.g. "Machines/WaterPump". Empty = the machine is placed in the scene.</summary>
        public string prefab = "";
        /// <summary>Scale the prefab root gets when spawned (the model's authored size); calibration scale multiplies this.</summary>
        public float authoredScale = 1f;
        /// <summary>Printed marker width in metres (edge to edge).</summary>
        public float markerWidthMeters = 0.20f;
        /// <summary>Other codes or names that mean this machine: old asset tags, nameplate serials, spoken nicknames.</summary>
        public List<string> aliases = new List<string>();
        /// <summary>Optional: where it is ("Bay 3, pump room"). Given to the assistant as context.</summary>
        public string location = "";

        [JsonIgnore] public string Label => string.IsNullOrWhiteSpace(displayName) ? machineId : displayName;
        [JsonIgnore] public bool HasPrefab => !string.IsNullOrWhiteSpace(prefab);

        internal void Normalize()
        {
            machineId = (machineId ?? "").Trim();
            displayName = (displayName ?? "").Trim();
            machineType = (machineType ?? "").Trim();
            prefab = (prefab ?? "").Trim();
            location = (location ?? "").Trim();
            if (float.IsNaN(authoredScale) || authoredScale <= 0f) authoredScale = 1f;
            if (float.IsNaN(markerWidthMeters) || markerWidthMeters < 0.02f || markerWidthMeters > 3f) markerWidthMeters = 0.20f;
            aliases = (aliases ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>
    /// The list of machines the app can recognise and summon, loaded from <c>Resources/MachineCatalog.json</c>.
    /// Adding a machine = one JSON entry + its prefab (see Memory/06 "Add a machine"). Unity-free so it is unit-tested.
    /// </summary>
    public sealed class MachineCatalog
    {
        public const string MarkerPrefix = "arture:marker:";

        private sealed class FileShape
        {
            public int schemaVersion = 1;
            public string defaultMachineId = "";
            public List<MachineCatalogEntry> machines = new List<MachineCatalogEntry>();
        }

        private readonly List<MachineCatalogEntry> _entries = new List<MachineCatalogEntry>();
        private readonly Dictionary<string, MachineCatalogEntry> _byKey = new Dictionary<string, MachineCatalogEntry>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<MachineCatalogEntry> Entries => _entries;
        public string DefaultMachineId { get; private set; } = "";
        public int Count => _entries.Count;

        public static MachineCatalog Parse(string json)
        {
            var catalog = new MachineCatalog();
            if (string.IsNullOrWhiteSpace(json)) return catalog;
            FileShape shape;
            try { shape = JsonConvert.DeserializeObject<FileShape>(json); }
            catch (Exception) { return catalog; } // a broken file must never stop the app; it just knows no machines
            if (shape?.machines == null) return catalog;
            foreach (var e in shape.machines) catalog.Add(e);
            catalog.DefaultMachineId = (shape.defaultMachineId ?? "").Trim();
            if (catalog.DefaultMachineId.Length == 0 && catalog._entries.Count > 0) catalog.DefaultMachineId = catalog._entries[0].machineId;
            return catalog;
        }

        /// <summary>Adds (or replaces, same id) an entry. Returns false for an entry without an id.</summary>
        public bool Add(MachineCatalogEntry entry)
        {
            if (entry == null) return false;
            entry.Normalize();
            if (entry.machineId.Length == 0) return false;
            int existing = _entries.FindIndex(e => string.Equals(e.machineId, entry.machineId, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _entries[existing] = entry; else _entries.Add(entry);
            Reindex();
            return true;
        }

        private void Reindex()
        {
            _byKey.Clear();
            foreach (var e in _entries) // ids first so an alias can never shadow a real id
                _byKey[Key(e.machineId)] = e;
            foreach (var e in _entries)
            foreach (var a in e.aliases)
                if (!_byKey.ContainsKey(Key(a))) _byKey[Key(a)] = e;
        }

        public string ToJson()
        {
            var shape = new FileShape { defaultMachineId = DefaultMachineId, machines = _entries.ToList() };
            return JsonConvert.SerializeObject(shape, Formatting.Indented);
        }

        public MachineCatalogEntry Get(string machineId) =>
            !string.IsNullOrWhiteSpace(machineId) && _byKey.TryGetValue(Key(machineId), out var e) ? e : null;

        /// <summary>
        /// Finds the machine for anything a scanner or tracker hands us: a reference image name, a QR payload
        /// (<c>arture:marker:ID</c>, <c>arture://machine/ID</c>, a URL with <c>?asset=ID</c> / <c>assetCode=</c> / <c>machine=</c>),
        /// a bare asset code, or an alias.
        /// </summary>
        public bool TryResolve(string markerOrPayload, out MachineCatalogEntry entry)
        {
            entry = null;
            string id = ExtractMachineId(markerOrPayload);
            if (id.Length == 0) return false;
            entry = Get(id);
            return entry != null;
        }

        /// <summary>The machine id inside a QR payload / marker name (no catalog lookup). Empty when there is none.</summary>
        public static string ExtractMachineId(string payload)
        {
            string s = (payload ?? "").Trim();
            if (s.Length == 0) return "";
            if (s.StartsWith(MarkerPrefix, StringComparison.OrdinalIgnoreCase)) return s.Substring(MarkerPrefix.Length).Trim();
            const string scheme = "arture://machine/";
            if (s.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return s.Substring(scheme.Length).Trim().TrimEnd('/');

            int q = s.IndexOf('?');
            if (q >= 0 && (s.StartsWith("http", StringComparison.OrdinalIgnoreCase) || s.Contains("://")))
            {
                foreach (var pair in s.Substring(q + 1).Split('&', '#'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = pair.Substring(0, eq).Trim().ToLowerInvariant();
                    if (k == "asset" || k == "assetcode" || k == "machine" || k == "machineid")
                        return Uri.UnescapeDataString(pair.Substring(eq + 1)).Trim();
                }
                return "";
            }
            return s;
        }

        /// <summary>The QR payload printed on a machine's marker.</summary>
        public static string MarkerPayload(string machineId) => MarkerPrefix + (machineId ?? "").Trim();

        /// <summary>
        /// Best match for a spoken or typed reference ("the pump", "CNC two", "ATR-DEMO-PUMP-001"). Exact id/alias wins;
        /// otherwise the entry sharing the most words with the query (id, name, aliases, type, location). Null when nothing fits.
        /// </summary>
        public MachineCatalogEntry FindByName(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            var exact = Get(ExtractMachineId(query));
            if (exact != null) return exact;

            var words = Words(query);
            if (words.Count == 0) return null;
            MachineCatalogEntry best = null;
            int bestScore = 0;
            bool tie = false;
            foreach (var e in _entries)
            {
                var hay = new HashSet<string>(Words(e.machineId + " " + e.displayName + " " + string.Join(" ", e.aliases) + " " + SplitCamel(e.machineType) + " " + e.location));
                int score = words.Count(w => hay.Contains(w));
                if (score > bestScore) { best = e; bestScore = score; tie = false; }
                else if (score == bestScore && score > 0) tie = true;
            }
            return tie ? null : best;
        }

        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "the", "a", "an", "to", "switch", "machine", "at", "on", "i", "im", "am", "this", "that", "please", "open", "show", "load", "go", "my", "one" };

        private static List<string> Words(string s)
        {
            var list = new List<string>();
            foreach (var raw in (s ?? "").ToLowerInvariant().Split(new[] { ' ', '-', '_', '.', ',', '/', '\'', '"', '(', ')' }, StringSplitOptions.RemoveEmptyEntries))
                if (!StopWords.Contains(raw)) list.Add(raw);
            return list;
        }

        /// <summary>"CentrifugalWaterPump" → "Centrifugal Water Pump" (used for vocabulary and matching).</summary>
        public static string SplitCamel(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (i > 0 && char.IsUpper(c) && (char.IsLower(s[i - 1]) || (i + 1 < s.Length && char.IsLower(s[i + 1]) && char.IsUpper(s[i - 1]))))
                    sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static string Key(string s) => (s ?? "").Trim();
    }
}
