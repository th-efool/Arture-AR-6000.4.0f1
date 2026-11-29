# 01 — Unity AR Spatial System, Digital Twin & Machine Tools

> **Scope**: `Assets\Scripts\**`, `Assets\Resources\Machines\WaterPump.prefab`, `Assets\Scenes\SampleScene.unity`, `Assets\Resources\MachineFocus.shader`. Machine catalog / summoning / switching: Memory/06.
> **Update Rule**: If you add/modify machine types, component enums, highlight/x-ray shaders, 3D floating UI cards, or `Machine_*` AI tool methods, update this file before completing your turn.

---

## 1. Architectural Overview

The spatial layer turns AI tool calls from OpenAI Realtime into physical 3D visual feedback on the industrial digital twin (`WaterPump.prefab`, asset code `ATR-DEMO-PUMP-001`):

```text
OpenAI Realtime Function Call
   │  (e.g. Machine_ShowAnswer, Machine_Rotate, Machine_GetComponents)
   ▼
ToolBindings.cs  +  AgentToolRegistry.cs
   │  Reflectively binds JSON tool definitions (WaterPumpTools.json) to MonoBehaviour methods
   ▼
MachineInteraction.cs  (on WaterPump root GameObject, requires MachineProfile.cs)
   ├──► Reads component registry from MachineProfile.cs + MachineDefinitions.cs
   ├──► Applies Focus Shader (Arture/MachineFocus) + inverted-hull outline to target part
   ├──► Fades all non-selected machine parts to 27% opacity (X-Ray reveal for internal parts like Impeller)
   └──► Asks SpatialPresenter (Memory/05) for a card anchored to the component (leader line, per-medium placement);
        point_arrow / turn_arrow messages also get a 3D arrow on the part
```

---

## 2. Core Scripts & Responsibilities

| File Path | Class / Type | Exact Responsibility |
| :--- | :--- | :--- |
| `Assets/Scripts/MachineDefinition.cs` | `MachineType`, `MachineDefinitions` | Defines supported machine types (`CentrifugalWaterPump`, `CNC`) and their component enums with `[Description("...")]` attributes read by the AI via `Machine_GetComponents`. |
| `Assets/Scripts/MachineProfile.cs` | `MachineProfile : MonoBehaviour` | Attached to the root of a machine prefab. Holds `MachineID` (`ATR-DEMO-PUMP-001`), `Name`, `MachineType`, and the serialized `MachineComponent[] Components` array. |
| `Assets/Scripts/MachineComponent.cs` | `MachineComponent` (Serializable) | Maps a single enum integer (`ComponentValue`) to a child `GameObjectRef` mesh in the prefab hierarchy and an optional custom description override. |
| `Assets/Scripts/MachineProfileKnowledgeSource.cs` | `MachineProfileKnowledgeSource : KnowledgeSyncSourceComponent` | Mirrors scene `MachineProfile` twins (identity, type, per-component descriptions) into the offline RAG store as source `machines.scene` (30 s rescan, no-op when no twin is placed). `ArtureKnowledgeSync` attaches it to the RAG bridge GameObject on every `sceneLoaded`. When adding a machine type, its component descriptions become searchable automatically. |
| `Assets/Scripts/ArtureKnowledgeSync.cs` | `ArtureKnowledgeSync` (static) | Runtime wiring of the offline store, on every `sceneLoaded`: the machine-profile source, backend machine and maintenance pull sources plus the notes backup sink (when `websiteApiBaseUrl` and `websiteIngestKey` are set), and the `save_field_note` voice tool. Details are in `Memory/03`. |
| `Assets/Scripts/MachineInteraction.cs` | `MachineInteraction : MonoBehaviour` | `[DefaultExecutionOrder(-120)]`. Implements all `Machine_*` AI tool methods, manages material state snapshots (`RendererState`), creates inverted-hull outline meshes, fades unselected renderers (`unselectedOpacity = 0.27f`), shows cards/arrows through `SpatialPresenter` (Memory/05), and auto-resets after `autoClearSeconds = 12f` or when `OnUserSpeaking(true)` fires. |
| `Assets/Arture/Spatial/**` | `SpatialPresenter` + indicators | Shows the answer/message cards and 3D arrows for the `Machine_*` tools (and the `Spatial_*` tools). `WorldSpaceUI`/`WorldSpaceMessageIcon`/`WorldSpaceUI.prefab` were removed. See **Memory/05**. |
| `Assets/Editor/MachineProfileEditor.cs` | `MachineProfileEditor : Editor` | Custom Unity Inspector for `MachineProfile` that auto-populates the component slots from the selected `MachineType` enum. |
| `Assets/Editor/MachineInteractionValidator.cs` | `MachineInteractionValidator` | Editor validation utility verifying that every enum value on the prefab has a valid `GameObjectRef` and `Renderer`. |

---

## 3. Registered AI Spatial Tools (`MachineInteraction.cs`)

All methods below are marked `[Preserve]` for IL2CPP/Quest builds, take a single `JObject args` parameter, and return a `JObject` result to OpenAI:

| Tool Name | Input Arguments (`JObject`) | Behavior & Return Payload |
| :--- | :--- | :--- |
| **`Machine_GetComponents`** | `{}` *(none)* | Returns `{ ok, machineId, machine, machineType, components: [{ component, description, canHighlight }] }`. **Prompt Rule 1** forces the AI to call this before answering part questions. |
| **`Machine_ShowAnswer`** | `{ "component": "<EnumName>", "answer": "<Plain text>" }` | Highlights `component` in amber (`highlightColor`), fades other parts to `0.27` opacity, shows a `SpatialPresenter` card anchored to the component (leader line), and returns `{ ok, component, highlighted, uiDisplayed, highlightError, uiError }`. **Note**: `RealtimeConversationManager.ExecuteToolCallIfReady` automatically appends `KnowledgeSourcesSummary` (when Relay RAG is active) to `args["answer"]`. |
| **`Machine_ShowMessage`** | `{ "type": "info\|warning\|alert\|direction", "message": "<Text>", "component": "<OptionalEnumName>" }` | Displays a standalone spatial warning/alert/direction card above a specific part or the whole machine without triggering a full component Q&A highlight. |
| **`Machine_Highlight`** | `{ "components": ["A","B",...], "title"?, "answer"?, "labels"?: [...], "tags"?: bool }` | Highlights several components together (union of their renderers), one optional group card, a name tag per part (default for 2+). Returns `{ ok, highlighted, components, unknown?, uiDisplayed, tags }`. Cleared like any answer. |
| **`Machine_SetScale`** | `{ "scale": 1.25 }` *(or `x, y, z`)* | Scales the 3D machine transform uniformly or per-axis (clamped to safe bounds). |
| **`Machine_Rotate`** | `{ "axis": "X\|Y\|Z", "degrees": 45 }` *(or `x, y, z`)* | Rotates the machine around its spatial pivot so the technician can inspect hidden angles. |
| **`Machine_Translate`** | `{ "x": 0.1, "y": 0.0, "z": -0.2 }` | Moves/offsets the machine in local/world space. |
| **`Machine_ListKnown`** / **`Machine_Switch`** / **`Machine_Align`** | see Memory/06 §0b | Registered by `Assets/Arture/Machines/Runtime/MachineTools.cs` (not `MachineTools.json`): list catalog machines, switch the live machine, re-align / place here / lock / unlock / status. |

### `CentrifugalWaterPump` Valid Component Identifiers (14 Parts)
`ElectricMotor`, `MotorTerminalBox`, `MotorCoolingFanCover`, `ShaftCoupling`, `CouplingGuard`, `PumpCasing`, `Impeller`, `PumpShaft`, `BearingHousing`, `SuctionFlange`, `DischargeFlange`, `Baseplate`, `MountingFoot`, `MountingBolt`.

---

## 4. Where to Butt In (Extension Hooks for Agents)

### Hook A: Adding a New Machine Digital Twin (e.g., `HydraulicPress` or `GasTurbine`)
Full recipe (catalog, marker, summoning, validation): **Memory/06 §0**. In short:
1. New machine **type** only: in `Assets/Scripts/MachineDefinition.cs` add the `MachineType` value and a public nested enum **with the same name** inside `MachineDefinitions` (`[Description("...")]` on every part). `GetComponentEnumType` finds it by name (no switch); `TryParseMachineType` reads catalog names.
2. Prefab root: `MachineProfile` (MachineID, Name, type, every `GameObjectRef`) + `MachineInteraction`. **Do not** add `ToolBindings` to machine prefabs: the scene's ToolBindings is retargeted to the active machine by `MachineSummoner`.
3. **Tools ▸ Arture ▸ Machines ▸ Add Selected Prefab To Catalog**, then **Validate Catalog**.
4. Speech vocabulary for part names is automatic (`MachineTools` vocabulary provider); edit the static `transcription.prompt` in `ConvoAIMicPermissionStarter.cs` only for non-part words.

Machine prefabs live in `Assets/Resources/Machines/` (the pump: `Assets/Resources/Machines/WaterPump.prefab`, root `MachineInteraction` is on the prefab, scene instance only overrides `conversationManager`). Only the active machine is enabled; others are parked inactive by `MachineSummoner` (Memory/06 §0b).

### Hook B: Adding a New Spatial AI Tool (e.g., `Machine_ExplodeView` or `Machine_AnimateFlow`)
1. Add a `[Preserve] public JObject Machine_YourToolName(JObject args)` method (or `public async Task<JObject>`) to `Assets/Scripts/MachineInteraction.cs`.
2. Add the JSON schema definition (name, description, parameters) to the `toolsJson` `TextAsset` assigned on `ToolBindings` (or register it programmatically via `AgentToolRegistry.Register(name, handler, spec)` before `SendEnhancedSessionUpdate()`).
3. Add a rule in `ConvoAIMicPermissionStarter.SendEnhancedSessionUpdate()` (`enhancedInstructions`) telling the model *when* to invoke your new tool.

### Hook C: Customizing Highlighting, X-Ray Opacity, or 3D Cards
- **Look (since the visual refactor)**: the selected part keeps its **real colours** (10% lift, faint warm emission) with an **amber** (`1, 0.62, 0.16`) screen-space outline + rim (`MachineFocus.shader`); every other part becomes a **blueprint ghost** (`Assets/Resources/MachineGhost.shader`: cool tint, `unselectedOpacity` 0.2, bright fresnel silhouette edges, ZWrite off, queue 3020). If the ghost shader is missing/unsupported it falls back to the old transparent copy of the original material. Validator checks (queue ≥ 3000, `_ZWrite` 0, 0 < alpha < 1) hold for both.
- **Highlight / X-Ray tuning**: Adjust `highlightColor`, `outlineWidthPixels` (3.5), `bloomGlowIntensity`, `unselectedOpacity` (`0.2f`), or `autoClearSeconds` (`12f`) in `Assets/Scripts/MachineInteraction.cs` (prefabs serialize these: the pump prefab carries the new values).
- **Card styling / citations**: cards are `TextPanelIndicator`s (`Assets/Arture/Spatial/Runtime/Panels/`); `MachineInteraction.ShowCard` sets title/body/footer (relay citations become the footer). `ShowCards` (serialized `showCards`) turns cards off while keeping highlights. Placement and look are in Memory/05.


### Conversation and walkthrough behavior

MachineInteraction and Assets/MachineTools.json expose Machine_StartComponentTour and Machine_StopComponentTour. Start enumerates highlightable profile entries and shows one existing highlight/card pair every six unscaled seconds. ClearAnswer, interruption, disable and replacement clear tour state. A partial visual failure ends progression. Extend this through the profile inventory and Machine_ShowAnswer.

Tour progression is cancelled on user speech start before the visual-clear grace period is evaluated.
