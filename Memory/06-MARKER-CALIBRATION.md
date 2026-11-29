# 06 — Machines, marker alignment & calibration (recognise, summon, lock the 3D machine onto the real one)

> **Scope**: `Assets/Arture/Machines/**` (catalog, summoner, machine voice tools), `Assets/Arture/Calibration/**`, `Assets/Resources/MachineCatalog.json`, `Assets/Resources/MachineCalibrations.json`, `Assets/Resources/Machines/*.prefab`, the `Marker Alignment` object in `Assets/Scenes/SampleScene.unity`, `Builds/Markers/*-print.png` (generated, not committed).
> **Update rule**: change the catalog format, summoning, marker frame, calibration fields, tracking source, defaults format, the alignment HUD or the debug panel → update this file.

---

## 0. Add a machine (the whole recipe)

1. Make the prefab: root has `MachineProfile` (MachineID = asset code, Name, MachineType, every part's `GameObjectRef`) + `MachineInteraction`. New machine **type**? Add a `MachineType` value and a public nested enum of **the same name** in `MachineDefinitions` (with `[Description]` per part); no switch to edit (`GetComponentEnumType` uses reflection).
2. Select the prefab ▸ **Tools ▸ Arture ▸ Machines ▸ Add Selected Prefab To Catalog**. It moves the prefab under `Assets/Resources/Machines/` if needed, writes the `MachineCatalog.json` entry, and runs marker setup (marker image, library entry, calibration default, printable).
3. If the model needs a size factor, set `authoredScale` in the entry (the pump is `3`). Optional: `aliases` (old tags, nicknames, nameplate serials), `location`, `markerWidthMeters`.
4. **Tools ▸ Arture ▸ Machines ▸ Validate Catalog** (batch `-executeMethod Arture.Machines.Editor.MachineCatalogEditor.ValidateBatch`, exits 1 on any `[FAIL]`).
5. Print `Builds/Markers/<id>-print.png`, calibrate with the CAL panel (§4), paste the JSON into `MachineCalibrations.json`.

Nothing else: recognition, summoning, voice switching, prompt context and speech vocabulary (part names) follow from the catalog + profile.

## 0b. Catalog & summoning (`Assets/Arture/Machines/`)

```text
marker seen (image name / QR payload) ─┐
voice "switch to the lathe" ───────────┼─► MachineSummoner.Resolve ─► Summon(id)
last machine on launch ────────────────┘          │ scene machine with that id? use it : Instantiate Resources/<prefab> (once, then parked)
                                                  │ old machine SetActive(false) (clears its visuals), new one active
                                                  │ ToolBindings aimed at a machine → Retarget(new) ; prompt refresh ; PlayerPrefs last id
                                                  ▼
                              MachineSummoner.ActiveChanged ─► MarkerAlignment (adopt, Reacquire) ─► HUD / headset aligner
```

- `Core/MachineCatalog.cs` (Unity-free, asmdef `Arture.Machines.Core`, tests in `Tests/Editor`): entries `{machineId, displayName, machineType, prefab, authoredScale, markerWidthMeters, aliases[], location}` + `defaultMachineId`. `TryResolve` accepts the reference-image name, `arture:marker:<id>` (printed QR), `arture://machine/<id>`, URLs with `?asset=`/`assetCode=`/`machine=`, bare ids, aliases (ids always beat aliases). `FindByName` matches spoken names by shared words (ambiguous → null). Broken JSON → empty catalog, never a crash.
- `Runtime/MachineSummoner.cs` (`[Arture Machines]`, auto-created after scene load when there is a catalog or a machine): adopts the scene machine (or restores the last-used / default one), `Summon(reference, force, out error)`. **Only the active machine is enabled**, so `FindAnyObjectByType<MachineInteraction>()` everywhere keeps meaning "the active machine". A running procedure blocks switching unless `force`. Spawned prefabs are instantiated under an inactive parent (never toggles the prefab asset); missing `MachineInteraction` is added with defaults (warning).
- `Runtime/MachineTools.cs` voice tools: **`Machine_ListKnown`**, **`Machine_Switch {machine, force?}`**, **`Machine_Align {action: status|realign|place_here|lock|unlock}`** + prompt block (`MACHINES:` active machine, others, rules M1-M4) + speech vocabulary (`ConvoAIMicPermissionStarter.RegisterVocabularyProvider`: machine names + the active type's part names, spoken form).
- `Editor/MachineCatalogEditor.cs`: Add Selected Prefab, Validate Catalog, **Apply Scene Machine Components To Prefabs** (scene-only root components → prefab, so summoned copies behave like the scene one; used once for the pump's `MachineInteraction`).
- `ToolBindings.Retarget(GameObject)` / `Target` (package) lets the `Machine_*` tools follow the active machine.
> **Status**: implemented and unit/validator-tested; **not yet tested on a physical phone or headset** (needs a printed marker). Phone (ARCore/ARKit) uses image tracking; Quest uses **touch alignment** (§2b), because `com.unity.xr.meta-openxr` 2.7 exposes camera images but no image/marker tracking.

---

## 1. What it does

A printed marker (a QR code inside a high-contrast feature border) is fixed next to the real machine. The phone sees it (AR Foundation **image tracking**), and the 3D machine is placed at `marker pose × calibration`, so it overlays the real one with the right position, orientation and size. The calibration (offset + rotation + scale, relative to the marker) is tuned live in a debug panel and then saved as that machine's default.

```text
printed marker ──ARTrackedImageManager──► MarkerAlignment ──► machine transform
                      (name = MachineID)        │  smoothing, lock, calibration
                                                 ▼
                          CalibrationStores.Store (defaults JSON + device overrides)
CAL debug panel ──edits──► MarkerAlignment.Calibration ──Save default──► device override / Copy JSON ──► shipped default
```

## 2. Frames and conventions (do not change without updating the printed workflow)

- **Marker frame** = the AR Foundation tracked-image frame: origin at the marker centre, **+Y out of the print's surface**, **+Z toward the top edge of the print** (the "TOP" arrow is printed there), +X to its right.
- `machine.position = marker.position + marker.rotation * (posX,posY,posZ)` (metres, marker frame)
- `machine.rotation = marker.rotation * Euler(rotX,rotY,rotZ)` (degrees)
- `machine.localScale = authoredScale * scale` (the pump is authored at ×3 in the scene; `scale` multiplies that)
- Tested in `MachineInteractionValidator` check 11 (`MarkerAlignment.Compose`).

## 2b. Quest: touch alignment (no camera detection)

`HeadsetMarkerAligner` (auto-added by `MarkerAlignment` when a headset is running) walks the worker through three touches on the printed marker, using a right controller tip (`devicePosition + rotation * forward * 0.05 m`; trigger confirms) or, without controllers, the right index fingertip (XR Hands; pinch confirms):

1. the **centre** of the marker, 2. the **middle of its top edge** (where the TOP arrow points), 3. the **middle of its right edge** (facing the marker).

`MarkerAlignment.PoseFromThreePoints` turns them into the **same marker frame** as image tracking (+Z centre→top, +X right, +Y = cross(Z,X), out toward the viewer), then `SetMarkerPose` locks the machine. Calibration numbers tuned on a phone therefore apply on Quest unchanged (validator check 12 covers the math, including rejecting collinear points). It starts ~3 s after a machine exists and no marker pose is set; **Y** (left controller) restarts, **B** (right) cancels. Cards use the normal spatial presenter; green dots show captured points, an orange dot shows the tip.

Limits: accuracy = how precisely you touch (~1-2 cm) plus the controller tip bias (`ControllerTipForward`, adjust if touches look offset); no live CAL panel in the headset (the panel is a screen overlay): calibrate on a phone, ship the numbers in `MachineCalibrations.json`. A camera-based detector on the Quest passthrough camera (`ARCameraManager` CPU images) is the future upgrade; `MarkerAlignment.SetMarkerPose` is the entry point for it.

## 3. Files

| File | Role |
| :--- | :--- |
| `Core/MachineCalibration.cs` | `MachineCalibration` (posXYZ, rotXYZ, scale, markerWidthMeters; `Normalize` clamps) and `CalibrationStore` (shipped defaults + per-device overrides, atomic JSON, corrupt-file safe, `ExportJson`). Unity-free, tested. |
| `Core/QrEncoder.cs` | Small QR encoder (byte mode, level L, versions 1-5, mask 0) used only to print the label. Tested: Reed-Solomon syndromes, BCH format bits, finder/timing/dark module. No third-party library (a downloaded DLL was refused by the permission classifier; do not re-add one without the user's OK). |
| `Runtime/MarkerAlignment.cs` | Scene component. Creates an `ARTrackedImageManager` under the XR Origin at start (library set before activation), follows the marker with smoothing, **auto-locks after 3 s of steady tracking** (pose within `steadyMeters` 1.5 cm / 2°; `LockProgress` 0..1), applies the calibration (also when locked). Resolves marker names through the catalog: **another machine's marker summons that machine** (refused during a procedure → `Notice`). **Drift refinement** while locked: marker steady ≥1 s and off by >2 cm / 2.5° → eases back (image tracking only). **Hide until aligned** on phones (renderers off until the first marker pose). `PlaceInFront()` = no-marker fallback (state `Placed`). Events: `Changed`, `LockedOn`, `Notice`. API also: `Lock/Unlock/Reacquire`, `SetMarkerPose`, `AcceptMarkerPose` (any detector), `SimulateMarker(InFront)`, calibration edit/save/export, `Compose`/`PoseFromThreePoints`/`PosesDiffer` (static math). Skips headsets and non-phone platforms for tracking. |
| `Runtime/AlignmentStatusHud.cs` | Worker-facing phone pill (shipped builds too): Searching ("Point at the marker on X", **Place here** after 6 s) → Tracking ("Hold steady" + lock progress) → Locked (green + vibration, then a dimmed "Aligned" chip with two-tap **Re-align**) / Placed by hand (**Use marker**). Shows `Notice`s. Hidden on headsets, without tracking, during POV capture. Sort order 470. |
| `Runtime/HeadsetMarkerAligner.cs` | Quest touch-alignment wizard (§2b). Restarts by itself when another machine is summoned; `Restart()` for voice `Machine_Align realign`. |
| `Runtime/CalibrationDebugPanel.cs` | The **CAL** panel (overlay, sort 520). Steppers for 7 values with hold-to-repeat, step size Fine/Medium/Coarse (0.002/0.01/0.05 m, 0.5/2/10°, 0.5/2/10 %), Lock/Unlock, Re-acquire, Reset (to saved), Zero, **Save default**, **Copy JSON**, Simulate marker. Hidden during POV capture. |
| `Editor/ArtureMarkerTool.cs` | **Tools ▸ Arture ▸ Calibration ▸ Set Up Marker Tracking** (batch: `-executeMethod Arture.Calibration.Editor.ArtureMarkerTool.SetupBatch`): for **every catalog machine plus any scene machine**: renders the marker PNG, adds/updates its `ArtureMarkers.asset` entry (image named = MachineID, physical width = `markerWidthMeters`), adds a missing identity entry to `Resources/MachineCalibrations.json` (tuned entries untouched), exports `Builds/Markers/<id>-print.png` (2048 px); then wires the `Marker Alignment` object in the scene. |
| `Tests/Editor/*` | 12 tests: store layering/persistence/corruption, QR structure. |

## 4. Workflow (what a person does)

1. Editor: **Set Up Marker Tracking** (already run for `ATR-DEMO-PUMP-001`; re-run after changing machine ids, the catalog or marker sizes). Print `Builds/Markers/ATR-DEMO-PUMP-001-print.png` **exactly 20 cm wide, edge to edge**, flat and fixed (matte paper, no glare). If you print a different size, change `markerWidthMeters` (in the library asset and the calibration) to match, or tracked scale is wrong.
2. Build the calibration APK: **Tools ▸ Arture ▸ Build ▸ Android Phone APK - calibration debug (development)** → `Builds/Android/Arture-phone-calibration.apk`. Development builds show the CAL panel; release builds do not (or set PlayerPrefs `arture.calibration.ui` = 1).
3. On the phone, point at the marker (the HUD pill guides: searching → hold steady → locked + vibration); the machine snaps onto it and locks after ~3 s of steady view. Open **CAL**, step through position / rotation / scale until the model sits exactly on the real machine. Use Coarse first, then Fine.
4. **Save default** stores it on that device (`persistentDataPath/machine_calibration.json`). To ship it for everyone: **Copy JSON** (clipboard + log), paste the `machines[]` entry into `Assets/Resources/MachineCalibrations.json`, commit.
5. Re-acquire any time the machine drifts (Unlock/Re-acquire); a different phone or a moved marker only needs the marker re-seen, not re-calibration, as long as the marker stays at the same spot on the machine.

## 5. Limits and honest notes

- Image tracking accuracy is typically a few centimetres at 0.5-1.5 m; the calibration compensates for the *fixed* offset, not for tracking noise. Keep the marker large, flat, well lit, and in view when locking.
- ARCore scores plain QR codes poorly, hence the feature border; check the image quality score in the Unity Inspector of `ArtureMarkers.asset` (aim 75+). The QR payload is `arture:marker:<MachineID>` for humans and other scanners; tracking itself does not read it.
- The QR could not be verified with a real scanner in this environment (only structurally tested). The marker tracks regardless.
- One machine live at a time (`maxNumberOfMovingImages = 1`); a marker of another catalog machine switches to it (not during a procedure); a marker not in the catalog is ignored (logged once).
- Drift refinement trusts the marker over the world map only when the marker is steady for 1 s; a moved marker therefore also moves the locked machine (intended: re-mount = re-align).
- Not done: camera-based detection on Quest (touch alignment instead), live CAL panel in the headset, persistent spatial anchors across app restarts, on-device test of the summon/switch flow.

## 6. Where to butt in

- **Another machine**: §0. Code changes are only needed for a new `MachineType` (enum value + same-named nested enum).
- **Different tracking source** (Quest camera detector, fixed anchors, a QR reader): feed poses with `MarkerAlignment.AcceptMarkerPose(pose)` (follow + steady lock) or `SetMarkerPose(pose, lockNow)` (direct); decoded QR text goes through `MachineSummoner.Resolve(payload)` → `Summon(id, false, out err)`. Everything downstream (smoothing, lock, refine, calibration, HUD, panel) is source-agnostic.
- **React to machine switches**: subscribe `MachineSummoner.ActiveChanged (machine, entry)`.
- **Voice**: `Machine_Align` / `Machine_Switch` / `Machine_ListKnown` live in `Assets/Arture/Machines/Runtime/MachineTools.cs`; calibration editing stays debug-only by design.
