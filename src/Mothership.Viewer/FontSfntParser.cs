using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Mothership.Viewer;

public sealed record SfntTableEntry(string Tag, string Checksum, uint Offset, uint Length);

public sealed class FontSfntInfo
{
    public string FilePath { get; set; } = "";
    public string FormatType { get; set; } = "TrueType / OpenType";
    public Dictionary<string, string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Metrics { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SfntTableEntry> Tables { get; } = [];

    public string FamilyName =>
        Names.GetValueOrDefault("Preferred Family")
        ?? Names.GetValueOrDefault("Font Family")
        ?? Path.GetFileNameWithoutExtension(FilePath);

    public string SubfamilyName =>
        Names.GetValueOrDefault("Preferred Subfamily")
        ?? Names.GetValueOrDefault("Font Subfamily")
        ?? "Regular";
}

/// <summary>
/// Pure .NET 10 SFNT (.ttf/.otf) and WOFF 1.0 (.woff) binary table inspector.
/// </summary>
public static class FontSfntParser
{
    private static readonly Dictionary<ushort, string> NameLabels = new()
    {
        [0] = "Copyright",
        [1] = "Font Family",
        [2] = "Font Subfamily",
        [4] = "Full Font Name",
        [5] = "Version",
        [6] = "PostScript Name",
        [8] = "Manufacturer",
        [9] = "Designer",
        [13] = "License",
        [16] = "Preferred Family",
        [17] = "Preferred Subfamily",
    };

    public static FontSfntInfo Parse(string filePath)
    {
        var info = new FontSfntInfo { FilePath = filePath };
        var data = File.ReadAllBytes(filePath);
        if (data.Length < 12) return info;

        string magic = Encoding.ASCII.GetString(data, 0, 4);
        var tableMap = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        if (magic == "wOFF" && data.Length >= 44)
        {
            info.FormatType = "WOFF 1.0 Web Font";
            ushort numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(12, 2));
            int pos = 44;
            for (int i = 0; i < numTables && pos + 20 <= data.Length; i++)
            {
                string tag = Encoding.ASCII.GetString(data, pos, 4);
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 4, 4));
                uint compLen = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 8, 4));
                uint origLen = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 12, 4));
                uint checksum = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 16, 4));
                pos += 20;

                info.Tables.Add(new SfntTableEntry(tag, $"0x{checksum:X8}", offset, origLen));
                if (tag is "name" or "head" or "hhea" or "maxp" or "OS/2" or "post" && offset + compLen <= data.Length)
                {
                    var chunk = data[(int)offset..(int)(offset + compLen)];
                    if (compLen < origLen)
                    {
                        try
                        {
                            using var ms = new MemoryStream(chunk);
                            using var zs = new ZLibStream(ms, CompressionMode.Decompress);
                            using var outMs = new MemoryStream();
                            zs.CopyTo(outMs);
                            chunk = outMs.ToArray();
                        }
                        catch { continue; }
                    }
                    tableMap[tag] = chunk;
                }
            }
        }
        else if (magic is "OTTO" or "true" or "typ1" || (data[0] == 0 && data[1] == 1 && data[2] == 0 && data[3] == 0))
        {
            info.FormatType = magic == "OTTO" ? "OpenType (CFF)" : "TrueType (SFNT)";
            ushort numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4, 2));
            int pos = 12;
            for (int i = 0; i < numTables && pos + 16 <= data.Length; i++)
            {
                string tag = Encoding.ASCII.GetString(data, pos, 4);
                uint checksum = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 4, 4));
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 8, 4));
                uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 12, 4));
                pos += 16;

                info.Tables.Add(new SfntTableEntry(tag, $"0x{checksum:X8}", offset, length));
                if (tag is "name" or "head" or "hhea" or "maxp" or "OS/2" or "post" && offset + length <= data.Length)
                    tableMap[tag] = data[(int)offset..(int)(offset + length)];
            }
        }

        if (tableMap.TryGetValue("name", out var nameTb))
            ParseNameTable(nameTb, info);

        if (tableMap.TryGetValue("head", out var headTb) && headTb.Length >= 54)
        {
            ushort upem = BinaryPrimitives.ReadUInt16BigEndian(headTb.AsSpan(18, 2));
            short xmin = BinaryPrimitives.ReadInt16BigEndian(headTb.AsSpan(36, 2));
            short ymin = BinaryPrimitives.ReadInt16BigEndian(headTb.AsSpan(38, 2));
            short xmax = BinaryPrimitives.ReadInt16BigEndian(headTb.AsSpan(40, 2));
            short ymax = BinaryPrimitives.ReadInt16BigEndian(headTb.AsSpan(42, 2));
            info.Metrics["Units Per Em"] = upem.ToString();
            info.Metrics["Bounding Box"] = $"[{xmin}, {ymin}, {xmax}, {ymax}]";
        }

        if (tableMap.TryGetValue("maxp", out var maxpTb) && maxpTb.Length >= 6)
            info.Metrics["Total Glyphs"] = BinaryPrimitives.ReadUInt16BigEndian(maxpTb.AsSpan(4, 2)).ToString("N0");

        if (tableMap.TryGetValue("hhea", out var hheaTb) && hheaTb.Length >= 10)
        {
            info.Metrics["Ascender"] = BinaryPrimitives.ReadInt16BigEndian(hheaTb.AsSpan(4, 2)).ToString();
            info.Metrics["Descender"] = BinaryPrimitives.ReadInt16BigEndian(hheaTb.AsSpan(6, 2)).ToString();
            info.Metrics["Line Gap"] = BinaryPrimitives.ReadInt16BigEndian(hheaTb.AsSpan(8, 2)).ToString();
        }

        if (tableMap.TryGetValue("OS/2", out var os2Tb) && os2Tb.Length >= 62)
        {
            ushort wt = BinaryPrimitives.ReadUInt16BigEndian(os2Tb.AsSpan(4, 2));
            string vendor = Encoding.ASCII.GetString(os2Tb, 58, 4).Trim('\0', ' ');
            info.Metrics["Weight Class"] = wt.ToString();
            if (!string.IsNullOrWhiteSpace(vendor)) info.Metrics["Vendor ID"] = vendor;
        }

        if (tableMap.TryGetValue("post", out var postTb) && postTb.Length >= 16)
        {
            double italic = BinaryPrimitives.ReadInt32BigEndian(postTb.AsSpan(4, 4)) / 65536.0;
            uint isFixed = BinaryPrimitives.ReadUInt32BigEndian(postTb.AsSpan(12, 4));
            info.Metrics["Italic Angle"] = $"{italic:0.0}°";
            info.Metrics["Monospaced"] = isFixed != 0 ? "Yes" : "No";
        }

        return info;
    }

    private static void ParseNameTable(byte[] tb, FontSfntInfo info)
    {
        if (tb.Length < 6) return;
        ushort count = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(2, 2));
        ushort strOffset = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(4, 2));
        int pos = 6;
        for (int i = 0; i < count && pos + 12 <= tb.Length; i++)
        {
            ushort platId = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(pos, 2));
            ushort nameId = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(pos + 6, 2));
            ushort len = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(pos + 8, 2));
            ushort off = BinaryPrimitives.ReadUInt16BigEndian(tb.AsSpan(pos + 10, 2));
            pos += 12;

            if (!NameLabels.TryGetValue(nameId, out var label)) continue;
            int sStart = strOffset + off;
            if (sStart + len > tb.Length) continue;

            string text = (platId is 0 or 3)
                ? Encoding.BigEndianUnicode.GetString(tb, sStart, len).Trim('\0', ' ')
                : Encoding.Latin1.GetString(tb, sStart, len).Trim('\0', ' ');

            if (!string.IsNullOrWhiteSpace(text) && (platId == 3 || !info.Names.ContainsKey(label)))
                info.Names[label] = text;
        }
    }
}
