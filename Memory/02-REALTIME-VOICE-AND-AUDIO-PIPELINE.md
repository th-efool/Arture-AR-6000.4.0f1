# 02 — Realtime Voice, Direct OpenAI vs Relay, 24kHz Audio & Debug HUD

> **Scope**: `Packages/com.convai.openai/Runtime/Scripts/**`, `Packages/com.convai.openai/Runtime/Common/**`, `Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`, `Assets/ConvoAI/ConvoAIDebugOverlay.cs`.
> **Optional Sibling Sync Note**: If the standalone package repo (`../ConversationalAIOpenSource/com.convai.openai/`) is also present locally, mirror changes under `Packages/com.convai.openai/` there as well.
> **Update Rule**: If you modify WebSocket connection logic, event handlers, microphone capture, virtual mic filtering, VAD/PTT behavior, voice speed, or the debug overlay, update this file before completing your turn.

---

## 1. Architectural Overview & Startup Handshake

```text
Unity Scene Load
   │
   ├──► 1. RealtimeConversationManager.Awake()
   │       ├── PrewarmCloudRelay() (skipped if settings.isDirectOpenAI == true)
   │       └── EnsureRagBridge() -> attaches & registers RagConversationBridge + starts RagLocalCache
   │
   ├──► 2. ConvoAIMicPermissionStarter.Awake()  [DefaultExecutionOrder(-100)]
   │       ├── Disables legacy 16kHz MicrophoneStreamer component (prevents 1.5x chipmunk pitch shift)
   │       └── Upgrades model field on RealtimeConversationManager to "gpt-realtime-2.1-mini"
   │
   ├──► 3. ConvoAIMicPermissionStarter.Start()
   │       ├── Requests Android RECORD_AUDIO / iOS Microphone permissions on device builds
   │       └── Calls RealtimeConversationManager.StartAgent()
   │
   ├──► 4. WebSocket Handshake (Direct OpenAI or Relay)
   │       ├── OpenAI sends `session.created` -> RealtimeConversationManager sends initial `session.update`
   │       ├── OpenAI replies `session.updated` -> sets `_sessionReady = true`
   │       └── On next Update(), ConvoAIMicPermissionStarter detects `_sessionReady == true`:
   │            ├── Calls UpgradeSessionAndStart24kMic() (filters virtual mics, opens 24kHz ring buffer)
   │            └── Calls SendEnhancedSessionUpdate() (injects AR + RAG tool specs, 1.15x voiceSpeed,
   │                near_field noise reduction, gpt-live-transcribe, and 350ms server_vad or null for PTT)
```

---

## 2. Core Files & Exact Responsibilities

| File Path | Class | Key Responsibilities & Invariants |
| :--- | :--- | :--- |
| `Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs` | `RealtimeConversationManager` | Central WebSocket client (`NativeWebSocket`), event router (`OnSocketMessage`), tool execution coordinator (`ExecuteToolCallIfReady`), text message sender (`SendUserTextMessage`), barge-in canceller (`InterruptNow` / `TryCancelAssistantResponse`), voice speed (`voiceSpeed = 1.15f`), and `[Latency]` first-audio telemetry logger. |
| `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs` | `ArtureRelaySettings` | Resolves runtime connection config with `OpenAIConfig.asset` as the single authoritative source of truth. Does not allow `ArtureRelayConnection.json` to override `openAIApiKey`. Exposes `isDirectOpenAI` (`true` by default when `preferDirectOpenAI` is enabled on `OpenAIConfig`), `directOpenAIUrl` (`wss://api.openai.com/v1/realtime`), and masked diagnostic logging on load. |
| `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs` | `OpenAIConfig : ScriptableObject` | Asset at `Assets/Resources/OpenAIConfig.asset`. The single source of truth for runtime connection config. Stores `relayWebsocketUrl`, `deviceRelayUrl`, `relayAccessToken`, `assetCode`, multi-tenant & worker identity (`corporationCode`, `corporationName`, `factoryCode`, `factoryName`, `workerName`, `workerPhone`, `defaultTaskType`), serverless transcript sync (`websiteApiBaseUrl`, `websiteIngestKey`, `transcriptSyncIntervalSeconds`), `directOpenAIWebsocketUrl`, `fallbackOpenAIApiKey` (with `apiKey` property accessor), `preferDirectOpenAI`, and `vectorDbConfig`. |
| `Packages/com.convai.openai/Runtime/Scripts/ConversationTranscriptUploader.cs` | `ConversationTranscriptUploader` | Buffers conversation transcripts, tool executions, and RAG lookups in Direct OpenAI mode and uploads them periodically (`transcriptSyncIntervalSeconds`, min 15s, default 120s) and on disable/quit to `websiteApiBaseUrl + /api/conversations/ingest` (`x-arture-ingest-key`). Spools failed/offline payloads to `Application.persistentDataPath/pending_transcripts` and retries on startup. |
| `Packages/com.convai.openai/Runtime/Common/PcmAudioPlayer.cs` | `PcmAudioPlayer` | Decodes incoming base64 24kHz PCM16 chunks (`response.output_audio.delta`) into `AudioClip`s, queues them, plays sequentially, `Destroy()`s finished clips to prevent native memory leaks, and exposes **`IsPlaying`** (`audioSource.isPlaying \|\| _clipQueue.Count > 0`). |
| `Packages/com.convai.openai/Runtime/Scripts/AgentToolRegistry.cs` | `AgentToolRegistry` | Static registry mapping tool names (`Machine_*`, `search_knowledge_base`) to async `Func<JObject, Task<object>>` handlers and `JArray` tool schemas for `session.update`. |
| `Assets/ConvoAI/ConvoAIMicPermissionStarter.cs` | `ConvoAIMicPermissionStarter` | 24kHz PCM16 microphone capture, virtual/loopback audio device blocker, RMS silence gate (`0.0025f` + `0.65s` hangover), AI speech echo gate (`_audioPlayer.IsPlaying` + `0.45s` tail), Auto-VAD vs Tap-to-Speak (PTT) controller, and enhanced session configurator (`voiceSpeed = 1.15f`). |
| `Assets/ConvoAI/ConvoAIDebugOverlay.cs` | `ConvoAIDebugOverlay` | `[DefaultExecutionOrder(-90)]`. The **data source and command surface** of the voice debug UI: log capture, live status and commands. Its legacy immediate-mode (`OnGUI`) panel is only a fallback. It draws nothing while `ExternalUiActive` is true, which `ArtureDebugConsole` sets, because IMGUI is not rendered in a headset. Public API: `Logs` / `LogVersion`, `GetStatus()` returning a `DebugStatus` (relay, mic, tool count, listening, speaking, PTT, mute, last transcripts, each with a `DebugLevel`), `SendText`, `ClearLogs`, `SetMicMuted`, `InterruptAgent`, and `SetTopInset` (so toasts avoid the console pill). **Secrets are redacted in `AddLog`** (`apiKey=…` and `sk-…` tokens become `(hidden)`), because the startup line `Runtime settings loaded: … apiKey=sk-proj…` used to show part of the key on screen. The IMGUI fallback starts minimized. |
| `Assets/ConvoAI/ArtureDebugConsole.cs` | `ArtureDebugConsole`, `DebugConsoleView` | The debug console UI, built as UGUI with the Procedure UI kit. It is created automatically after scene load and follows the same layout choice as the procedure HUD (`ProcedureHud.ResolveLayout`), so it works on phones and in VR. **Phone:** a screen-space canvas at sorting order 500. **VR:** a head-following world-space canvas on the right, at yaw +24°, 1.05 m away, with its top edge 4 cm below eye level. **Collapsed** (the default): one small pill with the connection dot, a tap-to-speak button and a logs button with an issue badge. **Expanded:** status tiles (Relay, Mic, Tools, Voice), a live You/AI strip (phone portrait only), filter chips (All, Chat, Tools, Issues), the colour-coded log (accent bar by kind, error and warning rows tinted, emoji stripped because the font lacks glyphs), quick prompt chips (Parts, Impeller, Seal RAG, Procedures, Rotate 45°), a talk button with a Hands-free/Push-to-talk toggle, and a text input with Send/Stop. The VR panel has no text input row; voice is the input. On landscape phones row 2 of the tiles and the prompt chips are hidden. The phone panel stops at 27% from the bottom so the procedure card stays visible, and lifts above the keyboard. Public API: `ArtureDebugConsole.Instance.SetExpanded(bool)`. |

---

## 3. Critical Audio, Latency & Anti-Spam Invariants (DO NOT BREAK)

1. **Virtual / Loopback Microphone Protection (`ConvoAIMicPermissionStarter.cs`)**:
   - PCs without a physical microphone plugged in often expose virtual loopback drivers as `Microphone.devices[0]` (e.g., `FliFlik Virtual Audio Input`, `Virtual Audio`, `VB-Audio`, `CABLE Output`, `Voicemeeter`, `Stereo Mix`, `Loopback`).
   - `FindPhysicalMicrophoneDevice()` **filters out** all virtual/loopback devices. If no physical mic is found, `NoPhysicalMicDetected` is set to `true`, the mic is muted (`_isMicMuted = true`), `turn_detection` is set to `null`, and the virtual device is **never** opened.
2. **Queue-Aware Echo Gating (`PcmAudioPlayer.IsPlaying`)**:
   - OpenAI sends `response.output_audio.done` (`_agentSpeaking = false`) as soon as the last audio packet finishes *downloading*—which is 1–4 seconds before `PcmAudioPlayer` finishes playing the queued clips.
   - Furthermore, `audioSource.isPlaying` briefly turns `false` on the 1-frame boundary between two queued `AudioClip`s.
   - Therefore, `ConvoAIMicPermissionStarter.Stream24kMicrophoneChunks()` checks `_audioPlayer.IsPlaying` (which includes `_clipQueue.Count > 0`) **plus** a `0.45s` post-playback cooldown (`_agentFinishedSpeakingTime`) so speaker reverb never triggers a self-talking loop.
3. **Zero Idle WebSocket Upload Traffic (RMS Noise-Floor Gate)**:
   - In Auto-VAD mode, `SendAudioSamplesBuffer()` computes `CurrentMicRms`. When `CurrentMicRms < 0.0025f` for more than `VadSilenceHangoverSec` (`0.65s`, enough trailing silence for OpenAI's `350ms` server VAD to commit the turn), silent chunks are dropped locally instead of flooding the WebSocket at 10 packets/sec.
4. **No Per-Delta `onUserTranscript` or Per-Item `Debug.Log` Spam**:
   - `HandleInputTranscriptDelta` in `RealtimeConversationManager.cs` is intentionally a no-op; only `HandleInputTranscriptCompleted` invokes `onUserTranscript` once per finished user sentence.
   - `conversation.item.added` and `conversation.item.done` route to `HandleNoop()`. Never call `Debug.Log` inside high-frequency WebSocket message handlers (Unity Editor stack-trace capture costs `1–3 ms` per log on the main thread).
5. **Guarded `response.cancel`**:
   - `TryCancelAssistantResponse()` only sends `{"type":"response.cancel"}` over the WebSocket when `_responseActive == true`, and `HandleError` ignores `response_cancel_not_active` and `input_audio_buffer_commit_empty`.

---

## 4. Where to Butt In (Extension Hooks for Agents)

- **Changing AI Speaking Speed**:
  - Adjust `voiceSpeed` (default `1.15f`, range `0.5f–1.5f`) on `ConvoAIMicPermissionStarter` or `RealtimeConversationManager`. Setting `ConvoAIMicPermissionStarter.Instance.VoiceSpeed = 1.2f` at runtime immediately dispatches a `session.update` with `audio.output.speed`.
- **Changing System Instructions / Prompt Rules**:
  - Edit `enhancedInstructions` in `ConvoAIMicPermissionStarter.SendEnhancedSessionUpdate()` (for general AR + RAG sessions) and `RealtimeConversationManager.SendSessionUpdate()` (initial session setup).
  - Rules 2 and 4 no longer force `Machine_ShowAnswer` for every component question: one part → `Machine_ShowAnswer`; several parts / mixed visuals → `Machine_Highlight` / `Spatial_Compose` (a rule that said "ALWAYS ShowAnswer" kept the model on the single-card path). Dynamic blocks are appended through `RegisterInstructionProvider` (procedure rules, `SPATIAL INDICATORS` S1–S6, per-worker `TECHNICIAN PREFERENCES`); `RequestSessionRefresh()` resends them. Details: Memory/04 (procedures), Memory/05 (spatial).
- **Adding Quick Test Chips or HUD Controls**:
  - Edit `ConvoAIDebugOverlay.OnGUI()` around the `// Quick Preset Chips for Arture` section and call `SendTypedText("...")`.
- **Switching Between Direct OpenAI Mode and Arture Relay Mode**:
  - Toggle `useDirectOpenAI` on `Assets/Resources/OpenAIConfig.asset` (or call `RealtimeConversationManager.ForceReconnectRelay(url)`).


### Conversation and walkthrough behavior

RealtimeConversationManager publishes assistant item-keyed preview deltas and final assistant message content for ConvoAIDebugOverlay history. Agent speaking is an audio status only. Typed submissions and completed voice transcripts publish onUserTranscript once; input deltas do not. Direct session instructions route walkthroughs to the tour tools and require explicit source/absence reporting.

The HUD owns named subscriptions to the actual bound manager and detaches them on replacement or destruction. Final user transcription does not reset the assistant item preview. Assistant item identity controls preview replacement.

### Multi-Tenant Identity, Knowledge Manifest & 1-Call vs 2-Call AI Memory

- **Dynamic AI Memory Injection**: `RealtimeConversationManager` injects the active worker/tenant identity (`workerName`, `workerPhone`, `corporationCode`, `factoryCode`, `defaultTaskType`, `assetCode`) and the synced knowledge manifest (`RagDocumentManifestEntry` summaries from `RagConversationBridge.OnKnowledgeManifestReady`) into `session.update` instructions so the AI knows what manuals exist locally without extra round-trips.
- **1-Call vs 2-Call Pattern**: Direct OpenAI mode uses a single real-time voice turn where `search_knowledge_base` executes in-process (`<2 ms` local RAG) and `ConversationTranscriptUploader` syncs transcripts asynchronously to `/api/conversations/ingest`; Relay mode routes through the `:3101` WebSocket relay (`arture.identify`, `arture.worker`, `arture.knowledge`, `arture.session.end`).

### Robustness Invariants (audit fixes)

- **Event isolation**: `OnSocketMessage` wraps routing (`RouteSocketEvent`) in try/catch; NativeWebSocket clears its queue before dispatch, so one throwing handler must never drop later events (e.g. `response.done`).
- **Relay fallback counter**: `_relayFailures` resets only in `HandleSessionUpdated`, not `OnOpen`, so a relay that opens then drops still reaches the 5-failure direct-OpenAI fallback.
- **Cancelled responses**: `response.created` records `_activeResponseId`; `TryCancelAssistantResponse` marks it cancelled and only sends `response.cancel` when `_responseActive || _responseCreateSent`. Audio/transcript deltas and function calls from cancelled responses are dropped. Function calls with `status:"incomplete"` are never executed. `HandleError` ignores `response_cancel_not_active`.
- **Shutdown**: detaches `_ws` before closing, calls `CancelConnection()` when still connecting (no orphan sockets), and `OnEnable` resumes after a disable-triggered shutdown. `OnOpen` ignores non-current sockets.
- **Per-turn knowledge**: `MarkTurnStart` resets `KnowledgeStatus`/`KnowledgeSourcesSummary` so stale sources are never appended to later `Machine_ShowAnswer` calls.
- **Voice lock**: `HasReceivedAssistantAudio` (reset on socket open) — `SendEnhancedSessionUpdate` includes `audio.output.voice` only before the first assistant audio delta.
- **PTT**: `BeginTapToSpeak` clears the echo cooldown after its own interrupt; the 100 ms micro-tap guard counts samples in the 24 kHz output domain; `EndTapToSpeak` fires `onUserSpeaking(false)`.
- **Gapless playback**: `PcmAudioPlayer` merges pending chunks and `PlayScheduled`s them back-to-back across the serialized `audioSource` plus an auto-added sibling AudioSource (settings copied once at startup). `IsPlaying` = any source playing || queue non-empty || DSP time before the scheduled end, so the echo gate stays correct.
- **IL2CPP**: event DTOs in `OpenAIWebSocketEvents.cs` carry `[Preserve]` (Newtonsoft populates them via reflection). `ToolBindings` awaits any `Task`/`Task<T>` return and unwraps `TargetInvocationException`. `ToolBindings.Target` / `Retarget(GameObject)` re-registers every tool against a new target (used by `MachineSummoner` when the live machine changes; same-name handlers are replaced).
- **Tool registry**: `AgentToolRegistry.Register` replaces both the handler and the spec when a name is registered again, so the tool list never has duplicate names (the Realtime API rejects those). `Unregister` and `ToolsChanged` also exist.
- **Transcript uploader**: batches stay at or below 400 events. Flags reset in `OnEnable`. Each conversation gets one "completed" record. The spool is retried every 60 s, and payloads rejected with a 4xx are moved to `pending_transcripts/rejected/`.
- **App-driven conversation items** (`RealtimeConversationManager`):
  - `SendUserImageAsync(dataUrl, highDetail)` adds an `input_image` user item without requesting a response. Call it inside a tool handler so the image is in the conversation before the tool output.
  - `SendContextAsync(text, requestResponse, interruptSpeech)` adds an `input_text` user item and can optionally request a response. Never call it with a response while `HasToolsInFlight` is true.
  - `SessionReady` fires on each (re)connect.
- **Instruction providers** (`ConvoAIMicPermissionStarter`): `RegisterInstructionProvider(Func<string>)` appends text to the session instructions. `RequestSessionRefresh()` and `AgentToolRegistry.ToolsChanged` coalesce into one `session.update` per frame. `RegisterVocabularyProvider(Func<string>)` appends comma-separated words to the transcription `prompt` (capped at 1500 chars); `MachineTools` uses it for the active machine's part names.
