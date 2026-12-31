using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Mothership.Viewer;

public sealed record DocumentInspectResult(
    string FormatLabel,
    string Title,
    string Author,
    string HtmlDocument,
    string PlainText,
    int WordCount,
    int ParagraphCount,
    int SectionCount);

/// <summary>
/// Zero-dependency pure C# document &amp; web renderer for Inspector Workstation:
/// - Markdown (.md, .markdown) -> styled dark-cosmic HTML (headings, tables, code fences, checklists, quotes)
/// - Word (.docx) -> OOXML word/document.xml + docProps/core.xml parser
/// - OpenDocument (.odt) -> ODF content.xml + meta.xml parser
/// - E-Book (.epub) -> container.xml + OPF metadata + spine chapter extractor
/// </summary>
public static partial class DocumentInspectors
{
    public static DocumentInspectResult RenderMarkdownFile(string filePath)
    {
        var raw = File.ReadAllText(filePath, Encoding.UTF8);
        var title = Path.GetFileNameWithoutExtension(filePath);
        var firstH1 = Regex.Match(raw, @"^#\s+(.+)$", RegexOptions.Multiline);
        if (firstH1.Success) title = firstH1.Groups[1].Value.Trim();

        var bodyHtml = MarkdownToHtml(raw);
        var words = CountWords(raw);
        var paras = raw.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.RemoveEmptyEntries).Length;

        return new DocumentInspectResult(
            FormatLabel: "Markdown",
            Title: title,
            Author: "",
            HtmlDocument: WrapCosmicHtml(title, bodyHtml),
            PlainText: raw,
            WordCount: words,
            ParagraphCount: paras,
            SectionCount: Math.Max(1, Regex.Matches(raw, @"^#{1,3}\s+", RegexOptions.Multiline).Count));
    }

    public static DocumentInspectResult ParseDocx(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);
        string title = Path.GetFileNameWithoutExtension(filePath);
        string author = "";

        var coreEntry = zip.GetEntry("docProps/core.xml");
        if (coreEntry is not null)
        {
            try
            {
                using var cs = coreEntry.Open();
                var coreDoc = XDocument.Load(cs);
                XNamespace dc = "http://purl.org/dc/elements/1.1/";
                var t = coreDoc.Descendants(dc + "title").FirstOrDefault()?.Value?.Trim();
                var a = coreDoc.Descendants(dc + "creator").FirstOrDefault()?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(t)) title = t;
                if (!string.IsNullOrWhiteSpace(a)) author = a;
            }
            catch { }
        }

        var docEntry = zip.GetEntry("word/document.xml")
            ?? throw new InvalidDataException("Invalid DOCX: missing word/document.xml");

        using var ds = docEntry.Open();
        var xdoc = XDocument.Load(ds);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        var html = new StringBuilder();
        var plain = new StringBuilder();
        int paragraphs = 0;
        int headings = 0;

        var body = xdoc.Descendants(w + "body").FirstOrDefault();
        if (body is not null)
        {
            foreach (var node in body.Elements())
            {
                if (node.Name == w + "p")
                {
                    var style = node.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val")?.Value ?? "";
                    var isList = node.Element(w + "pPr")?.Element(w + "numPr") is not null;
                    var pHtml = new StringBuilder();
                    var pPlain = new StringBuilder();

                    foreach (var run in node.Descendants(w + "r"))
                    {
                        var rPr = run.Element(w + "rPr");
                        bool bold = rPr?.Element(w + "b") is not null;
                        bool italic = rPr?.Element(w + "i") is not null;
                        bool under = rPr?.Element(w + "u") is not null;

                        var text = string.Concat(run.Elements(w + "t").Select(t => t.Value));
                        if (run.Elements(w + "br").Any()) text += "\n";
                        if (run.Elements(w + "tab").Any()) text += "    ";
                        if (text.Length == 0) continue;

                        pPlain.Append(text);
                        var enc = WebUtility.HtmlEncode(text).Replace("\n", "<br/>");
                        if (bold) enc = $"<strong>{enc}</strong>";
                        if (italic) enc = $"<em>{enc}</em>";
                        if (under) enc = $"<u>{enc}</u>";
                        pHtml.Append(enc);
                    }

                    var plainStr = pPlain.ToString().Trim();
                    if (plainStr.Length == 0) continue;
                    paragraphs++;
                    plain.AppendLine(plainStr);
                    plain.AppendLine();

                    if (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(style["Heading".Length..], out var lvl))
                    {
                        lvl = Math.Clamp(lvl, 1, 6);
                        headings++;
                        html.AppendLine($"<h{lvl}>{pHtml}</h{lvl}>");
                    }
                    else if (style.Equals("Title", StringComparison.OrdinalIgnoreCase))
                    {
                        headings++;
                        html.AppendLine($"<h1>{pHtml}</h1>");
                    }
                    else if (isList)
                    {
                        html.AppendLine($"<p class=\"bullet\">• {pHtml}</p>");
                    }
                    else
                    {
                        html.AppendLine($"<p>{pHtml}</p>");
                    }
                }
                else if (node.Name == w + "tbl")
                {
                    html.AppendLine("<table>");
                    bool firstRow = true;
                    foreach (var tr in node.Elements(w + "tr"))
                    {
                        html.Append("<tr>");
                        foreach (var tc in tr.Elements(w + "tc"))
                        {
                            var cellText = string.Join(" ", tc.Descendants(w + "t").Select(t => t.Value)).Trim();
                            plain.Append(cellText).Append('\t');
                            var tag = firstRow ? "th" : "td";
                            html.Append($"<{tag}>{WebUtility.HtmlEncode(cellText)}</{tag}>");
                        }
                        html.AppendLine("</tr>");
                        plain.AppendLine();
                        firstRow = false;
                    }
                    html.AppendLine("</table>");
                }
            }
        }

        var plainFull = plain.ToString();
        return new DocumentInspectResult(
            FormatLabel: "Word DOCX",
            Title: title,
            Author: author,
            HtmlDocument: WrapCosmicHtml(title, html.ToString()),
            PlainText: plainFull,
            WordCount: CountWords(plainFull),
            ParagraphCount: paragraphs,
            SectionCount: Math.Max(1, headings));
    }

    public static DocumentInspectResult ParseOdt(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);
        string title = Path.GetFileNameWithoutExtension(filePath);
        string author = "";

        var metaEntry = zip.GetEntry("meta.xml");
        if (metaEntry is not null)
        {
            try
            {
                using var ms = metaEntry.Open();
                var mdoc = XDocument.Load(ms);
                XNamespace dc = "http://purl.org/dc/elements/1.1/";
                var t = mdoc.Descendants(dc + "title").FirstOrDefault()?.Value?.Trim();
                var a = mdoc.Descendants(dc + "creator").FirstOrDefault()?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(t)) title = t;
                if (!string.IsNullOrWhiteSpace(a)) author = a;
            }
            catch { }
        }

        var contentEntry = zip.GetEntry("content.xml")
            ?? throw new InvalidDataException("Invalid ODT: missing content.xml");
        using var cs = contentEntry.Open();
        var xdoc = XDocument.Load(cs);
        XNamespace textNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

        var html = new StringBuilder();
        var plain = new StringBuilder();
        int paragraphs = 0, headings = 0;

        foreach (var el in xdoc.Descendants())
        {
            if (el.Name == textNs + "h")
            {
                var txt = el.Value.Trim();
                if (txt.Length == 0) continue;
                int lvl = int.TryParse(el.Attribute(textNs + "outline-level")?.Value, out var l) ? Math.Clamp(l, 1, 6) : 2;
                headings++;
                paragraphs++;
                html.AppendLine($"<h{lvl}>{WebUtility.HtmlEncode(txt)}</h{lvl}>");
                plain.AppendLine(txt).AppendLine();
            }
            else if (el.Name == textNs + "p")
            {
                var txt = el.Value.Trim();
                if (txt.Length == 0) continue;
                paragraphs++;
                html.AppendLine($"<p>{WebUtility.HtmlEncode(txt)}</p>");
                plain.AppendLine(txt).AppendLine();
            }
        }

        var plainFull = plain.ToString();
        return new DocumentInspectResult(
            FormatLabel: "OpenDocument ODT",
            Title: title,
            Author: author,
            HtmlDocument: WrapCosmicHtml(title, html.ToString()),
            PlainText: plainFull,
            WordCount: CountWords(plainFull),
            ParagraphCount: paragraphs,
            SectionCount: Math.Max(1, headings));
    }

    public static DocumentInspectResult ParseEpub(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);
        string title = Path.GetFileNameWithoutExtension(filePath);
        string author = "";

        var containerEntry = zip.GetEntry("META-INF/container.xml")
            ?? throw new InvalidDataException("Invalid EPUB: missing META-INF/container.xml");
        string opfPath;
        using (var cs = containerEntry.Open())
        {
            var cdoc = XDocument.Load(cs);
            opfPath = cdoc.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "rootfile")
                ?.Attribute("full-path")?.Value
                ?? throw new InvalidDataException("Invalid EPUB: missing rootfile path");
        }

        var opfEntry = zip.GetEntry(opfPath)
            ?? throw new InvalidDataException($"Invalid EPUB: missing {opfPath}");
        var opfDir = Path.GetDirectoryName(opfPath)?.Replace('\\', '/') ?? "";

        var manifest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var spineHrefs = new List<string>();
        using (var os = opfEntry.Open())
        {
            var odoc = XDocument.Load(os);
            var t = odoc.Descendants().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim();
            var a = odoc.Descendants().FirstOrDefault(e => e.Name.LocalName == "creator")?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(t)) title = t;
            if (!string.IsNullOrWhiteSpace(a)) author = a;

            foreach (var item in odoc.Descendants().Where(e => e.Name.LocalName == "item"))
            {
                var id = item.Attribute("id")?.Value;
                var href = item.Attribute("href")?.Value;
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(href))
                    manifest[id] = href;
            }
            foreach (var itemref in odoc.Descendants().Where(e => e.Name.LocalName == "itemref"))
            {
                var idref = itemref.Attribute("idref")?.Value;
                if (!string.IsNullOrEmpty(idref) && manifest.TryGetValue(idref, out var href))
                    spineHrefs.Add(href);
            }
        }

        var html = new StringBuilder();
        var plain = new StringBuilder();
        int chapters = 0;

        foreach (var href in spineHrefs.Take(40))
        {
            var full = string.IsNullOrEmpty(opfDir) ? href : $"{opfDir}/{href}";
            var entry = zip.GetEntry(full) ?? zip.GetEntry(Uri.UnescapeDataString(full));
            if (entry is null) continue;
            using var sr = new StreamReader(entry.Open(), Encoding.UTF8);
            var rawChapter = sr.ReadToEnd();
            var bodyMatch = Regex.Match(rawChapter, @"<body[^>]*>([\s\S]*?)</body>", RegexOptions.IgnoreCase);
            var inner = bodyMatch.Success ? bodyMatch.Groups[1].Value : rawChapter;
            // Strip scripts for safety
            inner = Regex.Replace(inner, @"<script[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
            chapters++;
            if (chapters > 1) html.AppendLine("<hr/>");
            html.AppendLine(inner);

            var stripped = Regex.Replace(inner, @"<[^>]+>", " ");
            plain.AppendLine(WebUtility.HtmlDecode(stripped));
        }

        var plainFull = plain.ToString();
        return new DocumentInspectResult(
            FormatLabel: "EPUB Book",
            Title: title,
            Author: author,
            HtmlDocument: WrapCosmicHtml(title, html.ToString()),
            PlainText: plainFull,
            WordCount: CountWords(plainFull),
            ParagraphCount: Math.Max(1, plainFull.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length),
            SectionCount: Math.Max(1, chapters));
    }

    public static string MarkdownToHtml(string md)
    {
        var lines = md.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        bool inCode = false;
        bool inList = false;
        bool inTable = false;

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            if (line.TrimStart().StartsWith("```"))
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                if (inTable) { sb.AppendLine("</tbody></table>"); inTable = false; }
                if (!inCode)
                {
                    inCode = true;
                    sb.AppendLine("<pre><code>");
                }
                else
                {
                    inCode = false;
                    sb.AppendLine("</code></pre>");
                }
                continue;
            }

            if (inCode)
            {
                sb.AppendLine(WebUtility.HtmlEncode(line));
                continue;
            }

            var trim = line.Trim();
            if (trim.Length == 0)
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                if (inTable) { sb.AppendLine("</tbody></table>"); inTable = false; }
                continue;
            }

            // Markdown table detection
            if (trim.Contains('|') && !inTable && i + 1 < lines.Length && TableDividerRegex().IsMatch(lines[i + 1].Trim()))
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                inTable = true;
                var headers = SplitMdTableRow(trim);
                sb.Append("<table><thead><tr>");
                foreach (var h in headers) sb.Append($"<th>{FormatInlineMd(h)}</th>");
                sb.AppendLine("</tr></thead><tbody>");
                i++; // skip divider line
                continue;
            }
            if (inTable)
            {
                if (!trim.Contains('|'))
                {
                    sb.AppendLine("</tbody></table>");
                    inTable = false;
                }
                else
                {
                    var cols = SplitMdTableRow(trim);
                    sb.Append("<tr>");
                    foreach (var c in cols) sb.Append($"<td>{FormatInlineMd(c)}</td>");
                    sb.AppendLine("</tr>");
                    continue;
                }
            }

            if (trim is "---" or "***" or "___")
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                sb.AppendLine("<hr/>");
                continue;
            }

            var hMatch = HeadingRegex().Match(trim);
            if (hMatch.Success)
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                int lvl = hMatch.Groups[1].Value.Length;
                sb.AppendLine($"<h{lvl}>{FormatInlineMd(hMatch.Groups[2].Value)}</h{lvl}>");
                continue;
            }

            if (trim.StartsWith("> "))
            {
                if (inList) { sb.AppendLine("</ul>"); inList = false; }
                sb.AppendLine($"<blockquote>{FormatInlineMd(trim[2..])}</blockquote>");
                continue;
            }

            var listMatch = BulletRegex().Match(trim);
            if (listMatch.Success)
            {
                if (!inList) { sb.AppendLine("<ul>"); inList = true; }
                var body = listMatch.Groups[1].Value;
                if (body.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
                    body = "☑ " + body[4..];
                else if (body.StartsWith("[ ] ", StringComparison.Ordinal))
                    body = "☐ " + body[4..];
                sb.AppendLine($"<li>{FormatInlineMd(body)}</li>");
                continue;
            }

            if (inList) { sb.AppendLine("</ul>"); inList = false; }
            sb.AppendLine($"<p>{FormatInlineMd(trim)}</p>");
        }

        if (inCode) sb.AppendLine("</code></pre>");
        if (inList) sb.AppendLine("</ul>");
        if (inTable) sb.AppendLine("</tbody></table>");
        return sb.ToString();
    }

    private static string[] SplitMdTableRow(string row) =>
        row.Trim('|').Split('|').Select(s => s.Trim()).ToArray();

    private static string FormatInlineMd(string text)
    {
        var enc = WebUtility.HtmlEncode(text);
        enc = InlineCodeRegex().Replace(enc, "<code>$1</code>");
        enc = BoldRegex().Replace(enc, "<strong>$1</strong>");
        enc = ItalicRegex().Replace(enc, "<em>$1</em>");
        enc = StrikeRegex().Replace(enc, "<del>$1</del>");
        enc = LinkRegex().Replace(enc, "<a href=\"$2\" target=\"_blank\">$1</a>");
        return enc;
    }

    public static string WrapCosmicHtml(string title, string bodyHtml) => $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="UTF-8" />
        <title>{{WebUtility.HtmlEncode(title)}}</title>
        <style>
          body {
            margin: 0; padding: 24px 30px;
            background: #0D131C; color: #E4EEF7;
            font-family: "Segoe UI", system-ui, sans-serif;
            font-size: 14px; line-height: 1.65;
            max-width: 920px;
          }
          h1, h2, h3, h4 { color: #5ED6C6; margin: 1.15em 0 0.45em; font-weight: 600; }
          h1 { font-size: 1.75em; border-bottom: 1px solid rgba(94,214,198,0.28); padding-bottom: 6px; }
          h2 { font-size: 1.38em; color: #A79BFF; }
          h3 { font-size: 1.15em; color: #F2B866; }
          p { margin: 0.55em 0; }
          p.bullet { margin-left: 16px; }
          a { color: #5ED6C6; text-decoration: none; }
          a:hover { text-decoration: underline; }
          code {
            background: rgba(94,214,198,0.12); color: #9CF2E6;
            padding: 1px 5px; border-radius: 4px;
            font-family: "Cascadia Code", Consolas, monospace; font-size: 0.9em;
          }
          pre {
            background: #090E15; border: 1px solid rgba(143,163,184,0.22);
            border-radius: 8px; padding: 12px 14px; overflow-x: auto;
          }
          pre code { background: none; padding: 0; color: #DCE8F4; }
          blockquote {
            margin: 0.8em 0; padding: 6px 14px;
            border-left: 3px solid #A79BFF;
            background: rgba(167,155,255,0.08); border-radius: 0 6px 6px 0;
            color: #C4D2E0;
          }
          table { border-collapse: collapse; width: 100%; margin: 12px 0; font-size: 13px; }
          th, td { border: 1px solid rgba(143,163,184,0.25); padding: 7px 10px; text-align: left; }
          th { background: rgba(94,214,198,0.14); color: #5ED6C6; font-weight: 600; }
          tr:nth-child(even) td { background: rgba(255,255,255,0.025); }
          ul { padding-left: 22px; margin: 0.5em 0; }
          li { margin: 0.25em 0; }
          hr { border: 0; border-top: 1px solid rgba(143,163,184,0.24); margin: 18px 0; }
          img { max-width: 100%; height: auto; border-radius: 6px; }
        </style>
        </head>
        <body>
        {{bodyHtml}}
        </body>
        </html>
        """;

    public static int CountWords(string text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : WordRegex().Matches(text).Count;

    [GeneratedRegex(@"^(#{1,6})\s+(.+)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^[-*+]\s+(.+)$")]
    private static partial Regex BulletRegex();

    [GeneratedRegex(@"^\|?[\s:\-|]+\|[\s:\-|]*$")]
    private static partial Regex TableDividerRegex();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"\*\*([^*]+)\*\*")]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"(?<!\*)\*([^*]+)\*(?!\*)")]
    private static partial Regex ItalicRegex();

    [GeneratedRegex(@"~~([^~]+)~~")]
    private static partial Regex StrikeRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^)]+)\)")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"\b[\w'-]+\b")]
    private static partial Regex WordRegex();
}
