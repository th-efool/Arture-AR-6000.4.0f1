# Next-Step Roadmap: Prioritized Industrial XR Features & Morphs for Arture

> **Purpose:** Ranks **24 concrete, research-backed capabilities** (adopted or morphed from 20+ leading industrial VR/MR platforms) by **Effort**, **Reward**, and **ROI Score**, mapped directly to Arture's existing 3-repository architecture (`Arture-AR-6000.4.0f1`, `arture-appsite`, and `com.convai.openai`).
>
> **Visual Concept Previews:** See **[`07-visual-concept-gallery.md`](./07-visual-concept-gallery.md)** for 8 bespoke UI/UX concept renders showing how these capabilities look and feel in Arture's XR HUD (`#26282D` + `#FF8A1F`) and Web Workspace (`#F7F4ED` + `#F59E38`).

---

## 1. Scoring Methodology & Execution Tiers

- **Effort (1–5):**
  - **1 (Days / 1–3 days):** Pure additive script, shader tweak, or tool binding using existing hooks.
  - **2 (~1 Week):** Small cross-component feature (e.g., new `MachineInteraction` mode + `ProcedureController` hook).
  - **3 (2–3 Weeks):** Cross-repo feature spanning Unity + `arture-appsite` API/UI.
  - **4 (1–2 Months):** Major pipeline/platform capability (e.g., runtime glTF + AI BOM auto-mapper, WebRTC/canvas remote assist).
  - **5 (Multi-Month / Quarter):** Multi-asset/plant-scale architecture (e.g., multi-user Mesh co-presence, factory-wide Area Targets).
- **Reward / Strategic Impact (1–5):** Weighted across **Customer Demo Wow-Factor**, **Daily Shop-Floor Utility**, **Competitive Moat**, and **Measurable Factory/OEM ROI**.
- **ROI Score:** `Reward / Effort` (higher = faster, higher-leverage return).

### The 4 Execution Tiers
1. **Tier 1 — High-Reward, Low-Effort Quick Wins (`#1`–`#7`)**: Ship in days to ~1 week using existing `MachineInteraction`, `WorldSpaceUI`, `ProcedureController`, `PovCaptureService`, and `arture-appsite` hooks.
2. **Tier 2 — Core Product Differentiators & MR Field Readiness (`#8`–`#15`)**: 2–3 weeks each — makes Arture undeniably stronger than D365 Guides, Vuforia, and TeamViewer in live demos and factory pilots.
3. **Tier 3 — Scalable Platform & Zero-Code Authoring Moats (`#16`–`#21`)**: 1–2 months each — breaks the Unity authoring bottleneck so MSMEs & OEMs onboard 100+ machines without Unity engineers.
4. **Tier 4 — Category-Defining Moonshots (`#22`–`#24`)**: Multi-month Industry 5.0 moats.

---

## 2. Master Ranked Priority Table (`#1` to `#24`)

| Rank | Feature / Morph | Inspired By | Adopt vs. Morph Summary | Effort | Reward | ROI | Tier | Exact Arture Touchpoints |
| :---: | :--- | :--- | :--- | :---: | :---: | :---: | :---: | :--- |
| **#1** | **Spatial Tether Line & Off-FOV Edge Reticle** | D365 Guides | **Adopt:** Dotted `LineRenderer` + screen-edge directional arrow from gaze/HUD to pinned `MachineComponent`. | **1** *(2–3d)* | **5** | **5.00** | Tier 1 | `WorldSpaceUI.cs`, `MachineInteraction.cs`, `ProcedureHudMobile/Spatial` |
| **#2** | **VLM "Step Check" & Analog Gauge Reader** | Vuforia Step Check, LandingAI | **Morph:** Upgrade `PovCaptureService` + `capture_pov_snapshot` with `verify_step_visual` & `read_analog_gauge` + glare/blur gate. | **2** *(~1w)* | **5** | **2.50** | Tier 1 | `PovCaptureService.cs`, `ProcedureController.cs`, `ProcedurePrompt.cs` |
| **#3** | **Exploded View & Scale-Mode Toggle (`Tabletop` ↔ `1:1`)** | JigSpace, Autodesk Workshop XR | **Morph:** Add `Machine_ExplodeView` (radial/axial lerp from rest pose) + `Machine_SetScaleMode` (`1:10` vs `1:1`). | **2** *(~1w)* | **5** | **2.50** | Tier 1 | `MachineInteraction.cs`, `WaterPumpTools.json`, `WorldSpaceUI.cs` |
| **#4** | **Parametric 3D Action Glyphs (Zero-Keyframe Tool Paths)** | D365 Guides, Vuforia Studio | **Morph:** Auto-spawn animated 3D arrows/torque rings (`rotate_cw`, `pull`, `torque`) on component bounds from step metadata. | **2** *(~1w)* | **5** | **2.50** | Tier 1 | `MachineInteraction.cs`, `ProcedureModels.cs`, `ProcedurePlanParser.cs` |
| **#5** | **Persistent 3D Shift Notes ("Spatial Field Pins")** | Taqtile Manifest | **Morph:** Upgrade `save_field_note` so notes carry `componentId` + local offset and render as clickable 3D pins on the twin. | **2** *(~1w)* | **4** | **2.00** | Tier 1 | `ArtureKnowledgeSync.cs`, `WorldSpaceUI.cs`, `arture_device_knowledge_records` |
| **#6** | **Generative Fault Injection & Voice Diagnostic Drills** | Interplay SkillMill, Motive.io | **Morph:** AI secretly injects a fault (e.g. closed suction valve -> cavitation); trainee diagnoses via X-ray + voice reasoning. | **2** *(~1w)* | **5** | **2.50** | Tier 1 | `ProcedureSession.cs`, `MachineInteraction.cs`, `ConvoAIMicPermissionStarter.cs` |
| **#7** | **Dithered X-Ray Shader & Quest 3 FPS Hardening** | Unity Industry / Quest 3 Best Practices | **Adopt:** Replace `0.27f` alpha-blending with screen-door dithered X-ray in `Arture/MachineFocus` to preserve Early-Z on mobile GPUs. | **1** *(2–3d)* | **4** | **4.00** | Tier 1 | `Assets/Resources/MachineFocus.shader`, `MachineInteraction.cs` |
| **#8** | **Freeze-Frame Remote Expert Telestration (Browser ↔ XR)** | Librestream Onsight, Vuforia Chalk | **Morph:** "AI-First, Expert-Second" escalation: `:3100` browser expert sees AI context, draws on `PovCaptureService` JPEGs, or triggers `Machine_ShowAnswer`. | **3** *(2–3w)* | **5** | **1.67** | Tier 2 | `arture-appsite` (`:3100` + `:3101`), `PovCaptureService.cs`, `MachineInteraction.cs` |
| **#9** | **QR + 2-Point Physical Machine Alignment (`AlignmentAnchor`)** | Quest MRUK, visionOS, Taqtile | **Adopt + Morph:** Snap virtual `MachineProfile` twin onto real physical machine via QR/AprilTag or 2-point pin snap + local Spatial Anchor. | **3** *(2–3w)* | **5** | **1.67** | Tier 2 | `MachineInteraction.cs`, new `AlignmentAnchor.cs`, Quest MRUK / AR Foundation |
| **#10** | **Phantom Depth-Mask Occlusion Shader** | Vuforia / HoloLens / Quest Depth | **Adopt:** Invisible `DepthOnly` pass (`ColorMask 0`) on aligned outer casing + Quest Environment Depth so internal highlights sit *inside* real metal. | **2** *(~1w)* | **4** | **2.00** | Tier 2 | `MachineFocus.shader` / `PhantomDepthMask.shader`, `MachineInteraction.cs` |
| **#11** | **Conditional DAG Branching SOPs & Pass/Fail Outcomes** | Tulip, Augmentir, D365 Guides | **Adopt:** Add `StepOutcome` (`Passed/Failed/Skipped`) + `Procedure_Branch` conditional transitions in `ProcedureSession`. | **3** *(2w)* | **5** | **1.67** | Tier 2 | `ProcedureModels.cs`, `ProcedureSession.cs`, `arture_procedures` |
| **#12** | **Dynamic Cross-Section Slicing Plane & Flow Shaders** | Bentley iTwin XR, Omniverse | **Morph:** `Machine_SlicePlane` shader `clip()` + `Machine_AnimateFlow` UV-scrolling fluid/cavitation/electrical paths. | **3** *(2w)* | **4** | **1.33** | Tier 2 | `MachineFocus.shader`, `MachineInteraction.cs`, `WaterPumpTools.json` |
| **#13** | **Shadow Mode (10-Min Repair Narration → Draft SOP)** | Vuforia Expert Capture, Poka | **Morph:** Senior tech narrates repair wearing headset; `PovCaptureService` + Realtime transcript auto-compiles a draft `ProcedurePlan`. | **3** *(2–3w)* | **5** | **1.67** | Tier 2 | `PovCaptureService.cs`, `arture-appsite` (`/api/procedures`), `ProcedureController.cs` |
| **#14** | **OEM QR Digital Product Passport (Zero-Install Web Wedge)** | JigSpace, Matterport | **Morph:** Scan `/asset/<assetCode>` QR on machine → instant Web 3D + AI manual in `arture-appsite`, 1-tap handoff to AR/VR app. | **3** *(2–3w)* | **5** | **1.67** | Tier 2 | `arture-appsite` (`src/app/asset/[code]`), `arture_machines` |
| **#15** | **90 dB+ Rugged Factory Audio & Safety Perimeter Guard** | RealWear, EHS Safety VR | **Adopt:** Adaptive noise-floor gate, earcon confirmation chirps, Bluetooth PTT, + auto-fade HUD when walking speed > `0.6 m/s`. | **2** *(~1w)* | **4** | **2.00** | Tier 2 | `ConvoAIMicPermissionStarter.cs`, `ProcedureHudSpatial.cs` |
| **#16** | **Zero-Unity OTA glTF + AI BOM/Vision Auto-Mapper** | Unity Asset Transformer, JigSpace | **Morph:** Upload GLB + PDF manual in `arture-appsite` → AI maps sub-meshes to `MachineComponent` manifest & streams OTA via `glTFast`. | **4** *(1–2m)* | **5** | **1.25** | Tier 3 | `arture-appsite` (`arture_machines`), `MachineProfile.cs`, `MachineInteractionValidator.cs` |
| **#17** | **4-Tier Mastery, LOTO Energy Gates & `WorkerProfileView` Badges** | PIXO VR, Strivr, LOTO VR | **Morph:** `Learn → Guided → Practice → Exam` + mandatory zero-energy LOTO gates + xAPI/skill badges on `WorkerProfileView`. | **3** *(3w)* | **5** | **1.67** | Tier 3 | `ProcedureSession.cs`, `arture-appsite` (`WorkerProfileView`, `arture_technicians`) |
| **#18** | **Live IIoT Telemetry Badges & Maintenance Time-Scrubber** | Cognite, ThingWorx, SightCall | **Morph:** Stream MQTT/HTTP sensor badges (RPM, temp, vibration) onto `WorldSpaceUI` + scrub historical `arture_maintenance_logs`. | **3** *(3w)* | **4** | **1.33** | Tier 3 | `arture-appsite` telemetry API, `WorldSpaceUI.cs`, `MachineInteraction.cs` |
| **#19** | **SHA-256 Tamper-Evident ISO/FDA Audit Trail & ROI Scorecard** | Tulip, Taqtile Manifest | **Adopt:** Hash `ProcedureRunLog` + media JPEGs, stamp actor/SOP revision, and auto-render 30-day MTTR/FTFR ROI dashboard. | **3** *(2–3w)* | **4** | **1.33** | Tier 3 | `ProcedureRunStore.cs`, `arture_procedure_runs`, `workspace-dashboard.tsx` |
| **#20** | **Skill-Adaptive AI Narration & Live Multi-Language Translation** | Augmentir, TeamViewer xAssist | **Morph:** Use `arture.worker` skill level + preferred language to adjust voice verbosity (novice vs. expert) & live-translate SOPs. | **2** *(~1w)* | **4** | **2.00** | Tier 3 | `arture.worker` relay event, `ProcedurePrompt.cs`, `ConvoAIMicPermissionStarter.cs` |
| **#21** | **Quest 3 Passthrough Camera API (PCA) Native Hook** | Meta Quest 3 PCA, visionOS | **Adopt:** Wire `PovCaptureService.ExternalProvider` to native Quest 3 `PassthroughCameraAccess` & visionOS Enterprise camera. | **3** *(2w)* | **4** | **1.33** | Tier 3 | `PovCaptureService.cs`, Quest/AndroidXR/visionOS platform plugins |
| **#22** | **D365 Guides / Legacy SOP Importer (Migration Wedge)** | D365 Guides (EOL Dec 2026) | **Morph:** Import D365 Guides JSON/Dataverse or PDF/Video directly into `arture_procedures` to capture migrating Microsoft accounts. | **3** *(2–3w)* | **4** | **1.33** | Tier 3 | `arture-appsite` (`/api/procedures/import`), `ProcedurePlanParser.cs` |
| **#23** | **IoT Smart-Tool Verification (`IStepVerificationProvider`)** | TeamViewer xMake, Tulip Edge IO | **Adopt:** Auto-advance `ProcedureSession` steps when a Bluetooth/MQTT digital torque wrench reports target Nm reached. | **4** *(1m)* | **4** | **1.00** | Tier 4 | `ProcedureController.cs`, `arture-appsite` device bridge |
| **#24** | **Factory-Wide Spatial Navigation & Multi-User Co-Presence** | Vuforia Area Targets, Campfire 3D, Mesh | **Morph:** QR waypoint anchor graph ("Take me to Machine 17" floor arrows) + multi-headset synchronized `MachineInteraction` state. | **5** *(2–3m)* | **4** | **0.80** | Tier 4 | `arture-appsite` `:3101` room sync, `MachineInteraction.cs`, Spatial Anchors |

---

## 3. Deep-Dive Cards for Every Ranked Suggestion

### Tier 1: High-Reward, Low-Effort Quick Wins

#### `#1` Spatial Tether Line & Off-FOV Edge Reticle *(Effort: 1 | Reward: 5 | ROI: 5.00)*
- **What Famous Apps Do:** Microsoft Dynamics 365 Guides renders a dotted 3D tether line from the user's HUD/gaze center to the active target part, plus an edge-of-FOV chevron when the part is behind the technician.
- **How Arture Morphs It:** Automatically attach a lightweight animated `LineRenderer` from `ProcedureHudSpatial` (or screen-bottom dock in `ProcedureHudMobile`) to the currently pinned `MachineComponent` bounds whenever `SetPinnedFocus` or `Machine_ShowAnswer` fires, plus a directional edge arrow if outside the camera frustum.
- **Exact Technical Hook:** `MachineInteraction.cs` (component bounds), `WorldSpaceUI.cs`, `ProcedureHudSpatial.cs`, `ProcedureHudMobile.cs`.
- **Why Factories Pay:** Eliminates the #1 novice confusion in 3D AR ("where is the part you're talking about?") on large machines.

#### `#2` VLM "Step Check" & Analog Gauge Reader *(Effort: 2 | Reward: 5 | ROI: 2.50)*
- **What Famous Apps Do:** PTC Vuforia Step Check and LandingAI use trained custom CV models (requiring hundreds of labeled photos) to verify if a bolt, guard, or valve is in the right state.
- **How Arture Morphs It:** Zero-training VLM inspection using `PovCaptureService` (`capture_pov_snapshot` with HUD hidden). Add `verify_step_visual` and `read_analog_gauge` tools with center-ROI cropping, Chain-of-Thought dial/needle extraction, and a glare/blur abstention gate ("too blurry—hold steady").
- **Exact Technical Hook:** `PovCaptureService.cs`, `ProcedureController.cs`, `ProcedurePrompt.cs`, `ProcedureRunStore.cs` (logs verdict + photo).
- **Why Factories Pay:** Turns passive photo logging into active **error-proofing (poka-yoke)** and automatic analog gauge digitization on legacy machines without IoT sensors.

#### `#3` Exploded View & Scale-Mode Toggle (`Tabletop` ↔ `1:1`) *(Effort: 2 | Reward: 5 | ROI: 2.50)*
- **What Famous Apps Do:** JigSpace and Autodesk Workshop XR let users smoothly explode assemblies radially/axially and toggle between a tabletop "dollhouse" miniature (`1:10`) and full `1:1` floor scale.
- **How Arture Morphs It:** Add `Machine_ExplodeView(factor: 0..1)` (lerping each `MachineComponent` outward along its vector from the root centroid using cached rest `localPosition`) and `Machine_SetScaleMode("tabletop" | "floor")`—triggerable by **voice** ("explode the pump casing").
- **Exact Technical Hook:** `MachineInteraction.cs`, `MachineProfile.cs`, `Assets/MachineTools.json`, `WorldSpaceUI.cs` (distance-adaptive text scaling).
- **Why Factories Pay:** Makes internal assemblies (`Impeller`, `PumpShaft`, `BearingHousing`) immediately understandable in classroom VR training and pre-job briefings.

#### `#4` Parametric 3D Action Glyphs (Zero-Keyframe Tool Paths) *(Effort: 2 | Reward: 5 | ROI: 2.50)*
- **What Famous Apps Do:** D365 Guides 3D Toolkit and PTC Creo Illustrate require engineers to manually place and keyframe 3D wrench/hand models for every step.
- **How Arture Morphs It:** Add an `actionType` enum (`rotate_cw`, `rotate_ccw`, `pull`, `push`, `torque`, `inspect`, `lockout`) + optional `sequenceOrder` to `ProcedureStep`. Unity procedurally spawns lightweight, animated 3D arrow/ring/bolt-order prefabs aligned to the target `MachineComponent` bounds.
- **Exact Technical Hook:** `ProcedureModels.cs`, `ProcedurePlanParser.cs`, `MachineInteraction.cs`.
- **Why Factories Pay:** Delivers 80% of the visual clarity of custom 3D animations with **0% manual animation authoring**.

#### `#5` Persistent 3D Shift Notes ("Spatial Field Pins") *(Effort: 2 | Reward: 4 | ROI: 2.00)*
- **What Famous Apps Do:** Taqtile Manifest lets technicians pin text/photo/audio notes directly onto 3D machine coordinates for the next shift.
- **How Arture Morphs It:** Arture already has `save_field_note`! Extend its payload with `componentId` + local offset (`Vector3`), and render saved notes from `OfflineKnowledgeStore` as small clickable 3D pin badges on `MachineProfile` parts.
- **Exact Technical Hook:** `ArtureKnowledgeSync.cs`, `MachineProfileKnowledgeSource.cs`, `WorldSpaceUI.cs`, `arture_device_knowledge_records`.
- **Why Factories Pay:** Captures tribal knowledge *in situ* ("this flange always weeps unless torqued in star pattern") so Night Shift sees Day Shift's warnings.

#### `#6` Generative Fault Injection & Voice Diagnostic Drills *(Effort: 2 | Reward: 5 | ROI: 2.50)*
- **What Famous Apps Do:** Interplay Learning (SkillMill) sells pre-scripted 3D troubleshooting scenarios where trainees use virtual multimeters to find faults.
- **How Arture Morphs It:** **AI-generated unscripted fault drills.** In Training Mode, the AI Instructor secretly picks a failure mode from `RagLocalCache` (e.g., closed suction valve → cavitation), triggers visual/audio symptoms (red thermal tint on `BearingHousing`, cavitation sound), and grades the trainee's voice diagnostic questions and part inspections.
- **Exact Technical Hook:** `ProcedureSession.cs` (training variant), `MachineInteraction.cs`, `RagLocalCache.cs`, `ConvoAIMicPermissionStarter.cs`.
- **Why Factories Pay:** Replaces $50k–$150k custom VR training modules with infinite, manual-grounded diagnostic practice.

#### `#7` Dithered X-Ray Shader & Quest 3 FPS Hardening *(Effort: 1 | Reward: 4 | ROI: 4.00)*
- **What Famous Apps Do:** Unity Industry / Quest 3 enterprise apps avoid full-screen alpha-blending on mobile tile-based GPUs to hold 72–90 FPS (`<13.8 ms`).
- **How Arture Morphs It:** Add a screen-door dithered transparency option to `Arture/MachineFocus` (`clip(frac(...) - _Opacity)`) as a fast alternative to `unselectedOpacity = 0.27f` alpha-blending, preserving Early-Z culling and eliminating sorting artifacts.
- **Exact Technical Hook:** `Assets/Resources/MachineFocus.shader`, `MachineInteraction.cs`.
- **Why Factories Pay:** Prevents VR motion sickness and thermal throttling on standalone Quest 3 headsets.

---

### Tier 2: Core Product Differentiators & MR Field Readiness

#### `#8` Freeze-Frame Remote Expert Telestration (Browser ↔ XR) *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** Librestream Onsight and Vuforia Chalk stream live video with 3D ink annotations, but struggle on poor factory Wi-Fi and shiny-metal SLAM drift, and experts start calls blind.
- **How Arture Morphs It:** **"AI-First, Expert-Second Escalation."** Worker says *"Escalate to expert"*. `:3100` (`arture-appsite`) opens an escalation card pre-loaded with the AI transcript, RAG pages, and failed step. The browser expert snaps/receives a crisp `PovCaptureService` JPEG, draws 2D/3D arrows on it (or clicks a part in the web twin to fire `Machine_ShowAnswer` remotely over `:3101`), and the resolution auto-saves as a `save_field_note`.
- **Exact Technical Hook:** `arture-appsite` (`:3100` workspace + `:3101` relay), `PovCaptureService.cs`, `MachineInteraction.cs`.
- **Why Factories Pay:** Cuts senior expert call duration in half and turns every support call into permanent factory knowledge.

#### `#9` QR + 2-Point Physical Machine Alignment (`AlignmentAnchor`) *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** Quest MRUK QR tracking, visionOS Spatial Barcode, and Taqtile Touch Alignment lock virtual CAD twins onto physical machinery.
- **How Arture Morphs It:** Add an `AlignmentAnchor` component supporting (1) single QR/AprilTag sticker snap and (2) zero-sticker **2-Point Pin Snap** (touch/gaze two physical landmarks like `SuctionFlange` center and `DischargeFlange` center with gravity-up locked), persisted via local Spatial Anchors.
- **Exact Technical Hook:** New `AlignmentAnchor.cs` alongside `MachineInteraction.cs` (`Machine_Translate`/`Rotate`/`Scale`), Meta MRUK / AR Foundation.
- **Why Factories Pay:** Essential for true Mixed Reality—highlights land on the **real metal pump**, not floating 2 feet to the left.

#### `#10` Phantom Depth-Mask Occlusion Shader *(Effort: 2 | Reward: 4 | ROI: 2.00)*
- **What Famous Apps Do:** High-end MR apps render an invisible depth-only mesh (`ColorMask 0`, `ZWrite On`) over the aligned physical machine plus hand/environment depth.
- **How Arture Morphs It:** Once `AlignmentAnchor` locks onto the real pump, `Arture/PhantomDepthMask` renders the outer `PumpCasing` invisibly into the depth buffer so highlighted internal parts (`Impeller`, `PumpShaft`) look genuinely embedded inside real steel and occluded by the worker's gloved hands.
- **Exact Technical Hook:** New `PhantomDepthMask.shader`, `MachineInteraction.cs`, Quest Environment Depth API.
- **Why Factories Pay:** Eliminates depth-confusion headaches in MR passthrough.

#### `#11` Conditional DAG Branching SOPs & Pass/Fail Outcomes *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** Tulip, Augmentir, and D365 Guides support branching logic ("If vibration > 4.5 mm/s → branch to Bearing Replacement SOP").
- **How Arture Morphs It:** Extend `ProcedureStep` with `outcomes` (`Pass`, `Fail`, `ValueThreshold`) and `nextStepId` / `branchProcedureKey`, plus a `Procedure_Branch` AI tool so voice answers ("it's leaking at the seal") automatically route the workflow.
- **Exact Technical Hook:** `ProcedureModels.cs`, `ProcedureSession.cs`, `ProcedureController.cs`, `arture_procedures`.
- **Why Factories Pay:** Real maintenance is diagnostic, not linear.

#### `#12` Dynamic Cross-Section Slicing Plane & Flow Shaders *(Effort: 3 | Reward: 4 | ROI: 1.33)*
- **What Famous Apps Do:** Bentley iTwin XR and NVIDIA Omniverse let engineers drag a clipping plane through CAD assemblies and visualize fluid/thermal flow.
- **How Arture Morphs It:** Add `_ArtureSliceNormal` / `_ArtureSliceDist` `clip()` to `MachineFocus.shader` + `Machine_SlicePlane` voice/hand tool, plus `Machine_AnimateFlow` UV-scrolling spline overlays for suction/discharge/cavitation visualization.
- **Exact Technical Hook:** `Assets/Resources/MachineFocus.shader`, `MachineInteraction.cs`, `WaterPumpTools.json`.
- **Why Factories Pay:** Instantaneous understanding of internal fluid dynamics and clearances.

#### `#13` Shadow Mode (10-Min Repair Narration → Draft SOP) *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** PTC Vuforia Expert Capture and Poka let senior techs record POV video while working, then manually chop clips into steps later.
- **How Arture Morphs It:** Senior tech says *"Start Shadow Mode"*. `PovCaptureService` captures keyframes on speech pauses/step cues while Realtime transcribes. `arture-appsite` LLM compiles the transcript + photos into a structured `draft` `ProcedurePlan` in `arture_procedures` ready for 1-click supervisor approval.
- **Exact Technical Hook:** `PovCaptureService.cs`, `RealtimeConversationManager.cs`, `arture-appsite` (`/api/procedures`, `arture_procedures`).
- **Why Factories Pay:** Captures retiring 30-year veteran knowledge in **10 minutes** instead of 3 weeks of technical writing.

#### `#14` OEM QR Digital Product Passport (Zero-Install Web Wedge) *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** JigSpace Enterprise and Matterport let anyone scan a QR code to inspect a 3D product in a mobile browser with zero app install.
- **How Arture Morphs It:** Add `/asset/<assetCode>` public/token-gated route in `arture-appsite` with a lightweight WebGL/Three.js viewer of the machine + AI manual chat, plus a 1-tap **"Open in Arture AR/VR"** deep link into `ProcedureHudMobile` / `ProcedureHudSpatial`.
- **Exact Technical Hook:** `arture-appsite` (`src/app/asset/[code]/page.tsx`), `arture_machines`, `arture_knowledge_chunks`.
- **Why Factories Pay:** Gives machine **OEMs** a viral reason to bundle Arture on every pump/CNC they ship.

#### `#15` 90 dB+ Rugged Factory Audio & Safety Perimeter Guard *(Effort: 2 | Reward: 4 | ROI: 2.00)*
- **What Famous Apps Do:** RealWear headsets use noise-canceling mic arrays, deterministic PTT/wake-word triggers, and safety-first HUDs that clear when walking.
- **How Arture Morphs It:** Add an adaptive ambient noise-floor gate + immediate earcon confirmation chirps + Bluetooth/hardware PTT binding in `ConvoAIMicPermissionStarter`, plus a `SafetyPerimeterGuard` that auto-fades `ProcedureHudSpatial` when headset velocity > `0.6 m/s`.
- **Exact Technical Hook:** `ConvoAIMicPermissionStarter.cs`, `ProcedureHudSpatial.cs`, `ArtureDebugConsole.cs`.
- **Why Factories Pay:** Required for real shop-floor EHS approval in loud, moving-forklift environments.

---

### Tier 3: Scalable Platform & Zero-Code Authoring Moats

#### `#16` Zero-Unity OTA glTF + AI BOM/Vision Auto-Mapper *(Effort: 4 | Reward: 5 | ROI: 1.25)*
- **What Famous Apps Do:** Unity Asset Transformer (Pixyz) and JigSpace import CAD/GLB without rebuilding the app binary.
- **How Arture Morphs It:** Upload a `.glb` + PDF manual in `arture-appsite`. Backend extracts the mesh node hierarchy, uses an LLM + BOM to auto-map nodes to a data-driven `MachineComponent` manifest (replacing hardcoded `MachineDefinition.cs` enums), drafts 5 SOPs, and streams the `.glb` OTA to Unity via `glTFast`.
- **Exact Technical Hook:** `arture-appsite` (`arture_machines`), `MachineProfile.cs`, `MachineDefinition.cs`, `MachineInteractionValidator.cs`.
- **Why Factories Pay:** Breaks "pilot purgatory"—onboarding a new machine takes **15 minutes in a browser**, not a Unity developer.

#### `#17` 4-Tier Mastery, LOTO Energy Gates & `WorkerProfileView` Badges *(Effort: 3 | Reward: 5 | ROI: 1.67)*
- **What Famous Apps Do:** PIXO VR, Strivr, and Safety VR suites enforce *Learn → Guided → Practice → Unguided Exam* with mandatory Lockout/Tagout (LOTO) "test-before-touch" gates and xAPI LMS scoring.
- **How Arture Morphs It:** Add `TrainingTier` + `LotoGate` flags to `ProcedureSession`, track hesitation/wrong-part touches in `ProcedureRunLog`, and auto-mint `VR_Certified` / `Pending_Field_SignOff` badges on `WorkerProfileView`.
- **Exact Technical Hook:** `ProcedureSession.cs`, `ProcedureModels.cs`, `arture-appsite` (`WorkerProfileView`, `arture_technicians`).
- **Why Factories Pay:** Connects VR training directly to HR/EHS compliance and shift scheduling.

#### `#18` Live IIoT Telemetry Badges & Maintenance Time-Scrubber *(Effort: 3 | Reward: 4 | ROI: 1.33)*
- **What Famous Apps Do:** Cognite Data Fusion and PTC ThingWorx anchor live OPC-UA / MQTT sensor badges (RPM, bearing temp, vibration mm/s) onto 3D twins.
- **How Arture Morphs It:** Add a lightweight `/api/device/telemetry?assetCode=...` bridge (supporting simulated fault values in VR + real MQTT/HTTP in MR) rendered as color-coded `WorldSpaceUI` pills, plus `Machine_ScrubHistory` over `arture_maintenance_logs`.
- **Exact Technical Hook:** `arture-appsite` telemetry route, `WorldSpaceUI.cs`, `MachineInteraction.cs`.
- **Why Factories Pay:** Turns Arture from a "manual viewer" into a live **operational digital twin**.

#### `#19` SHA-256 Tamper-Evident ISO/FDA Audit Trail & ROI Scorecard *(Effort: 3 | Reward: 4 | ROI: 1.33)*
- **What Famous Apps Do:** Tulip and Taqtile Manifest generate FDA 21 CFR Part 11 / ISO 9001 compliant e-records and executive ROI dashboards.
- **How Arture Morphs It:** Compute SHA-256 hashes over `ProcedureRunLog` + `PovCaptureService` JPEGs, stamp operator + SOP `revision`, and add a 30-day ROI Scorecard in `workspace-dashboard.tsx` (MTTR, first-time fix rate, procedures completed).
- **Exact Technical Hook:** `ProcedureRunStore.cs`, `arture_procedure_runs`, `arture-appsite` (`workspace-dashboard.tsx`).
- **Why Factories Pay:** Justifies enterprise renewal to plant managers and ISO auditors.

#### `#20` Skill-Adaptive AI Narration & Live Multi-Language Translation *(Effort: 2 | Reward: 4 | ROI: 2.00)*
- **What Famous Apps Do:** Augmentir dynamically shortens/expands SOP instructions based on worker proficiency; TeamViewer xAssist translates live captions.
- **How Arture Morphs It:** Pass worker proficiency (`novice` | `senior`) and `preferredLanguage` in `arture.worker` from `arture_technicians`; `ProcedurePrompt` instructs `gpt-realtime-2.1-mini` to narrate concise checklists for veterans and detailed safety explanations in the worker's native language for novices.
- **Exact Technical Hook:** `RealtimeConversationManager.cs` (`arture.worker`), `ProcedurePrompt.cs`, `arture_technicians`.
- **Why Factories Pay:** Immediately solves multilingual shop-floor gaps and prevents experienced techs from turning off "chatty" AI.

#### `#21` Quest 3 Passthrough Camera API (PCA) Native Hook *(Effort: 3 | Reward: 4 | ROI: 1.33)*
- **What Famous Apps Do:** Meta Quest 3 PCA (`horizonos.permission.HEADSET_CAMERA`) and visionOS Enterprise APIs unlock raw passthrough frames for VLM/CV inspection.
- **How Arture Morphs It:** Wire `PovCaptureService.ExternalProvider` to Quest 3 `PassthroughCameraAccess` (and Android XR CameraX / visionOS when targeted) so `capture_pov_snapshot` sees the real physical machine, not just virtual renders.
- **Exact Technical Hook:** `PovCaptureService.cs` (`ExternalProvider` hook already exists in `Memory/04`).
- **Why Factories Pay:** Unlocks real-world VLM inspection and gauge reading on Quest 3/3S.

#### `#22` D365 Guides / Legacy SOP Importer (Migration Wedge) *(Effort: 3 | Reward: 4 | ROI: 1.33)*
- **What Famous Apps Do:** Microsoft Dynamics 365 Guides reaches End-of-Availability on **Dec 31, 2026**, leaving factories looking for a migration path.
- **How Arture Morphs It:** Build a D365 Guides JSON/Dataverse + PDF/Video batch importer in `arture-appsite` that converts existing guides into `arture_procedures` automatically.
- **Exact Technical Hook:** `arture-appsite` (`/api/procedures/import`), `ProcedurePlanParser.cs`.
- **Why Factories Pay:** Captures stranded enterprise budgets with zero switching pain.

---

### Tier 4: Category-Defining Moonshots

#### `#23` IoT Smart-Tool Verification (`IStepVerificationProvider`) *(Effort: 4 | Reward: 4 | ROI: 1.00)*
- **What Famous Apps Do:** TeamViewer xMake and Tulip Edge IO lock step progression until a connected Bluetooth/MQTT torque wrench confirms target Nm.
- **How Arture Morphs It:** Define `IStepVerificationProvider` in `ProcedureController` so smart tools auto-complete `ProcedureSession` steps and record exact torque values into `ProcedureRunLog`.
- **Exact Technical Hook:** `ProcedureController.cs`, `ProcedureSession.cs`, `arture-appsite` device bridge.

#### `#24` Factory-Wide Spatial Navigation & Multi-User Co-Presence *(Effort: 5 | Reward: 4 | ROI: 0.80)*
- **What Famous Apps Do:** PTC Vuforia Area Targets + Campfire 3D / Microsoft Mesh enable plant-wide wayfinding and multi-user 3D twin review.
- **How Arture Morphs It:** Start with a lightweight **QR Waypoint Anchor Graph** ("Take me to Machine 17" floor arrows) and add multi-headset synchronized `MachineInteraction` state over `:3101`.
- **Exact Technical Hook:** `arture-appsite` `:3101` room sync, `MachineInteraction.cs`, Spatial Anchors.

---

## 4. Recommended 30 / 60 / 90-Day Execution Sequence

| Window | Focus | Ship These Exact Items | Strategic Outcome |
| :--- | :--- | :--- | :--- |
| **Days 1–30** *(Demo & Pilot Punch)* | **Spatial Clarity + AI Vision + Sim** | **`#1`** Spatial Tether, **`#7`** Dithered X-Ray, **`#2`** VLM Step Check & Gauge Reader, **`#3`** Exploded View + Tabletop/1:1 Toggle, **`#6`** Generative Fault Injection | Unmatched live VR/MR demo: voice-controlled exploded views, real-time VLM gauge reading, and unscripted AI fault diagnostics. |
| **Days 31–60** *(Field MR & Expert Loop)* | **Real-Machine Alignment + Escalation** | **`#9`** QR/2-Point `AlignmentAnchor`, **`#10`** Phantom Depth Occlusion, **`#8`** Freeze-Frame Browser Remote Expert, **`#11`** Conditional DAG SOPs, **`#15`** 90 dB+ Safety/Audio | Ready for real factory floors: highlights lock onto real steel pumps, bad Wi-Fi remote assist works smoothly, and EHS approves it. |
| **Days 61–90** *(Zero-Code Scale & OEM Wedge)* | **Self-Serve Onboarding & GTM** | **`#13`** Shadow Mode (10-min SOP capture), **`#14`** OEM QR Digital Passport (`/asset/<code>`), **`#16`** Zero-Unity OTA glTF + AI Auto-Mapper, **`#19`** ISO/FDA Audit Trail | Breaks pilot purgatory: any factory or OEM can onboard a new machine in 15 minutes without touching Unity Editor. |
