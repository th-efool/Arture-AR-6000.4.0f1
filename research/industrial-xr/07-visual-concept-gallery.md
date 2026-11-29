# 07 — Visual Concept Gallery (How Competitors Do It & How It Looks in Arture)

> Concept renders grounded in Arture's **Dark Graphite Matte-Glass XR HUD (`#26282D` + `#FF8A1F` Orange)**, **Warm Cream Web Workspace (`#F7F4ED` + `#F59E38` Orange)**, and canonical **Centrifugal Water Pump (`ATR-DEMO-PUMP-001`)**.

---

## 1. Spatial Tether Line & Parametric 3D Action Glyphs (`next-step.md` Ranks `#1` & `#4`)

![Spatial Tether Line & Parametric 3D Tool Glyphs](./images/01-spatial-tether-and-action-glyphs.jpg)

- **Legacy Benchmark (D365 Guides / Vuforia Studio):** Dotted 3D tether ribbons + manually keyframed 3D wrench animations.
- **Arture Morph:** Auto-attaches a glowing `#FF8A1F` `LineRenderer` tether + off-FOV directional pill (`Suction Valve 42° →`) from `ProcedureHudSpatial` to `MachineComponent` bounds, and spawns **parametric 3D action glyphs** (`rotate_ccw`, `45 Nm`, star-sequence `1–4`) from `ProcedureStep` metadata with zero manual keyframing.

---

## 2. VLM "Step Check", Analog Gauge Reader & Shift Pins (`next-step.md` Ranks `#2` & `#5`)

![VLM Step Check, Analog Gauge Reader & Spatial Shift Pins](./images/02-vlm-step-check-and-gauge-reader.jpg)

- **Legacy Benchmark (Vuforia Step Check / Taqtile Manifest):** Custom-trained CV models per part + manual 3D coordinate pins.
- **Arture Morph:** Upgrades `PovCaptureService` (`capture_pov_snapshot`) into a **zero-training VLM Inspector & Analog Gauge Reader** (`GAUGE: 4.8 bar · PASS`, `✓ GUARD VERIFIED`), while `save_field_note` renders as persistent 3D **Shift Pins** (`Watch seal weep`) on `MachineProfile` parts.

---

## 3. Exploded View, Dithered X-Ray, Slicing Plane & IoT Pills (`next-step.md` Ranks `#3`, `#7`, `#12`, `#18`)

![Exploded View, Dithered X-Ray, Slicing Plane & Live IoT Pills](./images/03-exploded-view-dithered-xray-and-slice.jpg)

- **Legacy Benchmark (JigSpace / Bentley iTwin / ThingWorx):** Separate tools for CAD exploded views, cross-sections, and IIoT dashboards.
- **Arture Morph:** Unifies all four into voice-controllable `MachineInteraction` tools: `1:10 TABLETOP | 1:1 FLOOR` scale toggle, `Machine_ExplodeView`, vertical `Machine_SlicePlane` through a Quest-friendly **dithered X-ray** casing, fluid streamlines, and live `WorldSpaceUI` telemetry pills (`1,480 RPM`, `Bearing 64°C`, `2.1 mm/s`).

---

## 4. QR + 2-Point Physical Alignment & Phantom Depth Occlusion (`next-step.md` Ranks `#9` & `#10`)

![QR + 2-Point Physical Alignment & Phantom Depth Occlusion](./images/04-qr-alignment-and-phantom-occlusion.jpg)

- **Legacy Benchmark (Vuforia Model Targets / Quest MRUK / visionOS):** Expensive CAD-silhouette licensing or QR-anchored depth masks.
- **Arture Morph:** `AlignmentAnchor` supports both **QR/AprilTag snap** (`ANCHOR LOCKED · 1.8 mm`) and **2-Point Pin Snap** (`PIN 1` / `PIN 2` on flanges), paired with `Arture/PhantomDepthMask` so the highlighted `#FF8A1F` `Impeller` renders **inside** the real steel volute and **behind** the worker's gloved fingers.

---

## 5. Generative Fault Injection VR Drill & LOTO Gate (`next-step.md` Ranks `#6` & `#17`)

![Generative Fault Injection VR Drill & LOTO Zero-Energy Gate](./images/05-generative-fault-injection-vr-drill.jpg)

- **Legacy Benchmark (Interplay SkillMill / PIXO VR / Strivr):** Expensive hardcoded VR troubleshooting scenarios.
- **Arture Morph:** Runs **AI-generated unscripted fault drills** across 4 tiers (`LEARN · GUIDED · PRACTICE · EXAM MODE`) with mandatory **LOTO Zero-Energy Gates** (`ZERO ENERGY VERIFIED`), thermal/vibration fault symptoms (`9.4 mm/s HIGH VIBRATION`), and voice-reasoned grading (`DIAGNOSIS CORRECT · 96%`) synced to `WorkerProfileView`.

---

## 6. Freeze-Frame Remote Expert Escalation (`next-step.md` Rank `#8`)

![Freeze-Frame Remote Expert Telestration (Browser to Headset)](./images/06-freeze-frame-remote-expert-escalation.jpg)

- **Legacy Benchmark (Librestream Onsight / Vuforia Chalk):** Live video calls where experts start blind and fight factory Wi-Fi jitter.
- **Arture Morph:** **"AI-First, Expert-Second Escalation."** Browser expert in `arture-appsite` sees the `AI Escalation Pre-Brief`, draws `#F59E38` annotations onto a crisp `PovCaptureService` freeze-frame (`Replace worn O-ring`), pushes the highlight to the headset, and saves the resolution into an SOP.

---

## 7. Shadow Mode (10-Min Narration → SOP) & Conditional Branching (`next-step.md` Ranks `#11` & `#13`)

![Shadow Mode & Conditional Branching SOP](./images/07-shadow-mode-and-branching-sop.jpg)

- **Legacy Benchmark (Vuforia Expert Capture / Tulip):** Manual video chopping and flowchart wiring.
- **Arture Morph:** Senior tech runs **`● SHADOW MODE · 04:18`** while narrating a repair; `PovCaptureService` + Realtime transcript auto-compiles a conditional branching `ProcedurePlan` (`PASS → Torque 45 Nm` vs. `WEAR > 0.5mm → Seal Swap SOP`) ready for 1-click **`Publish OTA`**.

---

## 8. Zero-Unity Web Studio & OEM QR Digital Passport (`next-step.md` Ranks `#14`, `#16`, `#19`)

![Zero-Unity Web Studio & OEM QR Digital Product Passport](./images/08-zero-unity-studio-and-oem-qr-passport.jpg)

- **Legacy Benchmark (Unity Asset Transformer / JigSpace):** Unity/CAD specialists required to map parts and rebuild binaries.
- **Arture Morph:** Upload `WaterPump.glb` + `Pump_Manual.pdf` in `arture-appsite` → AI auto-maps `14/14` parts and streams OTA via `glTFast`. Meanwhile, an **OEM QR Digital Passport** (`ATR-DEMO-PUMP-001`) opens an instant phone 3D + voice AI manual with `ISO 9001 Verified Log` tracking.
