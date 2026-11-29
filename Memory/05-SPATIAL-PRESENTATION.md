# 05 — Spatial Presentation (indicators, panels, symbols, web) + Meta Quest target

> **Scope**: `Assets/Arture/Spatial/**`, `Assets/Resources/SpatialSymbol.shader`, the card/arrow display path in
> `Assets/Scripts/MachineInteraction.cs`, reserved-region registration in `ProcedureHudMobile/Spatial.cs` and
> `ArtureDebugConsole.cs`, and the Quest packages in `Packages/manifest.json`.
> **Update Rule**: if you change indicator kinds, channels, placement rules, tool schemas, tokens or the Quest setup, update this file.
> **Replaced**: `WorldSpaceUI.cs`, `WorldSpaceMessageIcon.cs` and `WorldSpaceUI.prefab` were deleted; nothing should spawn cards directly any more.

---

## 1. Architecture

```text
AI tools (Spatial_*, Machine_ShowAnswer/ShowMessage)   ProcedureController (pinned step via MachineInteraction)
                        │                                              │
                        ▼                                              ▼
              SpatialPresenter (one per scene, [DefaultExecutionOrder(500)], works in edit mode)
     ├── IndicatorLedger (Core, Unity-free): ids, channel replace/stack, per-kind budget, expiry, clear-on-speech
     ├── SpatialLayoutSolver: places every panel each frame for the medium
     ├── Medium = PhoneAR | Headset (same rule as ProcedureHud.ResolveLayout; MediumOverride for tests)
     └── roots: World (headset canvases, symbols, leader lines)  ·  Overlay canvas (phone cards, sort 350)
                        │
   Indicator (abstract, has optional SpatialAnchor, never owned by it)
     ├── PanelIndicator → TextPanelIndicator (text + confirm cards) · MediaPanelIndicator · WebPanelIndicator
     └── SymbolIndicator (arrows, signs) → HandIndicator (ghost coach hand)
```

- **Anchors** (`SpatialAnchor.cs`): `BoundsAnchor(provider, owner, label, context)`, `TransformAnchor`, `PointAnchor`. `context` = whole machine bounds; panels avoid it. Dead anchor → indicator stays where it is.
- **Channels** (`IndicatorLedger.cs`): `answer`/`tour`/`procedure` Pinned (MachineInteraction owns their lifecycle), `answer.tags` stack 12 pinned, `message` replace + UntilSpeech 20 s, `notes` stack 3 UntilSpeech, `guidance` stack 4 / 25 s, `marks` (tags, links) stack 10 / 30 s, `media`/`web` stack 2 until dismissed, `confirm` 30 s. Budgets: 4 panels, 4 symbols, 2 media/web, 10 marks; pinned is never evicted.
- **MachineInteraction**: highlight logic unchanged. `ShowCard` → `presenter.ShowText` on channel `answer` (Pinned, NearTarget, anchor = selection bounds + machine context). `point_arrow`/`turn_arrow` messages also show a 3D arrow (`ActiveSymbol`, channel `answer.symbol`). Closing the card (X / close dot) = `ClearAnswer` (a pinned step comes back). `ShowCards=false` = highlight only (`uiDisplayed=false`). Relay citations ("Retrieved references:") become the card footer. Public: `ActiveCard`, `ActiveSymbol`, `CreateComponentAnchor(name, out canonical)`, `CreateMachineAnchor()`, `GetMachineBounds()`.

## 2. Files

| File | Responsibility |
| :--- | :--- |
| `Core/SpatialTypes.cs` | Kinds, lifetimes, intents, tones, arrow/sign/hand variants, lenient parsers (`SpatialParse`). |
| `Core/IndicatorLedger.cs` | Channel policies, budgets, expiry, speech clear (EditMode-tested). |
| `Core/WebPolicy.cs` | http(s) only (blocks javascript/file/data/intent/credentials), allow-list, search + YouTube URL builders. |
| `Runtime/SpatialPresenter.cs` | Show/Find/Dismiss/Touch API, capture hide, speech hook, `RegisterReserved`, `UseCaptureCamera` (snapshots). |
| `Runtime/SpatialLayoutSolver.cs` | Headset slots + phone bands (below). |
| `Runtime/Indicator.cs` | `Indicator`, `PanelIndicator` (shell, chip, accent edge, bottom bar, drag), `BodyHeightLimiter`, `PanelDragHandle`. |
| `Runtime/Panels/*` | Text/confirm, media (gallery, size-capped downloads, direct video), web (provider-based). |
| `Runtime/Symbols/*` | Procedural meshes (`MeshBuilder`, `SymbolMeshes`), `SymbolIndicator`, `HandIndicator`, `SpatialAudioCue`. |
| `Runtime/Web/*` | `IWebSurfaceProvider`, `ExternalBrowserProvider` (default), `SpatialWeb.Policy`, `SpatialSettings` (optional Resources asset). |
| `Runtime/LeaderLine.cs` | Leader line + dot (world or screen) and `OffscreenCue`. |
| `Runtime/SpatialTools.cs` | Spatial_* tools + prompt rules S1–S6, Wikimedia Commons image search. |
| `Editor/ArtureQuestSetup.cs` | Install Quest packages, enable Meta OpenXR features, switch Android Quest ↔ Phone. |
| `Editor/ArtureBuild.cs` | `BuildPhone` / `BuildQuest` → `Builds/Android/*.apk`. If Unity's embedded SDK lacks cmdline-tools it switches to `ANDROID_HOME`/`%LOCALAPPDATA%\Android\Sdk`, and uses the newest `ndk/27.*` there when the install has no embedded NDK (this machine: cmdline-tools 16.0, NDK 27.2.12479018 and CMake 3.22.1 were added to the user SDK). |
| `Runtime/Symbols/LinkIndicator.cs` | Low path that hugs the parts (lift ≤ 14 cm, nudged toward the viewer), target ring on both ends, flat chevrons (`SymbolMeshes.FlatChevron`) that march source → destination (arrow/flow; static ends for both; none for line), label on the path's midpoint. Replaced the tall arch (read as decoration, not direction). |
| `Runtime/SpatialTools.Interaction.cs` | Compose, Control, Select, Resize, Preferences tools. |
| `Core/WorkerPreferences.cs`, `Runtime/WorkerPreferenceStore.cs` | Per-worker preferences model (tested) and persistence. |
| `Editor/SpatialSnapshotHarness.cs` | Renders 7 review PNGs (phone + headset) through the real tool paths. |
| `Editor/SpatialDemoMenu.cs` | Play-mode menu that triggers each indicator. |
| `Tests/Editor/SpatialCoreTests.cs` | 33 tests: ledger (incl. marks/tag budgets), parsers, link styles, preferences, web policy. |

## 3. Placement rules

**Headset** (dmm canvases: 1 unit = 1 mm at 1 m, scale = distance/1000, so angular size is constant):
- Candidates per panel. NearTarget: right/left of the **whole machine** (only when that slot's centre is within `ComfortYaw` = 35°, so large machines like the lathe or conveyor don't push cards to the edge of vision), then of the part, then above/below. Peripheral (media/web): right side first (procedure panel is on the left). Reading arc as fallback.
- A slot is valid if inside ±70° yaw / -50..22° pitch and not overlapping other panels, reserved regions (procedure panel, debug pill) or the machine ("work"). Nothing valid → least-overlap slot. Slot kept until invalid for 0.4 s.
- Distance 1.0–1.35 m (never < 0.85), faces the eye with world-up (no roll), lazy-follow frame with a 15° dead zone. Bottom bar: close · grab pill (drag = world-locked) · pin.

**Phone**: cards stack in the top band or the bottom band (above the procedure dock), whichever covers less of the projected machine and never the target; media/web use the bottom band. Leader line from card edge to the target; off-screen target → edge chevron.

## 4. Visual tokens (idiot-xr-ui, Track A Matte Slate)
Slate `rgba(18,21,26,0.90)` + 1.4 dmm light rim, tone colour only on the chip pill and a thin left edge, off-white text `#F2F4F8`. Headset type: title 30, body 18, small 15, chip 14 (floor 13) dmm. Body text: fixed size (never auto-shrunk), +0.2 em line spacing, +0.02 em tracking, scrolls past 9 (headset) / 7 (phone) lines. Signs use safety colours (signal red, safety yellow, blue, green). `SpatialSymbol.shader`: vertex colours linearised, facing-ratio shade, optional ghost rim, faint draw when occluded (ZTest Greater pass). 3D text uses a material at queue 3100 so plates never dim it.

## 5. AI tools

| Tool | Notes |
| :--- | :--- |
| `Spatial_ShowSymbol(symbol, variant, component?, direction?, axis?, label?, seconds?)` | arrow/sign/hand on a component (`machine` = whole). stop/alert/warning/hot/electrical play a chime + controller haptic. |
| `Spatial_ShowText(text, title?, type?, component?, placement?, keep?)` | Short note, beside a part or in view. |
| `Spatial_ShowImage(url | urls | query, caption?)` | Query → Wikimedia Commons (keyless, attribution shown). |
| `Spatial_OpenWeb(url | search | youtube_search, title?, reason?)` | Allow-listed hosts open; others → confirm card, `status: awaiting_confirmation`. |
| `Spatial_Confirm(confirmation_id, accept)` | Voice answer to the card. |
| `Spatial_Dismiss(id | channel | all)` / `Spatial_List()` | `all` also clears the machine card. |

### 5.1 Composition, control, selection, preferences

| Tool | Notes |
| :--- | :--- |
| `Machine_Highlight(components[], title?, answer?, labels[]?, tags?)` | `MachineInteraction`: several parts highlighted together, one group card, a **tag** per part (channel `answer.tags`, pinned, cleared with the answer). |
| `Spatial_ShowSymbol` symbol `tag` / `link` | Tag = dot + name pill on a part. Link = low 3D path `component → to` with end rings, variant `arrow`/`flow` (marching chevrons)/`both`/`line`, label on the path (`LinkIndicator`). Channel `marks` (stack 10). |
| `Spatial_Compose(highlight[], title?, answer?, labels[]?, items[], keep_existing?)` | Whole answer scene in one call; clears notes/messages/guidance/marks first. Item types: text (stacked on channel `notes`), arrow/sign/hand/tag/link, image, web. |
| `Spatial_Control(action, target?, value?, text?)` | Media: play/pause/forward/back/seek/restart/speed/faster/slower/zoom_in/zoom_out/zoom/zoom_reset/pan_*/next/previous/show/mute/unmute/close. Web: open/search/youtube/back/forward/reload/scroll_*/close. Target: id, `media`, `web`, else the selected panel, else the newest fitting one. |
| `Spatial_Select(target \| clear)` | Focus: accent rim on the card; "this/that" commands act on it. Tapping a card (touch or ray) toggles selection too. |
| `Spatial_Resize(target, size \| scale, global?)` | Per-indicator size (panels 0.6–1.8, symbols 0.5–2.5); `global`/`all` = the worker's `panel_scale` preference (saved). |
| `Preferences_Get()` / `Preferences_Set(panel_scale, response_style, density, panel_side, auto_show_media, media_speed, language)` | Per-worker, persisted. The prompt block `TECHNICIAN PREFERENCES` steers answer length and how many indicators to use. |

- **UI parity.** Headset bottom bar: close · grab · pin · − · +. Phone header: A− · A+ · ×, drag the header to move. Media row: prev · −10s · play · +10s · speed (cycles 0.5–2×) · counter · zoom − / + · next (video vs image buttons swap); drag a zoomed image to pan. Web row: back · forward · reload/open again. Everything voice can do has a button and vice versa (except web scroll, which needs an in-app webview).
- **Web history.** `WebPanelIndicator` keeps its own history, so back/forward/reload work with the external browser too (they reopen that page there). An embedding provider implementing `IWebNavigation` gets native back/forward/reload/scroll.
- **Preferences** (`Core/WorkerPreferences.cs`, `Runtime/WorkerPreferenceStore.cs`): `persistentDataPath/worker_prefs.json`, keyed by `OpenAIConfig.workerPhone` → relay `WorkerName` → `workerName` → `default`; atomic write; values clamped on load. `Changed` → presenter re-scales everything, session instructions refresh. A website channel can later write the same JSON fields.
- **Asking about the screen / the world.** `Spatial_List` returns each indicator's content (card text, media state, page URL, selection). Real-world questions use the existing `capture_pov_snapshot` (Memory/04, rule P6); snapshots never contain our UI.
- **Smart composition** lives in the prompt (rules S1–S6 in `SpatialTools.Instructions`): question type → visual (single part → ShowAnswer; several → Highlight; relation/flow → link; action → arrow/hand + one note; hazard → sign; "show me" → image; mixed → one Compose call), bounded by the worker's density preference.

### 5.2 Many panels at once, and procedures

- **Procedure step + extras.** The step part/card are never replaced by answers or groups (see Memory/04 §3.4). The base prompt rule 2 (`ConvoAIMicPermissionStarter`) no longer forces `Machine_ShowAnswer` for every component question: one part → ShowAnswer, several parts/mixed visuals → `Machine_Highlight` / `Spatial_Compose`.
- **Layout under load.** Phone: cards are split between a top and a bottom band, then scaled by one common factor (≥ 0.5) so both bands fit with no overlap. Headset: when several panels compete, all shrink together (≥ 0.75, keeping body text above the 13 dmm floor); candidate slots are a reading grid (3 columns × rows above/at/below the reading line) inside the ±58° field of view; with no free slot the least-overlapping on-screen slot is used, never an off-screen one. Slots are kept for 0.4 s of real time, so the snapshot harness waits between passes.
- **Review images:** `phone_5_procedure_multi` / `headset_5_procedure_multi` (step + group + note + image + web confirm).

## 6. Invariants
1. Only the presenter creates/destroys indicators; everything else holds ids/components and calls `Dismiss`.
2. The presenter hides its roots while `PovCaptureService` captures (snapshots never contain our UI).
3. Pinned procedure step card survives speech and budgets; an answer replaces it and `ClearAnswer` restores it (Memory/04 §3.4 still holds).
4. AI never opens a non-allow-listed host without a user yes; only http(s).
5. No `MaterialPropertyBlock`/Unity objects in MonoBehaviour field initializers (caught by the validator once).

## 7. Meta Quest (target: Quest 3 / 3S)
- Packages: `com.unity.xr.openxr` 1.19, `com.unity.xr.meta-openxr` 2.7, `com.unity.xr.hands` 1.10; AR Foundation/ARCore/ARKit aligned at 6.6.0 (meta-openxr requires it).
- Android keeps **ARCore** as the default loader (phone builds). **Tools ▸ Arture ▸ Quest ▸ Switch Android to Quest (OpenXR)** (or `ArtureBuild.BuildQuest`, which switches, sets min SDK 32, builds and switches back).
- Passthrough MR by default; XRI hands + Touch controllers; POV snapshots can use the Quest passthrough camera via `PovCaptureService.ExternalProvider` (not wired yet).
- In-app browsing: the default provider opens Meta Browser / the phone browser. A texture webview plugin can implement `IWebSurfaceProvider` (`CanEmbed = true`) and render into `WebPanelIndicator.Surface`.

### 7b. Quest APK build (verified: builds, 52 MB; never run on a headset)

`ArtureBuild.BuildQuest` = `ArtureQuestSetup.UseQuest` (OpenXR loader + Meta features + `FixValidationIssues`) → build `Builds/Android/Arture-quest.apk` → restore phone state. OpenXR validation insisted on: **Vulkan** (Occlusion, Temporal Pixel Synthesis, passthrough with URP), **Landscape Left** only, **min Android API 32** (Camera feature), latency "Prioritize Input Polling". These auto-fixes change project-wide settings (orientation, Android graphics APIs), so `BuildQuest` snapshots and restores orientation, graphics APIs and min SDK in a `finally`; `git status ProjectSettings` must be clean after a Quest build. Machine-to-marker alignment on Quest: Memory/06 §2b.

## 8. Where to butt in
- New indicator kind: subclass `PanelIndicator` or `SymbolIndicator`, add `Show*` on the presenter, a ledger kind group if needed.
- New symbol shape: add a cached mesh in `SymbolMeshes`, a variant in `SpatialTypes` + alias in `SpatialParse`.
- Change placement: `SpatialLayoutSolver.BuildHeadsetCandidates` / `SolvePhone`; review with **Tools ▸ Arture ▸ Spatial Snapshots** (PNGs in `Temp/SpatialShots`).
- Allow-list / search engine: create `Resources/SpatialSettings.asset`.
