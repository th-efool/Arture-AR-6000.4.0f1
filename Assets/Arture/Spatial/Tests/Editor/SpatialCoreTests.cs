using System;
using NUnit.Framework;

namespace Arture.Spatial.Tests
{
    public sealed class SpatialCoreTests
    {
        // ------------------------------------------------------------ ledger

        [Test]
        public void ReplaceChannel_EvictsPrevious()
        {
            var l = new IndicatorLedger();
            var a = l.Add(SpatialChannels.Message, IndicatorKind.Text, 0, out _);
            var b = l.Add(SpatialChannels.Message, IndicatorKind.Text, 1, out var evicted);
            CollectionAssert.AreEqual(new[] { a.Id }, evicted);
            Assert.AreEqual(1, l.Entries.Count);
            Assert.AreEqual(b.Id, l.Entries[0].Id);
        }

        [Test]
        public void StackChannel_KeepsMaxAndDropsOldest()
        {
            var l = new IndicatorLedger();
            var a = l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, 0, out _);
            l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, 1, out _);
            l.Add(SpatialChannels.Guidance, IndicatorKind.Sign, 2, out _);
            l.Add(SpatialChannels.Guidance, IndicatorKind.Hand, 3, out var none);
            Assert.AreEqual(0, none.Count);
            l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, 4, out var evicted);
            CollectionAssert.AreEqual(new[] { a.Id }, evicted);
            Assert.AreEqual(4, l.Entries.Count);
        }

        [Test]
        public void Budget_EvictsLowestPriorityButNeverPinned()
        {
            var l = new IndicatorLedger();
            var pinned = l.Add(SpatialChannels.Procedure, IndicatorKind.Text, 0, out _);
            var low = l.Add("a", IndicatorKind.Text, 1, out _, priority: 10);
            l.Add("b", IndicatorKind.Text, 2, out _, priority: 50);
            l.Add("c", IndicatorKind.Text, 3, out _, priority: 50);
            l.Add("d", IndicatorKind.Text, 4, out var evicted, priority: 50);
            CollectionAssert.AreEqual(new[] { low.Id }, evicted);
            Assert.IsNotNull(l.Find(pinned.Id));
        }

        [Test]
        public void Budget_AllowsOverflowWhenOnlyMoreImportantRemain()
        {
            var l = new IndicatorLedger();
            l.Add(SpatialChannels.Procedure, IndicatorKind.Text, 0, out _);
            l.Add(SpatialChannels.Answer, IndicatorKind.Text, 0, out _);
            l.Add(SpatialChannels.Confirm, IndicatorKind.Confirm, 0, out _);
            l.Add("x", IndicatorKind.Text, 1, out var evicted, priority: 1);
            Assert.AreEqual(0, evicted.Count);
            Assert.AreEqual(4, l.Entries.Count);
        }

        [Test]
        public void Transient_ExpiresOnTick()
        {
            var l = new IndicatorLedger();
            var e = l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, 0, out _, seconds: 5);
            Assert.AreEqual(0, l.Tick(4.9).Count);
            CollectionAssert.AreEqual(new[] { e.Id }, l.Tick(5));
        }

        [Test]
        public void UntilSpeech_RespectsGrace()
        {
            var l = new IndicatorLedger();
            var e = l.Add(SpatialChannels.Message, IndicatorKind.Text, 10, out _);
            Assert.AreEqual(0, l.OnUserSpeech(10.1).Count);
            CollectionAssert.AreEqual(new[] { e.Id }, l.OnUserSpeech(10.5));
        }

        [Test]
        public void PinnedAndUntilDismissed_NeverExpire()
        {
            var l = new IndicatorLedger();
            l.Add(SpatialChannels.Procedure, IndicatorKind.Text, 0, out _);
            l.Add(SpatialChannels.Web, IndicatorKind.Web, 0, out _);
            Assert.AreEqual(0, l.Tick(1e9).Count);
            Assert.AreEqual(0, l.OnUserSpeech(1e9).Count);
            Assert.AreEqual(1, l.RemoveAll(false).Count);
        }

        [Test]
        public void Touch_RestartsTimer()
        {
            var l = new IndicatorLedger();
            var e = l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, 0, out _, seconds: 5);
            l.Touch(e.Id, 4, 5);
            Assert.AreEqual(0, l.Tick(8).Count);
            Assert.AreEqual(1, l.Tick(9).Count);
        }

        // ------------------------------------------------------------ parsing

        [TestCase("point_arrow", Tone.Direction)]
        [TestCase("WARNING", Tone.Warning)]
        [TestCase("danger", Tone.Alert)]
        public void ToneAliases(string raw, Tone expected)
        {
            Assert.IsTrue(SpatialParse.TryTone(raw, out var t));
            Assert.AreEqual(expected, t);
        }

        [TestCase("counter-clockwise", ArrowVariant.RotateCounterClockwise)]
        [TestCase("Rotate CW", ArrowVariant.RotateClockwise)]
        [TestCase("push", ArrowVariant.Push)]
        public void ArrowAliases(string raw, ArrowVariant expected)
        {
            Assert.IsTrue(SpatialParse.TryArrow(raw, out var v));
            Assert.AreEqual(expected, v);
        }

        [Test]
        public void SignsAndHands()
        {
            Assert.IsTrue(SpatialParse.TrySign("do not touch", out var s));
            Assert.AreEqual(SignVariant.NoTouch, s);
            Assert.IsTrue(SpatialParse.TryHand("pull lever", out var h));
            Assert.AreEqual(HandVariant.Pull, h);
            Assert.IsTrue(SpatialParse.NeedsAudioCue(SpatialParse.ToneOf(SignVariant.Stop)));
            Assert.IsFalse(SpatialParse.NeedsAudioCue(SpatialParse.ToneOf(SignVariant.Info)));
        }

        // ------------------------------------------------------------ marks (tags/links) and preferences

        [Test]
        public void MarksHaveTheirOwnBudget()
        {
            var l = new IndicatorLedger();
            for (int i = 0; i < 4; i++) l.Add(SpatialChannels.Guidance, IndicatorKind.Arrow, i, out _);
            for (int i = 0; i < 6; i++) l.Add(SpatialChannels.Marks, IndicatorKind.Tag, 10 + i, out var ev);
            l.Add(SpatialChannels.Marks, IndicatorKind.Link, 20, out var evicted);
            Assert.AreEqual(0, evicted.Count, "tags/links do not push arrows out, and 7 marks fit");
            Assert.AreEqual(11, l.Entries.Count);
        }

        [Test]
        public void AnswerTagsArePinnedAndStack()
        {
            var l = new IndicatorLedger();
            for (int i = 0; i < 5; i++) l.Add(SpatialChannels.AnswerTags, IndicatorKind.Tag, i, out _);
            Assert.AreEqual(5, l.Entries.Count);
            Assert.AreEqual(0, l.Tick(1e6).Count);
            Assert.AreEqual(0, l.OnUserSpeech(1e6).Count);
        }

        [TestCase("flow", LinkStyle.Flow)]
        [TestCase("two-way", LinkStyle.Both)]
        [TestCase("", LinkStyle.Arrow)]
        public void LinkStyles(string raw, LinkStyle expected) => Assert.AreEqual(expected, SpatialParse.LinkStyleOr(raw, LinkStyle.Arrow));

        [Test]
        public void PreferencesClampAndAcceptSpokenValues()
        {
            var p = new WorkerPreferences();
            Assert.IsTrue(p.TrySet("panel_scale", "bigger", out _));
            Assert.Greater(p.panelScale, 1f);
            Assert.IsTrue(p.TrySet("panel_scale", "5", out _));
            Assert.AreEqual(1.6f, p.panelScale, 1e-4);
            Assert.IsTrue(p.TrySet("size", "80%", out _));
            Assert.AreEqual(0.8f, p.panelScale, 1e-4);
            Assert.IsTrue(p.TrySet("response_style", "short", out _));
            Assert.AreEqual("brief", p.responseStyle);
            Assert.IsTrue(p.TrySet("density", "more", out _));
            Assert.AreEqual("rich", p.density);
            Assert.IsTrue(p.TrySet("media_speed", "1.5x", out _));
            Assert.AreEqual(1.5f, p.mediaSpeed, 1e-4);
            Assert.IsFalse(p.TrySet("density", "loud", out var err));
            Assert.IsNotEmpty(err);
            Assert.IsFalse(p.TrySet("colour", "red", out _));
        }

        [Test]
        public void PreferencesNormalizeRepairsBadFiles()
        {
            var p = new WorkerPreferences { panelScale = 9f, mediaSpeed = float.NaN, density = "??", responseStyle = null, panelSide = "up" };
            p.Normalize();
            Assert.AreEqual(1.6f, p.panelScale, 1e-4);
            Assert.AreEqual(1f, p.mediaSpeed, 1e-4);
            Assert.AreEqual("balanced", p.density);
            Assert.AreEqual("normal", p.responseStyle);
            Assert.AreEqual("auto", p.panelSide);
            StringAssert.Contains("TECHNICIAN PREFERENCES", p.ToPrompt("Asha"));
        }

        // ------------------------------------------------------------ web policy

        [TestCase("javascript:alert(1)")]
        [TestCase("file:///etc/passwd")]
        [TestCase("data:text/html,hi")]
        [TestCase("intent://scan/#Intent;end")]
        [TestCase("https://user:pw@example.com")]
        [TestCase("")]
        public void BlocksUnsafeUrls(string raw)
        {
            Assert.IsFalse(WebPolicy.TryNormalize(raw, out _, out var error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void AddsHttpsAndDecides()
        {
            var p = new WebPolicy();
            Assert.IsTrue(WebPolicy.TryNormalize("en.wikipedia.org/wiki/Centrifugal_pump", out var wiki, out _));
            Assert.AreEqual("https", wiki.Scheme);
            Assert.AreEqual(WebDecision.Allowed, p.Decide(wiki));
            Assert.IsTrue(WebPolicy.TryNormalize("https://example.com/manual.pdf", out var other, out _));
            Assert.AreEqual(WebDecision.NeedsConfirmation, p.Decide(other));
            Assert.IsFalse(p.IsAllowedHost("notyoutube.com"));
            Assert.IsTrue(p.IsAllowedHost("www.youtube.com"));
        }

        [TestCase("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=10", "dQw4w9WgXcQ")]
        [TestCase("https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
        [TestCase("https://youtube.com/shorts/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
        public void YouTubeIds(string raw, string expected)
        {
            Assert.IsTrue(WebPolicy.TryGetYouTubeId(new Uri(raw), out var id));
            Assert.AreEqual(expected, id);
        }

        [Test]
        public void SearchUrlsAreEncoded()
        {
            var p = new WebPolicy();
            StringAssert.EndsWith("pump%20seal%20%26%20gasket", p.BuildSearchUrl("pump seal & gasket"));
            StringAssert.Contains("search_query=impeller%20balancing", WebPolicy.BuildYouTubeSearchUrl("impeller balancing"));
        }
    }
}
