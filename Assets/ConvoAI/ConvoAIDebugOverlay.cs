using System;
using System.Collections.Generic;
using System.Reflection;
using NativeWebSocket;
using Newtonsoft.Json.Linq;
using OpenAI;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// High-signal live status panel and conversational event log overlay.
/// Displays clear backend relay state, 24kHz capture, tools, transcripts, and Tap-to-Speak.
/// Automatically filters noisy spam to maximize vertical screen real estate for vital events.
/// </summary>
[DefaultExecutionOrder(-90)]
public class ConvoAIDebugOverlay : MonoBehaviour
{
    public static ConvoAIDebugOverlay Instance { get; private set; }

    /// <summary>Screen pixels the overlay occupies below the top of the safe area (0 when not drawn).</summary>
    public static float TopInsetPixels { get; private set; }

    /// <summary>Lets an external UI report the space it occupies at the top of the safe area (toasts avoid it).</summary>
    public static void SetTopInset(float pixels) => TopInsetPixels = Mathf.Max(0f, pixels);

    /// <summary>
    /// True while another UI (ArtureDebugConsole: screen-space on phones, world-space in VR) shows this data.
    /// The legacy IMGUI panel then draws nothing; it does not render in a headset anyway.
    /// </summary>
    public static bool ExternalUiActive { get; set; }

    private const int MaxLogEntries = 60;

    public struct LogItem
    {
        public string Timestamp;
        public string Message;
        public LogType Type;
    }

    private readonly List<LogItem> _logs = new List<LogItem>();

    /// <summary>Recent log entries, oldest first (at most 60).</summary>
    public IReadOnlyList<LogItem> Logs => _logs;

    /// <summary>Incremented whenever <see cref="Logs"/> changes; UIs poll it to know when to redraw.</summary>
    public int LogVersion { get; private set; }

    private Vector2 _scrollPos;
    // Starts collapsed: the full log panel covers the camera view, so it is opened on demand ("Logs").
    private bool _minimized = true;
    public bool IsMinimized
    {
        get => _minimized;
        set => _minimized = value;
    }

    private RealtimeConversationManager _manager;
    private MicrophoneStreamer _micStreamer;
    private ToolBindings _toolBindings;

    private FieldInfo _wsField;
    private FieldInfo _sessionReadyField;
    private FieldInfo _responseActiveField;
    private FieldInfo _micClipField;
    private FieldInfo _micDeviceField;

    private bool _userSpeaking;
    private bool _agentSpeaking;
    private int _micChunkCount;
    private float _lastMicChunkTime = -999f;
    private string _lastUserTranscript = "";
    private string _previewItemId;
    private string _lastAgentTranscript = "";

    private GUIStyle _boxStyle;
    private GUIStyle _headerStyle;
    private GUIStyle _statusStyle;
    private GUIStyle _logStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _pttActiveStyle;
    private Texture2D _bgTex;
    private Texture2D _pttActiveTex;
    private Texture2D _chipTex;
    private GUIStyle _chipStyle;
    private GUIStyle _inputFieldStyle;
    private string _overlayInputText = "";
    private bool _refocusInput;
    private const string OverlayInputName = "ConvoAIOverlayInput";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterEarlyLogListener()
    {
        Application.logMessageReceivedThreaded -= OnUnityLogReceived;
        Application.logMessageReceivedThreaded += OnUnityLogReceived;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindAnyObjectByType<ConvoAIDebugOverlay>() != null)
            return;

        var go = new GameObject("ConvoAIDebugOverlay");
        DontDestroyOnLoad(go);
        go.AddComponent<ConvoAIDebugOverlay>();
    }

    private static readonly Queue<LogItem> PendingLogs = new Queue<LogItem>();
    private static readonly object LogLock = new object();

    // Log lines such as "Runtime settings loaded: ... apiKey=sk-proj...ABCD" would otherwise show part of the key on
    // screen (and in screenshots). Anything that looks like a key or a key setting is hidden before it is stored.
    private static readonly System.Text.RegularExpressions.Regex SecretPattern = new System.Text.RegularExpressions.Regex(
        @"(api[_\- ]?key\s*[=:]\s*)[^\s,;]+|\bsk-[A-Za-z0-9_\-\.]{4,}",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string RedactSecrets(string message)
    {
        if (string.IsNullOrEmpty(message)) return message;
        return SecretPattern.Replace(message, m => m.Groups[1].Success ? m.Groups[1].Value + "(hidden)" : "sk-(hidden)");
    }

    public static void AddLog(string message, LogType type = LogType.Log)
    {
        var item = new LogItem
        {
            Timestamp = DateTime.Now.ToString("HH:mm:ss"),
            Message = RedactSecrets(message),
            Type = type
        };

        lock (LogLock)
        {
            PendingLogs.Enqueue(item);
        }
    }

    private static void OnUnityLogReceived(string condition, string stackTrace, LogType type)
    {
        if (string.IsNullOrEmpty(condition))
            return;

        // Filter out noisy spam to preserve screen height for real events
        if (condition.IndexOf("VAD: User speech", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Agent audio response", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("First 24kHz PCM16 audio chunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Registered Tools (", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Loading SFX", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Tap to Speak: LISTENING", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Tap to speak finished", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Hooked into RealtimeConversationManager", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("dispatched message", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return;
        }

        bool isRelevant =
            condition.IndexOf("[OpenAI]", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("[ConvoAI]", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("[MachineInteraction]", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("[WorldSpaceUI]", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("[Arture]", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.StartsWith("[Latency] RAG ", StringComparison.Ordinal) ||
            condition.IndexOf("ToolBindings", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Machine_", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("Cube_", StringComparison.OrdinalIgnoreCase) >= 0 ||
            type == LogType.Error ||
            type == LogType.Exception;

        if (!isRelevant)
            return;

        string clean = condition
            .Replace("[OpenAI] ", "")
            .Replace("[ConvoAI] ", "")
            .Replace("[MachineInteraction] ", "")
            .Replace("[WorldSpaceUI] ", "")
            .Replace("[Arture] ", "");

        // Prefix high-signal icons for fast glanceability
        if (clean.IndexOf("Machine_ShowAnswer", StringComparison.OrdinalIgnoreCase) >= 0)
            clean = "🔧 " + clean;
        else if (clean.IndexOf("Machine_ShowMessage", StringComparison.OrdinalIgnoreCase) >= 0)
            clean = "🔧 " + clean;
        else if (clean.IndexOf("WorldSpaceUI", StringComparison.OrdinalIgnoreCase) >= 0)
            clean = "🏷️ " + clean;
        else if (clean.IndexOf("Connecting directly to OpenAI Realtime", StringComparison.OrdinalIgnoreCase) >= 0)
            clean = "⚠️ Direct OpenAI (Fallback Active)";
        else if (clean.IndexOf("Connecting to Arture Voice Relay", StringComparison.OrdinalIgnoreCase) >= 0)
            clean = "🌐 Relay: " + clean;

        AddLog(clean, type);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        _wsField = typeof(RealtimeConversationManager).GetField("_ws", BindingFlags.Instance | BindingFlags.NonPublic);
        _sessionReadyField = typeof(RealtimeConversationManager).GetField("_sessionReady", BindingFlags.Instance | BindingFlags.NonPublic);
        _responseActiveField = typeof(RealtimeConversationManager).GetField("_responseActive", BindingFlags.Instance | BindingFlags.NonPublic);

        _micClipField = typeof(MicrophoneStreamer).GetField("_microphoneClip", BindingFlags.Instance | BindingFlags.NonPublic);
        _micDeviceField = typeof(MicrophoneStreamer).GetField("_micDevice", BindingFlags.Instance | BindingFlags.NonPublic);

        AddLog("🚀 ConvoAI Debug Overlay initialized.");
    }

    private void Start()
    {
        BindSceneComponents();
    }

    private RealtimeConversationManager _boundManager;

    private void BindSceneComponents()
    {
        if (_manager == null)
            _manager = FindAnyObjectByType<RealtimeConversationManager>();

        if (_micStreamer == null)
            _micStreamer = FindAnyObjectByType<MicrophoneStreamer>();

        if (_toolBindings == null)
            _toolBindings = FindAnyObjectByType<ToolBindings>();

        if (_boundManager != _manager)
        {
            UnbindManager();
            _boundManager = _manager;
            if (_boundManager != null)
            {
                _boundManager.onUserSpeaking.AddListener(OnUserSpeaking);
                _boundManager.onAgentSpeaking.AddListener(OnAgentSpeaking);
                _boundManager.onUserTranscript.AddListener(OnUserTranscript);
                _boundManager.AgentItemDelta += OnAgentItemDelta;
                _boundManager.AgentItemFinished += OnAgentItemFinished;
            }
        }
        if (_micStreamer != null)
        {
            _micStreamer.OnAudioChunk -= OnMicAudioChunk;
            _micStreamer.OnAudioChunk += OnMicAudioChunk;
        }

        LogRegisteredToolsSummary();
    }

    private void UnbindManager()
    {
        if (ReferenceEquals(_boundManager, null)) return;
        _boundManager.onUserSpeaking.RemoveListener(OnUserSpeaking);
        _boundManager.onAgentSpeaking.RemoveListener(OnAgentSpeaking);
        _boundManager.onUserTranscript.RemoveListener(OnUserTranscript);
        _boundManager.AgentItemDelta -= OnAgentItemDelta;
        _boundManager.AgentItemFinished -= OnAgentItemFinished;
        _boundManager = null;
    }

    private void OnDisable()
    {
        TopInsetPixels = 0f;
    }

    private void OnDestroy()
    {
        TopInsetPixels = 0f;
        UnbindManager();
        if (_micStreamer != null) _micStreamer.OnAudioChunk -= OnMicAudioChunk;
        if (Instance == this) Instance = null;
    }

    private void OnUserSpeaking(bool speaking)
    {
        _userSpeaking = speaking;
    }

    private void OnAgentSpeaking(bool speaking) => _agentSpeaking = speaking;

    private void OnUserTranscript(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _lastUserTranscript = text.Trim();
        AddLog($"💬 You: \"{_lastUserTranscript}\"");
    }

    private void OnAgentItemDelta(string id, string delta)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (_previewItemId != id) _lastAgentTranscript = "";
        _previewItemId = id;
        _lastAgentTranscript += delta;
    }

    private void OnAgentItemFinished(string id, string text, bool interrupted)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _previewItemId = id;
        _lastAgentTranscript = text;
        string label = interrupted ? "AI (interrupted)" : "AI";
        AddLog($"{label}: {text}");
    }
    private void LogRegisteredToolsSummary()
    {
        try
        {
            JArray specs = AgentToolRegistry.GetToolsSpec();
            int count = specs != null ? specs.Count : 0;
            if (count > 0)
            {
                AddLog($"📦 Registered {count} AI Tools (Water Pump & Cube)");
            }
        }
        catch {}
    }

    private void OnMicAudioChunk(string b64)
    {
        _micChunkCount++;
        _lastMicChunkTime = Time.unscaledTime;
    }

    private void Update()
    {
        if (_manager == null || _micStreamer == null)
            BindSceneComponents();

        lock (LogLock)
        {
            while (PendingLogs.Count > 0)
            {
                _logs.Add(PendingLogs.Dequeue());
                if (_logs.Count > MaxLogEntries)
                    _logs.RemoveAt(0);
                _scrollPos.y = float.MaxValue;
                LogVersion++;
            }
        }
    }

    private void EnsureStyles(float scale)
    {
        if (_bgTex == null)
        {
            _bgTex = new Texture2D(1, 1);
            _bgTex.SetPixel(0, 0, new Color(0.04f, 0.06f, 0.09f, 0.88f));
            _bgTex.Apply();
        }

        if (_pttActiveTex == null)
        {
            _pttActiveTex = new Texture2D(1, 1);
            _pttActiveTex.SetPixel(0, 0, new Color(0.12f, 0.62f, 0.24f, 0.95f));
            _pttActiveTex.Apply();
        }

        int fontSize = Mathf.RoundToInt(12f * scale);
        int headerSize = Mathf.RoundToInt(14f * scale);

        if (_boxStyle == null)
        {
            _boxStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _bgTex, textColor = Color.white },
                padding = new RectOffset(8, 8, 6, 6)
            };
        }

        if (_headerStyle == null)
        {
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                richText = true
            };
        }
        _headerStyle.fontSize = headerSize;

        if (_statusStyle == null)
        {
            _statusStyle = new GUIStyle(GUI.skin.label)
            {
                richText = true,
                wordWrap = true,
                margin = new RectOffset(0, 0, 1, 1)
            };
        }
        _statusStyle.fontSize = fontSize;

        if (_logStyle == null)
        {
            _logStyle = new GUIStyle(GUI.skin.label)
            {
                richText = true,
                wordWrap = true,
                margin = new RectOffset(0, 0, 1, 1),
                padding = new RectOffset(0, 0, 0, 0)
            };
        }
        _logStyle.fontSize = fontSize;

        if (_buttonStyle == null)
        {
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold
            };
        }
        _buttonStyle.fontSize = fontSize;

        if (_pttActiveStyle == null)
        {
            _pttActiveStyle = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                normal = { background = _pttActiveTex, textColor = Color.white },
                active = { background = _pttActiveTex, textColor = Color.white },
                hover = { background = _pttActiveTex, textColor = Color.white }
            };
        }
        _pttActiveStyle.fontSize = headerSize;

        if (_chipTex == null)
        {
            _chipTex = new Texture2D(1, 1);
            _chipTex.SetPixel(0, 0, new Color(0.12f, 0.22f, 0.32f, 0.90f));
            _chipTex.Apply();
        }

        if (_chipStyle == null)
        {
            _chipStyle = new GUIStyle(GUI.skin.button)
            {
                normal = { background = _chipTex, textColor = new Color(0.85f, 0.92f, 1.0f) },
                margin = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(5, 5, 2, 2)
            };
        }
        _chipStyle.fontSize = Mathf.RoundToInt(10.5f * scale);

        if (_inputFieldStyle == null)
        {
            _inputFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = fontSize
            };
        }
        _inputFieldStyle.fontSize = fontSize;
    }

    private void OnGUI()
    {
        if (ExternalUiActive)
            return;

        if (Arture.Procedures.PovCaptureService.IsCapturing)
            return;

        float scale = Mathf.Clamp(Screen.dpi > 0 ? Screen.dpi / 160f : 1.5f, 1.0f, 2.5f);
        EnsureStyles(scale);

        Rect safe = Screen.safeArea;
        float x = Mathf.Max(12f, safe.xMin + 10f);
        float y = Mathf.Max(12f, Screen.height - safe.yMax + 10f);
        float width = Mathf.Min(Screen.width - x * 2f, 540f * scale);

        var starter = ConvoAIMicPermissionStarter.Instance ?? FindAnyObjectByType<ConvoAIMicPermissionStarter>();
        bool isListening = starter != null && starter.IsListening;
        bool isPtt = starter != null && starter.PushToTalkMode;

        if (_minimized)
        {
            // Compact corner pill: small enough to stay out of the camera view on a phone.
            float btnHeight = 38f * scale;
            float showBtnWidth = 64f * scale;
            float maxAvailableWidth = Screen.width - x * 2f;
            float speakBtnWidth = Mathf.Clamp(maxAvailableWidth * 0.42f, 150f * scale, 230f * scale);
            float totalW = speakBtnWidth + showBtnWidth + 10f;

            Rect minRect = new Rect(x, y, totalW + 12f, btnHeight + 12f);
            TopInsetPixels = Mathf.Max(0f, minRect.yMax - (Screen.height - safe.yMax) + 8f);
            GUI.Box(minRect, GUIContent.none, _boxStyle);

            string btnText;
            if (isListening)
            {
                btnText = $"⏹️ Stop ({starter.CurrentSpeechDuration:F1}s)";
            }
            else if (_agentSpeaking)
            {
                btnText = "🔊 Tap to talk";
            }
            else
            {
                btnText = "🎤 Tap to speak";
            }

            GUIStyle activeBtnStyle = isListening ? _pttActiveStyle : _buttonStyle;
            if (GUI.Button(new Rect(x + 6f, y + 6f, speakBtnWidth, btnHeight), btnText, activeBtnStyle))
            {
                if (starter != null)
                {
                    starter.ToggleTapToSpeak();
                }
            }

            if (GUI.Button(new Rect(x + 6f + speakBtnWidth + 8f, y + 6f, showBtnWidth, btnHeight), "Logs", _buttonStyle))
            {
                _minimized = false;
            }

            return;
        }

        float height = Mathf.Min(Screen.height * 0.72f, 520f * scale);
        Rect panelRect = new Rect(x, y, width, height);
        TopInsetPixels = Mathf.Max(0f, panelRect.yMax - (Screen.height - safe.yMax) + 8f);
        GUI.Box(panelRect, GUIContent.none, _boxStyle);

        GUILayout.BeginArea(new Rect(panelRect.x + 8f, panelRect.y + 6f, panelRect.width - 16f, panelRect.height - 12f));        // Top bar with Mode Toggle + Clear + Hide
        GUILayout.BeginHorizontal();

        if (starter != null)
        {
            string modeLabel = isPtt ? "Mode: PTT" : "Mode: Auto-VAD";
            if (GUILayout.Button(modeLabel, _buttonStyle, GUILayout.Width(110f * scale), GUILayout.Height(28f * scale)))
            {
                starter.SetPushToTalkMode(!isPtt);
            }
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("Clear", _buttonStyle, GUILayout.Width(60f * scale), GUILayout.Height(28f * scale)))
        {
            ClearLogs();
        }
        if (GUILayout.Button("Hide", _buttonStyle, GUILayout.Width(60f * scale), GUILayout.Height(28f * scale)))
        {
            _minimized = true;
        }
        GUILayout.EndHorizontal();

        // Tap-to-Speak Button
        if (starter != null)
        {
            GUILayout.Space(2f);
            string btnText;
            if (isListening)
            {
                btnText = $"⏹️ LISTENING ({starter.CurrentSpeechDuration:F1}s) - TAP TO SEND";
            }
            else
            {
                btnText = isPtt
                    ? "🎤 TAP TO SPEAK"
                    : "🎤 TAP TO SPEAK (or speak hands-free)";
            }

            GUIStyle activeBtnStyle = isListening ? _pttActiveStyle : _buttonStyle;
            if (GUILayout.Button(btnText, activeBtnStyle, GUILayout.Width(width - 24f), GUILayout.Height(34f * scale)))
            {
                starter.ToggleTapToSpeak();
            }
            GUILayout.Space(2f);
        }

        // High-signal 2-line compact status summary
        string wsStatus = GetWebSocketStatusText();
        string micStatus = GetMicrophoneStatusText();
        string toolCount = GetToolCountText();
        bool userActive = _userSpeaking || (starter != null && starter.IsListening);
        string userSpeakingLabel = userActive
            ? (starter != null && starter.IsListening
                ? $"<color=#66BB6A>LISTENING ({starter.CurrentSpeechDuration:F1}s)</color>"
                : "<color=#66BB6A>SPEAKING</color>")
            : "<color=#B0BEC5>Idle</color>";
        string agentSpeakingLabel = _agentSpeaking ? "<color=#FFA726>SPEAKING</color>" : "<color=#B0BEC5>Idle</color>";

        GUILayout.Label(
            $"<b>Relay:</b> {wsStatus}  |  <b>Mic:</b> {micStatus}  |  <b>Tools:</b> {toolCount}\n" +
            $"<b>Voice:</b> User={userSpeakingLabel}  |  Agent={agentSpeakingLabel}",
            _statusStyle);

        // Single-line compact live conversation preview
        if (!string.IsNullOrEmpty(_lastUserTranscript) || !string.IsNullOrEmpty(_lastAgentTranscript))
        {
            string userPart = !string.IsNullOrEmpty(_lastUserTranscript) ? $"<color=#B0BEC5><b>You:</b> \"{_lastUserTranscript}\"</color>" : "";
            string aiPart = "";
            if (!string.IsNullOrEmpty(_lastAgentTranscript))
            {
                string shortAi = _lastAgentTranscript.Length > 75 ? "…" + _lastAgentTranscript.Substring(_lastAgentTranscript.Length - 74) : _lastAgentTranscript;
                aiPart = $"  <color=#81D4FA><b>AI:</b> \"{shortAi}\"</color>";
            }
            GUILayout.Label(userPart + aiPart, _statusStyle);
        }

        GUILayout.Space(2f);

        // Scrollable event log taking up maximum vertical space
        _scrollPos = GUILayout.BeginScrollView(_scrollPos);
        for (int i = 0; i < _logs.Count; i++)
        {
            var entry = _logs[i];
            string colorHex = entry.Type switch
            {
                LogType.Error => "#FF5252",
                LogType.Exception => "#FF5252",
                LogType.Warning => "#FFD54F",
                _ => "#ECEFF1"
            };
            GUILayout.Label($"<color=#78909C>[{entry.Timestamp}]</color> <color={colorHex}>{entry.Message}</color>", _logStyle);
        }
        GUILayout.EndScrollView();

        GUILayout.Space(3f);

        // Quick Preset Chips for Arture
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("🔍 Parts", _chipStyle, GUILayout.Height(22f * scale)))
        {
            SendTypedText("List the components of this centrifugal water pump.");
        }
        if (GUILayout.Button("⚙️ Impeller", _chipStyle, GUILayout.Height(22f * scale)))
        {
            SendTypedText("Highlight the impeller and describe its maintenance inspection.");
        }
        if (GUILayout.Button("📚 Seal RAG", _chipStyle, GUILayout.Height(22f * scale)))
        {
            SendTypedText("Search the manual for mechanical seal troubleshooting and torque specs.");
        }
        if (GUILayout.Button("🔄 Rotate 45°", _chipStyle, GUILayout.Height(22f * scale)))
        {
            SendTypedText("Rotate the machine 45 degrees on the Y axis.");
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(2f);

        // Bottom Text Input Bar
        Event currentEvent = Event.current;
        bool enterPressed = false;
        if (GUI.GetNameOfFocusedControl() == OverlayInputName && currentEvent.type == EventType.KeyDown)
        {
            if (currentEvent.keyCode == KeyCode.Return || currentEvent.keyCode == KeyCode.KeypadEnter)
            {
                enterPressed = true;
                currentEvent.Use();
            }
        }

        GUILayout.BeginHorizontal();
        GUI.SetNextControlName(OverlayInputName);
        _overlayInputText = GUILayout.TextField(_overlayInputText, _inputFieldStyle, GUILayout.Height(26f * scale));

        bool canSend = _manager != null && _manager.IsSessionReady && !string.IsNullOrWhiteSpace(_overlayInputText);
        GUI.enabled = canSend;
        if (GUILayout.Button("Send 🚀", _buttonStyle, GUILayout.Width(65f * scale), GUILayout.Height(26f * scale)) || enterPressed)
        {
            SendTypedText(_overlayInputText);
        }
        GUI.enabled = true;

        if (_agentSpeaking)
        {
            if (GUILayout.Button("⏹️ Stop", _buttonStyle, GUILayout.Width(55f * scale), GUILayout.Height(26f * scale)))
            {
                _manager?.InterruptNow();
            }
        }

        bool isMicMuted = (_manager != null && _manager.IsMicrophoneMuted) || (starter != null && starter.IsMicMuted);
        string micToggleText = isMicMuted ? "🔇" : "🎤";
        if (GUILayout.Button(micToggleText, _buttonStyle, GUILayout.Width(34f * scale), GUILayout.Height(26f * scale)))
        {
            bool nextMute = !isMicMuted;
            if (_manager != null) _manager.SetMicrophoneMuted(nextMute);
            if (starter != null) starter.IsMicMuted = nextMute;
        }

        GUILayout.EndHorizontal();

        if (_refocusInput)
        {
            _refocusInput = false;
            GUI.FocusControl(OverlayInputName);
        }

        GUILayout.EndArea();
    }

    private void SendTypedText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (_manager == null) _manager = FindAnyObjectByType<RealtimeConversationManager>();
        if (_manager != null)
        {
            _manager.SendUserTextMessage(text, includeImageIfAvailable: true);
            _overlayInputText = string.Empty;
            _refocusInput = true;
        }
    }

    // ---------------------------------------------------------------- structured status (used by ArtureDebugConsole)

    public enum DebugLevel { Idle, Ok, Warn, Bad, Info }

    /// <summary>Plain-data snapshot of the voice session, so any UI (IMGUI, UGUI, world-space) can render it.</summary>
    public struct DebugStatus
    {
        public string RelayText, MicText, LastUser, LastAgent;
        public DebugLevel RelayLevel, MicLevel;
        /// <summary>-1 when the tool registry could not be read.</summary>
        public int ToolCount;
        public bool HasManager, SessionReady, Listening, UserActive, AgentSpeaking, PushToTalk, MicMuted;
        public float ListeningSeconds;
    }

    public DebugStatus GetStatus()
    {
        var starter = ConvoAIMicPermissionStarter.Instance;
        var relay = RelayStatus();
        var mic = MicStatus();
        bool listening = starter != null && starter.IsListening;
        return new DebugStatus
        {
            RelayText = relay.text,
            RelayLevel = relay.level,
            MicText = mic.text,
            MicLevel = mic.level,
            ToolCount = GetToolCount(),
            HasManager = _manager != null,
            SessionReady = _manager != null && _manager.IsSessionReady,
            Listening = listening,
            ListeningSeconds = listening ? starter.CurrentSpeechDuration : 0f,
            UserActive = _userSpeaking || listening,
            AgentSpeaking = _agentSpeaking,
            PushToTalk = starter != null && starter.PushToTalkMode,
            MicMuted = IsMicMuted,
            LastUser = _lastUserTranscript,
            LastAgent = _lastAgentTranscript
        };
    }

    public bool IsMicMuted
    {
        get
        {
            var starter = ConvoAIMicPermissionStarter.Instance;
            return (_manager != null && _manager.IsMicrophoneMuted) || (starter != null && starter.IsMicMuted);
        }
    }

    public void SetMicMuted(bool muted)
    {
        var starter = ConvoAIMicPermissionStarter.Instance;
        if (_manager != null) _manager.SetMicrophoneMuted(muted);
        if (starter != null) starter.IsMicMuted = muted;
    }

    public void InterruptAgent() => _manager?.InterruptNow();

    /// <summary>Sends a typed message to the assistant (with the latest camera image when available).</summary>
    public bool SendText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (_manager == null) _manager = FindAnyObjectByType<RealtimeConversationManager>();
        if (_manager == null || !_manager.IsSessionReady) return false;
        SendTypedText(text);
        return true;
    }

    public void ClearLogs()
    {
        _logs.Clear();
        LogVersion++;
    }

    private (string text, DebugLevel level) RelayStatus()
    {
        if (_manager == null)
            return ("No manager", DebugLevel.Bad);

        if (_manager.IsDirectOpenAIFallback)
            return _manager.IsSessionReady
                ? ("Connected · OpenAI Direct", DebugLevel.Ok)
                : ("Connecting · OpenAI Direct", DebugLevel.Warn);

        var ws = _wsField?.GetValue(_manager) as WebSocket;
        if (ws == null)
            return ("Connecting…", DebugLevel.Warn);

        if (ws.State != WebSocketState.Open)
            return (ws.State.ToString(), ws.State == WebSocketState.Connecting ? DebugLevel.Warn : DebugLevel.Bad);

        string target = (_manager.ActiveRelayUrl != null && _manager.ActiveRelayUrl.Contains("onrender.com"))
            ? "Cloud (Render)"
            : "Local (3101)";

        return _manager.IsSessionReady
            ? ($"Connected · {target}", DebugLevel.Ok)
            : ($"Handshaking · {target}", DebugLevel.Warn);
    }

    private (string text, DebugLevel level) MicStatus()
    {
        var starter = ConvoAIMicPermissionStarter.Instance;
        if (starter != null && starter.IsCapturing24k)
        {
            if (starter.PushToTalkMode && !starter.IsListening)
                return ("24 kHz · push to talk", DebugLevel.Info);

            bool recent = (Time.unscaledTime - starter.LastChunkSentTime) < 1.0f;
            return recent ? ("24 kHz · streaming", DebugLevel.Ok) : ("24 kHz · gated", DebugLevel.Info);
        }

        return ("Waiting", DebugLevel.Warn);
    }

    private static string LevelHex(DebugLevel level)
    {
        switch (level)
        {
            case DebugLevel.Ok: return "#66BB6A";
            case DebugLevel.Warn: return "#FFD54F";
            case DebugLevel.Bad: return "#FF5252";
            case DebugLevel.Info: return "#81D4FA";
            default: return "#B0BEC5";
        }
    }

    private string GetWebSocketStatusText()
    {
        var s = RelayStatus();
        return $"<color={LevelHex(s.level)}>{s.text}</color>";
    }

    private string GetMicrophoneStatusText()
    {
        var s = MicStatus();
        return $"<color={LevelHex(s.level)}>{s.text}</color>";
    }

    private static int GetToolCount()
    {
        try
        {
            var specs = AgentToolRegistry.GetToolsSpec();
            return specs != null ? specs.Count : 0;
        }
        catch
        {
            return -1;
        }
    }

    private static string GetToolCountText()
    {
        try
        {
            var specs = AgentToolRegistry.GetToolsSpec();
            int count = specs != null ? specs.Count : 0;
            return count > 0 ? $"<color=#66BB6A>{count} bound</color>" : "<color=#FF5252>0</color>";
        }
        catch
        {
            return "?";
        }
    }
}
