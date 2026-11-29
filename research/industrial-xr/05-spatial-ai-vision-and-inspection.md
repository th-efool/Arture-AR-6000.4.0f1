# 05 — Spatial AI Vision, Real-to-Virtual Alignment & Rugged Shop-Floor XR

> **Research Scope**: Real-to-virtual machine registration, phantom occlusion rendering, VLM-powered visual inspection, factory-scale spatial navigation, and 90 dB+ / gloved shop-floor XR ergonomics — evaluated against Arture's existing Unity `6000.4.0f1` (`Arture-AR-6000.4.0f1`) architecture.

---

## 1. Executive Summary & Strategic Thesis

Arture already has a rare foundation for industrial spatial AI:
- A 24 kHz OpenAI Realtime voice-and-vision loop (`ConvoAIMicPermissionStarter`, `RealtimeConversationManager`, `PcmAudioPlayer`) with local `<2 ms` RAG (`RagLocalCache`) and server-synced SOPs (`ProcedureLibrarySync`).
- A component-aware 3D digital twin (`MachineInteraction`, `MachineProfile`, `MachineDefinitions`, `Arture/MachineFocus` shader, `WorldSpaceUI`).
- A guided procedure state machine (`ProcedureController`, `ProcedureSession`) with single-flight HUD-free POV snapshot capture (`PovCaptureService` + `ExternalProvider` hook).

However, in a real factory, **a floating 3D pump next to the real pump is a demo; a 3D highlight locked onto the real cast-iron casing that verifies the technician actually reinstalled the coupling guard is a product.**

Bridging that gap requires four targeted upgrades—each achievable without discarding Arture's existing `MachineInteraction` or `ProcedureController` contracts:
1. **Tiered Real-to-Virtual Alignment (`AlignmentAnchor`)**: QR/AprilTag single-marker snap (day 1) → 2-point physical pin calibration (grease/washdown-proof) → optional CAD edge tracking (high-value OEMs).
2. **Phantom Occlusion Rendering (`Arture/PhantomDepthMask`)**: Invisible depth-writing shells over the real machine so internal highlights (`Impeller`, `PumpShaft`) appear physically embedded inside real metal.
3. **AI Visual Inspector & Analog Gauge Reader**: Wiring `PovCaptureService.ExternalProvider` to Quest 3 Passthrough Camera API (`PassthroughCameraAccess`), visionOS Enterprise `CameraFrameProvider`, and Android XR `Camera2`/`CameraX`, paired with structured VLM inspection tools (`verify_step_visual`, `read_analog_gauge`) with abstention gates.
4. **90 dB+ & Safety-Perimeter Hardening**: Chirp/haptic command confirmation, adaptive noise-floor gating in `ConvoAIMicPermissionStarter`, deterministic short voice commands, and velocity-triggered HUD auto-hide while walking.

---

## 2. Real-to-Virtual Machine Alignment & Registration

When a technician wears a mixed-reality headset (Quest 3/3S, Vision Pro, Android XR) or holds a tablet in front of `ATR-DEMO-PUMP-001`, the digital twin must lock onto the physical asset within **1–2 cm** (for part-level callouts) and **< 5 mm** (for bolt/seal-level overlays) without drifting as the worker walks around the skid.

### 2.1 Alignment Methods Ranked by Reliability vs. Setup Cost

| Rank | Method | Typical Precision | Setup Cost & Per-Asset Prep | Factory Resilience (Grease, Glare, Washdown) | Platform Support |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | **QR / AprilTag Single-Marker Anchor** | 5–15 mm (near marker); degrades to 2–4 cm at >2 m lever arm | **Very Low** — Print 10–15 cm laminated/etched tag; record 1 local offset relative to asset origin | **Moderate** — Vulnerable to oil/steam/damage; mitigated by laser-etched metal plates | Quest 3/3S (`MRUK` native QR v1–10), visionOS Enterprise (Spatial Barcode), AR Foundation (`ARTrackedImageManager`) |
| **2** | **2-Point / 3-Point Physical Pin Snap** | 3–10 mm across full machine span | **Low** — No physical stickers; define 2–3 known CAD landmarks (e.g., `SuctionFlange` center + `DischargeFlange` center) | **High** — Works in dark, wet, greasy, or high-washdown food/pharma plants where stickers peel | Universal (Quest hand pinch/controller ray, visionOS gaze+pinch, mobile tap-to-raycast) |
| **3** | **CAD Silhouette / Edge Model Targets** | 1–3 mm (6DoF continuous lock) | **High** — Requires clean CAD + Vuforia Model Target Generator (MTG) training + per-device licensing | **Moderate-High** — Handles oil/dirt well, but struggles on featureless shiny stainless steel or heavy specular glare | PTC Vuforia SDK (Unity iOS/Android/UWP/Quest via camera access) |

### 2.2 Platform Implementation Specifics

#### Meta Quest 3 / 3S (Horizon OS + MRUK)
- **System-Level QR Tracking (Recommended Baseline)**: Meta's Mixed Reality Utility Kit (`MRUK`) provides native 6DoF tracking and payload decoding for QR codes (Versions 1–10, excluding micro-QR) via **Tracker Configuration → QR Code Tracking Enabled**. It requires only `Spatial Data` permission (not the stricter `HEADSET_CAMERA` store review), exposes 6DoF poses + physical dimensions, and avoids running ZXing/OpenCV on the main thread.
- **Custom Markers via PCA**: If AprilTags/ArUco are required for longer-range sub-centimeter pose estimation, `PassthroughCameraAccess` (PCA) exposes raw frames, intrinsics, extrinsics, and timestamps (`horizonos.permission.HEADSET_CAMERA`).

#### Apple visionOS Enterprise APIs
- Starting with visionOS 2+, Apple's **Enterprise APIs** (used by **Porsche** for 1:1 powertrain/vehicle inspection, **KLM** for MRO engine schematics, and **CAE** for cockpit simulation) unlock entitlements via MDM + enterprise license files:
  - **Spatial Barcode & QR Scanning**: Returns 3D spatial coordinates natively.
  - **Object Tracking & External Optical/IMU Markers**: Locks digital overlays onto physical machinery with millimeter stability even in low light.

#### Android XR Enterprise Stack
- Uses **ARCore for Jetpack XR** / **AR Foundation for Unity** in **Full Space** mode with `AnchorPersistenceMode.LOCAL` so machine alignments survive headset reboots and shift handoffs, managed via EMM (e.g., ArborXR, Android Management API) in locked-down kiosk mode.

### 2.3 Adopt or Morph for Arture

**Recommendation: Adopt Tier 1 (QR Anchor) + Tier 2 (2-Point Pin Snap) now; defer Tier 3 (Vuforia Model Targets) to enterprise OEM contracts.**

Arture's `MachineInteraction` (`Assets/Scripts/MachineInteraction.cs`) already exposes `Machine_Translate`, `Machine_Rotate`, and `Machine_Scale` on the `WaterPump` root transform. Morph this into a dedicated `AlignmentAnchor` component:

1. **QR Anchor Fast-Lock (`AlignmentMode.QrAnchor`)**:
   - Store a serialized `Vector3 localMarkerOffset` and `Vector3 localMarkerEuler` on `MachineProfile` (e.g., QR sticker mounted on the `Baseplate` or `MotorTerminalBox`).
   - When `MRUK` (Quest) or `ARTrackedImageManager` (iOS/Android) detects QR payload `ATR-DEMO-PUMP-001`, snap the `MachineProfile` root transform to `markerPose * Matrix4x4.TRS(localMarkerOffset, Quaternion.Euler(localMarkerEuler), Vector3.one).inverse`, then persist a local Spatial Anchor so tracking holds even when the worker walks behind the pump and loses line-of-sight to the QR code.
2. **2-Point Pin Calibration (`AlignmentMode.TwoPointSnap`)** *(Zero-Sticker Fallback)*:
   - Define two landmark transforms on `MachineProfile` (e.g., `PinA = SuctionFlange`, `PinB = DischargeFlange`).
   - Technician pinches/taps `PinA` on the real pump, then `PinB` on the real pump.
   - Compute yaw + uniform scale + translation from `(PinA_real, PinB_real)` to `(PinA_cad, PinB_cad)` while locking world-up (`Vector3.up`, gravity-aligned via IMU) so a 2-point tap uniquely solves 6DoF without requiring a 3rd point.
3. **AI Tool Hook**:
   - Add `Machine_Calibrate(mode: "qr" | "two_point" | "reset")` to `MachineInteraction` so the technician can say *"Calibrate pump"* hands-free.

---

## 3. Phantom Occlusion Rendering (Virtual Highlights Inside Real Metal)

Once the virtual `WaterPump.prefab` is aligned to the physical pump, rendering the full opaque virtual pump over the real pump creates an uncanny "double vision" effect. Conversely, rendering *only* the highlighted `Impeller` without depth occlusion makes the impeller float *in front of* the real cast-iron casing.

### 3.1 The Two-Layer Occlusion Technique

1. **Phantom Depth-Mask Shell (Aligned CAD Occluder)**:
   - Render the non-selected outer machine meshes (`PumpCasing`, `CouplingGuard`, `ElectricMotor`) with an invisible URP depth-only shader:
     - `"RenderPipeline" = "UniversalPipeline"`
     - `"Queue" = "Geometry-1"` (renders *before* highlights and transparent overlays)
     - `LightMode = "DepthOnly"`, `ZWrite On`, `ColorMask 0`, `Cull Back`
   - Result: The real-world passthrough video shows through everywhere, **except** the GPU depth buffer now knows exactly where the real metal casing sits in 3D space. Any virtual arrow, spark, or `WorldSpaceUI` connector behind the pump is cleanly occluded by the real metal.
2. **Controlled X-Ray Reveal Inside Real Metal**:
   - Arture's `Assets/Resources/MachineFocus.shader` currently uses `"Queue" = "Transparent"`, `ZWrite Off`, `ZTest LEqual` for both `MachineOutline` (Pass 0) and `MachineRimHalo` (Pass 1), while `MachineInteraction` fades unselected renderers to `unselectedOpacity = 0.27f`.
   - When aligned to a real machine, fading virtual parts to 27% alpha over real metal muddies the passthrough feed. Instead, **keep unselected parts as `ColorMask 0` Phantom Occluders**, and give the *selected internal part* (e.g., `Impeller`) an optional X-ray sub-pass (`ZTest Greater` at reduced alpha `0.35` + dashed/fresnel rim) so the technician sees the impeller *embedded inside* the real casing with correct depth parallax.
3. **Environment Depth (Hand & Tool Occlusion)**:
   - On Quest 3/3S, pair the CAD phantom mask with Meta's Depth API (`com.meta.xr.depthapi.urp`, including `EnvironmentOcclusionURP.hlsl` in `MachineFocus.shader`) so the technician's **gloved hands and wrenches** naturally occlude virtual overlays in front of the machine.

### 3.2 Adopt or Morph for Arture

Add an `OcclusionMode` enum to `MachineInteraction.cs`:
- **`DigitalTwin` (Current Default)**: Full virtual meshes rendered; unselected parts fade to `0.27f` (`unselectedOpacity`). Best for training/tabletop preview away from the physical machine.
- **`AlignedPhantom` (New Shop-Floor Mode)**: Automatically activated once `AlignmentAnchor.IsAligned == true`. Unselected machine parts swap to `Arture/PhantomDepthMask` (`ColorMask 0`, `ZWrite On`, `Queue = Geometry-1`). The real passthrough machine *is* the visual body; only the target component's `Arture/MachineFocus` rim/outline and `WorldSpaceUI` card render.

---

## 4. Spatial AI Vision Inspection & VLM Step Verification

### 4.1 Industry Landscape & Patterns

| Platform / Pattern | Core Mechanism | Strength | Lesson for Arture |
| :--- | :--- | :--- | :--- |
| **LandingAI** | Data-centric few-shot visual inspection | Line operators tag small datasets of good vs. defective parts without ML PhDs | Store technician-confirmed pass/fail crops in `arture-appsite` to build per-asset visual baselines |
| **Cognex ViDi / In-Sight** | Edge deep-learning vision + OCR | Sub-50 ms pass/fail, scratch/flaw detection, serial/gauge OCR on factory lines | Use lightweight edge ROI detection/cropping before calling cloud VLMs |
| **Fluke Acoustic / Thermal** | Multi-mic beamforming & IR heatmaps overlaid on RGB | Makes invisible air/gas leaks, partial discharge, and hot bearings visible | Support multimodal sensor attachments or thermal/acoustic snapshot tags in `ProcedureRunStore` |
| **VLM Inspection (GPT-4o / Qwen2.5-VL)** | Zero/few-shot spatial reasoning over camera frames | Reads analog pressure gauges, evaluates oil sight-glass clarity/level, spots impeller cavitation pitting or missing guards without custom training per gauge | Ideal fit for Arture's existing Realtime/VLM pipeline if paired with ROI cropping + abstention gates |

### 4.2 VLM Inspection Failure Modes & Mitigations

Research on VLM analog gauge reading and industrial inspection highlights three critical failure modes:
1. **Needle-angle hallucination under glare or oblique angles**: Mitigate with a structured Chain-of-Thought prompt (`1. Identify min/max scale & units -> 2. Locate needle tip angle -> 3. Compute value`) and strict JSON schema output (`{ value, unit, confidence, glareDetected }`).
2. **Motion blur & wide-FOV tiny targets**: A full 1024 px POV frame makes a 5 cm pressure gauge only ~60×60 px. Mitigate by cropping a **center-reticle ROI** (or high-res 1:1 center crop from the native camera buffer) alongside the full-frame context.
3. **Safety-critical overconfidence**: Implement an **abstention gate**—if `confidence < 0.75` or `glareDetected == true` or reading falls outside expected range, the AI must ask the technician to step closer / wipe the lens / confirm manually rather than logging a false pass.

### 4.3 Adopt or Morph for Arture: "AI Visual Inspector & Analog Gauge Reader"

Arture already has `PovCaptureService.cs` (`Assets/Procedures/Services/PovCaptureService.cs`):
- Single-flight, 4 s hard timeout, hides both `ProcedureHudMobile` / `ProcedureHudSpatial` and `ConvoAIDebugOverlay` via `CaptureVisibilityChanged` so UI never pollutes the image.
- Downsizes to `DefaultMaxSize = 1024` JPEG at `DefaultJpegQuality = 72`.
- Already defines `public static Func<Task<PovFrame>> ExternalProvider;` specifically for headset passthrough cameras.
- `RealtimeConversationManager.SendUserImageAsync(dataUrl, highDetail)` already injects `input_image` into the active conversation before tool output returns.

**Concrete Upgrade Path:**
1. **Wire `PovCaptureService.ExternalProvider` per Platform**:
   - **Quest 3/3S**: Implement `QuestPassthroughPovProvider` reading `PassthroughCameraAccess.CurrentResolutionTexture` (`horizonos.permission.HEADSET_CAMERA`), encoding both the 1024 px full frame and an optional **center 512×512 high-detail crop** for gauges/sight glasses.
   - **visionOS Enterprise**: Bind `CameraFrameProvider` (downward/forward main camera) to `ExternalProvider`.
   - **Android XR**: Bind `Camera2` / `CameraX` world-facing stream to `ExternalProvider`.
2. **Add Two Dedicated Inspection Tools (in `ProcedureController` / `ProcedurePrompt`)**:
   - `verify_step_visual(expected_condition, component)`: Calls `PovCaptureService.CaptureAsync()`, sends `SendUserImageAsync(frame.ToDataUrl(), highDetail: true)`, and instructs the model to return a structured verdict (`pass | fail | unclear`) with observed evidence (e.g., *"Coupling guard bolts seated; no gap visible"* or *"Oil sight glass below MIN line / milky emulsification"*). Automatically attaches the `PovFrame` as a `ProcedureRunStore` step evidence photo.
   - `read_analog_gauge(gauge_name, expected_min, expected_max, unit)`: Captures a high-detail center-cropped POV frame, runs CoT scale→needle→value extraction, enforces the abstention gate on blur/glare, and logs `{ reading, unit, inSpec, confidence }` into the step record in `ProcedureRunStore` (uploaded to `arture-appsite` via `ProcedureRunUploader`).

---

## 5. Factory-Scale Spatial Navigation & Persistent Localization

### 5.1 Plant-Wide Localization Options

- **PTC Vuforia Area Targets**: Built from LiDAR scans (Leica BLK360/RTC360, NavVis, Matterport, or iOS LiDAR). Enables instant relocalization anywhere in a multi-thousand-square-meter plant and persistent floor-level wayfinding arrows to *"Machine 17"*. High scanning/maintenance overhead when plant layouts change.
- **Android XR / ARCore Geospatial & Local Persistence**: `AnchorPersistenceMode.LOCAL` persists anchors per device across shifts; VPS/Geospatial covers outdoor/campus-scale assets.
- **Quest MRUK / Spatial Anchors**: Room/zone-scale spatial mesh + shared/local Spatial Anchors.

### 5.2 Adopt or Morph for Arture

Instead of requiring a full LiDAR scan on day 1, adopt a **QR Waypoint + Local Anchor Graph**:
1. Place QR asset tags at aisle entrances and on each machine (`ATR-DEMO-PUMP-001`, `ATR-PUMP-017`).
2. Store relative plant coordinates `(zone, aisle, worldOffset)` in `arture-appsite` machine metadata.
3. Once the technician scans *any* known QR tag (e.g., bay entrance), Arture knows their position and can render **floor-projected directional chevrons** + `Machine_ShowMessage(type: "direction")` off-screen indicators guiding them to the target machine, snapping to sub-centimeter alignment when they reach the machine's local QR or 2-point pin.

---

## 6. Rugged Shop-Floor XR Ergonomics & Safety

Deploying consumer XR UI/voice patterns into a **90 dB+ factory** with **heavy leather/chemical gloves**, **hard hats**, and **moving forklifts/cranes** fails unless three physical constraints are designed in from the start:

### 6.1 90 dB+ Factory Noise & Voice-First UX (Lessons from RealWear)

RealWear succeeds in 90–100 dBA plants because it combines:
1. **Hardware multi-mic beamforming / local noise suppression** before speech hits the recognizer.
2. **Deterministic, flat voice commands** (*"Next step"*, *"Take log"*, *"Back"*, *"Verify guard"*) instead of open-ended chat when ambient noise spikes.
3. **Immediate confirmation chirp**: Every recognized command plays a crisp, distinct earcon so the worker doesn't wonder if the AI heard them over a pneumatic wrench.

### 6.2 Gloved Hands, Hard Hats & Safety Perimeters

- **Zero capacitive/pinch micro-targets**: Heavy gloves defeat small UI buttons and fine hand-pinch sliders. Prefer voice + large gaze-dwell / single-button / physical temple-tap or Bluetooth-ring PTT.
- **Hard-hat & peripheral vision clearance**: Follow RealWear's off-axis philosophy—keep the center 40° of the worker's forward view completely clear while walking or operating tools.
- **Walking Blackout / Safety Perimeter**: Never leave floating 3D panels or opaque debug consoles in the worker's field of view while they walk between machines.

### 6.3 Adopt or Morph for Arture

| Arture Component | Current Behavior | Rugged Shop-Floor Upgrade |
| :--- | :--- | :--- |
| **`ConvoAIMicPermissionStarter`** | Fixed `CurrentMicRms < 0.0025f` silence gate (`0.65s` hangover), Auto-VAD (`350ms`) or Tap-to-Speak PTT, `near_field` noise reduction. | 1. **Adaptive Noise Floor**: Measure 1 s ambient RMS on connect; dynamically raise silence gate (`max(0.0025f, ambientRms * 1.8f)`) or auto-prompt switch to **PTT** when ambient exceeds ~85 dB.<br>2. **Command Confirmation Earcon**: Play a short local `AudioClip` chirp immediately on `HandleInputTranscriptCompleted` or tool execution.<br>3. **Deterministic Fast-Path**: Allow offline/local keyword spotting or direct `ProcedureController` shortcuts for *"Next step"*, *"Repeat"*, *"Log and proceed"* even if network/VAD stalls. |
| **`ProcedureHudSpatial`** | 0.58 m panel at `-24°` yaw, `1.05 m` away, 5 cm above eye level (`ArtureDebugConsole` at `+24°` yaw). | **Safety Perimeter / Walking Auto-Hide (`SafetyPerimeterGuard`)**: Track head/rig horizontal speed (`Camera.main.transform`). When walking speed `> 0.6 m/s` for `> 0.5 s`, smoothly fade `ProcedureHudSpatial`, `ArtureDebugConsole`, and `WorldSpaceUI` to `0%` opacity (leaving only a tiny peripheral status dot or floor wayfinding arrow), restoring them when the worker stops at the machine. |
| **`ProcedureHudMobile` & `ArtureDebugConsole`** | Touch buttons in bottom dock (`Back`, `Log & next`, `More`). | Add **Glove/Headset Mode**: Support hardware volume-key / Bluetooth PTT trigger for `BeginTapToSpeak()`/`EndTapToSpeak()`, and voice-triggered `"Show logs"` / `"Hide logs"` for `ArtureDebugConsole.Instance.SetExpanded(bool)`. |

---

## 7. Prioritized Implementation Roadmap for Arture

| Phase | Deliverable | Key Files Touched (Future Implementation) | Value Unlocked |
| :--- | :--- | :--- | :--- |
| **Phase 1 (Immediate)** | **Quest PCA + Visual Step Verification & Gauge Reader** | `PovCaptureService.ExternalProvider`, `ProcedureController`, `ProcedurePrompt`, `ConvoAIMicPermissionStarter` (earcon + adaptive noise gate) | Hands-free POV inspection (*"Verify guard"*, *"Read pressure gauge"*) logged to `ProcedureRunStore` |
| **Phase 2 (Near-Term)** | **QR + 2-Point `AlignmentAnchor` & `Arture/PhantomDepthMask`** | `MachineInteraction.cs`, `MachineProfile.cs`, new `PhantomDepthMask.shader`, `MachineFocus.shader` | Virtual highlights lock onto the real physical pump and render *inside* real metal |
| **Phase 3 (Enterprise Scale)** | **Safety-Perimeter Walking Auto-Hide + Multi-Shift Local Anchors & QR Wayfinding** | `ProcedureHudSpatial`, `ArtureDebugConsole`, `openAIConfig` / `arture-appsite` asset coordinates | Safe, zero-clutter plant navigation and shift-persistent spatial annotations |
