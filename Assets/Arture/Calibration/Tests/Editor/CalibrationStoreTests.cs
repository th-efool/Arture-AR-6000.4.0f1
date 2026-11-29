using System.IO;
using NUnit.Framework;

namespace Arture.Calibration.Tests
{
    public sealed class CalibrationStoreTests
    {
        private string _dir;
        private string Path_ => System.IO.Path.Combine(_dir, "machine_calibration.json");

        private const string Defaults =
            "{ \"schemaVersion\": 1, \"machines\": [ { \"machineId\": \"PUMP-1\", \"posX\": 0.1, \"posY\": 0.25, \"posZ\": -0.4, \"rotY\": 90, \"scale\": 1.02, \"markerWidthMeters\": 0.18 } ] }";

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arture-cal-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void UnknownMachineIsIdentityAtTheMarker()
        {
            var store = new CalibrationStore(Path_, Defaults);
            var c = store.Get("OTHER");
            Assert.IsTrue(c.IsIdentity);
            Assert.AreEqual("OTHER", c.machineId);
        }

        [Test]
        public void ShippedDefaultsAreReadCaseInsensitively()
        {
            var store = new CalibrationStore(Path_, Defaults);
            var c = store.Get("pump-1");
            Assert.AreEqual(0.25f, c.posY, 1e-6);
            Assert.AreEqual(90f, c.rotY, 1e-6);
            Assert.AreEqual(1.02f, c.scale, 1e-6);
            Assert.AreEqual(0.18f, c.markerWidthMeters, 1e-6);
            Assert.IsTrue(store.HasDefault("PUMP-1"));
            Assert.IsFalse(store.HasOverride("PUMP-1"));
        }

        [Test]
        public void SavedOverrideWinsAndSurvivesARestart()
        {
            var store = new CalibrationStore(Path_, Defaults);
            var c = store.Get("PUMP-1");
            c.posX = 0.5f; c.rotZ = 3f;
            store.SaveOverride(c);

            var reopened = new CalibrationStore(Path_, Defaults);
            Assert.IsTrue(reopened.HasOverride("PUMP-1"));
            Assert.AreEqual(0.5f, reopened.Get("PUMP-1").posX, 1e-6);
            Assert.AreEqual(3f, reopened.Get("PUMP-1").rotZ, 1e-6);
            Assert.AreEqual(0.25f, reopened.Get("PUMP-1").posY, 1e-6, "untouched fields keep their value");
        }

        [Test]
        public void ClearingTheOverrideGoesBackToTheShippedDefault()
        {
            var store = new CalibrationStore(Path_, Defaults);
            var c = store.Get("PUMP-1"); c.posX = 9f; store.SaveOverride(c);
            Assert.IsTrue(store.ClearOverride("PUMP-1"));
            Assert.AreEqual(0.1f, store.Get("PUMP-1").posX, 1e-6);
            Assert.IsFalse(new CalibrationStore(Path_, Defaults).HasOverride("PUMP-1"));
        }

        [Test]
        public void CorruptFilesNeverBreakLoading()
        {
            File.WriteAllText(Path_, "{ this is not json");
            var store = new CalibrationStore(Path_, "also not json");
            Assert.IsTrue(store.Get("X").IsIdentity);
        }

        [Test]
        public void NormalizeRepairsHandEditedValues()
        {
            var c = new MachineCalibration { machineId = "A", posX = float.NaN, scale = 500f, markerWidthMeters = 0f, rotY = float.PositiveInfinity };
            c.Normalize();
            Assert.AreEqual(0f, c.posX);
            Assert.AreEqual(20f, c.scale);
            Assert.AreEqual(0.02f, c.markerWidthMeters, 1e-6);
            Assert.AreEqual(0f, c.rotY);
        }

        [Test]
        public void ExportIsTheShippedFormat()
        {
            var store = new CalibrationStore(Path_, "");
            var c = new MachineCalibration { machineId = "PUMP-1", posZ = -0.3f, scale = 1.1f };
            string json = store.ExportJson(c);
            StringAssert.Contains("\"machineId\": \"PUMP-1\"", json);
            // Round trip: what we export can be used as the defaults file.
            var roundTrip = new CalibrationStore(Path_ + ".x", json).Get("PUMP-1");
            Assert.AreEqual(-0.3f, roundTrip.posZ, 1e-6);
            Assert.AreEqual(1.1f, roundTrip.scale, 1e-6);
        }
    }
}
