using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Mothership.App;

public sealed record PrismOpDescriptor(
    string Id,
    string Category,
    string Name,
    string Description,
    string? Param1Label = null,
    string Param1Default = "",
    string? Param2Label = null,
    string Param2Default = "");

public sealed class PrismRecipeStep
{
    public string InstanceId { get; init; } = Guid.NewGuid().ToString("N")[..6];
    public required PrismOpDescriptor Op { get; init; }
    public bool Enabled { get; set; } = true;
    public string Param1 { get; set; } = "";
    public string Param2 { get; set; } = "";
}

public sealed record PrismBakeResult(
    bool Success,
    string Output,
    string? Error,
    int StepsExecuted,
    double ElapsedMs);

/// <summary>
/// Pure .NET 10 CyberChef-inspired Recipe Engine ("Prism"):
/// - Cryptography: AES-256-GCM (PBKDF2-SHA256), HMAC-SHA256, SHA-256/512/1, MD5, XOR, ROT13, Caesar, Atbash, Password/UUID
/// - Encoding: Base64, Base64URL, Hex, Binary, URL, HTML Entities, Unicode Escapes, JWT Decoder, GZip
/// - Code Tidy: JSON (Prettify/Minify/Sort Keys), XML/XAML, HTML, CSS (Prettify/Minify), JS/C-Style Tidy, SQL Prettify
/// - Text/Regex: Regex Extract & Replace, Sort/Unique/Reverse/Normalize
/// </summary>
public static class PrismChefEngine
{
    public static readonly IReadOnlyList<PrismOpDescriptor> Catalog =
    [
        // --- CRYPTOGRAPHY & ENCRYPTION ---
        new("aes_enc", "Crypto", "AES-256-GCM Encrypt", "Authenticated encryption with PBKDF2-SHA256 key derivation (Base64 output)", "Passphrase", ""),
        new("aes_dec", "Crypto", "AES-256-GCM Decrypt", "Decrypt a Prism AES-256-GCM Base64 payload using passphrase", "Passphrase", ""),
        new("hmac_sha256", "Crypto", "HMAC-SHA256", "Compute keyed HMAC-SHA256 hex digest", "Secret Key", ""),
        new("sha256", "Crypto", "SHA-256 Hash", "Compute lowercase SHA-256 hex digest"),
        new("sha512", "Crypto", "SHA-512 Hash", "Compute lowercase SHA-512 hex digest"),
        new("sha1", "Crypto", "SHA-1 Hash", "Compute lowercase SHA-1 hex digest"),
        new("md5", "Crypto", "MD5 Hash", "Compute lowercase MD5 hex digest"),
        new("xor", "Crypto", "XOR Cipher", "Apply repeating-key XOR cipher (UTF-8 key -> Base64 or Hex)", "Key", "key", "Mode (hex/text)", "hex"),
        new("rot13", "Crypto", "ROT13", "Rotate ASCII letters by 13 positions"),
        new("caesar", "Crypto", "Caesar Cipher", "Shift ASCII letters by N (-25..25)", "Shift", "3"),
        new("atbash", "Crypto", "Atbash Cipher", "Mirror alphabet A↔Z, a↔z"),
        new("gen_pass", "Crypto", "Generate Password", "Generate cryptographically strong random password (ignores input)", "Length", "24"),
        new("gen_uuid", "Crypto", "Generate UUID v4", "Generate N random UUID v4 identifiers", "Count", "1"),

        // --- ENCODING & COMPRESSION ---
        new("to_b64", "Encoding", "To Base64", "Encode UTF-8 text as Base64"),
        new("from_b64", "Encoding", "From Base64", "Decode Base64 back to UTF-8 text"),
        new("to_b64url", "Encoding", "To Base64URL", "URL-safe Base64 without padding"),
        new("from_b64url", "Encoding", "From Base64URL", "Decode URL-safe Base64"),
        new("to_hex", "Encoding", "To Hex", "Encode UTF-8 bytes as hex pairs", "Delimiter", " "),
        new("from_hex", "Encoding", "From Hex", "Decode hex bytes back to UTF-8 text"),
        new("to_bin", "Encoding", "To Binary", "Encode UTF-8 bytes as 8-bit binary"),
        new("from_bin", "Encoding", "From Binary", "Decode 8-bit binary back to UTF-8 text"),
        new("url_enc", "Encoding", "URL Encode", "Percent-encode URI text"),
        new("url_dec", "Encoding", "URL Decode", "Decode percent-encoded URI text"),
        new("html_enc", "Encoding", "HTML Entity Encode", "Escape <, >, &, quotes into HTML entities"),
        new("html_dec", "Encoding", "HTML Entity Decode", "Decode HTML entities back to text"),
        new("uni_esc", "Encoding", "Unicode Escape (\\uXXXX)", "Escape non-ASCII characters as \\uXXXX"),
        new("uni_unesc", "Encoding", "Unicode Unescape", "Decode \\uXXXX escape sequences"),
        new("jwt_dec", "Encoding", "JWT Decode", "Inspect JWT Header, Payload JSON & Expiration timestamp"),
        new("gzip_enc", "Encoding", "GZip Compress (Base64)", "Compress text with GZip and output Base64"),
        new("gzip_dec", "Encoding", "GZip Decompress (Base64)", "Decompress a Base64 GZip payload"),

        // --- CODE TIDY & FORMATTERS ---
        new("json_pretty", "Code Tidy", "JSON Prettify", "Format JSON with clean 2-space indentation"),
        new("json_min", "Code Tidy", "JSON Minify", "Compact JSON into a single line"),
        new("json_sort", "Code Tidy", "JSON Sort Keys", "Recursively sort JSON object keys A–Z and prettify"),
        new("xml_pretty", "Code Tidy", "XML / XAML Prettify", "Format XML/XAML with clean indentation"),
        new("xml_min", "Code Tidy", "XML / XAML Minify", "Compact XML/XAML removing insignificant whitespace"),
        new("html_pretty", "Code Tidy", "HTML Code Tidy", "Indent HTML markup cleanly tag-by-tag"),
        new("css_pretty", "Code Tidy", "CSS Code Tidy", "Format CSS rules & declarations cleanly"),
        new("css_min", "Code Tidy", "CSS Minify", "Strip comments & extra whitespace from CSS"),
        new("c_tidy", "Code Tidy", "JS / C-Style Code Tidy", "Format C#, JavaScript, TypeScript, GLSL, or C++ braces & indentation"),
        new("sql_pretty", "Code Tidy", "SQL Prettify", "Uppercase SQL keywords and align major clauses"),

        // --- TEXT & REGEX ---
        new("regex_extract", "Text", "Regex Extract Matches", "Extract all matches of a regular expression (one per line)", "Pattern", @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b"),
        new("regex_replace", "Text", "Regex Find & Replace", "Replace regex matches ($1 groups supported)", "Pattern", "", "Replacement", ""),
        new("sort_lines", "Text", "Sort Lines (A–Z)", "Sort lines alphabetically"),
        new("unique_lines", "Text", "Deduplicate Lines", "Keep unique lines preserving order"),
        new("reverse_text", "Text", "Reverse Text", "Reverse character order"),
        new("trim_norm", "Text", "Trim & Normalize Spaces", "Trim line edges and collapse repeated blank lines"),
        new("stats", "Text", "Text & Byte Telemetry", "Count bytes, characters, words, and lines"),
    ];

    public static PrismOpDescriptor? FindOp(string id) =>
        Catalog.FirstOrDefault(o => o.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static PrismBakeResult Bake(string input, IEnumerable<PrismRecipeStep> recipe)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string current = input ?? "";
        int ran = 0;

        foreach (var step in recipe)
        {
            if (!step.Enabled) continue;
            try
            {
                current = ExecuteStep(current, step);
                ran++;
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new PrismBakeResult(false, current, $"[{step.Op.Name}] {ex.Message}", ran, sw.Elapsed.TotalMilliseconds);
            }
        }

        sw.Stop();
        return new PrismBakeResult(true, current, null, ran, sw.Elapsed.TotalMilliseconds);
    }

    private static string ExecuteStep(string input, PrismRecipeStep step) => step.Op.Id switch
    {
        "aes_enc" => AesGcmEncrypt(input, step.Param1),
        "aes_dec" => AesGcmDecrypt(input, step.Param1),
        "hmac_sha256" => ComputeHmacSha256(input, step.Param1),
        "sha256" => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant(),
        "sha512" => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant(),
        "sha1" => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant(),
        "md5" => Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant(),
        "xor" => ApplyXor(input, step.Param1, step.Param2),
        "rot13" => CaesarShift(input, 13),
        "caesar" => CaesarShift(input, int.TryParse(step.Param1.Trim(), out var sh) ? sh : 3),
        "atbash" => Atbash(input),
        "gen_pass" => GeneratePassword(int.TryParse(step.Param1.Trim(), out var len) ? len : 24),
        "gen_uuid" => GenerateUuids(int.TryParse(step.Param1.Trim(), out var cnt) ? cnt : 1),

        "to_b64" => Convert.ToBase64String(Encoding.UTF8.GetBytes(input)),
        "from_b64" => Encoding.UTF8.GetString(Convert.FromBase64String(CleanBase64(input))),
        "to_b64url" => Convert.ToBase64String(Encoding.UTF8.GetBytes(input)).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        "from_b64url" => Encoding.UTF8.GetString(DecodeBase64Url(input)),
        "to_hex" => ToHex(input, step.Param1),
        "from_hex" => FromHex(input),
        "to_bin" => string.Join(" ", Encoding.UTF8.GetBytes(input).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))),
        "from_bin" => FromBinary(input),
        "url_enc" => Uri.EscapeDataString(input),
        "url_dec" => Uri.UnescapeDataString(input.Replace('+', ' ')),
        "html_enc" => WebUtility.HtmlEncode(input),
        "html_dec" => WebUtility.HtmlDecode(input),
        "uni_esc" => UnicodeEscape(input),
        "uni_unesc" => Regex.Unescape(input),
        "jwt_dec" => DecodeJwt(input),
        "gzip_enc" => GzipToBase64(input),
        "gzip_dec" => GzipFromBase64(input),

        "json_pretty" => FormatJson(input, indented: true, sortKeys: false),
        "json_min" => FormatJson(input, indented: false, sortKeys: false),
        "json_sort" => FormatJson(input, indented: true, sortKeys: true),
        "xml_pretty" => XDocument.Parse(input).ToString(SaveOptions.None),
        "xml_min" => XDocument.Parse(input).ToString(SaveOptions.DisableFormatting),
        "html_pretty" => TidyHtml(input),
        "css_pretty" => TidyCss(input),
        "css_min" => MinifyCss(input),
        "c_tidy" => TidyCStyleCode(input),
        "sql_pretty" => TidySql(input),

        "regex_extract" => RegexExtract(input, step.Param1),
        "regex_replace" => string.IsNullOrEmpty(step.Param1)
            ? input
            : Regex.Replace(input, step.Param1, step.Param2 ?? "", RegexOptions.Multiline, TimeSpan.FromSeconds(1)),
        "sort_lines" => string.Join(Environment.NewLine, input.Replace("\r\n", "\n").Split('\n').OrderBy(l => l, StringComparer.OrdinalIgnoreCase)),
        "unique_lines" => string.Join(Environment.NewLine, input.Replace("\r\n", "\n").Split('\n').Distinct(StringComparer.Ordinal)),
        "reverse_text" => new string(input.Reverse().ToArray()),
        "trim_norm" => Regex.Replace(string.Join("\n", input.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())), @"\n{3,}", "\n\n").Trim(),
        "stats" => BuildTextStats(input),
        _ => input,
    };

    // ------------------------------------------------------------------
    // CRYPTOGRAPHY IMPLEMENTATIONS
    // ------------------------------------------------------------------
    private static string AesGcmEncrypt(string plainText, string passphrase)
    {
        if (string.IsNullOrEmpty(passphrase))
            throw new ArgumentException("Enter a passphrase to encrypt.");

        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 100_000, HashAlgorithmName.SHA256, 32);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[16];

        using (var aes = new AesGcm(key, 16))
            aes.Encrypt(nonce, plainBytes, cipher, tag);

        // Format: [1B version=1][16B salt][12B nonce][16B tag][ciphertext]
        var packed = new byte[1 + 16 + 12 + 16 + cipher.Length];
        packed[0] = 1;
        Buffer.BlockCopy(salt, 0, packed, 1, 16);
        Buffer.BlockCopy(nonce, 0, packed, 17, 12);
        Buffer.BlockCopy(tag, 0, packed, 29, 16);
        Buffer.BlockCopy(cipher, 0, packed, 45, cipher.Length);
        return Convert.ToBase64String(packed);
    }

    private static string AesGcmDecrypt(string base64Payload, string passphrase)
    {
        if (string.IsNullOrEmpty(passphrase))
            throw new ArgumentException("Enter the passphrase to decrypt.");

        var packed = Convert.FromBase64String(CleanBase64(base64Payload));
        if (packed.Length < 45 || packed[0] != 1)
            throw new CryptographicException("Not a valid Prism AES-256-GCM payload.");

        var salt = packed[1..17];
        var nonce = packed[17..29];
        var tag = packed[29..45];
        var cipher = packed[45..];
        var key = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 100_000, HashAlgorithmName.SHA256, 32);
        var plain = new byte[cipher.Length];

        using (var aes = new AesGcm(key, 16))
            aes.Decrypt(nonce, cipher, tag, plain);

        return Encoding.UTF8.GetString(plain);
    }

    private static string ComputeHmacSha256(string input, string key)
    {
        var kBytes = Encoding.UTF8.GetBytes(key ?? "");
        var dBytes = Encoding.UTF8.GetBytes(input);
        return Convert.ToHexString(HMACSHA256.HashData(kBytes, dBytes)).ToLowerInvariant();
    }

    private static string ApplyXor(string input, string key, string mode)
    {
        if (string.IsNullOrEmpty(key)) return input;
        var kBytes = Encoding.UTF8.GetBytes(key);
        bool hexMode = mode.Trim().Equals("hex", StringComparison.OrdinalIgnoreCase);

        byte[] data;
        if (hexMode && IsLikelyHex(input))
        {
            var clean = Regex.Replace(input, @"\s+", "");
            data = Convert.FromHexString(clean);
            for (int i = 0; i < data.Length; i++) data[i] ^= kBytes[i % kBytes.Length];
            return Encoding.UTF8.GetString(data);
        }

        data = Encoding.UTF8.GetBytes(input);
        for (int i = 0; i < data.Length; i++) data[i] ^= kBytes[i % kBytes.Length];
        return hexMode ? Convert.ToHexString(data).ToLowerInvariant() : Encoding.UTF8.GetString(data);
    }

    private static bool IsLikelyHex(string s)
    {
        var clean = Regex.Replace(s.Trim(), @"\s+", "");
        return clean.Length >= 2 && clean.Length % 2 == 0 && Regex.IsMatch(clean, "^[0-9a-fA-F]+$");
    }

    private static string CaesarShift(string s, int shift)
    {
        int n = ((shift % 26) + 26) % 26;
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z') sb.Append((char)('A' + (c - 'A' + n) % 26));
            else if (c is >= 'a' and <= 'z') sb.Append((char)('a' + (c - 'a' + n) % 26));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string Atbash(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z') sb.Append((char)('Z' - (c - 'A')));
            else if (c is >= 'a' and <= 'z') sb.Append((char)('z' - (c - 'a')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string GeneratePassword(int length)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*-_=+?";
        length = Math.Clamp(length, 8, 128);
        var chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }

    private static string GenerateUuids(int count)
    {
        count = Math.Clamp(count, 1, 50);
        return string.Join(Environment.NewLine, Enumerable.Range(0, count).Select(_ => Guid.NewGuid().ToString()));
    }

    // ------------------------------------------------------------------
    // ENCODING & COMPRESSION IMPLEMENTATIONS
    // ------------------------------------------------------------------
    private static string CleanBase64(string s)
    {
        var clean = Regex.Replace(s.Trim(), @"\s+", "");
        int mod = clean.Length % 4;
        if (mod > 0) clean += new string('=', 4 - mod);
        return clean;
    }

    private static byte[] DecodeBase64Url(string s)
    {
        var std = CleanBase64(s.Replace('-', '+').Replace('_', '/'));
        return Convert.FromBase64String(std);
    }

    private static string ToHex(string input, string delim)
    {
        var bytes = Encoding.UTF8.GetBytes(input);
        return string.Join(delim ?? "", bytes.Select(b => b.ToString("x2")));
    }

    private static string FromHex(string input)
    {
        var clean = Regex.Replace(input, @"0x|[^0-9a-fA-F]", "", RegexOptions.IgnoreCase);
        if (clean.Length % 2 != 0) throw new FormatException("Hex input must have an even number of hex digits.");
        return Encoding.UTF8.GetString(Convert.FromHexString(clean));
    }

    private static string FromBinary(string input)
    {
        var bits = Regex.Replace(input, @"[^01]", "");
        if (bits.Length == 0 || bits.Length % 8 != 0) throw new FormatException("Binary input must be a multiple of 8 bits.");
        var bytes = new byte[bits.Length / 8];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(bits.Substring(i * 8, 8), 2);
        return Encoding.UTF8.GetString(bytes);
    }

    private static string UnicodeEscape(string input)
    {
        var sb = new StringBuilder();
        foreach (char c in input)
        {
            if (c > 127) sb.Append($"\\u{(int)c:x4}");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string DecodeJwt(string token)
    {
        var parts = token.Trim().Split('.');
        if (parts.Length < 2) throw new FormatException("Not a valid JWT (expected header.payload[.signature]).");

        var headerJson = Encoding.UTF8.GetString(DecodeBase64Url(parts[0]));
        var payloadJson = Encoding.UTF8.GetString(DecodeBase64Url(parts[1]));

        var sb = new StringBuilder();
        sb.AppendLine("=== JWT HEADER ===");
        sb.AppendLine(FormatJson(headerJson, indented: true, sortKeys: false));
        sb.AppendLine();
        sb.AppendLine("=== JWT PAYLOAD ===");
        sb.AppendLine(FormatJson(payloadJson, indented: true, sortKeys: false));

        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.TryGetProperty("exp", out var expEl) && expEl.TryGetInt64(out var expSec))
            {
                var expDt = DateTimeOffset.FromUnixTimeSeconds(expSec).ToLocalTime();
                var expired = expDt < DateTimeOffset.Now;
                sb.AppendLine();
                sb.AppendLine($"Expiration (exp): {expDt:yyyy-MM-dd HH:mm:ss zzz}  {(expired ? "[EXPIRED]" : "[VALID]")}");
            }
        }
        catch { }

        if (parts.Length >= 3)
        {
            sb.AppendLine();
            sb.AppendLine($"Signature ({parts[2].Length} chars): {parts[2]}");
        }
        return sb.ToString();
    }

    private static string GzipToBase64(string input)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            var bytes = Encoding.UTF8.GetBytes(input);
            gz.Write(bytes, 0, bytes.Length);
        }
        return Convert.ToBase64String(ms.ToArray());
    }

    private static string GzipFromBase64(string b64)
    {
        var raw = Convert.FromBase64String(CleanBase64(b64));
        using var src = new MemoryStream(raw);
        using var gz = new GZipStream(src, CompressionMode.Decompress);
        using var dst = new MemoryStream();
        gz.CopyTo(dst);
        return Encoding.UTF8.GetString(dst.ToArray());
    }

    // ------------------------------------------------------------------
    // CODE TIDY & FORMATTERS
    // ------------------------------------------------------------------
    private static string FormatJson(string raw, bool indented, bool sortKeys)
    {
        var node = JsonNode.Parse(raw) ?? throw new JsonException("Empty JSON");
        if (sortKeys) node = SortJsonNode(node) ?? node;
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = indented });
    }

    private static JsonNode? SortJsonNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var sorted = new JsonObject();
            foreach (var kv in obj.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                sorted[kv.Key] = SortJsonNode(kv.Value?.DeepClone());
            return sorted;
        }
        if (node is JsonArray arr)
        {
            var next = new JsonArray();
            foreach (var item in arr)
                next.Add(SortJsonNode(item?.DeepClone()));
            return next;
        }
        return node;
    }

    private static string TidyHtml(string raw)
    {
        var voidTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" };

        var tokens = Regex.Split(raw.Trim(), @"(?=<)|(?<=>)")
            .Select(t => t.Trim())
            .Where(t => t.Length > 0);

        var sb = new StringBuilder();
        int indent = 0;
        foreach (var tok in tokens)
        {
            if (tok.StartsWith("</", StringComparison.Ordinal))
            {
                indent = Math.Max(0, indent - 1);
                sb.Append(' ', indent * 2).AppendLine(tok);
            }
            else if (tok.StartsWith("<", StringComparison.Ordinal) && !tok.StartsWith("<!", StringComparison.Ordinal) && !tok.StartsWith("<?", StringComparison.Ordinal))
            {
                sb.Append(' ', indent * 2).AppendLine(tok);
                var m = Regex.Match(tok, @"^<([A-Za-z0-9\-]+)");
                bool selfClose = tok.EndsWith("/>", StringComparison.Ordinal) || (m.Success && voidTags.Contains(m.Groups[1].Value));
                if (!selfClose) indent++;
            }
            else
            {
                sb.Append(' ', indent * 2).AppendLine(tok);
            }
        }
        return sb.ToString().TrimEnd();
    }

    private static string TidyCss(string raw)
    {
        var compact = Regex.Replace(raw.Trim(), @"\s+", " ");
        var sb = new StringBuilder();
        int indent = 0;
        for (int i = 0; i < compact.Length; i++)
        {
            char c = compact[i];
            if (c == '{')
            {
                sb.AppendLine(" {");
                indent++;
                sb.Append(' ', indent * 2);
            }
            else if (c == '}')
            {
                indent = Math.Max(0, indent - 1);
                sb.AppendLine();
                sb.Append(' ', indent * 2).AppendLine("}");
                if (indent == 0) sb.AppendLine();
                else sb.Append(' ', indent * 2);
            }
            else if (c == ';')
            {
                sb.AppendLine(";");
                sb.Append(' ', indent * 2);
            }
            else
            {
                if (c == ' ' && sb.Length > 0 && sb[^1] is ' ' or '\n') continue;
                sb.Append(c);
            }
        }
        return Regex.Replace(sb.ToString(), @"[ \t]+\r?\n", "\n").Trim();
    }

    private static string MinifyCss(string raw)
    {
        var s = Regex.Replace(raw, @"/\*[\s\S]*?\*/", "");
        s = Regex.Replace(s, @"\s+", " ");
        s = Regex.Replace(s, @"\s*([{}:;,>~])\s*", "$1");
        s = s.Replace(";}", "}");
        return s.Trim();
    }

    private static string TidyCStyleCode(string raw)
    {
        var sb = new StringBuilder();
        int indent = 0;
        bool inStr = false;
        char strCh = '\0';
        var lines = raw.Replace("\r\n", "\n").Split('\n');

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0) { sb.AppendLine(); continue; }

            if (line.StartsWith('}') || line.StartsWith("case ", StringComparison.Ordinal) || line.StartsWith("default:", StringComparison.Ordinal))
            {
                int eff = line.StartsWith('}') ? Math.Max(0, indent - 1) : Math.Max(0, indent - 1);
                sb.Append(' ', eff * 4).AppendLine(line);
            }
            else
            {
                sb.Append(' ', indent * 4).AppendLine(line);
            }

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == strCh) inStr = false;
                    continue;
                }
                if (c is '"' or '\'') { inStr = true; strCh = c; continue; }
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
                if (c == '{') indent++;
                else if (c == '}') indent = Math.Max(0, indent - 1);
            }
        }
        return sb.ToString().TrimEnd();
    }

    private static string TidySql(string raw)
    {
        var s = Regex.Replace(raw.Trim(), @"\s+", " ");
        string[] keywords = ["SELECT", "FROM", "WHERE", "INNER JOIN", "LEFT JOIN", "RIGHT JOIN", "FULL JOIN", "JOIN", "ON", "GROUP BY", "HAVING", "ORDER BY", "LIMIT", "OFFSET", "INSERT INTO", "VALUES", "UPDATE", "SET", "DELETE FROM", "UNION ALL", "UNION", "AND", "OR", "AS", "DISTINCT"];
        foreach (var kw in keywords)
            s = Regex.Replace(s, $@"\b{Regex.Escape(kw)}\b", kw, RegexOptions.IgnoreCase);

        string[] breakBefore = ["SELECT", "FROM", "WHERE", "INNER JOIN", "LEFT JOIN", "RIGHT JOIN", "FULL JOIN", "JOIN", "GROUP BY", "HAVING", "ORDER BY", "LIMIT", "VALUES", "SET", "UNION ALL", "UNION"];
        foreach (var kw in breakBefore)
            s = Regex.Replace(s, $@"\s+\b({Regex.Escape(kw)})\b", "\n$1");

        s = Regex.Replace(s, @"\s+(AND|OR)\s+", "\n  $1 ");
        return s.Trim();
    }

    private static string RegexExtract(string input, string pattern)
    {
        if (string.IsNullOrEmpty(pattern)) return "";
        var matches = Regex.Matches(input, pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));
        return string.Join(Environment.NewLine, matches.Cast<Match>().Select(m => m.Value));
    }

    private static string BuildTextStats(string input)
    {
        var bytes = Encoding.UTF8.GetByteCount(input);
        var lines = string.IsNullOrEmpty(input) ? 0 : input.Replace("\r\n", "\n").Split('\n').Length;
        var words = Regex.Matches(input, @"\S+").Count;
        return $"Bytes (UTF-8): {bytes:N0}\nCharacters:    {input.Length:N0}\nWords:         {words:N0}\nLines:         {lines:N0}";
    }
}
