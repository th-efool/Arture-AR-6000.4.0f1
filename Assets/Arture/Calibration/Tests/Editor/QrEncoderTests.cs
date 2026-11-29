using System;
using System.Text;
using NUnit.Framework;

namespace Arture.Calibration.Tests
{
    public sealed class QrEncoderTests
    {
        [Test]
        public void FormatBitsMatchTheStandardForLevelLMask0()
        {
            // ISO/IEC 18004 table: level L, mask 000 -> 111011111000100
            Assert.AreEqual(0b111011111000100, QrEncoder.FormatBits(0));
        }

        [Test]
        public void FormatBitsAreAValidBchCodeword()
        {
            for (int mask = 0; mask < 8; mask++)
            {
                int word = QrEncoder.FormatBits(mask) ^ 0x5412;      // remove the fixed mask
                int rem = word;                                       // codeword must be divisible by the generator 0x537
                for (int bit = 14; bit >= 10; bit--) if (((rem >> bit) & 1) != 0) rem ^= 0x537 << (bit - 10);
                Assert.AreEqual(0, rem, "mask " + mask);
            }
        }

        [Test]
        public void ReedSolomonCodewordsHaveZeroSyndromes()
        {
            for (int version = 1; version <= 5; version++)
            {
                var bytes = Encoding.UTF8.GetBytes("arture:marker:V" + version);
                byte[] all = QrEncoder.BuildCodewords(bytes, version);
                int ecLen = new[] { 0, 7, 10, 15, 20, 26 }[version];
                // c(x) evaluated at alpha^0 .. alpha^(ec-1) must be zero for a valid codeword.
                int alpha = 1;
                for (int s = 0; s < ecLen; s++)
                {
                    int acc = 0;
                    foreach (byte c in all) acc = QrEncoder.Multiply(acc, alpha) ^ c;
                    Assert.AreEqual(0, acc, $"version {version}, syndrome {s}");
                    alpha = QrEncoder.Multiply(alpha, 2);
                }
            }
        }

        [Test]
        public void MarkerPayloadFitsAndHasFinderTimingAndDarkModule()
        {
            var m = QrEncoder.Encode("arture:marker:ATR-DEMO-PUMP-001");
            int n = m.GetLength(0);
            Assert.AreEqual(n, m.GetLength(1));
            Assert.AreEqual(25, n, "31 bytes fit version 2-L (32 byte capacity)");
            // Finder: dark outer ring, light ring, dark 3x3 core, at all three corners.
            foreach (var (cx, cy) in new[] { (3, 3), (n - 4, 3), (3, n - 4) })
            {
                Assert.IsTrue(m[cy, cx], "core");
                Assert.IsTrue(m[cy - 3, cx - 3], "outer ring corner");
                Assert.IsFalse(m[cy - 2, cx - 2], "light ring");
            }
            for (int i = 8; i < n - 8; i++) Assert.AreEqual(i % 2 == 0, m[6, i], "timing row at " + i);
            Assert.IsTrue(m[n - 8, 8], "dark module");
        }

        [Test]
        public void EverySupportedSizeEncodesAndOverflowThrows()
        {
            foreach (int len in new[] { 1, 17, 32, 53, 78, 106 })
                Assert.DoesNotThrow(() => QrEncoder.Encode(new string('A', len)), "len " + len);
            Assert.Throws<ArgumentException>(() => QrEncoder.Encode(new string('A', QrEncoder.MaxBytes + 1)));
        }
    }
}
