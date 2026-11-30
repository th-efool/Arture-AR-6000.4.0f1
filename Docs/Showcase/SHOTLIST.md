# Arture showcase: shot list

Rendered by `Arture.Spatial.Editor.ArtureShowcaseHarness` (Tools ▸ Arture ▸ Showcase ▸ Render Showcase Shots; batch `-executeMethod Arture.Spatial.Editor.ArtureShowcaseHarness.RunBatch -shotsDir <dir>`, needs a GPU, not `-nographics`). Every overlay is produced by the real tool code paths (`Machine_*`, `Spatial_*`, procedure step focus, alignment HUD), not painted on.

## Set

One factory bay used for every shot: dark polished concrete with slab seams and yellow safety lines around the work cell, a two-tone back wall with hazard-striped pillars and bright high windows, ceiling light bars, pallets with crates and a red tool cart for depth. Light: warm key from front-left, strong cool rim from the windows, a warm soft-shadowed spot pooling on the machine, a cool fill, distance fog, environment reflections captured from the bay. Pipeline for these renders only: HDR, 4096 shadow maps to 22 m, MSAA. Post: ACES, warm-tinted bloom (threshold 0.9, intensity 1.05), split toning (cool shadows / warm highlights), shallow background depth of field, light film grain, vignette.

Visual language shown: selected parts keep their real colours with an amber rim and outline, the rest of the machine becomes a cool blueprint ghost; links are low paths with marching chevrons and end rings; procedural machines use bevelled meshes.

- **VR** = headset eye view: 2560×1440, 72° vertical FOV, eye at 1.65 m, 1.5–2.4 m from the machine (Quest standing distance).
- **Mobile** = phone held at chest height (1.25–1.35 m), 1080×2340 portrait, 62° FOV, composited into a phone mockup on a dark gradient.

## Shots

| # | File | Medium | Machine | Feature shown | Composition |
| :- | :--- | :--- | :--- | :--- | :--- |
| 1 | `01_vr_lathe_xray_answer.jpg` | VR | CNC lathe | Ask about a part: x-ray reveal of the tool turret inside the guarded enclosure + answer card with leader line | 3/4 from front-left, 2 m back; machine left of centre, card in the free space |
| 2 | `02_vr_pump_water_path.jpg` | VR | Water pump | Compose: 3 parts highlighted with labels, a flow link inlet → outlet, a reference image panel (a render of the twin when offline) | Pump on its stand, 1.5 m, slightly from the left |
| 3 | `03_vr_compressor_safety.jpg` | VR | Air compressor | Guidance symbols: HOT sign on the cylinder heads, ELECTRICAL sign on the pressure switch, twist hand on the drain valve, a warning card | 3/4 from front-right, 1.8 m |
| 4 | `04_vr_conveyor_walkthrough.jpg` | VR | Belt conveyor | Multi-part highlight with name tags (drums, idlers) + "Belt travel" link: marching chevrons along the belt | Long 3/4 view down the line, 2.6 m |
| 5 | `05_mobile_scan_to_summon.jpg` | Mobile | CNC lathe | Scan to summon: the printed marker on the lathe's marker plate inside a tracking reticle, HUD "Found CNC lathe · hold steady" with lock progress | Phone aimed down at the plate, lathe front filling the frame |
| 6 | `06_mobile_compressor_locked_answer.jpg` | Mobile | Air compressor | Locked on: green HUD confirmation + drain-valve answer card on the x-rayed tank | Close, slightly from the right, valve low in frame |
| 7 | `07_mobile_pump_procedure_step.jpg` | Mobile | Water pump | Procedure mode: pinned step card on the motor (step 3/6, same step as shot 9) + "Tighten" arrow on the coupling guard, HUD aligned chip | Classic phone view of the pump on its stand |
| 8 | `08_mobile_conveyor_estop.jpg` | Mobile | Belt conveyor | Safety: press-hand on the emergency stop + warning card on the control box | Phone at the control box end of the line |
| 10 | `09_vr_pump_procedure_running.jpg` | VR | Water pump | Procedure mode mid-run, everything live at once: the real VR procedure panel (step 3 of 6, two steps done, voice chip, Log & next), the pinned step card on the motor, a question answered on top (`Spatial_Compose` keep_existing: casing + impeller glowing with labels, "Where the seal sits" card, motor → impeller drive link) and an ELECTRICAL sign on the terminal box | Close (0.95 m) from the front-left, gaze near eye level; procedure panel at -24° yaw on the left, machine low right, cards stacked right |
| 11 | `10_vr_compressor_panels.jpg` | VR | Air compressor | Every panel kind from one question: cited answer card on the pressure switch, a kept "Daily checks" note, a media panel with a still of the part, a web panel (opened in the device browser, back/forward/open again) + "Compressed air" flow link, HOT sign on the heads, twist hand on the drain valve | 3/4 from front-left, 2.4 m, gaze raised so the upper panels stay in frame |
| 12 | `11_vr_lathe_procedure_prestart.jpg` | VR | CNC lathe | Stored procedure proposed: pre-start card (title, estimate, steps preview, operator, source, snapshot-log switch, Start), the first three step parts tagged, press hand on the E-stop, a "Last run" note, a confirm card before opening a non-allow-listed page | Lathe front, slightly from the left; card on the left |
| 13 | `12_vr_conveyor_procedure_summary.jpg` | VR | Belt conveyor | Run finished: summary card (5/5 done, snapshots, notes, "Synced to plant system", logged POV snapshot thumbnails), drums + tensioner tagged, "Belt travel" chevrons, a logged note on the belt tensioner | From the front-right, 2.4 m, so the tagged tail end clears the summary panel |
| 9 | `00_hero_vr_and_mobile.jpg` | Both | Water pump | Hero: shot 10 (procedure mid-run, `09_…`) and the shot 7 phone (same step) side by side | Wide banner for the README / release / pitch page |

Bar for new shots: dense multi-panel scenes (procedure panel + pinned step + answers/media/web/confirm + symbols/links live together), never a lone label on a part. Post: bloom threshold 0.9, intensity 1.05. Panels must not overlap: if the solver has to stack them, drop a panel or move the camera rather than ship an overlap. Only real app UI (no faked embedded web pages; no webview provider exists yet).
