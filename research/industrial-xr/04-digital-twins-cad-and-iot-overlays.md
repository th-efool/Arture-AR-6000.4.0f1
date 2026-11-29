# 04 — Industrial Digital Twins, CAD-to-XR Pipelines & Live IoT Overlays

> **Scope**: Competitive technical teardown of industrial Digital Twin, CAD-to-XR, spatial design, and IIoT overlay platforms, paired with concrete **Adopt or Morph for Arture** architectures grounded in `Arture-AR-6000.4.0f1` (`MachineProfile`, `MachineInteraction`, `WorldSpaceUI`, `Arture/MachineFocus`) and `arture-appsite` (`arture_machines`, `arture_maintenance_logs`, `MachineProfileKnowledgeSource`).

---

## 1. Executive Summary & Strategic Positioning for Arture

Enterprise industrial XR has bifurcated into two camps:
1. **Heavyweight Cloud-Streamed / PLM-Locked Suites** (NVIDIA Omniverse + CloudXR, Siemens Teamcenter X XR, Bentley iTwin): Designed for multi-gigabyte factory floors and design reviews on tethered or high-bandwidth workstations, requiring complex PLM/USD pipelines.
2. **Rigid Authoring & IIoT Overlay Platforms** (PTC Vuforia Studio + ThingWorx, Cognite Data Fusion, Autodesk Workshop XR): Strong at binding CAD hierarchies to live OPC-UA/MQTT telemetry or running collaborative reviews, but relying on **manual authoring** and **static UI scripts** rather than conversational, AI-driven spatial reasoning.

**Arture's Wedge:** Arture already combines a **sub-second voice AI + local/relay RAG engine** (`RealtimeConversationManager`, `RagLocalCache`) with **spatial 3D manipulation** (`MachineInteraction`, `WorldSpaceUI`, `Arture/MachineFocus`). By adopting lightweight open standards (**glTF/GLB + Meshopt + KTX2**), eliminating manual Unity Inspector part-mapping via **AI Vision/BOM auto-mapping**, adding **shader-driven inspection tools** (`Machine_ExplodeView`, `Machine_SlicePlane`, `Machine_AnimateFlow`), and streaming **MQTT/HTTP IoT telemetry** onto `WorldSpaceUI`, Arture can deliver 80% of the diagnostic value of Siemens/PTC/Cognite directly on standalone headsets (Meta Quest 3 / Android XR) and mobile AR—with zero PLM lock-in.

---

## 2. Platform Teardowns & Technical Benchmarks

| Platform | Core Architecture & Formats | Key Spatial / Digital Twin Capabilities | Primary Bottleneck / Limitation |
| :--- | :--- | :--- | :--- |
| **NVIDIA Omniverse** | **OpenUSD** layered scene graph; PhysX / Isaac Sim; **CloudXR** GPU pixel streaming over Wi-Fi/5G. | Non-destructive multi-CAD composition, millimeter-accurate factory simulation, synthetic data, 1:1 CloudXR streaming to Quest / Vision Pro. | Requires RTX server infrastructure and low-latency 5G/Wi-Fi 6E; overkill for single-machine field service. |
| **Siemens Teamcenter X XR** | Cloud SaaS PLM backbone + **Siemens NX** / multi-CAD streaming; Sony XR HMD integration. | BOM-driven filtering, PMI (Product Manufacturing Information) overlays, 1:1 collaborative design review with PLM change-order audit trails. | Tightly coupled to Siemens PLM licensing; heavy enterprise IT onboarding. |
| **Unity Industry / Asset Transformer** *(ex-Pixyz)* | Native B-Rep/NURBS ingestion (**STEP, IGES**, 70+ formats) → tessellation (*Max Sag / Sag Ratio*) → decimation → LODs/hierarchy. | Automated Python-scriptable CAD-to-mesh prep, hard-edge preservation, hierarchy cleanup, LOD generation. | Commercial Unity Industry licensing; still requires downstream semantic mapping for AI tools. |
| **Bentley iTwin XR & Autodesk Workshop XR** | Cloud-aggregated BIM/CAD twins (ACC, Forma, iTwin) streamed to Quest / web viewers. | **Dollhouse (1:10) ↔ 1:1 scale** toggle, interactive **section/slicing planes**, **exploded views**, multi-user spatial markups. | Geared toward AEC/plant design review rather than live machine maintenance or voice AI troubleshooting. |
| **Gravity Sketch & ShapesXR** | Native VR/MR spatial modeling & UI storyboarding tools. | Bimanual **grab-to-scale** (dollhouse ↔ 1:1), axial **exploded views**, **section cuts** for occlusion/ergonomic checks. | Design/prototyping tools only; no runtime IIoT binding or production CAD ingestion. |
| **Cognite Data Fusion (CDF) & PTC ThingWorx / Vuforia** | **OPC-UA / MQTT** edge ingestion → contextualized asset graph (CDF / ThingWorx) → 3D CAD binding (Vuforia Studio). | Live **3D telemetry overlays** (temp, pressure, vibration), **historical time-scrubbing** + **3D heatmaps** (CDF / Azure ADT+ADX). | Requires extensive manual tag-to-mesh authoring in Studio/3D Scenes; lacks conversational AI troubleshooting. |
| **SightCall** | Live WebRTC video + AR spatial annotations. | Remote expert escalation, freeze-frame markup on live technician camera feeds. | Human-in-the-loop dependent; does not provide autonomous 3D digital twin inspection. |

---

## 3. CAD-to-XR Ingestion, Mesh Optimization & Automated Part Mapping

### Industry Best Practices
1. **B-Rep Tessellation & Decimation:** Engineering CAD formats (`STEP`, `IGES`, SolidWorks, NX) store exact mathematical NURBS/B-Rep surfaces, which real-time GPUs cannot rasterize. Pipelines (e.g., Unity Asset Transformer / Pixyz) tessellate surfaces using **Maximum Sag** (chordal deviation) and **Sag Ratio**, then run **Decimate to Target/Quality** while preserving hard-edge normals and assembly hierarchy.
2. **Runtime Streaming Stack (`glTF / GLB`):**
   - **Geometry Compression:** **Draco** (`KHR_draco_mesh_compression`) shrinks meshes by 70–90% for bandwidth-constrained networks, but incurs higher CPU decode cost. **Meshopt** (`EXT_meshopt_compression`) delivers near-zero decode overhead via SIMD/C# Jobs—making it superior for large hierarchical industrial assemblies on standalone headsets.
   - **Texture Compression:** **KTX2 + Basis Universal** (`ETC1S` for smallest payload; `UASTC` for high-fidelity metallic/normal maps) keeps textures compressed directly in GPU VRAM without CPU RGBA decompression.
   - **Unity Runtime:** **glTFast** paired with `com.unity.cloud.ktx` and `com.unity.meshopt.decompress` loads `.glb` assets asynchronously off the main thread.

### Adopt or Morph for Arture
**Current Baseline Pain Point:** `MachineProfile.cs` + `MachineComponent.cs` requires a developer to define a hardcoded C# enum in `MachineDefinition.cs` (e.g., `CentrifugalWaterPump` with 14 enum values) and **manually drag every child mesh** into `MachineComponent.GameObjectRef` slots in the Unity Inspector (`MachineProfileEditor.cs`). This blocks rapid onboarding of new customer machines.

**Morph Blueprint — Zero-Manual-Mapping Pipeline:**
1. **Replace Static Enums with a Data-Driven Registry:** Keep `MachineDefinition.cs` enums as an optional legacy fallback, but allow `MachineProfile` to load a JSON/ScriptableObject **Component Manifest** keyed by `assetCode` (synced from `arture_machines` in `arture-appsite`). `Machine_GetComponents` already returns `{ component, description, canHighlight }`—it does not fundamentally require a compile-time C# enum.
2. **glTF Hierarchy + AI Vision/BOM Auto-Mapper (Editor & Runtime):**
   - **Step 1 (Hierarchy & Name Matching):** On `.glb` import (via `glTFast` or Editor post-processor), traverse all `MeshRenderer` nodes. Clean CAD node names (strip `_1`, `SOLID`, `Part_` suffixes) and fuzzy-match against the machine's BOM / `arture_machines` component list.
   - **Step 2 (AI Vision Disambiguation):** For cryptic CAD names (e.g., `ASM_0042_B`), an Editor/cloud pre-processing script renders 6 canonical orthographic/isometric views of the isolated sub-mesh highlighted against the ghosted assembly, and sends them + the BOM list to a multimodal LLM to classify `{ componentId, confidence, autoDescription }`.
   - **Step 3 (Validation):** `MachineInteractionValidator.cs` flags only low-confidence (`< 0.8`) parts for human review, cutting prefab setup from hours to minutes.

---

## 4. Spatial Inspection Mechanics: Exploded Views, Slicing Planes & Flow Shaders

### Industry Patterns
- **Exploded Views (Workshop XR / Gravity Sketch):** Sub-assemblies translate radially or along their primary assembly axis (`Vector3` from parent centroid or explicit `explodeAxis`), often sequenced by BOM depth so fasteners/guards move before internal rotors/impellers.
- **Cross-Section Slicing Planes (Bentley iTwin / Workshop XR):** A virtual plane (controlled by hand/controller or AI command) passes a `Vector4 _SlicePlane` (`xyz = normal`, `w = -dot(normal, point)`) to shaders. Fragments with `dot(worldPos, _SlicePlane.xyz) + _SlicePlane.w < 0` are discarded via `clip()`. Backfaces are rendered in a solid cross-section hatch color (or stencil-capped) so hollow casings look solid rather than paper-thin.
- **Animated Flow & Path Shaders:** Fluid, airflow, and electrical paths use UV-scrolling spline ribbons or directional Fresnel/pulse shaders layered inside semi-transparent casings to show suction-to-discharge flow, cavitation zones, or current paths.

### Adopt or Morph for Arture
**Current Baseline:** `MachineInteraction.cs` already snapshots `RendererState`, applies `Arture/MachineFocus` with an inverted-hull outline, and fades unselected parts to `unselectedOpacity = 0.27f` to reveal internal parts like `Impeller`.

**Adopt Blueprint — 3 New Spatial AI Tools in `MachineInteraction.cs` + `WaterPumpTools.json`:**
1. **`Machine_ExplodeView({ "factor": 0.0..1.0, "axis": "radial|axial", "group": "<optional>" })`:**
   - Cache each `MachineComponent`'s rest `localPosition` on `Awake()`.
   - Compute explosion vectors automatically from `componentBounds.center - machineBounds.center` (with optional per-component override `explodeOffset` in the manifest), lerping smoothly over `0.4s`.
   - Automatically triggers when the AI explains multi-part assembly/disassembly or internal clearances.
2. **`Machine_SlicePlane({ "enabled": true, "axis": "X|Y|Z|custom", "offset": 0.0..1.0 })`:**
   - Upgrade `Assets/Resources/MachineFocus.shader` (and a lightweight `Arture/MachineStandardClip` variant) to accept global shader properties `_ArtureSliceNormal` and `_ArtureSliceDist` + `_ArtureSliceEnabled`.
   - Render a subtle glowing wireframe quad at the slice plane and enable backface solid-fill (`Cull Front` pass with cross-hatch or solid amber/slate tint) so slicing `PumpCasing` cleanly exposes `Impeller` and `PumpShaft` without needing transparency.
   - Allow both **voice control** (*"Cut the pump in half vertically"*) and **direct hand-grab** of the slice plane handle in MR/VR.
3. **`Machine_AnimateFlow({ "type": "fluid|airflow|electrical|off", "speed": 1.0, "faultZone": "<optional>" })`:**
   - Pre-author lightweight spline/tube meshes (e.g., `SuctionFlange` → `Impeller` → `DischargeFlange`) using a single-pass UV-scrolling URP shader with directional chevrons/pulses.
   - When `faultZone` is passed (e.g., cavitation at `Impeller` or overheating at `BearingHousing`), shift the flow shader color gradient from cool cyan to warning amber/red at that segment.

---

## 5. Scale & Ergonomics: Dollhouse (1:10) ↔ 1:1 Floor-Scale MR Toggle

### Industry Patterns
- **Autodesk Workshop XR & ShapesXR** standardize a two-mode spatial contract:
  1. **Tabletop / Dollhouse Scale (~1:10 to 1:5):** Placed on a physical desk/table for omniscient inspection, team huddle, and low-fatigue pointing.
  2. **1:1 True Floor Scale:** Anchored to the physical floor plane (via AR Foundation / Quest Scene Mesh) so technicians can walk around, crouch to check `MountingBolt` / `Baseplate` clearances, or overlay the twin directly onto a physical pump.
- **UX Guardrails:** Never scale the *user* (which causes vergence/vestibular discomfort); scale the *model root* around its bottom-center pivot so it stays grounded on the table or floor.

### Adopt or Morph for Arture
**Current Baseline:** `MachineInteraction.cs` has `Machine_SetScale`, `Machine_Rotate`, and `Machine_Translate`, plus `WorldSpaceUI.cs` billboarding toward `viewerCamera`.

**Morph Blueprint:**
- Add **`Machine_SetScaleMode({ "mode": "tabletop|floor|physical_match" })`** wrapping `Machine_SetScale` + `Machine_Translate`:
  - `tabletop`: Scales model to fit a `0.45m` bounding sphere (`~1:10` for industrial pumps) and positions it at comfortable chest/table height (`0.9m` above floor or on detected horizontal plane).
  - `floor`: Sets scale to `1.0` (`1:1` real-world meters) and snaps `bounds.min.y` to the detected floor plane (`y = 0` in tracking space).
- **Distance-Adaptive `WorldSpaceUI`:** Scale `WorldSpaceUI` cards inversely with camera distance (clamped between `0.5m` and `4.0m`) so text remains crisp at both `0.4m` tabletop inspection and `2.5m` 1:1 floor walkarounds, and clamp card Y-offset above the *current* exploded/sliced bounds.

---

## 6. Live IIoT Telemetry Overlays & Historical Time-Scrubbing

### Industry Patterns
- **Edge-to-Twin Pipeline:** Industrial PLCs/sensors speak **OPC-UA**, **Modbus TCP**, or **MQTT**. Platforms like **Cognite Data Fusion** and **PTC ThingWorx** normalize and contextualize tags (e.g., `PUMP01_DE_TEMP` → `BearingHousing.temperature`) and expose REST/WebSocket/MQTT streams.
- **3D Visualization Modes:**
  1. **Anchored Sensor Badges:** Floating KPI pills (RPM, °C, mm/s RMS vibration, bar/PSI) attached to specific 3D parts with color-coded threshold states (Normal / Warning / Critical).
  2. **3D Thermal & Vibration Heatmaps:** Dynamic shader/material emission tinting on individual meshes based on normalized telemetry values.
  3. **Historical Time-Scrubbing (Azure ADT+ADX / Cognite):** A timeline scrubber pauses live streams, queries a time-series slice `[t - Δ, t]`, and "rewinds" both 3D heatmaps and sensor badges to inspect pre-failure anomalies.

### Adopt or Morph for Arture
**Current Baseline:** `arture-appsite` already tracks `arture_machines` (`assetCode`) and `arture_maintenance_logs`, and `ArtureKnowledgeSync.cs` syncs backend machine/maintenance data into `OfflineKnowledgeStore`.

**Adopt Blueprint — Simulated + Live Telemetry Bridge:**
1. **Backend (`arture-appsite`):** Add a lightweight telemetry endpoint + WebSocket/SSE topic (`/api/machines/[assetCode]/telemetry` and `arture.telemetry` relay event) that supports:
   - **Live Mode:** Subscribes to an MQTT broker (e.g., Mosquitto/EMQX) or HTTP webhook bridge for real OPC-UA/Modbus gateways, **plus a built-in deterministic physics simulator** for `ATR-DEMO-PUMP-001` (e.g., normal `1750 RPM`, `48°C` bearing, `1.8 mm/s` vibration, `0.4 bar` suction / `4.2 bar` discharge, with injectable fault presets like *Bearing Overheat* or *Impeller Cavitation*).
   - **History Mode:** Stores rolling ring-buffer / MongoDB time-series snapshots so `GET /api/machines/[assetCode]/telemetry?at=<ISO8601>` enables time-scrubbing.
2. **Unity Client (`Arture-AR-6000.4.0f1`):**
   - Extend `WorldSpaceUI.cs` with a compact **Telemetry Pill** mode (metric name, live value + unit, sparkline/trend arrow, status icon via `WorldSpaceMessageIcon.cs`).
   - Add **`Machine_ShowTelemetry({ "component": "<optional>", "metrics": ["temp","vibration","pressure","rpm"] })`** and **`Machine_ScrubHistory({ "timestamp": "<ISO8601|relative>" })`** so technicians can say *"Show me bearing temperature over the last 2 hours"* and see both the `BearingHousing` 3D thermal tint and the `WorldSpaceUI` badge update—while the AI correlates the spike against `arture_maintenance_logs` and `OfflineKnowledgeStore`.

---

## 7. Standalone Mobile & Headset Performance Budgets

Running industrial CAD twins on **Meta Quest 3 / 3S** (Snapdragon XR2 Gen 2), **Android XR**, or mobile phones requires strict adherence to mobile tile-based GPU limits:

| Resource | Quest 3 / Standalone XR Target | Critical Failure Mode |
| :--- | :--- | :--- |
| **Frame Rate / Budget** | **72–90 FPS** (**13.8 ms** max CPU+GPU at 72 Hz) | Reprojection, motion sickness, voice/UI hitching |
| **Draw Calls** | **200–600** (medium/complex app); **< 1,000** hard ceiling | CPU render-thread bottleneck (especially with stereo/multiview) |
| **Triangle Count** | **400k–500k** ideal; **1M–2M** max per frame | Sub-pixel triangle quad-shader overhead on tile-based GPUs |
| **Transparency & Overdraw** | Minimize alpha-blended layers | Tile-GPU depth-culling breaks; severe fragment overdraw |

### Adopt or Morph for Arture (Immediate Performance Hardening)
1. **Fix `unselectedOpacity = 0.27f` Overdraw Risk:** In `MachineInteraction.cs`, fading 13 of 14 pump parts to `0.27f` alpha-blended transparency creates multi-layer overdraw on Quest 3/mobile. **Morph:** Offer a **Dithered Screen-Door X-Ray** shader mode in `Arture/MachineFocus` (using Bayer 4x4 `clip()` in the opaque queue) as the default on standalone/mobile GPUs. It preserves Early-Z culling, eliminates back-to-front sorting artifacts, and cuts fragment overdraw by >60%, while keeping `0.27f` true alpha blend optional for high-end PC/Editor.
2. **Eliminate Per-Part Inverted-Hull Draw Calls:** `MachineInteraction.cs` creates an inverted-hull outline mesh for highlighted parts. Ensure the outline pass only runs on the **1–2 active highlighted components** (already the case for `Machine_ShowAnswer`), and merge static sub-parts of the same `MachineComponent` during glTF import to keep draw calls under 300.
3. **Require `glTFast` + `Meshopt` + `KTX2 (UASTC)`** for all runtime-loaded customer twins, with an automated LOD0 (`<150k` tris per machine) / LOD1 (`<50k` tris) budget enforced at ingestion.

---

## 8. Prioritized Adoption Roadmap for Arture

| Priority | Initiative | Target Repo(s) | Why It Matters Strategically |
| :--- | :--- | :--- | :--- |
| **P0** | **Data-Driven `MachineProfile` + glTF Hierarchy Auto-Mapper** | `Arture-AR-6000.4.0f1`, `arture-appsite` | Eliminates manual C# enum + Inspector drag-and-drop; unlocks rapid customer twin onboarding via `.glb`. |
| **P0** | **Dithered X-Ray Mode in `Arture/MachineFocus`** | `Arture-AR-6000.4.0f1` | Protects Quest 3 / mobile AR 72 FPS budget by eliminating alpha-blend overdraw during `Machine_ShowAnswer`. |
| **P1** | **`Machine_SlicePlane` & `Machine_ExplodeView` Tools** | `Arture-AR-6000.4.0f1` | Delivers Bentley/Workshop XR-grade internal inspection via voice + hand plane without CAD re-authoring. |
| **P1** | **Live + Simulated IoT Telemetry on `WorldSpaceUI`** | `arture-appsite`, `Arture-AR-6000.4.0f1` | Bridges static 3D twins to Cognite/ThingWorx-style live asset monitoring (MQTT/HTTP + pump fault simulator). |
| **P2** | **`Machine_AnimateFlow` & `Machine_SetScaleMode` (1:10 ↔ 1:1)** | `Arture-AR-6000.4.0f1` | Adds fluid/cavitation storytelling and seamless tabletop-to-floor-scale ergonomics. |
| **P2** | **Historical Telemetry Time-Scrubbing + 3D Heatmaps** | `arture-appsite`, `Arture-AR-6000.4.0f1` | Enables root-cause post-mortem playback directly in AR, tied to `arture_maintenance_logs`. |
