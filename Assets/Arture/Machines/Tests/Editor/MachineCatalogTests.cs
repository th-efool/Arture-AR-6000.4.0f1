using NUnit.Framework;

namespace Arture.Machines.Tests
{
    public sealed class MachineCatalogTests
    {
        private const string Json = @"{
  ""schemaVersion"": 1,
  ""defaultMachineId"": ""ATR-DEMO-PUMP-001"",
  ""machines"": [
    { ""machineId"": ""ATR-DEMO-PUMP-001"", ""displayName"": ""Demo water pump"", ""machineType"": ""CentrifugalWaterPump"",
      ""prefab"": ""Machines/WaterPump"", ""authoredScale"": 3, ""aliases"": [""PUMP-7"", ""old tag 4411""] },
    { ""machineId"": ""ATR-CNC-002"", ""displayName"": ""Lathe two"", ""machineType"": ""CNC"", ""location"": ""Bay 3"" },
    { ""machineId"": """", ""displayName"": ""no id: dropped"" }
  ]
}";

        [Test]
        public void ParsesEntriesAndDropsInvalid()
        {
            var c = MachineCatalog.Parse(Json);
            Assert.AreEqual(2, c.Count);
            Assert.AreEqual("ATR-DEMO-PUMP-001", c.DefaultMachineId);
            Assert.AreEqual(3f, c.Get("atr-demo-pump-001").authoredScale);
            Assert.AreEqual(0.20f, c.Get("ATR-CNC-002").markerWidthMeters, 1e-6f); // default filled in
            Assert.IsFalse(c.Get("ATR-CNC-002").HasPrefab);
        }

        [Test]
        public void BrokenJsonGivesEmptyCatalog()
        {
            Assert.AreEqual(0, MachineCatalog.Parse("{ not json").Count);
            Assert.AreEqual(0, MachineCatalog.Parse("").Count);
        }

        [TestCase("ATR-DEMO-PUMP-001")]
        [TestCase("arture:marker:ATR-DEMO-PUMP-001")]
        [TestCase("ARTURE:MARKER: atr-demo-pump-001 ")]
        [TestCase("arture://machine/ATR-DEMO-PUMP-001/")]
        [TestCase("https://plant.example/m?site=2&asset=ATR-DEMO-PUMP-001")]
        [TestCase("https://plant.example/m?assetCode=ATR-DEMO-PUMP-001#x")]
        [TestCase("PUMP-7")]
        public void ResolvesMarkerPayloads(string payload)
        {
            var c = MachineCatalog.Parse(Json);
            Assert.IsTrue(c.TryResolve(payload, out var e), payload);
            Assert.AreEqual("ATR-DEMO-PUMP-001", e.machineId);
        }

        [Test]
        public void UnknownPayloadDoesNotResolve()
        {
            var c = MachineCatalog.Parse(Json);
            Assert.IsFalse(c.TryResolve("arture:marker:NOPE", out _));
            Assert.IsFalse(c.TryResolve("https://plant.example/m?foo=bar", out _));
            Assert.IsFalse(c.TryResolve("  ", out _));
        }

        [Test]
        public void MarkerPayloadRoundTrips()
        {
            Assert.AreEqual("ATR-CNC-002", MachineCatalog.ExtractMachineId(MachineCatalog.MarkerPayload("ATR-CNC-002")));
        }

        [TestCase("switch to the pump", "ATR-DEMO-PUMP-001")]
        [TestCase("the water pump", "ATR-DEMO-PUMP-001")]
        [TestCase("lathe two", "ATR-CNC-002")]
        [TestCase("the CNC in bay 3", "ATR-CNC-002")]
        [TestCase("atr-cnc-002", "ATR-CNC-002")]
        public void FindsBySpokenName(string query, string expected)
        {
            var c = MachineCatalog.Parse(Json);
            var e = c.FindByName(query);
            Assert.IsNotNull(e, query);
            Assert.AreEqual(expected, e.machineId);
        }

        [Test]
        public void AmbiguousOrUnknownNameGivesNull()
        {
            var c = MachineCatalog.Parse(Json);
            Assert.IsNull(c.FindByName("the compressor"));
            Assert.IsNull(c.FindByName("the machine"));
        }

        [Test]
        public void AliasNeverShadowsAnId()
        {
            var c = MachineCatalog.Parse(Json);
            c.Add(new MachineCatalogEntry { machineId = "X1", aliases = { "ATR-CNC-002" } });
            Assert.AreEqual("ATR-CNC-002", c.Get("ATR-CNC-002").machineId);
        }

        [Test]
        public void SplitCamelReadsLikeWords()
        {
            Assert.AreEqual("Centrifugal Water Pump", MachineCatalog.SplitCamel("CentrifugalWaterPump"));
            Assert.AreEqual("CNC", MachineCatalog.SplitCamel("CNC"));
            Assert.AreEqual("Motor Terminal Box", MachineCatalog.SplitCamel("MotorTerminalBox"));
        }

        [Test]
        public void SerializesAndParsesBack()
        {
            var c = MachineCatalog.Parse(Json);
            var again = MachineCatalog.Parse(c.ToJson());
            Assert.AreEqual(c.Count, again.Count);
            Assert.AreEqual("Machines/WaterPump", again.Get("PUMP-7").prefab);
        }
    }
}
