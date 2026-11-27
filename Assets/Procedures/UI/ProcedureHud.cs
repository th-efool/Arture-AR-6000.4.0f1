using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR;

namespace Arture.Procedures
{
    public enum ProcedureLayoutMode { Auto = 0, Mobile = 1, Spatial = 2 }

    /// <summary>
    /// Chooses the layout (mobile screen HUD or spatial VR panels), routes view actions to the controller,
    /// and forwards controller events to the view. Rendering is always a full re-render from a fresh view model,
    /// so the UI can never drift out of sync with the procedure state.
    /// </summary>
    public sealed class ProcedureHud : MonoBehaviour
    {
        /// <summary>PlayerPrefs key: 0 = follow controller setting, 1 = force mobile, 2 = force spatial (test VR layout on a phone/Editor).</summary>
        public const string LayoutPrefKey = "arture.procedure.layout";

        private ProcedureController _controller;
        private IProcedureView _view;
        private ProcedureViewActions _actions;
        private ProcedureViewModel _vm;
        private float _nextTick;

        public ProcedureLayoutMode ActiveLayout { get; private set; }

        public static ProcedureHud Create(ProcedureController controller)
        {
            var go = new GameObject("[Arture Procedure HUD]");
            var hud = go.AddComponent<ProcedureHud>();
            hud.Initialize(controller);
            return hud;
        }

        private void Initialize(ProcedureController controller)
        {
            _controller = controller;
            _actions = BuildActions();
            controller.Changed += OnChanged;
            controller.BusyChanged += OnBusyChanged;
            controller.ActivityAdded += OnActivity;
            controller.ToastRequested += OnToast;
            controller.UploadStateChanged += OnUploadState;
            PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;
            Rebuild();
        }

        private void OnDestroy()
        {
            if (_controller != null)
            {
                _controller.Changed -= OnChanged;
                _controller.BusyChanged -= OnBusyChanged;
                _controller.ActivityAdded -= OnActivity;
                _controller.ToastRequested -= OnToast;
                _controller.UploadStateChanged -= OnUploadState;
            }
            PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
            _view?.Dispose();
            _view = null;
        }

        /// <summary>Destroys and recreates the view for the current layout mode (keeps all procedure state).</summary>
        public void Rebuild()
        {
            _view?.Dispose();
            ActiveLayout = ResolveLayout(_controller.LayoutMode);
            _view = ActiveLayout == ProcedureLayoutMode.Spatial
                ? (IProcedureView)new ProcedureHudSpatial(transform, _actions)
                : new ProcedureHudMobile(transform, _actions);
            Render();
            foreach (var a in _controller.Activity) _view.PushActivity(a);
        }

        public static ProcedureLayoutMode ResolveLayout(ProcedureLayoutMode configured)
        {
            int pref = PlayerPrefs.GetInt(LayoutPrefKey, 0);
            if (pref == 1) return ProcedureLayoutMode.Mobile;
            if (pref == 2) return ProcedureLayoutMode.Spatial;
            if (configured != ProcedureLayoutMode.Auto) return configured;
            return IsHeadMountedDisplayRunning() ? ProcedureLayoutMode.Spatial : ProcedureLayoutMode.Mobile;
        }

        /// <summary>True when an XR display subsystem (VR/MR headset) is running. Phone AR (ARCore/ARKit) has none.</summary>
        public static bool IsHeadMountedDisplayRunning()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
                if (d != null && d.running) return true;
            return false;
        }

        private void Update()
        {
            if (_view == null || _controller == null) return;
            if (Time.unscaledTime >= _nextTick && _vm != null && _vm.State == ProcedureState.Running)
            {
                _nextTick = Time.unscaledTime + 1f;
                _vm.DurationText = ArtureUiKit.FormatDuration(_controller.Elapsed);
            }
            _view.Tick(_controller.GetVoiceState(), _vm);
        }

        private void Render()
        {
            _vm = ProcedureViewModel.From(_controller);
            _view?.Render(_vm);
        }

        private void OnChanged(ProcedureChange change) => Render();
        private void OnBusyChanged(bool busy) => Render();
        private void OnActivity(ActivityItem item) => _view?.PushActivity(item);
        private void OnToast(ToastKind kind, string text) => _view?.ShowToast(kind, text);
        private void OnCaptureVisibility(bool hidden) => _view?.SetCaptureHidden(hidden);

        private void OnUploadState(string runId, string state)
        {
            if (_vm != null && _vm.RunId == runId) Render();
        }

        private ProcedureViewActions BuildActions()
        {
            var c = _controller;
            return new ProcedureViewActions
            {
                Start = () => Run(c.StartAsync(CommandOrigin.Ui)),
                Dismiss = () => Run(c.CancelAsync(CommandOrigin.Ui, c.Run != null && c.Run.resumable ? "Interrupted run discarded" : "Dismissed before start")),
                Next = () => { if (_vm != null) Run(c.CompleteStepAsync(CommandOrigin.Ui, _vm.Current + 1, true, null)); },
                Back = () => { if (_vm != null && _vm.Current > 0) Run(c.GoToStepAsync(CommandOrigin.Ui, _vm.Current)); },
                Jump = i => Run(c.GoToStepAsync(CommandOrigin.Ui, i + 1)),
                Rename = t => Run(c.SetTitleAsync(CommandOrigin.Ui, t)),
                SetLogging = on => Run(c.SetScreenshotLoggingAsync(CommandOrigin.Ui, on)),
                EndConfirmed = () => Run(c.CancelAsync(CommandOrigin.Ui, "Ended by technician")),
                CloseSummary = () => Run(c.CloseSummaryAsync(CommandOrigin.Ui)),
                NoteHint = () => _view?.ShowToast(ToastKind.Info, "Say “note that …” to add a note")
            };
        }

        private async void Run(Task<JObject> command)
        {
            JObject result;
            try { result = await command; }
            catch (System.Exception ex) { result = new JObject { ["ok"] = false, ["error"] = ex.Message }; }
            if (this == null || result == null || result.Value<bool>("ok")) return;

            string status = result.Value<string>("status");
            // Benign races (double tap, voice already advanced) are silent.
            if (status == "step_mismatch" || status == "unchanged" || status == "already_running" || status == "state_changed") return;
            _view?.ShowToast(ToastKind.Error, result.Value<string>("error") ?? "That didn't work");
            Render();
        }
    }
}
