using System;
using System.Collections.Generic;
using System.IO;

namespace Arture.Procedures
{
    public sealed class StepViewModel
    {
        public int Index;
        public string Title;
        public string Instruction;
        public string Caution;
        public string Component;
        public StepVisual Visual;
        public StepStatus Status;
    }

    /// <summary>Immutable snapshot of everything a view renders. Views never read the session directly.</summary>
    public sealed class ProcedureViewModel
    {
        public ProcedureState State;
        public bool Resumable;
        public string Title;
        public string Estimate;
        public string Difficulty;
        public string KnowledgeSource;
        public int StepCount;
        public int Current;
        public float Progress;
        public bool Logging;
        public bool Busy;
        public string OperatorName;
        public string OperatorInitials;
        public string OperatorSubtitle;
        public string StartedText;
        public List<StepViewModel> Steps = new List<StepViewModel>();
        public StepViewModel CurrentStep;
        public ProcedureOutcome Outcome;
        public string DurationText;
        public int Done;
        public int Skipped;
        public int Snapshots;
        public int Notes;
        public string UploadState;
        public List<string> RecentSnapshotPaths = new List<string>();
        public string RunId;

        /// <summary>True when completing the current step finishes the run (mirrors ProcedureSession.NextOpenStep).</summary>
        public bool IsLastStep
        {
            get
            {
                if (StepCount == 0) return false;
                for (int i = Current + 1; i < Steps.Count; i++)
                    if (Steps[i].Status != StepStatus.Done) return false;
                return true;
            }
        }

        public static ProcedureViewModel From(ProcedureController controller)
        {
            var vm = new ProcedureViewModel { State = controller.Session.State, Busy = controller.IsBusy };
            var run = controller.Run;
            if (run == null || vm.State == ProcedureState.Idle) return vm;

            vm.RunId = run.runId;
            vm.Resumable = run.resumable;
            vm.Title = run.title;
            vm.Estimate = ProcedureController.EstimateText(run.plan);
            vm.Difficulty = string.IsNullOrEmpty(run.plan.difficulty) ? "Intermediate" : run.plan.difficulty;
            vm.KnowledgeSource = run.plan.knowledgeSource;
            vm.StepCount = run.StepCount;
            vm.Current = run.currentStep;
            vm.Logging = run.screenshotLogging;
            vm.OperatorName = run.operatorInfo?.name ?? "Technician";
            vm.OperatorInitials = ArtureUiKit.Initials(vm.OperatorName);
            vm.OperatorSubtitle = JoinNonEmpty(" · ", run.operatorInfo?.factoryName, run.operatorInfo?.corporationName);
            vm.StartedText = (run.startedAtUtc ?? run.createdAtUtc).ToLocalTime().ToString("ddd HH:mm");

            for (int i = 0; i < run.StepCount; i++)
            {
                var def = run.plan.steps[i];
                vm.Steps.Add(new StepViewModel
                {
                    Index = i,
                    Title = def.title,
                    Instruction = def.instruction,
                    Caution = def.caution,
                    Component = def.component,
                    Visual = def.visual,
                    Status = run.steps[i].status
                });
            }
            vm.CurrentStep = vm.Current >= 0 && vm.Current < vm.Steps.Count ? vm.Steps[vm.Current] : null;

            vm.Done = run.CountSteps(StepStatus.Done);
            vm.Skipped = run.CountSteps(StepStatus.Skipped);
            vm.Progress = vm.StepCount > 0 ? (float)vm.Done / vm.StepCount : 0f;
            vm.Snapshots = run.snapshots.Count;
            vm.Notes = run.CountNotes();
            vm.Outcome = run.outcome;
            vm.UploadState = run.uploadState;
            vm.DurationText = ArtureUiKit.FormatDuration(controller.Elapsed);

            for (int i = run.snapshots.Count - 1; i >= 0 && vm.RecentSnapshotPaths.Count < 6; i--)
            {
                string path = controller.Store.MediaPath(run.runId, run.snapshots[i].fileName);
                if (File.Exists(path)) vm.RecentSnapshotPaths.Add(path);
            }
            return vm;
        }

        private static string JoinNonEmpty(string sep, params string[] parts)
        {
            var list = new List<string>();
            foreach (var p in parts) if (!string.IsNullOrWhiteSpace(p)) list.Add(p.Trim());
            return string.Join(sep, list);
        }
    }

    /// <summary>Commands a view can issue. All are routed to <see cref="ProcedureController"/> with origin Ui.</summary>
    public sealed class ProcedureViewActions
    {
        public Action Start;
        public Action Dismiss;
        public Action Next;
        public Action Back;
        public Action<int> Jump;
        public Action<string> Rename;
        public Action<bool> SetLogging;
        public Action EndConfirmed;
        public Action CloseSummary;
        public Action NoteHint;
    }

    public interface IProcedureView
    {
        void Render(ProcedureViewModel vm);
        void Tick(VoiceState voice, ProcedureViewModel vm);
        void PushActivity(ActivityItem item);
        void ShowToast(ToastKind kind, string text);
        void SetCaptureHidden(bool hidden);
        void Dispose();
    }
}
