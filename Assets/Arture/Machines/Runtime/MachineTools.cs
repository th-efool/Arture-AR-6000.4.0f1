using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arture.Calibration;
using Newtonsoft.Json.Linq;
using OpenAI;
using UnityEngine;

namespace Arture.Machines
{
    /// <summary>
    /// Hands-free machine handling for workers whose hands are busy: which machines exist, switch to one, and fix the overlay
    /// ("the model is off", "re-align", "just put it here"). Also feeds the assistant the active machine (prompt block) and
    /// the active machine's part names to the speech recogniser (vocabulary), so a new machine type needs no prompt edits.
    /// </summary>
    public static class MachineTools
    {
        private static bool _promptRegistered;

        /// <summary>Registers the tools and prompt/vocabulary providers. Idempotent.</summary>
        public static void Register()
        {
            foreach (var spec in Specs())
            {
                string name = spec.Value<string>("name");
                if (AgentToolRegistry.IsRegistered(name)) continue;
                AgentToolRegistry.Register(name, HandlerFor(name), spec);
            }
            if (_promptRegistered) return;
            ConvoAIMicPermissionStarter.RegisterInstructionProvider(Instructions);
            ConvoAIMicPermissionStarter.RegisterVocabularyProvider(Vocabulary);
            _promptRegistered = true;
        }

        private static AgentToolRegistry.ToolHandler HandlerFor(string name)
        {
            switch (name)
            {
                case "Machine_Switch": return a => Task.FromResult(Safe(() => Switch(a)));
                case "Machine_Align": return a => Task.FromResult(Safe(() => Align(a)));
                default: return a => Task.FromResult(Safe(() => ListKnown(a)));
            }
        }

        private static JObject Safe(Func<JObject> f)
        {
            try { return f(); }
            catch (Exception ex) { return new JObject { ["ok"] = false, ["error"] = ex.Message }; }
        }

        // ------------------------------------------------------------------ tools

        public static JObject ListKnown(JObject args)
        {
            var summoner = MachineSummoner.Instance;
            string active = summoner != null ? summoner.ActiveId : "";
            var list = new JArray();
            foreach (var e in MachineSummoner.Catalog.Entries)
            {
                list.Add(new JObject
                {
                    ["machineId"] = e.machineId,
                    ["name"] = e.Label,
                    ["type"] = MachineCatalog.SplitCamel(e.machineType),
                    ["location"] = e.location,
                    ["active"] = string.Equals(e.machineId, active, StringComparison.OrdinalIgnoreCase)
                });
            }
            return new JObject { ["ok"] = true, ["active"] = active, ["machines"] = list };
        }

        public static JObject Switch(JObject args)
        {
            string reference = args?.Value<string>("machine")?.Trim();
            bool force = args?.Value<bool?>("force") ?? false;
            if (string.IsNullOrEmpty(reference)) return Error("machine is required (id or name from Machine_ListKnown).");

            var entry = MachineSummoner.Resolve(reference);
            if (entry == null)
                return new JObject { ["ok"] = false, ["error"] = $"No machine matches '{reference}'.", ["known"] = ListKnown(null)["machines"] };

            var summoner = MachineSummoner.GetOrCreate();
            var machine = summoner.Summon(entry.machineId, force, out string error);
            if (machine == null) return new JObject { ["ok"] = false, ["error"] = error, ["procedureRunning"] = MachineSummoner.ProcedureRunning };

            var alignment = MarkerAlignment.Instance;
            return new JObject
            {
                ["ok"] = true,
                ["machineId"] = entry.machineId,
                ["name"] = entry.Label,
                ["needsAlignment"] = alignment != null && !alignment.HasMarkerPose,
                ["next"] = "Call Machine_GetComponents before answering part questions about this machine."
            };
        }

        public static JObject Align(JObject args)
        {
            string action = (args?.Value<string>("action") ?? "status").Trim().ToLowerInvariant();
            var alignment = MarkerAlignment.Instance;
            if (alignment == null) return Error("Marker alignment is not set up in this scene.");
            if (!alignment.HasMachine) return Error("No machine is loaded.");

            var headset = alignment.GetComponent<HeadsetMarkerAligner>();
            switch (action)
            {
                case "realign":
                case "reacquire":
                    if (headset != null) { alignment.Reacquire(); headset.Restart(); return Ok(alignment, "Touch alignment restarted: follow the cards (centre, top edge, right edge)."); }
                    alignment.Reacquire();
                    return Ok(alignment, alignment.ImageTrackingAvailable
                        ? "Point the camera at the machine's marker and hold steady for about three seconds."
                        : "This device cannot see markers; use place_here or a phone.");
                case "lock":
                    if (!alignment.HasMarkerPose) return Error("The marker has not been seen yet; point the camera at it first.");
                    alignment.Lock();
                    return Ok(alignment, "Locked.");
                case "unlock":
                    alignment.Unlock();
                    return Ok(alignment, "Unlocked: the model follows the marker again.");
                case "place_here":
                    alignment.PlaceInFront();
                    return Ok(alignment, "Placed in front of the worker (approximate). Re-align with the marker for an exact overlay.");
                default:
                    return Ok(alignment, null);
            }
        }

        private static JObject Ok(MarkerAlignment a, string message)
        {
            var o = new JObject
            {
                ["ok"] = true,
                ["machineId"] = a.MachineId,
                ["state"] = a.State.ToString(),
                ["locked"] = a.Locked,
                ["source"] = a.Source,
                ["calibration"] = a.CalibrationSource
            };
            if (!string.IsNullOrEmpty(message)) o["message"] = message;
            return o;
        }

        private static JObject Error(string message) => new JObject { ["ok"] = false, ["error"] = message };

        // ------------------------------------------------------------------ prompt + vocabulary

        private static string Instructions()
        {
            var summoner = MachineSummoner.Instance;
            var catalog = MachineSummoner.Catalog;
            var sb = new StringBuilder();
            sb.Append("\nMACHINES:");
            if (summoner != null && summoner.Active != null)
            {
                var e = summoner.ActiveEntry;
                sb.Append($"\n- The worker is at: {MachineSummoner.LabelOf(summoner.Active)} (asset {summoner.ActiveId}");
                if (e != null && !string.IsNullOrEmpty(e.machineType)) sb.Append(", ").Append(MachineCatalog.SplitCamel(e.machineType));
                if (e != null && !string.IsNullOrEmpty(e.location)) sb.Append(", ").Append(e.location);
                sb.Append(").");
            }
            if (catalog.Count > 1)
                sb.Append("\n- Other machines this app knows: ").Append(string.Join(", ", catalog.Entries.Where(x => !string.Equals(x.machineId, summoner?.ActiveId, StringComparison.OrdinalIgnoreCase)).Select(x => x.Label))).Append('.');
            sb.Append("\nM1. 'switch to / I'm now at / load the <machine>' -> Machine_Switch. Scanning that machine's marker also switches. After switching, call Machine_GetComponents before naming parts.");
            sb.Append("\nM2. 'the model is off / doesn't line up / re-align / recalibrate' -> Machine_Align action=realign, then tell the worker what to do in one sentence (point at the marker, or the touch steps on a headset).");
            sb.Append("\nM3. 'no marker / just put it here / show it in front of me' -> Machine_Align action=place_here. 'lock it' / 'unlock it' -> action=lock / unlock.");
            sb.Append("\nM4. If Machine_Switch says a procedure is running, ask before switching; only then retry with force=true.");
            return sb.ToString();
        }

        /// <summary>Machine and part names for the speech recogniser (spoken form, e.g. "motor terminal box").</summary>
        private static string Vocabulary()
        {
            var words = new List<string>();
            foreach (var e in MachineSummoner.Catalog.Entries)
                if (!string.IsNullOrEmpty(e.displayName)) words.Add(e.displayName);

            var machine = MachineSummoner.Instance != null ? MachineSummoner.Instance.Active : null;
            var profile = machine != null ? machine.GetComponent<MachineProfile>() : null;
            if (profile != null)
            {
                try
                {
                    foreach (var v in Enum.GetNames(MachineDefinitions.GetComponentEnumType(profile.MachineType)))
                        words.Add(MachineCatalog.SplitCamel(v).ToLowerInvariant());
                }
                catch (Exception) { /* unknown type: no part vocabulary */ }
            }
            return string.Join(", ", words.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ specs

        private static IEnumerable<JObject> Specs()
        {
            yield return new JObject
            {
                ["type"] = "function",
                ["name"] = "Machine_ListKnown",
                ["description"] = "Lists the machines this app can show (id, name, type, location) and which one is active. Use when the worker asks which machines are available or names one you do not recognise.",
                ["parameters"] = new JObject { ["type"] = "object", ["properties"] = new JObject() }
            };
            yield return new JObject
            {
                ["type"] = "function",
                ["name"] = "Machine_Switch",
                ["description"] = "Loads another machine's 3D model and makes it the active machine (all Machine_* tools then act on it). Use when the worker says they moved to, or want, a different machine.",
                ["parameters"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["machine"] = new JObject { ["type"] = "string", ["description"] = "Machine id, name or alias, e.g. 'ATR-DEMO-PUMP-001' or 'water pump'." },
                        ["force"] = new JObject { ["type"] = "boolean", ["description"] = "Switch even though a procedure is running. Only after the worker confirmed." }
                    },
                    ["required"] = new JArray("machine")
                }
            };
            yield return new JObject
            {
                ["type"] = "function",
                ["name"] = "Machine_Align",
                ["description"] = "Fixes or reports how the 3D model sits on the real machine. realign = find the marker again (phone) or restart touch alignment (headset); place_here = put the model in front of the worker without a marker; lock / unlock; status.",
                ["parameters"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["action"] = new JObject { ["type"] = "string", ["enum"] = new JArray("status", "realign", "place_here", "lock", "unlock") }
                    },
                    ["required"] = new JArray("action")
                }
            };
        }
    }
}
