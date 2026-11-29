# Industrial XR Guided Work Instructions & Connected-Worker Platforms: Technical & Strategic Research Report

> **Document Purpose**: Deep technical and product-strategic benchmark of leading industrial VR/MR/AR guided work instruction platforms, paired with concrete **"Adopt or Morph for Arture"** architecture recommendations mapped to `Arture-AR-6000.4.0f1`, `com.convai.openai`, and `arture-appsite`.
> **Status**: Research Report (Read-only analysis; no codebase files modified).

---

## 1. Executive Summary & Strategic Thesis

The industrial XR work-instruction market is undergoing a structural reset driven by two converging forces:

1. **Legacy Platform Disruption**: Microsoft has announced an end-of-availability date of **December 31, 2026** for **Dynamics 365 Guides** and **Remote Assist**, forcing manufacturing, defense, and field-service enterprises to audit and migrate their spatial task knowledge. At the same time, high-cost optical see-through headsets (HoloLens 2 at \$3,500+) are giving way to lower-cost passthrough MR headsets (Meta Quest 3 / Android XR) and ruggedized mobile AR tablets/phones.
2. **The "Pilot Valley of Death"**: Across industry deployments, AR work instructions deliver strong single-cell ROI—**30–50% MTTR reduction**, **20–25% First-Time-Fix Rate (FTFR) improvement**, **40–50% faster onboarding**, and **30–50% fewer assembly defects**. Yet most pilots fail to scale plant-wide because of the **Authoring & ECO (Engineering Change Order) Maintenance Bottleneck**: converting heavy CAD assemblies (CATIA, SolidWorks, Creo) into decimated 3D animations and manually re-anchoring steps whenever a physical bracket or sensor moves creates unsustainable maintenance overhead.

### Where Arture Already Leapfrogs Legacy Platforms
Legacy tools treat **authoring** and **runtime assistance** as separate, rigid worlds: engineers spend hours pre-authoring linear 3D scripts, and if a technician hits an unexpected fault, the script is useless.

Arture (`Arture-AR-6000.4.0f1` + `com.convai.openai` + `arture-appsite`) already possesses a rare **AI-native, offline-capable hybrid architecture**:
- **Dual SOP Sourcing**: Stored, revision-controlled SOPs (`ProcedureLibrary` synced from `arture-appsite` via `ProcedureLibrarySync` and triggered via `Procedure_ProposeStored`) **plus** on-demand AI-synthesized procedures (`Procedure_Propose` grounded in `<0.5 ms` BM25 / `<2 ms` cosine `RagLocalCache` and `Machine_GetComponents`).
- **Interruptible, Pinned Spatial Focus**: `MachineInteraction.SetPinnedFocus` keeps the active step's `Arture/MachineFocus` highlight + inverted-hull outline + `0.27` opacity X-ray fade alive even when the technician interrupts mid-step to ask a voice question (`Machine_ShowAnswer` temporarily overlays and then restores the step focus).
- **Multimodal Vision & Offline-First Telemetry**: `PovCaptureService` (`capture_pov_snapshot`) strips both HUDs (`ProcedureHudMobile` / `ProcedureHudSpatial`) for clean VLM inspection frames, while `ProcedureRunStore` + `ProcedureRunUploader` guarantee atomic, offline-first run and media persistence.

**Strategic Thesis**: Arture should **never** copy legacy manual keyframe/CAD-rigging authoring suites. Instead, Arture should **morph** the best spatial UX primitives from D365 Guides, Vuforia, TeamViewer Frontline, Taqtile Manifest, Scope AR, Augmentir, and Tulip into **data-driven, AI-parameterized spatial behaviors** inside `ProcedureSession`, `MachineInteraction`, `WorldSpaceUI`, and `arture-appsite`.

---

## 2. Competitive Landscape Matrix

| Platform | Primary Hardware & OS | Spatial Anchoring & Tracking | Authoring Paradigm | AI & Voice Capabilities | Branching, IoT & Verification | Compliance & Audit Depth | Primary Limitation / Bottleneck |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Microsoft Dynamics 365 Guides** | HoloLens 2 (EOL / end-of-availability **Dec 31, 2026**) | QR codes, circular/object anchors, spatial anchors | PC desktop app + HoloLens spatial placement; built-in 3D Toolkit | **Copilot** conversational Q&A & procedure summarization | Question-step branching; **Power BI** via Dataverse | Dataverse session logs; lacks native 21 CFR Part 11 e-signatures | Tied to HoloLens 2 & approaching Dec 2026 end-of-availability; manual 3D placement per step |
| **PTC Vuforia (Expert Capture / Instruct / Studio)** | HoloLens 2, RealWear, iOS/Android, Magic Leap | CAD **Model Targets** (edge/line-model matching), area/image targets | **Creo Illustrate** 3D animations + no-code Expert Capture / Studio | **Step Check** (CV/AI pass-fail against CAD/trained states) | Explicit Pass/Fail logging + CV validation | Timestamped pass/fail traceability & audit reports | Heavy CAD prep pipeline; Model Target tuning (`Inlier Ratio`, `Search Length`) requires specialist skill |
| **TeamViewer Frontline (xMake / xInspect / xPick)** | Smart glasses (RealWear, Vuzix, Google Glass, HoloLens), wearables | Assisted-reality HUD overlays + barcode/QR/vision | Visual workflow builder (`Frontline Creator`) | **Voice-directed workflows** (hands-free commands & picks) | **IoT smart-tool integration** (e.g., connected torque wrenches locking step progression) | Automated quality/torque logs synced to ERP/WMS/SAP | Primarily 2D/assisted-reality HUDs on monocular glasses; weak 3D digital-twin spatialization |
| **Taqtile Manifest** | HoloLens 2, iPad/iOS, Magic Leap, DigiLens | QR/markers + **Touch Alignment** (object-free multi-point) | In-situ spatial authoring directly on equipment | AI-assisted knowledge search & fault correlation | Mandatory evidence capture (photo/video/serial/faults) | Strong **air-gapped / on-prem defense enclave** compliance & audit trails | Manual pin/step authoring on-device; high enterprise/defense licensing footprint |
| **Scope AR WorkLink** | HoloLens 2, iOS/Android, Quest, Magic Leap | **VisionLib** CAD object tracking + SLAM fallback | **WorkLink Create** (no-code 3D) + **WorkLink Assist** | **Frontline Intelligence**: AI manual-to-SOP conversion & CV task validation | CV task validation + remote expert escalation | Enterprise session & quality logs | CAD cleanup required for VisionLib line models; high authoring effort for complex assemblies |
| **Augmentir** | Tablets, phones, smart glasses (RealWear/Vuzix) | Primarily 2D/media-first with optional AR extensions | No-code digital workflow builder | **AI-native workforce intelligence**: personalizes SOP detail by worker skill/history | Conditional digital forms & skill-gated steps | Digital sign-offs, training & compliance tracking | Weak 3D spatial anchoring/X-ray compared to true MR/CAD platforms |
| **Tulip Interfaces** | Industrial touchscreens, tablets, Edge IO gateways | Primarily 2D station UI + Edge camera/vision | Composable no-code/low-code app builder (triggers & variables) | AI Copilot / vision inspection apps | **Deepest conditional branching & IIoT** (Edge IO serial/USB/network torque lockouts) | **FDA 21 CFR Part 11**, EU GMP Annex 11, ISO 13485, GAMP 5 validation packs | Not a 3D/AR spatial engine; requires station hardware & app engineering |
| **Poka** | Tablets, mobile, desktop | 2D video/photo SOPs & QR station codes | Micro-video & photo SOP authoring by frontline experts | AI search & translation | Streamlined troubleshooting trees & skills matrix | **ISO 9001** revision control, training records, shift logs | No 3D spatial twin, no closed-loop IoT tool lockouts, not built for 21 CFR Part 11 |

---

## 3. Deep Technical & UX Analysis by Focus Area

### 3.1 Spatial Tether Lines & Off-FOV Target Guidance

#### Industry State of the Art
- **Dynamics 365 Guides**: Uses a **holographic dotted tether line** connecting the floating step instruction card directly to a physical focus area or target part. When the operator turns their head or walks around a large machine so the target moves outside the narrow headset field of view (FOV), off-screen directional cues and "follow-me" card behaviors guide the operator's gaze back to the exact physical point of action.
- **Why It Matters**: In real industrial environments (e.g., walking around a skid-mounted centrifugal pump or CNC enclosure), floating UI panels and 3D highlights frequently fall outside the user's immediate frustum. Without a visual bridge between the instruction and the target part, operators lose spatial context and waste time scanning the machine.

#### Adopt or Morph for Arture
- **Current Baseline**: `WorldSpaceUI.cs` spawns a billboarding 3D card anchored above the highlighted component's bounds, while `ProcedureHudSpatial` docks at `1.05 m` distance, `-24°` yaw, and `5 cm` above eye level. On mobile AR (`ProcedureHudMobile`), the dock sits at the bottom of the screen.
- **Concrete Morph**:
  1. **Spatial Tether (`WorldSpaceUI.cs` / `MachineInteraction.cs`)**: Add a lightweight, pooled `LineRenderer` (using an unlit scrolling/dotted texture or world-space dashed shader) connecting the active `WorldSpaceUI` card—or `ProcedureHudSpatial`'s anchor edge—directly to the center/closest surface point of the pinned `MachineComponent.GameObjectRef` bounds.
  2. **Off-FOV Edge Reticle (`ProcedureHudSpatial` & `ProcedureHudMobile`)**: In `LateUpdate` when a `ProcedureSession` is `Running` and a step has a resolved `MachineComponent`, project the component's world-space center through `viewerCamera.WorldToViewportPoint`. If `z < 0` or `x/y` is outside `[0.08, 0.92]`, render a subtle directional chevron/arrow on the HUD perimeter pointing toward the target part with distance/part label (e.g., `→ Impeller`).
  3. **Zero-Authoring**: Because `MachineInteraction.SetPinnedFocus` already resolves the target `GameObjectRef` from `ProcedurePlanParser`, the tether and off-FOV indicator work automatically for both stored SOPs (`Procedure_ProposeStored`) and AI-generated ad-hoc procedures (`Procedure_Propose`).

---

### 3.2 Animated Holographic Ghost Hands, 3D Tool Paths & Torque Sequences

#### Industry State of the Art
- **Dynamics 365 Guides 3D Toolkit**: Ships a standardized library of holographic primitives—**ghost hands** (push, pull, pinch, grab poses), generic tools (wrenches, screwdrivers), directional arrows, numbered sequence markers, and hazard zones—plus **Interactable Ghosts** showing the exact target orientation when snapping/reassembling parts.
- **PTC Vuforia / Creo Illustrate**: Generates full **exploded 3D CAD animations** and "as-planned vs. as-is" overlays showing exact bolt torque sequences and disassembly paths.
- **The Trap**: Keyframing custom 3D animations per step in external tools (Creo Illustrate, Unity Timeline, Blender) is the #1 cause of the **ECO Maintenance Bottleneck**.

#### Adopt or Morph for Arture
- **Current Baseline**: `MachineInteraction.cs` applies `Arture/MachineFocus` (amber highlight + inverted-hull outline + `0.27` opacity X-ray fade on non-selected parts) and supports `Machine_SetScale`, `Machine_Rotate`, and `Machine_Translate`.
- **Concrete Morph — Parametric 3D Action Glyphs (Zero Keyframing)**:
  1. Extend `ProcedureModels.cs` (`ProcedureStep`) with optional lightweight visual-cue metadata:
     - `actionType`: `inspect | rotate_cw | rotate_ccw | pull | push | torque | disconnect | clean`
     - `sequenceIndex` / `fastenerOrder`: optional integer or array for multi-bolt/multi-part steps.
  2. Create a small, reusable prefab/procedural **3D Spatial Cue Kit** managed by `MachineInteraction.cs`:
     - Curved rotation arrows (`rotate_cw` / `rotate_ccw` / `torque`) oriented automatically along the target `MachineComponent` local axis or face normal facing the camera.
     - Linear pull/push chevrons (`pull` / `push`) animated via a simple sinusoidal shader or `Mathf.PingPong` offset along the component's outward normal.
     - Numbered floating badges (`1`, `2`, `3`...) for multi-target torque/inspection sequences.
  3. Update `ProcedurePrompt` so `Procedure_Propose` can emit `actionType` naturally from manual text (e.g., *"Torque the 4 mounting bolts clockwise"* -> `actionType: "torque"`), giving operators D365-grade motion clarity with **zero manual 3D animation authoring**.

---

### 3.3 Step Verification Triggers (Voice, Hand/Poke, VLM Vision, IoT Smart Tools)

#### Industry State of the Art
- **TeamViewer Frontline (xMake / xInspect)**: Pairs **hands-free voice confirmation** with **IoT smart-tool integration** (connected torque wrenches via Bluetooth/Wi-Fi). The workflow physically blocks progression until the wrench reports torque and rotation angle within tolerance.
- **Tulip Interfaces**: Uses **Tulip Edge IO** hardware to interface directly with Atlas Copco, Desoutter, and Ingersoll Rand controllers over serial/USB/OpenProtocol, enforcing closed-loop step lockouts.
- **PTC Vuforia Step Check**: Uses **computer vision / AI** to compare the live camera frame against the expected CAD or trained state, automatically rendering green Pass or red Fail overlays.
- **Taqtile Manifest**: Enforces **mandatory evidence capture** (photo, short video, serial scan, or fault code) before a step can be marked complete.

#### Adopt or Morph for Arture
- **Current Baseline**: Arture already has:
  - Voice confirmation (`CompleteCurrent` via OpenAI Realtime tool call, guarded by `step_mismatch` in `ProcedureSession.cs`).
  - `PovCaptureService` (`1024 px` JPEG at quality `72`, HUD-hidden, with `ExternalProvider` hook for Quest/Android XR passthrough cameras).
  - `capture_pov_snapshot` (`SendUserImageAsync` before tool output so the VLM sees the image).
- **Concrete Morph — 3-Tier Verification Architecture**:
  1. **Step Outcome & Evidence Policy (`ProcedureModels.cs`)**: Add `StepOutcome` (`Passed`, `Failed`, `Skipped`, `NeedsReview`) and an optional `verificationMode` (`manual | photo_required | vlm_check | iot_telemetry`) on `ProcedureStep`.
  2. **VLM "Step Check" Mode (`ProcedureController.cs` + `PovCaptureService`)**: When a step has `verificationMode == vlm_check` (or when the technician says *"check my work"*), `Log & Next` captures a clean POV frame via `PovCaptureService`, sends it with a structured prompt (*"Verify against step instruction: [instruction]. Reply PASS or FAIL with 1-sentence reason"*), and logs the VLM verdict + snapshot into `ProcedureRunLog`. Unlike Vuforia Step Check, this requires **no per-part CV model training**.
  3. **Pluggable IoT / Smart-Tool Verification Hook (`IStepVerificationProvider`)**: Define a clean C# interface in `Assets/Procedures/Services/` (keeping `Arture.Procedures.Core` Unity-free) that can subscribe to BLE/MQTT/REST tool telemetry (e.g., torque wrench Nm + angle, digital multimeter, or PLC tag via `arture-appsite`). When active, `ProcedureSession` can hold step completion until `IStepVerificationProvider` emits a `Verified` event (with an explicit supervisor override path).

---

### 3.4 Conditional Branching SOPs & Skill-Adaptive Flows

#### Industry State of the Art
- **Tulip Interfaces**: Composable trigger/variable engine—any measurement, pass/fail toggle, or sensor reading can branch the operator to a completely different sub-workflow or repair app.
- **Dynamics 365 Guides**: Question-step cards let operators tap/gaze-select an observation (e.g., *"Temperature > 80°C?"*) to jump to a diagnostic branch.
- **Augmentir**: AI-native dynamic personalization—automatically expands verbose sub-steps for novice workers while collapsing them to concise checklists for senior technicians based on historical performance and skill matrices.

#### Adopt or Morph for Arture
- **Current Baseline**: `ProcedureModels.cs` models `ProcedurePlan.steps` as a flat linear array, though `ProcedureSession.GoTo` already supports non-linear jumps to any step index.
- **Concrete Morph**:
  1. **Lightweight DAG Schema (`ProcedureModels.cs` & `ProcedureSession.cs`)**: Add optional `branches` to `ProcedureStep`:
     ```json
     "branches": [
       { "label": "Seal Damaged (Fail)", "condition": "fail", "nextStepId": "step_replace_seal" },
       { "label": "Needs Full Overhaul", "condition": "escalate", "nextProcedureKey": "pump_overhaul_v2" }
     ]
     ```
     Keep `Arture.Procedures.Core` pure C# so `ProcedureSession.EvaluateBranch(condition)` and `GoToStepId(id)` remain 100% EditMode-testable.
  2. **Conversational + UI Branching**: When a step has branches, `ProcedureHudMobile` / `ProcedureHudSpatial` renders compact decision pills (e.g., `Pass` / `Fail -> Repair`) instead of a single `Log & Next` button, **and** the OpenAI Realtime model can trigger the branch naturally via voice (*"The bearing is pitted"* -> calls `Procedure_Branch(condition: "fail")`).
  3. **Skill-Adaptive Narration (`ProcedurePrompt.cs`)**: Leverage `arture.worker` (`WorkerName` / worker profile from `arture-appsite`) to pass a `skillLevel` hint (`novice | standard | expert`) into `ProcedurePrompt` so the AI voice narrator automatically gives richer tool/safety context to novices and terse confirmations to experts—capturing Augmentir's core value without authoring duplicate SOPs.

---

### 3.5 Persistent Spatial Notes & Shift-to-Shift Pins

#### Industry State of the Art
- **Taqtile Manifest**: Allows technicians to drop **persistent 3D spatial pins** (notes, photos, voice memos, fault alerts) locked directly to physical coordinates on equipment. The next shift sees those pins anchored to the exact valve, flange, or housing where the previous technician left them.
- **Poka**: Focuses on shift-to-shift troubleshooting logs and peer-to-peer knowledge sharing tied to machine stations.

#### Adopt or Morph for Arture
- **Current Baseline**: `ArtureKnowledgeSync.cs` already exposes the `save_field_note` voice tool, which writes field notes to the offline `RagLocalCache` and syncs them to `arture-appsite` as a backup sink. However, these notes are currently **text-only in RAG**, not visually pinned onto the 3D digital twin.
- **Concrete Morph — Spatial Field Pins**:
  1. **Extend `save_field_note` Schema**: Add optional `component` (resolved against `MachineProfile` components), `severity` (`info | warning | alert`), and `attachSnapshot` (boolean, triggering `PovCaptureService`).
  2. **Persist & Sync via `arture-appsite`**: Store spatial pins per `assetCode` alongside `component` + optional local `Vector3` offset + `workerName` + `createdAtUtc` + `resolvedAtUtc`.
  3. **Render on Twin (`MachineInteraction.cs` + `WorldSpaceUI.cs`)**: When a machine twin is loaded, render small, unobtrusive 3D pin badges (`WorldSpaceMessageIcon` already has `info`, `warning`, `alert`, `direction`!) anchored to the target `MachineComponent`. Tapping or asking *"Are there any field notes on the bearing housing?"* opens the pin's note, author, timestamp, and photo—and lets the next shift mark it resolved.

---

### 3.6 ISO / FDA 21 CFR Part 11 / OSHA Audit Trails & Air-Gapped Resilience

#### Industry State of the Art
- **Tulip Interfaces**: Purpose-built for **FDA 21 CFR Part 11**, **EU GMP Annex 11**, and **ISO 13485**—enforcing immutable, timestamped audit trails of every variable, step sign-off, and app revision, plus role-based electronic signatures.
- **Taqtile Manifest**: Engineered for **air-gapped defense enclaves** (zero public cloud, local/tactical edge servers, strict data sovereignty) with mandatory step evidence capture.

#### Adopt or Morph for Arture
- **Current Baseline**: Arture already has strong foundations:
  - Offline-first `ProcedureRunStore` (`persistentDataPath/procedure_runs/<runId>/run.json` + `media/*.jpg`, atomic writes).
  - Idempotent `ProcedureRunUploader` (`mediaId` and `runId` with last-writer-wins on `updatedAtUtc`).
  - Worker identification (`arture.identify` -> `arture.worker`) and stored SOP revision tracking (`procedureKey`, `revision`, `updatedAt` in `ProcedureLibrarySync`).
- **Concrete Morph**:
  1. **Tamper-Evident Run Integrity (`ProcedureRunStore.cs`)**: On transition to `Summary` (completion/abandonment), compute a SHA-256 hash over each captured `media/*.jpg` and the canonical `run.json` payload, storing `integritySha256` and `mediaHashes[]` in `ProcedureRunLog`.
  2. **Audit-Ready Actor & Revision Stamp**: Ensure every `ProcedureStepRecord` captures `actorId` / `workerName`, `startedAtUtc`, `completedAtUtc`, `outcome` (`Passed`/`Failed`/`Skipped`), `planRevision`, and `deviceId`. For regulated customers, add an optional **Electronic Sign-Off** step at `Summary` (PIN / badge / voice-confirmed operator attestation) before `Done`.
  3. **True Air-Gapped / Edge Mode**: Arture's **Mode A** (`LocalAsset` RAG + offline `ProcedureLibrary` cache + `ProcedureRunStore`) already runs without `arture-appsite` connectivity. To serve defense/classified or zero-internet plants, support pointing `websiteApiBaseUrl` and the Realtime relay to a **local LAN/edge container** running `arture-appsite` + local/private LLM/VLM endpoints, with zero external DNS calls.

---

## 4. Enterprise ROI Benchmarks & Legacy Bottleneck Analysis

### Verified Enterprise ROI Metrics
Across published industrial AR work-instruction deployments (manufacturing assembly, MRO, and field service):
- **Mean Time to Repair (MTTR)**: **-30% to -50%** reduction by replacing paper manuals/2D PDFs with spatially registered 3D guidance.
- **First-Time-Fix Rate (FTFR)**: **+20% to +25%** improvement for junior technicians executing complex procedures without tier-3 escalation.
- **Onboarding & Training Velocity**: **-40% to -50%** reduction in new-hire ramp-up time.
- **Assembly Scrap, Rework & Sequence Errors**: **-30% to -50%** reduction when sequence/torque verification is enforced.

### The 4 Legacy Failure Modes (And How Arture Avoids Them)

| Legacy Failure Mode | Root Cause in Legacy Platforms | Arture's Architectural Advantage & Next Step |
| :--- | :--- | :--- |
| **1. Authoring & ECO Maintenance Trap** | Heavy CAD decimation, manual 3D rigging, and brittle per-step spatial scripts break whenever a part moves. | **Advantage**: `Procedure_Propose` synthesizes SOPs from live RAG manuals + `MachineProfile` component bounds. **Next**: Parametric 3D action glyphs instead of manual keyframes. |
| **2. Hardware Ergonomics & Optical vs. Passthrough Tradeoffs** | HoloLens 2 (\$3,500+, Dec 2026 EOL) vs. Quest 3 (\$500–\$1,000, passthrough lux washout & SLAM drift in uniform/vibrating rooms). | **Advantage**: Arture already ships dual layouts (`ProcedureHudMobile` for rugged phones/tablets + `ProcedureHudSpatial` for XR headsets). **Next**: Keep mobile AR as the primary 8-hour shift workhorse and XR headsets for hands-free complex MRO bursts. |
| **3. Plant Connectivity Dead Zones** | Cloud-only SaaS apps fail in basements, shielded cleanrooms, and remote field sites. | **Advantage**: Offline-first `ProcedureLibrary`, `<2 ms` `RagLocalCache`, and atomic `ProcedureRunStore` queuing. **Next**: Optional LAN/edge `arture-appsite` deployment. |
| **4. Rigid Scripts vs. Real-World Faults** | Linear checklists cannot answer *"Why is this gasket pitted?"* mid-procedure. | **Advantage**: `SetPinnedFocus` + `RealtimeConversationManager` + `PovCaptureService` let technicians ask anything mid-step and resume seamlessly. **Next**: Formalize conditional branching in `ProcedureSession`. |

---

## 5. Prioritized Product & Engineering Roadmap for Arture

### Phase 1 — High-Impact Spatial & Workflow Wins (`P0`, 1–2 Sprints)
1. **Spatial Tether & Off-FOV Reticle (`WorldSpaceUI.cs`, `ProcedureHudSpatial`, `ProcedureHudMobile`)**:
   - Connect the active `WorldSpaceUI` / HUD to the pinned `MachineComponent` with a subtle dotted `LineRenderer` tether and add a screen-edge directional indicator when the target part is out of view.
2. **Pass/Fail Step Outcomes & VLM "Step Check" (`ProcedureModels.cs`, `ProcedureController.cs`, `PovCaptureService`)**:
   - Add `StepOutcome` (`Passed`, `Failed`, `Skipped`) to `ProcedureStepRecord`.
   - Allow `Log & Next` or voice (*"verify this step"*) to run a structured VLM pass/fail check on the clean `PovCaptureService` frame and log the verdict.
3. **Spatial Field Pins (`ArtureKnowledgeSync.cs`, `MachineInteraction.cs`, `arture-appsite`)**:
   - Upgrade `save_field_note` to accept `component`, `severity`, and optional `PovCaptureService` snapshot, rendering persistent shift-to-shift pins on the 3D machine twin.

### Phase 2 — Industrial Logic & Compliance (`P1`, 2–4 Sprints)
4. **Conditional Branching in `ProcedureSession` (`Arture.Procedures.Core`)**:
   - Add `branches` (`condition -> nextStepId | nextProcedureKey`) to `ProcedureStep`, render decision pills in both HUDs, and add `Procedure_Branch` voice tool.
5. **Parametric 3D Action Glyphs (`MachineInteraction.cs`)**:
   - Map `actionType` (`rotate_cw`, `rotate_ccw`, `pull`, `push`, `torque`, `inspect`) to procedural/prefab arrows and sequence badges anchored to `MachineComponent` bounds—zero manual keyframing.
6. **Audit-Grade Run Integrity (`ProcedureRunStore.cs`, `arture-appsite`)**:
   - Add SHA-256 payload + media hashing, `planRevision` + `workerName` stamping per step, and optional end-of-run operator attestation at `Summary`.

### Phase 3 — Ecosystem & Edge Scale (`P2`, Future)
7. **IoT Smart-Tool Verification (`IStepVerificationProvider`)**:
   - Integrate connected torque wrenches / sensors (via BLE or `arture-appsite` MQTT/Edge bridge) to auto-verify and gate critical fastening steps.
8. **Skill-Adaptive Narration (`ProcedurePrompt.cs`)**:
   - Use worker skill metadata from `arture.worker` to dynamically adjust voice instruction verbosity.
9. **D365 Guides Migration Importer (`arture-appsite`)**:
   - Build a strategic growth wedge before the **Dec 31, 2026** D365 Guides end-of-availability: an importer in `arture-appsite` that ingests exported D365 Guides Dataverse/JSON step definitions into `ProcedureLibrary` plans.
