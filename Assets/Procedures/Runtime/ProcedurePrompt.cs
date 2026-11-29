using System.Text;
using Newtonsoft.Json.Linq;

namespace Arture.Procedures
{
    /// <summary>Instruction text and tool schemas that teach the realtime model the procedure workflow.</summary>
    public static class ProcedurePrompt
    {
        public const string ToolPropose = "Procedure_Propose";
        public const string ToolProposeStored = "Procedure_ProposeStored";
        public const string ToolStart = "Procedure_Start";
        public const string ToolCompleteStep = "Procedure_CompleteStep";
        public const string ToolGoToStep = "Procedure_GoToStep";
        public const string ToolCancel = "Procedure_Cancel";
        public const string ToolAddNote = "Procedure_AddNote";
        public const string ToolGetState = "Procedure_GetState";
        public const string ToolSetTitle = "Procedure_SetTitle";
        public const string ToolCapture = "capture_pov_snapshot";
        public const string ToolListStored = "Procedure_ListStored";

        public const string Rules =
            "\nPROCEDURE MODE RULES:" +
            "\nP0. If a STORED PROCEDURES list is shown and one entry clearly matches what the user wants to do (including when they name it or ask what procedures exist), call Procedure_ProposeStored with that entry's key. Do not rewrite or reorder its steps and do not call Procedure_Propose for it. When the user asks which procedures exist or are available (at any time, even during a running procedure), ALWAYS call Procedure_ListStored, then answer out loud: name the titles briefly, or if the list is empty say why using its hint and offer to build one from the manual. Never stay silent on this question. If none matches the request, follow P1. If Procedure_ProposeStored returns not_found, follow P1." +
            "\nP1. When the user asks how to replace, change, remove, install, disassemble, service or perform any multi-step task on the machine, do NOT read the steps aloud. First call search_knowledge_base for that procedure and Machine_GetComponents, then call Procedure_Propose with 3-15 short steps grounded in the retrieved manual (step title max 6 words, one-sentence instruction, exact component identifiers, caution only when the manual gives one, visual 'warning' or 'alert' for safety steps). Then say one short sentence: the plan is ready to review and they can tap Start or say start." +
            "\nP2. If Procedure_Propose fails with procedure_active, tell the user the current procedure must be finished or cancelled first. Never start a second procedure." +
            "\nP3. While the pre-start card is open: 'start', 'begin', 'go', 'let's do it' -> Procedure_Start. 'cancel', 'never mind' -> Procedure_Cancel. 'rename it to X' -> Procedure_SetTitle." +
            "\nP4. While a procedure runs: 'done', 'next', 'take log and proceed', 'log it', 'move on', 'finished this step' -> Procedure_CompleteStep with the CURRENT step number and capture_log true unless the user says no photo/no log. 'go back', 'previous' -> Procedure_GoToStep with current minus one. 'go to step N', 'skip to X' -> Procedure_GoToStep. After the tool returns, guide the returned step in one or two short sentences using its instruction and caution. Do not call Machine_ShowAnswer to show the step; the procedure already highlights it." +
            "\nP5. Questions during a procedure are answered normally with the full visual toolset (Machine_ShowAnswer, Machine_Highlight for several parts, Spatial_Compose, links, images, web). The current step's part STAYS highlighted and its step card stays on screen while your visuals are added to it: never re-send the step part just to keep it, and never remove or replace the step to show something else. Use the procedure, its completed steps, notes and the whole conversation for diagnosis. Never advance, skip or cancel unless the user asks." +
            "\nP6. VISION: whenever answering needs to see what the user sees ('what is that', 'is this right', 'look at this', 'this black thing', 'which one here', 'does this look worn', any reference to something in view) call capture_pov_snapshot first, then answer from the image. Do not ask the user for permission to look." +
            "\nP7. 'cancel/stop/abort the procedure' -> ask one short confirmation, then Procedure_Cancel only after the user confirms." +
            "\nP8. 'note that ...', 'log that ...', 'remember ...' during a procedure -> Procedure_AddNote. Outside a procedure use save_field_note." +
            "\nP9. When Procedure_CompleteStep returns status completed, the end-of-procedure log is shown automatically; congratulate briefly and mention anything that was skipped.";

        /// <summary>Live state appended to the session instructions; empty when idle.</summary>
        public static string BuildStateBlock(ProcedureRunLog run)
        {
            if (run == null) return string.Empty;
            var sb = new StringBuilder();
            switch (run.state)
            {
                case ProcedureState.Proposed:
                    sb.Append("\nPROCEDURE AWAITING START: '").Append(run.title).Append("' (").Append(run.StepCount).Append(" steps")
                      .Append(run.resumable ? $", interrupted at step {run.currentStep + 1} and offered for resume" : string.Empty).Append(").");
                    break;
                case ProcedureState.Running:
                    var def = run.CurrentDef;
                    sb.Append("\nACTIVE PROCEDURE: '").Append(run.title).Append("' — step ").Append(run.currentStep + 1).Append(" of ").Append(run.StepCount)
                      .Append(": ").Append(def?.title).Append(def?.component != null ? $" (component {def.component})" : string.Empty)
                      .Append(" — ").Append(def?.instruction);
                    if (!string.IsNullOrEmpty(def?.caution)) sb.Append(" CAUTION: ").Append(def.caution);
                    sb.Append(" Snapshot logging is ").Append(run.screenshotLogging ? "ON" : "OFF").Append('.');
                    sb.Append(" Done: ").Append(run.CountSteps(StepStatus.Done)).Append(", skipped: ").Append(run.CountSteps(StepStatus.Skipped)).Append('.');
                    break;
                case ProcedureState.Summary:
                    sb.Append("\nPROCEDURE LOG OPEN: '").Append(run.title).Append("' ended (").Append(run.outcome).Append(").");
                    break;
            }
            return sb.ToString();
        }

        /// <summary>Compact recap sent after a reconnect so cross-step diagnosis survives a new realtime session.</summary>
        public static string BuildRecap(ProcedureRunLog run, int maxTranscriptLines = 12)
        {
            var sb = new StringBuilder();
            sb.Append("[Procedure recap after reconnect] '").Append(run.title).Append("', state ").Append(run.state)
              .Append(", current step ").Append(run.currentStep + 1).Append('/').Append(run.StepCount).Append('.');
            for (int i = 0; i < run.StepCount; i++)
            {
                var rec = run.steps[i];
                sb.Append("\n").Append(i + 1).Append(". ").Append(run.plan.steps[i].title).Append(" [").Append(rec.status).Append(']');
                if (rec.notes.Count > 0) sb.Append(" notes: ").Append(string.Join("; ", rec.notes));
            }
            int start = System.Math.Max(0, run.transcript.Count - maxTranscriptLines);
            if (run.transcript.Count > 0) sb.Append("\nRecent conversation:");
            for (int i = start; i < run.transcript.Count; i++)
                sb.Append("\n").Append(run.transcript[i].role).Append(" (step ").Append(run.transcript[i].stepIndex + 1).Append("): ").Append(run.transcript[i].text);
            return sb.ToString();
        }

        public static string BuildStepNarrationRequest(ProcedureRunLog run, bool started, bool resumed)
        {
            var def = run.CurrentDef;
            string lead = resumed ? "The technician resumed the procedure"
                        : started ? "The technician started the procedure"
                        : "The technician moved to a different step using the on-screen controls";
            return $"[Procedure] {lead}. Now on step {run.currentStep + 1} of {run.StepCount}: {def?.title} — {def?.instruction}" +
                   (string.IsNullOrEmpty(def?.caution) ? string.Empty : $" Caution: {def.caution}") +
                   " Guide them through this step in one or two short spoken sentences. Do not call any procedure tool.";
        }

        // ------------------------------------------------------------------ tool specs

        public static JObject Spec(string name, string description, JObject properties = null, params string[] required)
        {
            return new JObject
            {
                ["type"] = "function",
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = properties ?? new JObject(),
                    ["required"] = new JArray(required),
                    ["additionalProperties"] = false
                }
            };
        }

        public static JObject ProposeSpec()
        {
            var step = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["title"] = Str("Short step title, max 6 words, imperative (e.g. 'Loosen spindle clamp')."),
                    ["instruction"] = Str("One concise sentence describing exactly what to do."),
                    ["component"] = Str("Optional exact component identifier from Machine_GetComponents to highlight."),
                    ["visual"] = new JObject { ["type"] = "string", ["enum"] = new JArray("info", "warning", "alert", "point_arrow", "turn_arrow"), ["description"] = "Card style; warning/alert for safety-critical steps." },
                    ["caution"] = Str("Optional short safety caution from the manual."),
                    ["direction"] = new JObject { ["type"] = "string", ["enum"] = new JArray("left", "right", "up", "down", "forward"), ["description"] = "Arrow direction for point_arrow/turn_arrow." }
                },
                ["required"] = new JArray("title", "instruction"),
                ["additionalProperties"] = false
            };
            var props = new JObject
            {
                ["title"] = Str("Operation title shown to the worker, e.g. 'Replace mechanical seal'."),
                ["machine"] = Str("Machine name."),
                ["knowledge_source"] = Str("Source document of the steps, e.g. 'OEM Service Manual §4.2'. Empty when not from a manual."),
                ["difficulty"] = new JObject { ["type"] = "string", ["enum"] = new JArray("Beginner", "Intermediate", "Advanced") },
                ["estimated_minutes_min"] = new JObject { ["type"] = "integer", ["description"] = "Lower estimate in minutes." },
                ["estimated_minutes_max"] = new JObject { ["type"] = "integer", ["description"] = "Upper estimate in minutes." },
                ["steps"] = new JObject { ["type"] = "array", ["items"] = step, ["description"] = "3-15 ordered steps." }
            };
            return Spec(ToolPropose,
                "Opens the pre-start card for a multi-step procedure (replace/change/remove/install/service). The worker reviews it and starts it. Fails with procedure_active when one is already open.",
                props, "title", "steps");
        }

        public static JObject[] AllSpecs()
        {
            return new[]
            {
                ProposeSpec(),
                Spec(ToolProposeStored,
                    "Opens the pre-start card for an approved stored procedure from the STORED PROCEDURES list (same review and Start flow as Procedure_Propose). Prefer this over Procedure_Propose whenever a stored procedure matches. Fails with procedure_active when one is already open, or not_found for an unknown key.",
                    new JObject { ["procedure_key"] = Str("Key of the stored procedure exactly as listed, e.g. pump-lockout-isolation.") }, "procedure_key"),
                Spec(ToolStart, "Starts the procedure shown on the pre-start card (or resumes an interrupted one)."),
                Spec(ToolCompleteStep, "Completes the current step ('take log and proceed'), optionally logging a snapshot, and advances to the next step. Returns the new current step or status completed.",
                    new JObject
                    {
                        ["step"] = new JObject { ["type"] = "integer", ["description"] = "The current step number (1-based) being completed." },
                        ["capture_log"] = new JObject { ["type"] = "boolean", ["description"] = "Capture a snapshot for the log (ignored when snapshot logging is off). Default true." },
                        ["note"] = Str("Optional observation to log with this step.")
                    }, "step"),
                Spec(ToolGoToStep, "Moves to any step: back, forward or jump. Use for 'go back', 'previous', 'go to step N', 'skip'.",
                    new JObject { ["step"] = new JObject { ["type"] = "integer", ["description"] = "Target step number (1-based)." } }, "step"),
                Spec(ToolCancel, "Cancels the procedure (or dismisses the pre-start card). Only after the user confirmed.",
                    new JObject { ["reason"] = Str("Short reason in the user's words.") }),
                Spec(ToolAddNote, "Adds an observation to the current procedure step's log.",
                    new JObject { ["note"] = Str("The observation in plain words.") }, "note"),
                Spec(ToolGetState, "Returns the procedure state, all steps with status, notes and logging setting."),
                Spec(ToolSetTitle, "Renames the procedure (pre-start card or running).",
                    new JObject { ["title"] = Str("New title.") }, "title"),
                Spec(ToolListStored, "Lists the approved stored procedures (SOPs) for this machine, and shows them on a card. Call it whenever the user asks what procedures exist or are available, even during a running procedure. It always returns something: the list, or the reason the list is empty (not synced, not configured).",
                    new JObject { ["show"] = new JObject { ["type"] = "boolean", ["description"] = "Show the list as a card on screen (default true)." } }),
                Spec(ToolCapture, "Captures what the user currently sees and attaches it to the conversation so you can look at it. Call before answering any question about something in view.",
                    new JObject { ["question"] = Str("What the user wants to know about the view.") })
            };
        }

        private static JObject Str(string description) => new JObject { ["type"] = "string", ["description"] = description };
    }
}
