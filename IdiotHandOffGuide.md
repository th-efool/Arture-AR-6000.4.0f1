# IdiotHandOffGuide: Single Source of Truth for API Keys & Relay Configuration

---

## A. Execution Contract

| Field | Value |
| :--- | :--- |
| **Readiness Status** | `READY` |
| **Primary Repository Root** | `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1` |
| **Secondary Package Mirror** | `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource` |
| **Baseline State** | Branch `main`, clean git status. `com.convai.openai.csproj` compiles with 0 errors. |
| **Target Shell & OS** | Windows PowerShell (`powershell.exe`) on Windows |
| **Target Outcome** | 1. **Single Source of Truth (`OpenAIConfig.asset`)**: Eliminate duplicate, competing configuration sources. Establish `Assets/Resources/OpenAIConfig.asset` as the single authoritative source of truth for the OpenAI API key, direct realtime mode, and relay connection parameters.<br>2. **Purge Leaked/Expired Keys & De-Fang `ArtureRelayConnection.json`**: Remove `openAIApiKey` from `Assets/Resources/ArtureRelayConnection.json`. Update `ArtureRelaySettings.cs` so it **never** deserializes, overrides, or falls back to an API key from `ArtureRelayConnection.json`.<br>3. **First-Class Fields on `OpenAIConfig`**: Add `deviceRelayUrl` and `workerPhone` directly to `OpenAIConfig.cs` so `OpenAIConfig.asset` holds all required configuration natively.<br>4. **Secure Diagnostic Masking**: Add startup diagnostic logging in `ArtureRelaySettings.Load` displaying masked keys (`sk-proj-...` with last 4 characters) so developers immediately see which key is being used without exposing raw secrets in console logs.<br>5. **Dual-Repo Parity**: Mirror `OpenAIConfig.cs` and `ArtureRelaySettings.cs` changes to `ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\`.<br>6. **Memory Synchronization**: Update `Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` in `Arture-AR-6000.4.0f1` and `Memory/01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` in `ConversationalAIOpenSource`. |

### Scope Constraints
- **In Scope**:
  - `Assets/Resources/ArtureRelayConnection.json` (sanitize / remove `openAIApiKey`)
  - `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs` (add missing fields)
  - `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs` (enforce single source of truth & remove JSON key override)
  - `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs` (mirror)
  - `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\ArtureRelaySettings.cs` (mirror)
  - `Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` (documentation update)
  - `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\Memory\01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` (mirror documentation update)
- **Out of Scope**:
  - Modifying RAG vector index algorithms (`RagLocalIndex.cs`, `RagLocalCache.cs`).
  - Committing unmasked raw API keys to git.

### Root Cause Analysis (Why the Expired Key Error Happened)
The user placed a fresh API key in `Assets/Resources/OpenAIConfig.asset` (or via the Unity Inspector). However, at runtime:
1. `RealtimeConversationManager.InitializeWebSocket()` called `ArtureRelaySettings.Load(config)`.
2. Inside `ArtureRelaySettings.Load`, after reading `config`, the method executed:
   ```csharp
   var local = Resources.Load<TextAsset>("ArtureRelayConnection");
   if (local != null) {
       var supplied = JsonUtility.FromJson<ArtureRelaySettings>(local.text);
       ...
       if (!string.IsNullOrWhiteSpace(supplied.openAIApiKey)) settings.openAIApiKey = supplied.openAIApiKey;
   }
   ```
3. `Assets/Resources/ArtureRelayConnection.json` contained a hardcoded, expired key:
   `"openAIApiKey": "sk-proj-...[EXPIRED_PURGED_KEY]..."`
4. This hardcoded JSON key **silently overwrote** `settings.openAIApiKey` on every run, throwing `[OpenAI] ERROR expired_secret_key: Your API key has expired.` regardless of what was saved in `OpenAIConfig`.
5. Additionally, having `openAIApiKey` inside `ArtureRelayConnection.json` meant raw secret keys were checked into git and packaged inside Unity `Resources/` (meaning they get bundled in plaintext into compiled APK and app binaries).

### Operational Sequence
1. Check baseline compilation before editing (`Step S0`).
2. Apply implementation steps `S1` through `S6` in order.
3. Run verification checks `V1` through `V4`.
4. Report completed changes using Section F.

---

## B. Requirements and Acceptance Map

| Req ID | Observable Behavior | Implementing Steps | Verification IDs |
| :--- | :--- | :--- | :--- |
| **REQ-SSOT-1** | `Assets/Resources/OpenAIConfig.asset` is the sole source of truth for the OpenAI API key. `ArtureRelaySettings.Load()` never overrides `settings.openAIApiKey` from `ArtureRelayConnection.json`. | `S1`, `S2` | `V1`, `V2` |
| **REQ-LEAK-2** | `openAIApiKey` is completely removed from `Assets/Resources/ArtureRelayConnection.json` to prevent accidental credential leakage in git and compiled app bundles. | `S3` | `V2` |
| **REQ-FIELDS-3** | `OpenAIConfig.cs` includes `deviceRelayUrl` and `workerPhone` serialized fields so all runtime relay configuration can live in the ScriptableObject asset without requiring secondary JSON files. | `S1` | `V1` |
| **REQ-DIAG-4** | `ArtureRelaySettings.Load()` logs a clear diagnostic message showing whether Direct OpenAI or Relay mode is active and the masked API key (first 7 and last 4 characters, e.g. `sk-proj...A_MA`), making key mismatches instantly obvious in the Unity Console. | `S2` | `V1` |
| **REQ-PARITY-5** | `ConversationalAIOpenSource` package files (`OpenAIConfig.cs`, `ArtureRelaySettings.cs`) match `Arture-AR-6000.4.0f1` identically. | `S4` | `V3` |
| **REQ-MEM-6** | Memory documentation in both repositories is updated to record the single-source-of-truth invariant and removal of JSON key overrides. | `S5`, `S6` | `V4` |

---

## C. File-Change Manifest

| File Path | Operation | Implementing Step | Description |
| :--- | :--- | :--- | :--- |
| `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs` | Modify | `S1` | Add `deviceRelayUrl` and `workerPhone` fields; ensure `apiKey` property cleanly maps to `fallbackOpenAIApiKey`. |
| `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs` | Modify | `S2` | Strict single source of truth from `OpenAIConfig`. Remove `openAIApiKey` override from `ArtureRelayConnection.json`. Add masked diagnostic logging. |
| `Assets/Resources/ArtureRelayConnection.json` | Modify | `S3` | Purge leaked `openAIApiKey` entry. Keep only network endpoint routing overrides. |
| `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs` | Mirror | `S4` | Match `OpenAIConfig.cs` to standalone package repo. |
| `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\ArtureRelaySettings.cs` | Mirror | `S4` | Match `ArtureRelaySettings.cs` to standalone package repo. |
| `Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` | Modify | `S5` | Document single source of truth invariant and masked key logging. |
| `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\Memory\01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` | Modify | `S6` | Mirror documentation update in sibling repo memory. |

---

## D. Ordered Implementation Steps

### Step S0: Verify Baseline Compilation
**Working Directory**: `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1`
**Shell**: `powershell.exe`
**Command**:
```powershell
dotnet build "./com.convai.openai.csproj" --no-restore -v minimal
```
**Postcondition**: Build succeeds with 0 errors.

---

### Step S1: Add Missing Fields to `OpenAIConfig.cs`
**Target Path**: `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs`
**Action**: Replace Entire File
**Implementation Payload**:
```csharp
using UnityEngine;

namespace OpenAI
{
    [CreateAssetMenu(menuName = "OpenAI/Config", fileName = "OpenAIConfig")]
    public class OpenAIConfig : ScriptableObject
    {
        [Header("Arture Voice Relay")]
        [Tooltip("Arture backend address. Use wss:// for a deployed relay (Render or Railway).")]
        public string relayWebsocketUrl = "wss://arture-voice-relay.onrender.com/realtime";

        [Tooltip("Arture backend address for on-device mobile testing (e.g. LAN ws://192.168.1.50:3101/realtime).")]
        public string deviceRelayUrl;

        [Tooltip("Arture relay authentication bearer token.")]
        public string relayAccessToken;

        [Tooltip("Asset identifier sent to the relay (e.g. ATR-DEMO-PUMP-001).")]
        public string assetCode = "ATR-DEMO-PUMP-001";

        [Tooltip("Technician phone number sent in arture.identify for worker identification.")]
        public string workerPhone;

        [Header("Direct OpenAI Realtime & Fallback")]
        [Tooltip("Direct OpenAI realtime endpoint (used when preferDirectOpenAI is true or relay fails).")]
        public string directOpenAIWebsocketUrl = "wss://api.openai.com/v1/realtime";

        [Tooltip("Primary OpenAI API key (sk-...) used for direct realtime voice connection and fallback.")]
        public string fallbackOpenAIApiKey;

        [Tooltip("When true and an OpenAI API key is available, audio connects straight to OpenAI Realtime and skips the Arture relay (lowest latency). Turn off to route through the relay.")]
        public bool preferDirectOpenAI = true;

        /// <summary>
        /// Canonical property accessor for the OpenAI API key.
        /// </summary>
        public string apiKey
        {
            get => fallbackOpenAIApiKey;
            set => fallbackOpenAIApiKey = value;
        }

        [Header("Vector Database (RAG)")]
        [Tooltip("Optional Vector DB / Knowledge Base configuration for semantic RAG retrieval.")]
        public OpenAI.RAG.RagConfig vectorDbConfig;
    }
}
```
**Postcondition**: `OpenAIConfig.cs` contains `deviceRelayUrl` and `workerPhone`.

---

### Step S2: Enforce Single Source of Truth in `ArtureRelaySettings.cs`
**Target Path**: `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs`
**Action**: Replace Entire File
**Implementation Payload**:
```csharp
using System;
using UnityEngine;

namespace OpenAI
{
    [Serializable]
    public sealed class ArtureRelaySettings
    {
        public string url;
        public string deviceUrl;
        public string cloudUrl = "wss://arture-voice-relay.onrender.com/realtime";
        public string accessToken;
        public string assetCode;
        public string workerPhone;
        public string openAIApiKey;
        public string directOpenAIUrl = "wss://api.openai.com/v1/realtime";
        public bool isDirectOpenAI;

        /// <summary>
        /// Loads runtime settings using OpenAIConfig as the single authoritative source of truth.
        /// ArtureRelayConnection.json is only permitted to supply local network endpoint overrides (urls),
        /// and can NEVER inject or overwrite the OpenAI API key.
        /// </summary>
        public static ArtureRelaySettings Load(OpenAIConfig config)
        {
            if (config == null)
            {
                config = Resources.Load<OpenAIConfig>("OpenAIConfig");
            }

            var settings = new ArtureRelaySettings
            {
                url = config != null && !string.IsNullOrWhiteSpace(config.relayWebsocketUrl)
                    ? config.relayWebsocketUrl
                    : "wss://arture-voice-relay.onrender.com/realtime",
                deviceUrl = config != null && !string.IsNullOrWhiteSpace(config.deviceRelayUrl)
                    ? config.deviceRelayUrl
                    : "",
                accessToken = config != null ? config.relayAccessToken : "",
                assetCode = config != null && !string.IsNullOrWhiteSpace(config.assetCode)
                    ? config.assetCode
                    : "ATR-DEMO-PUMP-001",
                workerPhone = config != null ? config.workerPhone : "",
                openAIApiKey = config != null ? config.apiKey : "",
                directOpenAIUrl = config != null && !string.IsNullOrWhiteSpace(config.directOpenAIWebsocketUrl)
                    ? config.directOpenAIWebsocketUrl
                    : "wss://api.openai.com/v1/realtime"
            };

            // Optional ArtureRelayConnection.json: ONLY overrides network endpoints (e.g. LAN IP for mobile testing)
            // It MUST NOT override openAIApiKey — OpenAIConfig is the sole source of truth.
            var local = Resources.Load<TextAsset>("ArtureRelayConnection");
            if (local != null)
            {
                try
                {
                    var supplied = JsonUtility.FromJson<ArtureRelaySettings>(local.text);
                    if (!string.IsNullOrWhiteSpace(supplied.url)) settings.url = supplied.url;
                    if (!string.IsNullOrWhiteSpace(supplied.deviceUrl)) settings.deviceUrl = supplied.deviceUrl;
                    if (!string.IsNullOrWhiteSpace(supplied.cloudUrl)) settings.cloudUrl = supplied.cloudUrl;
                    if (!string.IsNullOrWhiteSpace(supplied.assetCode)) settings.assetCode = supplied.assetCode;
                    if (!string.IsNullOrWhiteSpace(supplied.workerPhone)) settings.workerPhone = supplied.workerPhone;
                    if (!string.IsNullOrWhiteSpace(supplied.directOpenAIUrl)) settings.directOpenAIUrl = supplied.directOpenAIUrl;

                    // Only permit accessToken override if OpenAIConfig did not already provide one
                    if (string.IsNullOrWhiteSpace(settings.accessToken) && !string.IsNullOrWhiteSpace(supplied.accessToken))
                    {
                        settings.accessToken = supplied.accessToken;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Arture] Failed parsing ArtureRelayConnection.json: {ex.Message}");
                }
            }

            if (Application.isMobilePlatform && !Application.isEditor && !string.IsNullOrWhiteSpace(settings.deviceUrl))
                settings.url = settings.deviceUrl;

#if UNITY_EDITOR
            var editorUrl = Environment.GetEnvironmentVariable("ARTURE_RELAY_URL");
            var editorToken = Environment.GetEnvironmentVariable("ARTURE_RELAY_ACCESS_KEY");
            var editorOpenAiKey = Environment.GetEnvironmentVariable("ARTURE_OPENAI_API_KEY") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            if (!string.IsNullOrWhiteSpace(editorUrl)) settings.url = editorUrl;
            if (!string.IsNullOrWhiteSpace(editorToken) && string.IsNullOrWhiteSpace(settings.accessToken)) settings.accessToken = editorToken;
            if (!string.IsNullOrWhiteSpace(editorOpenAiKey) && string.IsNullOrWhiteSpace(settings.openAIApiKey)) settings.openAIApiKey = editorOpenAiKey;
#endif

            // Check if user pointed primary URL directly to OpenAI
            if (Uri.TryCreate(settings.url, UriKind.Absolute, out var uri) && uri.Host.EndsWith("openai.com", StringComparison.OrdinalIgnoreCase))
            {
                settings.isDirectOpenAI = true;
                if (string.IsNullOrWhiteSpace(settings.openAIApiKey) && !string.IsNullOrWhiteSpace(settings.accessToken) && settings.accessToken.StartsWith("sk-"))
                {
                    settings.openAIApiKey = settings.accessToken;
                }
            }

            // Prefer Direct OpenAI when requested and an API key is present
            if (config != null && config.preferDirectOpenAI && !string.IsNullOrWhiteSpace(settings.openAIApiKey))
            {
                settings.isDirectOpenAI = true;
            }

            // Diagnostic log with masked key so developers can verify configuration without leaking secrets
            string maskedKey = MaskKey(settings.openAIApiKey);
            Debug.Log($"[Arture] Runtime settings loaded: mode={(settings.isDirectOpenAI ? "DirectOpenAI" : "Relay")}, apiKey={maskedKey}, url={settings.url}");

            return settings;
        }

        private static string MaskKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "<EMPTY>";
            if (key.Length <= 12) return "********";
            return $"{key.Substring(0, 7)}...{key.Substring(key.Length - 4)}";
        }
    }
}
```
**Postcondition**: `ArtureRelaySettings.cs` does not overwrite `settings.openAIApiKey` from JSON, logs a masked key diagnostic on load, and respects `OpenAIConfig` as the single authority.

---

### Step S3: Purge Leaked Key from `Assets/Resources/ArtureRelayConnection.json`
**Target Path**: `Assets/Resources/ArtureRelayConnection.json`
**Action**: Replace Entire File
**Implementation Payload**:
```json
{
  "url": "wss://arture-voice-relay.onrender.com/realtime",
  "deviceUrl": "wss://arture-voice-relay.onrender.com/realtime",
  "cloudUrl": "wss://arture-voice-relay.onrender.com/realtime",
  "assetCode": "ATR-DEMO-PUMP-001",
  "directOpenAIUrl": "wss://api.openai.com/v1/realtime"
}
```
**Postcondition**: `ArtureRelayConnection.json` contains no `openAIApiKey` and no secret tokens.

---

### Step S4: Mirror Changes to `ConversationalAIOpenSource`
**Target Paths**:
- `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs`
- `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\ArtureRelaySettings.cs`
**Action**: Copy files from `Packages/com.convai.openai/Runtime/Scripts/` to `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts/`.
**Command**:
```powershell
Copy-Item "Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs" "d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs" -Force
Copy-Item "Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs" "d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\ArtureRelaySettings.cs" -Force
```
**Postcondition**: Standalone package repository has identical implementations.

---

### Step S5: Update Memory in `Arture-AR-6000.4.0f1`
**Target Path**: `Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`
**Action**: Replace Block
**Target Search**:
```markdown
| `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs` | `ArtureRelaySettings` | Resolves runtime connection config from `OpenAIConfig.asset`, `ArtureRelayConnection.json`, `RagConfig.asset`, and `.env` files. Exposes `isDirectOpenAI` (`true` by default when `useDirectOpenAI` is enabled on `OpenAIConfig`), `directOpenAIUrl` (`wss://api.openai.com/v1/realtime`), and `openAIApiKey`. |
| `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs` | `OpenAIConfig : ScriptableObject` | Asset at `Assets/Resources/OpenAIConfig.asset`. Stores `useDirectOpenAI = true`, `directOpenAIUrl`, `apiKey`, `relayUrl`, `deviceRelayUrl`, `relayAccessToken`, `assetCode = "ATR-DEMO-PUMP-001"`, and `workerPhone`. |
```
**Replacement Block**:
```markdown
| `Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs` | `ArtureRelaySettings` | Resolves runtime connection config with `OpenAIConfig.asset` as the single authoritative source of truth. Does not allow `ArtureRelayConnection.json` to override `openAIApiKey`. Exposes `isDirectOpenAI` (`true` by default when `preferDirectOpenAI` is enabled on `OpenAIConfig`), `directOpenAIUrl` (`wss://api.openai.com/v1/realtime`), and masked diagnostic logging on load. |
| `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs` | `OpenAIConfig : ScriptableObject` | Asset at `Assets/Resources/OpenAIConfig.asset`. The single source of truth for runtime connection config. Stores `relayWebsocketUrl`, `deviceRelayUrl`, `relayAccessToken`, `assetCode`, `workerPhone`, `directOpenAIWebsocketUrl`, `fallbackOpenAIApiKey` (with `apiKey` property accessor), `preferDirectOpenAI`, and `vectorDbConfig`. |
```
**Postcondition**: Documentation accurately reflects the single source of truth invariant.

---

### Step S6: Update Memory in `ConversationalAIOpenSource`
**Target Path**: `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\Memory\01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`
**Action**: Ensure table entries for `ArtureRelaySettings.cs` and `OpenAIConfig.cs` match the single source of truth architecture.

---

## E. Verification and Failure Handling

### Check V1: Headless C# Compilation Check
**Working Directory**: `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1`
**Shell**: `powershell.exe`
**Command**:
```powershell
dotnet build "./com.convai.openai.csproj" --no-restore -v minimal
```
**Expected Outcome**: Build succeeds with 0 errors.

---

### Check V2: Secret Scan & Leak Verification
**Working Directory**: `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1`
**Shell**: `powershell.exe`
**Command**:
```powershell
Get-ChildItem -Path "Assets\Resources\ArtureRelayConnection.json" | Select-String "openAIApiKey", "sk-"
```
**Expected Outcome**: Empty output (no matches). Confirms `ArtureRelayConnection.json` contains no API keys.

---

### Check V3: Sibling Parity Verification
**Working Directory**: `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1`
**Shell**: `powershell.exe`
**Command**:
```powershell
Compare-Object (Get-Content "Packages/com.convai.openai/Runtime/Scripts/ArtureRelaySettings.cs") (Get-Content "d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\ArtureRelaySettings.cs")
Compare-Object (Get-Content "Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs") (Get-Content "d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs")
```
**Expected Outcome**: Both commands return empty (0 differences).

---

### Check V4: Unity Editor Key Verification Instructions
When returning to Unity:
1. Select `Assets/Resources/OpenAIConfig` in the Unity Project panel.
2. In the Inspector, verify that the **Fallback Open AI Api Key** field contains your current valid OpenAI key (`sk-proj-...`).
3. Press `Ctrl + S` or click `File -> Save Project` in Unity to flush the serialized asset to disk.
4. Press Play. In the Console, look for:
   `[Arture] Runtime settings loaded: mode=DirectOpenAI, apiKey=sk-proj...XXXX, url=...`
5. Verify that `[OpenAI] ERROR expired_secret_key` is gone and the voice session connects cleanly with:
   `[Arture] Direct OpenAI socket open; waiting for voice session setup.`
   followed by `session.created` and `session.updated`.

---

## F. Completion Report Contract

Upon applying this handoff guide, provide the following completion report:
1. List of applied step IDs (`S0` through `S6`).
2. Exact list of modified files.
3. Verification output of `V1` (`dotnet build`), `V2` (secret scan), and `V3` (parity check).
4. Confirmation that `Assets/Resources/OpenAIConfig.asset` is now the sole authority for API keys.
