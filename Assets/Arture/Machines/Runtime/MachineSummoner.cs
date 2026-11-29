using System;
using System.Collections.Generic;
using Arture.Procedures;
using OpenAI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Arture.Machines
{
    /// <summary>
    /// The one place that decides which machine model is live. Everything that needs "the machine" can keep using
    /// <c>FindAnyObjectByType&lt;MachineInteraction&gt;()</c>: only the active machine is enabled, the others are parked inactive.
    /// <list type="bullet">
    /// <item><see cref="Summon"/>: by id, alias, QR payload or spoken name. Uses a machine already in the scene with that id,
    /// else instantiates the catalog prefab (<c>Resources/&lt;prefab&gt;</c>), once; switching back is instant.</item>
    /// <item>Voice tools follow the swap (<see cref="ToolBindings.Retarget"/>), the assistant prompt is refreshed, and the
    /// last machine is remembered for the next launch.</item>
    /// <item>A running procedure blocks switching unless forced, so a stray marker in view never pulls the rug from under a worker.</item>
    /// </list>
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class MachineSummoner : MonoBehaviour
    {
        private const string LastMachineKey = "arture.machines.last";

        public static MachineSummoner Instance { get; private set; }

        /// <summary>Raised after the active machine changed (new machine, its catalog entry or null).</summary>
        public static event Action<MachineInteraction, MachineCatalogEntry> ActiveChanged;

        private static MachineCatalog _catalog;
        private readonly Dictionary<string, MachineInteraction> _spawned = new Dictionary<string, MachineInteraction>(StringComparer.OrdinalIgnoreCase);
        private MachineInteraction _active;
        private string _activeId = "";
        private GameObject _parking;

        public MachineInteraction Active => _active != null ? _active : null;
        public string ActiveId => _active != null ? _activeId : "";
        public MachineCatalogEntry ActiveEntry => Catalog.Get(ActiveId);

        /// <summary>Machines from <c>Resources/MachineCatalog.json</c> (empty catalog when the file is missing or broken).</summary>
        public static MachineCatalog Catalog
        {
            get
            {
                if (_catalog != null) return _catalog;
                var text = Resources.Load<TextAsset>("MachineCatalog");
                _catalog = MachineCatalog.Parse(text != null ? text.text : "");
                return _catalog;
            }
        }

        /// <summary>Tests / tools: replace the catalog in memory (null = reload from Resources next time).</summary>
        public static void OverrideCatalog(MachineCatalog catalog) => _catalog = catalog;

        public static MachineSummoner GetOrCreate()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<MachineSummoner>();
            if (existing != null) return existing;
            var go = new GameObject("[Arture Machines]");
            return go.AddComponent<MachineSummoner>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Catalog.Count == 0 && FindAnyObjectByType<MachineInteraction>() == null) return; // nothing to manage
            GetOrCreate().AdoptOrRestore();
            MachineTools.Register();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ queries

        public static string IdOf(MachineInteraction machine)
        {
            if (machine == null) return "";
            var profile = machine.GetComponent<MachineProfile>();
            return profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID.Trim() : machine.name;
        }

        public static string LabelOf(MachineInteraction machine)
        {
            if (machine == null) return "";
            var entry = Catalog.Get(IdOf(machine));
            if (entry != null) return entry.Label;
            var profile = machine.GetComponent<MachineProfile>();
            return profile != null && !string.IsNullOrWhiteSpace(profile.Name) ? profile.Name : IdOf(machine);
        }

        /// <summary>Is a guided procedure in progress? (Switching machines then needs force.)</summary>
        public static bool ProcedureRunning
        {
            get
            {
                var pc = ProcedureController.Instance;
                return pc != null && pc.Session != null && pc.Session.IsActive;
            }
        }

        /// <summary>Resolves anything a worker or scanner gives (id, alias, QR payload, spoken name) to a catalog entry.</summary>
        public static MachineCatalogEntry Resolve(string reference)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            if (Catalog.TryResolve(reference, out var e)) return e;
            return Catalog.FindByName(reference);
        }

        // ------------------------------------------------------------------ adopt / restore on load

        /// <summary>
        /// On scene load: adopt the machine placed in the scene; if none is placed, summon the last-used (or default) machine.
        /// If several are enabled, keep the last-used one and park the others.
        /// </summary>
        public void AdoptOrRestore()
        {
            var all = FindObjectsByType<MachineInteraction>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            string preferred = PlayerPrefs.GetString(LastMachineKey, "");
            MachineInteraction pick = null;
            foreach (var m in all) if (string.Equals(IdOf(m), preferred, StringComparison.OrdinalIgnoreCase)) pick = m;
            if (pick == null && all.Length > 0) pick = all[0];

            if (pick != null)
            {
                foreach (var m in all) if (m != pick) m.gameObject.SetActive(false);
                SetActive(pick, raise: true);
                return;
            }

            string id = !string.IsNullOrEmpty(preferred) && Catalog.Get(preferred) != null ? preferred : Catalog.DefaultMachineId;
            if (!string.IsNullOrEmpty(id)) Summon(id, true, out _);
        }

        // ------------------------------------------------------------------ summon

        /// <summary>
        /// Makes <paramref name="reference"/> (id, alias, QR payload or spoken name) the live machine. Returns it, or null with
        /// <paramref name="error"/> set. <paramref name="force"/> allows switching while a procedure runs.
        /// </summary>
        public MachineInteraction Summon(string reference, bool force, out string error)
        {
            error = null;
            var entry = Resolve(reference);
            string id = entry != null ? entry.machineId : (reference ?? "").Trim();
            if (string.IsNullOrEmpty(id)) { error = "No machine given."; return null; }

            if (_active != null && string.Equals(_activeId, id, StringComparison.OrdinalIgnoreCase)) return _active;

            if (_active != null && !force && ProcedureRunning)
            {
                error = $"A procedure is running on {LabelOf(_active)}. Finish or stop it before switching machines.";
                return null;
            }

            var next = FindExisting(id) ?? Spawn(entry, out error);
            if (next == null)
            {
                if (error == null) error = entry == null ? $"Unknown machine '{reference}'." : $"Machine '{entry.Label}' has no model to load.";
                return null;
            }

            var previous = _active;
            if (previous != null && previous != next) previous.gameObject.SetActive(false); // clears its highlights/cards
            if (!next.gameObject.activeSelf) next.gameObject.SetActive(true);
            SetActive(next, raise: true);
            return next;
        }

        private MachineInteraction FindExisting(string id)
        {
            if (_spawned.TryGetValue(id, out var cached) && cached != null) return cached;
            foreach (var m in FindObjectsByType<MachineInteraction>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m != null && m.gameObject.scene.IsValid() && string.Equals(IdOf(m), id, StringComparison.OrdinalIgnoreCase))
                    return m;
            return null;
        }

        private MachineInteraction Spawn(MachineCatalogEntry entry, out string error)
        {
            error = null;
            if (entry == null || !entry.HasPrefab) return null;
            var prefab = Resources.Load<GameObject>(entry.prefab);
            if (prefab == null) { error = $"Model 'Resources/{entry.prefab}' for {entry.Label} was not found in the build."; return null; }

            // Spawn under an inactive parent so identity and placement are set before any Awake/OnEnable runs
            // (never toggle the prefab asset itself: in the Editor that would dirty the asset on disk).
            if (_parking == null)
            {
                _parking = new GameObject("[Parked machines]");
                _parking.SetActive(false);
                _parking.transform.SetParent(transform, false);
            }
            GameObject go = Instantiate(prefab, _parking.transform, false);
            go.SetActive(false); // stays asleep after leaving the inactive parent; Summon activates it
            go.transform.SetParent(null, false);
            if (gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(go, gameObject.scene);

            go.name = prefab.name;
            go.transform.localScale = prefab.transform.localScale * entry.authoredScale;
            PlaceInFrontOfViewer(go.transform);

            var profile = go.GetComponent<MachineProfile>();
            if (profile != null)
            {
                if (string.IsNullOrWhiteSpace(profile.MachineID)) profile.MachineID = entry.machineId;
                if (string.IsNullOrWhiteSpace(profile.Name)) profile.Name = entry.Label;
                if (!string.Equals(profile.MachineID.Trim(), entry.machineId, StringComparison.OrdinalIgnoreCase))
                    Debug.LogWarning($"[MachineSummoner] Prefab '{entry.prefab}' says MachineID '{profile.MachineID}' but the catalog entry is '{entry.machineId}'. Using the catalog id.");
                profile.MachineID = entry.machineId;
            }

            if (profile == null)
            {
                Destroy(go);
                error = $"Model 'Resources/{entry.prefab}' has no MachineProfile on its root.";
                return null;
            }
            var machine = go.GetComponent<MachineInteraction>();
            if (machine == null)
            {
                // Tolerate prefabs whose MachineInteraction only lived on a scene instance: defaults are fine to work with.
                Debug.LogWarning($"[MachineSummoner] '{entry.prefab}' has no MachineInteraction; added one with default settings. Run Tools ▸ Arture ▸ Machines ▸ Validate Catalog.");
                machine = go.AddComponent<MachineInteraction>();
            }
            _spawned[entry.machineId] = machine;
            return machine;
        }

        /// <summary>Until a marker places it: about 1.5 m ahead of the viewer, at a comfortable working height.</summary>
        public static void PlaceInFrontOfViewer(Transform t)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            t.position = cam.transform.position + flat * 1.5f - Vector3.up * 0.9f;
            t.rotation = Quaternion.LookRotation(-flat, Vector3.up);
        }

        private void SetActive(MachineInteraction machine, bool raise)
        {
            bool changed = machine != _active;
            _active = machine;
            _activeId = IdOf(machine);
            if (!string.IsNullOrEmpty(_activeId))
            {
                PlayerPrefs.SetString(LastMachineKey, _activeId);
                PlayerPrefs.Save();
            }
            RetargetTools(machine);
            if (!changed || !raise) return;

            try { ConvoAIMicPermissionStarter.RequestSessionRefresh(); } catch (Exception) { /* voice not in this scene */ }
            try { ActiveChanged?.Invoke(machine, Catalog.Get(_activeId)); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private static void RetargetTools(MachineInteraction machine)
        {
            if (machine == null) return;
            foreach (var bindings in FindObjectsByType<ToolBindings>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var target = bindings.Target;
                // Only bindings aimed at a machine root (Machine_* tools); other tool sets keep their own target.
                if (target != null && target != machine.gameObject && target.GetComponent<MachineInteraction>() != null)
                    bindings.Retarget(machine.gameObject);
            }
        }
    }
}
