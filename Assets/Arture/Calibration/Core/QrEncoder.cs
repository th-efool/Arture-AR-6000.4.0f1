using System;
using System.Text;

namespace Arture.Calibration
{
    /// <summary>
    /// Minimal QR Code encoder: byte mode, error correction level L, versions 1-5 (up to 106 bytes), mask 0.
    /// Enough for short machine labels ("arture:marker:ATR-DEMO-PUMP-001"). Written for the marker generator so the project needs
    /// no third-party QR library. Follows ISO/IEC 18004 (the same layout as widely used reference encoders).
    /// </summary>
    public static class QrEncoder
    {
        // Versions 1..5, level L, single block each.
        private static readonly int[] DataCodewords = { 0, 19, 34, 55, 80, 108 };
        private static readonly int[] EcCodewords = { 0, 7, 10, 15, 20, 26 };

        public const int MaxBytes = 106;

        /// <summary>Dark = true. Row 0 is the top row. Throws when the text does not fit.</summary>
        public static bool[,] Encode(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            int version = 0;
            for (int v = 1; v <= 5; v++)
                if (4 + 8 + 8 * bytes.Length <= 8 * DataCodewords[v]) { version = v; break; }
            if (version == 0) throw new ArgumentException($"Text is too long for this encoder ({bytes.Length} bytes, max {MaxBytes}).");

            byte[] codewords = BuildCodewords(bytes, version);
            int size = 17 + 4 * version;
            var modules = new bool[size, size];
            var isFunction = new bool[size, size];
            DrawFunctionPatterns(modules, isFunction, size, version);
            PlaceData(modules, isFunction, size, codewords);
            ApplyMask0(modules, isFunction, size);
            DrawFormat(modules, isFunction, size);
            return modules;
        }

        /// <summary>The data + error-correction codewords for <paramref name="bytes"/> at <paramref name="version"/> (exposed for tests).</summary>
        public static byte[] BuildCodewords(byte[] bytes, int version)
        {
            int dataCap = DataCodewords[version];
            var bits = new System.Collections.Generic.List<bool>();
            Append(bits, 0b0100, 4);              // byte mode
            Append(bits, bytes.Length, 8);        // character count (8 bits for versions 1-9)
            foreach (byte b in bytes) Append(bits, b, 8);
            int capacityBits = dataCap * 8;
            Append(bits, 0, Math.Min(4, capacityBits - bits.Count)); // terminator
            while (bits.Count % 8 != 0) bits.Add(false);
            var data = new byte[dataCap];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i >> 3] |= (byte)(0x80 >> (i & 7));
            for (int i = bits.Count / 8, pad = 0; i < dataCap; i++, pad++) data[i] = (byte)(pad % 2 == 0 ? 0xEC : 0x11);

            byte[] ec = ReedSolomonRemainder(data, EcCodewords[version]);
            var all = new byte[dataCap + ec.Length];
            Array.Copy(data, all, dataCap);
            Array.Copy(ec, 0, all, dataCap, ec.Length);
            return all;
        }

        private static void Append(System.Collections.Generic.List<bool> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
        }

        // ------------------------------------------------------------------ Reed-Solomon over GF(256), polynomial 0x11D

        public static int Multiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z;
        }

        public static byte[] ReedSolomonDivisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = (byte)Multiply(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = Multiply(root, 0x02);
            }
            return result;
        }

        public static byte[] ReedSolomonRemainder(byte[] data, int degree)
        {
            byte[] divisor = ReedSolomonDivisor(degree);
            var result = new byte[degree];
            foreach (byte b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, degree - 1);
                result[degree - 1] = 0;
                for (int i = 0; i < degree; i++) result[i] ^= (byte)Multiply(divisor[i], factor);
            }
            return result;
        }

        // ------------------------------------------------------------------ matrix

        private static void SetFunction(bool[,] m, bool[,] f, int x, int y, bool dark)
        {
            if (x < 0 || y < 0 || x >= m.GetLength(1) || y >= m.GetLength(0)) return;
            m[y, x] = dark;
            f[y, x] = true;
        }

        private static void DrawFunctionPatterns(bool[,] m, bool[,] f, int size, int version)
        {
            for (int i = 0; i < size; i++)
            {
                SetFunction(m, f, 6, i, i % 2 == 0); // timing
                SetFunction(m, f, i, 6, i % 2 == 0);
            }
            DrawFinder(m, f, 3, 3);
            DrawFinder(m, f, size - 4, 3);
            DrawFinder(m, f, 3, size - 4);
            if (version >= 2)
            {
                int c = size - 7; // the only alignment pattern that does not overlap a finder in versions 2-5
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    SetFunction(m, f, c + dx, c + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
            DrawFormat(m, f, size); // reserve the format areas (real bits are written after masking)
        }

        private static void DrawFinder(bool[,] m, bool[,] f, int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
            {
                int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunction(m, f, cx + dx, cy + dy, dist != 2 && dist != 4);
            }
        }

        /// <summary>The 15 format bits for error correction level L and the given mask (0-7), after BCH and the fixed mask.</summary>
        public static int FormatBits(int mask)
        {
            int data = (1 << 3) | mask; // level L = 01
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            return ((data << 10) | rem) ^ 0x5412;
        }

        private static bool Bit(int value, int i) => ((value >> i) & 1) != 0;

        private static void DrawFormat(bool[,] m, bool[,] f, int size) => DrawFormat(m, f, size, FormatBits(0));

        private static void DrawFormat(bool[,] m, bool[,] f, int size, int bits)
        {
            for (int i = 0; i <= 5; i++) SetFunction(m, f, 8, i, Bit(bits, i));
            SetFunction(m, f, 8, 7, Bit(bits, 6));
            SetFunction(m, f, 8, 8, Bit(bits, 7));
            SetFunction(m, f, 7, 8, Bit(bits, 8));
            for (int i = 9; i < 15; i++) SetFunction(m, f, 14 - i, 8, Bit(bits, i));
            for (int i = 0; i < 8; i++) SetFunction(m, f, size - 1 - i, 8, Bit(bits, i));
            for (int i = 8; i < 15; i++) SetFunction(m, f, 8, size - 15 + i, Bit(bits, i));
            SetFunction(m, f, 8, size - 8, true); // the always-dark module
        }

        private static void PlaceData(bool[,] m, bool[,] f, int size, byte[] data)
        {
            int i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? size - 1 - vert : vert;
                    if (!f[y, x] && i < data.Length * 8)
                    {
                        m[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
            }
        }

        private static void ApplyMask0(bool[,] m, bool[,] f, int size)
        {
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (!f[y, x] && (x + y) % 2 == 0) m[y, x] = !m[y, x];
        }
    }
}
