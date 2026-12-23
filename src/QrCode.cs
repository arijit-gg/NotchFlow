using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotchFlow
{
    /// <summary>
    /// Minimal pure-C# QR Code generator (Byte mode, ECC Level M, Versions 1-6).
    /// Supports UTF-8 payloads up to 106 bytes (more than enough for LAN share URLs).
    /// Zero external dependencies.
    /// </summary>
    public static class QrCodeGenerator
    {
        private class VersionSpec
        {
            public int Version;
            public int Size;
            public int TotalDataCodewords;
            public int EcCodewordsPerBlock;
            public int NumBlocksGroup1;
            public int DataCodewordsGroup1;
            public int NumBlocksGroup2;
            public int DataCodewordsGroup2;
            public int[] AlignmentCenters;
        }

        // ISO/IEC 18004 Table 9 - Error Correction Level M (Versions 1..6)
        private static readonly VersionSpec[] Specs = new VersionSpec[]
        {
            new VersionSpec { Version = 1, Size = 21, TotalDataCodewords = 16,  EcCodewordsPerBlock = 10, NumBlocksGroup1 = 1, DataCodewordsGroup1 = 16, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[0] },
            new VersionSpec { Version = 2, Size = 25, TotalDataCodewords = 28,  EcCodewordsPerBlock = 16, NumBlocksGroup1 = 1, DataCodewordsGroup1 = 28, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[] { 6, 18 } },
            new VersionSpec { Version = 3, Size = 29, TotalDataCodewords = 44,  EcCodewordsPerBlock = 26, NumBlocksGroup1 = 1, DataCodewordsGroup1 = 44, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[] { 6, 22 } },
            new VersionSpec { Version = 4, Size = 33, TotalDataCodewords = 64,  EcCodewordsPerBlock = 18, NumBlocksGroup1 = 2, DataCodewordsGroup1 = 32, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[] { 6, 26 } },
            new VersionSpec { Version = 5, Size = 37, TotalDataCodewords = 86,  EcCodewordsPerBlock = 24, NumBlocksGroup1 = 2, DataCodewordsGroup1 = 43, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[] { 6, 30 } },
            new VersionSpec { Version = 6, Size = 41, TotalDataCodewords = 108, EcCodewordsPerBlock = 16, NumBlocksGroup1 = 4, DataCodewordsGroup1 = 27, NumBlocksGroup2 = 0, DataCodewordsGroup2 = 0, AlignmentCenters = new int[] { 6, 34 } },
        };

        private static readonly byte[] GfExp = new byte[512];
        private static readonly byte[] GfLog = new byte[256];

        static QrCodeGenerator()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = (byte)x;
                GfLog[x] = (byte)i;
                x <<= 1;
                if ((x & 0x100) != 0)
                    x ^= 0x11d;
            }
            for (int i = 255; i < 512; i++)
                GfExp[i] = GfExp[i - 255];
        }

        private static byte GfMul(byte a, byte b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        private static byte[] PolyMul(byte[] p, byte[] q)
        {
            byte[] res = new byte[p.Length + q.Length - 1];
            for (int i = 0; i < p.Length; i++)
                for (int j = 0; j < q.Length; j++)
                    res[i + j] ^= GfMul(p[i], q[j]);
            return res;
        }

        private static byte[] RsGeneratorPoly(int degree)
        {
            byte[] g = new byte[] { 1 };
            for (int i = 0; i < degree; i++)
                g = PolyMul(g, new byte[] { 1, GfExp[i] });
            return g;
        }

        private static byte[] RsComputeRemainder(byte[] data, int ecLen)
        {
            byte[] gen = RsGeneratorPoly(ecLen);
            byte[] rem = new byte[ecLen];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                Array.Copy(rem, 1, rem, 0, ecLen - 1);
                rem[ecLen - 1] = 0;
                for (int j = 0; j < ecLen; j++)
                    rem[j] ^= GfMul(gen[j + 1], factor);
            }
            return rem;
        }

        private static void AddBits(List<bool> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
                bits.Add(((value >> i) & 1) == 1);
        }

        public static bool[,] Encode(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
            VersionSpec spec = null;
            for (int i = 0; i < Specs.Length; i++)
            {
                // Byte mode header: 4 bits mode + 8 bits length (versions 1..9) + 4 bits terminator
                int maxBytes = Specs[i].TotalDataCodewords - 2;
                if (payload.Length <= maxBytes)
                {
                    spec = Specs[i];
                    break;
                }
            }
            if (spec == null)
                throw new ArgumentException("QR payload exceeds version 6 capacity.");

            // Build bit stream
            List<bool> bits = new List<bool>();
            AddBits(bits, 0x4, 4); // Byte mode indicator
            AddBits(bits, payload.Length, 8); // Length for v1..9
            for (int i = 0; i < payload.Length; i++)
                AddBits(bits, payload[i], 8);

            int maxDataBits = spec.TotalDataCodewords * 8;
            int term = Math.Min(4, maxDataBits - bits.Count);
            for (int i = 0; i < term; i++) bits.Add(false);
            while (bits.Count % 8 != 0) bits.Add(false);

            byte[] data = new byte[spec.TotalDataCodewords];
            int idx = 0;
            for (int i = 0; i < bits.Count; i += 8)
            {
                byte b = 0;
                for (int j = 0; j < 8; j++)
                    b = (byte)((b << 1) | (bits[i + j] ? 1 : 0));
                data[idx++] = b;
            }
            byte[] padBytes = new byte[] { 0xEC, 0x11 };
            int pIdx = 0;
            while (idx < data.Length)
            {
                data[idx++] = padBytes[pIdx & 1];
                pIdx++;
            }

            // Split into blocks and compute ECC
            int totalBlocks = spec.NumBlocksGroup1 + spec.NumBlocksGroup2;
            byte[][] dataBlocks = new byte[totalBlocks][];
            byte[][] ecBlocks = new byte[totalBlocks][];
            int offset = 0;
            int maxDataBlockLen = 0;
            for (int b = 0; b < totalBlocks; b++)
            {
                int len = b < spec.NumBlocksGroup1 ? spec.DataCodewordsGroup1 : spec.DataCodewordsGroup2;
                byte[] blk = new byte[len];
                Array.Copy(data, offset, blk, 0, len);
                offset += len;
                dataBlocks[b] = blk;
                ecBlocks[b] = RsComputeRemainder(blk, spec.EcCodewordsPerBlock);
                if (len > maxDataBlockLen) maxDataBlockLen = len;
            }

            // Interleave codewords
            List<byte> all = new List<byte>();
            for (int i = 0; i < maxDataBlockLen; i++)
                for (int b = 0; b < totalBlocks; b++)
                    if (i < dataBlocks[b].Length) all.Add(dataBlocks[b][i]);
            for (int i = 0; i < spec.EcCodewordsPerBlock; i++)
                for (int b = 0; b < totalBlocks; b++)
                    all.Add(ecBlocks[b][i]);

            // Place modules
            int size = spec.Size;
            bool[,] isFunc = new bool[size, size];
            bool[,] modules = new bool[size, size];

            DrawFinder(modules, isFunc, 0, 0);
            DrawFinder(modules, isFunc, size - 7, 0);
            DrawFinder(modules, isFunc, 0, size - 7);

            // Timing patterns
            for (int i = 8; i < size - 8; i++)
            {
                bool dark = (i % 2) == 0;
                modules[i, 6] = dark; isFunc[i, 6] = true;
                modules[6, i] = dark; isFunc[6, i] = true;
            }

            // Alignment patterns
            int[] ac = spec.AlignmentCenters;
            for (int i = 0; i < ac.Length; i++)
            {
                for (int j = 0; j < ac.Length; j++)
                {
                    int cx = ac[i];
                    int cy = ac[j];
                    if ((cx == 6 && cy == 6) || (cx == 6 && cy == size - 7) || (cx == size - 7 && cy == 6))
                        continue;
                    DrawAlignment(modules, isFunc, cx, cy);
                }
            }

            // Reserve format info areas
            for (int i = 0; i <= 8; i++)
            {
                if (i != 6)
                {
                    isFunc[i, 8] = true;
                    isFunc[8, i] = true;
                }
            }
            for (int i = 0; i < 8; i++)
            {
                isFunc[size - 1 - i, 8] = true;
                isFunc[8, size - 1 - i] = true;
            }
            // Dark module
            modules[8, 4 * spec.Version + 9] = true;
            isFunc[8, 4 * spec.Version + 9] = true;

            // Place data bits (zigzag right-to-left)
            int bitPos = 0;
            int totalBits = all.Count * 8;
            bool upward = true;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    int y = upward ? (size - 1 - vert) : vert;
                    for (int lr = 0; lr < 2; lr++)
                    {
                        int x = right - lr;
                        if (isFunc[x, y]) continue;
                        bool dark = false;
                        if (bitPos < totalBits)
                        {
                            dark = ((all[bitPos >> 3] >> (7 - (bitPos & 7))) & 1) == 1;
                            bitPos++;
                        }
                        modules[x, y] = dark;
                    }
                }
                upward = !upward;
            }

            // Choose best mask (0..7)
            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                bool[,] cand = (bool[,])modules.Clone();
                ApplyMask(cand, isFunc, size, m);
                DrawFormatBits(cand, size, m);
                int pen = ComputePenalty(cand, size);
                if (pen < bestPenalty)
                {
                    bestPenalty = pen;
                    bestMask = m;
                }
            }

            ApplyMask(modules, isFunc, size, bestMask);
            DrawFormatBits(modules, size, bestMask);
            return modules;
        }

        private static void DrawFinder(bool[,] m, bool[,] f, int ox, int oy)
        {
            int size = m.GetLength(0);
            for (int dy = -1; dy <= 7; dy++)
            {
                for (int dx = -1; dx <= 7; dx++)
                {
                    int x = ox + dx;
                    int y = oy + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    bool inOuter = dx >= 0 && dx <= 6 && dy >= 0 && dy <= 6;
                    bool dark = false;
                    if (inOuter)
                    {
                        if (dx == 0 || dx == 6 || dy == 0 || dy == 6) dark = true;
                        else if (dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4) dark = true;
                    }
                    m[x, y] = dark;
                    f[x, y] = true;
                }
            }
        }

        private static void DrawAlignment(bool[,] m, bool[,] f, int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    m[cx + dx, cy + dy] = (dist != 1);
                    f[cx + dx, cy + dy] = true;
                }
            }
        }

        private static void ApplyMask(bool[,] m, bool[,] f, int size, int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (f[x, y]) continue;
                    bool invert = false;
                    switch (mask)
                    {
                        case 0: invert = ((x + y) % 2) == 0; break;
                        case 1: invert = (y % 2) == 0; break;
                        case 2: invert = (x % 3) == 0; break;
                        case 3: invert = ((x + y) % 3) == 0; break;
                        case 4: invert = (((y / 2) + (x / 3)) % 2) == 0; break;
                        case 5: invert = (((x * y) % 2) + ((x * y) % 3)) == 0; break;
                        case 6: invert = ((((x * y) % 2) + ((x * y) % 3)) % 2) == 0; break;
                        case 7: invert = ((((x + y) % 2) + ((x * y) % 3)) % 2) == 0; break;
                    }
                    if (invert) m[x, y] = !m[x, y];
                }
            }
        }

        private static void DrawFormatBits(bool[,] m, int size, int mask)
        {
            // ECC Level M = 00
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) m[8, i] = ((bits >> i) & 1) == 1;
            m[8, 7] = ((bits >> 6) & 1) == 1;
            m[8, 8] = ((bits >> 7) & 1) == 1;
            m[7, 8] = ((bits >> 8) & 1) == 1;
            for (int i = 9; i < 15; i++) m[14 - i, 8] = ((bits >> i) & 1) == 1;

            for (int i = 0; i < 8; i++) m[size - 1 - i, 8] = ((bits >> i) & 1) == 1;
            for (int i = 8; i < 15; i++) m[8, size - 15 + i] = ((bits >> i) & 1) == 1;
            m[8, size - 8] = true;
        }

        private static int ComputePenalty(bool[,] m, int size)
        {
            int pen = 0;
            // Rule 1: Runs in rows/cols
            for (int y = 0; y < size; y++)
            {
                int run = 1;
                for (int x = 1; x < size; x++)
                {
                    if (m[x, y] == m[x - 1, y]) run++;
                    else { if (run >= 5) pen += 3 + (run - 5); run = 1; }
                }
                if (run >= 5) pen += 3 + (run - 5);
            }
            for (int x = 0; x < size; x++)
            {
                int run = 1;
                for (int y = 1; y < size; y++)
                {
                    if (m[x, y] == m[x, y - 1]) run++;
                    else { if (run >= 5) pen += 3 + (run - 5); run = 1; }
                }
                if (run >= 5) pen += 3 + (run - 5);
            }
            // Rule 2: 2x2 blocks
            for (int y = 0; y < size - 1; y++)
            {
                for (int x = 0; x < size - 1; x++)
                {
                    bool v = m[x, y];
                    if (m[x + 1, y] == v && m[x, y + 1] == v && m[x + 1, y + 1] == v)
                        pen += 3;
                }
            }
            // Rule 4: dark ratio
            int dark = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (m[x, y]) dark++;
            int total = size * size;
            int k = Math.Abs(dark * 20 - total * 10) / total;
            pen += k * 10;
            return pen;
        }

        public static BitmapSource RenderToBitmap(string text, int scale, int quietZone)
        {
            bool[,] matrix = Encode(text);
            int n = matrix.GetLength(0);
            int imgSize = (n + quietZone * 2) * scale;
            int stride = imgSize * 4;
            byte[] pixels = new byte[stride * imgSize];

            // Fill white background
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (!matrix[x, y]) continue;
                    int px0 = (x + quietZone) * scale;
                    int py0 = (y + quietZone) * scale;
                    for (int dy = 0; dy < scale; dy++)
                    {
                        int rowOffset = (py0 + dy) * stride;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            int off = rowOffset + (px0 + dx) * 4;
                            pixels[off + 0] = 18; // B
                            pixels[off + 1] = 18; // G
                            pixels[off + 2] = 22; // R
                            pixels[off + 3] = 255; // A
                        }
                    }
                }
            }

            WriteableBitmap wb = new WriteableBitmap(imgSize, imgSize, 96, 96, PixelFormats.Bgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, imgSize, imgSize), pixels, stride, 0);
            wb.Freeze();
            return wb;
        }
    }
}
