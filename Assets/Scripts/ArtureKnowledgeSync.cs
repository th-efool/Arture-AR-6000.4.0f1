using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Wires the Arture offline knowledge store at runtime (no scene or prefab edits):
/// <list type="bullet">
/// <item><see cref="MachineProfileKnowledgeSource"/>: scene digital twins, always on, works offline.</item>
/// <item>When <see cref="OpenAIConfig.websiteApiBaseUrl"/> and <see cref="OpenAIConfig.websiteIngestKey"/> are set:
/// pulls machines (<c>/api/device/machines</c>) and maintenance logs (<c>/api/device/maintenance</c>) from
/// arture-appsite, and backs up app-owned field notes to <c>/api/device/knowledge-records</c>.</item>
/// <item>The <c>save_field_note</c> voice tool: technicians dictate observations; notes are searchable instantly,
/// survive restarts offline, and are pushed to the backend when reachable.</item>
/// </list>
/// </summary>
public static class ArtureKnowledgeSync
{
    public const string NotesSourceId = "notes";
    private const string BackendHostName = "Arture Backend Knowledge Sync";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        // sceneLoaded fires after the scene's Awake/OnEnable, for the first scene and every later load/reload.
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Attach();
    }

    /// <summary>Idempotent: safe to call again (e.g. after changing the backend URL at runtime).</summary>
    public static void Attach()
    {
        var bridge = UnityEngine.Object.FindAnyObjectByType<RagConversationBridge>();
        var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
        GameObject host = bridge != null ? bridge.gameObject : manager != null ? manager.gameObject : null;
        if (host == null) return; // scene without the voice assistant

        if (UnityEngine.Object.FindAnyObjectByType<MachineProfileKnowledgeSource>(FindObjectsInactive.Include) == null)
        {
            host.AddComponent<MachineProfileKnowledgeSource>();
        }

        var config = manager != null && manager.Config != null ? manager.Config : Resources.Load<OpenAIConfig>("OpenAIConfig");
        AttachBackend(host, config);
        RegisterFieldNoteTool();
    }

    private static void AttachBackend(GameObject host, OpenAIConfig config)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.websiteApiBaseUrl) || string.IsNullOrWhiteSpace(config.websiteIngestKey)) return;
        if (host.transform.Find(BackendHostName) != null) return;

        string baseUrl = config.websiteApiBaseUrl.Trim().TrimEnd('/');
        var auth = new RagHttpHeader { name = "x-arture-ingest-key", value = config.websiteIngestKey.Trim() };

        // Configure while inactive so every plugin registers under its final id when enabled.
        var go = new GameObject(BackendHostName);
        go.SetActive(false);
        go.transform.SetParent(host.transform, false);

        var machines = go.AddComponent<HttpJsonSyncSource>();
        machines.Configure("backend.machines", RagRecordAuthority.Remote, 300f);
        machines.url = baseUrl + "/api/device/machines?limit=2000";
        machines.headers.Add(auth);
        machines.itemsPath = "machines";
        machines.idField = "id";
        machines.titleField = "name";
        machines.documentTitle = "Machine registry";
        machines.textTemplate = "{name} (asset code {assetCode}, model {model}) is located at {location}. Current status: {status}. Record updated {updatedAt}.";
        machines.machineNameField = "name";
        machines.deletedField = "archivedAt";
        machines.fullSnapshot = true; // small set: a full snapshot also removes machines deleted on the server

        var logs = go.AddComponent<HttpJsonSyncSource>();
        logs.Configure("backend.maintenance", RagRecordAuthority.Remote, 300f);
        logs.url = baseUrl + "/api/device/maintenance?limit=2000";
        logs.headers.Add(auth);
        logs.itemsPath = "logs";
        logs.idField = "id";
        logs.titleField = "machineAssetCode";
        logs.documentTitle = "Maintenance log";
        logs.textTemplate = "Maintenance on {machineAssetCode} on {serviceDate} by {technicianName} ({minutesSpent} minutes): {notes}";
        logs.machineNameField = "machineAssetCode";
        logs.deletedField = "archivedAt";
        logs.fullSnapshot = false; // grows over time: pull only what changed since the last updatedAt
        logs.updatedAtField = "updatedAt";
        logs.incrementalQueryParam = "since";

        var notesSink = go.AddComponent<HttpJsonSyncSink>();
        notesSink.Configure("backend.knowledge-records", NotesSourceId, Arture.Procedures.ProcedureController.KnowledgeSourceId);
        notesSink.url = baseUrl + "/api/device/knowledge-records";
        notesSink.headers.Add(auth);

        go.SetActive(true); // components self-register; the RAG bridge attaches them via KnowledgeSyncPlugins
    }

    private static void RegisterFieldNoteTool()
    {
        const string toolName = "save_field_note";
        if (AgentToolRegistry.IsRegistered(toolName)) return;

        var spec = new JObject
        {
            ["type"] = "function",
            ["name"] = toolName,
            ["description"] = "Saves a technician's field observation or reading about the machine (e.g. 'seal weeping at 4 bar', " +
                              "'replaced coupling bolt'). Call it only when the user asks to note, log, record or remember something. " +
                              "Saved notes are searchable via search_knowledge_base immediately and backed up to the plant system.",
            ["parameters"] = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["note"] = new JObject { ["type"] = "string", ["description"] = "The observation in plain, complete words." },
                    ["component"] = new JObject { ["type"] = "string", ["description"] = "Optional exact component identifier from Machine_GetComponents." }
                },
                ["required"] = new JArray("note")
            }
        };
        AgentToolRegistry.Register(toolName, SaveFieldNoteAsync, spec);
    }

    private static Task<JObject> SaveFieldNoteAsync(JObject args)
    {
        string note = args?.Value<string>("note")?.Trim();
        if (string.IsNullOrWhiteSpace(note))
            return Task.FromResult(new JObject { ["ok"] = false, ["error"] = "note is required" });

        var bridge = UnityEngine.Object.FindAnyObjectByType<RagConversationBridge>();
        if (bridge == null || bridge.LocalCache == null)
            return Task.FromResult(new JObject { ["ok"] = false, ["error"] = "knowledge store unavailable" });

        var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
        var config = manager != null ? manager.Config : null;
        var profile = UnityEngine.Object.FindAnyObjectByType<MachineProfile>();
        string asset = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID.Trim()
                     : config != null && !string.IsNullOrWhiteSpace(config.assetCode) ? config.assetCode.Trim() : "";
        string component = args.Value<string>("component")?.Trim() ?? "";
        string worker = config != null ? config.workerName : "";

        var metadata = new JObject
        {
            ["component"] = component,
            ["worker"] = worker,
            ["asset_code"] = asset,
            ["captured_at"] = DateTime.UtcNow.ToString("o")
        };
        string text = $"Field note{(string.IsNullOrEmpty(asset) ? "" : " on " + asset)}{(string.IsNullOrEmpty(component) ? "" : " (" + component + ")")}" +
                      $"{(string.IsNullOrWhiteSpace(worker) ? "" : " by " + worker)}, {DateTime.Now:yyyy-MM-dd HH:mm}: {note}";

        var chunk = new DocumentChunk(null, "field-notes", "Field note", 0, text, null, metadata.ToString(Newtonsoft.Json.Formatting.None),
            tags: string.IsNullOrEmpty(component) ? "field note" : "field note, " + component, machineName: asset);
        string id = bridge.UpsertLocalKnowledge(chunk, NotesSourceId);

        bool backedUp = false;
        foreach (var sink in bridge.LocalCache.Sinks) if (sink.Accepts(NotesSourceId)) { backedUp = true; break; }
        return Task.FromResult(new JObject
        {
            ["ok"] = id != null,
            ["id"] = id,
            ["saved_on_device"] = id != null,
            ["backup"] = backedUp ? "queued for upload to the plant system" : "no backend configured; kept on this device"
        });
    }
}
