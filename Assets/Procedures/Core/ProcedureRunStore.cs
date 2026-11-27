using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Arture.Procedures
{
    /// <summary>
    /// Durable on-device storage for procedure runs: &lt;root&gt;/&lt;runId&gt;/run.json plus media/&lt;mediaId&gt;.jpg.
    /// Every write is atomic (temp file then replace), so a crash never leaves a half-written run.
    /// Unity-free; the caller supplies the root directory.
    /// </summary>
    public sealed class ProcedureRunStore
    {
        public static readonly TimeSpan ResumeWindow = TimeSpan.FromHours(24);
        private static readonly TimeSpan UploadedRetention = TimeSpan.FromDays(14);

        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Include,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };

        private readonly string _root;
        private readonly object _gate = new object();

        public ProcedureRunStore(string rootDirectory)
        {
            _root = rootDirectory ?? throw new ArgumentNullException(nameof(rootDirectory));
            Directory.CreateDirectory(_root);
        }

        public string RootDirectory => _root;

        public string RunDirectory(string runId) => Path.Combine(_root, Sanitize(runId));
        public string MediaPath(string runId, string fileName) => Path.Combine(RunDirectory(runId), "media", Sanitize(fileName));

        public void Save(ProcedureRunLog run)
        {
            if (run == null || string.IsNullOrEmpty(run.runId)) return;
            string json = JsonConvert.SerializeObject(run, Json);
            lock (_gate) WriteAtomic(Path.Combine(RunDirectory(run.runId), "run.json"), Encoding.UTF8.GetBytes(json));
        }

        public string SaveMedia(string runId, string fileName, byte[] bytes)
        {
            string path = MediaPath(runId, fileName);
            lock (_gate) WriteAtomic(path, bytes);
            return path;
        }

        public byte[] ReadMedia(string runId, string fileName)
        {
            string path = MediaPath(runId, fileName);
            try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (IOException) { return null; }
        }

        public ProcedureRunLog Load(string runId)
        {
            string path = Path.Combine(RunDirectory(runId), "run.json");
            try
            {
                if (!File.Exists(path)) return null;
                return JsonConvert.DeserializeObject<ProcedureRunLog>(File.ReadAllText(path, Encoding.UTF8), Json);
            }
            catch (Exception)
            {
                return null; // corrupt file: treated as absent
            }
        }

        public List<ProcedureRunLog> LoadAll()
        {
            var list = new List<ProcedureRunLog>();
            if (!Directory.Exists(_root)) return list;
            foreach (var dir in Directory.GetDirectories(_root))
            {
                var run = Load(Path.GetFileName(dir));
                if (run != null) list.Add(run);
            }
            list.Sort((a, b) => b.updatedAtUtc.CompareTo(a.updatedAtUtc));
            return list;
        }

        /// <summary>
        /// Most recent run that was interrupted (Running, or Proposed after having started) within the resume window.
        /// Older interrupted runs are closed as Abandoned so they still upload.
        /// </summary>
        public ProcedureRunLog FindResumable(DateTime nowUtc)
        {
            ProcedureRunLog best = null;
            foreach (var run in LoadAll())
            {
                bool interrupted = run.state == ProcedureState.Running || (run.state == ProcedureState.Proposed && run.startedAtUtc != null);
                if (!interrupted) continue;
                if (best == null && nowUtc - run.updatedAtUtc <= ResumeWindow)
                {
                    best = run;
                    continue;
                }
                MarkAbandoned(run, nowUtc);
            }
            return best;
        }

        /// <summary>Runs that ended (any outcome) and are not uploaded yet, oldest first.</summary>
        public List<ProcedureRunLog> PendingUploads()
        {
            var list = new List<ProcedureRunLog>();
            foreach (var run in LoadAll())
            {
                bool ended = run.outcome != ProcedureOutcome.None && run.endedAtUtc != null;
                if (ended && (run.uploadState == "pending" || run.uploadState == "local_only")) list.Add(run);
            }
            list.Sort((a, b) => a.updatedAtUtc.CompareTo(b.updatedAtUtc));
            return list;
        }

        /// <summary>Deletes uploaded runs older than the retention window and never-started proposals.</summary>
        public void Housekeep(DateTime nowUtc)
        {
            foreach (var run in LoadAll())
            {
                bool oldUploaded = run.uploadState == "uploaded" && nowUtc - run.updatedAtUtc > UploadedRetention;
                bool deadProposal = run.outcome == ProcedureOutcome.None && run.startedAtUtc == null
                                    && run.state != ProcedureState.Proposed && nowUtc - run.updatedAtUtc > TimeSpan.FromHours(1);
                bool staleProposal = run.state == ProcedureState.Proposed && run.startedAtUtc == null && nowUtc - run.updatedAtUtc > ResumeWindow;
                if (oldUploaded || deadProposal || staleProposal) Delete(run.runId);
            }
        }

        public void Delete(string runId)
        {
            try
            {
                string dir = RunDirectory(runId);
                lock (_gate) if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void MarkAbandoned(ProcedureRunLog run, DateTime nowUtc)
        {
            foreach (var s in run.steps) if (s.status == StepStatus.Active) s.status = StepStatus.Pending;
            run.state = ProcedureState.Idle;
            run.outcome = ProcedureOutcome.Abandoned;
            run.cancelReason = "Interrupted and not resumed";
            run.endedAtUtc = run.updatedAtUtc;
            run.resumable = false;
            run.uploadState = "pending";
            Save(run);
        }

        private static void WriteAtomic(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, null); return; }
                catch (PlatformNotSupportedException) { }
                catch (IOException) { }
            }
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }

        private static string Sanitize(string name)
        {
            var sb = new StringBuilder(name?.Length ?? 0);
            foreach (char c in name ?? string.Empty)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_');
            return sb.Length == 0 ? "_" : sb.ToString();
        }
    }
}
