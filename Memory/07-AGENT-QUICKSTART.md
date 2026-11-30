# 07 — Agent quickstart: fastest way to work here (commands, traps, what to read)

> Written for AI agents. Goal: do the task with the fewest tokens and tool calls. Read `00-META-ECOSYSTEM.md` once, then only the chunk for your task (table below). Everything here was learned the hard way in this repo; trust it, but verify file/line facts before editing (they drift).

---

## 1. Which doc to read for which task (skip the rest)

| You are touching… | Read only |
| :--- | :--- |
| Cards, panels, arrows/signs/hands, tags, links, images, web, voice control of panels, per-worker preferences, layout | `05-SPATIAL-PRESENTATION.md` |
| Procedure steps, step highlight, stored-procedure list, snapshots | `04-PROCEDURE-MODE.md` (+ `05` §5.2 for step + extras) |
| Putting the 3D machine on the real one (marker, offsets, CAL panel, alignment HUD) | `06-MARKER-CALIBRATION.md` |
| Adding a machine model, QR/marker recognition, switching/summoning machines | `06-MARKER-CALIBRATION.md` §0 / §0b |
| Machine highlight, x-ray, `Machine_*` tools, components | `01-UNITY-AR-SPATIAL-SYSTEM.md` |
| Realtime voice, mic, audio, session prompt rules | `02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` |
| RAG / vector stores | `03-RAG-VECTOR-KNOWLEDGE-ENGINE.md` |
| API keys / `.env` | `00` §4b (below, §6) |

Code map in one line each: `Assets/Arture/Spatial` (presentation), `Assets/Arture/Machines` (catalog, summon/switch, machine voice tools), `Assets/Arture/Calibration` (marker, alignment HUD), `Assets/Arture/Config` (.env → keys), `Assets/Procedures` (procedure mode), `Assets/Scripts/MachineInteraction.cs` (highlight + step focus), `Assets/ConvoAI` (voice + debug), `Packages/com.convai.openai` (voice/RAG package).

## 2. Unity batch commands (Windows, Unity 6000.4.0f1)

Set once: `$u = "D:\Program Files\Unity\6000.4.0f1\Editor\Unity.exe"; $p = "<repo root>"` (this machine installs editors under the Hub's secondary path `D:\Program Files\Unity`, not `C:\Program Files\Unity\Hub\Editor`). For long runs use `Start-Process -Wait -PassThru` in the background and read `.ExitCode`.

| Need | Command (add `-logFile <scratch>\x.log`; then grep the log) |
| :--- | :--- |
| Compile check | `& $u -batchmode -quit -nographics -projectPath $p` then grep `error CS` |
| All EditMode tests (~3 min) | `-batchmode -nographics -runTests -testPlatform EditMode -testResults <xml>` (no `-quit`); parse `//test-case[@result='Failed']` |
| Machine validator (17+ checks) | `-batchmode -quit -nographics -executeMethod MachineInteractionValidator.RunFullValidation`; grep `[FAIL]` |
| Marketing showcase renders (VR + phone mockups, `Docs/Showcase/*.jpg`, shot list `Docs/Showcase/SHOTLIST.md`; also used by `Docs/Pitch/arture-pitch.html`) | `-batchmode -executeMethod Arture.Spatial.Editor.ArtureShowcaseHarness.RunBatch -shotsDir <repo>\Docs\Showcase` (GPU; uses an in-memory HDR/long-shadow copy of the URP asset and restores it; afterwards `git checkout -- ProjectSettings/QualitySettings.asset` if Unity re-serialized its format). Shots 09–12 drive the real `ProcedureHudSpatial` with a hand-built `ProcedureViewModel` (`ProcedurePanel()`): edit mode has no coroutines, so the panel is activated before `Render` and forced to alpha 1 (UiMotion tweens never run). |
| Visual review PNGs | `-batchmode -executeMethod Arture.Spatial.Editor.SpatialSnapshotHarness.RunBatch -shotsDir <dir>` (**no** `-nographics`, needs a GPU) |
| Marker + library + scene setup (all catalog machines) | `-batchmode -nographics -executeMethod Arture.Calibration.Editor.ArtureMarkerTool.SetupBatch` |
| Machine catalog validator | `-batchmode -nographics -executeMethod Arture.Machines.Editor.MachineCatalogEditor.ValidateBatch`; grep `[FAIL]` (exits 1 on failure) |
| Phone APK | `-batchmode -nographics -buildTarget Android -executeMethod Arture.Spatial.Editor.ArtureBuild.BuildPhone` (~5-11 min; `BuildPhoneCalibration` = development build with CAL panel; `BuildQuest` = Quest) |
| Regenerate keys from `.env` | `-batchmode -quit -nographics -executeMethod Arture.Config.Editor.ArtureEnvGenerator.Regenerate` |

Traps that cost time:
- **Always pass `-quit`** with `-executeMethod` unless the method exits itself, or Unity hangs forever (happened).
- **One Unity per project.** Do not start a second while a build/test runs; stop a hung one with `Get-CimInstance Win32_Process` + `Stop-Process`. Don't edit `Assets/` while a build is in its script-compile stage (after that it is safe).
- Run long builds with `run_in_background`; the first Android import after a clean `Library` is slow.
- `Library/` exists after the first import; the project already compiles clean (0 errors). Warnings about `LF → CRLF` from git are harmless.
- Android SDK on this machine: cmdline-tools 16.0, NDK 27.2.12479018, CMake 3.22.1 live in `%LOCALAPPDATA%\Android\Sdk` (Unity's embedded SDK lacks cmdline-tools). `ArtureBuild` switches to that SDK itself.
- MonoBehaviour field initializers must not create Unity objects (`MaterialPropertyBlock`, etc.): lazy-create instead. The validator catches this.
- PowerShell 5.1: no `&&`; `Select-String -Path a\**\*.cs` can mis-glob (use `Get-ChildItem -Recurse -Filter`); never print variables that may hold secrets (a failed command echoes them).

## 3. Visual verification loop (cheapest way to check UI)

Edit → run the snapshot harness (above) → `Read` the PNGs in the output folder. Shots: `phone_1..5`, `headset_1..5`, `closeup_*`, `calibration_panel`, `hud_searching|tracking|aligned` (alignment HUD), `machine_<id>_overview|answer|plate` for every non-pump catalog machine. To add a scene, copy a `Shot(...)` call in `SpatialSnapshotHarness.cs`. The harness waits 450 ms between layout passes on purpose (the solver keeps slots 0.4 s of real time). Canvas scale in batch mode follows the editor window, so capture paths use 1 unit = 1 px (`UseCaptureCamera`).

## 4. Git / release

- `main` is the only branch; small changes may go straight to `main`, larger ones use a feature branch merged `--no-ff`, then delete the branch (local + remote).
- Push needs GitHub credentials: from the agent shell prompts are disabled; run `git push` through the **Terminal panel tool** so Git Credential Manager can open the browser.
- No `gh` CLI. Releases: GitHub REST API with a token from `git credential fill` (feed it a file, not a PowerShell pipe). `v0.1.0`-`v0.1.2` exist; APK = `Builds/Android/Arture-phone.apk` (ignored by git).
- **The APK contains the `.env` keys** (see §6) and the repo is **public**: do not publish a release without the user's explicit OK; use a draft by default.
- Before committing: `git diff --cached -U0` scan for key-shaped strings (`sk-`, `pcsk_`, `sb_secret_`, `eyJhbGci`).

## 5. Decisions already made (don't re-litigate)

- Headset target = Meta Quest 3/3S (OpenXR + Meta OpenXR); phone = ARCore. Machine-to-marker alignment: phone = image tracking, Quest = 3-point touch alignment (Memory/06 §2b; same marker frame, camera detection not built).
- No third-party QR/binary libraries without asking (a DLL install was blocked); own `QrEncoder`.
- In-app browsing uses the device browser by default; `IWebSurfaceProvider` is the plug-in point for an embedded webview.
- Procedure step part/card must never be wiped by answers (validator checks 10a-10d).
- Spatial text: dmm tokens, never below 13 dmm; panels never head-locked; reading distance 1.0-1.35 m.

## 6. Secrets (one source)

Keys live only in the gitignored project-root `.env`. `ArtureEnvGenerator` → gitignored `Assets/Arture/Config/ArtureEnv.g.cs` → `ArtureEnvBinder` fills `OpenAIConfig` / `RagConfig` at startup. Never put keys in assets, scenes, docs, or logs. Earlier keys were exposed in git history and one tool output: the owner was told to rotate them. Details: `00` §4b.

## 7. Open items worth picking up (cheap wins first)

1. Real-device test of v0.1.x APKs and of marker alignment (print `Builds/Markers/*-print.png` at 20 cm).
2. Headset: a few overlaps remain at 5+ panels (image panel vs confirm bar); consider collapsing the lowest-priority panel to a chip.
3. Quest APK (`ArtureBuild.BuildQuest`) builds, but nothing ran on a headset: verify touch alignment, hand/controller input, panel layout.
4. Embedded webview provider for in-app web panels (Quest).
5. Voice control paths (`Spatial_*`, `Procedure_ListStored`, `Machine_Switch/Align/ListKnown`) are unit/validator-tested but not exercised end-to-end against the live model.
6. Four machines ship (pump + procedural CNC lathe, air compressor, belt conveyor). Multi-machine summoning/switching is validated in batch (catalog validator runtime checks) but not yet on a device with several printed markers.
7. PowerShell 5.1 `Get-Content | Set-Content` re-encodes files (adds BOM, breaks `·`): edit files with the Edit tool, not shell rewrites.
