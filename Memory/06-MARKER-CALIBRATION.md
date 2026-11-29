# 06 — Marker alignment & calibration (lock the 3D machine onto the real one)

> **Scope**: `Assets/Arture/Calibration/**`, `Assets/Resources/MachineCalibrations.json`, the `Marker Alignment` object in `Assets/Scenes/SampleScene.unity`, `Builds/Markers/*-print.png` (generated, not committed).
> **Update rule**: change marker frame, calibration fields, tracking source, defaults format or the debug panel → update this file.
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
| `Runtime/MarkerAlignment.cs` | Scene component. Creates an `ARTrackedImageManager` under the XR Origin at start (library set before activation), follows the marker with smoothing, **auto-locks after 3 s of steady tracking**, applies the calibration (also when locked), finds the machine (`MachineInteraction`) every 0.5 s. API: `Lock/Unlock/Reacquire`, `SimulateMarker(InFront)`, `MarkCalibrationEdited`, `ResetToSaved`, `ZeroCalibration`, `SaveAsDefault`, `ExportJson`, `Compose` (static math). Skips headsets and non-phone platforms. |
| `Runtime/HeadsetMarkerAligner.cs` | Quest touch-alignment wizard (§2b). |
| `Runtime/CalibrationDebugPanel.cs` | The **CAL** panel (overlay, sort 520). Steppers for 7 values with hold-to-repeat, step size Fine/Medium/Coarse (0.002/0.01/0.05 m, 0.5/2/10°, 0.5/2/10 %), Lock/Unlock, Re-acquire, Reset (to saved), Zero, **Save default**, **Copy JSON**, Simulate marker. Hidden during POV capture. |
| `Editor/ArtureMarkerTool.cs` | **Tools ▸ Arture ▸ Calibration ▸ Set Up Marker Tracking** (batch: `-executeMethod Arture.Calibration.Editor.ArtureMarkerTool.SetupBatch`): renders the marker PNG, builds `ArtureMarkers.asset` (image named = MachineID, physical width 0.20 m), adds/updates the `Marker Alignment` object in the scene (library referenced there so the AR build includes it), writes `Resources/MachineCalibrations.json` if missing, exports `Builds/Markers/<id>-print.png` (2048 px). |
| `Tests/Editor/*` | 12 tests: store layering/persistence/corruption, QR structure. |

## 4. Workflow (what a person does)

1. Editor: **Set Up Marker Tracking** (already run for `ATR-DEMO-PUMP-001`; re-run after changing machine id or marker size). Print `Builds/Markers/ATR-DEMO-PUMP-001-print.png` **exactly 20 cm wide, edge to edge**, flat and fixed (matte paper, no glare). If you print a different size, change `markerWidthMeters` (in the library asset and the calibration) to match, or tracked scale is wrong.
2. Build the calibration APK: **Tools ▸ Arture ▸ Build ▸ Android Phone APK - calibration debug (development)** → `Builds/Android/Arture-phone-calibration.apk`. Development builds show the CAL panel; release builds do not (or set PlayerPrefs `arture.calibration.ui` = 1).
3. On the phone, point at the marker; the machine snaps onto it and locks after ~3 s. Open **CAL**, step through position / rotation / scale until the model sits exactly on the real machine. Use Coarse first, then Fine.
4. **Save default** stores it on that device (`persistentDataPath/machine_calibration.json`). To ship it for everyone: **Copy JSON** (clipboard + log), paste the `machines[]` entry into `Assets/Resources/MachineCalibrations.json`, commit.
5. Re-acquire any time the machine drifts (Unlock/Re-acquire); a different phone or a moved marker only needs the marker re-seen, not re-calibration, as long as the marker stays at the same spot on the machine.

## 5. Limits and honest notes

- Image tracking accuracy is typically a few centimetres at 0.5-1.5 m; the calibration compensates for the *fixed* offset, not for tracking noise. Keep the marker large, flat, well lit, and in view when locking.
- ARCore scores plain QR codes poorly, hence the feature border; check the image quality score in the Unity Inspector of `ArtureMarkers.asset` (aim 75+). The QR payload is `arture:marker:<MachineID>` for humans and other scanners; tracking itself does not read it.
- The QR could not be verified with a real scanner in this environment (only structurally tested). The marker tracks regardless.
- One machine at a time (`maxNumberOfMovingImages = 1`); a marker whose name is not the current machine id is ignored (logged once).
- Not done: camera-based detection on Quest (touch alignment instead), live CAL panel in the headset, marker-per-machine selection UI, hiding the machine until aligned.

## 6. Where to butt in

- **Another machine**: give its `MachineProfile.MachineID` a marker: run the tool for that id (extend `SetupAll` to loop machine ids), add its calibration to the defaults JSON.
- **Different tracking source** (Quest camera detector, fixed anchors): call `MarkerAlignment.SetMarkerPose(pose, lockNow)` (headset path) or feed `HandleImage`-style updates; everything downstream (smoothing, lock, calibration, panel) is source-agnostic.
- **Voice**: a `Machine_Calibrate`-style tool could call `Lock/Reacquire`; not added (debug-only by design).
