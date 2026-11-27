using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Arture.Procedures
{
    /// <summary>
    /// Converts the AI's Procedure_Propose arguments into a validated <see cref="ProcedurePlan"/>.
    /// Never throws for bad input: invalid fields are clamped or dropped and reported as warnings.
    /// </summary>
    public static class ProcedurePlanParser
    {
        public const int MaxSteps = 20;
        public const int MaxTitleLength = 70;
        public const int MaxStepTitleLength = 48;
        public const int MaxInstructionLength = 240;
        public const int MaxCautionLength = 140;

        private static readonly string[] Difficulties = { "Beginner", "Intermediate", "Advanced" };

        /// <param name="args">Tool arguments.</param>
        /// <param name="resolveComponent">Maps a model-supplied component name to the exact profile identifier, or null when unknown.</param>
        /// <param name="plan">Validated plan (null on failure).</param>
        /// <param name="error">Failure reason when the plan is unusable.</param>
        /// <param name="warnings">Non-fatal corrections the model should know about.</param>
        public static bool TryParse(JObject args, Func<string, string> resolveComponent, out ProcedurePlan plan, out string error, out List<string> warnings)
        {
            plan = null;
            error = null;
            warnings = new List<string>();
            if (args == null) { error = "Missing arguments."; return false; }

            string title = Clean(args.Value<string>("title"), MaxTitleLength);
            if (string.IsNullOrEmpty(title)) { error = "title is required."; return false; }

            if (!(args["steps"] is JArray rawSteps) || rawSteps.Count == 0) { error = "steps must be a non-empty array."; return false; }
            if (rawSteps.Count > MaxSteps) warnings.Add($"Only the first {MaxSteps} steps were kept.");

            var result = new ProcedurePlan
            {
                planId = Guid.NewGuid().ToString("N"),
                title = title,
                knowledgeSource = Clean(args.Value<string>("knowledge_source"), 80),
                difficulty = NormalizeDifficulty(args.Value<string>("difficulty")),
                machineName = Clean(args.Value<string>("machine"), 80)
            };

            for (int i = 0; i < rawSteps.Count && result.steps.Count < MaxSteps; i++)
            {
                if (!(rawSteps[i] is JObject s)) { warnings.Add($"Step {i + 1} was not an object and was dropped."); continue; }

                string stepTitle = Clean(s.Value<string>("title"), MaxStepTitleLength);
                string instruction = Clean(s.Value<string>("instruction"), MaxInstructionLength);
                if (string.IsNullOrEmpty(stepTitle) && string.IsNullOrEmpty(instruction)) { warnings.Add($"Step {i + 1} was empty and was dropped."); continue; }
                if (string.IsNullOrEmpty(stepTitle)) stepTitle = Clean(instruction, MaxStepTitleLength);
                if (string.IsNullOrEmpty(instruction)) instruction = stepTitle;

                string component = null;
                string rawComponent = s.Value<string>("component");
                if (!string.IsNullOrWhiteSpace(rawComponent))
                {
                    component = resolveComponent?.Invoke(rawComponent.Trim());
                    if (component == null) warnings.Add($"Step {result.steps.Count + 1}: component '{rawComponent}' is not on this machine; the step will not highlight a part.");
                }

                result.steps.Add(new ProcedureStepDef
                {
                    id = $"s{result.steps.Count + 1}",
                    title = stepTitle,
                    instruction = instruction,
                    component = component,
                    visual = ParseVisual(s.Value<string>("visual")),
                    caution = Clean(s.Value<string>("caution"), MaxCautionLength),
                    direction = NormalizeDirection(s.Value<string>("direction"))
                });
            }

            if (result.steps.Count == 0) { error = "No usable steps."; return false; }

            int min = ReadInt(args, "estimated_minutes_min");
            int max = ReadInt(args, "estimated_minutes_max");
            if (min <= 0 && max <= 0) { min = Math.Max(5, result.steps.Count * 5); max = Math.Max(min + 5, result.steps.Count * 9); }
            if (min <= 0) min = Math.Max(1, max / 2);
            if (max < min) max = min;
            result.estimatedMinutesMin = Math.Min(min, 24 * 60);
            result.estimatedMinutesMax = Math.Min(max, 24 * 60);

            plan = result;
            return true;
        }

        public static StepVisual ParseVisual(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "warning": return StepVisual.Warning;
                case "alert": case "danger": return StepVisual.Alert;
                case "point_arrow": case "arrow": return StepVisual.PointArrow;
                case "turn_arrow": case "rotate": return StepVisual.TurnArrow;
                default: return StepVisual.Info;
            }
        }

        public static string VisualToMessageType(StepVisual visual)
        {
            switch (visual)
            {
                case StepVisual.Warning: return "warning";
                case StepVisual.Alert: return "alert";
                case StepVisual.PointArrow: return "point_arrow";
                case StepVisual.TurnArrow: return "turn_arrow";
                default: return "info";
            }
        }

        private static string NormalizeDifficulty(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Intermediate";
            foreach (var d in Difficulties)
                if (string.Equals(d, value.Trim(), StringComparison.OrdinalIgnoreCase)) return d;
            return "Intermediate";
        }

        private static string NormalizeDirection(string value)
        {
            string v = (value ?? string.Empty).Trim().ToLowerInvariant();
            return v == "left" || v == "right" || v == "up" || v == "down" || v == "forward" ? v : null;
        }

        private static int ReadInt(JObject args, string key)
        {
            var token = args[key];
            if (token == null) return 0;
            if (token.Type == JTokenType.Integer) return Math.Max(0, (int)token);
            if (token.Type == JTokenType.Float) return Math.Max(0, (int)Math.Round((double)token));
            return int.TryParse(token.ToString(), out int v) ? Math.Max(0, v) : 0;
        }

        private static string Clean(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string s = value.Replace('\n', ' ').Replace('\r', ' ').Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "…";
        }
    }
}
