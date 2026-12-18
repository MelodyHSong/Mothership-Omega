using System.IO;
using System.Text;

namespace Mothership.Editor;

public sealed record LoadedDocument(
    string FilePath,
    string Content,
    bool HasUtf8Bom,
    string LineEnding,
    bool IsReadOnlyTail,
    DateTime LastWriteUtc,
    string? Notice = null);

/// <summary>
/// Safe Windows + PowerShell file I/O for the built-in editor:
/// preserves original CRLF/LF line endings and UTF-8 BOM, guards against >25 MB files,
/// and tracks external modification timestamps to prevent silent overwrites.
/// </summary>
public static class EditorDocumentHelper
{
    public const long LargeFileLimitBytes = 25L * 1024 * 1024;
    private const int TailBytes = 128 * 1024;

    public static LoadedDocument Load(string filePath)
    {
        var fi = new FileInfo(filePath);
        if (!fi.Exists)
            throw new FileNotFoundException("File not found.", filePath);

        if (fi.Length > LargeFileLimitBytes)
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long start = Math.Max(0, fi.Length - TailBytes);
            fs.Seek(start, SeekOrigin.Begin);
            var tailBuf = new byte[fi.Length - start];
            int read = fs.Read(tailBuf, 0, tailBuf.Length);
            var tailText = Encoding.UTF8.GetString(tailBuf, 0, read);
            var notice = $"Large file guard ({fi.Length / (1024.0 * 1024.0):0.1} MB > 25 MB): opened last {TailBytes / 1024} KB in Read-Only mode.";
            return new LoadedDocument(filePath, tailText, false, "\r\n", true, fi.LastWriteTimeUtc, notice);
        }

        var rawBytes = File.ReadAllBytes(filePath);
        bool hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
        var text = hasBom
            ? Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3)
            : Encoding.UTF8.GetString(rawBytes);

        string lineEnding = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return new LoadedDocument(filePath, text, hasBom, lineEnding, false, fi.LastWriteTimeUtc);
    }

    public static DateTime Save(string filePath, string content, bool useUtf8Bom, string lineEnding)
    {
        // Normalize line endings cleanly to the document's preserved style
        var normalized = content.Replace("\r\n", "\n").Replace("\r", "\n");
        if (lineEnding == "\r\n")
            normalized = normalized.Replace("\n", "\r\n");

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: useUtf8Bom);
        File.WriteAllText(filePath, normalized, encoding);
        return File.GetLastWriteTimeUtc(filePath);
    }
}
