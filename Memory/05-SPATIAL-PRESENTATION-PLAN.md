# 05 — Spatial Presentation System (Indicators, Panels, Symbols, Web) — DESIGN PLAN

> **Status: DESIGN ONLY. Nothing in this file is implemented yet.** It replaces the current
> `WorldSpaceUI` answer card. When a phase lands, move its facts into the "Files" and "Invariants"
> sections and mark the phase done. Do not treat class names here as existing code until then.
>
> **Scope when built**: `Assets/Arture/Spatial/**` (new), the `Machine_*` display tools in
> `Assets/Scripts/MachineInteraction.cs`, `SetPinnedFocus`, and the shared UI kit now living in
> `Assets/Procedures/UI/ArtureUi*.cs`.

---

## 1. What is wrong today

| Problem | Cause in code |
| :--- | :--- |
| Ugly card | `WorldSpaceUI` builds its own look (hard-coded colours, accent bar, "POINT ARROW" header text) instead of using `ArtureUiTheme` / `ArtureUiKit` that the procedure HUD uses. |
| Unreadable | Fixed-size rect + TMP **auto-size** (18–30) shrinks long answers; size is in canvas units, so on a phone it gets tiny at distance and in VR it has no angular-size rule. The header label wastes space on the type name. |
| Hard bound to a component | `MachineInteraction` owns the only card (`activeLabel`), spawns it, positions it every `LateUpdate` above `selectedObject` bounds, and destroys it when `selectedObject` is null. No card can exist without a machine selection. |
| Same placement for AR and VR | One rule ("above the bounds, face the camera") for both mediums. It covers the part it explains, can go off-screen on a phone, and is not at a comfortable reading distance in a headset. |
| One indicator at a time | A single `activeLabel` field. A second message replaces the first; no way to show an arrow *and* a text panel. |
| Arrows are 2D glyphs | `WorldSpaceMessageIcon` draws a 46 px icon inside the card. There are no real 3D direction cues on the part. |

---

## 2. Target architecture

```text
AI tools (Spatial_* + legacy Machine_ShowAnswer/ShowMessage)      UI / Procedure / Tours
                 │                                                         │
                 ▼                                                         ▼
        ┌────────────────────────── SpatialPresenter (one per scene) ──────────────────────────┐
        │  Show(IndicatorRequest) → handle   Update(handle, …)   Dismiss(handle | channel)      │
        │  Channels + lifetime policy  ·  max-concurrent budget  ·  priority                   │
        │  MediumProfile (PhoneAR | Headset) — chosen once, same detection as ProcedureHud      │
        └──────────────┬──────────────────────────────┬────────────────────────────────────────┘
                       │                              │
              SpatialLayoutSolver               IndicatorFactory
     (where every indicator goes, each frame)   (builds the right view for the medium)
                       │                              │
                       ▼                              ▼
   Anchors ───────► Indicator (abstract)
                    ├── PanelIndicator (2D content on a canvas)
                    │     ├── TextPanel        title, body, citations, type chip
                    │     ├── MediaPanel       image(s), video clip
                    │     └── WebPanel         embedded browser surface (provider-based)
                    ├── SymbolIndicator (3D mesh on/at the target)
                    │     ├── ArrowIndicator   point, push, pull, lift, lower, rotate CW/CCW, slide
                    │     ├── SignIndicator    stop, alert, warning, notice, info, check/ok, no-touch, hot
                    │     └── HandIndicator    press, grab, twist, pull lever, point
                    └── LinkIndicator (leader line / tether joining a panel to its anchor)
```

### 2.1 `Indicator` (abstract base)
Every visual thing the presenter shows. Knows nothing about machines.

| Member | Meaning |
| :--- | :--- |
| `Id`, `Kind`, `Channel`, `Priority` | Identity and arbitration. |
| `IndicatorAnchor Anchor` | What it is about (may be `None`). |
| `PlacementIntent Intent` | `OnTarget`, `NearTarget`, `Reading`, `Peripheral`, `Docked`, `Free`. The solver turns this into a pose. |
| `Lifetime` | `Transient(seconds)`, `UntilSpeech`, `Pinned`, `UntilDismissed`. |
| `Vector2 PreferredSizeMeters` / `ScreenSize` | Reported by the view after layout, used by the solver for collision. |
| `Show() / Hide() / Apply(pose)` | Animated in/out (scale + fade, 120–180 ms). |
| `Interactable` | Whether it accepts pokes/rays (pin, close, scroll, drag). |

### 2.2 Anchors (the fix for "hard bound to a component")
An indicator *may* point at something; it never *belongs* to it.

| Anchor | Source | Notes |
| :--- | :--- | :--- |
| `None` | free-floating | Placed by the solver in the reading zone, stays where placed (world-locked). |
| `ComponentAnchor(machine, componentId)` | `MachineProfile` | Resolved through `MachineInteraction.ResolveComponentIdentifier`; gives bounds + a surface point. |
| `MachineAnchor(machine)` | machine root bounds | Whole-machine messages. |
| `WorldPointAnchor(pos, normal)` | raycast / AR plane hit | Arrow on a spot that is not a modelled part. |
| `TransformAnchor(t)` | anything | Future: hands, tools, QR markers. |

If the anchor disappears (machine removed, part hidden) the indicator falls back to `None` instead of being destroyed. Today the card self-destructs in `UpdateLabel`.

### 2.3 Channels and lifetime (moves out of `MachineInteraction`)
| Channel | Replace rule | Default lifetime | Used by |
| :--- | :--- | :--- | :--- |
| `answer` | newest replaces | `UntilSpeech` + 12 s | `Machine_ShowAnswer` |
| `message` | newest replaces | 12 s | `Machine_ShowMessage`, `Spatial_ShowText` |
| `guidance` | stack, max 3 | until replaced | `Spatial_ShowSymbol` (arrows/signs/hands) |
| `procedure` | single, `Pinned` | until procedure ends | `SetPinnedFocus` (answer covers it, comes back after) |
| `tour` | single | 6 s step | component tour |
| `media` / `web` | stack, max 2 | `UntilDismissed` | images, browser |

Today's rules (pinned step survives speech, answer covers pinned and restores it, 0.25 s grace after showing, 12 s auto-clear) become **channel policies**, so the procedure invariants in Memory/04 §3.4 keep holding.

---

## 3. Medium profiles (AR phone ≠ headset)

Chosen once at start with the same check as `ProcedureHud.IsHeadMountedDisplayRunning()`, overridable by a PlayerPrefs key like the procedure layout. Each indicator kind asks the profile for its **view** and **placement rules**.

| Concern | Phone AR (handheld, ARCore/ARKit) | Headset (VR / passthrough MR) |
| :--- | :--- | :--- |
| Text panels | **Screen-space callout card** in the safe area (top or side band, never over the procedure dock), plus a small **world pin** on the part and a leader line from the card edge to the projected pin. Readable at any distance because it is screen sized. | **World-space panel** in Shell 3: 1.0–1.35 m (never < 0.85 m, VAC), pitch 0° to -15°, yaw within ±30°, sized in dmm (§3.1), lazy-follow, yaw-only billboard, tethered to the part with a leader line. |
| Width / text | Max ~88% of short side, body 34–40 sp equiv, max ~45 chars/line, auto-**height** (scroll after 7 lines), never auto-shrink. | 420–520 dmm wide (flat: < 35° FOV), max ~55 chars/line, auto-height, scroll after 9 lines. |
| Symbols | World-space on the part (they are spatial cues), min on-screen size clamp so a far arrow is still visible; off-screen target → **edge-of-screen chevron** pointing to it. | World-space on the part, constant-angular-size clamp; target outside FOV → **peripheral chevron** in the lower field of view. |
| Media / web | Full-screen sheet (or half sheet) over the camera, swipe down to close. | Large world panel 1.2–1.5 m away, 30–40° off the work area, grabbable and pinnable. |
| Interaction | Tap (UGUI raycast), swipe; voice. | XRI poke + ray, grab handle bar to move, pin button; voice. |
| Motion | Card slides in from its band; pin pulses once. | Fade + scale in, lazy-follow (spring-damper) with ±15° dead zone, never head-locked. 1 s hold "recenter" glides all panels back into the comfort arc. |
| Chrome | Close button top-right in the card (thumb reach). | Bottom grab bar (140 × 10 dmm, 22 dmm below the panel), close dot on its left, pin next to it. Never a top-edge handle. |

The procedure HUD already uses this split (`ProcedureHudMobile` vs `ProcedureHudSpatial`); the presenter must **reserve the HUD's screen/world regions** so the two never overlap (procedure dock on the phone, the -24° panel and the +26° toast in the headset).

### 3.1 Design rules (from the `idiot-xr-*` skill suite)

Installed globally (`~/.claude/skills`, `~/.gemini/antigravity/skills`, `~/.codex/skills`): `idiot-xr-director`, `idiot-xr-ux`, `idiot-xr-interaction`, `idiot-xr-ui`. Their artifacts are folded into this file instead of a separate `xr-studio/` folder.

- **Track: A — Industrial / machine training.** Voice-first, coach-style guidance, no typing.
- **Material: Matte Precision Slate.** Panel `rgba(18,21,26,0.90)`, no neon and no bloom on UI (the amber part highlight is the only glow). Type colour lives on the chip and a thin edge only. Off-white text `#F2F4F8`, never pure white.
- **Headset tokens (dmm: 1 dmm = 1 mm at 1 m; world size = dmm × distance / 1000):** text floor 13, body 18, title 32, hit target 60 (floor 48), hit gap 16, panel radius 32, rim 1.4. Panels keep their angular size when moved (scale by `d / d_ref`).
- **Text rendering:** TMP SDF, weight Medium/SemiBold (no thin weights), line height 1.4, letter spacing +0.02 em, world canvases at ≥ 1024 px per metre.
- **Leader lines and pins:** 1.6 dmm line from the exact surface point → 6 dmm dot → card. Overlapping far pins cluster into a numbered badge (`+3`). Pins on 1:1 machines use clamped angular scale `clamp(0.7, 2.2)`.
- **Two channels for danger:** `stop` / `alert` / `warning` always pair the visual with an audio cue (and a haptic pulse on controllers), because the user may not be looking.
- **Hand symbol = coach ghost hand:** a translucent hand at the target performing the motion (Osso VR style), not a cartoon icon.
- **Interaction (headset):** XRI poke with backplate and press hysteresis, filtered ray (One-Euro) for far panels, hover state before commit, audio tick on hover/press. Media transport controls fade out when gaze/ray leaves them.
- **Z-shells:** symbols and pins on the machine (Shell 3/4 at the machine's distance), reading panels Shell 3, media/web panels Shell 3 off to the side, nothing readable in Shell 1.
- **Anti-slop checks before each phase ships:** no head-locked canvas, no unbacked text over passthrough, no text under 13 dmm, no reading panel closer than 0.85 m, no top grab bar, no flat panel wider than 45°.

---

## 4. `SpatialLayoutSolver` — how many panels coexist

Runs in `LateUpdate`, after anchors have moved. Pure maths in a Unity-free core assembly (like `Arture.Procedures.Core`) so it can be EditMode-tested.

1. **Zones per medium.** Phone: `TopBand`, `SideBands`, `Pin` (world), `Sheet`. Headset: `OnTarget`, `NearTarget` ring around the anchor, `Reading` arc (±30° yaw, 0°..-15° pitch, 1.0–1.35 m), `Peripheral` (±35–55°), `Reserved` (procedure HUD, debug console).
2. **Slots, not free positions.** Each zone has ordered slots. An indicator takes the first slot that (a) does not overlap a higher-priority indicator, (b) does not cover its own target's projected bounds, (c) is inside the view. Hysteresis: it keeps its slot unless it becomes invalid for > 0.4 s, so panels don't jump around.
3. **Budget.** At most 1 text panel + 3 symbols + 2 media/web panels visible. Over budget → the lowest priority collapses to a chip (title only) in its zone; tapping/looking at the chip expands it.
4. **Grouping.** A text panel and the symbols on the same anchor form a group: symbols on the part, panel in `NearTarget`/callout, one leader line.
5. **User override wins.** A panel the user dragged or pinned is world-locked and removed from automatic placement until it is unpinned.
6. **Occlusion of the work.** Never place a panel between the eye and the highlighted component; prefer the side away from the user's dominant hand in the headset (configurable).

---

## 5. Indicator kinds in detail

### 5.1 TextPanel (replaces `WorldSpaceUI`)
- Built from `ArtureUiKit` / `ArtureUiTheme` (moved to a shared `Arture.UI` assembly so both Procedures and Spatial use it).
- Layout: type chip (icon + 1 word, coloured) · title · body · optional citation footer (`Pump_Manual.pdf · p.14`) · close / pin buttons in the headset.
- Content-driven height (`LayoutGroup` + `ContentSizeFitter`), fixed font sizes per medium, scroll beyond max lines. No TMP auto-size.
- Type colour only on the chip and a thin edge; the body stays neutral for contrast (≥ 7:1 on its background).

### 5.2 Symbols
| Family | Variants | Animation |
| :--- | :--- | :--- |
| Arrow | point, push (into surface), pull (out), lift, lower, slide L/R, rotate CW/CCW (curved), tighten/loosen | travel along the direction, 1.2 s loop |
| Sign | stop (octagon), alert, warning (triangle), notice/info, ok/check, do-not-touch, hot surface, electrical | gentle pulse; stop/alert flash twice on show |
| Hand | press, grab, twist, pull lever, point | 2–3 key-pose loop |

**Assets — recommendation:** generate arrows and signs **procedurally** (extruded 2D outlines + bevel, tinted with a single unlit/emissive material that renders on top with depth-fade). Reasons: no licensing, tiny, colour per type, any length/curve for rotate arrows. The **hand** is the one shape worth a model: a CC0 low-poly hand (e.g. from Kenney / Quaternius / Poly Pizza CC0) imported as `.glb` with `com.unity.cloud.gltfast`, or as `.fbx`, with 4–5 pose variants. Downloading it needs your OK at implementation time.

### 5.3 MediaPanel
Images from a URL (`UnityWebRequestTexture`, size-capped, cached) or from the RAG store (manual page images later). Gallery with next/prev. Video via `VideoPlayer` for direct `.mp4` URLs only.

### 5.4 WebPanel + browsing
Behind an interface so the choice can change per platform:

```text
IWebSurfaceProvider
 ├── ExternalBrowserProvider    Application.OpenURL — leaves the app; works on every target today, free
 ├── OverlayWebViewProvider     native screen overlay webview (phone only, not world-space)
 └── EmbeddedWebViewProvider    texture-based webview usable as a world-space panel (needed for VR)
```
- YouTube: embedded webview loads `youtube.com/embed/<id>`; with the external provider it opens the YouTube app.
- "Search the web for …": needs a search API (or open a search results page in the webview).
- **Safety:** every AI-initiated navigation shows a confirm chip ("Open youtube.com? Yes / No", voice "yes" works) unless the domain is on an allow-list in `OpenAIConfig`. No form filling / credentials from the AI. The confirmation lives in the presenter, not in the tool.

---

## 6. AI tool surface (planned)

New, registered through `AgentToolRegistry` from a `SpatialTools` component:

| Tool | Args (summary) | Returns |
| :--- | :--- | :--- |
| `Spatial_ShowText` | `title, body, type, component?, placement?, pin?` | `{ ok, id }` |
| `Spatial_ShowSymbol` | `symbol (arrow/sign/hand), variant, component? \| point?, direction?, label?` | `{ ok, id }` |
| `Spatial_ShowImage` | `url \| query, caption?` | `{ ok, id }` |
| `Spatial_OpenWeb` | `url \| search, reason` | `{ ok, id, status: opened\|awaiting_confirmation\|blocked }` |
| `Spatial_Dismiss` | `id \| channel \| "all"` | `{ ok, dismissed }` |
| `Spatial_List` | — | what is on screen now, so the model can refer to it |

`Machine_ShowAnswer` and `Machine_ShowMessage` keep their names and JSON (procedures and prompts depend on them) but become thin wrappers: highlight stays in `MachineInteraction`, display goes through `SpatialPresenter`. The `point_arrow` / `turn_arrow` message types map to real 3D arrows plus a text panel.

---

## 7. Proposed folders

```text
Assets/Arture/UI/                 ArtureUiKit, ArtureUiTheme, ArtureIcon (moved from Procedures/UI), asmdef Arture.UI
Assets/Arture/Spatial/Core/       Unity-free: IndicatorRequest, channels, lifetime, layout solver maths (asmdef, noEngineReferences)
Assets/Arture/Spatial/Runtime/    SpatialPresenter, MediumProfile, anchors, LinkIndicator, SpatialTools (AI tools)
Assets/Arture/Spatial/Indicators/ TextPanel, MediaPanel, WebPanel, Arrow/Sign/Hand indicators, procedural mesh builders
Assets/Arture/Spatial/Web/        IWebSurfaceProvider + providers
Assets/Arture/Spatial/Tests/      EditMode tests for solver + channel policies
```

---

## 8. Phases (each one ships and is testable alone)

| # | Phase | Done when |
| :- | :--- | :--- |
| 0 | Move UI kit to `Arture.UI`; add per-medium type scale tokens. | Procedure HUD looks identical; compiles. |
| 1 | `SpatialPresenter`, anchors, channels, `TextPanel` (both mediums). `Machine_ShowAnswer/ShowMessage/SetPinnedFocus` routed through it. `WorldSpaceUI` + prefab deleted, validator updated. | All procedure invariants hold; answer readable on phone at 3 m and in the Spatial layout. |
| 2 | Layout solver (zones, slots, budget, reserved HUD regions, leader lines, off-screen chevrons). | Text + 3 symbols + procedure HUD on screen with no overlap. |
| 3 | Symbol indicators (procedural arrows + signs, hand model) + `Spatial_ShowSymbol`. | "Show me which way to turn the valve" → curved arrow on the part. |
| 4 | MediaPanel + ExternalBrowserProvider + `Spatial_ShowImage` / `Spatial_OpenWeb` with confirmation. | Voice "open the pump datasheet video" opens it after confirm. |
| 5 | Embedded webview provider for world-space browsing (depends on decision below). | Browser panel usable in the headset. |

---

## 9. Open decisions (need the owner)

1. ~~Headset target~~ **Decided: Meta Quest (Quest 3 / 3S first).** See §10.
2. **Embedded browser.** Paid cross-platform texture webview that runs on Quest (needed for world-space browser panels) vs. external browser only (on Quest this opens Meta's Browser app as a separate window beside ours) vs. a free phone-only overlay webview.
3. **Web/image search.** Which search API (needs a key in `OpenAIConfig`), or just open a search page.
4. **AI navigation permission.** Always confirm, allow-list + confirm others, or free.
5. **Hand model source.** CC0 download vs. a simple procedural hand.

---

## 10. Headset target: Meta Quest (decided)

| Topic | Decision / consequence |
| :--- | :--- |
| Devices | Quest 3 / 3S first (pancake LCD, ~24 PPD). Tokens in §3.1 already assume this; keep body text at 18 dmm minimum, never thin weights. |
| Runtime stack | Unity OpenXR plugin + **Unity OpenXR: Meta** (`com.unity.xr.meta-openxr`) so AR Foundation keeps working: passthrough, planes, anchors, raycasts use the same AR Foundation API as the phone build. Not the Meta-only OVR SDK. To add as a separate setup step (new loader in `Assets/XR`, Android/Quest build profile). |
| Mode | **Passthrough MR** is the default (technician sees the real machine); sealed VR only for training without the machine. Panels must stay readable over bright and dark rooms: slate backing on every text. |
| Input | XRI 3.x (already installed): hand tracking (poke < 0.45 m, filtered ray + pinch beyond) and Touch controllers, switching on last-used input. Voice stays the main input. |
| Sharp text | TMP SDF on world canvases first; optional later: OpenXR composition layers (`com.unity.xr.compositionlayers`) for the reading panel if text still shimmers. |
| Medium detection | `MediumProfile` = Headset when an `XRDisplaySubsystem` is running (same as `ProcedureHud.IsHeadMountedDisplayRunning`). The procedure HUD's Spatial layout becomes the real Quest layout. |
| POV snapshots | Quest Passthrough Camera API plugs into the existing `PovCaptureService.ExternalProvider` hook (Memory/04). Needs the headset camera permission. |
| Browser | In-app world-space browsing needs a webview that supports Quest (decision 2). Without one, `ExternalBrowserProvider` opens Meta Browser as its own window, which on Quest still works side by side with the app. |
| Comfort | No artificial locomotion needed (user walks to the machine), so no vignette system. Machine at 1:1 stays Y-up (no pitch/roll on rotate). |
