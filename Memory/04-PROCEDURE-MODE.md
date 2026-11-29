# 04 — Procedure / Operation Mode (guided multi-step jobs)

> **Scope**: `Assets/Procedures/**`; the pinned-focus API in `Assets/Scripts/MachineInteraction.cs`; instruction providers in `Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`; `TopInsetPixels` in `Assets/ConvoAI/ConvoAIDebugOverlay.cs`; `RealtimeConversationManager.SendUserImageAsync` / `SendContextAsync` / `HasToolsInFlight` / `SessionReady`.
> **Update Rule**: if you change procedure states, tools, prompts, persistence, the upload contract or the HUD layouts, update this file.

---

## 1. Flow

```text
"Do the lockout procedure" (matches a STORED PROCEDURES entry in the instructions)
  → model: Procedure_ProposeStored(procedure_key) → same pre-start card, steps exactly as stored
"How do I replace the seal?" (no stored match)
  → model: search_knowledge_base + Machine_GetComponents → Procedure_Propose(title, steps[])
  → ProcedureSession.Propose → pre-start card (editable title, estimate, steps, operator, source, snapshot-log switch)
  → Start (button or "start") → Running: step i highlighted (MachineInteraction pinned focus) + HUD step header and list
      "take log and proceed" / Log & next → POV snapshot (when logging is on) → CompleteCurrent → next step auto-presented
      "go back" / "go to step N" / tap a row → GoTo
      any question → answered normally (the transient answer covers the step highlight; the step comes back afterwards)
      "what's that black thing" → capture_pov_snapshot → image added to the conversation → answer
  → last step completed (or End confirmed) → Summary (end log, stats, thumbnails, sync status) → Done → Idle
```

The state machine (`Core/ProcedureSession.cs`, Unity-free, EditMode-tested) is the single source of truth:
`Idle → Proposed → Running → Summary → Idle`.
- `Proposed → Idle`: Cancel/Dismiss.
- `Running → Summary`: completed or cancelled.
- A run interrupted by an app kill comes back as a **resume offer**, `Proposed` with `resumable` set. Discarding it closes the run as `Abandoned` and uploads it.

---

## 2. Files

| File | Responsibility |
| :--- | :--- |
| `Core/ProcedureModels.cs` | Plan, step definitions, run log, step records, snapshots and transcript lines. Enums serialize as strings. |
| `Core/ProcedureSession.cs` | All transitions and validation. `CommandResult` codes, e.g. `procedure_active`, `step_mismatch`. `Changed` events carry the `CommandOrigin`. |
| `Core/ProcedurePlanParser.cs` | Converts `Procedure_Propose` arguments into a plan: clamps lengths, normalizes enums, resolves components, returns warnings. |
| `Core/ProcedureLibrary.cs` | Offline cache of the backend standard procedure library, kept per asset in `persistentDataPath/procedure_library.json` (atomic write). Full pulls replace the cache. Incremental pulls (`since` = cursor, the newest `updatedAt` in ms ISO) upsert by `procedureKey` and drop archived rows. `Find` matches key, then title, then partial title. `TryBuildPlan` routes stored plans through `ProcedurePlanParser`, with the same clamping and component resolution as AI plans; unknown components are dropped with a warning, and `planId` is set to the `procedureKey`. `BuildPromptList` renders the STORED PROCEDURES block. |
| `Core/ProcedureRunStore.cs` | `persistentDataPath/procedure_runs/<runId>/run.json` plus `media/*.jpg`, written atomically. Also handles resume detection, abandon and housekeeping. |
| `Core/*.asmdef` | `Arture.Procedures.Core` with `noEngineReferences`: no Unity APIs are allowed in the core. |
| `Services/PovCaptureService.cs` | Captures a single frame with the HUD hidden. Single-flight; downsized JPEG, 1024 px at quality 72. `ExternalProvider` is the hook for headset passthrough cameras. |
| `Services/ProcedureLibrarySync.cs` | Pulls `GET /api/device/procedures?assetCode=…[&since=…]` with `x-arture-ingest-key` (`OpenAIConfig.websiteApiBaseUrl`, `websiteIngestKey`, `assetCode`). Runs 2 s after start, then every 10 min; a transient failure retries after 60 s. Missing config or a permanent 4xx keeps the cache and waits a full cycle. Raises `LibraryChanged` only when something changed. |
| `Services/ProcedureRunUploader.cs` | Uploads snapshots first, then the run, to arture-appsite. Retries every 45 s. Mutates the **live** run object when the run is on screen. |
| `Runtime/ProcedureController.cs` | The only mutator, behind one `SemaphoreSlim` gate. Owns the tools, persistence, pinned focus, narration, reconnect recap, transcript, activity feed and knowledge record. `ProcedureBootstrap` adds it to the voice-assistant GameObject. |
| `Runtime/ProcedurePrompt.cs` | Rules P0–P9 (P0: prefer `Procedure_ProposeStored` for a matching STORED PROCEDURES entry), the live state block, the recap, the narration request and the tool schemas. |
| `UI/*` | Procedural UGUI with no prefabs. `ProcedureHud` picks the layout. Shared widgets live in `ProcedureWidgets.cs`, and the kit, icons and theme are generated at runtime. **Layout rules:** see below. |
| `Editor/ProcedureLayoutMenu.cs` | **Tools ▸ Arture ▸ Procedure Layout**: Auto, Mobile AR or Spatial (VR panels). |
| `Tests/Editor/ProcedureCoreTests.cs` | EditMode tests for the state machine, parser and store. |
| `Tests/Editor/ProcedureLibraryTests.cs` | EditMode tests for the library wire contract and cache: full and incremental merges, archive removal, cursor, restart and corrupt file, `Find`, `TryBuildPlan` and the prompt list. |

### UI layout rules

**Mobile layout (`ProcedureHudMobile`, phone AR).** The camera view is the work surface, so a running procedure uses one bottom dock and leaves the upper screen clear.
- The dock holds, from the top: an optional step list (chevron, expands upward to 34% of the safe area); a `StepHeaderWidget` whose `TopRow` holds `STEP i / N`, elapsed time, `VoiceChipWidget` and the chevron; then the title, instruction and caution; then `ControlBarWidget` (Back / Log & next / More).
- `VoiceChipWidget` replaces the old voice pill and activity pill. It shows a coloured dot and one word (Ready, Listening, Speaking, Thinking, Offline), and an AI activity item temporarily replaces the word.
- The More menu opens just above the dock.
- Proposed and Summary states use the bottom sheet, with a centred grabber and the lighter `ArtureUiTheme.Scrim` (0.28).
- The toast sits at the top, below the debug pill.
- **Scaler:** both mobile canvases flip the reference resolution with orientation (1080×1920 in portrait, 1920×1080 in landscape), so the short side is 1080 units either way. Matching only the height of a portrait reference made landscape UI 1.78× smaller.
- The voice debug console is a separate UGUI view (`Assets/ConvoAI/ArtureDebugConsole.cs`, see Memory/02). It shares this UI kit, the layout choice and the capture-hide event.

**VR layout (`ProcedureHudSpatial`).**
- The panel is 640 units at 0.0009 m per unit, about 0.58 m wide, placed 1.05 m away at -24° yaw. The world canvas pivot is its TOP centre, anchored 5 cm above eye level, so the panel hangs down from the gaze and grows downward (the old centre anchor pushed the top out of view). The toast sits above the debug console at +26°.
- While running it shows the title plus one muted meta line ("Running · estimate · difficulty · source"), the step header (with `VoiceChipWidget` in its top row; AI activity replaces its word), 3 visible step rows and the controls. There is no activity block and no voice card any more.
- `ProcedureHudSpatial.CreateWorldCanvas` is internal and shared with the debug console. It takes a pivot and a sorting order.

**Icons.** `IconKind` also has `Send`, `Trash` and `Terminal`, then `Pin`, `Globe`, `Image`, `Info` (all appended at the end, so serialized values do not shift).

**Reserved regions.** `ProcedureHudMobile` registers its dock and `ProcedureHudSpatial` its panel with `SpatialPresenter.RegisterReserved`, so spatial cards (Memory/05) never cover them. The pinned step card itself is a `TextPanelIndicator` shown by `MachineInteraction`.

**Voice chip.** `VoiceChipWidget` pins its height (1.9× its text size); without that it stretched to several times the text height next to the chevron.

**Chips (`ArtureUiKit.Chip`).** Neutral background; the icon carries the tint, and the pre-start card uses a single accent.

**Pre-start title field.** It pins its height through a `LayoutElement`, because `TMP_InputField` reports a tiny preferred height at layout priority 1.

---

## 3. Hard invariants

1. **One run at a time.** `Procedure_Propose` while a run is Proposed or Running returns `procedure_active`, and the open card is never replaced.
2. **Single mutator and ordered commands.** UI and AI commands both go through `ProcedureController`'s gate. Step commands carry the step number the caller expects, so a duplicate "next" (tap plus voice) becomes `step_mismatch`, a silent no-op.
3. **Narration ownership.**
   - Voice tools: the model narrates in its own tool continuation, so the app sends no extra `response.create`.
   - UI navigation: the controller schedules one narration request 0.6 s later. The newest request wins, it waits while tools are in flight, and it interrupts current speech.
   - Voice commands cancel any pending UI narration.
4. **Step highlight survives conversation.**
   - The step is shown through `MachineInteraction.SetPinnedFocus`. User speech and the 12 s auto-clear never remove it.
   - The step card is its own indicator (`PinnedCard`, channel `procedure`), separate from answer cards (`ActiveCard`). Answers, `Machine_Highlight` groups and `Spatial_Compose` scenes are **added to** the step: the step part is always part of the highlight set (`WithPinnedRenderers`), and the step card stays visible. When the transient visuals clear (next user speech, 12 s), the step part and card remain. Validator checks 10a-10d cover this.
   - Component tours are refused while a step is pinned.
   - The controller re-applies the focus every second if the machine was placed after the step started.
5. **The vision tool sends the image item before the tool output.** `capture_pov_snapshot` awaits `SendUserImageAsync` inside its handler, so the model sees the image when it continues.
6. **Snapshots never contain our UI.** `PovCaptureService.CaptureVisibilityChanged` disables both HUD layouts, and `ConvoAIDebugOverlay` skips `OnGUI` while `IsCapturing` is set. Visibility is restored in a `finally` block.
7. **Persistence after every change**, written atomically; the transcript is saved at most every 5 s. A run left Running is offered for resume within 24 h, and closed as `Abandoned` after that.
8. **Offline-first logging.** Ended runs stay on the device until the server accepts them. `local_only` means no backend is configured. The backend is idempotent: snapshots by `mediaId`, runs by `runId` with last-writer-wins on `updatedAtUtc`.
9. **The views are pure renderers.** They render a full `ProcedureViewModel` on every change and never read the session directly, and the title input is never overwritten while focused.

---

## 4. Where to butt in

- **Listing stored procedures.** `Procedure_ListStored(show?)` always answers: the cached list, or why it is empty (`ProcedureLibrarySync.LastOutcome`: `pending`, `not_configured` = backend URL/ingest key/asset code missing, `failed: …`, `ok`), and shows a card. Works during a running procedure. Rule P0 makes the model always call it and speak the result.
- **Stored SOP library (implemented)**: SOPs authored on the backend reach the device through `ProcedureLibrarySync` and are cached in `ProcedureLibrary`.
  - While no procedure is open, the instruction block lists them, up to 20, as `STORED PROCEDURES` (`key: title (steps, min-max min, category)`).
  - Rule P0 makes the model call `Procedure_ProposeStored(procedure_key)` instead of generating steps with `Procedure_Propose`.
  - UI code can open one through the gate with `ProcedureController.Instance.ProposeFromLibraryAsync(keyOrTitle, CommandOrigin.Ui)`, and list them with `LibraryProcedures` and `LibraryChanged`. There is no HUD picker yet.
  - Uploaded runs carry `plan.planId` = `procedureKey` and `knowledgeSource` = the library name.
- **Headset passthrough snapshots** (Quest PCA, Android XR): set `PovCaptureService.ExternalProvider` to return a JPEG `PovFrame`.
- **Layout**: set `ProcedureController.SetLayoutMode` or the PlayerPrefs key `arture.procedure.layout` (0 = auto, 1 = mobile, 2 = spatial). Auto selects spatial when an `XRDisplaySubsystem` is running.
- **New voice commands**: add a spec in `ProcedurePrompt.AllSpecs`, a handler in `ProcedureController.RegisterTools`, and a rule line in `ProcedurePrompt.Rules`.
- **Backend library pull**: `GET /api/device/procedures?assetCode=&since=` returns `{ procedures: [{ procedureKey, revision, order, category, summary, tools, updatedAt, archivedAt, plan }] }`. `plan` is in the `ProcedurePlan` wire shape. Without `since` only active rows are returned; with `since`, changed rows including archived ones.
- **Backend**: `POST /api/device/procedure-runs` and `POST /api/device/procedure-media` (arture-appsite, `x-arture-ingest-key`). The run JSON is the `ProcedureRunLog` serialized by Newtonsoft and wrapped as `{ "run": … }`.
