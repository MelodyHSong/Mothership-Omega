using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Mothership.Editor;

/// <summary>
/// Zero-dependency native WPF FlowDocument Markdown renderer styled in Møthership Ω's
/// ClearGlass bioluminescent theme for Forge's Live Split Markdown Preview.
/// </summary>
public static partial class CosmicMarkdownRenderer
{
    [GeneratedRegex(@"(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\)|\*[^*]+\*)", RegexOptions.Compiled)]
    private static partial Regex InlineTokenRegex();

    public static FlowDocument Render(string markdown)
    {
        var uiFont = ResolveResource<FontFamily>("FontUi") ?? new FontFamily("Segoe UI");
        var monoFont = ResolveResource<FontFamily>("FontMono") ?? new FontFamily("Cascadia Code");
        var textPrimary = ResolveBrush("BrushTextPrimary", "#E2F1EF");
        var textSecondary = ResolveBrush("BrushTextSecondary", "#9ABAB6");
        var textMuted = ResolveBrush("BrushTextMuted", "#678280");
        var accentPrimary = ResolveBrush("BrushAccentPrimary", "#5ED6C6");
        var accentSecondary = ResolveBrush("BrushAccentSecondary", "#A79BFF");
        var warmAlert = ResolveBrush("BrushWarmAlert", "#F2B866");
        var panelElevated = ResolveBrush("BrushPanelElevated", "#1D2A33");
        var borderSubtle = ResolveBrush("BrushBorderSubtle", "#2E4A52");

        var doc = new FlowDocument
        {
            FontFamily = uiFont,
            FontSize = 13,
            Foreground = textPrimary,
            PagePadding = new Thickness(16, 12, 16, 20),
            Background = Brushes.Transparent,
        };

        if (string.IsNullOrWhiteSpace(markdown))
        {
            doc.Blocks.Add(new Paragraph(new Run("Start typing Markdown to see live ClearGlass preview..."))
            {
                Foreground = textMuted,
                FontStyle = FontStyles.Italic,
            });
            return doc;
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        bool inCodeBlock = false;
        var codeBuf = new StringBuilder();
        var paraBuf = new List<string>();
        List? currentList = null;

        void FlushParagraph()
        {
            if (paraBuf.Count == 0) return;
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 10), LineHeight = 20 };
            AppendInlines(p.Inlines, string.Join(" ", paraBuf), monoFont, accentPrimary, accentSecondary, warmAlert, panelElevated);
            doc.Blocks.Add(p);
            paraBuf.Clear();
        }

        void FlushList()
        {
            if (currentList is null) return;
            doc.Blocks.Add(currentList);
            currentList = null;
        }

        void FlushCodeBlock()
        {
            var codePara = new Paragraph(new Run(codeBuf.ToString().TrimEnd('\n')))
            {
                FontFamily = monoFont,
                FontSize = 11.5,
                Foreground = accentPrimary,
                Background = panelElevated,
                BorderBrush = borderSubtle,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 4, 0, 12),
            };
            doc.Blocks.Add(codePara);
            codeBuf.Clear();
        }

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.TrimEnd();

            // Fenced code block toggle
            if (trimmed.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                FlushList();
                if (!inCodeBlock)
                {
                    inCodeBlock = true;
                    codeBuf.Clear();
                }
                else
                {
                    inCodeBlock = false;
                    FlushCodeBlock();
                }
                continue;
            }

            if (inCodeBlock)
            {
                codeBuf.AppendLine(rawLine);
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                FlushParagraph();
                FlushList();
                continue;
            }

            // Horizontal rule
            if (trimmed is "---" or "***" or "___")
            {
                FlushParagraph();
                FlushList();
                doc.Blocks.Add(new Paragraph
                {
                    BorderBrush = borderSubtle,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Margin = new Thickness(0, 8, 0, 12),
                    FontSize = 2,
                });
                continue;
            }

            // Headings (# .. ####)
            if (trimmed.StartsWith('#'))
            {
                int level = 0;
                while (level < trimmed.Length && level < 4 && trimmed[level] == '#') level++;
                if (level > 0 && level < trimmed.Length && trimmed[level] == ' ')
                {
                    FlushParagraph();
                    FlushList();
                    var titleText = trimmed[(level + 1)..].Trim();
                    var hp = new Paragraph
                    {
                        FontSize = level switch { 1 => 21, 2 => 17.5, 3 => 15, _ => 13.5 },
                        FontWeight = FontWeights.SemiBold,
                        Foreground = level switch { 1 => accentPrimary, 2 => accentSecondary, _ => warmAlert },
                        Margin = new Thickness(0, level == 1 ? 6 : 12, 0, 8),
                        BorderBrush = level <= 2 ? borderSubtle : null,
                        BorderThickness = level <= 2 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                        Padding = level <= 2 ? new Thickness(0, 0, 0, 4) : new Thickness(0),
                    };
                    AppendInlines(hp.Inlines, titleText, monoFont, accentPrimary, accentSecondary, warmAlert, panelElevated);
                    doc.Blocks.Add(hp);
                    continue;
                }
            }

            // Blockquote
            if (trimmed.TrimStart().StartsWith('>'))
            {
                FlushParagraph();
                FlushList();
                var quoteText = trimmed.TrimStart().TrimStart('>').Trim();
                var qp = new Paragraph
                {
                    Foreground = textSecondary,
                    FontStyle = FontStyles.Italic,
                    BorderBrush = accentSecondary,
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 4, 8, 4),
                    Margin = new Thickness(2, 2, 0, 10),
                    Background = panelElevated,
                };
                AppendInlines(qp.Inlines, quoteText, monoFont, accentPrimary, accentSecondary, warmAlert, panelElevated);
                doc.Blocks.Add(qp);
                continue;
            }

            // Unordered list (- , * , + )
            var ls = trimmed.TrimStart();
            if ((ls.StartsWith("- ", StringComparison.Ordinal) ||
                 ls.StartsWith("* ", StringComparison.Ordinal) ||
                 ls.StartsWith("+ ", StringComparison.Ordinal)))
            {
                FlushParagraph();
                currentList ??= new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(16, 0, 0, 10) };
                var itemText = ls[2..].Trim();
                if (itemText.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
                    itemText = "☑ " + itemText[4..];
                else if (itemText.StartsWith("[ ] ", StringComparison.Ordinal))
                    itemText = "☐ " + itemText[4..];

                var lp = new Paragraph { Margin = new Thickness(0, 0, 0, 4), LineHeight = 19 };
                AppendInlines(lp.Inlines, itemText, monoFont, accentPrimary, accentSecondary, warmAlert, panelElevated);
                currentList.ListItems.Add(new ListItem(lp));
                continue;
            }

            // Ordered list (1. )
            int dotIdx = ls.IndexOf(". ", StringComparison.Ordinal);
            if (dotIdx > 0 && dotIdx <= 3 && ls[..dotIdx].All(char.IsDigit))
            {
                FlushParagraph();
                currentList ??= new List { MarkerStyle = TextMarkerStyle.Decimal, Margin = new Thickness(18, 0, 0, 10) };
                var lp = new Paragraph { Margin = new Thickness(0, 0, 0, 4), LineHeight = 19 };
                AppendInlines(lp.Inlines, ls[(dotIdx + 2)..].Trim(), monoFont, accentPrimary, accentSecondary, warmAlert, panelElevated);
                currentList.ListItems.Add(new ListItem(lp));
                continue;
            }

            // Regular paragraph line
            FlushList();
            paraBuf.Add(trimmed);
        }

        if (inCodeBlock) FlushCodeBlock();
        FlushParagraph();
        FlushList();

        return doc;
    }

    private static void AppendInlines(
        InlineCollection inlines,
        string text,
        FontFamily monoFont,
        Brush accentPrimary,
        Brush accentSecondary,
        Brush warmAlert,
        Brush codeBg)
    {
        int pos = 0;
        foreach (Match m in InlineTokenRegex().Matches(text))
        {
            if (m.Index > pos)
                inlines.Add(new Run(text[pos..m.Index]));

            var tok = m.Value;
            if (tok.StartsWith("**", StringComparison.Ordinal) && tok.EndsWith("**", StringComparison.Ordinal) && tok.Length > 4)
            {
                inlines.Add(new Bold(new Run(tok[2..^2])));
            }
            else if (tok.StartsWith('`') && tok.EndsWith('`') && tok.Length > 2)
            {
                inlines.Add(new Run($" {tok[1..^1]} ")
                {
                    FontFamily = monoFont,
                    FontSize = 11.5,
                    Foreground = warmAlert,
                    Background = codeBg,
                });
            }
            else if (tok.StartsWith('[') && tok.Contains("](", StringComparison.Ordinal) && tok.EndsWith(')'))
            {
                int mid = tok.IndexOf("](", StringComparison.Ordinal);
                var label = tok[1..mid];
                var url = tok[(mid + 2)..^1];
                var link = new Hyperlink(new Run(label)) { Foreground = accentPrimary };
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
                {
                    link.Click += (_, _) =>
                    {
                        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                    };
                }
                inlines.Add(link);
            }
            else if (tok.StartsWith('*') && tok.EndsWith('*') && tok.Length > 2)
            {
                inlines.Add(new Italic(new Run(tok[1..^1])) { Foreground = accentSecondary });
            }
            else
            {
                inlines.Add(new Run(tok));
            }

            pos = m.Index + m.Length;
        }

        if (pos < text.Length)
            inlines.Add(new Run(text[pos..]));
    }

    private static T? ResolveResource<T>(string key) where T : class =>
        Application.Current?.TryFindResource(key) as T;

    private static Brush ResolveBrush(string key, string fallbackHex)
    {
        if (Application.Current?.TryFindResource(key) is Brush b)
            return b;
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallbackHex)); }
        catch { return Brushes.White; }
    }
}
