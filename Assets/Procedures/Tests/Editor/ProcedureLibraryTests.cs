using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Arture.Procedures.Tests
{
    /// <summary>Guards the GET /api/device/procedures contract and the offline library cache.</summary>
    public sealed class ProcedureLibraryTests
    {
        private string _dir;
        private string Path_ => Path.Combine(_dir, "procedure_library.json");

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "arture-lib-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }
        [TearDown] public void TearDown() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

        private static JObject Row(string key, int order, string updatedAt, string archivedAt = null, string title = null, int revision = 1)
        {
            return new JObject
            {
                ["procedureKey"] = key,
                ["revision"] = revision,
                ["order"] = order,
                ["category"] = "Safety",
                ["summary"] = "Summary of " + key,
                ["tools"] = new JArray("Lock and tag"),
                ["updatedAt"] = updatedAt,
                ["archivedAt"] = archivedAt,
                ["plan"] = new JObject
                {
                    ["planId"] = key,
                    ["title"] = title ?? "Procedure " + key,
                    ["machineName"] = "Centrifugal Water Pump",
                    ["assetCode"] = "ATR-DEMO-PUMP-001",
                    ["knowledgeSource"] = "Arture standard procedure library",
                    ["estimatedMinutesMin"] = 10,
                    ["estimatedMinutesMax"] = 15,
                    ["difficulty"] = "Beginner",
                    ["steps"] = new JArray(
                        new JObject { ["id"] = "s1", ["title"] = "Stop the motor", ["instruction"] = "Stop the pump.", ["component"] = "ElectricMotor", ["visual"] = "warning" },
                        new JObject { ["id"] = "s2", ["title"] = "Lock out supply", ["instruction"] = "Fit your lock.", ["component"] = "FluxCapacitor", ["visual"] = "alert", ["caution"] = "Never rely on the stop button." })
                }
            };
        }

        private static string Body(params JObject[] rows) => new JObject { ["procedures"] = new JArray(rows) }.ToString();

        [Test]
        public void FullPull_ReplacesCache_SortsByOrder_AndSetsCursorToNewestUpdate()
        {
            var lib = new ProcedureLibrary(Path_);
            Assert.IsTrue(lib.NeedsFullPull("ATR-DEMO-PUMP-001"));
            int changes = lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("b", 20, "2026-11-28T10:00:00.000Z"), Row("a", 10, "2026-11-28T12:30:00.500Z")), false);

            Assert.AreEqual(2, changes);
            CollectionAssert.AreEqual(new[] { "a", "b" }, lib.Procedures.Select(p => p.procedureKey).ToArray());
            Assert.AreEqual("2026-11-28T12:30:00.500Z", lib.Cursor);
            Assert.IsFalse(lib.NeedsFullPull("atr-demo-pump-001"), "asset match is case-insensitive");
            Assert.IsTrue(lib.NeedsFullPull("ATR-OTHER-1"), "a different asset needs a full pull");
        }

        [Test]
        public void IncrementalPull_UpsertsByKey_DropsArchived_AndKeepsOthers()
        {
            var lib = new ProcedureLibrary(Path_);
            lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("a", 10, "2026-11-28T10:00:00.000Z"), Row("b", 20, "2026-11-28T10:00:00.000Z")), false);

            int changes = lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(
                Row("a", 10, "2026-11-29T09:00:00.000Z", title: "Edited A", revision: 2),
                Row("b", 20, "2026-11-29T09:00:00.000Z", archivedAt: "2026-11-29T09:00:00.000Z"),
                Row("c", 5, "2026-11-29T09:00:00.000Z")), true);

            Assert.AreEqual(3, changes);
            CollectionAssert.AreEqual(new[] { "c", "a" }, lib.Procedures.Select(p => p.procedureKey).ToArray());
            Assert.AreEqual("Edited A", lib.Find("a").Title);
            Assert.IsNull(lib.Find("b"));

            Assert.AreEqual(0, lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("c", 5, "2026-11-29T09:00:00.000Z")), true), "re-sent rows are not changes");
            Assert.AreEqual(0, lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(), true), "an empty incremental pull changes nothing");
            Assert.AreEqual(2, lib.Procedures.Count);
        }

        [Test]
        public void Cache_SurvivesRestart_AndCorruptFileStartsEmpty()
        {
            var lib = new ProcedureLibrary(Path_);
            lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("a", 10, "2026-11-28T10:00:00.000Z")), false);
            lib.Save();

            var reloaded = new ProcedureLibrary(Path_);
            reloaded.Load();
            Assert.AreEqual("ATR-DEMO-PUMP-001", reloaded.AssetCode);
            Assert.AreEqual(lib.Cursor, reloaded.Cursor);
            Assert.AreEqual(2, reloaded.Find("a").StepCount);

            File.WriteAllText(Path_, "{ not json");
            var corrupt = new ProcedureLibrary(Path_);
            corrupt.Load();
            Assert.AreEqual(0, corrupt.Procedures.Count);
            Assert.IsTrue(corrupt.NeedsFullPull("ATR-DEMO-PUMP-001"));
        }

        [Test]
        public void Find_MatchesKeyThenTitleThenPartialTitle()
        {
            var lib = new ProcedureLibrary(Path_);
            lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(
                Row("pump-lockout-isolation", 10, "2026-11-28T10:00:00.000Z", title: "Lockout, tagout and isolate the pump"),
                Row("pump-daily-round", 30, "2026-11-28T10:00:00.000Z", title: "Daily operating check")), false);

            Assert.AreEqual("pump-daily-round", lib.Find("PUMP-DAILY-ROUND").procedureKey);
            Assert.AreEqual("pump-daily-round", lib.Find("daily operating check").procedureKey);
            Assert.AreEqual("pump-lockout-isolation", lib.Find("lockout").procedureKey);
            Assert.IsNull(lib.Find("impeller"));
            Assert.IsNull(lib.Find(" "));
        }

        [Test]
        public void TryBuildPlan_UsesParserRules_KeepsKeyAsPlanId_AndDropsUnknownComponents()
        {
            var lib = new ProcedureLibrary(Path_);
            lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("pump-lockout-isolation", 10, "2026-11-28T10:00:00.000Z")), false);
            var stored = lib.Find("pump-lockout-isolation");

            Assert.IsTrue(ProcedureLibrary.TryBuildPlan(stored, n => n == "ElectricMotor" ? n : null, out var plan, out var error, out var warnings), error);
            Assert.AreEqual("pump-lockout-isolation", plan.planId);
            Assert.AreEqual("ATR-DEMO-PUMP-001", plan.assetCode);
            Assert.AreEqual("Arture standard procedure library", plan.knowledgeSource);
            Assert.AreEqual(2, plan.steps.Count);
            Assert.AreEqual("ElectricMotor", plan.steps[0].component);
            Assert.AreEqual(StepVisual.Warning, plan.steps[0].visual);
            Assert.IsNull(plan.steps[1].component, "a component the machine does not have is dropped");
            Assert.AreEqual(StepVisual.Alert, plan.steps[1].visual);
            Assert.AreEqual(1, warnings.Count);
            Assert.AreEqual(10, plan.estimatedMinutesMin);

            // The plan is a fresh copy: editing it must not change the cached library entry.
            plan.steps[0].title = "changed";
            Assert.AreEqual("Stop the motor", lib.Find("pump-lockout-isolation").plan["steps"][0].Value<string>("title"));
        }

        [Test]
        public void PromptList_IsEmptyWithoutProcedures_AndListsKeysOtherwise()
        {
            var lib = new ProcedureLibrary(Path_);
            Assert.AreEqual(string.Empty, lib.BuildPromptList());
            lib.ApplyResponse("ATR-DEMO-PUMP-001", Body(Row("pump-daily-round", 30, "2026-11-28T10:00:00.000Z", title: "Daily operating check")), false);
            StringAssert.Contains("pump-daily-round: Daily operating check (2 steps, 10-15 min, Safety)", lib.BuildPromptList());
        }
    }
}
