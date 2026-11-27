using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Arture.Procedures
{
    /// <summary>Lifecycle of the single procedure slot. Exactly one run can exist at a time.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ProcedureState
    {
        Idle = 0,
        /// <summary>Pre-start card is visible (new plan or a resumable run found on disk).</summary>
        Proposed = 1,
        Running = 2,
        /// <summary>End-of-procedure log is visible (completed or cancelled).</summary>
        Summary = 3
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum ProcedureOutcome { None = 0, Completed = 1, Cancelled = 2, Abandoned = 3 }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum StepStatus { Pending = 0, Active = 1, Done = 2, Skipped = 3 }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum StepVisual { Info = 0, Warning = 1, Alert = 2, PointArrow = 3, TurnArrow = 4 }

    /// <summary>Who issued a command. UI commands are narrated by the AI; voice commands are narrated by the tool continuation.</summary>
    public enum CommandOrigin { Voice = 0, Ui = 1, System = 2 }

    [Serializable]
    public sealed class ProcedureStepDef
    {
        public string id;
        public string title;
        public string instruction;
        /// <summary>Exact MachineProfile component identifier, or null when the step has no single part.</summary>
        public string component;
        public StepVisual visual = StepVisual.Info;
        public string caution;
        /// <summary>left | right | up | down | forward (only for arrow visuals).</summary>
        public string direction;
    }

    [Serializable]
    public sealed class ProcedurePlan
    {
        public string planId;
        public string title;
        public string machineName;
        public string assetCode;
        public string knowledgeSource;
        public int estimatedMinutesMin;
        public int estimatedMinutesMax;
        public string difficulty;
        public List<ProcedureStepDef> steps = new List<ProcedureStepDef>();
    }

    [Serializable]
    public sealed class OperatorInfo
    {
        public string name;
        public string phone;
        public string corporationCode;
        public string corporationName;
        public string factoryCode;
        public string factoryName;
        public string taskType;
    }

    [Serializable]
    public sealed class SnapshotRecord
    {
        public string mediaId;
        public int stepIndex;
        /// <summary>step_log | query</summary>
        public string kind;
        public DateTime capturedAtUtc;
        public string fileName;
        public int width;
        public int height;
        public string caption;
        public bool uploaded;
    }

    [Serializable]
    public sealed class StepRecord
    {
        public int index;
        public StepStatus status;
        public DateTime? startedAtUtc;
        public DateTime? completedAtUtc;
        public List<string> notes = new List<string>();
        public List<string> mediaIds = new List<string>();
    }

    [Serializable]
    public sealed class TranscriptLine
    {
        /// <summary>user | assistant | system</summary>
        public string role;
        public string text;
        public DateTime atUtc;
        public int stepIndex;
    }

    /// <summary>
    /// Complete, self-describing record of one procedure run. Persisted after every change and uploaded when it ends.
    /// </summary>
    [Serializable]
    public sealed class ProcedureRunLog
    {
        public int schemaVersion = 1;
        public string runId;
        public ProcedurePlan plan;
        /// <summary>Title as edited by the worker (defaults to plan.title).</summary>
        public string title;
        public OperatorInfo operatorInfo;
        public bool screenshotLogging = true;
        public ProcedureState state;
        public ProcedureOutcome outcome;
        public int currentStep;
        /// <summary>True when this run was restored from disk and is waiting for Resume/Discard.</summary>
        public bool resumable;
        public string cancelReason;
        public DateTime createdAtUtc;
        public DateTime? startedAtUtc;
        public DateTime? endedAtUtc;
        public DateTime updatedAtUtc;
        public List<StepRecord> steps = new List<StepRecord>();
        public List<SnapshotRecord> snapshots = new List<SnapshotRecord>();
        public List<TranscriptLine> transcript = new List<TranscriptLine>();
        /// <summary>pending | uploaded | rejected | local_only</summary>
        public string uploadState = "pending";

        [JsonIgnore] public int StepCount => plan?.steps?.Count ?? 0;
        [JsonIgnore] public ProcedureStepDef CurrentDef => plan != null && currentStep >= 0 && currentStep < StepCount ? plan.steps[currentStep] : null;
        [JsonIgnore] public StepRecord CurrentRecord => currentStep >= 0 && currentStep < steps.Count ? steps[currentStep] : null;

        public int CountSteps(StepStatus status)
        {
            int n = 0;
            foreach (var s in steps) if (s.status == status) n++;
            return n;
        }

        public int CountNotes()
        {
            int n = 0;
            foreach (var s in steps) n += s.notes.Count;
            return n;
        }
    }
}
