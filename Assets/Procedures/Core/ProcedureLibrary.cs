using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Arture.Procedures
{
    /// <summary>One stored standard procedure (SOP) pulled from the backend procedure library.</summary>
    public sealed class LibraryProcedure
    {
        public string procedureKey;
        public int revision;
        public int order;
        public string category;
        public string summary;
        public List<string> tools = new List<string>();
        public DateTime? updatedAt;
        public DateTime? archivedAt;
        /// <summary>Plan in the backend wire shape (planId, title, machineName, assetCode, knowledgeSource, estimatedMinutesMin/Max, difficulty, steps[]).</summary>
        public JObject plan;

        [JsonIgnore] public string Title => plan?.Value<string>("title") ?? procedureKey;
        [JsonIgnore] public int StepCount => (plan?["steps"] as JArray)?.Count ?? 0;
        [JsonIgnore] public int MinutesMin => plan?.Value<int?>("estimatedMinutesMin") ?? 0;
        [JsonIgnore] public int MinutesMax => plan?.Value<int?>("estimatedMinutesMax") ?? 0;
        [JsonIgnore] public string Difficulty => plan?.Value<string>("difficulty");
    }

    /// <summary>
    /// Offline cache of the backend standard procedure library for one asset (GET /api/device/procedures).
    /// Full pulls replace the cache; incremental pulls (since=cursor) upsert by procedureKey and drop archived rows.
    /// Persisted atomically as one JSON file. Unity-free; the caller supplies the file path and does the HTTP.
    /// </summary>
    public sealed class ProcedureLibrary
    {
        private sealed class CacheFile
        {
            public int schemaVersion = 1;
            public string assetCode;
            public string cursor;
            public List<LibraryProcedure> procedures = new List<LibraryProcedure>();
        }

        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };

        private readonly string _path;
        private readonly object _gate = new object();
        private CacheFile _cache = new CacheFile();

        public ProcedureLibrary(string filePath)
        {
            _path = filePath ?? throw new ArgumentNullException(nameof(filePath));
        }

        /// <summary>Asset the cache belongs to (null before the first successful pull).</summary>
        public string AssetCode { get { lock (_gate) return _cache.assetCode; } }

        /// <summary>Newest updatedAt seen, ISO 8601; pass as ?since= on the next pull. Null means a full pull is needed.</summary>
        public string Cursor { get { lock (_gate) return _cache.cursor; } }

        /// <summary>Active procedures, in library display order.</summary>
        public IReadOnlyList<LibraryProcedure> Procedures
        {
            get { lock (_gate) return _cache.procedures.ToList(); }
        }

        /// <summary>Loads the cache file. A missing or corrupt file leaves an empty library (the next pull is full).</summary>
        public void Load()
        {
            lock (_gate)
            {
                try
                {
                    if (!File.Exists(_path)) return;
                    var loaded = JsonConvert.DeserializeObject<CacheFile>(File.ReadAllText(_path, Encoding.UTF8), Json);
                    if (loaded?.procedures != null) _cache = loaded;
                }
                catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
                {
                    _cache = new CacheFile();
                }
            }
        }

        public void Save()
        {
            string json;
            lock (_gate) json = JsonConvert.SerializeObject(_cache, Json);
            string dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string temp = _path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(_path))
            {
                try { File.Replace(temp, _path, null); return; }
                catch (PlatformNotSupportedException) { }
                catch (IOException) { }
            }
            File.Copy(temp, _path, true);
            File.Delete(temp);
        }

        /// <summary>True when the next pull must be a full pull (no cursor yet, or the device now serves another asset).</summary>
        public bool NeedsFullPull(string assetCode)
        {
            lock (_gate)
                return string.IsNullOrEmpty(_cache.cursor) || !string.Equals(_cache.assetCode, assetCode?.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Applies a `{ procedures: [...] }` response. <paramref name="incremental"/> = the request carried since=.
        /// Returns the number of procedures added, changed or removed.
        /// </summary>
        public int ApplyResponse(string assetCode, string responseJson, bool incremental)
        {
            var root = JObject.Parse(responseJson);
            var rows = root["procedures"] as JArray ?? throw new FormatException("Response has no procedures array.");
            var incoming = new List<LibraryProcedure>();
            foreach (var row in rows.OfType<JObject>())
            {
                var item = ParseRow(row);
                if (item != null) incoming.Add(item);
            }

            lock (_gate)
            {
                bool merge = incremental && string.Equals(_cache.assetCode, assetCode?.Trim(), StringComparison.OrdinalIgnoreCase);
                var before = _cache.procedures.ToDictionary(p => p.procedureKey, StringComparer.Ordinal);
                var byKey = merge ? new Dictionary<string, LibraryProcedure>(before, StringComparer.Ordinal) : new Dictionary<string, LibraryProcedure>(StringComparer.Ordinal);

                foreach (var item in incoming)
                {
                    if (item.archivedAt != null) byKey.Remove(item.procedureKey);
                    else byKey[item.procedureKey] = item;
                }

                int changes = 0;
                foreach (var item in byKey.Values)
                    if (!before.TryGetValue(item.procedureKey, out var old) || old.revision != item.revision || old.updatedAt != item.updatedAt) changes++;
                foreach (var key in before.Keys)
                    if (!byKey.ContainsKey(key)) changes++;

                string cursor = merge ? _cache.cursor : null;
                foreach (var item in incoming)
                {
                    if (item.updatedAt == null) continue;
                    // Millisecond ISO so the JavaScript backend parses it; ordinal compare works on this fixed format.
                    string iso = item.updatedAt.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
                    if (cursor == null || string.CompareOrdinal(iso, cursor) > 0) cursor = iso;
                }

                _cache = new CacheFile
                {
                    assetCode = assetCode?.Trim(),
                    cursor = cursor, // stays null after an empty full pull, so the next pull is full again
                    procedures = byKey.Values.OrderBy(p => p.order).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList()
                };
                return changes;
            }
        }

        private static LibraryProcedure ParseRow(JObject row)
        {
            string key = row.Value<string>("procedureKey")?.Trim();
            if (string.IsNullOrEmpty(key)) return null;
            var archivedAt = ReadDate(row["archivedAt"]);
            if (!(row["plan"] is JObject) && archivedAt == null) return null; // active rows must carry a plan
            return new LibraryProcedure
            {
                procedureKey = key,
                revision = row.Value<int?>("revision") ?? 0,
                order = row.Value<int?>("order") ?? 0,
                category = row.Value<string>("category"),
                summary = row.Value<string>("summary"),
                tools = (row["tools"] as JArray)?.Select(t => t.ToString()).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? new List<string>(),
                updatedAt = ReadDate(row["updatedAt"]),
                archivedAt = archivedAt,
                plan = row["plan"] as JObject
            };
        }

        private static DateTime? ReadDate(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.Date) return ((DateTime)token).ToUniversalTime();
            return DateTime.TryParse(token.ToString(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;
        }

        /// <summary>Finds by exact key, then exact title, then a title containing the query (all case-insensitive).</summary>
        public LibraryProcedure Find(string keyOrTitle)
        {
            string q = keyOrTitle?.Trim();
            if (string.IsNullOrEmpty(q)) return null;
            var list = Procedures;
            return list.FirstOrDefault(p => string.Equals(p.procedureKey, q, StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault(p => string.Equals(p.Title, q, StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault(p => p.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// Builds a runnable plan through <see cref="ProcedurePlanParser"/> (same clamping and component resolution as
        /// AI plans). planId is the procedureKey so uploaded runs can be traced back to the library entry.
        /// </summary>
        public static bool TryBuildPlan(LibraryProcedure procedure, Func<string, string> resolveComponent, out ProcedurePlan plan, out string error, out List<string> warnings)
        {
            plan = null;
            warnings = new List<string>();
            if (procedure?.plan == null) { error = "Stored procedure has no plan."; return false; }

            var src = procedure.plan;
            var args = new JObject
            {
                ["title"] = src.Value<string>("title"),
                ["machine"] = src.Value<string>("machineName"),
                ["knowledge_source"] = src.Value<string>("knowledgeSource"),
                ["difficulty"] = src.Value<string>("difficulty"),
                ["estimated_minutes_min"] = src.Value<int?>("estimatedMinutesMin") ?? 0,
                ["estimated_minutes_max"] = src.Value<int?>("estimatedMinutesMax") ?? 0,
                ["steps"] = src["steps"] is JArray steps ? (JArray)steps.DeepClone() : new JArray()
            };
            if (!ProcedurePlanParser.TryParse(args, resolveComponent, out plan, out error, out warnings)) return false;
            plan.planId = procedure.procedureKey;
            string asset = src.Value<string>("assetCode");
            if (!string.IsNullOrWhiteSpace(asset)) plan.assetCode = asset.Trim();
            return true;
        }

        /// <summary>Compact list for the realtime instructions so the model can pick a stored procedure by key.</summary>
        public string BuildPromptList(int max = 20)
        {
            var list = Procedures;
            if (list.Count == 0) return string.Empty;
            var sb = new StringBuilder("\nSTORED PROCEDURES (approved SOPs for this machine; key: title, steps, time):");
            foreach (var p in list.Take(max))
            {
                sb.Append("\n- ").Append(p.procedureKey).Append(": ").Append(p.Title)
                  .Append(" (").Append(p.StepCount).Append(" steps, ").Append(p.MinutesMin).Append('-').Append(p.MinutesMax).Append(" min");
                if (!string.IsNullOrEmpty(p.category)) sb.Append(", ").Append(p.category);
                sb.Append(')');
            }
            return sb.ToString();
        }
    }
}
