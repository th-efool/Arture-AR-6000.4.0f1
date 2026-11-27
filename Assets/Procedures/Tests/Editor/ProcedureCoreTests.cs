using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Arture.Procedures.Tests
{
    public sealed class ProcedureCoreTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 27, 9, 0, 0, DateTimeKind.Utc);

        private static ProcedurePlan Plan(int steps)
        {
            var p = new ProcedurePlan { planId = "p", title = "Replace spindle", estimatedMinutesMin = 75, estimatedMinutesMax = 120 };
            for (int i = 0; i < steps; i++) p.steps.Add(new ProcedureStepDef { id = "s" + (i + 1), title = "Step " + (i + 1), instruction = "Do " + (i + 1) });
            return p;
        }

        private static ProcedureSession Running(int steps, List<ProcedureChange> log = null)
        {
            var s = new ProcedureSession();
            if (log != null) s.Changed += log.Add;
            Assert.IsTrue(s.Propose(Plan(steps), new OperatorInfo { name = "Asha Mehta" }, true, T0, CommandOrigin.Voice).Ok);
            Assert.IsTrue(s.Start(T0, CommandOrigin.Ui).Ok);
            return s;
        }

        [Test]
        public void Propose_IsRejectedWhileAnotherProcedureIsActive()
        {
            var s = new ProcedureSession();
            Assert.IsTrue(s.Propose(Plan(3), null, true, T0, CommandOrigin.Voice).Ok);
            var second = s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice);
            Assert.IsFalse(second.Ok);
            Assert.AreEqual("procedure_active", second.Code);
            Assert.AreEqual(3, s.Run.StepCount, "the open card is never replaced");

            s.Start(T0, CommandOrigin.Ui);
            Assert.AreEqual("procedure_active", s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void Start_ActivatesFirstStep_AndRejectsDoubleStart()
        {
            var s = Running(3);
            Assert.AreEqual(ProcedureState.Running, s.State);
            Assert.AreEqual(0, s.Run.currentStep);
            Assert.AreEqual(StepStatus.Active, s.Run.steps[0].status);
            Assert.AreEqual("already_running", s.Start(T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void CompleteCurrent_WithStaleExpectedStep_IsANoOp()
        {
            var s = Running(4);
            Assert.IsTrue(s.CompleteCurrent(0, null, "m1", T0, CommandOrigin.Ui).Ok); // tap
            var dup = s.CompleteCurrent(0, null, null, T0, CommandOrigin.Voice);       // voice said "next" for the same step
            Assert.IsFalse(dup.Ok);
            Assert.AreEqual("step_mismatch", dup.Code);
            Assert.AreEqual(1, s.Run.currentStep, "advanced exactly once");
            CollectionAssert.AreEqual(new[] { "m1" }, s.Run.steps[0].mediaIds);
        }

        [Test]
        public void CompletingLastStep_FinishesWithoutWrappingBackToSkippedSteps()
        {
            var log = new List<ProcedureChange>();
            var s = Running(4, log);
            s.GoTo(2, T0, CommandOrigin.Ui);                       // skip steps 1-2
            Assert.AreEqual(StepStatus.Skipped, s.Run.steps[0].status);
            Assert.AreEqual(StepStatus.Skipped, s.Run.steps[1].status);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui); // step 3 -> 4
            var r = s.CompleteCurrent(-1, "torqued", null, T0, CommandOrigin.Ui);
            Assert.AreEqual("completed", r.Code);
            Assert.AreEqual(ProcedureState.Summary, s.State);
            Assert.AreEqual(ProcedureOutcome.Completed, s.Run.outcome);
            Assert.AreEqual(2, s.Run.CountSteps(StepStatus.Done));
            Assert.AreEqual(2, s.Run.CountSteps(StepStatus.Skipped));
            Assert.AreEqual(ProcedureChangeKind.Finished, log[log.Count - 1].Kind);
        }

        [Test]
        public void GoBack_ResetsLeftStepToPending_AndCompletingRevisitedStepContinuesForward()
        {
            var s = Running(4);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui); // 1 done, now 2
            s.GoTo(0, T0, CommandOrigin.Voice);                      // back to 1
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[1].status);
            Assert.AreEqual(StepStatus.Active, s.Run.steps[0].status);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui);
            Assert.AreEqual(1, s.Run.currentStep, "continues at the first unfinished step after the revisited one");
        }

        [Test]
        public void GoTo_OutOfRange_AndSameStep()
        {
            var s = Running(3);
            Assert.AreEqual("out_of_range", s.GoTo(5, T0, CommandOrigin.Voice).Code);
            Assert.AreEqual("unchanged", s.GoTo(0, T0, CommandOrigin.Voice).Code);
        }

        [Test]
        public void Cancel_FromRunning_ShowsSummary_AndKeepsUntouchedStepsPending()
        {
            var s = Running(4);
            s.CompleteCurrent(-1, null, null, T0, CommandOrigin.Ui);
            var r = s.Cancel("shift ended", T0, CommandOrigin.Ui);
            Assert.AreEqual("cancelled", r.Code);
            Assert.AreEqual(ProcedureState.Summary, s.State);
            Assert.AreEqual(ProcedureOutcome.Cancelled, s.Run.outcome);
            Assert.AreEqual(StepStatus.Done, s.Run.steps[0].status);
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[1].status);
            Assert.AreEqual(StepStatus.Pending, s.Run.steps[3].status);
            Assert.IsTrue(s.CloseSummary(T0, CommandOrigin.Ui).Ok);
            Assert.AreEqual(ProcedureState.Idle, s.State);
        }

        [Test]
        public void Cancel_FromProposed_DismissesWithoutSummary()
        {
            var s = new ProcedureSession();
            s.Propose(Plan(3), null, true, T0, CommandOrigin.Voice);
            Assert.AreEqual("dismissed", s.Cancel(null, T0, CommandOrigin.Ui).Code);
            Assert.AreEqual(ProcedureState.Idle, s.State);
            Assert.IsTrue(s.Propose(Plan(2), null, true, T0, CommandOrigin.Voice).Ok, "a new procedure can be proposed after dismissing");
        }

        [Test]
        public void SettingsAndNotes()
        {
            var s = Running(2);
            Assert.AreEqual("unchanged", s.SetScreenshotLogging(true, T0, CommandOrigin.Ui).Code);
            Assert.IsTrue(s.SetScreenshotLogging(false, T0, CommandOrigin.Ui).Ok);
            Assert.IsFalse(s.Run.screenshotLogging);
            Assert.AreEqual("invalid_title", s.SetTitle("   ", T0, CommandOrigin.Ui).Code);
            Assert.IsTrue(s.SetTitle("Replace spindle (unit B)", T0, CommandOrigin.Ui).Ok);
            Assert.IsTrue(s.AddNote("Clamp bolt was loose", T0, CommandOrigin.Voice).Ok);
            Assert.AreEqual(1, s.Run.CountNotes());
        }

        [Test]
        public void Transcript_IsCappedAndTaggedWithStep()
        {
            var s = Running(2);
            for (int i = 0; i < ProcedureSession.MaxTranscriptLines + 25; i++) s.AddTranscript("user", "line " + i, T0);
            Assert.AreEqual(ProcedureSession.MaxTranscriptLines, s.Run.transcript.Count);
            Assert.AreEqual(0, s.Run.transcript[0].stepIndex);
        }

        [Test]
        public void Store_RoundTrips_ResumesRecentRun_AndAbandonsOldOnes()
        {
            string root = Path.Combine(Path.GetTempPath(), "arture-proc-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ProcedureRunStore(root);
                var s = Running(3);
                s.CompleteCurrent(-1, "ok", null, T0, CommandOrigin.Ui);
                store.Save(s.Run);
                store.SaveMedia(s.Run.runId, "a.jpg", new byte[] { 1, 2, 3 });

                var old = Running(2).Run;
                old.updatedAtUtc = T0 - TimeSpan.FromDays(3);
                store.Save(old);

                var resumable = store.FindResumable(T0 + TimeSpan.FromMinutes(5));
                Assert.IsNotNull(resumable);
                Assert.AreEqual(s.Run.runId, resumable.runId);
                Assert.AreEqual(1, resumable.currentStep);
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, store.ReadMedia(s.Run.runId, "a.jpg"));

                var abandoned = store.Load(old.runId);
                Assert.AreEqual(ProcedureOutcome.Abandoned, abandoned.outcome);
                Assert.IsTrue(store.PendingUploads().Exists(r => r.runId == old.runId), "abandoned runs still upload");

                var resumed = new ProcedureSession();
                Assert.IsTrue(resumed.OfferResume(resumable, T0).Ok);
                Assert.IsTrue(resumed.Run.resumable);
                Assert.AreEqual("resumed", resumed.Start(T0, CommandOrigin.Ui).Code);
                Assert.AreEqual(1, resumed.Run.currentStep, "resume continues where it stopped");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public void Parser_ClampsAndValidatesModelInput()
        {
            var args = JObject.Parse(@"{
              'title': 'Replace the spindle',
              'difficulty': 'expert',
              'estimated_minutes_min': '20',
              'steps': [
                { 'title': 'Power off', 'instruction': 'Isolate the machine', 'visual': 'ALERT' },
                { 'instruction': 'Loosen clamp', 'component': 'impeller' },
                { 'title': 'Unknown part', 'instruction': 'x', 'component': 'FluxCapacitor', 'direction': 'sideways' },
                'garbage',
                {}
              ]}");
            bool ok = ProcedurePlanParser.TryParse(args, n => n.Equals("impeller", StringComparison.OrdinalIgnoreCase) ? "Impeller" : null,
                out var plan, out var error, out var warnings);
            Assert.IsTrue(ok, error);
            Assert.AreEqual(3, plan.steps.Count);
            Assert.AreEqual(StepVisual.Alert, plan.steps[0].visual);
            Assert.AreEqual("Loosen clamp", plan.steps[1].title, "missing title falls back to instruction");
            Assert.AreEqual("Impeller", plan.steps[1].component);
            Assert.IsNull(plan.steps[2].component);
            Assert.IsNull(plan.steps[2].direction);
            Assert.AreEqual("Intermediate", plan.difficulty);
            Assert.AreEqual(20, plan.estimatedMinutesMin);
            Assert.GreaterOrEqual(plan.estimatedMinutesMax, plan.estimatedMinutesMin);
            Assert.GreaterOrEqual(warnings.Count, 3);

            Assert.IsFalse(ProcedurePlanParser.TryParse(JObject.Parse("{'title':'x','steps':[]}"), null, out _, out _, out _));
            Assert.IsFalse(ProcedurePlanParser.TryParse(JObject.Parse("{'steps':[{'title':'a'}]}"), null, out _, out _, out _));
        }
    }
}
