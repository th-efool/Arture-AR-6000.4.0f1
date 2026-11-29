using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using OpenAI;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// Per-technician preferences on the device: persistentDataPath/worker_prefs.json, keyed by the worker's phone
    /// (else their name, else "default"). Written atomically. <see cref="Changed"/> fires after every change; the
    /// presenter re-applies the size and the session instructions refresh.
    /// </summary>
    public static class WorkerPreferenceStore
    {
        [Serializable]
        private sealed class Book
        {
            public Dictionary<string, WorkerPreferences> workers = new Dictionary<string, WorkerPreferences>();
        }

        private static Book _book;
        private static string _cachedKey;

        public static event Action<WorkerPreferences> Changed;

        private static string FilePath => Path.Combine(Application.persistentDataPath, "worker_prefs.json");

        /// <summary>Who the preferences belong to right now.</summary>
        public static string CurrentKey
        {
            get
            {
                var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
                var cfg = manager != null ? manager.Config : null;
                string key = cfg != null && !string.IsNullOrWhiteSpace(cfg.workerPhone) ? cfg.workerPhone.Trim()
                    : manager != null && !string.IsNullOrWhiteSpace(manager.WorkerName) && manager.WorkerName != "Unassigned" ? manager.WorkerName.Trim()
                    : cfg != null && !string.IsNullOrWhiteSpace(cfg.workerName) ? cfg.workerName.Trim()
                    : "default";
                _cachedKey = key;
                return key;
            }
        }

        public static string CurrentName
        {
            get
            {
                var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
                if (manager != null && !string.IsNullOrWhiteSpace(manager.WorkerName) && manager.WorkerName != "Unassigned") return manager.WorkerName;
                var cfg = manager != null ? manager.Config : null;
                return cfg != null ? cfg.workerName : "";
            }
        }

        /// <summary>The current worker's preferences (a live object; use <see cref="Set"/> to change and save).</summary>
        public static WorkerPreferences Current
        {
            get
            {
                EnsureLoaded();
                string key = _cachedKey ?? CurrentKey;
                if (!_book.workers.TryGetValue(key, out var prefs) || prefs == null)
                {
                    prefs = new WorkerPreferences();
                    _book.workers[key] = prefs;
                }
                return prefs;
            }
        }

        /// <summary>Re-resolves the worker (e.g. after the relay identified them).</summary>
        public static void RefreshWorker()
        {
            string before = _cachedKey;
            string now = CurrentKey;
            if (before != now) Raise();
        }

        public static bool Set(string key, string value, out string error)
        {
            var prefs = Current;
            if (!prefs.TrySet(key, value, out error)) return false;
            Save();
            Raise();
            return true;
        }

        private static void Raise()
        {
            try { Changed?.Invoke(Current); }
            catch (Exception ex) { Debug.LogException(ex); }
            ConvoAIMicPermissionStarter.RequestSessionRefresh();
        }

        private static void EnsureLoaded()
        {
            if (_book != null) return;
            _book = new Book();
            try
            {
                if (File.Exists(FilePath))
                {
                    var loaded = JsonConvert.DeserializeObject<Book>(File.ReadAllText(FilePath));
                    if (loaded?.workers != null) _book = loaded;
                    foreach (var p in _book.workers.Values) p?.Normalize();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WorkerPreferences] Could not read preferences, starting fresh: " + ex.Message);
                _book = new Book();
            }
        }

        private static void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(_book, Formatting.Indented));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[WorkerPreferences] Could not save preferences: " + ex.Message);
            }
        }

        /// <summary>Prompt block for the current worker.</summary>
        public static string Instructions() => Current.ToPrompt(CurrentName);
    }
}
