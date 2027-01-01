using System.IO;
using System.IO.Compression;
using System.Text;

namespace Mothership.Core;

/// <summary>
/// Pure .NET 10 zero-dependency QR Code (ISO/IEC 18004, Versions 1–10, EC Level M, Byte mode)
/// and 1D Barcode (Code 128B &amp; Code 39) encoder with lossless PNG writer and terminal half-block renderer.
/// </summary>
public static class BarcodeQrEngine
{
    // ------------------------------------------------------------------
    // PUBLIC API
    // ------------------------------------------------------------------
    public static bool[,] EncodeQr(string text)
    {
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException("Input text cannot be empty.", nameof(text));

        byte[] data = Encoding.UTF8.GetBytes(text);
        int ver = PickQrVersionM(data.Length);
        if (ver < 0)
            throw new ArgumentException($"QR input too long ({data.Length} UTF-8 bytes; max supported is 213 bytes).");

        var spec = QrSpecsM[ver];
        int size = 17 + 4 * ver;

        // 1. Build byte-mode data bitstream
        var bits = new List<bool>(spec.TotalDataCodewords * 8);
        AppendBits(bits, 0b0100, 4); // Mode: Byte
        AppendBits(bits, data.Length, ver <= 9 ? 8 : 16);
        foreach (byte b in data)
            AppendBits(bits, b, 8);

        int maxBits = spec.TotalDataCodewords * 8;
        int termLen = Math.Min(4, maxBits - bits.Count);
        AppendBits(bits, 0, termLen);
        while (bits.Count % 8 != 0) bits.Add(false);

        var dataBytes = new List<byte>(spec.TotalDataCodewords);
        for (int i = 0; i < bits.Count; i += 8)
        {
            byte val = 0;
            for (int b = 0; b < 8; b++)
                val = (byte)((val << 1) | (bits[i + b] ? 1 : 0));
            dataBytes.Add(val);
        }

        byte[] padBytes = [0xEC, 0x11];
        int padIdx = 0;
        while (dataBytes.Count < spec.TotalDataCodewords)
        {
            dataBytes.Add(padBytes[padIdx]);
            padIdx ^= 1;
        }

        // 2. Split into RS blocks, compute EC codewords, and interleave
        byte[] interleaved = BuildInterleavedCodewords(dataBytes.ToArray(), spec);

        // 3. Draw function patterns & place data bits
        var modules = new bool[size, size];
        var isFunction = new bool[size, size];
        DrawFunctionPatterns(modules, isFunction, ver, size);
        DrawCodewords(modules, isFunction, interleaved, size);

        // 4. Evaluate all 8 mask patterns and pick the lowest-penalty mask
        int bestMask = 0;
        int bestPenalty = int.MaxValue;
        bool[,]? bestModules = null;

        for (int mask = 0; mask < 8; mask++)
        {
            var cand = (bool[,])modules.Clone();
            ApplyMask(cand, isFunction, mask, size);
            DrawFormatBits(cand, mask, size);
            int penalty = ComputePenalty(cand, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
                bestModules = cand;
            }
        }

        _ = bestMask;
        return bestModules!;
    }

    public static bool[] EncodeCode128B(string text)
    {
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException("Barcode input cannot be empty.", nameof(text));

        var codes = new List<int>(text.Length + 3) { 104 }; // Start Code B
        int checksum = 104;
        int pos = 1;

        foreach (char c in text)
        {
            if (c < 32 || c > 126)
                throw new ArgumentException($"Code 128B supports printable ASCII characters (32–126). Unsupported char: '{c}'.");
            int val = c - 32;
            codes.Add(val);
            checksum += val * pos++;
        }

        codes.Add(checksum % 103);
        codes.Add(106); // Stop pattern (13 modules)

        var bars = new List<bool>(codes.Count * 11 + 2);
        foreach (int code in codes)
        {
            string pattern = Code128Patterns[code];
            bool dark = true;
            foreach (char ch in pattern)
            {
                int width = ch - '0';
                for (int k = 0; k < width; k++) bars.Add(dark);
                dark = !dark;
            }
        }

        return bars.ToArray();
    }

    public static bool[] EncodeCode39(string text)
    {
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException("Barcode input cannot be empty.", nameof(text));

        var upper = text.ToUpperInvariant().Trim('*');
        var full = $"*{upper}*";
        var bars = new List<bool>(full.Length * 16);

        for (int idx = 0; idx < full.Length; idx++)
        {
            char c = full[idx];
            if (!Code39Patterns.TryGetValue(c, out var pat))
                throw new ArgumentException($"Code 39 supports A–Z, 0–9, space, and - . $ / + %. Unsupported char: '{c}'.");

            for (int i = 0; i < pat.Length; i++)
            {
                bool dark = (i % 2) == 0;
                int w = pat[i] == 'W' ? 3 : 1;
                for (int k = 0; k < w; k++) bars.Add(dark);
            }
            if (idx + 1 < full.Length)
                bars.Add(false); // Inter-character narrow gap
        }

        return bars.ToArray();
    }

    /// <summary>
    /// Renders a QR matrix into scannable Unicode half-block characters (█ ▀ ▄ ' ') for terminals.
    /// Dark modules on a bright quiet-zone paper background scan reliably with phone cameras!
    /// </summary>
    public static string RenderQrTerminalHalfBlocks(bool[,] qr, int quietZone = 2, bool invertForDarkTerminal = true)
    {
        int n = qr.GetLength(0);
        int total = n + quietZone * 2;
        var sb = new StringBuilder();

        bool Sample(int r, int c)
        {
            int mr = r - quietZone;
            int mc = c - quietZone;
            bool isDark = (mr >= 0 && mr < n && mc >= 0 && mc < n) && qr[mr, mc];
            // On dark terminals, foreground glyph is bright (white) and background is dark:
            // so invertForDarkTerminal=true draws white paper modules as solid blocks and dark QR modules as spaces!
            return invertForDarkTerminal ? !isDark : isDark;
        }

        for (int r = 0; r < total; r += 2)
        {
            for (int c = 0; c < total; c++)
            {
                bool top = Sample(r, c);
                bool bot = (r + 1 < total) ? Sample(r + 1, c) : invertForDarkTerminal;
                sb.Append((top, bot) switch
                {
                    (true, true) => '█',
                    (true, false) => '▀',
                    (false, true) => '▄',
                    _ => ' ',
                });
            }
            if (r + 2 < total) sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string RenderBarcodeTerminal(bool[] bars, int rows = 4, bool invertForDarkTerminal = true)
    {
        var sb = new StringBuilder();
        var line = new StringBuilder(bars.Length + 6);
        string quiet = invertForDarkTerminal ? "███" : "   ";
        line.Append(quiet);
        foreach (bool dark in bars)
        {
            bool lit = invertForDarkTerminal ? !dark : dark;
            line.Append(lit ? '█' : ' ');
        }
        line.Append(quiet);
        string rowStr = line.ToString();
        for (int r = 0; r < rows; r++)
        {
            if (r > 0) sb.AppendLine();
            sb.Append(rowStr);
        }
        return sb.ToString();
    }

    public static byte[] EncodeQrPng(bool[,] qr, int modulePx = 10, int quietModules = 4, bool darkOnLight = true)
    {
        modulePx = Math.Clamp(modulePx, 2, 40);
        quietModules = Math.Clamp(quietModules, 1, 10);
        int n = qr.GetLength(0);
        int totalModules = n + quietModules * 2;
        int dim = totalModules * modulePx;

        byte fg = darkOnLight ? (byte)14 : (byte)242;
        byte bg = darkOnLight ? (byte)255 : (byte)14;

        var pixels = new byte[dim * dim * 3];
        for (int my = 0; my < totalModules; my++)
        {
            int qrY = my - quietModules;
            for (int mx = 0; mx < totalModules; mx++)
            {
                int qrX = mx - quietModules;
                bool dark = qrY >= 0 && qrY < n && qrX >= 0 && qrX < n && qr[qrY, qrX];
                byte val = dark ? fg : bg;

                int py0 = my * modulePx;
                int px0 = mx * modulePx;
                for (int dy = 0; dy < modulePx; dy++)
                {
                    int rowOff = (py0 + dy) * dim * 3 + px0 * 3;
                    for (int dx = 0; dx < modulePx; dx++)
                    {
                        pixels[rowOff] = val;
                        pixels[rowOff + 1] = val;
                        pixels[rowOff + 2] = val;
                        rowOff += 3;
                    }
                }
            }
        }

        return WriteRgb24Png(pixels, dim, dim);
    }

    public static byte[] EncodeBarcodePng(bool[] bars, int modulePx = 3, int barHeightPx = 110, int quietModules = 10, bool darkOnLight = true)
    {
        modulePx = Math.Clamp(modulePx, 1, 12);
        barHeightPx = Math.Clamp(barHeightPx, 30, 320);
        quietModules = Math.Clamp(quietModules, 4, 24);

        int padY = 16;
        int totalModules = bars.Length + quietModules * 2;
        int width = totalModules * modulePx;
        int height = barHeightPx + padY * 2;

        byte fg = darkOnLight ? (byte)14 : (byte)242;
        byte bg = darkOnLight ? (byte)255 : (byte)14;

        var pixels = new byte[width * height * 3];
        Array.Fill(pixels, bg);

        for (int i = 0; i < bars.Length; i++)
        {
            if (!bars[i]) continue;
            int px0 = (i + quietModules) * modulePx;
            for (int y = padY; y < padY + barHeightPx; y++)
            {
                int off = (y * width + px0) * 3;
                for (int dx = 0; dx < modulePx; dx++)
                {
                    pixels[off] = fg;
                    pixels[off + 1] = fg;
                    pixels[off + 2] = fg;
                    off += 3;
                }
            }
        }

        return WriteRgb24Png(pixels, width, height);
    }

    public static void SaveQrPng(string text, string outputPath, int modulePx = 10, int quietModules = 4, bool darkOnLight = true)
    {
        var matrix = EncodeQr(text);
        var png = EncodeQrPng(matrix, modulePx, quietModules, darkOnLight);
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(outputPath, png);
    }

    // ------------------------------------------------------------------
    // QR CODE ISO/IEC 18004 INTERNALS (VERSIONS 1–10, EC LEVEL M)
    // ------------------------------------------------------------------
    private readonly record struct QrSpec(int TotalDataCodewords, int EcPerBlock, int Group1Blocks, int Group1Data, int Group2Blocks, int Group2Data);

    // Index = QR Version (1..10) for Error Correction Level M
    private static readonly QrSpec[] QrSpecsM =
    [
        default,
        new(16,  10, 1, 16, 0, 0),  // V1 (21x21)  max 14 bytes
        new(28,  16, 1, 28, 0, 0),  // V2 (25x25)  max 26 bytes
        new(44,  26, 1, 44, 0, 0),  // V3 (29x29)  max 42 bytes
        new(64,  18, 2, 32, 0, 0),  // V4 (33x33)  max 62 bytes
        new(86,  24, 2, 43, 0, 0),  // V5 (37x37)  max 84 bytes
        new(108, 16, 4, 27, 0, 0),  // V6 (41x41)  max 106 bytes
        new(124, 18, 4, 31, 0, 0),  // V7 (45x45)  max 122 bytes
        new(154, 22, 2, 38, 2, 39), // V8 (49x49)  max 152 bytes
        new(182, 22, 3, 36, 2, 37), // V9 (53x53)  max 180 bytes
        new(216, 26, 4, 43, 1, 44), // V10 (57x57) max 213 bytes
    ];

    private static readonly int[][] AlignmentCenters =
    [
        [],
        [],
        [6, 18],
        [6, 22],
        [6, 26],
        [6, 30],
        [6, 34],
        [6, 22, 38],
        [6, 24, 42],
        [6, 26, 46],
        [6, 28, 50],
    ];

    private static int PickQrVersionM(int byteCount)
    {
        for (int v = 1; v < QrSpecsM.Length; v++)
        {
            int headerBits = 4 + (v <= 9 ? 8 : 16);
            int capacityBits = QrSpecsM[v].TotalDataCodewords * 8;
            if (headerBits + byteCount * 8 <= capacityBits)
                return v;
        }
        return -1;
    }

    private static void AppendBits(List<bool> bits, int val, int count)
    {
        for (int i = count - 1; i >= 0; i--)
            bits.Add(((val >> i) & 1) != 0);
    }

    private static byte[] BuildInterleavedCodewords(byte[] data, QrSpec spec)
    {
        var blocks = new List<byte[]>();
        var ecs = new List<byte[]>();
        byte[] gen = ComputeRsGenerator(spec.EcPerBlock);

        int offset = 0;
        for (int i = 0; i < spec.Group1Blocks; i++)
        {
            var blk = data[offset..(offset + spec.Group1Data)];
            offset += spec.Group1Data;
            blocks.Add(blk);
            ecs.Add(ComputeRsRemainder(blk, gen));
        }
        for (int i = 0; i < spec.Group2Blocks; i++)
        {
            var blk = data[offset..(offset + spec.Group2Data)];
            offset += spec.Group2Data;
            blocks.Add(blk);
            ecs.Add(ComputeRsRemainder(blk, gen));
        }

        var result = new List<byte>(data.Length + blocks.Count * spec.EcPerBlock);
        int maxDataLen = Math.Max(spec.Group1Data, spec.Group2Data);
        for (int i = 0; i < maxDataLen; i++)
            foreach (var blk in blocks)
                if (i < blk.Length) result.Add(blk[i]);

        for (int i = 0; i < spec.EcPerBlock; i++)
            foreach (var ec in ecs)
                result.Add(ec[i]);

        return result.ToArray();
    }

    private static byte GfMul(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private static byte[] ComputeRsGenerator(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        byte root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = GfMul(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = GfMul(root, 0x02);
        }
        return result;
    }

    private static byte[] ComputeRsRemainder(byte[] data, byte[] gen)
    {
        var rem = new byte[gen.Length];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, rem.Length - 1);
            rem[^1] = 0;
            for (int i = 0; i < gen.Length; i++)
                rem[i] ^= GfMul(gen[i], factor);
        }
        return rem;
    }

    private static void SetFunc(bool[,] m, bool[,] f, int r, int c, bool dark)
    {
        m[r, c] = dark;
        f[r, c] = true;
    }

    private static void DrawFunctionPatterns(bool[,] m, bool[,] f, int ver, int size)
    {
        // Timing patterns
        for (int i = 0; i < size; i++)
        {
            SetFunc(m, f, 6, i, i % 2 == 0);
            SetFunc(m, f, i, 6, i % 2 == 0);
        }

        // 3 Finder patterns + separators
        DrawFinder(m, f, 3, 3, size);
        DrawFinder(m, f, 3, size - 4, size);
        DrawFinder(m, f, size - 4, 3, size);

        // Alignment patterns
        var centers = AlignmentCenters[ver];
        for (int i = 0; i < centers.Length; i++)
        {
            for (int j = 0; j < centers.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == centers.Length - 1) || (i == centers.Length - 1 && j == 0))
                    continue;
                int cr = centers[i], cc = centers[j];
                for (int dr = -2; dr <= 2; dr++)
                    for (int dc = -2; dc <= 2; dc++)
                        SetFunc(m, f, cr + dr, cc + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
            }
        }

        // Reserve format info & dark module
        for (int i = 0; i <= 8; i++)
        {
            if (i != 6) { f[8, i] = true; f[i, 8] = true; }
        }
        for (int i = size - 8; i < size; i++)
        {
            f[8, i] = true;
            f[i, 8] = true;
        }
        SetFunc(m, f, size - 8, 8, true);

        // Version info for V7+
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++)
                rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (ver << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((bits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                SetFunc(m, f, a, b, bit);
                SetFunc(m, f, b, a, bit);
            }
        }
    }

    private static void DrawFinder(bool[,] m, bool[,] f, int cr, int cc, int size)
    {
        for (int dr = -4; dr <= 4; dr++)
        {
            for (int dc = -4; dc <= 4; dc++)
            {
                int r = cr + dr, c = cc + dc;
                if (r < 0 || r >= size || c < 0 || c >= size) continue;
                int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                SetFunc(m, f, r, c, dist != 2 && dist != 4);
            }
        }
    }

    private static void DrawCodewords(bool[,] m, bool[,] f, byte[] data, int size)
    {
        int bitIdx = 0;
        int totalBits = data.Length * 8;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool upward = ((right + 1) & 2) == 0;
            for (int vert = 0; vert < size; vert++)
            {
                int r = upward ? (size - 1 - vert) : vert;
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j;
                    if (!f[r, c] && bitIdx < totalBits)
                    {
                        m[r, c] = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        bitIdx++;
                    }
                }
            }
        }
    }

    private static void ApplyMask(bool[,] m, bool[,] f, int mask, int size)
    {
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                if (f[r, c]) continue;
                bool invert = mask switch
                {
                    0 => (r + c) % 2 == 0,
                    1 => r % 2 == 0,
                    2 => c % 3 == 0,
                    3 => (r + c) % 3 == 0,
                    4 => (r / 2 + c / 3) % 2 == 0,
                    5 => (r * c) % 2 + (r * c) % 3 == 0,
                    6 => ((r * c) % 2 + (r * c) % 3) % 2 == 0,
                    _ => ((r + c) % 2 + (r * c) % 3) % 2 == 0,
                };
                if (invert) m[r, c] = !m[r, c];
            }
        }
    }

    private static void DrawFormatBits(bool[,] m, int mask, int size)
    {
        // EC Level M = 0b00; BCH(15,5) + 0x5412 mask -> 15-bit format info (bit 14 = MSB, bit 0 = LSB)
        int data = (0b00 << 3) | mask;
        int rem = data;
        for (int i = 0; i < 10; i++)
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = ((data << 10) | rem) ^ 0x5412;

        // First copy (top-left around finder, ISO/IEC 18004 Fig. 25): bit 14 at (8,0) .. bit 0 at (0,8)
        for (int i = 0; i <= 5; i++) m[8, i] = ((bits >> (14 - i)) & 1) != 0;
        m[8, 7] = ((bits >> 8) & 1) != 0;
        m[8, 8] = ((bits >> 7) & 1) != 0;
        m[7, 8] = ((bits >> 6) & 1) != 0;
        for (int i = 0; i <= 5; i++) m[5 - i, 8] = ((bits >> (5 - i)) & 1) != 0;

        // Second copy (bottom-left vertical bits 14..8 + top-right horizontal bits 7..0)
        for (int i = 0; i < 7; i++) m[size - 1 - i, 8] = ((bits >> (14 - i)) & 1) != 0;
        for (int i = 0; i < 8; i++) m[8, size - 8 + i] = ((bits >> (7 - i)) & 1) != 0;
        m[size - 8, 8] = true; // Always-dark module
    }

    private static int ComputePenalty(bool[,] m, int size)
    {
        int penalty = 0;

        // Rule 1: Runs of >= 5 same-color modules
        for (int r = 0; r < size; r++)
        {
            int run = 1;
            for (int c = 1; c < size; c++)
            {
                if (m[r, c] == m[r, c - 1]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                else run = 1;
            }
        }
        for (int c = 0; c < size; c++)
        {
            int run = 1;
            for (int r = 1; r < size; r++)
            {
                if (m[r, c] == m[r - 1, c]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                else run = 1;
            }
        }

        // Rule 2: 2x2 solid blocks
        for (int r = 0; r < size - 1; r++)
            for (int c = 0; c < size - 1; c++)
                if (m[r, c] == m[r, c + 1] && m[r, c] == m[r + 1, c] && m[r, c] == m[r + 1, c + 1])
                    penalty += 3;

        // Rule 4: Balance of dark modules
        int dark = 0;
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                if (m[r, c]) dark++;
        int k = Math.Abs(dark * 20 - size * size * 10) / (size * size);
        penalty += k * 10;

        return penalty;
    }

    // ------------------------------------------------------------------
    // CODE 128B & CODE 39 TABLES
    // ------------------------------------------------------------------
    private static readonly string[] Code128Patterns =
    [
        "212222","222122","222221","121223","121322","131222","122213","122312","132212","221213",
        "221312","231212","112232","122132","122231","113222","123122","123221","223211","221132",
        "221231","213212","223112","312131","311222","321122","321221","312212","322112","322211",
        "212123","212321","232121","111323","131123","131321","112313","132113","132311","211313",
        "231113","231311","112133","112331","132131","113123","113321","133121","313121","211331",
        "231131","213113","213311","213131","311123","311321","331121","312113","312311","332111",
        "314111","221411","431111","111224","111422","121124","121421","141122","141221","112214",
        "112412","122114","122411","142112","142211","241211","221114","413111","241112","134111",
        "111242","121142","121241","114212","124112","124211","411212","421112","421211","212141",
        "214121","412121","111143","111341","131141","114113","114311","411113","411311","113141",
        "114131","311141","411131","211412","211214","211232","2331112",
    ];

    private static readonly Dictionary<char, string> Code39Patterns = new()
    {
        ['0'] = "nnnwwnwnn", ['1'] = "wnnwnnnnw", ['2'] = "nnwwnnnnw", ['3'] = "wnwwnnnnn",
        ['4'] = "nnnwwnnnw", ['5'] = "wnnwwnnnn", ['6'] = "nnwwwnnnn", ['7'] = "nnnwnnwnw",
        ['8'] = "wnnwnnwnn", ['9'] = "nnwwnnwnn", ['A'] = "wnnnnwnnw", ['B'] = "nnwnnwnnw",
        ['C'] = "wnwnnwnnn", ['D'] = "nnnnwwnnw", ['E'] = "wnnnwwnnn", ['F'] = "nnwnwwnnn",
        ['G'] = "nnnnnwwnw", ['H'] = "wnnnnwwnn", ['I'] = "nnwnnwwnn", ['J'] = "nnnnwwwnn",
        ['K'] = "wnnnnnnww", ['L'] = "nnwnnnnww", ['M'] = "wnwnnnnwn", ['N'] = "nnnnwnnww",
        ['O'] = "wnnnwnnwn", ['P'] = "nnwnwnnwn", ['Q'] = "nnnnnnwww", ['R'] = "wnnnnnwwn",
        ['S'] = "nnwnnnwwn", ['T'] = "nnnnwnwwn", ['U'] = "wwnnnnnnw", ['V'] = "nwwnnnnnw",
        ['W'] = "wwwnnnnnn", ['X'] = "nwnnwnnnw", ['Y'] = "wwnnwnnnn", ['Z'] = "nwwnwnnnn",
        ['-'] = "nwnnnnwnw", ['.'] = "wwnnnnwnn", [' '] = "nwwnnnwnn", ['$'] = "nwnwnwnnn",
        ['/'] = "nwnwnnnwn", ['+'] = "nwnnnwnwn", ['%'] = "nnnwnwnwn", ['*'] = "nwnnwnwnn",
    };

    // ------------------------------------------------------------------
    // ZERO-DEPENDENCY LOSSLESS RGB24 PNG WRITER
    // ------------------------------------------------------------------
    private static byte[] WriteRgb24Png(byte[] rgb, int width, int height)
    {
        using var ms = new MemoryStream();
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]); // PNG signature

        // IHDR
        var ihdr = new byte[13];
        WriteBE(ihdr, 0, width);
        WriteBE(ihdr, 4, height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // RGB
        WriteChunk(ms, "IHDR", ihdr);

        // IDAT (filter byte 0 per scanline + zlib deflate)
        byte[] compressed;
        using (var zOut = new MemoryStream())
        {
            using (var z = new ZLibStream(zOut, CompressionLevel.Optimal, leaveOpen: true))
            {
                int stride = width * 3;
                for (int y = 0; y < height; y++)
                {
                    z.WriteByte(0);
                    z.Write(rgb, y * stride, stride);
                }
            }
            compressed = zOut.ToArray();
        }
        WriteChunk(ms, "IDAT", compressed);
        WriteChunk(ms, "IEND", []);

        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        var lenBuf = new byte[4];
        WriteBE(lenBuf, 0, data.Length);
        s.Write(lenBuf);

        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        if (data.Length > 0) s.Write(data);

        uint crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, typeBytes);
        crc = UpdateCrc(crc, data);
        crc ^= 0xFFFFFFFFu;
        var crcBuf = new byte[4];
        WriteBE(crcBuf, 0, (int)crc);
        s.Write(crcBuf);
    }

    private static void WriteBE(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)((value >> 24) & 0xFF);
        buf[offset + 1] = (byte)((value >> 16) & 0xFF);
        buf[offset + 2] = (byte)((value >> 8) & 0xFF);
        buf[offset + 3] = (byte)(value & 0xFF);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            t[n] = c;
        }
        return t;
    }

    private static uint UpdateCrc(uint crc, byte[] data)
    {
        foreach (byte b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
