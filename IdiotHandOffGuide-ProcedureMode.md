# IdiotHandOffGuide — Procedure / Operation Mode (Mobile AR + VR spatial)

Guided, voice-first, multi-step procedures ("How do I replace the spindle?") for the Arture AR digital-twin app. The feature includes:
- a pre-start card, auto-progressing steps with an in-world highlight and card, and voice or button navigation;
- normal Q&A that stays usable during a procedure;
- POV snapshots for logging and for vision questions;
- an end-of-procedure log;
- an offline-first run log that uploads to arture-appsite;
- two complete UIs on the same engine: the **mobile AR HUD** and the **VR spatial panels** shown in the reference image.

---

## A. Execution contract

| Field | Value |
| :--- | :--- |
| **Readiness** | `READY`. This means fully specified; it does not mean runtime-verified. See §H for exactly what the author validated. |
| **Workspace root** | `D:\ThisPC\Documents\ArtureUnity` (all paths below are relative to it) |
| **Repositories touched** | `Arture-AR-6000.4.0f1` (Unity 6000.4.0f1, branch `main`), `arture-appsite` (Next.js 15, branch `master`), `ConversationalAIOpenSource` (package mirror, Memory) |
| **Shell** | Windows PowerShell. Every command lists its working directory. |
| **Tools needed** | Unity `6000.4.0f1` at `D:\Program Files\Unity\6000.4.0f1\Editor\Unity.exe`; Node.js with npm (already used by arture-appsite) |
| **Secrets** | None are added. The device sync already uses `ARTURE_INGEST_KEY` (arture-appsite `.env` / `.env.local`), which must equal `websiteIngestKey` in `Arture-AR-6000.4.0f1/Assets/Resources/OpenAIConfig.asset`. Both are already set. Never print or commit them. |
| **Outcome** | The requirements in §C, implemented by steps S1–S53 and verified by V1–V8. |

**Observed baseline** (author, 2026-11-27):
- Every repo has **uncommitted work from the previous offline-store/sync session** (for example, `Packages/com.convai.openai/Runtime/RAG/Sync/`, `Assets/Scripts/ArtureKnowledgeSync.cs` and the device endpoints in arture-appsite). That work is part of the baseline and must be preserved. Do not reset, stash or revert anything.
- `Assets/Resources/OpenAIConfig.asset` and `Assets/Resources/RagConfig.asset` are marked `git update-index --skip-worktree` because they contain keys. Leave them that way.
- Every edit target below uses **CRLF** line endings. Replace blocks are shown with LF; match them ignoring line-ending differences and keep the file's CRLF.

**Operational sequence**
1. Run **S0** (baseline checks). If any check fails, stop and report it.
2. Apply **S1–S53 in order**, using the supplied code exactly.
   - *Create* steps: the target must not exist, unless its content already equals the payload (a resumed run).
   - *Replace* steps: the `find` block must match **exactly once** in the current file. On 0 or more than 1 matches, stop the dependent steps and report the step ID, the path and the match count.
3. Run **V1–V8**, compare the results with the expected outcomes, and report as described in §I.
4. **Partially applied guide**: a step is applied when its postcondition holds (a Create file exists with identical content; a Replace file contains the `replace` text and, unless `replace` itself contains `find`, no longer contains the `find` text). Verify all earlier steps, then resume at the first step that is not applied.
5. **Unexpected failures**: report the step ID and the exact error output. Do not improvise fixes beyond the repair branches in §G.
6. **No pushes or deploys.** Commit only if the user asks.

---

## B. Architecture (read once)

```text
                    ┌────────────────── Arture.Procedures.Core (asmdef, noEngineReferences) ─────────────────┐
                    │ ProcedureSession (state machine)   ProcedurePlanParser   ProcedureRunStore   Models      │
                    └──────────────────────────────────────────────▲───────────────────────────────────────────┘
                                                                   │ only mutator, one async gate
  AI tools (Procedure_*,  ───────►  ProcedureController  ◄───────  ProcedureHud ── ProcedureHudMobile  (screen-space, phone AR)
  capture_pov_snapshot)             │  │  │  │  │                       └──────── ProcedureHudSpatial (world-space, VR, XR rays)
                                    │  │  │  │  └─ ProcedureRunUploader ──► arture-appsite /api/device/procedure-{runs,media}
                                    │  │  │  └──── PovCaptureService (hide HUD 1 frame → JPEG)
                                    │  │  └─────── MachineInteraction.SetPinnedFocus (step highlight + typed card, survives Q&A)
                                    │  └────────── ConvoAIMicPermissionStarter.RegisterInstructionProvider (rules + live step)
                                    └───────────── RealtimeConversationManager.SendContextAsync / SendUserImageAsync / SessionReady
```

**Decisions** (these are fixed; do not re-decide them):
1. **The AI generates the procedure from the manuals.** The model calls `search_knowledge_base` and `Machine_GetComponents`, then calls the `Procedure_Propose` tool with structured steps. `ProcedurePlanParser` validates them against the real `MachineProfile`. No authored SOP library is needed. Deferred D3 covers adding one.
2. **"Auto-progress"** means that after a step is completed, the next step is presented automatically: highlight, card, header, and the AI narrating it in one or two sentences. Steps are never advanced by a timer.
3. **Who narrates.**
   - Voice-driven commands are narrated by the model in its own tool continuation.
   - Button-driven navigation queues one context message plus `response.create`: debounced to 0.6 s, newest wins, sent only while no tool is in flight.
   - This avoids double responses.
4. **The step highlight is a pinned focus layer** in `MachineInteraction`. Q&A answers cover it temporarily and it comes back afterwards. The 12 s auto-clear and user speech never remove it.
5. **Vision.** The model calls `capture_pov_snapshot` whenever the question refers to something in view. The handler captures the frame, adds an `input_image` item, then returns the tool output, so the model answers with the image in context.
6. **One run at a time.** A different procedure requires cancelling the current one, enforced by the state machine (`procedure_active`).
7. **Layout selection.**
   - Auto: the spatial (VR) layout is used when an `XRDisplaySubsystem` is running, otherwise the mobile layout. The project stays mobile AR, so Auto selects mobile today.
   - **Tools ▸ Arture ▸ Procedure Layout ▸ Spatial (VR panels)** forces the VR layout on a phone or in the Editor; touch/mouse and XR controller rays both work through the scene's existing `XRUIInputModule`.
8. **Offline-first logging.** Every change is saved atomically to `persistentDataPath/procedure_runs/<runId>/`. Ended runs and snapshots upload with retries, and the server is idempotent. A run interrupted by an app kill is offered for resume within 24 h.
9. **UI is procedural UGUI + TextMeshPro** with no prefabs or art assets: rounded sprites, icons and the waveform are generated at runtime. Views are pure renderers of a `ProcedureViewModel`.

---

## C. Requirements and acceptance map

### C.1 UX specification (what the code in S30–S38 renders)

**Shared design tokens** (`ArtureUiTheme`): graphite glass panels `#26282D` at 94% opacity, Arture orange `#FF8A1F` as the accent, green `#4ADE80` for success, amber for cautions and red for danger. Text is primary `#F4F4F5` or secondary `#A1A1AA`. Icons are vector glyphs with no emoji, because the TMP font lacks them. Motion is ease-out at 180–260 ms. Every button has 0.35–0.6 s debounce and press-scale feedback.

**Mobile AR layout** (`ProcedureHudMobile`, screen-space, safe-area and orientation aware):

| State | What is on screen |
| :--- | :--- |
| Proposed (pre-start) | **Bottom sheet** over a dimmed scrim:<br>• Header: wrench tile plus the **editable title**. Tap to edit; the sheet lifts above the keyboard.<br>• Chips: estimate, step count, difficulty.<br>• Operator row: initials avatar, name, factory and corporation, start time.<br>• Knowledge source.<br>• **Snapshot log** switch.<br>• **Cancel** (ghost) and **▶ Start** (orange).<br>• Resume variant: an extra "Resume at step N of M" chip, and **Discard** / **▶ Resume** buttons. |
| Running | **Top card:**<br>• `STEP 3 / 11` with elapsed time and a progress bar.<br>• Step title (2 lines) and instruction (3 lines).<br>• Amber caution row.<br>• Chevron that expands the **step list**: tap a row to jump; badges for done ✓, current (orange), skipped and pending.<br><br>**Bottom dock:**<br>• Transient **AI activity pill**, e.g. "Highlighting impeller".<br>• **Voice pill**: mic, Listening/Speaking/Thinking/Ready, live waveform.<br>• Controls card: **◀ Back**, primary **📷 Log & next**, **⋯** menu.<br>• The primary button reads "Next step" when logging is off and "Log & finish" / "Finish" on the last step; it shows a spinner while capturing.<br>• The ⋯ menu holds the snapshot log switch, "Add a note" (a voice hint) and **End procedure**, which opens a confirm dialog. |
| Summary | Bottom sheet:<br>• Outcome badge, title, "Completed in 1h 12m · 1 skipped".<br>• Three stat tiles: steps done, snapshots, notes.<br>• Thumbnail strip of up to 6 snapshots.<br>• Sync status: "Synced to plant system", "Saved · syncing when online" or "Saved on device".<br>• **Done** button. |
| Any | **Toast** under the top card, e.g. "Capturing POV snapshot for AI", "Step 3 logged with snapshot". Toasts also appear outside a procedure for vision questions. |

**VR spatial layout** (`ProcedureHudSpatial`, matching the reference image):
- **Placement**: one world-space glass panel about 0.70 m wide, 0.9 m away and 32° to the user's left, plus a separate toast panel 26° to the right. Both lazy-follow: they re-centre only after a head turn of more than 38° or a move of more than 0.6 m, so they never swim. They face the user and stay upright.
- **Running panel**, top to bottom:
  1. Wrench icon and title.
  2. "Estimated Time: **75–120 min**".
  3. Chips: **Running** (green) and difficulty.
  4. "Knowledge Source: OEM Service Manual".
  5. Divider.
  6. `STEP i / N`, progress bar, step title, instruction, caution.
  7. A 5-row windowed step list that auto-scrolls to the current step.
  8. Divider.
  9. **AI Activity**: the last 3 items; in-progress items show a spinner, finished ones a ✓.
  10. **AI Assistant** voice card with waveform.
  11. Controls: **◀**, **Log & next**, **■ End** (opens the confirm dialog).
- **Proposed panel**: the same pre-start content as mobile, plus a 5-step preview, then the voice card.
- **Summary panel**: the same summary widget as mobile.
- **Input**: XR controller rays through `TrackedDeviceGraphicRaycaster`, and touch/mouse through `GraphicRaycaster`.
- **During capture**: the panels hide themselves so snapshots show the work, not the UI.

### C.2 Requirements

| ID | Requirement (observable) | Implemented by | Verified by |
| :--- | :--- | :--- | :--- |
| R1 | "How do I replace/change/remove X" opens the pre-start card; the model does not read the steps aloud. | S28, S29, S35–S37, S16–S19 | V4.1 |
| R2 | The pre-start card shows the worker name and details, time (estimate and start time), an **editable** operation title, a snapshot-logging toggle, and Start/Cancel. The title can also be changed by voice. | S33–S36, S29 | V4.1, V4.2 |
| R3 | Start (button or "start") begins the procedure. The step list is collapsible on mobile and always visible as a window in VR. | S3, S29, S34, S36, S37 | V1, V4.3 |
| R4 | Auto-progress: completing a step presents the next one (highlight, card, header, AI narration). | S3, S29, S9–S15 | V1, V4.4 |
| R5 | Each step highlights the relevant part and shows a typed card (info/warning/alert/arrow), a caution and the step title. | S9–S15, S29 | V4.4 |
| R6 | "Take log and proceed" / **Log & next** captures a snapshot when logging is on, then advances. | S26, S29, S34 | V4.4, V4.6 |
| R7 | Back and jump by voice ("go back", "go to step 5") and by UI (◀, tap a row). | S3, S29, S34 | V1, V4.5 |
| R8 | Normal Q&A during a procedure works and does not disturb the procedure panel. The step highlight returns after the answer. | S9–S15, S28 (P5) | V4.7 |
| R9 | Conversation history accumulates for cross-diagnosis: the realtime context, the run transcript, a recap after reconnect, and a knowledge-store summary after the run. | S29, S28 | V4.8 |
| R10 | Vision questions ("what's that black thing") auto-capture the POV, show the "Capturing POV snapshot for AI" toast and answer from the image. Works outside procedures too. | S26, S29, S8 | V4.9 |
| R11 | At the end the log summary is shown; Done closes it and returns to normal mode. | S3, S34–S37 | V1, V4.10 |
| R12 | A different procedure cannot start while one is open; the AI says to finish or cancel first. | S3, S28 (P2) | V1, V4.11 |
| R13 | Separate mobile AR and VR spatial UIs, both fully functional. Auto-select by headset, forceable for testing. | S35–S38 | V4, V5 |
| R14 | Runs and snapshots are logged on the device and uploaded to the backend (idempotent and offline-safe). | S5, S27, S42–S47 | V1, V2, V6 |
| R15 | Killing the app mid-procedure loses nothing: a resume card is shown on next launch. | S5, S29 | V1, V7 |
| R16 | Premium, low-text, intuitive visuals per C.1. | S30–S37 | V4, V5 (visual review) |
| R17 | No race or UX bugs from double input: a tap plus voice "next" advances once, and buttons debounce. Snapshots never contain the HUD or debug UI. No Unity fake-null misuse. | S3, S29, S32, S21–S25 | V1, V4.6 |
| R18 | Memory docs updated in all three repos; the package mirror is identical. | S48–S53 | V8 |

**Deferred / not covered** (explicitly out of this guide):
- **D1** — Real-world (passthrough) pixels in headset snapshots. No Meta/Android XR SDK is installed. The hook `PovCaptureService.ExternalProvider` exists; without it, a headset snapshot shows the rendered scene only.
- **D2** — Workspace dashboard UI for browsing procedure runs and snapshots. The backend stores them; there is no viewer.
- **D3** — An authored SOP library (fixed, pre-approved steps). Plans are AI-generated from the indexed manuals; see Memory/04 §4 for the hook.
- **D4** — Validation on a physical VR headset. The project has no HMD loader; the spatial layout is validated in the Editor and on a phone through the forced layout (V5).

---

## D. File-change manifest

| Path (from workspace root) | Operation | Step |
| :--- | :--- | :--- |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Core/Arture.Procedures.Core.asmdef` | create | S1 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureModels.cs` | create | S2 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureSession.cs` | create | S3 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedurePlanParser.cs` | create | S4 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureRunStore.cs` | create | S5 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Services/PovCaptureService.cs` | create | S26 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Services/ProcedureRunUploader.cs` | create | S27 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Runtime/ProcedurePrompt.cs` | create | S28 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Runtime/ProcedureController.cs` | create | S29 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureUiTheme.cs` | create | S30 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureIcon.cs` | create | S31 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureUiKit.cs` | create | S32 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureViewModel.cs` | create | S33 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureWidgets.cs` | create | S34 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHud.cs` | create | S35 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHudMobile.cs` | create | S36 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHudSpatial.cs` | create | S37 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Editor/ProcedureLayoutMenu.cs` | create | S38 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Tests/Editor/Arture.Procedures.Tests.asmdef` | create | S40 |
| `Arture-AR-6000.4.0f1/Assets/Procedures/Tests/Editor/ProcedureCoreTests.cs` | create | S41 |
| `arture-appsite/src/lib/procedure-runs.ts` | create | S42 |
| `arture-appsite/src/app/api/device/procedure-runs/route.ts` | create | S43 |
| `arture-appsite/src/app/api/device/procedure-media/route.ts` | create | S44 |
| `arture-appsite/tests/fixtures/procedure-run.unity.json` | create | S45 |
| `arture-appsite/tests/procedure-runs.test.ts` | create | S46 |
| `Arture-AR-6000.4.0f1/Memory/04-PROCEDURE-MODE.md` | create | S48 |
| `Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs` | modify | S6, S7, S8 |
| `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs` | modify | S9, S10, S11, S12, S13, S14, S15 |
| `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs` | modify | S16, S17, S18, S19, S20 |
| `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs` | modify | S21, S22, S23, S24, S25 |
| `Arture-AR-6000.4.0f1/Assets/Scripts/ArtureKnowledgeSync.cs` | modify | S39 |
| `arture-appsite/package.json` | modify | S47 |
| `Arture-AR-6000.4.0f1/Memory/00-META-ECOSYSTEM.md` | modify | S49 |
| `Arture-AR-6000.4.0f1/Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` | modify | S50 |
| `ConversationalAIOpenSource/Memory/01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` | modify | S51 |
| `arture-appsite/Memory/03-NEXTJS-DASHBOARD-API-AND-MONGODB.md` | modify | S52 |
| `ConversationalAIOpenSource/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs` | replace with copy | S53 |
| `Arture-AR-6000.4.0f1/Assets/Procedures.meta` and `Assets/Procedures/**/*.meta` | generated by Unity on first import (V1); commit them with the sources | V1 |

No deletions or renames. No dependency or lockfile changes (XR Interaction Toolkit, TextMeshPro, Newtonsoft, test-framework, zod, mongodb are already installed).

---

## E. Ordered implementation steps

Keep Unity **closed** for all of S0–S53. Before S53 the project is intentionally incomplete: some edits reference types created in later steps.

### S0 — Baseline checks (no edits)

Working directory: `D:\ThisPC\Documents\ArtureUnity`. Every command must produce the expected result; otherwise stop and report.

1. Unity is closed. Expected: no output.
```powershell
Get-Process Unity -ErrorAction SilentlyContinue
```
2. The edit targets exist. Expected: `True`.
```powershell
((Test-Path 'Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs') -and (Test-Path 'Arture-AR-6000.4.0f1\Assets\Scripts\MachineInteraction.cs') -and (Test-Path 'Arture-AR-6000.4.0f1\Assets\ConvoAI\ConvoAIMicPermissionStarter.cs') -and (Test-Path 'Arture-AR-6000.4.0f1\Assets\ConvoAI\ConvoAIDebugOverlay.cs') -and (Test-Path 'Arture-AR-6000.4.0f1\Assets\Scripts\ArtureKnowledgeSync.cs') -and (Test-Path 'arture-appsite\package.json') -and (Test-Path 'Arture-AR-6000.4.0f1\Memory\00-META-ECOSYSTEM.md') -and (Test-Path 'Arture-AR-6000.4.0f1\Memory\02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md') -and (Test-Path 'ConversationalAIOpenSource\Memory\01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md') -and (Test-Path 'arture-appsite\Memory\03-NEXTJS-DASHBOARD-API-AND-MONGODB.md'))
```
3. The new paths are absent (on a fresh run). Expected: `False`. If `True`, follow §A "Partially applied guide".
```powershell
Test-Path 'Arture-AR-6000.4.0f1\Assets\Procedures'
```
4. Prerequisites from the earlier session are present. Expected: three matches.
```powershell
Select-String -Path 'Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\AgentToolRegistry.cs' -Pattern 'public static event Action ToolsChanged'
Select-String -Path 'Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Sync\RagHttp.cs' -Pattern 'public static class RagHttp'
Select-String -Path 'arture-appsite\src\lib\ingest.ts' -Pattern 'export function requireIngestKey'
```
5. XR Interaction Toolkit is installed (needed for the VR ray raycaster). Expected: one match.
```powershell
Select-String -Path 'Arture-AR-6000.4.0f1\Packages\manifest.json' -Pattern '"com.unity.xr.interaction.toolkit"'
```

### S1 — Core assembly definition (no engine references)

- **Prerequisite**: S0 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Core/Arture.Procedures.Core.asmdef`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```json
{
    "name": "Arture.Procedures.Core",
    "rootNamespace": "Arture.Procedures",
    "references": [],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": true
}
```

### S2 — Procedure data models

- **Prerequisite**: S1 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureModels.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Arture.Procedures
{
    /// <summary>Lifecycle of the single procedure slot. Exactly one run can exist at a time.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ProcedureState
    {
        Idle = 0,
        /// <summary>Pre-start card is visible (new plan or a resumable run found on disk).</summary>
        Proposed = 1,
        Running = 2,
        /// <summary>End-of-procedure log is visible (completed or cancelled).</summary>
        Summary = 3
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum ProcedureOutcome { None = 0, Completed = 1, Cancelled = 2, Abandoned = 3 }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum StepStatus { Pending = 0, Active = 1, Done = 2, Skipped = 3 }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum StepVisual { Info = 0, Warning = 1, Alert = 2, PointArrow = 3, TurnArrow = 4 }

    /// <summary>Who issued a command. UI commands are narrated by the AI; voice commands are narrated by the tool continuation.</summary>
    public enum CommandOrigin { Voice = 0, Ui = 1, System = 2 }

    [Serializable]
    public sealed class ProcedureStepDef
    {
        public string id;
        public string title;
        public string instruction;
        /// <summary>Exact MachineProfile component identifier, or null when the step has no single part.</summary>
        public string component;
        public StepVisual visual = StepVisual.Info;
        public string caution;
        /// <summary>left | right | up | down | forward (only for arrow visuals).</summary>
        public string direction;
    }

    [Serializable]
    public sealed class ProcedurePlan
    {
        public string planId;
        public string title;
        public string machineName;
        public string assetCode;
        public string knowledgeSource;
        public int estimatedMinutesMin;
        public int estimatedMinutesMax;
        public string difficulty;
        public List<ProcedureStepDef> steps = new List<ProcedureStepDef>();
    }

    [Serializable]
    public sealed class OperatorInfo
    {
        public string name;
        public string phone;
        public string corporationCode;
        public string corporationName;
        public string factoryCode;
        public string factoryName;
        public string taskType;
    }

    [Serializable]
    public sealed class SnapshotRecord
    {
        public string mediaId;
        public int stepIndex;
        /// <summary>step_log | query</summary>
        public string kind;
        public DateTime capturedAtUtc;
        public string fileName;
        public int width;
        public int height;
        public string caption;
        public bool uploaded;
    }

    [Serializable]
    public sealed class StepRecord
    {
        public int index;
        public StepStatus status;
        public DateTime? startedAtUtc;
        public DateTime? completedAtUtc;
        public List<string> notes = new List<string>();
        public List<string> mediaIds = new List<string>();
    }

    [Serializable]
    public sealed class TranscriptLine
    {
        /// <summary>user | assistant | system</summary>
        public string role;
        public string text;
        public DateTime atUtc;
        public int stepIndex;
    }

    /// <summary>
    /// Complete, self-describing record of one procedure run. Persisted after every change and uploaded when it ends.
    /// </summary>
    [Serializable]
    public sealed class ProcedureRunLog
    {
        public int schemaVersion = 1;
        public string runId;
        public ProcedurePlan plan;
        /// <summary>Title as edited by the worker (defaults to plan.title).</summary>
        public string title;
        public OperatorInfo operatorInfo;
        public bool screenshotLogging = true;
        public ProcedureState state;
        public ProcedureOutcome outcome;
        public int currentStep;
        /// <summary>True when this run was restored from disk and is waiting for Resume/Discard.</summary>
        public bool resumable;
        public string cancelReason;
        public DateTime createdAtUtc;
        public DateTime? startedAtUtc;
        public DateTime? endedAtUtc;
        public DateTime updatedAtUtc;
        public List<StepRecord> steps = new List<StepRecord>();
        public List<SnapshotRecord> snapshots = new List<SnapshotRecord>();
        public List<TranscriptLine> transcript = new List<TranscriptLine>();
        /// <summary>pending | uploaded | rejected | local_only</summary>
        public string uploadState = "pending";

        [JsonIgnore] public int StepCount => plan?.steps?.Count ?? 0;
        [JsonIgnore] public ProcedureStepDef CurrentDef => plan != null && currentStep >= 0 && currentStep < StepCount ? plan.steps[currentStep] : null;
        [JsonIgnore] public StepRecord CurrentRecord => currentStep >= 0 && currentStep < steps.Count ? steps[currentStep] : null;

        public int CountSteps(StepStatus status)
        {
            int n = 0;
            foreach (var s in steps) if (s.status == status) n++;
            return n;
        }

        public int CountNotes()
        {
            int n = 0;
            foreach (var s in steps) n += s.notes.Count;
            return n;
        }
    }
}
```

### S3 — Procedure state machine

- **Prerequisite**: S2 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureSession.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;

namespace Arture.Procedures
{
    public enum ProcedureChangeKind
    {
        Proposed,
        SettingsChanged,
        Started,
        StepChanged,
        LogChanged,
        Finished,
        Closed,
        Discarded
    }

    public readonly struct ProcedureChange
    {
        public readonly ProcedureChangeKind Kind;
        public readonly CommandOrigin Origin;
        public readonly int PreviousStep;
        public readonly int CurrentStep;

        public ProcedureChange(ProcedureChangeKind kind, CommandOrigin origin, int previousStep, int currentStep)
        {
            Kind = kind;
            Origin = origin;
            PreviousStep = previousStep;
            CurrentStep = currentStep;
        }
    }

    public readonly struct CommandResult
    {
        public readonly bool Ok;
        /// <summary>Stable machine-readable code (e.g. procedure_active, not_running, step_mismatch).</summary>
        public readonly string Code;
        public readonly string Message;

        private CommandResult(bool ok, string code, string message)
        {
            Ok = ok;
            Code = code;
            Message = message;
        }

        public static CommandResult Success(string code = "ok") => new CommandResult(true, code, null);
        public static CommandResult Fail(string code, string message) => new CommandResult(false, code, message);
    }

    /// <summary>
    /// Unity-free procedure state machine. The single source of truth for the run; views and the AI only read it.
    /// Every mutation validates the current state, updates <see cref="Run"/> and raises exactly one <see cref="Changed"/>.
    /// Not thread-safe: call from one thread (the Unity main thread).
    /// </summary>
    public sealed class ProcedureSession
    {
        public const int MaxTranscriptLines = 400;
        public const int MaxNoteLength = 500;

        public ProcedureRunLog Run { get; private set; }
        public ProcedureState State => Run?.state ?? ProcedureState.Idle;
        public bool IsActive => State == ProcedureState.Proposed || State == ProcedureState.Running;

        public event Action<ProcedureChange> Changed;

        // ------------------------------------------------------------------ lifecycle

        public CommandResult Propose(ProcedurePlan plan, OperatorInfo op, bool screenshotLogging, DateTime nowUtc, CommandOrigin origin)
        {
            if (State == ProcedureState.Proposed || State == ProcedureState.Running)
                return CommandResult.Fail("procedure_active", $"'{Run.title}' is already {(State == ProcedureState.Running ? "in progress" : "waiting to start")}. It must be finished or cancelled first.");
            if (plan == null || plan.steps == null || plan.steps.Count == 0)
                return CommandResult.Fail("invalid_plan", "A procedure needs at least one step.");

            var run = new ProcedureRunLog
            {
                runId = Guid.NewGuid().ToString("N"),
                plan = plan,
                title = plan.title,
                operatorInfo = op ?? new OperatorInfo(),
                screenshotLogging = screenshotLogging,
                state = ProcedureState.Proposed,
                outcome = ProcedureOutcome.None,
                currentStep = 0,
                createdAtUtc = nowUtc,
                updatedAtUtc = nowUtc
            };
            for (int i = 0; i < plan.steps.Count; i++)
                run.steps.Add(new StepRecord { index = i, status = StepStatus.Pending });

            Run = run; // replaces a lingering Summary/Idle run
            Raise(ProcedureChangeKind.Proposed, origin, -1);
            return CommandResult.Success();
        }

        /// <summary>Puts an unfinished run loaded from disk back on the pre-start card as a resume offer.</summary>
        public CommandResult OfferResume(ProcedureRunLog run, DateTime nowUtc)
        {
            if (IsActive) return CommandResult.Fail("procedure_active", "Another procedure is active.");
            if (run?.plan?.steps == null || run.plan.steps.Count == 0 || run.steps.Count != run.plan.steps.Count)
                return CommandResult.Fail("invalid_plan", "Saved run is incomplete.");

            run.resumable = true;
            run.state = ProcedureState.Proposed;
            run.currentStep = Clamp(run.currentStep, 0, run.StepCount - 1);
            run.updatedAtUtc = nowUtc;
            Run = run;
            Raise(ProcedureChangeKind.Proposed, CommandOrigin.System, -1);
            return CommandResult.Success();
        }

        public CommandResult Start(DateTime nowUtc, CommandOrigin origin)
        {
            if (State == ProcedureState.Running) return CommandResult.Fail("already_running", "The procedure is already running.");
            if (State != ProcedureState.Proposed) return CommandResult.Fail("not_proposed", "There is no procedure waiting to start.");

            var run = Run;
            bool resume = run.resumable;
            run.resumable = false;
            run.state = ProcedureState.Running;
            if (run.startedAtUtc == null) run.startedAtUtc = nowUtc;
            if (!resume) run.currentStep = 0;
            Activate(run.currentStep, nowUtc);
            run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.Started, origin, -1);
            return CommandResult.Success(resume ? "resumed" : "started");
        }

        /// <summary>
        /// Completes the current step (optionally with a note/media id) and advances. Completing the last step finishes the run.
        /// <paramref name="expectedStep"/> is the 0-based step the caller believes is current; -1 skips the check.
        /// The check makes duplicate "next" commands (button tap + voice) harmless.
        /// </summary>
        public CommandResult CompleteCurrent(int expectedStep, string note, string mediaId, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            var run = Run;
            if (expectedStep >= 0 && expectedStep != run.currentStep)
                return CommandResult.Fail("step_mismatch", $"Step {expectedStep + 1} is not current; the current step is {run.currentStep + 1}.");

            var rec = run.CurrentRecord;
            if (!string.IsNullOrWhiteSpace(note)) rec.notes.Add(Trim(note, MaxNoteLength));
            if (!string.IsNullOrEmpty(mediaId) && !rec.mediaIds.Contains(mediaId)) rec.mediaIds.Add(mediaId);
            rec.status = StepStatus.Done;
            rec.completedAtUtc = nowUtc;

            int previous = run.currentStep;
            int next = NextOpenStep(run, previous);
            run.updatedAtUtc = nowUtc;

            if (next < 0)
            {
                Finish(ProcedureOutcome.Completed, null, nowUtc);
                Raise(ProcedureChangeKind.Finished, origin, previous);
                return CommandResult.Success("completed");
            }

            run.currentStep = next;
            Activate(next, nowUtc);
            Raise(ProcedureChangeKind.StepChanged, origin, previous);
            return CommandResult.Success("advanced");
        }

        /// <summary>Jumps to any step (back or forward). Leaving an unfinished step forward marks it Skipped; backward resets it to Pending.</summary>
        public CommandResult GoTo(int index, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            var run = Run;
            if (index < 0 || index >= run.StepCount)
                return CommandResult.Fail("out_of_range", $"Step must be between 1 and {run.StepCount}.");
            if (index == run.currentStep) return CommandResult.Success("unchanged");

            int previous = run.currentStep;
            var prevRec = run.steps[previous];
            if (prevRec.status == StepStatus.Active)
                prevRec.status = index > previous ? StepStatus.Skipped : StepStatus.Pending;

            if (index > previous)
            {
                for (int i = previous + 1; i < index; i++)
                    if (run.steps[i].status == StepStatus.Pending) run.steps[i].status = StepStatus.Skipped;
            }

            run.currentStep = index;
            Activate(index, nowUtc);
            run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.StepChanged, origin, previous);
            return CommandResult.Success("moved");
        }

        public CommandResult Cancel(string reason, DateTime nowUtc, CommandOrigin origin)
        {
            var run = Run;
            switch (State)
            {
                case ProcedureState.Proposed when run.resumable:
                    // Discarding a resumable run still produces an auditable (abandoned) log.
                    Finish(ProcedureOutcome.Abandoned, reason, nowUtc);
                    run.state = ProcedureState.Idle;
                    Raise(ProcedureChangeKind.Discarded, origin, -1);
                    return CommandResult.Success("discarded");

                case ProcedureState.Proposed:
                    run.state = ProcedureState.Idle;
                    run.outcome = ProcedureOutcome.None;
                    run.updatedAtUtc = nowUtc;
                    Raise(ProcedureChangeKind.Discarded, origin, -1);
                    return CommandResult.Success("dismissed");

                case ProcedureState.Running:
                    int previous = run.currentStep;
                    Finish(ProcedureOutcome.Cancelled, reason, nowUtc);
                    Raise(ProcedureChangeKind.Finished, origin, previous);
                    return CommandResult.Success("cancelled");

                default:
                    return CommandResult.Fail("not_active", "No procedure is active.");
            }
        }

        public CommandResult CloseSummary(DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Summary) return CommandResult.Fail("not_summary", "No procedure log is open.");
            Run.state = ProcedureState.Idle;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.Closed, origin, -1);
            return CommandResult.Success();
        }

        // ------------------------------------------------------------------ settings & log

        public CommandResult SetTitle(string title, DateTime nowUtc, CommandOrigin origin)
        {
            if (!IsActive) return CommandResult.Fail("not_active", "No procedure is active.");
            string clean = Trim(title, ProcedurePlanParser.MaxTitleLength);
            if (string.IsNullOrWhiteSpace(clean)) return CommandResult.Fail("invalid_title", "Title cannot be empty.");
            if (clean == Run.title) return CommandResult.Success("unchanged");
            Run.title = clean;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.SettingsChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult SetScreenshotLogging(bool enabled, DateTime nowUtc, CommandOrigin origin)
        {
            if (!IsActive) return CommandResult.Fail("not_active", "No procedure is active.");
            if (Run.screenshotLogging == enabled) return CommandResult.Success("unchanged");
            Run.screenshotLogging = enabled;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.SettingsChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult AddNote(string note, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            if (string.IsNullOrWhiteSpace(note)) return CommandResult.Fail("invalid_note", "Note is empty.");
            Run.CurrentRecord.notes.Add(Trim(note, MaxNoteLength));
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.LogChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult AddSnapshot(SnapshotRecord snapshot, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            if (snapshot == null || string.IsNullOrEmpty(snapshot.mediaId)) return CommandResult.Fail("invalid_snapshot", "Snapshot is missing.");
            snapshot.stepIndex = Run.currentStep;
            Run.snapshots.Add(snapshot);
            if (snapshot.kind == "step_log" && !Run.CurrentRecord.mediaIds.Contains(snapshot.mediaId))
                Run.CurrentRecord.mediaIds.Add(snapshot.mediaId);
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.LogChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        /// <summary>Records a conversation line. Silent (no Changed event) to avoid re-rendering on every utterance.</summary>
        public void AddTranscript(string role, string text, DateTime nowUtc)
        {
            if (State != ProcedureState.Running || string.IsNullOrWhiteSpace(text)) return;
            var t = Run.transcript;
            t.Add(new TranscriptLine { role = role, text = Trim(text, 2000), atUtc = nowUtc, stepIndex = Run.currentStep });
            if (t.Count > MaxTranscriptLines) t.RemoveRange(0, t.Count - MaxTranscriptLines);
            Run.updatedAtUtc = nowUtc;
        }

        public void MarkUploadState(string state)
        {
            if (Run != null) Run.uploadState = state;
        }

        // ------------------------------------------------------------------ helpers

        private void Activate(int index, DateTime nowUtc)
        {
            var rec = Run.steps[index];
            rec.status = StepStatus.Active;
            if (rec.startedAtUtc == null) rec.startedAtUtc = nowUtc;
        }

        private void Finish(ProcedureOutcome outcome, string reason, DateTime nowUtc)
        {
            var run = Run;
            foreach (var s in run.steps)
            {
                if (outcome == ProcedureOutcome.Completed)
                {
                    // Finished: anything not done was skipped by the worker.
                    if (s.status == StepStatus.Pending || s.status == StepStatus.Active) s.status = StepStatus.Skipped;
                }
                else if (s.status == StepStatus.Active)
                {
                    // Cancelled/abandoned: the open step was not done; untouched steps stay Pending, jumped-over stay Skipped.
                    s.status = StepStatus.Pending;
                }
            }
            run.outcome = outcome;
            run.cancelReason = string.IsNullOrWhiteSpace(reason) ? null : Trim(reason, 300);
            run.endedAtUtc = nowUtc;
            run.state = ProcedureState.Summary;
            run.resumable = false;
            run.uploadState = "pending";
            run.updatedAtUtc = nowUtc;
        }

        /// <summary>
        /// First step after <paramref name="from"/> that is not Done; -1 when none remain (the run finishes).
        /// Deliberately never wraps back to steps the worker skipped: those stay Skipped in the log.
        /// </summary>
        private static int NextOpenStep(ProcedureRunLog run, int from)
        {
            for (int i = from + 1; i < run.steps.Count; i++)
                if (run.steps[i].status != StepStatus.Done) return i;
            return -1;
        }

        private void Raise(ProcedureChangeKind kind, CommandOrigin origin, int previousStep)
        {
            Changed?.Invoke(new ProcedureChange(kind, origin, previousStep, Run?.currentStep ?? -1));
        }

        private static CommandResult NotRunning() => CommandResult.Fail("not_running", "No procedure is running.");

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

        internal static string Trim(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            s = s.Trim();
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "…";
        }
    }
}
```

### S4 — AI plan parser / validator

- **Prerequisite**: S3 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedurePlanParser.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Arture.Procedures
{
    /// <summary>
    /// Converts the AI's Procedure_Propose arguments into a validated <see cref="ProcedurePlan"/>.
    /// Never throws for bad input: invalid fields are clamped or dropped and reported as warnings.
    /// </summary>
    public static class ProcedurePlanParser
    {
        public const int MaxSteps = 20;
        public const int MaxTitleLength = 70;
        public const int MaxStepTitleLength = 48;
        public const int MaxInstructionLength = 240;
        public const int MaxCautionLength = 140;

        private static readonly string[] Difficulties = { "Beginner", "Intermediate", "Advanced" };

        /// <param name="args">Tool arguments.</param>
        /// <param name="resolveComponent">Maps a model-supplied component name to the exact profile identifier, or null when unknown.</param>
        /// <param name="plan">Validated plan (null on failure).</param>
        /// <param name="error">Failure reason when the plan is unusable.</param>
        /// <param name="warnings">Non-fatal corrections the model should know about.</param>
        public static bool TryParse(JObject args, Func<string, string> resolveComponent, out ProcedurePlan plan, out string error, out List<string> warnings)
        {
            plan = null;
            error = null;
            warnings = new List<string>();
            if (args == null) { error = "Missing arguments."; return false; }

            string title = Clean(args.Value<string>("title"), MaxTitleLength);
            if (string.IsNullOrEmpty(title)) { error = "title is required."; return false; }

            if (!(args["steps"] is JArray rawSteps) || rawSteps.Count == 0) { error = "steps must be a non-empty array."; return false; }
            if (rawSteps.Count > MaxSteps) warnings.Add($"Only the first {MaxSteps} steps were kept.");

            var result = new ProcedurePlan
            {
                planId = Guid.NewGuid().ToString("N"),
                title = title,
                knowledgeSource = Clean(args.Value<string>("knowledge_source"), 80),
                difficulty = NormalizeDifficulty(args.Value<string>("difficulty")),
                machineName = Clean(args.Value<string>("machine"), 80)
            };

            for (int i = 0; i < rawSteps.Count && result.steps.Count < MaxSteps; i++)
            {
                if (!(rawSteps[i] is JObject s)) { warnings.Add($"Step {i + 1} was not an object and was dropped."); continue; }

                string stepTitle = Clean(s.Value<string>("title"), MaxStepTitleLength);
                string instruction = Clean(s.Value<string>("instruction"), MaxInstructionLength);
                if (string.IsNullOrEmpty(stepTitle) && string.IsNullOrEmpty(instruction)) { warnings.Add($"Step {i + 1} was empty and was dropped."); continue; }
                if (string.IsNullOrEmpty(stepTitle)) stepTitle = Clean(instruction, MaxStepTitleLength);
                if (string.IsNullOrEmpty(instruction)) instruction = stepTitle;

                string component = null;
                string rawComponent = s.Value<string>("component");
                if (!string.IsNullOrWhiteSpace(rawComponent))
                {
                    component = resolveComponent?.Invoke(rawComponent.Trim());
                    if (component == null) warnings.Add($"Step {result.steps.Count + 1}: component '{rawComponent}' is not on this machine; the step will not highlight a part.");
                }

                result.steps.Add(new ProcedureStepDef
                {
                    id = $"s{result.steps.Count + 1}",
                    title = stepTitle,
                    instruction = instruction,
                    component = component,
                    visual = ParseVisual(s.Value<string>("visual")),
                    caution = Clean(s.Value<string>("caution"), MaxCautionLength),
                    direction = NormalizeDirection(s.Value<string>("direction"))
                });
            }

            if (result.steps.Count == 0) { error = "No usable steps."; return false; }

            int min = ReadInt(args, "estimated_minutes_min");
            int max = ReadInt(args, "estimated_minutes_max");
            if (min <= 0 && max <= 0) { min = Math.Max(5, result.steps.Count * 5); max = Math.Max(min + 5, result.steps.Count * 9); }
            if (min <= 0) min = Math.Max(1, max / 2);
            if (max < min) max = min;
            result.estimatedMinutesMin = Math.Min(min, 24 * 60);
            result.estimatedMinutesMax = Math.Min(max, 24 * 60);

            plan = result;
            return true;
        }

        public static StepVisual ParseVisual(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "warning": return StepVisual.Warning;
                case "alert": case "danger": return StepVisual.Alert;
                case "point_arrow": case "arrow": return StepVisual.PointArrow;
                case "turn_arrow": case "rotate": return StepVisual.TurnArrow;
                default: return StepVisual.Info;
            }
        }

        public static string VisualToMessageType(StepVisual visual)
        {
            switch (visual)
            {
                case StepVisual.Warning: return "warning";
                case StepVisual.Alert: return "alert";
                case StepVisual.PointArrow: return "point_arrow";
                case StepVisual.TurnArrow: return "turn_arrow";
                default: return "info";
            }
        }

        private static string NormalizeDifficulty(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Intermediate";
            foreach (var d in Difficulties)
                if (string.Equals(d, value.Trim(), StringComparison.OrdinalIgnoreCase)) return d;
            return "Intermediate";
        }

        private static string NormalizeDirection(string value)
        {
            string v = (value ?? string.Empty).Trim().ToLowerInvariant();
            return v == "left" || v == "right" || v == "up" || v == "down" || v == "forward" ? v : null;
        }

        private static int ReadInt(JObject args, string key)
        {
            var token = args[key];
            if (token == null) return 0;
            if (token.Type == JTokenType.Integer) return Math.Max(0, (int)token);
            if (token.Type == JTokenType.Float) return Math.Max(0, (int)Math.Round((double)token));
            return int.TryParse(token.ToString(), out int v) ? Math.Max(0, v) : 0;
        }

        private static string Clean(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string s = value.Replace('\n', ' ').Replace('\r', ' ').Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "…";
        }
    }
}
```

### S5 — On-device run persistence

- **Prerequisite**: S4 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Core/ProcedureRunStore.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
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
```

### S6 — Manager: HasToolsInFlight + SessionReady event

- **Prerequisite**: S5 applied.
- **Target**: `Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs`
- **Action**: Replace block (edit P-RCM-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Procedure narration must wait for in-flight tools; consumers need a reconnect signal.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
        public bool IsResponseActive => _responseActive;
```

**replace with**

```csharp
        public bool IsResponseActive => _responseActive;

        /// <summary>True while at least one client tool call is executing (its output not sent yet).</summary>
        public bool HasToolsInFlight => _toolsInFlight > 0;

        /// <summary>Raised on the main thread each time a realtime session becomes ready (first connect and every reconnect).</summary>
        public event Action SessionReady;
```

### S7 — Manager: raise SessionReady

- **Prerequisite**: S6 applied.
- **Target**: `Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs`
- **Action**: Replace block (edit P-RCM-2). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Raise SessionReady.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
            onConnectionState?.Invoke("connected");
            if (micStreamer != null && micStreamer.enabled) micStreamer.StartStreaming();
        }
```

**replace with**

```csharp
            onConnectionState?.Invoke("connected");
            if (micStreamer != null && micStreamer.enabled) micStreamer.StartStreaming();
            try { SessionReady?.Invoke(); }
            catch (Exception ex) { Debug.LogWarning($"[OpenAI] SessionReady listener exception: {ex.Message}"); }
        }
```

### S8 — Manager: SendUserImageAsync + SendContextAsync

- **Prerequisite**: S7 applied.
- **Target**: `Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs`
- **Action**: Replace block (edit P-RCM-3). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Public, ordered ways to add an image of the user's view and app context (optionally answered).
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
        public void SetMicrophoneMuted(bool muted)
        {
```

**replace with**

```csharp
        /// <summary>
        /// Adds an image (data URL) to the conversation as a user message without requesting a response.
        /// Call it inside a tool handler to make the image available before the tool output is returned.
        /// Returns false when no session is ready.
        /// </summary>
        public async Task<bool> SendUserImageAsync(string dataUrl, bool highDetail = true)
        {
            if (string.IsNullOrWhiteSpace(dataUrl) || _ws == null || _ws.State != WebSocketState.Open || !_sessionReady) return false;
            var item = new JObject
            {
                ["type"] = "conversation.item.create",
                ["item"] = new JObject
                {
                    ["type"] = "message",
                    ["role"] = "user",
                    ["content"] = new JArray
                    {
                        new JObject
                        {
                            ["type"] = "input_image",
                            ["image_url"] = dataUrl,
                            ["detail"] = highDetail ? "high" : "low"
                        }
                    }
                }
            };
            await _ws.SendText(item.ToString(Formatting.None));
            return true;
        }

        /// <summary>
        /// Adds an app-generated context note to the conversation. With <paramref name="requestResponse"/> the model
        /// answers it (e.g. narrates the next procedure step); with <paramref name="interruptSpeech"/> current assistant
        /// speech is cancelled first. Do not call while tools are in flight (see <see cref="HasToolsInFlight"/>).
        /// Returns false when no session is ready.
        /// </summary>
        public async Task<bool> SendContextAsync(string text, bool requestResponse, bool interruptSpeech)
        {
            if (string.IsNullOrWhiteSpace(text) || _ws == null || _ws.State != WebSocketState.Open || !_sessionReady) return false;
            if (requestResponse && interruptSpeech && (_agentCurrentlySpeaking || _responseActive || _responseCreateSent))
            {
                TryCancelAssistantResponse();
                _responseActive = false;
                _responseCreateSent = false;
            }

            var item = new JObject
            {
                ["type"] = "conversation.item.create",
                ["item"] = new JObject
                {
                    ["type"] = "message",
                    ["role"] = "user",
                    ["content"] = new JArray { new JObject { ["type"] = "input_text", ["text"] = text.Trim() } }
                }
            };
            await _ws.SendText(item.ToString(Formatting.None));

            if (requestResponse)
            {
                _lastCreateSentTime = 0;
                SendResponseCreate();
            }
            return true;
        }

        public void SetMicrophoneMuted(bool muted)
        {
```

### S9 — MachineInteraction: refuse tours while a step is pinned

- **Prerequisite**: S8 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Tours would fight a procedure step for the single highlight slot.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    [Preserve]
    public JObject Machine_StartComponentTour(JObject args)
    {
        ClearAnswer();
```

**replace with**

```csharp
    [Preserve]
    public JObject Machine_StartComponentTour(JObject args)
    {
        if (pinned != null)
            return Error("A procedure step is being shown. Tours are unavailable until the procedure ends.");
        ClearAnswer();
```

### S10 — MachineInteraction: ShowAnswer clears visuals only

- **Prerequisite**: S9 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-2). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Showing a new answer must not re-apply the pinned step first (no wasted material swaps).
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
        // Clear any previous highlight and label before applying the new selection
        ClearAnswer();
```

**replace with**

```csharp
        // Clear any previous highlight and label before applying the new selection
        ClearVisuals();
```

### S11 — MachineInteraction: ShowMessage clears visuals only

- **Prerequisite**: S10 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-3). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Same as U-MI-2 for typed messages.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
        ClearAnswer();
        selectedObject = target != null ? target : gameObject;
```

**replace with**

```csharp
        ClearVisuals();
        selectedObject = target != null ? target : gameObject;
```

### S12 — MachineInteraction: user speech keeps the pinned step

- **Prerequisite**: S11 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-4). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: The worker talks constantly during a procedure; the step highlight must stay.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
    public void OnUserSpeaking(bool speaking)
    {
        if (!speaking)
            return;
```

**replace with**

```csharp
    public void OnUserSpeaking(bool speaking)
    {
        if (!speaking)
            return;

        // A pinned procedure step stays visible while the user talks; only transient answers clear.
        if (showingPinned)
            return;
```

### S13 — MachineInteraction: pinned focus API + ClearVisuals

- **Prerequisite**: S12 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-5). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Splits 'clear visuals' from 'clear transient answer and restore pinned step'; adds the pinned focus API.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    public void ClearAnswer()
    {
        tourParts = null;
```

**replace with**

```csharp
    /// <summary>Clears the transient answer/message. A pinned procedure focus (if any) is shown again.</summary>
    public void ClearAnswer()
    {
        ClearVisuals();
        if (pinned != null && !applyingPinned)
            ApplyPinned();
    }

    // ---------------------------------------------------------------- pinned focus (procedure steps)

    private sealed class PinnedFocus
    {
        public string Component;
        public string Header;
        public string Body;
        public string MessageType;
        public string Direction;
    }

    private PinnedFocus pinned;
    private bool applyingPinned;
    private bool showingPinned;

    /// <summary>True while a procedure step owns the persistent highlight.</summary>
    public bool HasPinnedFocus => pinned != null;

    /// <summary>
    /// Shows a persistent focus (procedure step): component highlight + typed card (header + body).
    /// Transient answers (Machine_ShowAnswer/ShowMessage) may cover it; it returns when they clear
    /// (auto-clear timer, ClearAnswer). User speech and the auto-clear timer never remove it.
    /// <paramref name="component"/> may be null/unknown: the card is then anchored above the whole machine.
    /// </summary>
    public JObject SetPinnedFocus(string component, string header, string body, string messageType, string direction)
    {
        pinned = new PinnedFocus
        {
            Component = string.IsNullOrWhiteSpace(component) ? null : component.Trim(),
            Header = header ?? string.Empty,
            Body = body ?? string.Empty,
            MessageType = string.IsNullOrWhiteSpace(messageType) ? "info" : messageType.Trim(),
            Direction = string.IsNullOrWhiteSpace(direction) ? "right" : direction.Trim()
        };
        return ApplyPinned();
    }

    /// <summary>Removes the pinned focus (procedure ended). Clears the visuals only if the pinned step is what is showing.</summary>
    public void ClearPinnedFocus()
    {
        if (pinned == null)
            return;
        pinned = null;
        if (showingPinned)
            ClearVisuals();
    }

    /// <summary>Maps a spoken/model-supplied component name to this machine's exact identifier, or null.</summary>
    public string ResolveComponentIdentifier(string requestedName)
    {
        if (string.IsNullOrWhiteSpace(requestedName))
            return null;
        if (profile == null)
            profile = GetComponent<MachineProfile>();
        if (profile == null || !Enum.IsDefined(typeof(MachineType), profile.MachineType))
            return null;
        try
        {
            Type enumType = MachineDefinitions.GetComponentEnumType(profile.MachineType);
            return FindMatchingComponent(requestedName, enumType, out string canonical) != null ? canonical : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private JObject ApplyPinned()
    {
        if (pinned == null)
            return Error("No pinned focus.");
        if (!isActiveAndEnabled)
            return Error("Machine interaction is disabled.");

        applyingPinned = true;
        try
        {
            string text = string.IsNullOrEmpty(pinned.Body) ? pinned.Header : pinned.Header + "\n" + pinned.Body;
            WorldSpaceUI.TryParseMessageType(pinned.MessageType, out WorldSpaceMessageType type);
            JObject result = null;

            if (pinned.Component != null)
            {
                result = Machine_ShowAnswer(new JObject { ["component"] = pinned.Component, ["answer"] = pinned.Body });
                if (activeLabel != null)
                    activeLabel.ShowMessage(type, text, pinned.Direction);
            }

            if (result == null || !result.Value<bool>("ok"))
            {
                // No component, or it cannot be highlighted: anchor the card above the whole machine.
                result = Machine_ShowMessage(new JObject
                {
                    ["type"] = pinned.MessageType,
                    ["text"] = text,
                    ["direction"] = pinned.Direction
                });
            }

            showingPinned = selectedObject != null || activeLabel != null;
            return result;
        }
        finally
        {
            applyingPinned = false;
        }
    }

    private void ClearVisuals()
    {
        tourParts = null;
        showingPinned = false;
```

### S14 — MachineInteraction: auto-clear skips the pinned step

- **Prerequisite**: S13 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-6). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: The 12 s auto-clear is for answers, not for the procedure step.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
        else if (tourParts == null && autoClearSeconds > 0f && selectedObject != null && Time.unscaledTime - lastAnswerShownUnscaledTime > autoClearSeconds)
```

**replace with**

```csharp
        else if (tourParts == null && !showingPinned && autoClearSeconds > 0f && selectedObject != null && Time.unscaledTime - lastAnswerShownUnscaledTime > autoClearSeconds)
```

### S15 — MachineInteraction: disable/destroy only restore materials

- **Prerequisite**: S14 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/MachineInteraction.cs`
- **Action**: Replace block (edit U-MI-7). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Disabling/destroying must only restore materials, never re-apply a pinned step.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    private void OnDisable()
    {
        ClearAnswer();
        UnbindConversationEvents();
    }

    private void OnDestroy()
    {
        ClearAnswer();
        UnbindConversationEvents();
    }
```

**replace with**

```csharp
    private void OnDisable()
    {
        ClearVisuals();
        UnbindConversationEvents();
    }

    private void OnDestroy()
    {
        ClearVisuals();
        UnbindConversationEvents();
    }
```

### S16 — Mic starter: instruction providers + refresh API

- **Prerequisite**: S15 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`
- **Action**: Replace block (edit U-ST-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Lets features append instructions and request a session.update without reflection hacks.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
    public static ConvoAIMicPermissionStarter Instance { get; private set; }
```

**replace with**

```csharp
    public static ConvoAIMicPermissionStarter Instance { get; private set; }

    private static readonly List<Func<string>> InstructionProviders = new List<Func<string>>();
    private static volatile bool _sessionRefreshRequested;

    /// <summary>Appends dynamic text (rules, live state) to the session instructions. Idempotent; triggers a refresh.</summary>
    public static void RegisterInstructionProvider(Func<string> provider)
    {
        if (provider == null || InstructionProviders.Contains(provider)) return;
        InstructionProviders.Add(provider);
        _sessionRefreshRequested = true;
    }

    public static void UnregisterInstructionProvider(Func<string> provider)
    {
        if (provider != null && InstructionProviders.Remove(provider)) _sessionRefreshRequested = true;
    }

    /// <summary>Resends session.update (instructions + tools) on the next frame. Bursts coalesce into one update.</summary>
    public static void RequestSessionRefresh() => _sessionRefreshRequested = true;

    private static void HandleToolsChanged() => _sessionRefreshRequested = true;

    private static string BuildProviderInstructions()
    {
        var sb = new StringBuilder();
        foreach (var provider in InstructionProviders.ToArray())
        {
            try { sb.Append(provider()); }
            catch (Exception ex) { Debug.LogWarning($"[ConvoAI] Instruction provider failed: {ex.Message}"); }
        }
        return sb.ToString();
    }
```

### S17 — Mic starter: refresh on tool registry changes

- **Prerequisite**: S16 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`
- **Action**: Replace block (edit U-ST-2). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Tools registered after connect (procedure tools) must reach the model.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    private void OnEnable()
    {
        RealtimeConversationManager.OnMicrophoneMuteChanged += HandleMuteChanged;
    }

    private void OnDisable()
    {
        RealtimeConversationManager.OnMicrophoneMuteChanged -= HandleMuteChanged;
    }
```

**replace with**

```csharp
    private void OnEnable()
    {
        RealtimeConversationManager.OnMicrophoneMuteChanged += HandleMuteChanged;
        AgentToolRegistry.ToolsChanged -= HandleToolsChanged;
        AgentToolRegistry.ToolsChanged += HandleToolsChanged;
    }

    private void OnDisable()
    {
        RealtimeConversationManager.OnMicrophoneMuteChanged -= HandleMuteChanged;
        AgentToolRegistry.ToolsChanged -= HandleToolsChanged;
    }
```

### S18 — Mic starter: coalesced session.update

- **Prerequisite**: S17 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`
- **Action**: Replace block (edit U-ST-3). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Coalesced refresh: manifest changes and feature requests share one session.update per frame.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
        if (_manifestRefreshPending && _customSessionConfigured)
        {
            _manifestRefreshPending = false;
            SendEnhancedSessionUpdate();
        }
```

**replace with**

```csharp
        if ((_manifestRefreshPending || _sessionRefreshRequested) && _customSessionConfigured)
        {
            _manifestRefreshPending = false;
            _sessionRefreshRequested = false;
            SendEnhancedSessionUpdate();
        }
```

### S19 — Mic starter: append provider instructions

- **Prerequisite**: S18 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`
- **Action**: Replace block (edit U-ST-4). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Append procedure rules + live procedure state to the instructions.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
        string voiceStr = _resolveVoiceMethod?.Invoke(_conversationManager, null) as string ?? "alloy";
```

**replace with**

```csharp
        enhancedInstructions += BuildProviderInstructions();

        string voiceStr = _resolveVoiceMethod?.Invoke(_conversationManager, null) as string ?? "alloy";
```

### S20 — Mic starter: transcription vocabulary

- **Prerequisite**: S19 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`
- **Action**: Replace block (edit U-ST-5). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Transcription vocabulary for procedure commands.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
lubrication, specs."
```

**replace with**

```csharp
lubrication, specs, procedure, next step, go back, take log and proceed, log it, start the procedure, cancel the procedure, note that, what is that, replace, remove, install, spindle, clamp, seal."
```

### S21 — Debug overlay: TopInsetPixels property

- **Prerequisite**: S20 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs`
- **Action**: Replace block (edit U-DBG-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: The mobile procedure HUD sits below the debug overlay instead of under it.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
    public static ConvoAIDebugOverlay Instance { get; private set; }
```

**replace with**

```csharp
    public static ConvoAIDebugOverlay Instance { get; private set; }

    /// <summary>Screen pixels the overlay occupies below the top of the safe area (0 when not drawn).</summary>
    public static float TopInsetPixels { get; private set; }
```

### S22 — Debug overlay: skip drawing during POV capture

- **Prerequisite**: S21 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs`
- **Action**: Replace block (edit U-DBG-2). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Never draw debug UI into a POV snapshot.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    private void OnGUI()
    {
        float scale = Mathf.Clamp(Screen.dpi > 0 ? Screen.dpi / 160f : 1.5f, 1.0f, 2.5f);
```

**replace with**

```csharp
    private void OnGUI()
    {
        if (Arture.Procedures.PovCaptureService.IsCapturing)
            return;

        float scale = Mathf.Clamp(Screen.dpi > 0 ? Screen.dpi / 160f : 1.5f, 1.0f, 2.5f);
```

### S23 — Debug overlay: publish minimized height

- **Prerequisite**: S22 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs`
- **Action**: Replace block (edit U-DBG-3). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Publish the minimized bar height.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
            Rect minRect = new Rect(x, y, totalW + 12f, btnHeight + 12f);
```

**replace with**

```csharp
            Rect minRect = new Rect(x, y, totalW + 12f, btnHeight + 12f);
            TopInsetPixels = Mathf.Max(0f, minRect.yMax - (Screen.height - safe.yMax) + 8f);
```

### S24 — Debug overlay: publish expanded height

- **Prerequisite**: S23 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs`
- **Action**: Replace block (edit U-DBG-4). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Publish the expanded panel height.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```csharp
        Rect panelRect = new Rect(x, y, width, height);
```

**replace with**

```csharp
        Rect panelRect = new Rect(x, y, width, height);
        TopInsetPixels = Mathf.Max(0f, panelRect.yMax - (Screen.height - safe.yMax) + 8f);
```

### S25 — Debug overlay: reset inset on disable/destroy

- **Prerequisite**: S24 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/ConvoAI/ConvoAIDebugOverlay.cs`
- **Action**: Replace block (edit U-DBG-5). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: No stale inset once the overlay is gone.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
    private void OnDestroy()
    {
        UnbindManager();
```

**replace with**

```csharp
    private void OnDisable()
    {
        TopInsetPixels = 0f;
    }

    private void OnDestroy()
    {
        TopInsetPixels = 0f;
        UnbindManager();
```

### S26 — POV snapshot capture

- **Prerequisite**: S25 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Services/PovCaptureService.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>A captured point-of-view frame (JPEG).</summary>
    public sealed class PovFrame
    {
        public byte[] Jpeg;
        public int Width;
        public int Height;
        public DateTime CapturedAtUtc;

        public string ToDataUrl() => "data:image/jpeg;base64," + Convert.ToBase64String(Jpeg);
    }

    /// <summary>
    /// Captures what the worker sees (camera feed + 3D highlights, without our HUD) as a downsized JPEG.
    /// Single-flight: concurrent requests share one capture. Always restores the HUD, even on failure.
    /// <para>Mobile AR / Editor: ScreenCapture with the HUD hidden for one frame.
    /// VR headsets: assign <see cref="ExternalProvider"/> (e.g. a passthrough-camera reader) to include the real world;
    /// without it the frame shows the rendered scene only.</para>
    /// </summary>
    public sealed class PovCaptureService : MonoBehaviour
    {
        public const int DefaultMaxSize = 1024;
        public const int DefaultJpegQuality = 72;
        /// <summary>Hard limit for one capture (frame wait + encode). Exceeding it yields a null frame, never a hang.</summary>
        public const float TimeoutSeconds = 4f;

        /// <summary>Optional platform capture (e.g. Meta Passthrough Camera API on Quest). Return null to fall back.</summary>
        public static Func<Task<PovFrame>> ExternalProvider;

        /// <summary>Raised with true right before the capture frame (hide overlays) and false after it (restore).</summary>
        public static event Action<bool> CaptureVisibilityChanged;

        /// <summary>True between hide and restore; IMGUI overlays check this to skip drawing.</summary>
        public static bool IsCapturing { get; private set; }

        private static PovCaptureService _instance;
        private TaskCompletionSource<PovFrame> _inFlight;

        public static PovCaptureService Ensure(GameObject host)
        {
            if (_instance != null) return _instance;
            _instance = FindAnyObjectByType<PovCaptureService>();
            if (_instance == null) _instance = host.AddComponent<PovCaptureService>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (IsCapturing) SetHidden(false);
            _inFlight?.TrySetResult(null);
        }

        /// <summary>Captures a frame. Returns null if capture is impossible (e.g. component disabled).</summary>
        public Task<PovFrame> CaptureAsync(int maxSize = DefaultMaxSize, int jpegQuality = DefaultJpegQuality)
        {
            if (_inFlight != null) return _inFlight.Task;
            if (!isActiveAndEnabled) return Task.FromResult<PovFrame>(null);

            var tcs = new TaskCompletionSource<PovFrame>();
            _inFlight = tcs;
            // A capture must never stall the caller (the procedure gate waits on it): give up after a hard timeout.
            StartCoroutine(TimeoutRoutine(tcs, TimeoutSeconds));
            if (ExternalProvider != null)
                _ = CaptureExternalAsync(tcs, maxSize, jpegQuality);
            else
                StartCoroutine(CaptureScreenRoutine(tcs, maxSize, jpegQuality));
            return tcs.Task;
        }

        private async Task CaptureExternalAsync(TaskCompletionSource<PovFrame> tcs, int maxSize, int quality)
        {
            PovFrame frame = null;
            try { frame = await ExternalProvider(); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] External POV capture failed, using screen capture: {ex.Message}"); }

            if (frame != null && frame.Jpeg != null && frame.Jpeg.Length > 0)
            {
                Complete(tcs, frame);
                return;
            }
            if (this != null && isActiveAndEnabled) StartCoroutine(CaptureScreenRoutine(tcs, maxSize, quality));
            else Complete(tcs, null);
        }

        private IEnumerator CaptureScreenRoutine(TaskCompletionSource<PovFrame> tcs, int maxSize, int quality)
        {
            SetHidden(true);
            yield return null;                       // let canvases rebuild without the HUD
            yield return new WaitForEndOfFrame();     // frame rendered without overlays

            Texture2D shot = null;
            PovFrame frame = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Screen capture failed: {ex.Message}");
            }
            finally
            {
                SetHidden(false);
            }

            if (shot != null)
            {
                try { frame = Encode(shot, maxSize, quality); }
                catch (Exception ex) { Debug.LogWarning($"[Procedure] Snapshot encoding failed: {ex.Message}"); }
                finally { Destroy(shot); }
            }

            Complete(tcs, frame);
        }

        private IEnumerator TimeoutRoutine(TaskCompletionSource<PovFrame> tcs, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!tcs.Task.IsCompleted && Time.realtimeSinceStartup < end) yield return null;
            if (tcs.Task.IsCompleted) yield break;
            Debug.LogWarning($"[Procedure] POV capture timed out after {seconds:F0} s; continuing without a snapshot.");
            if (IsCapturing) SetHidden(false);
            Complete(tcs, null);
        }

        private void Complete(TaskCompletionSource<PovFrame> tcs, PovFrame frame)
        {
            if (_inFlight == tcs) _inFlight = null;
            tcs.TrySetResult(frame);
        }

        private static void SetHidden(bool hidden)
        {
            IsCapturing = hidden;
            try { CaptureVisibilityChanged?.Invoke(hidden); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] Capture visibility listener failed: {ex.Message}"); }
        }

        /// <summary>Downsizes so the longest side is at most <paramref name="maxSize"/> and encodes JPEG.</summary>
        public static PovFrame Encode(Texture2D source, int maxSize, int quality)
        {
            int w = source.width, h = source.height;
            float scale = Mathf.Min(1f, (float)maxSize / Mathf.Max(w, h));
            int dw = Mathf.Max(1, Mathf.RoundToInt(w * scale));
            int dh = Mathf.Max(1, Mathf.RoundToInt(h * scale));

            Texture2D target = source;
            RenderTexture rt = null;
            bool owned = false;
            try
            {
                if (dw != w || dh != h)
                {
                    rt = RenderTexture.GetTemporary(dw, dh, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(source, rt);
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    target = new Texture2D(dw, dh, TextureFormat.RGB24, false);
                    owned = true;
                    target.ReadPixels(new Rect(0, 0, dw, dh), 0, 0);
                    target.Apply(false);
                    RenderTexture.active = prev;
                }

                return new PovFrame
                {
                    Jpeg = ImageConversion.EncodeToJPG(target, Mathf.Clamp(quality, 30, 95)),
                    Width = dw,
                    Height = dh,
                    CapturedAtUtc = DateTime.UtcNow
                };
            }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (owned && target != null) Destroy(target);
            }
        }
    }
}
```

### S27 — Run + snapshot uploader

- **Prerequisite**: S26 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Services/ProcedureRunUploader.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>
    /// Uploads finished procedure runs (snapshots first, then the run record) to arture-appsite:
    /// POST /api/device/procedure-media and POST /api/device/procedure-runs (x-arture-ingest-key).
    /// Retries every <see cref="RetrySeconds"/>; works fully offline (runs stay on the device until uploaded).
    /// </summary>
    public sealed class ProcedureRunUploader : MonoBehaviour
    {
        public const float RetrySeconds = 45f;

        /// <summary>(runId, uploadState) — uploadState is pending | uploaded | rejected | local_only.</summary>
        public event Action<string, string> UploadStateChanged;

        private ProcedureRunStore _store;
        private Func<OpenAIConfig> _config;
        private Func<string, ProcedureRunLog> _liveRun;
        private Action<ProcedureRunLog> _saveLive;
        private float _nextAttempt;
        private bool _busy;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public void Initialize(ProcedureRunStore store, Func<OpenAIConfig> config, Func<string, ProcedureRunLog> liveRun, Action<ProcedureRunLog> saveLive)
        {
            _store = store;
            _config = config;
            _liveRun = liveRun;
            _saveLive = saveLive;
            _nextAttempt = Time.realtimeSinceStartup + 3f;
        }

        /// <summary>Attempt uploads now (e.g. right after a run ends).</summary>
        public void Kick() => _nextAttempt = 0f;

        private void Update()
        {
            if (_store == null || _busy || Time.realtimeSinceStartup < _nextAttempt) return;
            _nextAttempt = Time.realtimeSinceStartup + RetrySeconds;
            _ = UploadPendingAsync();
        }

        private void OnDestroy()
        {
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private async Task UploadPendingAsync()
        {
            _busy = true;
            try
            {
                var cfg = _config?.Invoke();
                string baseUrl = cfg != null ? cfg.websiteApiBaseUrl?.Trim().TrimEnd('/') : null;
                string key = cfg != null ? cfg.websiteIngestKey?.Trim() : null;

                foreach (var stored in _store.PendingUploads())
                {
                    var run = _liveRun?.Invoke(stored.runId) ?? stored;
                    if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(key))
                    {
                        SetState(run, "local_only");
                        continue;
                    }

                    var headers = new List<RagHttpHeader> { new RagHttpHeader { name = "x-arture-ingest-key", value = key } };
                    string result = await UploadRunAsync(run, baseUrl, headers);
                    if (this == null) return;
                    if (result == "offline") break; // stop the pass; retry later
                    SetState(run, result);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Upload pass failed: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        }

        /// <returns>uploaded | rejected | offline</returns>
        private async Task<string> UploadRunAsync(ProcedureRunLog run, string baseUrl, List<RagHttpHeader> headers)
        {
            var ct = _cts.Token;
            foreach (var snap in run.snapshots)
            {
                if (snap.uploaded) continue;
                byte[] bytes = _store.ReadMedia(run.runId, snap.fileName);
                if (bytes == null) { snap.uploaded = true; continue; } // file lost: do not block the run

                var body = new JObject
                {
                    ["runId"] = run.runId,
                    ["mediaId"] = snap.mediaId,
                    ["stepIndex"] = snap.stepIndex,
                    ["kind"] = snap.kind,
                    ["capturedAt"] = snap.capturedAtUtc.ToString("o"),
                    ["contentType"] = "image/jpeg",
                    ["width"] = snap.width,
                    ["height"] = snap.height,
                    ["caption"] = snap.caption ?? string.Empty,
                    ["dataBase64"] = Convert.ToBase64String(bytes)
                };
                var resp = await RagHttp.SendAsync("POST", baseUrl + "/api/device/procedure-media", body.ToString(Formatting.None), headers, 60, ct);
                if (resp.Ok) { snap.uploaded = true; Persist(run); continue; }
                if (resp.PermanentFailure)
                {
                    Debug.LogWarning($"[Procedure] Snapshot {snap.mediaId} rejected: {resp.Error}");
                    snap.uploaded = true; // never retry a payload the server refuses
                    Persist(run);
                    continue;
                }
                return "offline";
            }

            string json = JsonConvert.SerializeObject(new { run }, new JsonSerializerSettings { DateTimeZoneHandling = DateTimeZoneHandling.Utc });
            var runResp = await RagHttp.SendAsync("POST", baseUrl + "/api/device/procedure-runs", json, headers, 30, ct);
            if (runResp.Ok) return "uploaded";
            if (runResp.PermanentFailure)
            {
                Debug.LogWarning($"[Procedure] Run {run.runId} rejected: {runResp.Error}");
                return "rejected";
            }
            return "offline";
        }

        private void SetState(ProcedureRunLog run, string state)
        {
            if (run.uploadState == state) return;
            run.uploadState = state;
            Persist(run);
            UploadStateChanged?.Invoke(run.runId, state);
        }

        private void Persist(ProcedureRunLog run)
        {
            if (_liveRun?.Invoke(run.runId) == run) _saveLive?.Invoke(run);
            else _store.Save(run);
        }
    }
}
```

### S28 — AI rules, state block, tool schemas

- **Prerequisite**: S27 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Runtime/ProcedurePrompt.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System.Text;
using Newtonsoft.Json.Linq;

namespace Arture.Procedures
{
    /// <summary>Instruction text and tool schemas that teach the realtime model the procedure workflow.</summary>
    public static class ProcedurePrompt
    {
        public const string ToolPropose = "Procedure_Propose";
        public const string ToolStart = "Procedure_Start";
        public const string ToolCompleteStep = "Procedure_CompleteStep";
        public const string ToolGoToStep = "Procedure_GoToStep";
        public const string ToolCancel = "Procedure_Cancel";
        public const string ToolAddNote = "Procedure_AddNote";
        public const string ToolGetState = "Procedure_GetState";
        public const string ToolSetTitle = "Procedure_SetTitle";
        public const string ToolCapture = "capture_pov_snapshot";

        public const string Rules =
            "\nPROCEDURE MODE RULES:" +
            "\nP1. When the user asks how to replace, change, remove, install, disassemble, service or perform any multi-step task on the machine, do NOT read the steps aloud. First call search_knowledge_base for that procedure and Machine_GetComponents, then call Procedure_Propose with 3-15 short steps grounded in the retrieved manual (step title max 6 words, one-sentence instruction, exact component identifiers, caution only when the manual gives one, visual 'warning' or 'alert' for safety steps). Then say one short sentence: the plan is ready to review and they can tap Start or say start." +
            "\nP2. If Procedure_Propose fails with procedure_active, tell the user the current procedure must be finished or cancelled first. Never start a second procedure." +
            "\nP3. While the pre-start card is open: 'start', 'begin', 'go', 'let's do it' -> Procedure_Start. 'cancel', 'never mind' -> Procedure_Cancel. 'rename it to X' -> Procedure_SetTitle." +
            "\nP4. While a procedure runs: 'done', 'next', 'take log and proceed', 'log it', 'move on', 'finished this step' -> Procedure_CompleteStep with the CURRENT step number and capture_log true unless the user says no photo/no log. 'go back', 'previous' -> Procedure_GoToStep with current minus one. 'go to step N', 'skip to X' -> Procedure_GoToStep. After the tool returns, guide the returned step in one or two short sentences using its instruction and caution. Do not call Machine_ShowAnswer to show the step; the procedure already highlights it." +
            "\nP5. Questions during a procedure are answered normally (Machine_ShowAnswer is fine; the step highlight comes back automatically). Use the procedure, its completed steps, notes and the whole conversation for diagnosis. Never advance, skip or cancel unless the user asks." +
            "\nP6. VISION: whenever answering needs to see what the user sees ('what is that', 'is this right', 'look at this', 'this black thing', 'which one here', 'does this look worn', any reference to something in view) call capture_pov_snapshot first, then answer from the image. Do not ask the user for permission to look." +
            "\nP7. 'cancel/stop/abort the procedure' -> ask one short confirmation, then Procedure_Cancel only after the user confirms." +
            "\nP8. 'note that ...', 'log that ...', 'remember ...' during a procedure -> Procedure_AddNote. Outside a procedure use save_field_note." +
            "\nP9. When Procedure_CompleteStep returns status completed, the end-of-procedure log is shown automatically; congratulate briefly and mention anything that was skipped.";

        /// <summary>Live state appended to the session instructions; empty when idle.</summary>
        public static string BuildStateBlock(ProcedureRunLog run)
        {
            if (run == null) return string.Empty;
            var sb = new StringBuilder();
            switch (run.state)
            {
                case ProcedureState.Proposed:
                    sb.Append("\nPROCEDURE AWAITING START: '").Append(run.title).Append("' (").Append(run.StepCount).Append(" steps")
                      .Append(run.resumable ? $", interrupted at step {run.currentStep + 1} and offered for resume" : string.Empty).Append(").");
                    break;
                case ProcedureState.Running:
                    var def = run.CurrentDef;
                    sb.Append("\nACTIVE PROCEDURE: '").Append(run.title).Append("' — step ").Append(run.currentStep + 1).Append(" of ").Append(run.StepCount)
                      .Append(": ").Append(def?.title).Append(def?.component != null ? $" (component {def.component})" : string.Empty)
                      .Append(" — ").Append(def?.instruction);
                    if (!string.IsNullOrEmpty(def?.caution)) sb.Append(" CAUTION: ").Append(def.caution);
                    sb.Append(" Snapshot logging is ").Append(run.screenshotLogging ? "ON" : "OFF").Append('.');
                    sb.Append(" Done: ").Append(run.CountSteps(StepStatus.Done)).Append(", skipped: ").Append(run.CountSteps(StepStatus.Skipped)).Append('.');
                    break;
                case ProcedureState.Summary:
                    sb.Append("\nPROCEDURE LOG OPEN: '").Append(run.title).Append("' ended (").Append(run.outcome).Append(").");
                    break;
            }
            return sb.ToString();
        }

        /// <summary>Compact recap sent after a reconnect so cross-step diagnosis survives a new realtime session.</summary>
        public static string BuildRecap(ProcedureRunLog run, int maxTranscriptLines = 12)
        {
            var sb = new StringBuilder();
            sb.Append("[Procedure recap after reconnect] '").Append(run.title).Append("', state ").Append(run.state)
              .Append(", current step ").Append(run.currentStep + 1).Append('/').Append(run.StepCount).Append('.');
            for (int i = 0; i < run.StepCount; i++)
            {
                var rec = run.steps[i];
                sb.Append("\n").Append(i + 1).Append(". ").Append(run.plan.steps[i].title).Append(" [").Append(rec.status).Append(']');
                if (rec.notes.Count > 0) sb.Append(" notes: ").Append(string.Join("; ", rec.notes));
            }
            int start = System.Math.Max(0, run.transcript.Count - maxTranscriptLines);
            if (run.transcript.Count > 0) sb.Append("\nRecent conversation:");
            for (int i = start; i < run.transcript.Count; i++)
                sb.Append("\n").Append(run.transcript[i].role).Append(" (step ").Append(run.transcript[i].stepIndex + 1).Append("): ").Append(run.transcript[i].text);
            return sb.ToString();
        }

        public static string BuildStepNarrationRequest(ProcedureRunLog run, bool started, bool resumed)
        {
            var def = run.CurrentDef;
            string lead = resumed ? "The technician resumed the procedure"
                        : started ? "The technician started the procedure"
                        : "The technician moved to a different step using the on-screen controls";
            return $"[Procedure] {lead}. Now on step {run.currentStep + 1} of {run.StepCount}: {def?.title} — {def?.instruction}" +
                   (string.IsNullOrEmpty(def?.caution) ? string.Empty : $" Caution: {def.caution}") +
                   " Guide them through this step in one or two short spoken sentences. Do not call any procedure tool.";
        }

        // ------------------------------------------------------------------ tool specs

        public static JObject Spec(string name, string description, JObject properties = null, params string[] required)
        {
            return new JObject
            {
                ["type"] = "function",
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = properties ?? new JObject(),
                    ["required"] = new JArray(required),
                    ["additionalProperties"] = false
                }
            };
        }

        public static JObject ProposeSpec()
        {
            var step = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["title"] = Str("Short step title, max 6 words, imperative (e.g. 'Loosen spindle clamp')."),
                    ["instruction"] = Str("One concise sentence describing exactly what to do."),
                    ["component"] = Str("Optional exact component identifier from Machine_GetComponents to highlight."),
                    ["visual"] = new JObject { ["type"] = "string", ["enum"] = new JArray("info", "warning", "alert", "point_arrow", "turn_arrow"), ["description"] = "Card style; warning/alert for safety-critical steps." },
                    ["caution"] = Str("Optional short safety caution from the manual."),
                    ["direction"] = new JObject { ["type"] = "string", ["enum"] = new JArray("left", "right", "up", "down", "forward"), ["description"] = "Arrow direction for point_arrow/turn_arrow." }
                },
                ["required"] = new JArray("title", "instruction"),
                ["additionalProperties"] = false
            };
            var props = new JObject
            {
                ["title"] = Str("Operation title shown to the worker, e.g. 'Replace mechanical seal'."),
                ["machine"] = Str("Machine name."),
                ["knowledge_source"] = Str("Source document of the steps, e.g. 'OEM Service Manual §4.2'. Empty when not from a manual."),
                ["difficulty"] = new JObject { ["type"] = "string", ["enum"] = new JArray("Beginner", "Intermediate", "Advanced") },
                ["estimated_minutes_min"] = new JObject { ["type"] = "integer", ["description"] = "Lower estimate in minutes." },
                ["estimated_minutes_max"] = new JObject { ["type"] = "integer", ["description"] = "Upper estimate in minutes." },
                ["steps"] = new JObject { ["type"] = "array", ["items"] = step, ["description"] = "3-15 ordered steps." }
            };
            return Spec(ToolPropose,
                "Opens the pre-start card for a multi-step procedure (replace/change/remove/install/service). The worker reviews it and starts it. Fails with procedure_active when one is already open.",
                props, "title", "steps");
        }

        public static JObject[] AllSpecs()
        {
            return new[]
            {
                ProposeSpec(),
                Spec(ToolStart, "Starts the procedure shown on the pre-start card (or resumes an interrupted one)."),
                Spec(ToolCompleteStep, "Completes the current step ('take log and proceed'), optionally logging a snapshot, and advances to the next step. Returns the new current step or status completed.",
                    new JObject
                    {
                        ["step"] = new JObject { ["type"] = "integer", ["description"] = "The current step number (1-based) being completed." },
                        ["capture_log"] = new JObject { ["type"] = "boolean", ["description"] = "Capture a snapshot for the log (ignored when snapshot logging is off). Default true." },
                        ["note"] = Str("Optional observation to log with this step.")
                    }, "step"),
                Spec(ToolGoToStep, "Moves to any step: back, forward or jump. Use for 'go back', 'previous', 'go to step N', 'skip'.",
                    new JObject { ["step"] = new JObject { ["type"] = "integer", ["description"] = "Target step number (1-based)." } }, "step"),
                Spec(ToolCancel, "Cancels the procedure (or dismisses the pre-start card). Only after the user confirmed.",
                    new JObject { ["reason"] = Str("Short reason in the user's words.") }),
                Spec(ToolAddNote, "Adds an observation to the current procedure step's log.",
                    new JObject { ["note"] = Str("The observation in plain words.") }, "note"),
                Spec(ToolGetState, "Returns the procedure state, all steps with status, notes and logging setting."),
                Spec(ToolSetTitle, "Renames the procedure (pre-start card or running).",
                    new JObject { ["title"] = Str("New title.") }, "title"),
                Spec(ToolCapture, "Captures what the user currently sees and attaches it to the conversation so you can look at it. Call before answering any question about something in view.",
                    new JObject { ["question"] = Str("What the user wants to know about the view.") })
            };
        }

        private static JObject Str(string description) => new JObject { ["type"] = "string", ["description"] = description };
    }
}
```

### S29 — Procedure controller + bootstrap

- **Prerequisite**: S28 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Runtime/ProcedureController.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Arture.Procedures
{
    public enum ToastKind { Capturing, Logged, Info, Error }

    public sealed class ActivityItem
    {
        public string Text;
        public bool InProgress;
        public float Time;
    }

    public struct VoiceState
    {
        public bool UserSpeaking;
        public bool AgentSpeaking;
        public bool Thinking;
        public bool Connected;
        public bool MicMuted;
        public float MicLevel; // 0..1
    }

    /// <summary>
    /// Owns the single procedure run. Every mutation (UI button or AI tool) goes through one async gate,
    /// so commands apply strictly in order and a duplicate "next" (tap + voice) cannot double-advance.
    /// Responsibilities: AI tools, persistence, step highlight (pinned focus), narration, reconnect recap,
    /// transcript capture, activity feed, POV capture and upload kick-off. Views only read state and call commands.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ProcedureController : MonoBehaviour
    {
        public const string KnowledgeSourceId = "procedures";
        private const string LoggingPrefKey = "arture.procedure.screenshotLogging";
        private const float NarrationDelay = 0.6f;
        private const float NarrationMaxWait = 10f;

        public static ProcedureController Instance { get; private set; }

        [Tooltip("Auto = spatial panels when an XR head-mounted display is running, mobile HUD otherwise.")]
        [SerializeField] private ProcedureLayoutMode layoutMode = ProcedureLayoutMode.Auto;

        public ProcedureSession Session { get; } = new ProcedureSession();
        public ProcedureRunLog Run => Session.Run;
        public ProcedureRunStore Store => _store;
        public bool IsBusy => _busyDepth > 0;
        public ProcedureLayoutMode LayoutMode => layoutMode;

        /// <summary>Raised after the change was persisted and the step focus updated.</summary>
        public event Action<ProcedureChange> Changed;
        public event Action<bool> BusyChanged;
        public event Action<ActivityItem> ActivityAdded;
        public event Action<ToastKind, string> ToastRequested;
        public event Action<string, string> UploadStateChanged;

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly List<ActivityItem> _activity = new List<ActivityItem>();
        private ProcedureRunStore _store;
        private PovCaptureService _capture;
        private ProcedureRunUploader _uploader;
        private RealtimeConversationManager _manager;
        private RagConversationBridge _rag;
        private ProcedureHud _hud;
        private int _busyDepth;
        private bool _userSpeaking;
        private bool _wasSessionReady;
        private bool _lastStartWasResume;
        private string _pendingNarration;
        private float _narrationDueAt;
        private float _narrationExpiresAt;
        private string _appliedFocusKey;
        private float _nextFocusCheckAt;
        private bool _transcriptDirty;
        private float _nextTranscriptSaveAt;

        public IReadOnlyList<ActivityItem> Activity => _activity;

        // ================================================================== lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _store = new ProcedureRunStore(Path.Combine(Application.persistentDataPath, "procedure_runs"));
            _capture = PovCaptureService.Ensure(gameObject);
            _uploader = gameObject.GetComponent<ProcedureRunUploader>();
            if (_uploader == null) _uploader = gameObject.AddComponent<ProcedureRunUploader>(); // no '??': Unity fake-null
            _uploader.Initialize(_store, ResolveConfig, id => Run != null && Run.runId == id ? Run : null, SaveRun);
            _uploader.UploadStateChanged += (id, state) => UploadStateChanged?.Invoke(id, state);
            Session.Changed += OnSessionChanged;

            RegisterTools();
            ConvoAIMicPermissionStarter.RegisterInstructionProvider(BuildInstructionBlock);
            _hud = ProcedureHud.Create(this);
        }

        private void Start()
        {
            BindConversation();
            var now = DateTime.UtcNow;
            _store.Housekeep(now);
            var resumable = _store.FindResumable(now);
            if (resumable != null) Session.OfferResume(resumable, now);
            _uploader.Kick();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            Session.Changed -= OnSessionChanged;
            ConvoAIMicPermissionStarter.UnregisterInstructionProvider(BuildInstructionBlock);
            foreach (var spec in ProcedurePrompt.AllSpecs()) AgentToolRegistry.Unregister(spec.Value<string>("name"));
            UnbindConversation();
            if (Run != null && Session.IsActive) SaveRun(Run);
            ClearFocus();
            if (_hud != null) Destroy(_hud.gameObject);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Run != null) SaveRun(Run);
        }

        public void SetLayoutMode(ProcedureLayoutMode mode)
        {
            layoutMode = mode;
            if (_hud != null) _hud.Rebuild();
        }

        private void Update()
        {
            if (_manager == null) BindConversation();
            PumpNarration();
            DetectReconnect();

            if (Session.State == ProcedureState.Running && Time.unscaledTime >= _nextFocusCheckAt)
            {
                _nextFocusCheckAt = Time.unscaledTime + 1f;
                ApplyStepFocus(false); // picks up a machine placed (or re-placed) after the step began
            }

            if (_transcriptDirty && Time.unscaledTime >= _nextTranscriptSaveAt)
            {
                _transcriptDirty = false;
                _nextTranscriptSaveAt = Time.unscaledTime + 5f;
                if (Run != null) SaveRun(Run);
            }
        }

        // ================================================================== public commands (UI + tools)

        public Task<JObject> ProposeAsync(JObject args) => Exclusive(() =>
        {
            CancelNarration();
            var machine = ResolveMachine();
            if (!ProcedurePlanParser.TryParse(args, n => machine != null ? machine.ResolveComponentIdentifier(n) : null, out var plan, out var error, out var warnings))
                return Fail("invalid_plan", error);

            var profile = machine != null ? machine.GetComponent<MachineProfile>() : null;
            if (string.IsNullOrEmpty(plan.machineName)) plan.machineName = profile != null ? profile.Name : string.Empty;
            plan.assetCode = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID : ResolveConfig()?.assetCode;

            var result = Session.Propose(plan, BuildOperator(), PlayerPrefs.GetInt(LoggingPrefKey, 1) == 1, DateTime.UtcNow, CommandOrigin.Voice);
            if (!result.Ok) return FailWithState(result);

            var json = Ok("awaiting_start");
            json["title"] = plan.title;
            json["steps"] = plan.steps.Count;
            json["estimate"] = EstimateText(plan);
            if (warnings.Count > 0) json["warnings"] = new JArray(warnings);
            return json;
        });

        public Task<JObject> StartAsync(CommandOrigin origin) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            _lastStartWasResume = Run != null && Run.resumable;
            var r = Session.Start(DateTime.UtcNow, origin);
            return r.Ok ? StepPayload(r.Code) : FailWithState(r);
        });

        /// <param name="stepOneBased">Step the caller believes is current (1-based); 0 = whatever is current.</param>
        public Task<JObject> CompleteStepAsync(CommandOrigin origin, int stepOneBased, bool captureLog, string note) => ExclusiveAsync(async () =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            if (Session.State != ProcedureState.Running) return FailWithState(CommandResult.Fail("not_running", "No procedure is running."));

            int expected = stepOneBased > 0 ? stepOneBased - 1 : Run.currentStep;
            if (expected != Run.currentStep)
                return FailWithState(CommandResult.Fail("step_mismatch", $"Step {stepOneBased} is not current; nothing changed."));

            string mediaId = null;
            if (captureLog && Run.screenshotLogging)
            {
                var snap = await CaptureSnapshotAsync("step_log", Run.CurrentDef?.title);
                mediaId = snap?.mediaId;
                if (Session.State != ProcedureState.Running || Run.currentStep != expected)
                    return FailWithState(CommandResult.Fail("state_changed", "The procedure changed while the snapshot was taken."));
            }

            var r = Session.CompleteCurrent(expected, note, mediaId, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            ToastRequested?.Invoke(ToastKind.Logged, mediaId != null ? $"Step {expected + 1} logged with snapshot" : $"Step {expected + 1} done");
            return r.Code == "completed" ? SummaryPayload() : StepPayload(r.Code);
        });

        public Task<JObject> GoToStepAsync(CommandOrigin origin, int stepOneBased) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            var r = Session.GoTo(stepOneBased - 1, DateTime.UtcNow, origin);
            return r.Ok ? StepPayload(r.Code) : FailWithState(r);
        });

        public Task<JObject> CancelAsync(CommandOrigin origin, string reason) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            var r = Session.Cancel(reason, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            return r.Code == "cancelled" ? SummaryPayload() : Ok(r.Code);
        });

        public Task<JObject> AddNoteAsync(CommandOrigin origin, string note) => Exclusive(() =>
        {
            var r = Session.AddNote(note, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            ToastRequested?.Invoke(ToastKind.Logged, "Note added to step " + (Run.currentStep + 1));
            PushActivity("Note saved", false);
            return Ok("noted");
        });

        public Task<JObject> SetTitleAsync(CommandOrigin origin, string title) => Exclusive(() =>
        {
            var r = Session.SetTitle(title, DateTime.UtcNow, origin);
            return r.Ok ? Ok(r.Code) : FailWithState(r);
        });

        public Task<JObject> SetScreenshotLoggingAsync(CommandOrigin origin, bool enabled) => Exclusive(() =>
        {
            var r = Session.SetScreenshotLogging(enabled, DateTime.UtcNow, origin);
            if (r.Ok) PlayerPrefs.SetInt(LoggingPrefKey, enabled ? 1 : 0);
            return r.Ok ? Ok(r.Code) : FailWithState(r);
        });

        public Task<JObject> CloseSummaryAsync(CommandOrigin origin) => Exclusive(() =>
        {
            var r = Session.CloseSummary(DateTime.UtcNow, origin);
            return r.Ok ? Ok("closed") : FailWithState(r);
        });

        /// <summary>Tool: capture the worker's view and attach it to the conversation (also logged when a run with logging is active).</summary>
        public Task<JObject> CaptureForQueryAsync(string question) => ExclusiveAsync(async () =>
        {
            PushActivity("Capturing POV snapshot…", true);
            bool logIt = Session.State == ProcedureState.Running && Run.screenshotLogging;
            SnapshotResult snap = logIt ? await CaptureSnapshotAsync("query", question) : null;
            PovFrame frame = snap != null ? snap.frame : await CaptureFrameAsync("Capturing POV snapshot for AI");
            if (frame == null)
            {
                PushActivity("Snapshot failed", false);
                return Fail("camera_unavailable", "The view could not be captured. Answer without the image and say so.");
            }

            bool attached = _manager != null && await _manager.SendUserImageAsync(frame.ToDataUrl(), true);
            PushActivity(attached ? "Snapshot sent to AI" : "Snapshot not sent", false);
            var json = Ok(attached ? "attached" : "not_attached");
            json["attached"] = attached;
            json["logged"] = snap != null;
            json["note"] = attached
                ? "The user's current view is attached as the latest image. Answer the question from it."
                : "The image could not be sent (not connected). Answer without it and say so.";
            return json;
        });

        public JObject GetStateJson()
        {
            var run = Run;
            var json = new JObject { ["ok"] = true, ["state"] = Session.State.ToString() };
            if (run == null || Session.State == ProcedureState.Idle) return json;
            json["title"] = run.title;
            json["step"] = run.currentStep + 1;
            json["total"] = run.StepCount;
            json["snapshot_logging"] = run.screenshotLogging;
            json["outcome"] = run.outcome.ToString();
            var steps = new JArray();
            for (int i = 0; i < run.StepCount; i++)
            {
                var def = run.plan.steps[i];
                var rec = run.steps[i];
                steps.Add(new JObject
                {
                    ["step"] = i + 1,
                    ["title"] = def.title,
                    ["component"] = def.component,
                    ["status"] = rec.status.ToString(),
                    ["notes"] = new JArray(rec.notes)
                });
            }
            json["steps"] = steps;
            return json;
        }

        public VoiceState GetVoiceState()
        {
            var starter = ConvoAIMicPermissionStarter.Instance;
            return new VoiceState
            {
                Connected = _manager != null && _manager.IsSessionReady,
                AgentSpeaking = _manager != null && _manager.IsAgentSpeaking,
                Thinking = _manager != null && (_manager.IsResponseActive || _manager.HasToolsInFlight) && !_manager.IsAgentSpeaking,
                UserSpeaking = _userSpeaking || (starter != null && starter.IsListening),
                MicMuted = starter != null && starter.IsMicMuted,
                MicLevel = starter != null ? Mathf.Clamp01(starter.CurrentMicRms * 18f) : 0f
            };
        }

        /// <summary>Elapsed run time (excludes nothing; wall clock since start).</summary>
        public TimeSpan Elapsed
        {
            get
            {
                var run = Run;
                if (run?.startedAtUtc == null) return TimeSpan.Zero;
                var end = run.endedAtUtc ?? DateTime.UtcNow;
                return end - run.startedAtUtc.Value;
            }
        }

        public static string EstimateText(ProcedurePlan plan)
        {
            if (plan == null) return string.Empty;
            return plan.estimatedMinutesMin == plan.estimatedMinutesMax
                ? $"{plan.estimatedMinutesMin} min"
                : $"{plan.estimatedMinutesMin}–{plan.estimatedMinutesMax} min";
        }

        // ================================================================== state change pipeline

        private void OnSessionChanged(ProcedureChange change)
        {
            var run = Run;
            if (change.Kind == ProcedureChangeKind.Discarded && run != null && run.startedAtUtc == null) _store.Delete(run.runId);
            else if (run != null) SaveRun(run);

            switch (Session.State)
            {
                case ProcedureState.Running: ApplyStepFocus(change.Kind == ProcedureChangeKind.Started || change.Kind == ProcedureChangeKind.StepChanged); break;
                default: ClearFocus(); break;
            }

            if (change.Kind != ProcedureChangeKind.LogChanged) ConvoAIMicPermissionStarter.RequestSessionRefresh();

            switch (change.Kind)
            {
                case ProcedureChangeKind.Proposed:
                    PushActivity(run.resumable ? "Interrupted procedure found" : "Procedure loaded", false);
                    break;
                case ProcedureChangeKind.Started:
                    PushActivity(_lastStartWasResume ? "Procedure resumed" : "Procedure started", false);
                    if (change.Origin == CommandOrigin.Ui) ScheduleNarration(ProcedurePrompt.BuildStepNarrationRequest(run, true, _lastStartWasResume));
                    break;
                case ProcedureChangeKind.StepChanged:
                    if (change.Origin == CommandOrigin.Ui) ScheduleNarration(ProcedurePrompt.BuildStepNarrationRequest(run, false, false));
                    break;
                case ProcedureChangeKind.Finished:
                    PushActivity(run.outcome == ProcedureOutcome.Completed ? "Procedure completed" : "Procedure ended", false);
                    WriteKnowledgeRecord(run);
                    _uploader.Kick();
                    if (change.Origin == CommandOrigin.Ui)
                        ScheduleNarration($"[Procedure] The technician {(run.outcome == ProcedureOutcome.Completed ? "completed" : "ended")} '{run.title}' using the on-screen controls ({run.CountSteps(StepStatus.Done)} of {run.StepCount} steps done). Acknowledge in one short sentence. Do not call any procedure tool.");
                    break;
                case ProcedureChangeKind.Discarded:
                    if (run.outcome == ProcedureOutcome.Abandoned) { WriteKnowledgeRecord(run); _uploader.Kick(); }
                    if (change.Origin == CommandOrigin.Ui)
                        SendSilentContext($"[Procedure] The technician dismissed '{run.title}' without starting it.");
                    break;
            }

            Changed?.Invoke(change);
        }

        private void SaveRun(ProcedureRunLog run)
        {
            try { _store.Save(run); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] Could not save run: {ex.Message}"); }
        }

        // ================================================================== step focus

        private void ApplyStepFocus(bool force)
        {
            var run = Run;
            var def = run?.CurrentDef;
            if (def == null) return;
            string key = run.runId + ":" + run.currentStep;
            if (!force && key == _appliedFocusKey) return;

            var machine = ResolveMachine();
            if (machine == null) { _appliedFocusKey = null; return; }

            string header = $"Step {run.currentStep + 1}/{run.StepCount} · {def.title}";
            string body = string.IsNullOrEmpty(def.caution) ? def.instruction : $"{def.instruction}\n<b>Caution:</b> {def.caution}";
            var result = machine.SetPinnedFocus(def.component, header, body, ProcedurePlanParser.VisualToMessageType(def.visual), def.direction);
            _appliedFocusKey = key;
            if (!string.IsNullOrEmpty(def.component))
                PushActivity($"Highlighting {Humanize(def.component)}", result != null && !result.Value<bool>("ok"));
        }

        private void ClearFocus()
        {
            _appliedFocusKey = null;
            var machine = ResolveMachine();
            if (machine != null) machine.ClearPinnedFocus();
        }

        // ================================================================== capture

        private sealed class SnapshotResult
        {
            public string mediaId;
            public PovFrame frame;
        }

        private async Task<PovFrame> CaptureFrameAsync(string toast)
        {
            SetBusy(true);
            ToastRequested?.Invoke(ToastKind.Capturing, toast);
            try { return await _capture.CaptureAsync(); }
            finally { SetBusy(false); }
        }

        private async Task<SnapshotResult> CaptureSnapshotAsync(string kind, string caption)
        {
            var frame = await CaptureFrameAsync(kind == "query" ? "Capturing POV snapshot for AI" : "Logging step snapshot");
            if (frame == null || Run == null)
            {
                ToastRequested?.Invoke(ToastKind.Error, "Snapshot unavailable");
                return null;
            }

            string mediaId = Guid.NewGuid().ToString("N");
            string runId = Run.runId;
            string fileName = mediaId + ".jpg";
            try
            {
                await Task.Run(() => _store.SaveMedia(runId, fileName, frame.Jpeg));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Could not store snapshot: {ex.Message}");
                ToastRequested?.Invoke(ToastKind.Error, "Snapshot could not be saved");
                return new SnapshotResult { frame = frame };
            }

            var record = new SnapshotRecord
            {
                mediaId = mediaId,
                kind = kind,
                capturedAtUtc = frame.CapturedAtUtc,
                fileName = fileName,
                width = frame.Width,
                height = frame.Height,
                caption = caption
            };
            var r = Session.AddSnapshot(record, DateTime.UtcNow, CommandOrigin.System);
            return new SnapshotResult { mediaId = r.Ok ? mediaId : null, frame = frame };
        }

        private void SetBusy(bool busy)
        {
            bool before = _busyDepth > 0;
            _busyDepth = Mathf.Max(0, _busyDepth + (busy ? 1 : -1));
            bool after = _busyDepth > 0;
            if (before != after) BusyChanged?.Invoke(after);
        }

        // ================================================================== narration & context

        private void ScheduleNarration(string text)
        {
            _pendingNarration = text; // newest wins: rapid taps narrate only the final step
            _narrationDueAt = Time.unscaledTime + NarrationDelay;
            _narrationExpiresAt = Time.unscaledTime + NarrationMaxWait;
        }

        private void CancelNarration() => _pendingNarration = null;

        private void PumpNarration()
        {
            if (_pendingNarration == null) return;
            if (Time.unscaledTime > _narrationExpiresAt) { _pendingNarration = null; return; }
            if (Time.unscaledTime < _narrationDueAt || _manager == null || !_manager.IsSessionReady || _manager.HasToolsInFlight) return;
            string text = _pendingNarration;
            _pendingNarration = null;
            _ = _manager.SendContextAsync(text, true, true);
        }

        private void SendSilentContext(string text)
        {
            if (_manager != null && _manager.IsSessionReady) _ = _manager.SendContextAsync(text, false, false);
        }

        private void DetectReconnect()
        {
            bool ready = _manager != null && _manager.IsSessionReady;
            if (ready && !_wasSessionReady && Run != null && Session.IsActive && Run.startedAtUtc != null)
                SendSilentContext(ProcedurePrompt.BuildRecap(Run));
            _wasSessionReady = ready;
        }

        private string BuildInstructionBlock()
        {
            return ProcedurePrompt.Rules + ProcedurePrompt.BuildStateBlock(Session.State == ProcedureState.Idle ? null : Run);
        }

        // ================================================================== conversation wiring

        private void BindConversation()
        {
            if (_manager != null) return;
            _manager = FindAnyObjectByType<RealtimeConversationManager>();
            if (_manager == null) return;
            _manager.onUserTranscript.AddListener(OnUserTranscript);
            _manager.onUserSpeaking.AddListener(OnUserSpeaking);
            _manager.AgentItemFinished += OnAgentItemFinished;
            _manager.ToolCallCompleted += OnToolCallCompleted;

            _rag = FindAnyObjectByType<RagConversationBridge>();
            if (_rag != null) _rag.onRagQueryStarted.AddListener(OnRagQueryStarted);
        }

        private void UnbindConversation()
        {
            if (_manager != null)
            {
                _manager.onUserTranscript.RemoveListener(OnUserTranscript);
                _manager.onUserSpeaking.RemoveListener(OnUserSpeaking);
                _manager.AgentItemFinished -= OnAgentItemFinished;
                _manager.ToolCallCompleted -= OnToolCallCompleted;
            }
            if (_rag != null) _rag.onRagQueryStarted.RemoveListener(OnRagQueryStarted);
            _manager = null;
            _rag = null;
        }

        private void OnUserSpeaking(bool speaking) => _userSpeaking = speaking;

        private void OnUserTranscript(string text)
        {
            Session.AddTranscript("user", text, DateTime.UtcNow);
            _transcriptDirty = Session.State == ProcedureState.Running;
        }

        private void OnAgentItemFinished(string itemId, string text, bool incomplete)
        {
            Session.AddTranscript("assistant", incomplete ? text + " [interrupted]" : text, DateTime.UtcNow);
            _transcriptDirty = Session.State == ProcedureState.Running;
        }

        private void OnRagQueryStarted(string query) => PushActivity("Searching manual…", true);

        private void OnToolCallCompleted(string callId, string toolName, string argsJson, string resultJson)
        {
            string label;
            switch (toolName)
            {
                case "search_knowledge_base": label = "Manual consulted"; break;
                case "Machine_GetComponents": label = "Machine identified"; break;
                case "Machine_ShowAnswer": label = "Answer shown on machine"; break;
                case "Machine_ShowMessage": label = "Card shown"; break;
                case "save_field_note": label = "Note saved"; break;
                default: return; // procedure tools report their own activity
            }
            PushActivity(label, false);
        }

        public void PushActivity(string text, bool inProgress)
        {
            // An in-progress item is replaced by the next item instead of stacking.
            if (_activity.Count > 0 && _activity[_activity.Count - 1].InProgress) _activity.RemoveAt(_activity.Count - 1);
            var item = new ActivityItem { Text = text, InProgress = inProgress, Time = Time.unscaledTime };
            _activity.Add(item);
            if (_activity.Count > 12) _activity.RemoveAt(0);
            ActivityAdded?.Invoke(item);
        }

        // ================================================================== AI tools

        private void RegisterTools()
        {
            var specs = new Dictionary<string, JObject>();
            foreach (var spec in ProcedurePrompt.AllSpecs()) specs[spec.Value<string>("name")] = spec;

            Register(specs, ProcedurePrompt.ToolPropose, args => Instance != null ? Instance.ProposeAsync(args) : Unavailable());
            Register(specs, ProcedurePrompt.ToolStart, args => Instance != null ? Instance.StartAsync(CommandOrigin.Voice) : Unavailable());
            Register(specs, ProcedurePrompt.ToolCompleteStep, args => Instance != null
                ? Instance.CompleteStepAsync(CommandOrigin.Voice, ReadInt(args, "step"), args?["capture_log"]?.Type == JTokenType.Boolean ? (bool)args["capture_log"] : true, args?.Value<string>("note"))
                : Unavailable());
            Register(specs, ProcedurePrompt.ToolGoToStep, args => Instance != null ? Instance.GoToStepAsync(CommandOrigin.Voice, ReadInt(args, "step")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolCancel, args => Instance != null ? Instance.CancelAsync(CommandOrigin.Voice, args?.Value<string>("reason")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolAddNote, args => Instance != null ? Instance.AddNoteAsync(CommandOrigin.Voice, args?.Value<string>("note")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolSetTitle, args => Instance != null ? Instance.SetTitleAsync(CommandOrigin.Voice, args?.Value<string>("title")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolGetState, args => Task.FromResult(Instance != null ? Instance.GetStateJson() : new JObject { ["ok"] = false, ["error"] = "unavailable" }));
            Register(specs, ProcedurePrompt.ToolCapture, args => Instance != null ? Instance.CaptureForQueryAsync(args?.Value<string>("question")) : Unavailable());
        }

        private static void Register(Dictionary<string, JObject> specs, string name, AgentToolRegistry.ToolHandler handler)
        {
            AgentToolRegistry.Register(name, handler, specs[name]);
        }

        private static Task<JObject> Unavailable() => Task.FromResult(new JObject { ["ok"] = false, ["error"] = "Procedure mode is unavailable in this scene." });

        private static int ReadInt(JObject args, string key)
        {
            var t = args?[key];
            if (t == null) return 0;
            if (t.Type == JTokenType.Integer) return (int)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return int.TryParse(t.ToString(), out int v) ? v : 0;
        }

        // ================================================================== gate & payloads

        private Task<JObject> Exclusive(Func<JObject> body) => ExclusiveAsync(() => Task.FromResult(body()));

        private async Task<JObject> ExclusiveAsync(Func<Task<JObject>> body)
        {
            await _gate.WaitAsync();
            try
            {
                if (this == null) return Fail("unavailable", "Procedure controller was destroyed.");
                return await body();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Procedure] Command failed: {ex}");
                return Fail("error", ex.Message);
            }
            finally
            {
                _gate.Release();
            }
        }

        private JObject StepPayload(string status)
        {
            var run = Run;
            var def = run.CurrentDef;
            var json = Ok(status);
            json["step"] = run.currentStep + 1;
            json["total"] = run.StepCount;
            json["title"] = def?.title;
            json["instruction"] = def?.instruction;
            json["component"] = def?.component;
            if (!string.IsNullOrEmpty(def?.caution)) json["caution"] = def.caution;
            json["snapshot_logging"] = run.screenshotLogging;
            return json;
        }

        private JObject SummaryPayload()
        {
            var run = Run;
            var json = Ok(run.outcome == ProcedureOutcome.Completed ? "completed" : "cancelled");
            json["done"] = run.CountSteps(StepStatus.Done);
            json["skipped"] = run.CountSteps(StepStatus.Skipped);
            json["total"] = run.StepCount;
            json["snapshots"] = run.snapshots.Count;
            json["notes"] = run.CountNotes();
            return json;
        }

        private JObject FailWithState(CommandResult r)
        {
            var json = Fail(r.Code, r.Message);
            json["procedure"] = GetStateJson();
            return json;
        }

        private static JObject Ok(string status) => new JObject { ["ok"] = true, ["status"] = status };
        private static JObject Fail(string code, string message) => new JObject { ["ok"] = false, ["status"] = code, ["error"] = message ?? code };

        // ================================================================== resolution helpers

        private MachineInteraction ResolveMachine() => FindAnyObjectByType<MachineInteraction>();

        private OpenAIConfig ResolveConfig()
        {
            if (_manager != null && _manager.Config != null) return _manager.Config;
            return Resources.Load<OpenAIConfig>("OpenAIConfig");
        }

        private OperatorInfo BuildOperator()
        {
            var cfg = ResolveConfig();
            string name = _manager != null && !string.IsNullOrWhiteSpace(_manager.WorkerName) && _manager.WorkerName != "Unassigned"
                ? _manager.WorkerName
                : cfg?.workerName;
            return new OperatorInfo
            {
                name = string.IsNullOrWhiteSpace(name) ? "Technician" : name.Trim(),
                phone = cfg?.workerPhone,
                corporationCode = cfg?.corporationCode,
                corporationName = cfg?.corporationName,
                factoryCode = cfg?.factoryCode,
                factoryName = cfg?.factoryName,
                taskType = cfg?.defaultTaskType
            };
        }

        private void WriteKnowledgeRecord(ProcedureRunLog run)
        {
            RagConversationBridge bridge = _rag;
            if (bridge == null) bridge = FindAnyObjectByType<RagConversationBridge>();
            if (bridge == null || bridge.LocalCache == null) return;

            var sb = new System.Text.StringBuilder();
            sb.Append($"Procedure '{run.title}' on {run.plan.assetCode ?? run.plan.machineName} by {run.operatorInfo?.name}, ");
            sb.Append($"{run.outcome.ToString().ToLowerInvariant()} {run.endedAtUtc?.ToLocalTime():yyyy-MM-dd HH:mm}: ");
            sb.Append($"{run.CountSteps(StepStatus.Done)} of {run.StepCount} steps done.");
            for (int i = 0; i < run.StepCount; i++)
            {
                var rec = run.steps[i];
                if (rec.status != StepStatus.Done || rec.notes.Count > 0)
                    sb.Append($" Step {i + 1} '{run.plan.steps[i].title}' {rec.status.ToString().ToLowerInvariant()}{(rec.notes.Count > 0 ? ": " + string.Join("; ", rec.notes) : string.Empty)}.");
            }

            var meta = new JObject { ["run_id"] = run.runId, ["outcome"] = run.outcome.ToString(), ["snapshots"] = run.snapshots.Count };
            var chunk = new DocumentChunk(run.runId, "procedure-runs", "Procedure log", 0, sb.ToString(), null,
                meta.ToString(Newtonsoft.Json.Formatting.None), tags: "procedure log, " + run.title, machineName: run.plan.assetCode);
            bridge.UpsertLocalKnowledge(chunk, KnowledgeSourceId);
        }

        private static string Humanize(string identifier)
        {
            if (string.IsNullOrEmpty(identifier)) return identifier;
            var sb = new System.Text.StringBuilder(identifier.Length + 6);
            for (int i = 0; i < identifier.Length; i++)
            {
                char c = identifier[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(identifier[i - 1])) { sb.Append(' '); sb.Append(char.ToLowerInvariant(c)); }
                else sb.Append(i == 0 ? char.ToLowerInvariant(c) : c);
            }
            return sb.ToString();
        }
    }

    /// <summary>Adds the procedure controller to the voice-assistant GameObject after every scene load.</summary>
    public static class ProcedureBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (ProcedureController.Instance != null) return;
            var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
            if (manager == null) return;
            manager.gameObject.AddComponent<ProcedureController>();
        }
    }
}
```

### S30 — Theme tokens, metrics, runtime sprites

- **Prerequisite**: S29 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureUiTheme.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System.Collections.Generic;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>Design tokens shared by the mobile and spatial HUDs (graphite glass + Arture orange).</summary>
    public static class ArtureUiTheme
    {
        public static readonly Color Panel = new Color32(0x26, 0x28, 0x2D, 0xF0);
        public static readonly Color PanelRaised = new Color32(0x31, 0x34, 0x3A, 0xFF);
        public static readonly Color PanelSunken = new Color32(0x1C, 0x1E, 0x22, 0xFF);
        public static readonly Color Stroke = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.45f);
        public static readonly Color Accent = new Color32(0xFF, 0x8A, 0x1F, 0xFF);
        public static readonly Color AccentSoft = new Color32(0xFF, 0x8A, 0x1F, 0x33);
        public static readonly Color Success = new Color32(0x4A, 0xDE, 0x80, 0xFF);
        public static readonly Color SuccessSoft = new Color32(0x4A, 0xDE, 0x80, 0x29);
        public static readonly Color Danger = new Color32(0xF8, 0x71, 0x71, 0xFF);
        public static readonly Color DangerSoft = new Color32(0xF8, 0x71, 0x71, 0x29);
        public static readonly Color Warning = new Color32(0xFB, 0xBF, 0x24, 0xFF);
        public static readonly Color Info = new Color32(0x60, 0xA5, 0xFA, 0xFF);
        public static readonly Color TextPrimary = new Color32(0xF4, 0xF4, 0xF5, 0xFF);
        public static readonly Color TextSecondary = new Color32(0xA1, 0xA1, 0xAA, 0xFF);
        public static readonly Color TextMuted = new Color32(0x71, 0x71, 0x7A, 0xFF);
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.10f);

        public const float FastSeconds = 0.18f;
        public const float NormalSeconds = 0.26f;
    }

    /// <summary>Size tokens; one instance per layout so both HUDs share widget code.</summary>
    public sealed class UiMetrics
    {
        public float Title, Body, Small, Caption, Padding, Gap, Radius, ButtonHeight, RowHeight, IconSize, BadgeSize;

        /// <summary>Screen-space canvas, reference short side = 1080 units.</summary>
        public static readonly UiMetrics Mobile = new UiMetrics
        {
            Title = 46f, Body = 36f, Small = 30f, Caption = 25f,
            Padding = 40f, Gap = 22f, Radius = 40f, ButtonHeight = 124f, RowHeight = 96f, IconSize = 44f, BadgeSize = 56f
        };

        /// <summary>World-space panel, 640 units wide.</summary>
        public static readonly UiMetrics Spatial = new UiMetrics
        {
            Title = 34f, Body = 23f, Small = 20f, Caption = 17f,
            Padding = 28f, Gap = 14f, Radius = 30f, ButtonHeight = 72f, RowHeight = 46f, IconSize = 30f, BadgeSize = 30f
        };
    }

    /// <summary>Runtime-generated, anti-aliased UI sprites (no art assets needed). Cached per shape.</summary>
    public static class ArtureUiSprites
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private const int Size = 128;

        /// <summary>9-sliced rounded rectangle; set Image.pixelsPerUnitMultiplier to scale the visual radius.</summary>
        public static Sprite RoundedRect()
        {
            const string key = "rounded";
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            const float r = 48f;
            var tex = NewTexture();
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, r, Size - r);
                float cy = Mathf.Clamp(y + 0.5f, r, Size - r);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            s.name = key;
            Cache[key] = s;
            return s;
        }

        public static Sprite Circle() => Radial("circle", 0f);

        /// <summary>Ring with the given thickness ratio (0..1 of the radius).</summary>
        public static Sprite Ring(float thickness = 0.16f) => Radial("ring" + thickness.ToString("F2"), thickness);

        private static Sprite Radial(string key, float ringThickness)
        {
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            var tex = NewTexture();
            var px = new Color32[Size * Size];
            float R = Size * 0.5f - 1f;
            float inner = ringThickness > 0f ? R * (1f - ringThickness) : -1f;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(Size * 0.5f, Size * 0.5f));
                float a = Mathf.Clamp01(R - d + 0.5f);
                if (inner > 0f) a *= Mathf.Clamp01(d - inner + 0.5f);
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            s.name = key;
            Cache[key] = s;
            return s;
        }

        private static Texture2D NewTexture()
        {
            return new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
        }
    }
}
```

### S31 — Vector icon graphic

- **Prerequisite**: S30 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureIcon.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Procedures
{
    public enum IconKind
    {
        None, Tools, Clock, Document, Camera, Mic, MicOff, Check, ChevronDown, ChevronUp, ChevronLeft, ChevronRight,
        Play, Close, Edit, More, Steps, Gauge, Warning, Stop, User, Spinner, Note, Sparkle
    }

    /// <summary>
    /// Resolution-independent vector icons drawn as mesh primitives on a 0..1 grid (y up).
    /// Works in screen-space and world-space canvases; tint with <see cref="Graphic.color"/>.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArtureIcon : MaskableGraphic
    {
        [SerializeField] private IconKind kind;
        [SerializeField] [Range(0.04f, 0.2f)] private float stroke = 0.1f;
        private float _spin;

        public IconKind Kind
        {
            get => kind;
            set { if (kind == value) return; kind = value; SetVerticesDirty(); }
        }

        public float Stroke
        {
            get => stroke;
            set { stroke = value; SetVerticesDirty(); }
        }

        private void Update()
        {
            if (kind != IconKind.Spinner) return;
            _spin = (_spin + Time.unscaledDeltaTime * 360f) % 360f;
            rectTransform.localRotation = Quaternion.Euler(0f, 0f, -_spin);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float s = Mathf.Min(r.width, r.height);
            var o = new Vector2(r.center.x - s * 0.5f, r.center.y - s * 0.5f);
            var p = new Painter(vh, o, s, color, stroke * s);

            switch (kind)
            {
                case IconKind.Tools:
                    p.Line(0.22f, 0.22f, 0.78f, 0.78f, 1.3f);
                    p.Line(0.22f, 0.78f, 0.78f, 0.22f, 1.3f);
                    p.Ring(0.78f, 0.78f, 0.14f);
                    p.Ring(0.22f, 0.78f, 0.14f);
                    p.Disc(0.2f, 0.2f, 0.09f);
                    p.Disc(0.8f, 0.2f, 0.09f);
                    break;
                case IconKind.Clock:
                    p.Ring(0.5f, 0.5f, 0.4f);
                    p.Line(0.5f, 0.5f, 0.5f, 0.76f);
                    p.Line(0.5f, 0.5f, 0.68f, 0.4f);
                    break;
                case IconKind.Document:
                    p.Line(0.26f, 0.12f, 0.26f, 0.88f); p.Line(0.26f, 0.88f, 0.6f, 0.88f); p.Line(0.6f, 0.88f, 0.76f, 0.72f);
                    p.Line(0.76f, 0.72f, 0.76f, 0.12f); p.Line(0.76f, 0.12f, 0.26f, 0.12f);
                    p.Line(0.38f, 0.58f, 0.64f, 0.58f, 0.8f); p.Line(0.38f, 0.42f, 0.64f, 0.42f, 0.8f); p.Line(0.38f, 0.26f, 0.56f, 0.26f, 0.8f);
                    break;
                case IconKind.Camera:
                    p.RectOutline(0.1f, 0.22f, 0.9f, 0.74f);
                    p.Line(0.34f, 0.74f, 0.42f, 0.86f); p.Line(0.42f, 0.86f, 0.58f, 0.86f); p.Line(0.58f, 0.86f, 0.66f, 0.74f);
                    p.Ring(0.5f, 0.48f, 0.16f);
                    break;
                case IconKind.Mic:
                case IconKind.MicOff:
                    p.Capsule(0.5f, 0.42f, 0.5f, 0.78f, 0.13f);
                    p.Arc(0.5f, 0.5f, 0.27f, 200f, 340f);
                    p.Line(0.5f, 0.23f, 0.5f, 0.1f);
                    p.Line(0.36f, 0.1f, 0.64f, 0.1f);
                    if (kind == IconKind.MicOff) p.Line(0.18f, 0.86f, 0.82f, 0.14f);
                    break;
                case IconKind.Check:
                    p.Line(0.2f, 0.52f, 0.42f, 0.3f, 1.2f);
                    p.Line(0.42f, 0.3f, 0.82f, 0.72f, 1.2f);
                    break;
                case IconKind.ChevronDown: p.Line(0.24f, 0.62f, 0.5f, 0.36f, 1.1f); p.Line(0.5f, 0.36f, 0.76f, 0.62f, 1.1f); break;
                case IconKind.ChevronUp: p.Line(0.24f, 0.38f, 0.5f, 0.64f, 1.1f); p.Line(0.5f, 0.64f, 0.76f, 0.38f, 1.1f); break;
                case IconKind.ChevronLeft: p.Line(0.62f, 0.24f, 0.36f, 0.5f, 1.1f); p.Line(0.36f, 0.5f, 0.62f, 0.76f, 1.1f); break;
                case IconKind.ChevronRight: p.Line(0.38f, 0.24f, 0.64f, 0.5f, 1.1f); p.Line(0.64f, 0.5f, 0.38f, 0.76f, 1.1f); break;
                case IconKind.Play: p.Triangle(0.3f, 0.18f, 0.3f, 0.82f, 0.84f, 0.5f); break;
                case IconKind.Stop: p.Fill(0.24f, 0.24f, 0.76f, 0.76f); break;
                case IconKind.Close: p.Line(0.25f, 0.25f, 0.75f, 0.75f, 1.1f); p.Line(0.25f, 0.75f, 0.75f, 0.25f, 1.1f); break;
                case IconKind.Edit:
                    p.Line(0.24f, 0.24f, 0.72f, 0.72f, 1.4f);
                    p.Line(0.68f, 0.82f, 0.82f, 0.68f, 1.4f);
                    p.Triangle(0.14f, 0.14f, 0.3f, 0.2f, 0.2f, 0.3f);
                    break;
                case IconKind.More: p.Disc(0.22f, 0.5f, 0.08f); p.Disc(0.5f, 0.5f, 0.08f); p.Disc(0.78f, 0.5f, 0.08f); break;
                case IconKind.Steps:
                    p.Disc(0.18f, 0.76f, 0.07f); p.Line(0.34f, 0.76f, 0.86f, 0.76f);
                    p.Disc(0.18f, 0.5f, 0.07f); p.Line(0.34f, 0.5f, 0.86f, 0.5f);
                    p.Disc(0.18f, 0.24f, 0.07f); p.Line(0.34f, 0.24f, 0.86f, 0.24f);
                    break;
                case IconKind.Gauge:
                    p.Fill(0.14f, 0.16f, 0.3f, 0.42f); p.Fill(0.42f, 0.16f, 0.58f, 0.62f); p.Fill(0.7f, 0.16f, 0.86f, 0.84f);
                    break;
                case IconKind.Warning:
                    p.Line(0.5f, 0.88f, 0.1f, 0.14f); p.Line(0.1f, 0.14f, 0.9f, 0.14f); p.Line(0.9f, 0.14f, 0.5f, 0.88f);
                    p.Line(0.5f, 0.62f, 0.5f, 0.38f); p.Disc(0.5f, 0.26f, 0.05f);
                    break;
                case IconKind.User:
                    p.Ring(0.5f, 0.66f, 0.17f);
                    p.Arc(0.5f, 0.14f, 0.34f, 20f, 160f);
                    break;
                case IconKind.Spinner:
                    p.Arc(0.5f, 0.5f, 0.36f, 0f, 270f);
                    break;
                case IconKind.Note:
                    p.RectOutline(0.2f, 0.14f, 0.8f, 0.86f);
                    p.Line(0.32f, 0.66f, 0.68f, 0.66f, 0.8f); p.Line(0.32f, 0.5f, 0.68f, 0.5f, 0.8f); p.Line(0.32f, 0.34f, 0.54f, 0.34f, 0.8f);
                    break;
                case IconKind.Sparkle:
                    p.Triangle(0.5f, 0.92f, 0.42f, 0.5f, 0.58f, 0.5f); p.Triangle(0.5f, 0.08f, 0.42f, 0.5f, 0.58f, 0.5f);
                    p.Triangle(0.08f, 0.5f, 0.5f, 0.42f, 0.5f, 0.58f); p.Triangle(0.92f, 0.5f, 0.5f, 0.42f, 0.5f, 0.58f);
                    break;
            }
        }

        /// <summary>Tiny immediate-mode painter on a unit square.</summary>
        private readonly struct Painter
        {
            private readonly VertexHelper _vh;
            private readonly Vector2 _o;
            private readonly float _s;
            private readonly Color32 _c;
            private readonly float _w;

            public Painter(VertexHelper vh, Vector2 origin, float size, Color color, float width)
            {
                _vh = vh; _o = origin; _s = size; _c = color; _w = width;
            }

            private Vector2 P(float x, float y) => new Vector2(_o.x + x * _s, _o.y + y * _s);

            private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                int i = _vh.currentVertCount;
                _vh.AddVert(a, _c, Vector2.zero); _vh.AddVert(b, _c, Vector2.zero);
                _vh.AddVert(c, _c, Vector2.zero); _vh.AddVert(d, _c, Vector2.zero);
                _vh.AddTriangle(i, i + 1, i + 2); _vh.AddTriangle(i, i + 2, i + 3);
            }

            public void Line(float x0, float y0, float x1, float y1, float widthScale = 1f)
            {
                Vector2 a = P(x0, y0), b = P(x1, y1);
                Vector2 dir = (b - a).normalized;
                Vector2 n = new Vector2(-dir.y, dir.x) * (_w * widthScale * 0.5f);
                Vector2 ext = dir * (_w * widthScale * 0.5f); // square caps keep joints closed
                Quad(a - ext - n, a - ext + n, b + ext + n, b + ext - n);
            }

            public void Fill(float x0, float y0, float x1, float y1) => Quad(P(x0, y0), P(x0, y1), P(x1, y1), P(x1, y0));

            public void RectOutline(float x0, float y0, float x1, float y1)
            {
                Line(x0, y0, x0, y1); Line(x0, y1, x1, y1); Line(x1, y1, x1, y0); Line(x1, y0, x0, y0);
            }

            public void Triangle(float x0, float y0, float x1, float y1, float x2, float y2)
            {
                int i = _vh.currentVertCount;
                _vh.AddVert(P(x0, y0), _c, Vector2.zero); _vh.AddVert(P(x1, y1), _c, Vector2.zero); _vh.AddVert(P(x2, y2), _c, Vector2.zero);
                _vh.AddTriangle(i, i + 1, i + 2);
            }

            public void Disc(float cx, float cy, float r, int segments = 20)
            {
                int center = _vh.currentVertCount;
                _vh.AddVert(P(cx, cy), _c, Vector2.zero);
                for (int k = 0; k <= segments; k++)
                {
                    float a = k * Mathf.PI * 2f / segments;
                    _vh.AddVert(P(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r), _c, Vector2.zero);
                    if (k > 0) _vh.AddTriangle(center, center + k, center + k + 1);
                }
            }

            public void Ring(float cx, float cy, float r, int segments = 28) => Arc(cx, cy, r, 0f, 360f, segments);

            public void Arc(float cx, float cy, float r, float fromDeg, float toDeg, int segments = 24)
            {
                float half = _w * 0.5f / _s;
                for (int k = 0; k < segments; k++)
                {
                    float a0 = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, (float)k / segments);
                    float a1 = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, (float)(k + 1) / segments);
                    Vector2 i0 = P(cx + Mathf.Cos(a0) * (r - half), cy + Mathf.Sin(a0) * (r - half));
                    Vector2 o0 = P(cx + Mathf.Cos(a0) * (r + half), cy + Mathf.Sin(a0) * (r + half));
                    Vector2 i1 = P(cx + Mathf.Cos(a1) * (r - half), cy + Mathf.Sin(a1) * (r - half));
                    Vector2 o1 = P(cx + Mathf.Cos(a1) * (r + half), cy + Mathf.Sin(a1) * (r + half));
                    Quad(i0, o0, o1, i1);
                }
            }

            public void Capsule(float x, float y0, float x1, float y1, float r)
            {
                Fill(x - r, y0, x + r, y1);
                Disc(x, y0, r);
                Disc(x1, y1, r);
            }
        }
    }
}
```

### S32 — UI kit: motion, button, switch, waveform, builders

- **Prerequisite**: S31 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ArtureUiKit.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>Minimal tween runner (unscaled time, ease-out cubic). One tween per (target, channel); a new one replaces the old.</summary>
    public sealed class UiMotion : MonoBehaviour
    {
        private static UiMotion _runner;
        private readonly Dictionary<(UnityEngine.Object, string), Coroutine> _running = new Dictionary<(UnityEngine.Object, string), Coroutine>();

        private static UiMotion Runner
        {
            get
            {
                if (_runner != null) return _runner;
                var go = new GameObject("[Arture UiMotion]") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                _runner = go.AddComponent<UiMotion>();
                return _runner;
            }
        }

        public static void Tween(UnityEngine.Object target, string channel, float seconds, Action<float> apply, Action done = null)
        {
            if (target == null) return;
            var r = Runner;
            var key = (target, channel);
            if (r._running.TryGetValue(key, out var c) && c != null) r.StopCoroutine(c);
            r._running[key] = r.StartCoroutine(r.Run(key, target, seconds, apply, done));
        }

        public static void Fade(CanvasGroup group, float to, float seconds = ArtureUiTheme.NormalSeconds, Action done = null)
        {
            if (group == null) return;
            float from = group.alpha;
            Tween(group, "alpha", seconds, t => group.alpha = Mathf.Lerp(from, to, t), done);
        }

        public static void Scale(Transform t, float from, float to, float seconds = ArtureUiTheme.NormalSeconds)
        {
            if (t == null) return;
            Tween(t, "scale", seconds, k => t.localScale = Vector3.one * Mathf.Lerp(from, to, k));
        }

        private IEnumerator Run((UnityEngine.Object, string) key, UnityEngine.Object target, float seconds, Action<float> apply, Action done)
        {
            float start = Time.unscaledTime;
            while (target != null)
            {
                float k = seconds <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / seconds);
                float eased = 1f - Mathf.Pow(1f - k, 3f);
                apply(eased);
                if (k >= 1f) break;
                yield return null;
            }
            _running.Remove(key);
            if (target != null) done?.Invoke();
        }
    }

    public enum ButtonStyle { Primary, Secondary, Ghost, Danger, Icon }

    /// <summary>Rounded button with icon + label, press scale feedback and an interactable state.</summary>
    public sealed class ArtureButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Button Button { get; private set; }
        public Image Background { get; private set; }
        public ArtureIcon Icon { get; private set; }
        public TextMeshProUGUI Label { get; private set; }
        public LayoutElement Layout { get; private set; }
        private ButtonStyle _style;
        private float _lastClick = -10f;
        private Action _onClick;

        /// <summary>Clicks closer together than this are ignored (prevents double-submit).</summary>
        public float DebounceSeconds = 0.35f;

        public static ArtureButton Create(Transform parent, UiMetrics m, ButtonStyle style, IconKind icon, string label, Action onClick)
        {
            var bg = ArtureUiKit.Panel(parent, StyleBg(style), m.ButtonHeight * 0.5f, "Button");
            var go = bg.gameObject;
            var b = go.AddComponent<ArtureButton>();
            b._style = style;
            b.Background = bg;
            b.Button = go.AddComponent<Button>();
            b.Button.transition = Selectable.Transition.None;
            b.Button.onClick.AddListener(b.HandleClick);
            b._onClick = onClick;
            b.Layout = go.AddComponent<LayoutElement>();
            b.Layout.minHeight = b.Layout.preferredHeight = style == ButtonStyle.Icon ? m.ButtonHeight : m.ButtonHeight;
            if (style == ButtonStyle.Icon) b.Layout.minWidth = b.Layout.preferredWidth = m.ButtonHeight;

            var row = go.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = m.Gap * 0.6f;
            row.padding = new RectOffset((int)m.Padding / 2, (int)m.Padding / 2, 0, 0);
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            Color fg = StyleFg(style);
            if (icon != IconKind.None) b.Icon = ArtureUiKit.Icon(go.transform, icon, fg, style == ButtonStyle.Icon ? m.IconSize * 1.05f : m.IconSize * 0.9f);
            if (!string.IsNullOrEmpty(label) && style != ButtonStyle.Icon)
            {
                b.Label = ArtureUiKit.Label(go.transform, label, m.Body, fg, FontStyles.Bold, TextAlignmentOptions.Center);
                b.Label.textWrappingMode = TextWrappingModes.NoWrap;
            }
            return b;
        }

        public void Set(IconKind icon, string label)
        {
            if (Icon != null) Icon.Kind = icon;
            if (Label != null) Label.text = label;
        }

        public void SetInteractable(bool interactable)
        {
            Button.interactable = interactable;
            var cg = GetComponent<CanvasGroup>();
            if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();
            cg.alpha = interactable ? 1f : 0.45f;
            cg.blocksRaycasts = interactable;
        }

        public void SetStyle(ButtonStyle style)
        {
            _style = style;
            Background.color = StyleBg(style);
            Color fg = StyleFg(style);
            if (Icon != null) Icon.color = fg;
            if (Label != null) Label.color = fg;
        }

        private void HandleClick()
        {
            if (Time.unscaledTime - _lastClick < DebounceSeconds) return;
            _lastClick = Time.unscaledTime;
            _onClick?.Invoke();
        }

        public void OnPointerDown(PointerEventData e) { if (Button.interactable) UiMotion.Scale(transform, transform.localScale.x, 0.96f, ArtureUiTheme.FastSeconds * 0.6f); }
        public void OnPointerUp(PointerEventData e) => UiMotion.Scale(transform, transform.localScale.x, 1f, ArtureUiTheme.FastSeconds);
        public void OnPointerExit(PointerEventData e) => UiMotion.Scale(transform, transform.localScale.x, 1f, ArtureUiTheme.FastSeconds);

        private static Color StyleBg(ButtonStyle s)
        {
            switch (s)
            {
                case ButtonStyle.Primary: return ArtureUiTheme.Accent;
                case ButtonStyle.Danger: return ArtureUiTheme.DangerSoft;
                case ButtonStyle.Ghost: return new Color(1f, 1f, 1f, 0.06f);
                default: return ArtureUiTheme.PanelRaised;
            }
        }

        private static Color StyleFg(ButtonStyle s)
        {
            switch (s)
            {
                case ButtonStyle.Primary: return new Color32(0x1A, 0x12, 0x08, 0xFF);
                case ButtonStyle.Danger: return ArtureUiTheme.Danger;
                default: return ArtureUiTheme.TextPrimary;
            }
        }
    }

    /// <summary>Pill switch with animated knob.</summary>
    public sealed class ArtureSwitch : MonoBehaviour, IPointerClickHandler
    {
        private Image _track;
        private RectTransform _knob;
        private bool _on;
        private float _w, _h;
        public event Action<bool> Toggled;
        public bool IsOn => _on;

        public static ArtureSwitch Create(Transform parent, UiMetrics m)
        {
            float h = m.ButtonHeight * 0.48f, w = h * 1.75f;
            var track = ArtureUiKit.Panel(parent, ArtureUiTheme.Track, h * 0.5f, "Switch");
            var le = track.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = w;
            le.minHeight = le.preferredHeight = h;
            var sw = track.gameObject.AddComponent<ArtureSwitch>();
            sw._track = track;
            sw._w = w;
            sw._h = h;
            var knob = ArtureUiKit.Image(track.transform, Color.white, ArtureUiSprites.Circle(), "Knob");
            sw._knob = knob.rectTransform;
            sw._knob.anchorMin = sw._knob.anchorMax = new Vector2(0f, 0.5f);
            sw._knob.sizeDelta = new Vector2(h - 8f, h - 8f);
            sw.Set(false, false);
            return sw;
        }

        public void Set(bool on, bool animate = true)
        {
            _on = on;
            float x0 = _knob.anchoredPosition.x;
            float x1 = on ? _w - _h * 0.5f : _h * 0.5f;
            Color c0 = _track.color, c1 = on ? ArtureUiTheme.Success : ArtureUiTheme.Track;
            if (!animate) { _knob.anchoredPosition = new Vector2(x1, 0f); _track.color = c1; return; }
            UiMotion.Tween(_knob, "x", ArtureUiTheme.FastSeconds, k =>
            {
                _knob.anchoredPosition = new Vector2(Mathf.Lerp(x0, x1, k), 0f);
                _track.color = Color.Lerp(c0, c1, k);
            });
        }

        public void OnPointerClick(PointerEventData e)
        {
            Set(!_on);
            Toggled?.Invoke(_on);
        }
    }

    /// <summary>Animated voice waveform; feed <see cref="Level"/> 0..1 every frame.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArtureWaveform : MaskableGraphic
    {
        public int Bars = 28;
        public float Level;
        public bool Active;
        private float[] _heights;

        private void Update()
        {
            if (_heights == null || _heights.Length != Bars) _heights = new float[Bars];
            float t = Time.unscaledTime;
            for (int i = 0; i < Bars; i++)
            {
                float idle = 0.12f + 0.05f * Mathf.Sin(t * 2f + i * 0.7f);
                float live = Mathf.Clamp01(Level) * (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * 9f + i * 1.3f) * Mathf.Cos(t * 4.3f + i * 0.4f)));
                float target = Active ? Mathf.Max(idle, live) : idle * 0.6f;
                _heights[i] = Mathf.Lerp(_heights[i], target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f));
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_heights == null) return;
            Rect r = GetPixelAdjustedRect();
            float slot = r.width / Bars;
            float barW = slot * 0.5f;
            Color32 c = color;
            for (int i = 0; i < Bars; i++)
            {
                float h = Mathf.Max(2f, _heights[i] * r.height);
                float x = r.xMin + i * slot + (slot - barW) * 0.5f;
                float y0 = r.center.y - h * 0.5f, y1 = r.center.y + h * 0.5f;
                int v = vh.currentVertCount;
                vh.AddVert(new Vector3(x, y0), c, Vector2.zero);
                vh.AddVert(new Vector3(x, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x + barW, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x + barW, y0), c, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
            }
        }
    }

    /// <summary>Procedural UGUI builders shared by both HUD layouts.</summary>
    public static class ArtureUiKit
    {
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        public static Image Image(Transform parent, Color color, Sprite sprite, string name)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Rounded panel. Radius is in canvas units.</summary>
        public static Image Panel(Transform parent, Color color, float radius, string name)
        {
            var img = Image(parent, color, ArtureUiSprites.RoundedRect(), name);
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, radius);
            img.raycastTarget = true; // panels swallow clicks so the AR scene behind is not touched
            return img;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text ?? string.Empty;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.richText = true;
            return t;
        }

        public static ArtureIcon Icon(Transform parent, IconKind kind, Color color, float size)
        {
            var rt = Rect(parent, "Icon_" + kind);
            var icon = rt.gameObject.AddComponent<ArtureIcon>();
            icon.Kind = kind;
            icon.color = color;
            icon.raycastTarget = false;
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = size;
            le.minHeight = le.preferredHeight = size;
            rt.sizeDelta = new Vector2(size, size);
            return icon;
        }

        public static VerticalLayoutGroup Column(Transform parent, string name, float spacing, RectOffset padding = null, TextAnchor align = TextAnchor.UpperLeft)
        {
            var rt = Rect(parent, name);
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = padding ?? new RectOffset();
            v.childAlignment = align;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(Transform parent, string name, float spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Rect(parent, name);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = align;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            return h;
        }

        public static LayoutElement Flex(Component c, float flexibleWidth = 1f, float minHeight = -1f)
        {
            var le = c.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWidth;
            if (minHeight >= 0f) le.minHeight = minHeight;
            return le;
        }

        public static void FitHeight(Component c)
        {
            var f = c.GetComponent<ContentSizeFitter>();
            if (f == null) f = c.gameObject.AddComponent<ContentSizeFitter>();
            f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            f.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        /// <summary>Icon + short text pill.</summary>
        public static TextMeshProUGUI Chip(Transform parent, UiMetrics m, IconKind icon, string text, Color tint, out Image background)
        {
            background = Panel(parent, new Color(tint.r, tint.g, tint.b, 0.14f), m.ButtonHeight * 0.3f, "Chip");
            background.raycastTarget = false;
            var row = background.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.9f), (int)(m.Gap * 1.1f), (int)(m.Gap * 0.45f), (int)(m.Gap * 0.45f));
            row.spacing = m.Gap * 0.5f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            Icon(background.transform, icon, tint, m.Caption * 1.1f);
            var label = Label(background.transform, text, m.Small, ArtureUiTheme.TextPrimary, FontStyles.Normal);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
        }

        /// <summary>Horizontal progress bar; returns the fill image (fillAmount 0..1).</summary>
        public static Image ProgressBar(Transform parent, float height)
        {
            var track = Panel(parent, ArtureUiTheme.Track, height * 0.5f, "Progress");
            track.raycastTarget = false;
            var le = track.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;
            var fill = Panel(track.transform, ArtureUiTheme.Accent, height * 0.5f, "Fill");
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = new Vector2(0f, 0f);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            return fill;
        }

        public static void SetProgress(Image fill, float value, bool animate = true)
        {
            var rt = fill.rectTransform;
            float from = rt.anchorMax.x;
            float to = Mathf.Clamp01(value);
            if (!animate) { rt.anchorMax = new Vector2(to, 1f); return; }
            UiMotion.Tween(rt, "progress", ArtureUiTheme.NormalSeconds, k => rt.anchorMax = new Vector2(Mathf.Lerp(from, to, k), 1f));
        }

        /// <summary>Circle badge holding a number or an icon.</summary>
        public static Image Badge(Transform parent, float size, out TextMeshProUGUI number, out ArtureIcon icon)
        {
            var bg = Image(parent, ArtureUiTheme.Track, ArtureUiSprites.Circle(), "Badge");
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = size;
            le.minHeight = le.preferredHeight = size;
            number = Label(bg.transform, string.Empty, size * 0.48f, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(number.rectTransform);
            number.textWrappingMode = TextWrappingModes.NoWrap;
            icon = Icon(bg.transform, IconKind.Check, ArtureUiTheme.TextPrimary, size * 0.62f);
            var irt = icon.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            icon.GetComponent<LayoutElement>().ignoreLayout = true;
            return bg;
        }

        public static void Spacer(Transform parent, float height)
        {
            var rt = Rect(parent, "Spacer");
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;
        }

        public static Image Divider(Transform parent)
        {
            var img = Image(parent, ArtureUiTheme.Stroke, null, "Divider");
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 2f;
            return img;
        }

        public static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string a = parts[0].Substring(0, 1);
            string b = parts.Length > 1 ? parts[parts.Length - 1].Substring(0, 1) : string.Empty;
            return (a + b).ToUpperInvariant();
        }

        public static string FormatDuration(TimeSpan t)
        {
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            return $"{t.Minutes}:{t.Seconds:00}";
        }
    }
}
```

### S33 — View model, view actions, view interface

- **Prerequisite**: S32 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureViewModel.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using System.IO;

namespace Arture.Procedures
{
    public sealed class StepViewModel
    {
        public int Index;
        public string Title;
        public string Instruction;
        public string Caution;
        public string Component;
        public StepVisual Visual;
        public StepStatus Status;
    }

    /// <summary>Immutable snapshot of everything a view renders. Views never read the session directly.</summary>
    public sealed class ProcedureViewModel
    {
        public ProcedureState State;
        public bool Resumable;
        public string Title;
        public string Estimate;
        public string Difficulty;
        public string KnowledgeSource;
        public int StepCount;
        public int Current;
        public float Progress;
        public bool Logging;
        public bool Busy;
        public string OperatorName;
        public string OperatorInitials;
        public string OperatorSubtitle;
        public string StartedText;
        public List<StepViewModel> Steps = new List<StepViewModel>();
        public StepViewModel CurrentStep;
        public ProcedureOutcome Outcome;
        public string DurationText;
        public int Done;
        public int Skipped;
        public int Snapshots;
        public int Notes;
        public string UploadState;
        public List<string> RecentSnapshotPaths = new List<string>();
        public string RunId;

        /// <summary>True when completing the current step finishes the run (mirrors ProcedureSession.NextOpenStep).</summary>
        public bool IsLastStep
        {
            get
            {
                if (StepCount == 0) return false;
                for (int i = Current + 1; i < Steps.Count; i++)
                    if (Steps[i].Status != StepStatus.Done) return false;
                return true;
            }
        }

        public static ProcedureViewModel From(ProcedureController controller)
        {
            var vm = new ProcedureViewModel { State = controller.Session.State, Busy = controller.IsBusy };
            var run = controller.Run;
            if (run == null || vm.State == ProcedureState.Idle) return vm;

            vm.RunId = run.runId;
            vm.Resumable = run.resumable;
            vm.Title = run.title;
            vm.Estimate = ProcedureController.EstimateText(run.plan);
            vm.Difficulty = string.IsNullOrEmpty(run.plan.difficulty) ? "Intermediate" : run.plan.difficulty;
            vm.KnowledgeSource = run.plan.knowledgeSource;
            vm.StepCount = run.StepCount;
            vm.Current = run.currentStep;
            vm.Logging = run.screenshotLogging;
            vm.OperatorName = run.operatorInfo?.name ?? "Technician";
            vm.OperatorInitials = ArtureUiKit.Initials(vm.OperatorName);
            vm.OperatorSubtitle = JoinNonEmpty(" · ", run.operatorInfo?.factoryName, run.operatorInfo?.corporationName);
            vm.StartedText = (run.startedAtUtc ?? run.createdAtUtc).ToLocalTime().ToString("ddd HH:mm");

            for (int i = 0; i < run.StepCount; i++)
            {
                var def = run.plan.steps[i];
                vm.Steps.Add(new StepViewModel
                {
                    Index = i,
                    Title = def.title,
                    Instruction = def.instruction,
                    Caution = def.caution,
                    Component = def.component,
                    Visual = def.visual,
                    Status = run.steps[i].status
                });
            }
            vm.CurrentStep = vm.Current >= 0 && vm.Current < vm.Steps.Count ? vm.Steps[vm.Current] : null;

            vm.Done = run.CountSteps(StepStatus.Done);
            vm.Skipped = run.CountSteps(StepStatus.Skipped);
            vm.Progress = vm.StepCount > 0 ? (float)vm.Done / vm.StepCount : 0f;
            vm.Snapshots = run.snapshots.Count;
            vm.Notes = run.CountNotes();
            vm.Outcome = run.outcome;
            vm.UploadState = run.uploadState;
            vm.DurationText = ArtureUiKit.FormatDuration(controller.Elapsed);

            for (int i = run.snapshots.Count - 1; i >= 0 && vm.RecentSnapshotPaths.Count < 6; i--)
            {
                string path = controller.Store.MediaPath(run.runId, run.snapshots[i].fileName);
                if (File.Exists(path)) vm.RecentSnapshotPaths.Add(path);
            }
            return vm;
        }

        private static string JoinNonEmpty(string sep, params string[] parts)
        {
            var list = new List<string>();
            foreach (var p in parts) if (!string.IsNullOrWhiteSpace(p)) list.Add(p.Trim());
            return string.Join(sep, list);
        }
    }

    /// <summary>Commands a view can issue. All are routed to <see cref="ProcedureController"/> with origin Ui.</summary>
    public sealed class ProcedureViewActions
    {
        public Action Start;
        public Action Dismiss;
        public Action Next;
        public Action Back;
        public Action<int> Jump;
        public Action<string> Rename;
        public Action<bool> SetLogging;
        public Action EndConfirmed;
        public Action CloseSummary;
        public Action NoteHint;
    }

    public interface IProcedureView
    {
        void Render(ProcedureViewModel vm);
        void Tick(VoiceState voice, ProcedureViewModel vm);
        void PushActivity(ActivityItem item);
        void ShowToast(ToastKind kind, string text);
        void SetCaptureHidden(bool hidden);
        void Dispose();
    }
}
```

### S34 — Shared widgets

- **Prerequisite**: S33 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureWidgets.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>Pre-start card: editable title, estimate, operator, source, logging switch, Start/Cancel. Also the resume offer.</summary>
    public sealed class PreStartWidget
    {
        public readonly RectTransform Root;
        private readonly TMP_InputField _title;
        private readonly TextMeshProUGUI _estimate, _stepCount, _difficulty, _resume, _operatorName, _operatorSub, _initials, _source, _when;
        private readonly GameObject _resumeChip, _sourceRow, _previewRoot;
        private readonly List<TextMeshProUGUI> _preview = new List<TextMeshProUGUI>();
        private readonly TextMeshProUGUI _previewMore;
        private readonly ArtureSwitch _logging;
        private readonly ArtureButton _start, _cancel;
        private readonly ProcedureViewActions _actions;

        public PreStartWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, bool showStepPreview)
        {
            _actions = actions;
            var col = ArtureUiKit.Column(parent, "PreStart", m.Gap * 1.2f);
            Root = (RectTransform)col.transform;

            // Header: icon tile + editable title
            var header = ArtureUiKit.Row(Root, "Header", m.Gap, TextAnchor.MiddleLeft);
            var tile = ArtureUiKit.Panel(header.transform, ArtureUiTheme.AccentSoft, m.Radius * 0.6f, "IconTile");
            tile.raycastTarget = false;
            var tileLe = tile.gameObject.AddComponent<LayoutElement>();
            tileLe.minWidth = tileLe.preferredWidth = tileLe.minHeight = tileLe.preferredHeight = m.Title * 2f;
            var tileIcon = ArtureUiKit.Icon(tile.transform, IconKind.Tools, ArtureUiTheme.Accent, m.Title * 1.15f);
            tileIcon.GetComponent<LayoutElement>().ignoreLayout = true;
            tileIcon.rectTransform.anchorMin = tileIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _title = CreateTitleInput(header.transform, m);
            ArtureUiKit.Flex(_title, 1f);

            // Meta chips
            var chips = ArtureUiKit.Row(Root, "Chips", m.Gap * 0.6f);
            _estimate = ArtureUiKit.Chip(chips.transform, m, IconKind.Clock, "", ArtureUiTheme.Accent, out _);
            _stepCount = ArtureUiKit.Chip(chips.transform, m, IconKind.Steps, "", ArtureUiTheme.Info, out _);
            _difficulty = ArtureUiKit.Chip(chips.transform, m, IconKind.Gauge, "", ArtureUiTheme.Warning, out _);
            _resume = ArtureUiKit.Chip(Root, m, IconKind.Play, "", ArtureUiTheme.Success, out var resumeBg);
            _resumeChip = resumeBg.gameObject;
            ArtureUiKit.Flex(resumeBg, 0f);

            // Operator
            var op = ArtureUiKit.Row(Root, "Operator", m.Gap);
            var avatar = ArtureUiKit.Image(op.transform, ArtureUiTheme.Accent, ArtureUiSprites.Circle(), "Avatar");
            var avLe = avatar.gameObject.AddComponent<LayoutElement>();
            avLe.minWidth = avLe.preferredWidth = avLe.minHeight = avLe.preferredHeight = m.BadgeSize * 1.35f;
            _initials = ArtureUiKit.Label(avatar.transform, "", m.Body * 0.85f, new Color32(0x1A, 0x12, 0x08, 0xFF), FontStyles.Bold, TextAlignmentOptions.Center);
            ArtureUiKit.Stretch(_initials.rectTransform);
            var opText = ArtureUiKit.Column(op.transform, "OperatorText", 2f);
            ArtureUiKit.Flex(opText, 1f);
            _operatorName = ArtureUiKit.Label(opText.transform, "", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _operatorSub = ArtureUiKit.Label(opText.transform, "", m.Caption, ArtureUiTheme.TextSecondary);
            _operatorName.maxVisibleLines = _operatorSub.maxVisibleLines = 1;
            _when = ArtureUiKit.Label(op.transform, "", m.Caption, ArtureUiTheme.TextMuted, FontStyles.Normal, TextAlignmentOptions.Right);
            _when.textWrappingMode = TextWrappingModes.NoWrap;

            // Knowledge source
            var src = ArtureUiKit.Row(Root, "Source", m.Gap * 0.6f);
            _sourceRow = src.gameObject;
            ArtureUiKit.Icon(src.transform, IconKind.Document, ArtureUiTheme.TextSecondary, m.Caption * 1.2f);
            _source = ArtureUiKit.Label(src.transform, "", m.Small, ArtureUiTheme.TextSecondary);
            _source.maxVisibleLines = 1;
            ArtureUiKit.Flex(_source, 1f);

            // Optional step preview (spatial layout has the room)
            if (showStepPreview)
            {
                var prev = ArtureUiKit.Column(Root, "Preview", m.Gap * 0.45f);
                _previewRoot = prev.gameObject;
                for (int i = 0; i < 5; i++)
                {
                    var t = ArtureUiKit.Label(prev.transform, "", m.Small, ArtureUiTheme.TextPrimary);
                    t.maxVisibleLines = 1;
                    _preview.Add(t);
                }
                _previewMore = ArtureUiKit.Label(prev.transform, "", m.Caption, ArtureUiTheme.TextMuted);
            }

            ArtureUiKit.Divider(Root);

            // Logging switch
            var log = ArtureUiKit.Row(Root, "Logging", m.Gap);
            ArtureUiKit.Icon(log.transform, IconKind.Camera, ArtureUiTheme.TextPrimary, m.IconSize);
            var logText = ArtureUiKit.Column(log.transform, "LogText", 0f);
            ArtureUiKit.Flex(logText, 1f);
            ArtureUiKit.Label(logText.transform, "Snapshot log", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Label(logText.transform, "Photo saved with each logged step", m.Caption, ArtureUiTheme.TextSecondary).maxVisibleLines = 1;
            _logging = ArtureSwitch.Create(log.transform, m);
            _logging.Toggled += on => _actions.SetLogging?.Invoke(on);

            // Buttons
            var buttons = ArtureUiKit.Row(Root, "Buttons", m.Gap, TextAnchor.MiddleCenter);
            buttons.childForceExpandWidth = true;
            _cancel = ArtureButton.Create(buttons.transform, m, ButtonStyle.Ghost, IconKind.Close, "Cancel", () => _actions.Dismiss?.Invoke());
            _start = ArtureButton.Create(buttons.transform, m, ButtonStyle.Primary, IconKind.Play, "Start", () =>
            {
                CommitTitle();
                _actions.Start?.Invoke();
            });
            ArtureUiKit.Flex(_cancel, 1f);
            ArtureUiKit.Flex(_start, 1.6f);
        }

        public void Render(ProcedureViewModel vm)
        {
            if (!_title.isFocused) _title.SetTextWithoutNotify(vm.Title ?? string.Empty);
            _estimate.text = vm.Estimate;
            _stepCount.text = vm.StepCount == 1 ? "1 step" : vm.StepCount + " steps";
            _difficulty.text = vm.Difficulty;
            _resumeChip.SetActive(vm.Resumable);
            _resume.text = vm.Resumable ? $"Resume at step {vm.Current + 1} of {vm.StepCount}" : string.Empty;
            _operatorName.text = vm.OperatorName;
            _operatorSub.text = string.IsNullOrEmpty(vm.OperatorSubtitle) ? "Field technician" : vm.OperatorSubtitle;
            _initials.text = vm.OperatorInitials;
            _when.text = vm.StartedText;
            _sourceRow.SetActive(!string.IsNullOrWhiteSpace(vm.KnowledgeSource));
            _source.text = vm.KnowledgeSource;
            if (_logging.IsOn != vm.Logging) _logging.Set(vm.Logging, false);

            if (_previewRoot != null)
            {
                for (int i = 0; i < _preview.Count; i++)
                {
                    bool has = i < vm.Steps.Count;
                    _preview[i].gameObject.SetActive(has);
                    if (has) _preview[i].text = $"<color=#FF8A1F>{i + 1}</color>   {vm.Steps[i].Title}";
                }
                int more = vm.Steps.Count - _preview.Count;
                _previewMore.gameObject.SetActive(more > 0);
                _previewMore.text = more > 0 ? $"+{more} more steps" : string.Empty;
            }

            _cancel.Set(IconKind.Close, vm.Resumable ? "Discard" : "Cancel");
            _start.Set(IconKind.Play, vm.Resumable ? "Resume" : "Start");
            _start.SetInteractable(!vm.Busy);
        }

        private void CommitTitle()
        {
            string t = _title.text;
            if (!string.IsNullOrWhiteSpace(t)) _actions.Rename?.Invoke(t);
        }

        private TMP_InputField CreateTitleInput(Transform parent, UiMetrics m)
        {
            var bg = ArtureUiKit.Panel(parent, new Color(1f, 1f, 1f, 0.04f), m.Radius * 0.5f, "TitleInput");
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 0.8f), (int)(m.Gap * 0.5f), (int)(m.Gap * 0.5f));
            row.spacing = m.Gap * 0.5f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            var area = ArtureUiKit.Rect(bg.transform, "TextArea");
            area.gameObject.AddComponent<RectMask2D>();
            var areaLe = area.gameObject.AddComponent<LayoutElement>();
            areaLe.flexibleWidth = 1f;
            areaLe.minHeight = areaLe.preferredHeight = m.Title * 2.5f;

            var text = ArtureUiKit.Label(area, "", m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.maxVisibleLines = 2;

            var placeholder = ArtureUiKit.Label(area, "Name this operation", m.Title, ArtureUiTheme.TextMuted, FontStyles.Bold | FontStyles.Italic);
            ArtureUiKit.Stretch(placeholder.rectTransform);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;

            ArtureUiKit.Icon(bg.transform, IconKind.Edit, ArtureUiTheme.TextSecondary, m.IconSize * 0.75f);

            // Add the input field while inactive so its OnEnable never runs without a text component.
            bool wasActive = bg.gameObject.activeSelf;
            bg.gameObject.SetActive(false);
            var input = bg.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.lineType = TMP_InputField.LineType.MultiLineSubmit;
            input.characterLimit = ProcedurePlanParser.MaxTitleLength;
            input.richText = false;
            input.caretColor = ArtureUiTheme.Accent;
            input.selectionColor = ArtureUiTheme.AccentSoft;
            input.onEndEdit.AddListener(_ => CommitTitle());
            bg.gameObject.SetActive(wasActive);
            return input;
        }
    }

    /// <summary>STEP i / N, progress, current step title, instruction and caution.</summary>
    public sealed class StepHeaderWidget
    {
        public readonly RectTransform Root;
        private readonly TextMeshProUGUI _counter, _elapsed, _title, _instruction, _caution;
        private readonly GameObject _cautionRow;
        private readonly Image _progress;
        private readonly bool _showInstruction;

        public StepHeaderWidget(Transform parent, UiMetrics m, bool showInstruction, bool showElapsed)
        {
            _showInstruction = showInstruction;
            var col = ArtureUiKit.Column(parent, "StepHeader", m.Gap * 0.6f);
            Root = (RectTransform)col.transform;

            var top = ArtureUiKit.Row(Root, "Top", m.Gap * 0.5f);
            _counter = ArtureUiKit.Label(top.transform, "", m.Small, ArtureUiTheme.Accent, FontStyles.Bold | FontStyles.UpperCase);
            _counter.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(_counter, 1f);
            if (showElapsed)
            {
                ArtureUiKit.Icon(top.transform, IconKind.Clock, ArtureUiTheme.TextMuted, m.Caption);
                _elapsed = ArtureUiKit.Label(top.transform, "", m.Caption, ArtureUiTheme.TextMuted);
                _elapsed.textWrappingMode = TextWrappingModes.NoWrap;
            }

            _progress = ArtureUiKit.ProgressBar(Root, Mathf.Max(4f, m.Gap * 0.45f));
            _title = ArtureUiKit.Label(Root, "", m.Title * 0.92f, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _title.maxVisibleLines = 2;
            _instruction = ArtureUiKit.Label(Root, "", m.Body * 0.9f, ArtureUiTheme.TextSecondary);
            _instruction.maxVisibleLines = 3;

            var caution = ArtureUiKit.Row(Root, "Caution", m.Gap * 0.5f);
            _cautionRow = caution.gameObject;
            ArtureUiKit.Icon(caution.transform, IconKind.Warning, ArtureUiTheme.Warning, m.Caption * 1.2f);
            _caution = ArtureUiKit.Label(caution.transform, "", m.Small, ArtureUiTheme.Warning);
            _caution.maxVisibleLines = 2;
            ArtureUiKit.Flex(_caution, 1f);
        }

        public void Render(ProcedureViewModel vm, bool animate)
        {
            var s = vm.CurrentStep;
            _counter.text = $"Step {vm.Current + 1} / {vm.StepCount}";
            ArtureUiKit.SetProgress(_progress, vm.StepCount > 0 ? (float)(vm.Current + 1) / vm.StepCount : 0f, animate);
            _title.text = s?.Title ?? string.Empty;
            _instruction.gameObject.SetActive(_showInstruction && !string.IsNullOrEmpty(s?.Instruction) && s.Instruction != s.Title);
            _instruction.text = s?.Instruction ?? string.Empty;
            _cautionRow.SetActive(!string.IsNullOrEmpty(s?.Caution));
            _caution.text = s?.Caution ?? string.Empty;
        }

        public void SetElapsed(string text)
        {
            if (_elapsed != null && _elapsed.text != text) _elapsed.text = text;
        }
    }

    /// <summary>Scrollable step list with status badges; tap a row to jump. Keeps the current step in view.</summary>
    public sealed class StepListWidget
    {
        public readonly RectTransform Root;
        private readonly RectTransform _content;
        private readonly ScrollRect _scroll;
        private readonly UiMetrics _m;
        private readonly ProcedureViewActions _actions;
        private readonly List<Row> _rows = new List<Row>();
        private readonly LayoutElement _layout;

        private sealed class Row
        {
            public GameObject Go;
            public Image Bg, Badge;
            public TextMeshProUGUI Number, Title;
            public ArtureIcon Icon;
            public int Index;
        }

        public StepListWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, float viewportHeight)
        {
            _m = m;
            _actions = actions;
            Root = ArtureUiKit.Rect(parent, "StepList");
            _layout = Root.gameObject.AddComponent<LayoutElement>();
            _layout.minHeight = _layout.preferredHeight = viewportHeight;

            _scroll = Root.gameObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
            var viewport = ArtureUiKit.Rect(Root, "Viewport");
            ArtureUiKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0.001f); // receives drags
            _scroll.viewport = viewport;

            var content = ArtureUiKit.Column(viewport, "Content", m.Gap * 0.3f);
            _content = (RectTransform)content.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            ArtureUiKit.FitHeight(content);
            _scroll.content = _content;
        }

        public void SetViewportHeight(float h) => _layout.minHeight = _layout.preferredHeight = h;

        public float ContentHeight => _rows.Count * (_m.RowHeight + _m.Gap * 0.3f);

        public void Render(ProcedureViewModel vm)
        {
            while (_rows.Count < vm.Steps.Count) _rows.Add(CreateRow(_rows.Count));
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                bool has = i < vm.Steps.Count;
                row.Go.SetActive(has);
                if (!has) continue;

                var step = vm.Steps[i];
                bool current = vm.State == ProcedureState.Running && i == vm.Current;
                row.Title.text = step.Title;
                row.Title.color = step.Status == StepStatus.Done ? ArtureUiTheme.TextSecondary
                                 : step.Status == StepStatus.Skipped ? ArtureUiTheme.TextMuted
                                 : ArtureUiTheme.TextPrimary;
                row.Title.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                row.Bg.color = current ? ArtureUiTheme.AccentSoft : new Color(0, 0, 0, 0);

                bool showIcon = step.Status == StepStatus.Done || step.Status == StepStatus.Skipped;
                row.Icon.gameObject.SetActive(showIcon);
                row.Number.gameObject.SetActive(!showIcon);
                row.Number.text = (i + 1).ToString();
                if (step.Status == StepStatus.Done) { row.Badge.color = ArtureUiTheme.Success; row.Icon.Kind = IconKind.Check; row.Icon.color = new Color32(0x0B, 0x24, 0x12, 0xFF); }
                else if (step.Status == StepStatus.Skipped) { row.Badge.color = ArtureUiTheme.Track; row.Icon.Kind = IconKind.ChevronRight; row.Icon.color = ArtureUiTheme.TextMuted; }
                else if (current) { row.Badge.color = ArtureUiTheme.Accent; row.Number.color = new Color32(0x1A, 0x12, 0x08, 0xFF); }
                else { row.Badge.color = ArtureUiTheme.Track; row.Number.color = ArtureUiTheme.TextSecondary; }
            }
        }

        /// <summary>Scrolls so the current row sits in the upper third of the viewport.</summary>
        public void ScrollToCurrent(int current, bool animate)
        {
            Canvas.ForceUpdateCanvases();
            float viewport = ((RectTransform)_scroll.viewport).rect.height;
            float rowH = _m.RowHeight + _m.Gap * 0.3f;
            float target = Mathf.Clamp(current * rowH - viewport * 0.33f, 0f, Mathf.Max(0f, _content.rect.height - viewport));
            float from = _content.anchoredPosition.y;
            if (!animate) { _content.anchoredPosition = new Vector2(0f, target); return; }
            UiMotion.Tween(_content, "scroll", ArtureUiTheme.NormalSeconds, k => _content.anchoredPosition = new Vector2(0f, Mathf.Lerp(from, target, k)));
        }

        private Row CreateRow(int index)
        {
            var bg = ArtureUiKit.Panel(_content, new Color(0, 0, 0, 0), _m.Radius * 0.4f, "Row" + (index + 1));
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = _m.RowHeight;
            var h = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset((int)(_m.Gap * 0.6f), (int)(_m.Gap * 0.6f), 0, 0);
            h.spacing = _m.Gap * 0.8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            var badge = ArtureUiKit.Badge(bg.transform, _m.BadgeSize, out var number, out var icon);
            var title = ArtureUiKit.Label(bg.transform, "", _m.Body, ArtureUiTheme.TextPrimary);
            title.maxVisibleLines = 1;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(title, 1f);

            var button = bg.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            int captured = index;
            button.onClick.AddListener(() => _actions.Jump?.Invoke(captured));

            return new Row { Go = bg.gameObject, Bg = bg, Badge = badge, Number = number, Title = title, Icon = icon, Index = index };
        }
    }

    /// <summary>Back / primary (Log &amp; next, Finish) / end-or-more controls.</summary>
    public sealed class ControlBarWidget
    {
        public readonly RectTransform Root;
        private readonly ArtureButton _back, _primary, _secondary;

        public ControlBarWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, bool secondaryIsMoreMenu, System.Action onSecondary)
        {
            var row = ArtureUiKit.Row(parent, "Controls", m.Gap, TextAnchor.MiddleCenter);
            Root = (RectTransform)row.transform;
            _back = ArtureButton.Create(Root, m, ButtonStyle.Icon, IconKind.ChevronLeft, null, () => actions.Back?.Invoke());
            _primary = ArtureButton.Create(Root, m, ButtonStyle.Primary, IconKind.Camera, "Log & next", () => actions.Next?.Invoke());
            _primary.DebounceSeconds = 0.6f;
            ArtureUiKit.Flex(_primary, 1f);
            _secondary = ArtureButton.Create(Root, m, ButtonStyle.Icon, secondaryIsMoreMenu ? IconKind.More : IconKind.Stop, null, onSecondary);
            if (!secondaryIsMoreMenu) _secondary.SetStyle(ButtonStyle.Danger);
        }

        public void Render(ProcedureViewModel vm)
        {
            bool last = vm.IsLastStep;
            if (vm.Busy) _primary.Set(IconKind.Spinner, "Logging…");
            else if (vm.Logging) _primary.Set(IconKind.Camera, last ? "Log & finish" : "Log & next");
            else _primary.Set(IconKind.Check, last ? "Finish" : "Next step");
            _primary.SetInteractable(!vm.Busy);
            _back.SetInteractable(!vm.Busy && vm.Current > 0);
            _secondary.SetInteractable(!vm.Busy);
        }
    }

    /// <summary>"AI Assistant · Listening…" with mic badge and live waveform.</summary>
    public sealed class VoiceWidget
    {
        public readonly RectTransform Root;
        private readonly TextMeshProUGUI _status;
        private readonly ArtureIcon _mic;
        private readonly Image _micBg;
        private readonly ArtureWaveform _wave;

        public VoiceWidget(Transform parent, UiMetrics m, bool compact)
        {
            var bg = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelSunken, m.Radius * (compact ? 0.9f : 0.6f), "Voice");
            bg.raycastTarget = false;
            Root = bg.rectTransform;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 0.8f), (int)(m.Gap * 0.5f), (int)(m.Gap * 0.5f));
            row.spacing = m.Gap * 0.8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            _micBg = ArtureUiKit.Image(bg.transform, ArtureUiTheme.AccentSoft, ArtureUiSprites.Circle(), "MicBg");
            var mle = _micBg.gameObject.AddComponent<LayoutElement>();
            mle.minWidth = mle.preferredWidth = mle.minHeight = mle.preferredHeight = m.BadgeSize * (compact ? 0.95f : 1.25f);
            _mic = ArtureUiKit.Icon(_micBg.transform, IconKind.Mic, ArtureUiTheme.Accent, m.IconSize * (compact ? 0.65f : 0.8f));
            _mic.GetComponent<LayoutElement>().ignoreLayout = true;
            _mic.rectTransform.anchorMin = _mic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            var text = ArtureUiKit.Column(bg.transform, "VoiceText", 0f);
            if (!compact) ArtureUiKit.Label(text.transform, "AI Assistant", m.Caption, ArtureUiTheme.TextSecondary).textWrappingMode = TextWrappingModes.NoWrap;
            _status = ArtureUiKit.Label(text.transform, "", compact ? m.Small : m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _status.textWrappingMode = TextWrappingModes.NoWrap;

            var waveRt = ArtureUiKit.Rect(bg.transform, "Wave");
            _wave = waveRt.gameObject.AddComponent<ArtureWaveform>();
            _wave.color = ArtureUiTheme.Accent;
            _wave.raycastTarget = false;
            _wave.Bars = compact ? 16 : 30;
            var wle = waveRt.gameObject.AddComponent<LayoutElement>();
            wle.flexibleWidth = 1f;
            wle.minHeight = wle.preferredHeight = m.BadgeSize * (compact ? 0.7f : 0.9f);
        }

        public void Tick(VoiceState v)
        {
            string text;
            if (!v.Connected) text = "Connecting…";
            else if (v.MicMuted && !v.AgentSpeaking) text = "Mic muted";
            else if (v.UserSpeaking) text = "Listening…";
            else if (v.AgentSpeaking) text = "Speaking";
            else if (v.Thinking) text = "Thinking…";
            else text = "Ready — just talk";
            if (_status.text != text) _status.text = text;

            _mic.Kind = v.MicMuted ? IconKind.MicOff : IconKind.Mic;
            _wave.Active = v.UserSpeaking || v.AgentSpeaking;
            _wave.Level = v.UserSpeaking ? Mathf.Max(0.25f, v.MicLevel) : v.AgentSpeaking ? 0.55f : 0f;
            _micBg.color = v.UserSpeaking ? ArtureUiTheme.Accent : ArtureUiTheme.AccentSoft;
            _mic.color = v.UserSpeaking ? new Color32(0x1A, 0x12, 0x08, 0xFF) : ArtureUiTheme.Accent;
        }
    }

    /// <summary>"AI Activity" feed (last N items; in-progress item shows a spinner).</summary>
    public sealed class ActivityWidget
    {
        public readonly RectTransform Root;
        private readonly List<(ArtureIcon icon, TextMeshProUGUI text, GameObject go)> _rows = new List<(ArtureIcon, TextMeshProUGUI, GameObject)>();

        public ActivityWidget(Transform parent, UiMetrics m, int rows, bool showHeader)
        {
            var col = ArtureUiKit.Column(parent, "Activity", m.Gap * 0.4f);
            Root = (RectTransform)col.transform;
            if (showHeader) ArtureUiKit.Label(Root, "AI Activity", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            for (int i = 0; i < rows; i++)
            {
                var r = ArtureUiKit.Row(Root, "Item", m.Gap * 0.5f);
                var icon = ArtureUiKit.Icon(r.transform, IconKind.Check, ArtureUiTheme.Success, m.Small);
                var t = ArtureUiKit.Label(r.transform, "", m.Small, ArtureUiTheme.TextPrimary);
                t.maxVisibleLines = 1;
                ArtureUiKit.Flex(t, 1f);
                _rows.Add((icon, t, r.gameObject));
                r.gameObject.SetActive(false);
            }
        }

        public void Render(IReadOnlyList<ActivityItem> items)
        {
            int start = Mathf.Max(0, items.Count - _rows.Count);
            for (int i = 0; i < _rows.Count; i++)
            {
                int idx = start + i;
                var (icon, text, go) = _rows[i];
                bool has = idx < items.Count;
                go.SetActive(has);
                if (!has) continue;
                var item = items[idx];
                text.text = item.Text;
                text.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.TextPrimary;
                icon.Kind = item.InProgress ? IconKind.Spinner : IconKind.Check;
                icon.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.Success;
                if (!item.InProgress) icon.rectTransform.localRotation = Quaternion.identity;
            }
        }
    }

    /// <summary>End-of-procedure log: outcome, duration, stats, snapshot strip, sync state, Done.</summary>
    public sealed class SummaryWidget
    {
        public readonly RectTransform Root;
        private readonly Image _badge;
        private readonly ArtureIcon _badgeIcon;
        private readonly TextMeshProUGUI _title, _subtitle, _done, _snaps, _notes, _sync;
        private readonly ArtureIcon _syncIcon;
        private readonly RectTransform _thumbs;
        private readonly UiMetrics _m;
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private string _thumbKey;

        public SummaryWidget(Transform parent, UiMetrics m, ProcedureViewActions actions)
        {
            _m = m;
            var col = ArtureUiKit.Column(parent, "Summary", m.Gap * 1.1f, null, TextAnchor.UpperCenter);
            Root = (RectTransform)col.transform;

            _badge = ArtureUiKit.Image(Root, ArtureUiTheme.SuccessSoft, ArtureUiSprites.Circle(), "OutcomeBadge");
            var ble = _badge.gameObject.AddComponent<LayoutElement>();
            ble.minHeight = ble.preferredHeight = m.Title * 2.6f;
            _badge.preserveAspect = true;
            _badgeIcon = ArtureUiKit.Icon(_badge.transform, IconKind.Check, ArtureUiTheme.Success, m.Title * 1.4f);
            _badgeIcon.GetComponent<LayoutElement>().ignoreLayout = true;
            _badgeIcon.rectTransform.anchorMin = _badgeIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            _title = ArtureUiKit.Label(Root, "", m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            _title.maxVisibleLines = 2;
            _subtitle = ArtureUiKit.Label(Root, "", m.Body, ArtureUiTheme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center);

            var stats = ArtureUiKit.Row(Root, "Stats", m.Gap, TextAnchor.MiddleCenter);
            stats.childForceExpandWidth = true;
            _done = Stat(stats.transform, "Steps done");
            _snaps = Stat(stats.transform, "Snapshots");
            _notes = Stat(stats.transform, "Notes");

            _thumbs = (RectTransform)ArtureUiKit.Row(Root, "Thumbs", m.Gap * 0.5f, TextAnchor.MiddleCenter).transform;

            var sync = ArtureUiKit.Row(Root, "Sync", m.Gap * 0.5f, TextAnchor.MiddleCenter);
            _syncIcon = ArtureUiKit.Icon(sync.transform, IconKind.Check, ArtureUiTheme.Success, m.Caption * 1.2f);
            _sync = ArtureUiKit.Label(sync.transform, "", m.Small, ArtureUiTheme.TextSecondary);
            _sync.textWrappingMode = TextWrappingModes.NoWrap;

            var done = ArtureButton.Create(Root, m, ButtonStyle.Primary, IconKind.Check, "Done", () => actions.CloseSummary?.Invoke());
            done.Layout.minWidth = done.Layout.preferredWidth = m.ButtonHeight * 4f;
        }

        private TextMeshProUGUI Stat(Transform parent, string caption)
        {
            var tile = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelRaised, _m.Radius * 0.5f, "Stat");
            tile.raycastTarget = false;
            var v = tile.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f));
            v.childAlignment = TextAnchor.MiddleCenter;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            var value = ArtureUiKit.Label(tile.transform, "0", _m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            value.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Label(tile.transform, caption, _m.Caption, ArtureUiTheme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center).textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(tile, 1f);
            return value;
        }

        public void Render(ProcedureViewModel vm)
        {
            bool completed = vm.Outcome == ProcedureOutcome.Completed;
            _badge.color = completed ? ArtureUiTheme.SuccessSoft : ArtureUiTheme.Track;
            _badgeIcon.Kind = completed ? IconKind.Check : IconKind.Stop;
            _badgeIcon.color = completed ? ArtureUiTheme.Success : ArtureUiTheme.TextSecondary;
            _title.text = vm.Title;
            _subtitle.text = completed
                ? $"Completed in {vm.DurationText}" + (vm.Skipped > 0 ? $" · {vm.Skipped} skipped" : string.Empty)
                : $"Ended at step {vm.Current + 1} of {vm.StepCount} · {vm.DurationText}";
            _done.text = $"{vm.Done}/{vm.StepCount}";
            _snaps.text = vm.Snapshots.ToString();
            _notes.text = vm.Notes.ToString();

            switch (vm.UploadState)
            {
                case "uploaded": _sync.text = "Synced to plant system"; _syncIcon.Kind = IconKind.Check; _syncIcon.color = ArtureUiTheme.Success; break;
                case "rejected": _sync.text = "Saved on device · upload refused"; _syncIcon.Kind = IconKind.Warning; _syncIcon.color = ArtureUiTheme.Danger; break;
                case "local_only": _sync.text = "Saved on device"; _syncIcon.Kind = IconKind.Document; _syncIcon.color = ArtureUiTheme.TextSecondary; break;
                default: _sync.text = "Saved · syncing when online"; _syncIcon.Kind = IconKind.Spinner; _syncIcon.color = ArtureUiTheme.Accent; break;
            }

            string key = vm.RunId + ":" + string.Join("|", vm.RecentSnapshotPaths);
            if (key != _thumbKey)
            {
                _thumbKey = key;
                RebuildThumbs(vm.RecentSnapshotPaths);
            }
        }

        private void RebuildThumbs(List<string> paths)
        {
            ReleaseTextures();
            for (int i = _thumbs.childCount - 1; i >= 0; i--) Object.Destroy(_thumbs.GetChild(i).gameObject);
            _thumbs.gameObject.SetActive(paths.Count > 0);
            float h = _m.ButtonHeight * 1.05f;
            for (int i = paths.Count - 1; i >= 0; i--)
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(paths[i]); }
                catch (IOException) { continue; }
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!ImageConversion.LoadImage(tex, bytes)) { Object.Destroy(tex); continue; }
                _textures.Add(tex);

                var frame = ArtureUiKit.Panel(_thumbs, ArtureUiTheme.PanelRaised, _m.Radius * 0.3f, "Thumb");
                frame.raycastTarget = false;
                frame.gameObject.AddComponent<RectMask2D>();
                var le = frame.gameObject.AddComponent<LayoutElement>();
                le.minHeight = le.preferredHeight = h;
                le.minWidth = le.preferredWidth = h * tex.width / Mathf.Max(1f, tex.height);
                var raw = ArtureUiKit.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                ArtureUiKit.Stretch(raw.rectTransform);
            }
        }

        public void ReleaseTextures()
        {
            foreach (var t in _textures) if (t != null) Object.Destroy(t);
            _textures.Clear();
        }
    }

    /// <summary>Modal confirmation ("End this procedure?") with a scrim.</summary>
    public sealed class ConfirmDialogWidget
    {
        public readonly RectTransform Root;
        private readonly CanvasGroup _group;
        private readonly RectTransform _card;

        public ConfirmDialogWidget(Transform parent, UiMetrics m, string title, string body, string confirmLabel, System.Action onConfirm)
        {
            var scrim = ArtureUiKit.Image(parent, ArtureUiTheme.Scrim, null, "ConfirmScrim");
            scrim.raycastTarget = true;
            Root = scrim.rectTransform;
            ArtureUiKit.Stretch(Root);
            _group = scrim.gameObject.AddComponent<CanvasGroup>();

            var card = ArtureUiKit.Panel(Root, ArtureUiTheme.PanelRaised, m.Radius, "ConfirmCard");
            _card = card.rectTransform;
            _card.anchorMin = _card.anchorMax = new Vector2(0.5f, 0.5f);
            _card.sizeDelta = new Vector2(Mathf.Min(m.ButtonHeight * 7.2f, 980f), 0f);
            var col = card.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)m.Padding, (int)m.Padding, (int)m.Padding, (int)m.Padding);
            col.spacing = m.Gap;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(card);

            ArtureUiKit.Label(card.transform, title, m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Label(card.transform, body, m.Body, ArtureUiTheme.TextSecondary);
            var buttons = ArtureUiKit.Row(card.transform, "Buttons", m.Gap, TextAnchor.MiddleCenter);
            buttons.childForceExpandWidth = true;
            var keep = ArtureButton.Create(buttons.transform, m, ButtonStyle.Ghost, IconKind.None, "Keep going", Hide);
            var end = ArtureButton.Create(buttons.transform, m, ButtonStyle.Danger, IconKind.Stop, confirmLabel, () => { Hide(); onConfirm?.Invoke(); });
            ArtureUiKit.Flex(keep, 1f);
            ArtureUiKit.Flex(end, 1f);
            Root.gameObject.SetActive(false);
        }

        public bool IsVisible => Root.gameObject.activeSelf;

        public void Show()
        {
            Root.SetAsLastSibling();
            Root.gameObject.SetActive(true);
            _group.alpha = 0f;
            UiMotion.Fade(_group, 1f, ArtureUiTheme.FastSeconds);
            UiMotion.Scale(_card, 0.94f, 1f, ArtureUiTheme.NormalSeconds);
        }

        public void Hide()
        {
            if (!IsVisible) return;
            UiMotion.Fade(_group, 0f, ArtureUiTheme.FastSeconds, () => Root.gameObject.SetActive(false));
        }
    }

    /// <summary>Transient pill toast (capturing / logged / info / error).</summary>
    public sealed class ToastWidget
    {
        public readonly RectTransform Root;
        private readonly CanvasGroup _group;
        private readonly ArtureIcon _icon;
        private readonly Image _iconBg;
        private readonly TextMeshProUGUI _text;
        private float _hideAt = -1f;

        public ToastWidget(Transform parent, UiMetrics m)
        {
            var bg = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelRaised, m.Radius * 0.7f, "Toast");
            bg.raycastTarget = false;
            Root = bg.rectTransform;
            _group = bg.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 1.3f), (int)(m.Gap * 0.7f), (int)(m.Gap * 0.7f));
            row.spacing = m.Gap * 0.8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fitter = bg.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _iconBg = ArtureUiKit.Image(bg.transform, ArtureUiTheme.Info, ArtureUiSprites.Circle(), "IconBg");
            var le = _iconBg.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = m.BadgeSize;
            _icon = ArtureUiKit.Icon(_iconBg.transform, IconKind.Camera, Color.white, m.BadgeSize * 0.55f);
            _icon.GetComponent<LayoutElement>().ignoreLayout = true;
            _icon.rectTransform.anchorMin = _icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _text = ArtureUiKit.Label(bg.transform, "", m.Body, ArtureUiTheme.TextPrimary);
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _group.alpha = 0f;
            Root.gameObject.SetActive(false);
        }

        public void Show(ToastKind kind, string text)
        {
            switch (kind)
            {
                case ToastKind.Capturing: _iconBg.color = ArtureUiTheme.Info; _icon.Kind = IconKind.Camera; break;
                case ToastKind.Logged: _iconBg.color = ArtureUiTheme.Success; _icon.Kind = IconKind.Check; break;
                case ToastKind.Error: _iconBg.color = ArtureUiTheme.Danger; _icon.Kind = IconKind.Warning; break;
                default: _iconBg.color = ArtureUiTheme.Accent; _icon.Kind = IconKind.Sparkle; break;
            }
            _text.text = text;
            Root.gameObject.SetActive(true);
            Root.SetAsLastSibling();
            UiMotion.Fade(_group, 1f, ArtureUiTheme.FastSeconds);
            UiMotion.Scale(Root, 0.92f, 1f, ArtureUiTheme.NormalSeconds);
            _hideAt = Time.unscaledTime + (kind == ToastKind.Capturing ? 1.6f : 2.4f);
        }

        public void Tick()
        {
            if (_hideAt < 0f || Time.unscaledTime < _hideAt) return;
            _hideAt = -1f;
            UiMotion.Fade(_group, 0f, ArtureUiTheme.NormalSeconds, () => Root.gameObject.SetActive(false));
        }
    }
}
```

### S35 — HUD orchestrator + layout selection

- **Prerequisite**: S34 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHud.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR;

namespace Arture.Procedures
{
    public enum ProcedureLayoutMode { Auto = 0, Mobile = 1, Spatial = 2 }

    /// <summary>
    /// Chooses the layout (mobile screen HUD or spatial VR panels), routes view actions to the controller,
    /// and forwards controller events to the view. Rendering is always a full re-render from a fresh view model,
    /// so the UI can never drift out of sync with the procedure state.
    /// </summary>
    public sealed class ProcedureHud : MonoBehaviour
    {
        /// <summary>PlayerPrefs key: 0 = follow controller setting, 1 = force mobile, 2 = force spatial (test VR layout on a phone/Editor).</summary>
        public const string LayoutPrefKey = "arture.procedure.layout";

        private ProcedureController _controller;
        private IProcedureView _view;
        private ProcedureViewActions _actions;
        private ProcedureViewModel _vm;
        private float _nextTick;

        public ProcedureLayoutMode ActiveLayout { get; private set; }

        public static ProcedureHud Create(ProcedureController controller)
        {
            var go = new GameObject("[Arture Procedure HUD]");
            var hud = go.AddComponent<ProcedureHud>();
            hud.Initialize(controller);
            return hud;
        }

        private void Initialize(ProcedureController controller)
        {
            _controller = controller;
            _actions = BuildActions();
            controller.Changed += OnChanged;
            controller.BusyChanged += OnBusyChanged;
            controller.ActivityAdded += OnActivity;
            controller.ToastRequested += OnToast;
            controller.UploadStateChanged += OnUploadState;
            PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;
            Rebuild();
        }

        private void OnDestroy()
        {
            if (_controller != null)
            {
                _controller.Changed -= OnChanged;
                _controller.BusyChanged -= OnBusyChanged;
                _controller.ActivityAdded -= OnActivity;
                _controller.ToastRequested -= OnToast;
                _controller.UploadStateChanged -= OnUploadState;
            }
            PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
            _view?.Dispose();
            _view = null;
        }

        /// <summary>Destroys and recreates the view for the current layout mode (keeps all procedure state).</summary>
        public void Rebuild()
        {
            _view?.Dispose();
            ActiveLayout = ResolveLayout(_controller.LayoutMode);
            _view = ActiveLayout == ProcedureLayoutMode.Spatial
                ? (IProcedureView)new ProcedureHudSpatial(transform, _actions)
                : new ProcedureHudMobile(transform, _actions);
            Render();
            foreach (var a in _controller.Activity) _view.PushActivity(a);
        }

        public static ProcedureLayoutMode ResolveLayout(ProcedureLayoutMode configured)
        {
            int pref = PlayerPrefs.GetInt(LayoutPrefKey, 0);
            if (pref == 1) return ProcedureLayoutMode.Mobile;
            if (pref == 2) return ProcedureLayoutMode.Spatial;
            if (configured != ProcedureLayoutMode.Auto) return configured;
            return IsHeadMountedDisplayRunning() ? ProcedureLayoutMode.Spatial : ProcedureLayoutMode.Mobile;
        }

        /// <summary>True when an XR display subsystem (VR/MR headset) is running. Phone AR (ARCore/ARKit) has none.</summary>
        public static bool IsHeadMountedDisplayRunning()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
                if (d != null && d.running) return true;
            return false;
        }

        private void Update()
        {
            if (_view == null || _controller == null) return;
            if (Time.unscaledTime >= _nextTick && _vm != null && _vm.State == ProcedureState.Running)
            {
                _nextTick = Time.unscaledTime + 1f;
                _vm.DurationText = ArtureUiKit.FormatDuration(_controller.Elapsed);
            }
            _view.Tick(_controller.GetVoiceState(), _vm);
        }

        private void Render()
        {
            _vm = ProcedureViewModel.From(_controller);
            _view?.Render(_vm);
        }

        private void OnChanged(ProcedureChange change) => Render();
        private void OnBusyChanged(bool busy) => Render();
        private void OnActivity(ActivityItem item) => _view?.PushActivity(item);
        private void OnToast(ToastKind kind, string text) => _view?.ShowToast(kind, text);
        private void OnCaptureVisibility(bool hidden) => _view?.SetCaptureHidden(hidden);

        private void OnUploadState(string runId, string state)
        {
            if (_vm != null && _vm.RunId == runId) Render();
        }

        private ProcedureViewActions BuildActions()
        {
            var c = _controller;
            return new ProcedureViewActions
            {
                Start = () => Run(c.StartAsync(CommandOrigin.Ui)),
                Dismiss = () => Run(c.CancelAsync(CommandOrigin.Ui, c.Run != null && c.Run.resumable ? "Interrupted run discarded" : "Dismissed before start")),
                Next = () => { if (_vm != null) Run(c.CompleteStepAsync(CommandOrigin.Ui, _vm.Current + 1, true, null)); },
                Back = () => { if (_vm != null && _vm.Current > 0) Run(c.GoToStepAsync(CommandOrigin.Ui, _vm.Current)); },
                Jump = i => Run(c.GoToStepAsync(CommandOrigin.Ui, i + 1)),
                Rename = t => Run(c.SetTitleAsync(CommandOrigin.Ui, t)),
                SetLogging = on => Run(c.SetScreenshotLoggingAsync(CommandOrigin.Ui, on)),
                EndConfirmed = () => Run(c.CancelAsync(CommandOrigin.Ui, "Ended by technician")),
                CloseSummary = () => Run(c.CloseSummaryAsync(CommandOrigin.Ui)),
                NoteHint = () => _view?.ShowToast(ToastKind.Info, "Say “note that …” to add a note")
            };
        }

        private async void Run(Task<JObject> command)
        {
            JObject result;
            try { result = await command; }
            catch (System.Exception ex) { result = new JObject { ["ok"] = false, ["error"] = ex.Message }; }
            if (this == null || result == null || result.Value<bool>("ok")) return;

            string status = result.Value<string>("status");
            // Benign races (double tap, voice already advanced) are silent.
            if (status == "step_mismatch" || status == "unchanged" || status == "already_running" || status == "state_changed") return;
            _view?.ShowToast(ToastKind.Error, result.Value<string>("error") ?? "That didn't work");
            Render();
        }
    }
}
```

### S36 — Mobile AR layout

- **Prerequisite**: S35 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHudMobile.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>
    /// Phone AR layout. Running: compact top step card (tap chevron to expand the step list) + bottom dock
    /// (activity pill, voice pill, Back / Log &amp; next / More). Proposed and Summary: bottom sheet over a scrim.
    /// Safe-area aware, orientation aware, avoids the debug overlay, lifts the sheet above the keyboard.
    /// </summary>
    public sealed class ProcedureHudMobile : IProcedureView
    {
        private const float MaxContentWidth = 1000f;
        private const float Margin = 28f;

        private readonly UiMetrics _m = UiMetrics.Mobile;
        private readonly ProcedureViewActions _actions;
        private readonly GameObject _canvasGo;
        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly RectTransform _safe;

        private readonly RectTransform _top, _dock, _sheet, _sheetBody, _menu, _menuCatcher;
        private readonly CanvasGroup _topGroup, _dockGroup, _sheetScrimGroup, _activityGroup;
        private readonly Image _sheetScrim;
        private readonly StepHeaderWidget _header;
        private readonly StepListWidget _list;
        private readonly ArtureIcon _expandIcon;
        private readonly ControlBarWidget _controls;
        private readonly VoiceWidget _voice;
        private readonly PreStartWidget _preStart;
        private readonly SummaryWidget _summary;
        private readonly ConfirmDialogWidget _confirm;
        private readonly ToastWidget _toast;
        private readonly TextMeshProUGUI _activityText;
        private readonly ArtureIcon _activityIcon;
        private readonly ArtureSwitch _menuLogging;

        private ProcedureState _shownState = ProcedureState.Idle;
        private int _shownStep = -1;
        private bool _listExpanded;
        private float _activityHideAt = -1f;
        private Rect _lastSafe;
        private Vector2Int _lastScreen;
        private float _sheetLift;

        public ProcedureHudMobile(Transform parent, ProcedureViewActions actions)
        {
            _actions = actions;
            _canvasGo = new GameObject("Procedure HUD (Mobile)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(parent, false);
            _canvasGo.layer = 5;
            _canvas = _canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 400;
            _scaler = _canvasGo.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1080f, 1920f);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            _safe = ArtureUiKit.Rect(_canvasGo.transform, "SafeArea");

            // ---------------- top step card
            var top = ArtureUiKit.Panel(_safe, ArtureUiTheme.Panel, _m.Radius, "TopCard");
            _top = top.rectTransform;
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 1f);
            _top.pivot = new Vector2(0.5f, 1f);
            _topGroup = top.gameObject.AddComponent<CanvasGroup>();
            var topCol = top.gameObject.AddComponent<VerticalLayoutGroup>();
            topCol.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)(_m.Padding * 0.8f), (int)(_m.Padding * 0.8f));
            topCol.spacing = _m.Gap;
            topCol.childControlWidth = topCol.childControlHeight = true;
            topCol.childForceExpandWidth = true;
            topCol.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(top);

            var headRow = ArtureUiKit.Row(_top, "HeadRow", _m.Gap, TextAnchor.UpperLeft);
            _header = new StepHeaderWidget(headRow.transform, _m, true, true);
            ArtureUiKit.Flex(_header.Root, 1f);
            var expand = ArtureButton.Create(headRow.transform, _m, ButtonStyle.Ghost, IconKind.ChevronDown, null, ToggleList);
            expand.Layout.minWidth = expand.Layout.preferredWidth = expand.Layout.minHeight = expand.Layout.preferredHeight = _m.ButtonHeight * 0.72f;
            _expandIcon = expand.Icon;
            _list = new StepListWidget(_top, _m, actions, 0f);
            _list.Root.gameObject.SetActive(false);

            // ---------------- bottom dock
            var dockCol = ArtureUiKit.Column(_safe, "Dock", _m.Gap * 0.8f);
            _dock = (RectTransform)dockCol.transform;
            _dock.anchorMin = _dock.anchorMax = new Vector2(0.5f, 0f);
            _dock.pivot = new Vector2(0.5f, 0f);
            _dockGroup = dockCol.gameObject.AddComponent<CanvasGroup>();
            ArtureUiKit.FitHeight(dockCol);

            var activity = ArtureUiKit.Panel(_dock, ArtureUiTheme.PanelSunken, _m.Radius, "ActivityPill");
            activity.raycastTarget = false;
            _activityGroup = activity.gameObject.AddComponent<CanvasGroup>();
            var actRow = activity.gameObject.AddComponent<HorizontalLayoutGroup>();
            actRow.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)(_m.Gap * 0.5f), (int)(_m.Gap * 0.5f));
            actRow.spacing = _m.Gap * 0.6f;
            actRow.childAlignment = TextAnchor.MiddleLeft;
            actRow.childControlWidth = actRow.childControlHeight = true;
            actRow.childForceExpandWidth = actRow.childForceExpandHeight = false;
            _activityIcon = ArtureUiKit.Icon(activity.transform, IconKind.Sparkle, ArtureUiTheme.Accent, _m.Small);
            _activityText = ArtureUiKit.Label(activity.transform, "", _m.Small, ArtureUiTheme.TextPrimary);
            _activityText.maxVisibleLines = 1;
            ArtureUiKit.Flex(_activityText, 1f);
            _activityGroup.alpha = 0f;

            _voice = new VoiceWidget(_dock, _m, true);

            var controlsCard = ArtureUiKit.Panel(_dock, ArtureUiTheme.Panel, _m.Radius, "ControlsCard");
            var cc = controlsCard.gameObject.AddComponent<VerticalLayoutGroup>();
            cc.padding = new RectOffset((int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f));
            cc.childControlWidth = cc.childControlHeight = true;
            cc.childForceExpandWidth = true;
            cc.childForceExpandHeight = false;
            _controls = new ControlBarWidget(controlsCard.transform, _m, actions, true, ToggleMenu);

            // ---------------- more menu
            // Catcher and menu share a parent so the menu (last sibling) stays above the catcher.
            var catcher = ArtureUiKit.Image(_safe, new Color(0, 0, 0, 0.001f), null, "MenuCatcher");
            catcher.raycastTarget = true;
            _menuCatcher = catcher.rectTransform;
            ArtureUiKit.Stretch(_menuCatcher);
            catcher.gameObject.AddComponent<Button>().onClick.AddListener(CloseMenu);
            catcher.gameObject.SetActive(false);

            var menu = ArtureUiKit.Panel(_safe, ArtureUiTheme.PanelRaised, _m.Radius, "MoreMenu");
            _menu = menu.rectTransform;
            _menu.anchorMin = _menu.anchorMax = new Vector2(1f, 0f);
            _menu.pivot = new Vector2(1f, 0f);
            var mc = menu.gameObject.AddComponent<VerticalLayoutGroup>();
            mc.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)_m.Gap, (int)_m.Gap);
            mc.spacing = _m.Gap * 0.6f;
            mc.childControlWidth = mc.childControlHeight = true;
            mc.childForceExpandWidth = true;
            mc.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(menu);
            _menu.sizeDelta = new Vector2(_m.ButtonHeight * 5.6f, 0f);
            var logRow = ArtureUiKit.Row(_menu, "LogRow", _m.Gap);
            ArtureUiKit.Icon(logRow.transform, IconKind.Camera, ArtureUiTheme.TextPrimary, _m.IconSize * 0.85f);
            ArtureUiKit.Flex(ArtureUiKit.Label(logRow.transform, "Snapshot log", _m.Body, ArtureUiTheme.TextPrimary), 1f);
            _menuLogging = ArtureSwitch.Create(logRow.transform, _m);
            _menuLogging.Toggled += on => _actions.SetLogging?.Invoke(on);
            ArtureButton.Create(_menu, _m, ButtonStyle.Ghost, IconKind.Note, "Add a note", () => { CloseMenu(); _actions.NoteHint?.Invoke(); });
            ArtureButton.Create(_menu, _m, ButtonStyle.Danger, IconKind.Stop, "End procedure", () => { CloseMenu(); _confirm.Show(); });
            menu.gameObject.SetActive(false);

            // ---------------- sheet (pre-start / summary)
            _sheetScrim = ArtureUiKit.Image(_canvasGo.transform, ArtureUiTheme.Scrim, null, "SheetScrim");
            _sheetScrim.raycastTarget = true;
            ArtureUiKit.Stretch(_sheetScrim.rectTransform);
            _sheetScrimGroup = _sheetScrim.gameObject.AddComponent<CanvasGroup>();
            _sheetScrim.transform.SetSiblingIndex(0);

            var sheet = ArtureUiKit.Panel(_safe, ArtureUiTheme.Panel, _m.Radius * 1.2f, "Sheet");
            _sheet = sheet.rectTransform;
            _sheet.anchorMin = _sheet.anchorMax = new Vector2(0.5f, 0f);
            _sheet.pivot = new Vector2(0.5f, 0f);
            var sc = sheet.gameObject.AddComponent<VerticalLayoutGroup>();
            sc.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)(_m.Padding * 0.6f), (int)_m.Padding);
            sc.spacing = _m.Gap;
            sc.childControlWidth = sc.childControlHeight = true;
            sc.childForceExpandWidth = true;
            sc.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(sheet);
            var handle = ArtureUiKit.Panel(_sheet, ArtureUiTheme.Track, 6f, "Handle");
            handle.raycastTarget = false;
            var hle = handle.gameObject.AddComponent<LayoutElement>();
            hle.minHeight = hle.preferredHeight = 10f;
            hle.minWidth = hle.preferredWidth = 120f;
            hle.flexibleWidth = 0f;
            sc.childAlignment = TextAnchor.UpperCenter;
            _sheetBody = (RectTransform)ArtureUiKit.Column(_sheet, "SheetBody", 0f).transform;
            _preStart = new PreStartWidget(_sheetBody, _m, actions, false);
            _summary = new SummaryWidget(_sheetBody, _m, actions);

            // ---------------- overlays
            _confirm = new ConfirmDialogWidget(_canvasGo.transform, _m, "End this procedure?", "Everything done so far stays in the log.", "End", () => _actions.EndConfirmed?.Invoke());
            _toast = new ToastWidget(_canvasGo.transform, _m);
            _toast.Root.anchorMin = _toast.Root.anchorMax = new Vector2(1f, 1f);
            _toast.Root.pivot = new Vector2(1f, 1f);

            HideAllImmediate();
            Relayout(true);
        }

        // ------------------------------------------------------------------ IProcedureView

        public void Render(ProcedureViewModel vm)
        {
            var state = vm.State;
            _canvas.enabled = state != ProcedureState.Idle || _shownState != ProcedureState.Idle;

            switch (state)
            {
                case ProcedureState.Proposed:
                    _preStart.Root.gameObject.SetActive(true);
                    _summary.Root.gameObject.SetActive(false);
                    _preStart.Render(vm);
                    ShowRunning(false);
                    ShowSheet(true);
                    break;

                case ProcedureState.Running:
                    _header.Render(vm, _shownState == ProcedureState.Running);
                    _list.Render(vm);
                    _controls.Render(vm);
                    if (_menuLogging.IsOn != vm.Logging) _menuLogging.Set(vm.Logging, false);
                    ShowSheet(false);
                    ShowRunning(true);
                    if (vm.Current != _shownStep)
                    {
                        if (_listExpanded) _list.ScrollToCurrent(vm.Current, _shownStep >= 0);
                        if (_shownStep >= 0) UiMotion.Scale(_top, 0.985f, 1f, ArtureUiTheme.NormalSeconds); // subtle "step changed" pulse
                    }
                    break;

                case ProcedureState.Summary:
                    _preStart.Root.gameObject.SetActive(false);
                    _summary.Root.gameObject.SetActive(true);
                    _summary.Render(vm);
                    CloseMenu();
                    _confirm.Hide();
                    ShowRunning(false);
                    ShowSheet(true);
                    break;

                default:
                    CloseMenu();
                    _confirm.Hide();
                    ShowRunning(false);
                    ShowSheet(false);
                    _listExpanded = false;
                    break;
            }

            _shownState = state;
            _shownStep = state == ProcedureState.Running ? vm.Current : -1;
        }

        public void Tick(VoiceState voice, ProcedureViewModel vm)
        {
            Relayout(false);
            PositionToast();
            _voice.Tick(voice);
            _toast.Tick();
            if (vm != null && vm.State == ProcedureState.Running) _header.SetElapsed(vm.DurationText);
            if (_activityHideAt > 0f && Time.unscaledTime > _activityHideAt)
            {
                _activityHideAt = -1f;
                UiMotion.Fade(_activityGroup, 0f);
            }
            UpdateKeyboardLift();
            // Idle: switch the canvas off once every fade has finished (zero draw cost when no procedure is open).
            if (_shownState == ProcedureState.Idle && _canvas.enabled && _sheetScrimGroup.alpha <= 0.01f && _topGroup.alpha <= 0.01f
                && !_sheet.gameObject.activeSelf && !_toast.Root.gameObject.activeSelf)
                _canvas.enabled = false;
        }

        public void PushActivity(ActivityItem item)
        {
            if (item == null) return;
            _activityText.text = item.Text;
            _activityIcon.Kind = item.InProgress ? IconKind.Spinner : IconKind.Check;
            _activityIcon.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.Success;
            if (!item.InProgress) _activityIcon.rectTransform.localRotation = Quaternion.identity;
            UiMotion.Fade(_activityGroup, 1f, ArtureUiTheme.FastSeconds);
            _activityHideAt = Time.unscaledTime + (item.InProgress ? 6f : 2.8f);
        }

        public void ShowToast(ToastKind kind, string text)
        {
            _canvas.enabled = true;
            _toast.Show(kind, text);
        }

        public void SetCaptureHidden(bool hidden) => _canvasGo.SetActive(!hidden);

        public void Dispose()
        {
            _summary.ReleaseTextures();
            if (_canvasGo != null) Object.Destroy(_canvasGo);
        }

        // ------------------------------------------------------------------ visibility

        private void ShowRunning(bool show)
        {
            SetGroup(_topGroup, show);
            SetGroup(_dockGroup, show);
            if (!show) CloseMenu();
        }

        private void ShowSheet(bool show)
        {
            bool wasShown = _sheet.gameObject.activeSelf;
            SetGroup(_sheetScrimGroup, show);
            if (show)
            {
                _sheet.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_sheet);
                if (!wasShown)
                {
                    float h = _sheet.rect.height;
                    UiMotion.Tween(_sheet, "slide", ArtureUiTheme.NormalSeconds, k => _sheet.anchoredPosition = new Vector2(0f, Mathf.Lerp(-h - 40f, _sheetLift, k)));
                }
            }
            else if (wasShown)
            {
                float h = _sheet.rect.height;
                UiMotion.Tween(_sheet, "slide", ArtureUiTheme.FastSeconds, k => _sheet.anchoredPosition = new Vector2(0f, Mathf.Lerp(_sheetLift, -h - 40f, k)),
                    () => _sheet.gameObject.SetActive(false));
            }
        }

        private static void SetGroup(CanvasGroup g, bool show)
        {
            g.blocksRaycasts = show;
            g.interactable = show;
            if (show && !g.gameObject.activeSelf) g.gameObject.SetActive(true);
            UiMotion.Fade(g, show ? 1f : 0f, ArtureUiTheme.FastSeconds);
        }

        private void HideAllImmediate()
        {
            _topGroup.alpha = _dockGroup.alpha = _sheetScrimGroup.alpha = 0f;
            _topGroup.blocksRaycasts = _dockGroup.blocksRaycasts = _sheetScrimGroup.blocksRaycasts = false;
            _sheet.gameObject.SetActive(false);
            _canvas.enabled = false;
        }

        private void ToggleList()
        {
            _listExpanded = !_listExpanded;
            _expandIcon.Kind = _listExpanded ? IconKind.ChevronUp : IconKind.ChevronDown;
            float max = Mathf.Min(_list.ContentHeight, _safe.rect.height * 0.42f);
            if (_listExpanded)
            {
                _list.Root.gameObject.SetActive(true);
                UiMotion.Tween(_list.Root, "height", ArtureUiTheme.NormalSeconds, k => _list.SetViewportHeight(Mathf.Lerp(0f, max, k)));
                _list.ScrollToCurrent(_shownStep, false);
            }
            else
            {
                float from = _list.Root.rect.height;
                UiMotion.Tween(_list.Root, "height", ArtureUiTheme.FastSeconds, k => _list.SetViewportHeight(Mathf.Lerp(from, 0f, k)),
                    () => _list.Root.gameObject.SetActive(false));
            }
        }

        private void ToggleMenu()
        {
            bool open = !_menu.gameObject.activeSelf;
            _menu.gameObject.SetActive(open);
            _menuCatcher.gameObject.SetActive(open);
            if (open)
            {
                _menuCatcher.SetAsLastSibling();
                _menu.SetAsLastSibling();
                UiMotion.Scale(_menu, 0.92f, 1f, ArtureUiTheme.FastSeconds);
            }
        }

        private void CloseMenu()
        {
            _menu.gameObject.SetActive(false);
            _menuCatcher.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ layout

        private void Relayout(bool force)
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            if (!force && screen == _lastScreen && safe == _lastSafe) return;
            _lastScreen = screen;
            _lastSafe = safe;
            if (screen.x <= 0 || screen.y <= 0) return;

            _scaler.matchWidthOrHeight = screen.x > screen.y ? 1f : 0f; // short side = 1080 units in both orientations
            _safe.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
            _safe.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();

            float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float width = Mathf.Min(_safe.rect.width - Margin * 2f, MaxContentWidth);
            float debugInset = ConvoAIDebugOverlay.TopInsetPixels / scale;

            _top.sizeDelta = new Vector2(width, _top.sizeDelta.y);
            _top.anchoredPosition = new Vector2(0f, -(Margin + debugInset));
            _dock.sizeDelta = new Vector2(width, _dock.sizeDelta.y);
            _dock.anchoredPosition = new Vector2(0f, Margin);
            _sheet.sizeDelta = new Vector2(Mathf.Min(_safe.rect.width, MaxContentWidth + Margin * 2f), _sheet.sizeDelta.y);
            _menu.anchoredPosition = new Vector2(-Margin - Mathf.Max(0f, (_safe.rect.width - Margin * 2f - width) * 0.5f), Margin + _m.ButtonHeight * 1.6f + _m.Gap * 2f);
            _debugInset = debugInset;
        }

        private float _debugInset;

        /// <summary>Toast sits just below the top card while running, otherwise near the top edge.</summary>
        private void PositionToast()
        {
            float top = Margin + _debugInset + (_shownState == ProcedureState.Running ? _top.rect.height + _m.Gap : 0f);
            float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float safeTopInset = (Screen.height - Screen.safeArea.yMax) / scale;
            _toast.Root.anchoredPosition = new Vector2(-Margin, -(top + safeTopInset));
        }

        private void UpdateKeyboardLift()
        {
            float lift = 0f;
            if (_shownState == ProcedureState.Proposed && TouchScreenKeyboard.visible)
            {
                float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
                lift = TouchScreenKeyboard.area.height / scale;
            }
            if (Mathf.Abs(lift - _sheetLift) < 1f) return;
            _sheetLift = lift;
            if (_sheet.gameObject.activeSelf) _sheet.anchoredPosition = new Vector2(0f, lift);
        }
    }
}
```

### S37 — VR spatial layout + lazy follower

- **Prerequisite**: S36 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/UI/ProcedureHudSpatial.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Arture.Procedures
{
    /// <summary>
    /// Head-locked-lazy world-space panels for VR/MR headsets (also usable on a phone for testing).
    /// Left: procedure panel (header, estimate, chips, source, step header, windowed step list, AI activity,
    /// AI assistant voice card, controls). Right: toast panel ("Capturing POV Snapshot for AI").
    /// Works with XR controller rays (TrackedDeviceGraphicRaycaster) and touch/mouse (GraphicRaycaster).
    /// </summary>
    public sealed class ProcedureHudSpatial : IProcedureView
    {
        private const float PanelWidth = 640f;
        private const float UnitsToMeters = 0.0011f;

        private readonly UiMetrics _m = UiMetrics.Spatial;
        private readonly ProcedureViewActions _actions;
        private readonly GameObject _panelGo, _toastGo;
        private readonly Canvas _panelCanvas;
        private readonly CanvasGroup _panelGroup;
        private readonly RectTransform _panel;

        private readonly GameObject _proposedSection, _runningSection, _summarySection;
        private readonly PreStartWidget _preStart;
        private readonly TextMeshProUGUI _runTitle, _estimate, _statusChip, _difficultyChip, _source;
        private readonly Image _statusChipBg;
        private readonly GameObject _sourceRow;
        private readonly StepHeaderWidget _header;
        private readonly StepListWidget _list;
        private readonly ActivityWidget _activity;
        private readonly VoiceWidget _voiceRunning, _voiceProposed;
        private readonly ControlBarWidget _controls;
        private readonly SummaryWidget _summary;
        private readonly ConfirmDialogWidget _confirm;
        private readonly ToastWidget _toast;
        private readonly SpatialFollower _panelFollower;

        private ProcedureState _shownState = ProcedureState.Idle;
        private int _shownStep = -1;
        private readonly System.Collections.Generic.List<ActivityItem> _activityItems = new System.Collections.Generic.List<ActivityItem>();

        public ProcedureHudSpatial(Transform parent, ProcedureViewActions actions)
        {
            _actions = actions;
            var cam = SpatialFollower.ResolveCamera();

            // ---------------- procedure panel canvas
            _panelGo = CreateWorldCanvas(parent, "Procedure Panel (Spatial)", new Vector2(PanelWidth, 1600f), cam, out _panelCanvas);
            _panelFollower = _panelGo.AddComponent<SpatialFollower>();
            _panelFollower.YawOffsetDegrees = -32f;
            _panelFollower.Distance = 0.9f;
            _panelFollower.Height = -0.08f;

            var panel = ArtureUiKit.Panel(_panelGo.transform, ArtureUiTheme.Panel, _m.Radius, "Panel");
            _panel = panel.rectTransform;
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.sizeDelta = new Vector2(PanelWidth, 0f);
            _panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            var col = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)_m.Padding, (int)_m.Padding);
            col.spacing = _m.Gap;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(panel);

            // Proposed
            var proposed = ArtureUiKit.Column(_panel, "Proposed", _m.Gap);
            _proposedSection = proposed.gameObject;
            _preStart = new PreStartWidget(proposed.transform, _m, actions, true);
            _voiceProposed = new VoiceWidget(proposed.transform, _m, false);

            // Running
            var running = ArtureUiKit.Column(_panel, "Running", _m.Gap);
            _runningSection = running.gameObject;
            var head = ArtureUiKit.Row(running.transform, "Head", _m.Gap, TextAnchor.MiddleLeft);
            ArtureUiKit.Icon(head.transform, IconKind.Tools, ArtureUiTheme.Accent, _m.Title * 1.5f);
            _runTitle = ArtureUiKit.Label(head.transform, "", _m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _runTitle.maxVisibleLines = 2;
            ArtureUiKit.Flex(_runTitle, 1f);

            var est = ArtureUiKit.Row(running.transform, "Estimate", _m.Gap * 0.6f);
            ArtureUiKit.Icon(est.transform, IconKind.Clock, ArtureUiTheme.Accent, _m.Body * 1.1f);
            _estimate = ArtureUiKit.Label(est.transform, "", _m.Body, ArtureUiTheme.TextPrimary);
            _estimate.textWrappingMode = TextWrappingModes.NoWrap;

            var chips = ArtureUiKit.Row(running.transform, "Chips", _m.Gap * 0.6f);
            _statusChip = ArtureUiKit.Chip(chips.transform, _m, IconKind.Check, "Running", ArtureUiTheme.Success, out _statusChipBg);
            _difficultyChip = ArtureUiKit.Chip(chips.transform, _m, IconKind.Gauge, "", ArtureUiTheme.Warning, out _);

            var src = ArtureUiKit.Row(running.transform, "Source", _m.Gap * 0.6f, TextAnchor.UpperLeft);
            _sourceRow = src.gameObject;
            ArtureUiKit.Icon(src.transform, IconKind.Document, ArtureUiTheme.TextSecondary, _m.Small * 1.2f);
            var srcCol = ArtureUiKit.Column(src.transform, "SourceText", 0f);
            ArtureUiKit.Flex(srcCol, 1f);
            ArtureUiKit.Label(srcCol.transform, "Knowledge Source:", _m.Caption, ArtureUiTheme.TextSecondary);
            _source = ArtureUiKit.Label(srcCol.transform, "", _m.Small, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _source.maxVisibleLines = 1;

            ArtureUiKit.Divider(running.transform);
            _header = new StepHeaderWidget(running.transform, _m, true, true);
            _list = new StepListWidget(running.transform, _m, actions, (_m.RowHeight + _m.Gap * 0.3f) * 5f);
            ArtureUiKit.Divider(running.transform);
            _activity = new ActivityWidget(running.transform, _m, 3, true);
            _voiceRunning = new VoiceWidget(running.transform, _m, false);
            _controls = new ControlBarWidget(running.transform, _m, actions, false, () => _confirm.Show());

            // Summary
            var summary = ArtureUiKit.Column(_panel, "Summary", _m.Gap);
            _summarySection = summary.gameObject;
            _summary = new SummaryWidget(summary.transform, _m, actions);

            // Confirm dialog covers the panel only
            _confirm = new ConfirmDialogWidget(_panel, _m, "End this procedure?", "Everything done so far stays in the log.", "End", () => _actions.EndConfirmed?.Invoke());
            _confirm.Root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            // ---------------- toast canvas (to the right of view)
            _toastGo = CreateWorldCanvas(parent, "Procedure Toast (Spatial)", new Vector2(560f, 200f), cam, out _);
            var toastFollower = _toastGo.AddComponent<SpatialFollower>();
            toastFollower.YawOffsetDegrees = 26f;
            toastFollower.Distance = 0.95f;
            toastFollower.Height = 0.02f;
            toastFollower.Anchor = new Vector2(0.5f, 0.5f);
            _toast = new ToastWidget(_toastGo.transform, _m);
            _toast.Root.anchorMin = _toast.Root.anchorMax = _toast.Root.pivot = new Vector2(0f, 0.5f);

            SetSection(ProcedureState.Idle);
            _panelGroup.alpha = 0f;
            _panelGo.SetActive(false);
        }

        private static GameObject CreateWorldCanvas(Transform parent, string name, Vector2 size, Camera cam, out Canvas canvas)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.sortingOrder = 300;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f; // crisp text at arm's length
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * UnitsToMeters;
            return go;
        }

        // ------------------------------------------------------------------ IProcedureView

        public void Render(ProcedureViewModel vm)
        {
            var state = vm.State;
            bool visible = state != ProcedureState.Idle;
            if (visible && !_panelGo.activeSelf)
            {
                _panelGo.SetActive(true);
                _panelFollower.SnapToView();
                UiMotion.Fade(_panelGroup, 1f);
                UiMotion.Scale(_panel, 0.96f, 1f);
            }
            else if (!visible && _panelGo.activeSelf)
            {
                _confirm.Hide();
                UiMotion.Fade(_panelGroup, 0f, ArtureUiTheme.FastSeconds, () => { if (_shownState == ProcedureState.Idle) _panelGo.SetActive(false); });
            }

            if (visible) SetSection(state);

            switch (state)
            {
                case ProcedureState.Proposed:
                    _preStart.Render(vm);
                    break;
                case ProcedureState.Running:
                    _runTitle.text = vm.Title;
                    _estimate.text = $"Estimated Time: <color=#FF8A1F><b>{vm.Estimate}</b></color>";
                    _statusChip.text = vm.Busy ? "Logging…" : "Running";
                    _statusChipBg.color = new Color(ArtureUiTheme.Success.r, ArtureUiTheme.Success.g, ArtureUiTheme.Success.b, 0.14f);
                    _difficultyChip.text = vm.Difficulty;
                    _sourceRow.SetActive(!string.IsNullOrWhiteSpace(vm.KnowledgeSource));
                    _source.text = vm.KnowledgeSource;
                    _header.Render(vm, _shownState == ProcedureState.Running);
                    _list.Render(vm);
                    _controls.Render(vm);
                    if (vm.Current != _shownStep) _list.ScrollToCurrent(vm.Current, _shownStep >= 0);
                    break;
                case ProcedureState.Summary:
                    _confirm.Hide();
                    _summary.Render(vm);
                    break;
            }

            _shownState = state;
            _shownStep = state == ProcedureState.Running ? vm.Current : -1;
        }

        public void Tick(VoiceState voice, ProcedureViewModel vm)
        {
            _toast.Tick();
            if (!_panelGo.activeSelf) return;
            if (_shownState == ProcedureState.Running)
            {
                _voiceRunning.Tick(voice);
                if (vm != null) _header.SetElapsed(vm.DurationText);
            }
            else if (_shownState == ProcedureState.Proposed)
            {
                _voiceProposed.Tick(voice);
            }
        }

        public void PushActivity(ActivityItem item)
        {
            if (item == null) return;
            if (_activityItems.Count > 0 && _activityItems[_activityItems.Count - 1].InProgress) _activityItems.RemoveAt(_activityItems.Count - 1);
            _activityItems.Add(item);
            if (_activityItems.Count > 6) _activityItems.RemoveAt(0);
            _activity.Render(_activityItems);
        }

        public void ShowToast(ToastKind kind, string text) => _toast.Show(kind, text);

        public void SetCaptureHidden(bool hidden)
        {
            // In VR the panels are in the rendered frame; hide them so the snapshot shows the work, not the UI.
            if (_panelGo != null) _panelCanvas.enabled = !hidden;
            if (_toastGo != null) _toastGo.GetComponent<Canvas>().enabled = !hidden;
        }

        public void Dispose()
        {
            _summary.ReleaseTextures();
            if (_panelGo != null) Object.Destroy(_panelGo);
            if (_toastGo != null) Object.Destroy(_toastGo);
        }

        private void SetSection(ProcedureState state)
        {
            _proposedSection.SetActive(state == ProcedureState.Proposed);
            _runningSection.SetActive(state == ProcedureState.Running);
            _summarySection.SetActive(state == ProcedureState.Summary);
        }
    }

    /// <summary>
    /// Keeps a world-space canvas at a comfortable spot relative to the head and only re-centres it when the user
    /// turns away (lazy follow), so it never swims with small head motion. Faces the user, upright.
    /// </summary>
    public sealed class SpatialFollower : MonoBehaviour
    {
        public float YawOffsetDegrees;
        public float Distance = 0.9f;
        public float Height = -0.05f;
        /// <summary>Pivot of the canvas to place at the target point (default: top-centre of the panel at eye height).</summary>
        public Vector2 Anchor = new Vector2(0.5f, 0.78f);
        public float RecenterAngle = 38f;
        public float RecenterDistance = 0.6f;
        public float Smoothing = 6f;

        private float _targetYaw;
        private Vector3 _targetHead;
        private bool _initialized;

        public static Camera ResolveCamera()
        {
            if (Camera.main != null) return Camera.main;
            return FindAnyObjectByType<Camera>();
        }

        public void SnapToView()
        {
            var cam = ResolveCamera();
            if (cam == null) return;
            Retarget(cam.transform);
            Apply(1f);
        }

        private void LateUpdate()
        {
            var cam = ResolveCamera();
            if (cam == null) return;
            var head = cam.transform;
            if (!_initialized) { Retarget(head); Apply(1f); return; }

            float yaw = head.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(_targetYaw, yaw)) > RecenterAngle || Vector3.Distance(_targetHead, head.position) > RecenterDistance)
                Retarget(head);
            Apply(1f - Mathf.Exp(-Smoothing * Time.unscaledDeltaTime));

            var canvas = GetComponent<Canvas>();
            if (canvas != null && canvas.worldCamera != cam) canvas.worldCamera = cam;
        }

        private void Retarget(Transform head)
        {
            _targetYaw = head.eulerAngles.y;
            _targetHead = head.position;
            _initialized = true;
        }

        private void Apply(float t)
        {
            var rot = Quaternion.Euler(0f, _targetYaw + YawOffsetDegrees, 0f);
            Vector3 point = _targetHead + rot * Vector3.forward * Distance + Vector3.up * Height;

            var rt = (RectTransform)transform;
            Vector3 size = new Vector3(rt.rect.width * rt.lossyScale.x, rt.rect.height * rt.lossyScale.y, 0f);
            Quaternion face = Quaternion.LookRotation(Flat(point - _targetHead), Vector3.up);
            Vector3 pivotOffset = face * new Vector3((rt.pivot.x - Anchor.x) * size.x, (rt.pivot.y - Anchor.y) * size.y, 0f);
            Vector3 pos = point + pivotOffset;

            transform.position = Vector3.Lerp(transform.position, pos, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, face, t);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }
    }
}
```

### S38 — Editor menu: Tools ▸ Arture ▸ Procedure Layout

- **Prerequisite**: S37 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Editor/ProcedureLayoutMenu.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using Arture.Procedures;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Arture ▸ Procedure Layout: choose which procedure HUD to show (stored in PlayerPrefs, also applies to device
/// builds made from this Editor only via the default). Use "Spatial (VR)" to test the headset layout on a phone/Editor.
/// </summary>
public static class ProcedureLayoutMenu
{
    private const string Root = "Tools/Arture/Procedure Layout/";

    [MenuItem(Root + "Auto (VR when a headset is running)", false, 10)]
    private static void Auto() => Set(0);

    [MenuItem(Root + "Mobile AR", false, 11)]
    private static void Mobile() => Set(1);

    [MenuItem(Root + "Spatial (VR panels)", false, 12)]
    private static void Spatial() => Set(2);

    [MenuItem(Root + "Auto (VR when a headset is running)", true)]
    private static bool AutoCheck() { Menu.SetChecked(Root + "Auto (VR when a headset is running)", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 0); return true; }

    [MenuItem(Root + "Mobile AR", true)]
    private static bool MobileCheck() { Menu.SetChecked(Root + "Mobile AR", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 1); return true; }

    [MenuItem(Root + "Spatial (VR panels)", true)]
    private static bool SpatialCheck() { Menu.SetChecked(Root + "Spatial (VR panels)", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 2); return true; }

    private static void Set(int value)
    {
        PlayerPrefs.SetInt(ProcedureHud.LayoutPrefKey, value);
        PlayerPrefs.Save();
        if (Application.isPlaying && ProcedureController.Instance != null)
            ProcedureController.Instance.SetLayoutMode(ProcedureController.Instance.LayoutMode); // rebuilds the HUD now
    }
}
```

### S39 — Knowledge sync: back up procedure summaries

- **Prerequisite**: S38 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Scripts/ArtureKnowledgeSync.cs`
- **Action**: Replace block (edit U-AKS-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Procedure summaries written to the offline store are backed up like field notes.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```csharp
        notesSink.Configure("backend.knowledge-records", NotesSourceId);
```

**replace with**

```csharp
        notesSink.Configure("backend.knowledge-records", NotesSourceId, Arture.Procedures.ProcedureController.KnowledgeSourceId);
```

### S40 — EditMode test assembly

- **Prerequisite**: S39 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Tests/Editor/Arture.Procedures.Tests.asmdef`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```json
{
    "name": "Arture.Procedures.Tests",
    "rootNamespace": "Arture.Procedures.Tests",
    "references": [
        "Arture.Procedures.Core",
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner"
    ],
    "includePlatforms": [
        "Editor"
    ],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [
        "nunit.framework.dll",
        "Newtonsoft.Json.dll"
    ],
    "autoReferenced": false,
    "defineConstraints": [
        "UNITY_INCLUDE_TESTS"
    ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

### S41 — EditMode tests

- **Prerequisite**: S40 applied.
- **Target**: `Arture-AR-6000.4.0f1/Assets/Procedures/Tests/Editor/ProcedureCoreTests.cs`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Arture.Procedures.Tests
{
    public sealed class ProcedureCoreTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 27, 9, 0, 0, DateTimeKind.Utc);

        private static ProcedurePlan Plan(int steps)
        {
            var p = new ProcedurePlan { planId = "p", title = "Replace spindle", estimatedMinutesMin = 75, estimatedMinutesMax = 120 };
            for (int i = 0; i < steps; i++) p.steps.Add(new ProcedureStepDef { id = "s" + (i + 1), title = "Step " + (i + 1), instruction = "Do " + (i + 1) });
            return p;
        }

        private static ProcedureSession Running(int steps, List<ProcedureChange> log = null)
        {
            var s = new ProcedureSession();
            if (log != null) s.Changed += log.Add;
            Assert.IsTrue(s.Propose(Plan(steps), new OperatorInfo { name = "Asha Mehta" }, true, T0, CommandOrigin.Voice).Ok);
            Assert.IsTrue(s.Start(T0, CommandOrigin.Ui).Ok);
            return s;
        }

        [Test]
        public void Propose_IsRejectedWhileAnotherProcedureIsActive()
        {
            var s = new ProcedureSession();
            Assert.IsTrue(s.Propose(Plan(3), null, true, T0, CommandOrigin.Voice).Ok);
            var second = s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice);
            Assert.IsFalse(second.Ok);
            Assert.AreEqual("procedure_active", second.Code);
            Assert.AreEqual(3, s.Run.StepCount, "the open card is never replaced");

            s.Start(T0, CommandOrigin.Ui);
            Assert.AreEqual("procedure_active", s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void Start_ActivatesFirstStep_AndRejectsDoubleStart()
        {
            var s = Running(3);
            Assert.AreEqual(ProcedureState.Running, s.State);
            Assert.AreEqual(0, s.Run.currentStep);
            Assert.AreEqual(StepStatus.Active, s.Run.steps[0].status);
            Assert.AreEqual("already_running", s.Start(T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void CompleteCurrent_WithStaleExpectedStep_IsANoOp()
        {
            var s = Running(4);
            Assert.IsTrue(s.CompleteCurrent(0, null, "m1", T0, CommandOrigin.Ui).Ok); // tap
            var dup = s.CompleteCurrent(0, null, null, T0, CommandOrigin.Voice);       // voice said "next" for the same step
            Assert.IsFalse(dup.Ok);
            Assert.AreEqual("step_mismatch", dup.Code);
            Assert.AreEqual(1, s.Run.currentStep, "advanced exactly once");
            CollectionAssert.AreEqual(new[] { "m1" }, s.Run.steps[0].mediaIds);
        }

        [Test]
        public void CompletingLastStep_FinishesWithoutWrappingBackToSkippedSteps()
        {
            var log = new List<ProcedureChange>();
            var s = Running(4, log);
            s.GoTo(2, T0, CommandOrigin.Ui);                       // skip steps 1-2
            Assert.AreEqual(StepStatus.Skipped, s.Run.steps[0].status);
            Assert.AreEqual(StepStatus.Skipped, s.Run.steps[1].status);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui); // step 3 -> 4
            var r = s.CompleteCurrent(-1, "torqued", null, T0, CommandOrigin.Ui);
            Assert.AreEqual("completed", r.Code);
            Assert.AreEqual(ProcedureState.Summary, s.State);
            Assert.AreEqual(ProcedureOutcome.Completed, s.Run.outcome);
            Assert.AreEqual(2, s.Run.CountSteps(StepStatus.Done));
            Assert.AreEqual(2, s.Run.CountSteps(StepStatus.Skipped));
            Assert.AreEqual(ProcedureChangeKind.Finished, log[log.Count - 1].Kind);
        }

        [Test]
        public void GoBack_ResetsLeftStepToPending_AndCompletingRevisitedStepContinuesForward()
        {
            var s = Running(4);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui); // 1 done, now 2
            s.GoTo(0, T0, CommandOrigin.Voice);                      // back to 1
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[1].status);
            Assert.AreEqual(StepStatus.Active, s.Run.steps[0].status);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui);
            Assert.AreEqual(1, s.Run.currentStep, "continues at the first unfinished step after the revisited one");
        }

        [Test]
        public void GoTo_OutOfRange_AndSameStep()
        {
            var s = Running(3);
            Assert.AreEqual("out_of_range", s.GoTo(5, T0, CommandOrigin.Voice).Code);
            Assert.AreEqual("unchanged", s.GoTo(0, T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void Cancel_FromRunning_ShowsSummary_AndKeepsUntouchedStepsPending()
        {
            var s = Running(4);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui);
            var r = s.Cancel("shift ended", T0, CommandOrigin.Ui);
            Assert.AreEqual("cancelled", r.Code);
            Assert.AreEqual(ProcedureState.Summary, s.State);
            Assert.AreEqual(ProcedureOutcome.Cancelled, s.Run.outcome);
            Assert.AreEqual(StepStatus.Done, s.Run.steps[0].status);
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[1].status);
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[3].status);
            Assert.IsTrue(s.CloseSummary(T0, CommandOrigin.Ui).Ok);
            Assert.AreEqual(ProcedureState.Idle, s.State);
        }

        [Test]
        public void Cancel_FromProposed_DismissesWithoutSummary()
        {
            var s = new ProcedureSession();
            s.Propose(Plan(3), null, true, T0, CommandOrigin.Voice);
            Assert.AreEqual("dismissed", s.Cancel(null, T0, CommandOrigin.Ui).Code);
            Assert.AreEqual(ProcedureState.Idle, s.State);
            Assert.IsTrue(s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice).Ok, "a new procedure can be proposed after dismissing");
        }

        [Test]
        public void SettingsAndNotes()
        {
            var s = Running(2);
            Assert.AreEqual("unchanged", s.SetScreenshotLogging(true, T0, CommandOrigin.Ui).Code);
            Assert.IsTrue(s.SetScreenshotLogging(false, T0, CommandOrigin.Ui).Ok);
            Assert.IsFalse(s.Run.screenshotLogging);
            Assert.AreEqual("invalid_title", s.SetTitle("   ", T0, CommandOrigin.Ui).Code);
            Assert.IsTrue(s.SetTitle("Replace spindle (unit B)", T0, CommandOrigin.Ui).Ok);
            Assert.IsTrue(s.AddNote("Clamp bolt was loose", T0, CommandOrigin.Voice).Ok);
            Assert.AreEqual(1, s.Run.CountNotes());
        }

        [Test]
        public void Transcript_IsCappedAndTaggedWithStep()
        {
            var s = Running(2);
            for (int i = 0; i < ProcedureSession.MaxTranscriptLines + 25; i++) s.AddTranscript("user", "line " + i, T0);
            Assert.AreEqual(ProcedureSession.MaxTranscriptLines, s.Run.transcript.Count);
            Assert.AreEqual(0, s.Run.transcript[0].stepIndex);
        }

        [Test]
        public void Store_RoundTrips_ResumesRecentRun_AndAbandonsOldOnes()
        {
            string root = Path.Combine(Path.GetTempPath(), "arture-proc-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ProcedureRunStore(root);
                var s = Running(3);
                s.CompleteCurrent(-1, "ok", null, T0, CommandOrigin.Ui);
                store.Save(s.Run);
                store.SaveMedia(s.Run.runId, "a.jpg", new byte[] { 1, 2, 3 });

                var old = Running(2).Run;
                old.updatedAtUtc = T0 - TimeSpan.FromDays(3);
                store.Save(old);

                var resumable = store.FindResumable(T0 + TimeSpan.FromMinutes(5));
                Assert.IsNotNull(resumable);
                Assert.AreEqual(s.Run.runId, resumable.runId);
                Assert.AreEqual(1, resumable.currentStep);
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, store.ReadMedia(s.Run.runId, "a.jpg"));

                var abandoned = store.Load(old.runId);
                Assert.AreEqual(ProcedureOutcome.Abandoned, abandoned.outcome);
                Assert.IsTrue(store.PendingUploads().Exists(r => r.runId == old.runId), "abandoned runs still upload");

                var resumed = new ProcedureSession();
                Assert.IsTrue(resumed.OfferResume(resumable, T0).Ok);
                Assert.IsTrue(resumed.Run.resumable);
                Assert.AreEqual("resumed", resumed.Start(T0, CommandOrigin.Ui).Code);
                Assert.AreEqual(1, resumed.Run.currentStep, "resume continues where it stopped");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public void Parser_ClampsAndValidatesModelInput()
        {
            var args = JObject.Parse(@"{
              'title': 'Replace the spindle',
              'difficulty': 'expert',
              'estimated_minutes_min': '20',
              'steps': [
                { 'title': 'Power off', 'instruction': 'Isolate the machine', 'visual': 'ALERT' },
                { 'instruction': 'Loosen clamp', 'component': 'impeller' },
                { 'title': 'Unknown part', 'instruction': 'x', 'component': 'FluxCapacitor', 'direction': 'sideways' },
                'garbage',
                {}
              ]}");
            bool ok = ProcedurePlanParser.TryParse(args, n => n.Equals("impeller", StringComparison.OrdinalIgnoreCase) ? "Impeller" : null,
                out var plan, out var error, out var warnings);
            Assert.IsTrue(ok, error);
            Assert.AreEqual(3, plan.steps.Count);
            Assert.AreEqual(StepVisual.Alert, plan.steps[0].visual);
            Assert.AreEqual("Loosen clamp", plan.steps[1].title, "missing title falls back to instruction");
            Assert.AreEqual("Impeller", plan.steps[1].component);
            Assert.IsNull(plan.steps[2].component);
            Assert.IsNull(plan.steps[2].direction);
            Assert.AreEqual("Intermediate", plan.difficulty);
            Assert.AreEqual(20, plan.estimatedMinutesMin);
            Assert.GreaterOrEqual(plan.estimatedMinutesMax, plan.estimatedMinutesMin);
            Assert.GreaterOrEqual(warnings.Count, 3);

            Assert.IsFalse(ProcedurePlanParser.TryParse(JObject.Parse("{'title':'x','steps':[]}"), null, out _, out _, out _));
            Assert.IsFalse(ProcedurePlanParser.TryParse(JObject.Parse("{'steps':[{'title':'a'}]}"), null, out _, out _, out _));
        }
    }
}
```

### S42 — Backend: schemas + persistence

- **Prerequisite**: S41 applied.
- **Target**: `arture-appsite/src/lib/procedure-runs.ts`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```ts
import { GridFSBucket } from "mongodb";
import { Readable } from "node:stream";
import { z } from "zod";
import { ApiError } from "./api";
import { getArtureDb } from "./db";

/**
 * Procedure runs recorded by field devices (Unity ProcedureController).
 * Runs: collection arture_procedure_runs (one document per runId, last-writer-wins on updatedAtUtc).
 * Snapshots: GridFS bucket arture_procedure_media (one file per mediaId, idempotent).
 */
export const procedureRunsCollection = "arture_procedure_runs";
export const procedureMediaBucket = "arture_procedure_media";
export const procedureMediaMaxBytes = 5 * 1024 * 1024;

const hex32 = z.string().regex(/^[a-f0-9]{32}$/i, "Expected a 32-character hex id.");
const isoDate = z.coerce.date().refine((d) => !Number.isNaN(d.getTime()), "Invalid date.");
const str = (max: number) => z.string().max(max);
const optStr = (max: number) => z.string().max(max).nullish();
const count = (max: number) => z.number().int().min(0).max(max);

const stepDefSchema = z.object({
  id: optStr(40),
  title: str(140),
  instruction: str(600).nullish(),
  component: optStr(120),
  visual: optStr(20),
  caution: optStr(300),
  direction: optStr(20),
});

const planSchema = z.object({
  planId: optStr(64),
  title: str(140),
  machineName: optStr(140),
  assetCode: optStr(64),
  knowledgeSource: optStr(200),
  estimatedMinutesMin: count(100_000).default(0),
  estimatedMinutesMax: count(100_000).default(0),
  difficulty: optStr(40),
  steps: z.array(stepDefSchema).min(1).max(50),
});

const operatorSchema = z.object({
  name: optStr(140),
  phone: optStr(40),
  corporationCode: optStr(64),
  corporationName: optStr(140),
  factoryCode: optStr(64),
  factoryName: optStr(140),
  taskType: optStr(40),
}).nullish();

const stepRecordSchema = z.object({
  index: count(100),
  status: z.enum(["Pending", "Active", "Done", "Skipped"]),
  startedAtUtc: isoDate.nullish(),
  completedAtUtc: isoDate.nullish(),
  notes: z.array(str(600)).max(50).default([]),
  mediaIds: z.array(str(64)).max(50).default([]),
});

const snapshotSchema = z.object({
  mediaId: hex32,
  stepIndex: count(100),
  kind: z.enum(["step_log", "query"]),
  capturedAtUtc: isoDate,
  fileName: optStr(120),
  width: count(10_000).default(0),
  height: count(10_000).default(0),
  caption: optStr(300),
  uploaded: z.boolean().optional(),
});

const transcriptLineSchema = z.object({
  role: z.enum(["user", "assistant", "system"]),
  text: str(4_000),
  atUtc: isoDate,
  stepIndex: count(100),
});

export const procedureRunSchema = z.object({
  schemaVersion: z.number().int().min(1).max(10).default(1),
  runId: hex32,
  plan: planSchema,
  title: str(140),
  operatorInfo: operatorSchema,
  screenshotLogging: z.boolean().default(true),
  state: z.enum(["Idle", "Proposed", "Running", "Summary"]),
  outcome: z.enum(["None", "Completed", "Cancelled", "Abandoned"]),
  currentStep: count(100).default(0),
  resumable: z.boolean().optional(),
  cancelReason: optStr(400),
  createdAtUtc: isoDate,
  startedAtUtc: isoDate.nullish(),
  endedAtUtc: isoDate.nullish(),
  updatedAtUtc: isoDate,
  steps: z.array(stepRecordSchema).max(50),
  snapshots: z.array(snapshotSchema).max(200).default([]),
  transcript: z.array(transcriptLineSchema).max(500).default([]),
  uploadState: optStr(20),
}).superRefine((run, ctx) => {
  if (run.outcome === "None") ctx.addIssue({ code: "custom", path: ["outcome"], message: "Only ended runs are accepted." });
  if (run.steps.length !== run.plan.steps.length) ctx.addIssue({ code: "custom", path: ["steps"], message: "steps must match plan.steps." });
});
export type ProcedureRunInput = z.infer<typeof procedureRunSchema>;
export const procedureRunIngestSchema = z.object({ run: procedureRunSchema });

export const procedureMediaSchema = z.object({
  runId: hex32,
  mediaId: hex32,
  stepIndex: count(100),
  kind: z.enum(["step_log", "query"]),
  capturedAt: isoDate,
  contentType: z.literal("image/jpeg"),
  width: count(10_000).default(0),
  height: count(10_000).default(0),
  caption: optStr(300),
  dataBase64: z.string().min(8).max(Math.ceil((procedureMediaMaxBytes * 4) / 3) + 8),
});
export type ProcedureMediaInput = z.infer<typeof procedureMediaSchema>;

let indexes: Promise<unknown> | undefined;
function ensureIndexes() {
  indexes ??= (async () => {
    const db = await getArtureDb();
    await Promise.all([
      db.collection(procedureRunsCollection).createIndex({ runId: 1 }, { unique: true }),
      db.collection(procedureRunsCollection).createIndex({ corporationCode: 1, factoryCode: 1, endedAtUtc: -1 }),
      db.collection(`${procedureMediaBucket}.files`).createIndex({ "metadata.mediaId": 1 }, { unique: true }),
    ]);
  })().catch((error: unknown) => { indexes = undefined; throw error; });
  return indexes;
}

export type ProcedureRunApplyResult = "applied" | "stale";

/** Upserts a run; an older copy (by updatedAtUtc) never overwrites a newer one. */
export async function upsertProcedureRun(run: ProcedureRunInput): Promise<ProcedureRunApplyResult> {
  await ensureIndexes();
  const col = (await getArtureDb()).collection(procedureRunsCollection);
  const now = new Date();
  const fields = {
    ...run,
    corporationCode: run.operatorInfo?.corporationCode?.toUpperCase() ?? null,
    factoryCode: run.operatorInfo?.factoryCode?.toUpperCase() ?? null,
    assetCode: run.plan.assetCode ?? null,
    workerName: run.operatorInfo?.name ?? null,
    stepsDone: run.steps.filter((s) => s.status === "Done").length,
    stepsTotal: run.steps.length,
    receivedAt: now,
  };
  try {
    const result = await col.updateOne(
      { runId: run.runId, $or: [{ updatedAtUtc: { $lte: run.updatedAtUtc } }, { updatedAtUtc: { $exists: false } }] },
      { $set: fields, $setOnInsert: { firstReceivedAt: now } },
      { upsert: true }
    );
    return result.matchedCount + result.upsertedCount > 0 ? "applied" : "stale";
  } catch (error) {
    // A newer copy exists: the filter missed and the upsert collided with the unique runId index.
    if ((error as { code?: number }).code === 11000) return "stale";
    throw error;
  }
}

export type ProcedureMediaStoreResult = "stored" | "duplicate";

/** Stores one JPEG snapshot. Re-sending the same mediaId is a no-op. */
export async function storeProcedureMedia(input: ProcedureMediaInput): Promise<ProcedureMediaStoreResult> {
  await ensureIndexes();
  const db = await getArtureDb();
  const existing = await db.collection(`${procedureMediaBucket}.files`).findOne({ "metadata.mediaId": input.mediaId }, { projection: { _id: 1 } });
  if (existing) return "duplicate";

  const bytes = Buffer.from(input.dataBase64, "base64");
  if (bytes.length > procedureMediaMaxBytes) throw new ApiError(413, "Snapshot is too large.");
  if (bytes.length < 4 || bytes[0] !== 0xff || bytes[1] !== 0xd8 || bytes[2] !== 0xff) throw new ApiError(400, "Snapshot is not a JPEG image.");

  const bucket = new GridFSBucket(db, { bucketName: procedureMediaBucket });
  const stream = bucket.openUploadStream(`${input.runId}/${input.mediaId}.jpg`, {
    metadata: {
      runId: input.runId,
      mediaId: input.mediaId,
      stepIndex: input.stepIndex,
      kind: input.kind,
      capturedAt: input.capturedAt,
      contentType: input.contentType,
      width: input.width,
      height: input.height,
      caption: input.caption ?? null,
    },
  });
  try {
    await new Promise<void>((resolve, reject) => { stream.once("error", reject); stream.once("finish", resolve); Readable.from(bytes).pipe(stream); });
  } catch (error) {
    await bucket.delete(stream.id).catch(() => undefined);
    if ((error as { code?: number }).code === 11000) return "duplicate"; // concurrent retry won the race
    throw error;
  }
  return "stored";
}
```

### S43 — Backend: POST /api/device/procedure-runs

- **Prerequisite**: S42 applied.
- **Target**: `arture-appsite/src/app/api/device/procedure-runs/route.ts`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```ts
import { NextResponse } from "next/server";
import { ApiError, apiError } from "@/lib/api";
import { requireIngestKey } from "@/lib/ingest";
import { procedureRunIngestSchema, upsertProcedureRun } from "@/lib/procedure-runs";

export const runtime = "nodejs";

/** Field devices upload an ended procedure run (Unity ProcedureRunUploader). Idempotent; older copies are ignored. */
export async function POST(request: Request) {
  try {
    requireIngestKey(request);
    let body: unknown;
    try {
      body = await request.json();
    } catch {
      throw new ApiError(400, "Body must be JSON.");
    }
    const { run } = procedureRunIngestSchema.parse(body);
    const result = await upsertProcedureRun(run);
    return NextResponse.json({ ok: true, runId: run.runId, result });
  } catch (error) {
    return apiError(error);
  }
}
```

### S44 — Backend: POST /api/device/procedure-media

- **Prerequisite**: S43 applied.
- **Target**: `arture-appsite/src/app/api/device/procedure-media/route.ts`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```ts
import { NextResponse } from "next/server";
import { ApiError, apiError } from "@/lib/api";
import { requireIngestKey } from "@/lib/ingest";
import { procedureMediaSchema, storeProcedureMedia } from "@/lib/procedure-runs";

export const runtime = "nodejs";

/** Field devices upload one procedure snapshot (JPEG, base64). Idempotent by mediaId. */
export async function POST(request: Request) {
  try {
    requireIngestKey(request);
    let body: unknown;
    try {
      body = await request.json();
    } catch {
      throw new ApiError(400, "Body must be JSON.");
    }
    const media = procedureMediaSchema.parse(body);
    const result = await storeProcedureMedia(media);
    return NextResponse.json({ ok: true, mediaId: media.mediaId, result });
  } catch (error) {
    return apiError(error);
  }
}
```

### S45 — Backend: Unity-generated contract fixture

- **Prerequisite**: S44 applied.
- **Target**: `arture-appsite/tests/fixtures/procedure-run.unity.json`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```json
{
  "run": {
    "schemaVersion": 1,
    "runId": "0123456789abcdef0123456789abcdef",
    "plan": {
      "planId": "5f1c2b3a4d5e6f708192a3b4c5d6e7f8",
      "title": "Replace mechanical seal",
      "machineName": "Centrifugal Water Pump",
      "assetCode": "ATR-DEMO-PUMP-001",
      "knowledgeSource": "CP-400 Manual §4.2",
      "estimatedMinutesMin": 40,
      "estimatedMinutesMax": 60,
      "difficulty": "Intermediate",
      "steps": [
        {
          "id": "s1",
          "title": "Power off & isolate",
          "instruction": "Lock out the motor supply.",
          "component": null,
          "visual": "Alert",
          "caution": "Verify zero energy.",
          "direction": null
        },
        {
          "id": "s2",
          "title": "Remove coupling guard",
          "instruction": "Unbolt the guard.",
          "component": "CouplingGuard",
          "visual": "Info",
          "caution": null,
          "direction": null
        },
        {
          "id": "s3",
          "title": "Replace seal",
          "instruction": "Fit the new seal.",
          "component": "PumpCasing",
          "visual": "PointArrow",
          "caution": null,
          "direction": "left"
        }
      ]
    },
    "title": "Replace mechanical seal",
    "operatorInfo": {
      "name": "Asha Mehta",
      "phone": "+91 90000 00001",
      "corporationCode": "CORP-ARTURE-MFG",
      "corporationName": "Arture Precision Manufacturing",
      "factoryCode": "FAC-PUNE-01",
      "factoryName": "Pune Pump Plant 01",
      "taskType": "Maintenance"
    },
    "screenshotLogging": true,
    "state": "Summary",
    "outcome": "Completed",
    "currentStep": 2,
    "resumable": false,
    "cancelReason": null,
    "createdAtUtc": "2026-11-27T09:00:00Z",
    "startedAtUtc": "2026-11-27T09:00:05Z",
    "endedAtUtc": "2026-11-27T09:20:00Z",
    "updatedAtUtc": "2026-11-27T09:20:00Z",
    "steps": [
      {
        "index": 0,
        "status": "Done",
        "startedAtUtc": "2026-11-27T09:00:05Z",
        "completedAtUtc": "2026-11-27T09:02:00Z",
        "notes": [
          "Breaker 4 locked"
        ],
        "mediaIds": [
          "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
        ]
      },
      {
        "index": 1,
        "status": "Skipped",
        "startedAtUtc": "2026-11-27T09:02:00Z",
        "completedAtUtc": null,
        "notes": [],
        "mediaIds": []
      },
      {
        "index": 2,
        "status": "Done",
        "startedAtUtc": "2026-11-27T09:03:00Z",
        "completedAtUtc": "2026-11-27T09:20:00Z",
        "notes": [],
        "mediaIds": []
      }
    ],
    "snapshots": [
      {
        "mediaId": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
        "stepIndex": 0,
        "kind": "step_log",
        "capturedAtUtc": "2026-11-27T09:02:00Z",
        "fileName": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.jpg",
        "width": 1024,
        "height": 768,
        "caption": "Power off & isolate",
        "uploaded": false
      },
      {
        "mediaId": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
        "stepIndex": 2,
        "kind": "query",
        "capturedAtUtc": "2026-11-27T09:04:00Z",
        "fileName": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb.jpg",
        "width": 1024,
        "height": 768,
        "caption": "what is this black ring",
        "uploaded": false
      }
    ],
    "transcript": [
      {
        "role": "user",
        "text": "how do I isolate it",
        "atUtc": "2026-11-27T09:00:10Z",
        "stepIndex": 0
      },
      {
        "role": "assistant",
        "text": "Switch off and lock the breaker.",
        "atUtc": "2026-11-27T09:00:12Z",
        "stepIndex": 0
      }
    ],
    "uploadState": "pending"
  }
}
```

### S46 — Backend: tests

- **Prerequisite**: S45 applied.
- **Target**: `arture-appsite/tests/procedure-runs.test.ts`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

```ts
import assert from "node:assert/strict";
import test, { after, before } from "node:test";
import { existsSync, readFileSync } from "node:fs";
import { resolve } from "node:path";
import { MongoClient, type Db } from "mongodb";
import { MongoMemoryServer } from "mongodb-memory-server";
import { closeArtureDb } from "../src/lib/db";

const ingestKey = "procedure-runs-test-ingest-key";
let mongo: MongoMemoryServer;
let client: MongoClient;
let db: Db;

before(async () => {
  const binary = resolve(".arture-test-mongo/mongod.exe");
  mongo = await MongoMemoryServer.create({ binary: existsSync(binary) ? { systemBinary: binary } : undefined });
  process.env.ARTURE_MONGODB_URI = mongo.getUri();
  process.env.ARTURE_MONGODB_DB = "arture_procedure_runs_test";
  process.env.ARTURE_ALLOW_SHARED_DATABASE = "true";
  process.env.ARTURE_AUTH_SECRET = "procedure-runs-test-secret-at-least-32-chars";
  process.env.ARTURE_INGEST_KEY = ingestKey;
  process.env.ARTURE_DEMO_MODE = "false";
  client = new MongoClient(mongo.getUri());
  db = client.db("arture_procedure_runs_test");
});
after(async () => { await closeArtureDb(); await client?.close(); await mongo?.stop(); });

const post = (path: string, body: unknown, key: string | null = ingestKey) =>
  new Request(`http://localhost${path}`, {
    method: "POST",
    headers: { "content-type": "application/json", ...(key ? { "x-arture-ingest-key": key } : {}) },
    body: typeof body === "string" ? body : JSON.stringify(body),
  });

/** Written by the Unity C# serializer (ProcedureSession + Newtonsoft), so this test guards the wire contract. */
const unityRun = () => JSON.parse(readFileSync(resolve("tests/fixtures/procedure-run.unity.json"), "utf8"));

// Smallest valid JPEG header bytes followed by padding (the server only checks the SOI marker).
const jpegBase64 = Buffer.from([0xff, 0xd8, 0xff, 0xe0, 0, 16, 74, 70, 73, 70, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xff, 0xd9]).toString("base64");

test("procedure run upload: auth, Unity contract, idempotency and last-writer-wins", async () => {
  const { POST } = await import("../src/app/api/device/procedure-runs/route");

  assert.equal((await POST(post("/api/device/procedure-runs", unityRun(), null))).status, 401);
  assert.equal((await POST(post("/api/device/procedure-runs", unityRun(), "wrong"))).status, 401);
  assert.equal((await POST(post("/api/device/procedure-runs", "{not json"))).status, 400);

  const first = await POST(post("/api/device/procedure-runs", unityRun()));
  assert.equal(first.status, 200, await first.clone().text());
  assert.deepEqual(await first.json(), { ok: true, runId: "0123456789abcdef0123456789abcdef", result: "applied" });

  const stored = await db.collection("arture_procedure_runs").findOne({ runId: "0123456789abcdef0123456789abcdef" });
  assert.ok(stored);
  assert.equal(stored.title, "Replace mechanical seal");
  assert.equal(stored.corporationCode, "CORP-ARTURE-MFG");
  assert.equal(stored.assetCode, "ATR-DEMO-PUMP-001");
  assert.equal(stored.stepsDone, 2);
  assert.equal(stored.stepsTotal, 3);
  assert.equal(stored.steps[1].status, "Skipped");
  assert.ok(stored.endedAtUtc instanceof Date);

  // Replaying the same copy is accepted (retry after timeout).
  assert.equal((await (await POST(post("/api/device/procedure-runs", unityRun()))).json()).result, "applied");

  // An older copy never overwrites a newer one.
  const older = unityRun();
  older.run.updatedAtUtc = "2020-01-01T00:00:00Z";
  older.run.title = "stale title";
  assert.equal((await (await POST(post("/api/device/procedure-runs", older))).json()).result, "stale");
  assert.equal((await db.collection("arture_procedure_runs").findOne({ runId: "0123456789abcdef0123456789abcdef" }))?.title, "Replace mechanical seal");

  // Runs that never ended are rejected.
  const open = unityRun();
  open.run.outcome = "None";
  assert.equal((await POST(post("/api/device/procedure-runs", open))).status, 400);

  const mismatch = unityRun();
  mismatch.run.steps.pop();
  assert.equal((await POST(post("/api/device/procedure-runs", mismatch))).status, 400);
});

test("procedure media upload: stores JPEG once, rejects non-JPEG", async () => {
  const { POST } = await import("../src/app/api/device/procedure-media/route");
  const body = {
    runId: "0123456789abcdef0123456789abcdef",
    mediaId: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    stepIndex: 0,
    kind: "step_log",
    capturedAt: "2026-11-27T09:02:00Z",
    contentType: "image/jpeg",
    width: 1024,
    height: 768,
    caption: "Power off & isolate",
    dataBase64: jpegBase64,
  };

  assert.equal((await POST(post("/api/device/procedure-media", body, null))).status, 401);
  const first = await POST(post("/api/device/procedure-media", body));
  assert.equal(first.status, 200, await first.clone().text());
  assert.equal((await first.json()).result, "stored");
  assert.equal((await (await POST(post("/api/device/procedure-media", body))).json()).result, "duplicate");
  assert.equal(await db.collection("arture_procedure_media.files").countDocuments({ "metadata.mediaId": body.mediaId }), 1);

  const png = { ...body, mediaId: "cccccccccccccccccccccccccccccccc", dataBase64: Buffer.from([0x89, 0x50, 0x4e, 0x47, 1, 2, 3, 4]).toString("base64") };
  assert.equal((await POST(post("/api/device/procedure-media", png))).status, 400);
  assert.equal((await POST(post("/api/device/procedure-media", { ...body, mediaId: "short" }))).status, 400);
});
```

### S47 — Backend: add test to npm test

- **Prerequisite**: S46 applied.
- **Target**: `arture-appsite/package.json`
- **Action**: Replace block (edit B-PKG-1). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Run the new backend test with npm test.
- **Postcondition**: the file contains the `replace` text and no longer contains the `find` text.

**find**

```json
tests/device-sync.test.ts tests/knowledge.test.ts
```

**replace with**

```json
tests/device-sync.test.ts tests/procedure-runs.test.ts tests/knowledge.test.ts
```

### S48 — Memory chunk 04

- **Prerequisite**: S47 applied.
- **Target**: `Arture-AR-6000.4.0f1/Memory/04-PROCEDURE-MODE.md`
- **Action**: Create (the file must not exist, unless its content already equals the payload).
- **Postcondition**: the file exists with exactly this content.

````markdown
# 04 — Procedure / Operation Mode (guided multi-step jobs)

> **Scope**: `Assets/Procedures/**`; the pinned-focus API in `Assets/Scripts/MachineInteraction.cs`; instruction providers in `Assets/ConvoAI/ConvoAIMicPermissionStarter.cs`; `TopInsetPixels` in `Assets/ConvoAI/ConvoAIDebugOverlay.cs`; `RealtimeConversationManager.SendUserImageAsync` / `SendContextAsync` / `HasToolsInFlight` / `SessionReady`.
> **Update Rule**: if you change procedure states, tools, prompts, persistence, the upload contract or the HUD layouts, update this file.

---

## 1. Flow

```text
"How do I replace the seal?"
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
| `Core/ProcedureRunStore.cs` | `persistentDataPath/procedure_runs/<runId>/run.json` plus `media/*.jpg`, written atomically. Also handles resume detection, abandon and housekeeping. |
| `Core/*.asmdef` | `Arture.Procedures.Core` with `noEngineReferences`: no Unity APIs are allowed in the core. |
| `Services/PovCaptureService.cs` | Captures a single frame with the HUD hidden. Single-flight; downsized JPEG, 1024 px at quality 72. `ExternalProvider` is the hook for headset passthrough cameras. |
| `Services/ProcedureRunUploader.cs` | Uploads snapshots first, then the run, to arture-appsite. Retries every 45 s. Mutates the **live** run object when the run is on screen. |
| `Runtime/ProcedureController.cs` | The only mutator, behind one `SemaphoreSlim` gate. Owns the tools, persistence, pinned focus, narration, reconnect recap, transcript, activity feed and knowledge record. `ProcedureBootstrap` adds it to the voice-assistant GameObject. |
| `Runtime/ProcedurePrompt.cs` | Rules P1–P9, the live state block, the recap, the narration request and the tool schemas. |
| `UI/*` | Procedural UGUI with no prefabs. `ProcedureHud` picks the layout. `ProcedureHudMobile` covers phone AR; `ProcedureHudSpatial` covers VR (world-space, lazy follow, XR ray and touch). Shared widgets live in `ProcedureWidgets.cs`, and the kit, icons and theme are generated at runtime. |
| `Editor/ProcedureLayoutMenu.cs` | **Tools ▸ Arture ▸ Procedure Layout**: Auto, Mobile AR or Spatial (VR panels). |
| `Tests/Editor/ProcedureCoreTests.cs` | EditMode tests for the state machine, parser and store. |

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
   - A Q&A answer covers it temporarily; `ClearAnswer` restores it.
   - Component tours are refused while a step is pinned.
   - The controller re-applies the focus every second if the machine was placed after the step started.
5. **The vision tool sends the image item before the tool output.** `capture_pov_snapshot` awaits `SendUserImageAsync` inside its handler, so the model sees the image when it continues.
6. **Snapshots never contain our UI.** `PovCaptureService.CaptureVisibilityChanged` disables both HUD layouts, and `ConvoAIDebugOverlay` skips `OnGUI` while `IsCapturing` is set. Visibility is restored in a `finally` block.
7. **Persistence after every change**, written atomically; the transcript is saved at most every 5 s. A run left Running is offered for resume within 24 h, and closed as `Abandoned` after that.
8. **Offline-first logging.** Ended runs stay on the device until the server accepts them. `local_only` means no backend is configured. The backend is idempotent: snapshots by `mediaId`, runs by `runId` with last-writer-wins on `updatedAtUtc`.
9. **The views are pure renderers.** They render a full `ProcedureViewModel` on every change and never read the session directly, and the title input is never overwritten while focused.

---

## 4. Where to butt in

- **Steps from your own SOP library instead of the AI**: build a `ProcedurePlan` and call `ProcedureController.Instance.Session.Propose(...)`. To go through the same gate, add a public method on the controller modeled on `ProposeAsync`.
- **Headset passthrough snapshots** (Quest PCA, Android XR): set `PovCaptureService.ExternalProvider` to return a JPEG `PovFrame`.
- **Layout**: set `ProcedureController.SetLayoutMode` or the PlayerPrefs key `arture.procedure.layout` (0 = auto, 1 = mobile, 2 = spatial). Auto selects spatial when an `XRDisplaySubsystem` is running.
- **New voice commands**: add a spec in `ProcedurePrompt.AllSpecs`, a handler in `ProcedureController.RegisterTools`, and a rule line in `ProcedurePrompt.Rules`.
- **Backend**: `POST /api/device/procedure-runs` and `POST /api/device/procedure-media` (arture-appsite, `x-arture-ingest-key`). The run JSON is the `ProcedureRunLog` serialized by Newtonsoft and wrapped as `{ "run": … }`.
````

### S49 — App Memory index row

- **Prerequisite**: S48 applied.
- **Target**: `Arture-AR-6000.4.0f1/Memory/00-META-ECOSYSTEM.md`
- **Action**: Replace block (edit M-APP-00). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Index the new Memory chunk.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```markdown
| **[`03-RAG-VECTOR-KNOWLEDGE-ENGINE.md`](./03-RAG-VECTOR-KNOWLEDGE-ENGINE.md)** | `RagConfig.cs`, `RagConversationBridge.cs`, `RagLocalCache.cs`, `RagLocalIndex.cs`, `IBulkExportProvider.cs`, `Qdrant` / `Pinecone` / `Supabase` / `LocalAsset` providers, Editor ingestion window. | Read/update when touching vector DB providers, embeddings, local BM25/cosine cache, `RagConfig.asset`, or document chunking. |
```

**replace with**

```markdown
| **[`03-RAG-VECTOR-KNOWLEDGE-ENGINE.md`](./03-RAG-VECTOR-KNOWLEDGE-ENGINE.md)** | `RagConfig.cs`, `RagConversationBridge.cs`, `RagLocalCache.cs`, `RagLocalIndex.cs`, `IBulkExportProvider.cs`, `Qdrant` / `Pinecone` / `Supabase` / `LocalAsset` providers, Editor ingestion window. | Read/update when touching vector DB providers, embeddings, local BM25/cosine cache, `RagConfig.asset`, or document chunking. |
| **[`04-PROCEDURE-MODE.md`](./04-PROCEDURE-MODE.md)** | `Assets/Procedures/**`: guided procedure state machine, AI procedure tools, POV snapshots, mobile AR + VR spatial HUDs, offline run log + upload. | Read/update when touching procedures, step highlighting (pinned focus), snapshots, or the procedure HUD. |
```

### S50 — App Memory: voice pipeline APIs

- **Prerequisite**: S49 applied.
- **Target**: `Arture-AR-6000.4.0f1/Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`
- **Action**: Replace block (edit M-APP-02). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Document new manager APIs and instruction providers.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```markdown
- **Transcript uploader**: batches stay at or below 400 events. Flags reset in `OnEnable`. Each conversation gets one "completed" record. The spool is retried every 60 s, and payloads rejected with a 4xx are moved to `pending_transcripts/rejected/`.
```

**replace with**

```markdown
- **Transcript uploader**: batches stay at or below 400 events. Flags reset in `OnEnable`. Each conversation gets one "completed" record. The spool is retried every 60 s, and payloads rejected with a 4xx are moved to `pending_transcripts/rejected/`.
- **App-driven conversation items** (`RealtimeConversationManager`):
  - `SendUserImageAsync(dataUrl, highDetail)` adds an `input_image` user item without requesting a response. Call it inside a tool handler so the image is in the conversation before the tool output.
  - `SendContextAsync(text, requestResponse, interruptSpeech)` adds an `input_text` user item and can optionally request a response. Never call it with a response while `HasToolsInFlight` is true.
  - `SessionReady` fires on each (re)connect.
- **Instruction providers** (`ConvoAIMicPermissionStarter`): `RegisterInstructionProvider(Func<string>)` appends text to the session instructions. `RequestSessionRefresh()` and `AgentToolRegistry.ToolsChanged` coalesce into one `session.update` per frame.
```

### S51 — Library Memory: manager APIs

- **Prerequisite**: S50 applied.
- **Target**: `ConversationalAIOpenSource/Memory/01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`
- **Action**: Replace block (edit M-LIB-01). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Library memory for the new public manager APIs.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```markdown
- **Transcript uploader**: `ConversationTranscriptUploader` keeps each batch at or below 400 events (the server cap is 500). It clears its `_flushing`/`_retrying` flags in `OnEnable`, writes at most one "completed" record per conversation, retries the spool every 60 s, and moves payloads rejected with a permanent 4xx to `pending_transcripts/rejected/` so they never block the queue. Do not use `??` on `UnityEngine.Object`.
```

**replace with**

```markdown
- **Transcript uploader**: `ConversationTranscriptUploader` keeps each batch at or below 400 events (the server cap is 500). It clears its `_flushing`/`_retrying` flags in `OnEnable`, writes at most one "completed" record per conversation, retries the spool every 60 s, and moves payloads rejected with a permanent 4xx to `pending_transcripts/rejected/` so they never block the queue. Do not use `??` on `UnityEngine.Object`.
- **App-driven conversation items** (`RealtimeConversationManager`):
  - `SendUserImageAsync(dataUrl, highDetail)` adds an `input_image` user item without requesting a response. Call it inside a tool handler so the image is in the conversation before the tool output.
  - `SendContextAsync(text, requestResponse, interruptSpeech)` adds an `input_text` user item and can optionally request a response. Never call it with a response while `HasToolsInFlight` is true.
  - `SessionReady` fires on each (re)connect.
```

### S52 — Backend Memory: endpoints

- **Prerequisite**: S51 applied.
- **Target**: `arture-appsite/Memory/03-NEXTJS-DASHBOARD-API-AND-MONGODB.md`
- **Action**: Replace block (edit M-SITE-03). The `find` text must occur exactly once (ignore CRLF/LF differences).
- **Why**: Document the procedure ingestion endpoints.
- **Postcondition**: the file contains the `replace` text (this edit inserts around the `find` text, which therefore remains).

**find**

```markdown
| `/api/device/knowledge-records` | `POST` | Device push of offline knowledge records/notes (`x-arture-ingest-key`). See §2.1. |
```

**replace with**

```markdown
| `/api/device/knowledge-records` | `POST` | Device push of offline knowledge records/notes (`x-arture-ingest-key`). See §2.1. |
| `/api/device/procedure-runs` | `POST` | Device upload of an ended procedure run, `{ run: ProcedureRunLog }` from Unity (`x-arture-ingest-key`). Validated by `procedureRunSchema` in `src/lib/procedure-runs.ts`. Upserted into `arture_procedure_runs` by `runId`, last-writer-wins on `updatedAtUtc`. Returns `{ ok, runId, result: applied|stale }`. |
| `/api/device/procedure-media` | `POST` | Device upload of one procedure snapshot (JPEG, base64). Stored in GridFS bucket `arture_procedure_media` and idempotent by `metadata.mediaId`. Returns `{ ok, mediaId, result: stored|duplicate }`. |
```

### S53 — Mirror the package change to ConversationalAIOpenSource

- **Prerequisite**: S6–S8 applied (the app copy of the manager is final).
- **Baseline fact**: on 2026-11-27 the two copies of `RealtimeConversationManager.cs` were byte-identical (verified with `diff -rq`). The only intended difference is S6–S8.
- **Pre-check** (working directory `D:\ThisPC\Documents\ArtureUnity`). Expected: `True`, meaning the open-source copy has not been edited separately since.
```powershell
(Select-String -Path 'ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs' -Pattern 'SendUserImageAsync' -Quiet) -eq $false
```
- **Action**:
```powershell
Copy-Item -LiteralPath 'Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs' -Destination 'ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs' -Force
```
- **Postcondition**: V3 returns `True`.

---

## F. Verification

Run these after S53. Unity must be **closed** for V1. V1, V2 and V3 are automated; V4–V7 are manual checks in Play mode.

### V1 — Unity compiles, and the engine EditMode tests pass (R3, R4, R7, R11, R12, R14, R15, R17)
- **Working directory**: any.
- **Command** (one line):
```powershell
& "D:\Program Files\Unity\6000.4.0f1\Editor\Unity.exe" -batchmode -projectPath "D:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1" -runTests -testPlatform EditMode -testFilter "Arture.Procedures.Tests" -testResults "$env:TEMP\arture-procedures-editmode.xml" -logFile "$env:TEMP\arture-procedures-editmode.log"; "exit=$LASTEXITCODE"
```
- **Expected**:
  - `exit=0`.
  - `Select-String -Path "$env:TEMP\arture-procedures-editmode.xml" -Pattern 'testcasecount="12"'` finds a match, along with `passed="12"` and `failed="0"`.
  - `Select-String -Path "$env:TEMP\arture-procedures-editmode.log" -Pattern "error CS"` returns nothing.
- **On failure**:
  - `exit=2` with compile errors: report the first 20 `error CS` lines from the log and the step that created the file.
  - "Multiple Unity instances" or a project lock: close Unity, delete `Arture-AR-6000.4.0f1\Temp\UnityLockfile` only if no `Unity.exe` process is running, then re-run.

### V2 — Backend tests, typecheck and lint (R14)
- **Working directory**: `D:\ThisPC\Documents\ArtureUnity\arture-appsite`.
- **Commands**:
```powershell
npx tsx --test tests/procedure-runs.test.ts tests/device-sync.test.ts
```
```powershell
npx tsc --noEmit -p .
```
```powershell
npx eslint src/lib/procedure-runs.ts src/app/api/device/procedure-runs/route.ts src/app/api/device/procedure-media/route.ts tests/procedure-runs.test.ts
```
- **Expected**:
  - The tests report `ℹ pass 4` and `ℹ fail 0`.
  - `tsc` prints nothing and exits with 0.
  - `eslint` prints nothing and exits with 0.
- **Known pre-existing failure, not caused by this guide**: `tests/water-pump.test.ts` (part of `npm test`) needs a production `next build` first.

### V3 — The package mirror is identical (R18)
- **Working directory**: `D:\ThisPC\Documents\ArtureUnity`.
- **Command**:
```powershell
(Get-FileHash Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs).Hash -eq (Get-FileHash ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\RealtimeConversationManager.cs).Hash
```
- **Expected**: `True`.

### V4 — Mobile AR flow in the Editor Play mode (R1–R12, R16, R17)

**Setup**
1. In the `arture-appsite` directory, start the backend: `npm run dev:local`. Wait for `Local Arture workspace: http://localhost:3100/login`.
2. In Unity, open `Assets/Scenes/SampleScene.unity` and choose **Tools ▸ Arture ▸ Procedure Layout ▸ Mobile AR**.
3. Use the Game view in a phone aspect, e.g. 1080×2340 portrait. Press Play and place or see the pump.
4. Use the debug overlay's **Tap to speak**, or type in its text box (both send through the same realtime session).

| # | Action | Expected |
| :--- | :--- | :--- |
| 4.1 | Say: "How do I replace the mechanical seal?" | Activity shows searching, then the **pre-start sheet** slides up: title, estimate chip, step count, difficulty, your operator name and factory, knowledge source, snapshot log switch ON, Cancel / ▶ Start. The AI says one sentence (the plan is ready); it does **not** read the steps. |
| 4.2 | Tap the title, change it, press Done/Enter. Then say "rename it to Seal swap unit B". | The edited title persists, and the voice rename updates the field. |
| 4.3 | Tap **▶ Start**. | The sheet slides away and the top card shows `STEP 1 / N`; the dock appears. The AI narrates step 1 in one or two sentences. Tapping the chevron expands the list with step 1 orange. |
| 4.4 | Tap **📷 Log & next**. | "Logging step snapshot" toast, the HUD disappears for one frame (the snapshot), then "Step 1 logged with snapshot". The header moves to step 2, step 1 shows a green ✓, the step-2 component is highlighted on the machine with a typed card ("Step 2/N · …"), and the AI narrates step 2 **once**. |
| 4.5 | Say "go back", then tap row 4 in the list. | Each action moves exactly as asked; skipped rows show the skipped badge. |
| 4.6 | Tap **Log & next** and immediately say "next". | It advances **one** step only, with no error toast. |
| 4.7 | Ask "what does the impeller do?" | The answer card covers the step highlight; after about 12 s, or when you speak again, the **step highlight and card return**. The top card and dock never change. |
| 4.8 | Ask "is this related to the noise I mentioned at step 2?" (after mentioning a noise earlier) | The AI references the earlier exchange (history). |
| 4.9 | Ask "what's that black thing on the left?" | "Capturing POV snapshot for AI" toast; the AI answers from the image. Repeat with no procedure open: the same toast appears and the answer works. |
| 4.10 | Complete the remaining steps (say "take log and proceed"). | After the last step the **summary sheet** shows: outcome badge, duration, steps done, snapshots, notes, thumbnails, then a sync chip that changes from "syncing" to "Synced to plant system". **Done** closes everything; normal Q&A works afterwards. |
| 4.11 | Start another procedure, then ask how to replace something else. | The AI says the current procedure must be finished or cancelled first, and the card is not replaced. Then ⋯ ▸ **End procedure** ▸ confirm: the summary shows "Ended at step N of M". |

**Pass**: every row behaves as described, and the Console shows no exceptions from `Arture.Procedures`.

### V5 — VR spatial layout (R13, R16)
1. Choose **Tools ▸ Arture ▸ Procedure Layout ▸ Spatial (VR panels)**. Mid-play this rebuilds immediately.
2. Repeat V4.1, V4.3, V4.4, V4.9 and V4.10.
- **Expected**:
  - A floating glass panel appears to the left and a toast panel to the right, laid out as in C.1 (VR spatial layout).
  - Buttons and list rows respond to mouse clicks in the Game view.
  - Rotating the camera less than about 38° leaves the panel in place; turning further re-centres it smoothly.
  - Snapshots (V4.4) do not contain the panels.
- Set the layout back to **Auto (VR when a headset is running)** afterwards.

### V6 — Upload and idempotency (R14)
After V4.10, in the summary or by re-opening the app, the sync chip reads **Synced to plant system**.

Then stop the backend (Ctrl+C), complete or end a second procedure, and confirm:
- the chip reads "Saved · syncing when online";
- after restarting `npm run dev:local` it changes to "Synced…" within about 45 s, provided the summary is still open or the app is still running.

### V7 — Crash safety and resume (R15)
1. Start a procedure and advance to step 3.
2. Stop Play mode (this simulates a kill).
3. Press Play again.
- **Expected**: the pre-start sheet shows a **"Resume at step 3 of N"** chip with **Discard / ▶ Resume**.
  - **Resume** continues at step 3 with steps 1–2 done.
  - **Discard** closes the run as abandoned, and it uploads.

### V8 — Docs and footprint (R18)
- **Working directory**: `D:\ThisPC\Documents\ArtureUnity`.
- **Commands**:
```powershell
git -C Arture-AR-6000.4.0f1 status --short Assets/Procedures Memory Assets/Scripts/MachineInteraction.cs Assets/ConvoAI Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs
```
```powershell
git -C arture-appsite status --short src/lib/procedure-runs.ts src/app/api/device tests package.json Memory
```
- **Expected**: only the files in §D (plus the Unity-generated `.meta` files for the new assets) appear in this guide's areas. `Memory/04-PROCEDURE-MODE.md` exists, and the three Memory edits are present.

---

## G. Failure handling and recovery

- **A replace anchor is not found (0 matches)**: the file changed since 2026-11-27. Stop that step and every later step on the same file, and report the step ID, the path and the first 3 lines of the `find` block. Do not guess a new location.
- **Unity compile error mentioning `Arture.Procedures` in `ConvoAIDebugOverlay.cs` or `ArtureKnowledgeSync.cs`**: S26/S29 were not applied. Verify their postconditions and apply them.
- **Compile error `TrackedDeviceGraphicRaycaster` not found**: XR Interaction Toolkit is missing from `Packages/manifest.json`. It was present at baseline (`com.unity.xr.interaction.toolkit` 3.4.0). Report it; do not remove the component.
- **Backend `tsx --test` fails with `ERR_MODULE_NOT_FOUND`**: run `npm install` in `arture-appsite` (this needs your approval if it changes the lockfile), then re-run V2.
- **Rollback of this guide only**:
  - Delete `Arture-AR-6000.4.0f1/Assets/Procedures`, `Memory/04-PROCEDURE-MODE.md`, the five new arture-appsite files and `tests/fixtures/procedure-run.unity.json`.
  - Revert each Replace step by swapping its `replace` text back to the `find` text.
  - Do **not** use `git checkout`/`git restore` on whole files: they contain earlier uncommitted work.

---

## H. Author validation (performed before writing this guide — not a substitute for V1–V8)

| Check | Result |
| :--- | :--- |
| All 26 replace anchors applied to scratch copies of the real files: each matched exactly once, in step order (intermediate states included) | ✅ 26/26 |
| Package runtime with S6–S8 compiled against Unity 6000.4.0f1 reference assemblies | ✅ 0 errors |
| Full `Assembly-CSharp` (all existing scripts + S9–S25, S39 edits + every new Unity file) compiled against Unity reference assemblies | ✅ 0 errors, 0 warnings in new or edited code |
| `Arture.Procedures.Core` compiled **alone** as netstandard2.1 with no Unity references, and the app compiled against it as a separate assembly | ✅ |
| `ProcedureCoreTests` (S41) compiled against Unity's `nunit.framework.dll` and executed by a reflection runner (C# 9) | ✅ 12/12 passed. Not yet run inside the Unity Test Runner: V1 does that. |
| Backend files in an isolated copy of arture-appsite: `tests/procedure-runs.test.ts` | ✅ 2/2 passed. The fixture was produced by the real C# `ProcedureSession` and Newtonsoft serializer. |
| Backend regression `tests/device-sync.test.ts`, `tsc --noEmit`, `eslint` | ✅ 2/2, 0 errors, clean |
| **Applied on 2026-11-27**: V1 in real Unity (0 compile errors, EditMode 12/12), V2 (4/4, tsc 0, eslint clean) and V3 (hashes equal) | ✅ |
| Play-mode smoke in `SampleScene`, driving the real AI tool handlers and UI paths: propose/reject/rename/start, log & next with a JPEG on disk, double-next ignored, pinned step surviving Q&A and speech, tours blocked, vision snapshot, jump/back/note, live switch to the VR spatial panel (with the XR raycaster), summary, persistence, Done | ✅ 31/31 checks, 0 procedure errors. A snapshot was inspected: the HUD and debug overlay are absent and the in-world step card is visible. |
| The smoke run found that an end-of-frame capture that never completes deadlocked every later command. **Fixed in S26**: a hard 4 s `TimeoutSeconds` makes capture return null, restore the HUD, and the procedure continues without a snapshot. | ✅ fixed and re-verified |
| A run uploaded from Unity was accepted by the live local backend (`npm run dev:local`) | ✅ (test data removed afterwards) |
| Real voice/OpenAI behaviour (V4 prompts), a device build, the VR layout on a physical headset | ❌ not performed. These are V4–V7 (manual) and D4. |

---

## I. Completion report (executor)

Report:
1. Step IDs applied (S0–S53), and any step skipped with its reason.
2. Files created and modified (compare with §D), including the generated `.meta` files.
3. V1–V8 results, with the exact counts and outputs requested above. List any manual V4/V5 row that failed, with what you observed.
4. Blockers and unresolved mismatches.

The work is **complete** only when S0–S53 are applied, V1–V3 pass, and V4–V8 are performed with every row passing. Otherwise, report it as incomplete, with the failing IDs.
