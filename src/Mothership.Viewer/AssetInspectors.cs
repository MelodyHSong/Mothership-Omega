using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mothership.Viewer;

public sealed record WavWaveformData(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    TimeSpan Duration,
    double PeakDbfs,
    double[] Peaks);

public sealed record ArchiveEntryInfo(
    string Name,
    string UncompressedText,
    string CompressedText,
    string RatioText,
    string ModifiedText);

public sealed record CsvTableData(
    List<string> Headers,
    List<string[]> Rows,
    bool Truncated);

/// <summary>
/// Asset inspection helpers for Audio Waveforms, RGBA Image Channel Isolation,
/// CSV tables, ZIP archives, and Universal Hex + ASCII dumps.
/// </summary>
public static class AssetInspectors
{
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".ico", ".tif", ".tiff" };

    public static readonly HashSet<string> FontExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".ttf", ".otf", ".woff" };

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".wav", ".mp3", ".ogg", ".flac", ".m4a", ".wma" };

    public static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".zip" };

    public static readonly HashSet<string> CsvExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".csv", ".tsv" };

    public static readonly HashSet<string> MarkdownExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".md", ".markdown" };

    public static readonly HashSet<string> WebDocExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".html", ".htm", ".xhtml", ".svg" };

    public static readonly HashSet<string> PdfExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".pdf" };

    public static readonly HashSet<string> RichDocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".docx", ".odt", ".epub" };

    public static readonly HashSet<string> RtfExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".rtf" };

    public static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".xml", ".yaml", ".yml", ".toml", ".txt", ".log", ".ini", ".cfg",
        ".ps1", ".psm1", ".py", ".cs", ".xaml", ".cpp", ".h", ".js", ".ts", ".css",
        ".shader", ".hlsl", ".glsl", ".bat", ".cmd", ".sh", ".iss", ".sql", ".csv",
    };

    public static string ClassifyFile(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (Mesh3DParser.SupportedExtensions.Contains(ext)) return "3D";
        if (ImageExtensions.Contains(ext)) return "IMAGE";
        if (FontExtensions.Contains(ext)) return "FONT";
        if (AudioExtensions.Contains(ext)) return "AUDIO";
        if (MarkdownExtensions.Contains(ext)) return "MARKDOWN";
        if (WebDocExtensions.Contains(ext)) return "HTML";
        if (PdfExtensions.Contains(ext)) return "PDF";
        if (RichDocumentExtensions.Contains(ext)) return "DOCUMENT";
        if (RtfExtensions.Contains(ext)) return "RTF";
        if (CsvExtensions.Contains(ext)) return "CSV";
        if (ArchiveExtensions.Contains(ext)) return "ARCHIVE";
        if (CodeExtensions.Contains(ext)) return "CODE";
        return "HEX";
    }

    /// <summary>Isolates RGBA, RGB, R, G, B, or A channels into a fast frozen WriteableBitmap.</summary>
    public static (BitmapSource Display, byte[] RawBgra, int Width, int Height, int Stride) BuildChannelBitmap(
        BitmapSource source,
        string channelMode)
    {
        var bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        int stride = w * 4;
        var raw = new byte[stride * h];
        bgra.CopyPixels(raw, stride, 0);

        if (channelMode.Equals("RGBA", StringComparison.OrdinalIgnoreCase))
        {
            var wb = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, raw, stride);
            wb.Freeze();
            return (wb, raw, w, h, stride);
        }

        var filtered = new byte[raw.Length];
        for (int i = 0; i < raw.Length; i += 4)
        {
            byte b = raw[i], g = raw[i + 1], r = raw[i + 2], a = raw[i + 3];
            switch (channelMode.ToUpperInvariant())
            {
                case "RGB":
                    filtered[i] = b; filtered[i + 1] = g; filtered[i + 2] = r; filtered[i + 3] = 255;
                    break;
                case "R":
                    filtered[i] = 0; filtered[i + 1] = 0; filtered[i + 2] = r; filtered[i + 3] = 255;
                    break;
                case "G":
                    filtered[i] = 0; filtered[i + 1] = g; filtered[i + 2] = 0; filtered[i + 3] = 255;
                    break;
                case "B":
                    filtered[i] = b; filtered[i + 1] = 0; filtered[i + 2] = 0; filtered[i + 3] = 255;
                    break;
                case "A":
                    filtered[i] = a; filtered[i + 1] = a; filtered[i + 2] = a; filtered[i + 3] = 255;
                    break;
            }
        }

        var outBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, filtered, stride);
        outBmp.Freeze();
        return (outBmp, raw, w, h, stride);
    }

    public static WavWaveformData? ParseWavWaveform(string filePath, int barCount = 160)
    {
        try
        {
            var bytes = File.ReadAllBytes(filePath);
            if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF")
                return null;

            int channels = 1, sampleRate = 44100, bitsPerSample = 16;
            int dataOffset = -1, dataLen = 0;

            int pos = 12;
            while (pos + 8 <= bytes.Length)
            {
                string id = Encoding.ASCII.GetString(bytes, pos, 4);
                int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
                pos += 8;
                if (id == "fmt " && chunkSize >= 16 && pos + 16 <= bytes.Length)
                {
                    channels = BitConverter.ToInt16(bytes, pos + 2);
                    sampleRate = BitConverter.ToInt32(bytes, pos + 4);
                    bitsPerSample = BitConverter.ToInt16(bytes, pos + 14);
                }
                else if (id == "data")
                {
                    dataOffset = pos;
                    dataLen = Math.Min(chunkSize, bytes.Length - pos);
                    break;
                }
                pos += chunkSize + (chunkSize & 1);
            }

            if (dataOffset < 0 || dataLen <= 0 || sampleRate <= 0 || channels <= 0)
                return null;

            int bytesPerSample = Math.Max(1, bitsPerSample / 8);
            int frameSize = bytesPerSample * channels;
            int totalFrames = dataLen / frameSize;
            var duration = TimeSpan.FromSeconds((double)totalFrames / sampleRate);

            var peaks = new double[barCount];
            int framesPerBar = Math.Max(1, totalFrames / barCount);
            double globalMax = 0.0;

            for (int b = 0; b < barCount; b++)
            {
                int startFrame = b * framesPerBar;
                int endFrame = Math.Min(totalFrames, startFrame + framesPerBar);
                int step = Math.Max(1, (endFrame - startFrame) / 48);
                double maxAmp = 0.0;

                for (int f = startFrame; f < endFrame; f += step)
                {
                    int off = dataOffset + f * frameSize;
                    if (off + bytesPerSample > bytes.Length) break;
                    double sample = bitsPerSample switch
                    {
                        8 => Math.Abs((bytes[off] - 128) / 128.0),
                        16 => Math.Abs(BitConverter.ToInt16(bytes, off) / 32768.0),
                        24 when off + 2 < bytes.Length =>
                            Math.Abs(((bytes[off] | (bytes[off + 1] << 8) | ((sbyte)bytes[off + 2] << 16)) / 8388608.0)),
                        32 => Math.Abs(BitConverter.ToSingle(bytes, off)),
                        _ => 0.0,
                    };
                    if (sample > maxAmp) maxAmp = sample;
                }
                peaks[b] = Math.Clamp(maxAmp, 0.0, 1.0);
                if (maxAmp > globalMax) globalMax = maxAmp;
            }

            double dbfs = globalMax > 1e-6 ? 20.0 * Math.Log10(globalMax) : -96.0;
            return new WavWaveformData(sampleRate, channels, bitsPerSample, duration, dbfs, peaks);
        }
        catch
        {
            return null;
        }
    }

    public static List<ArchiveEntryInfo> InspectZip(string filePath)
    {
        var list = new List<ArchiveEntryInfo>();
        using var zip = ZipFile.OpenRead(filePath);
        foreach (var e in zip.Entries.OrderBy(x => x.FullName, StringComparer.OrdinalIgnoreCase).Take(2000))
        {
            double ratio = e.Length > 0 ? (1.0 - (double)e.CompressedLength / e.Length) * 100.0 : 0.0;
            list.Add(new ArchiveEntryInfo(
                e.FullName,
                FormatBytes(e.Length),
                FormatBytes(e.CompressedLength),
                e.Length > 0 ? $"{ratio:0}%" : "-",
                e.LastWriteTime.ToString("yyyy-MM-dd HH:mm")));
        }
        return list;
    }

    public static CsvTableData ParseCsv(string filePath, int maxRows = 1200)
    {
        char sep = Path.GetExtension(filePath).Equals(".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : ',';
        var lines = File.ReadLines(filePath, Encoding.UTF8).Take(maxRows + 2).ToList();
        if (lines.Count == 0) return new CsvTableData([], [], false);

        var headers = SplitCsvLine(lines[0], sep);
        var rows = new List<string[]>();
        for (int i = 1; i < Math.Min(lines.Count, maxRows + 1); i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var cols = SplitCsvLine(lines[i], sep);
            while (cols.Count < headers.Count) cols.Add("");
            rows.Add(cols.Take(headers.Count).ToArray());
        }
        return new CsvTableData(headers, rows, lines.Count > maxRows + 1);
    }

    private static List<string> SplitCsvLine(string line, char sep)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == sep && !inQuotes)
            {
                result.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else sb.Append(c);
        }
        result.Add(sb.ToString().Trim());
        return result;
    }

    public static string BuildHexDump(string filePath, int maxBytes = 16384)
    {
        using var fs = File.OpenRead(filePath);
        int toRead = (int)Math.Min(maxBytes, fs.Length);
        var buf = new byte[toRead];
        int read = fs.Read(buf, 0, toRead);

        var sb = new StringBuilder(read * 4);
        sb.AppendLine($"Offset     00 01 02 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 0F   ASCII  (showing {read:N0} / {fs.Length:N0} bytes)");
        sb.AppendLine(new string('─', 78));

        for (int off = 0; off < read; off += 16)
        {
            sb.Append($"{off:X8}   ");
            int lineLen = Math.Min(16, read - off);
            for (int i = 0; i < 16; i++)
            {
                if (i == 8) sb.Append(' ');
                if (i < lineLen) sb.Append($"{buf[off + i]:X2} ");
                else sb.Append("   ");
            }
            sb.Append("  ");
            for (int i = 0; i < lineLen; i++)
            {
                byte b = buf[off + i];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.00} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
    }
}
