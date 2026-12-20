using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mothership.Core;

namespace Mothership.Capture;

public sealed record SwatchColorInfo(
    byte R,
    byte G,
    byte B,
    string Hex,
    string RgbText,
    string HslText,
    double ContrastOnDark,
    double ContrastOnLight,
    string WcagDarkBadge,
    string Role)
{
    public SolidColorBrush SwatchBrush
    {
        get
        {
            var b = new SolidColorBrush(Color.FromRgb(R, G, B));
            b.Freeze();
            return b;
        }
    }

    public string ContrastSummary => $"vs Dark {ContrastOnDark:0.0}:1 ({WcagDarkBadge})  •  vs White {ContrastOnLight:0.0}:1";
}

/// <summary>
/// Pure C# palette extractor, WCAG 2.1 contrast calculator, and 1-click ClearGlass
/// ThemeDefinition generator for Møthership Ω.
/// </summary>
public static class PaletteAnalyzer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static SwatchColorInfo CreateSwatch(byte r, byte g, byte b, string role = "Swatch")
    {
        var (h, s, l) = RgbToHsl(r, g, b);
        double cDark = ContrastRatio(r, g, b, 14, 20, 24);
        double cLight = ContrastRatio(r, g, b, 255, 255, 255);
        string badge = cDark >= 7.0 ? "AAA" : (cDark >= 4.5 ? "AA" : (cDark >= 3.0 ? "AA-Lg" : "Low"));
        return new SwatchColorInfo(
            R: r,
            G: g,
            B: b,
            Hex: $"#{r:X2}{g:X2}{b:X2}",
            RgbText: $"rgb({r}, {g}, {b})",
            HslText: $"hsl({h:0}, {s:0}%, {l:0}%)",
            ContrastOnDark: cDark,
            ContrastOnLight: cLight,
            WcagDarkBadge: badge,
            Role: role);
    }

    public static List<SwatchColorInfo> ExtractPalette(BitmapSource source, int count = 6)
    {
        var bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        if (w <= 0 || h <= 0) return [];

        int stride = w * 4;
        var pixels = new byte[stride * h];
        bgra.CopyPixels(pixels, stride, 0);

        // Downsample to at most ~9,000 samples and quantize into 16x16x16 color buckets
        int step = Math.Max(1, (int)Math.Sqrt((double)(w * h) / 9000.0));
        var buckets = new Dictionary<int, (long SumR, long SumG, long SumB, long Weight)>();

        for (int y = 0; y < h; y += step)
        {
            int rowOff = y * stride;
            for (int x = 0; x < w; x += step)
            {
                int off = rowOff + x * 4;
                byte a = pixels[off + 3];
                if (a < 128) continue;
                byte b = pixels[off], g = pixels[off + 1], r = pixels[off + 2];

                var (_, s, l) = RgbToHsl(r, g, b);
                // Favor cozy vivid midtones slightly so UI accent extraction doesn't return only gray/black
                long weight = 10 + (long)(s * 0.45) + (l is >= 18 and <= 82 ? 14 : 0);

                int key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
                if (buckets.TryGetValue(key, out var cur))
                    buckets[key] = (cur.SumR + r * weight, cur.SumG + g * weight, cur.SumB + b * weight, cur.Weight + weight);
                else
                    buckets[key] = (r * weight, g * weight, b * weight, weight);
            }
        }

        var ranked = buckets.Values
            .OrderByDescending(v => v.Weight)
            .Select(v => (
                R: (byte)Math.Clamp(v.SumR / Math.Max(1, v.Weight), 0, 255),
                G: (byte)Math.Clamp(v.SumG / Math.Max(1, v.Weight), 0, 255),
                B: (byte)Math.Clamp(v.SumB / Math.Max(1, v.Weight), 0, 255)))
            .ToList();

        // Pick distinct colors using minimum perceptual RGB distance so swatches look diverse
        var chosen = new List<(byte R, byte G, byte B)>();
        foreach (double minDist in new[] { 62.0, 36.0, 14.0, 0.0 })
        {
            foreach (var c in ranked)
            {
                if (chosen.Count >= count) break;
                if (chosen.All(ex => ColorDist(ex, c) >= minDist))
                    chosen.Add(c);
            }
            if (chosen.Count >= count) break;
        }

        string[] roles = ["Accent Primary", "Accent Secondary", "Warm Highlight", "Deep Base", "Soft Glow", "Complement"];
        var result = new List<SwatchColorInfo>();
        for (int i = 0; i < chosen.Count; i++)
        {
            var c = chosen[i];
            result.Add(CreateSwatch(c.R, c.G, c.B, i < roles.Length ? roles[i] : $"Color {i + 1}"));
        }
        return result;
    }

    /// <summary>
    /// Generates a cohesive dark-glass Møthership Ω ThemeDefinition harmonized from an extracted palette.
    /// </summary>
    public static ThemeDefinition BuildClearGlassThemeFromPalette(string themeName, IReadOnlyList<SwatchColorInfo> palette)
    {
        var cleanName = string.IsNullOrWhiteSpace(themeName) ? "Custom Nebula" : themeName.Trim();
        var slug = Regex.Replace(cleanName.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slug)) slug = $"custom-{DateTime.Now:HHmmss}";

        // Choose vivid primary & secondary accents, boosting lightness gently if too dark for dark-glass readability
        var sortedBySat = palette
            .OrderByDescending(c =>
            {
                var (_, s, l) = RgbToHsl(c.R, c.G, c.B);
                return s * (l is >= 18 and <= 85 ? 1.2 : 0.6);
            })
            .ToList();

        var p0 = sortedBySat.ElementAtOrDefault(0) ?? CreateSwatch(94, 214, 198);
        var p1 = sortedBySat.ElementAtOrDefault(1) ?? ShiftHueSwatch(p0, 48);
        var p2 = sortedBySat.ElementAtOrDefault(2) ?? ShiftHueSwatch(p0, -45);

        var (h0, s0, l0) = RgbToHsl(p0.R, p0.G, p0.B);
        var (h1, s1, l1) = RgbToHsl(p1.R, p1.G, p1.B);
        var (h2, s2, l2) = RgbToHsl(p2.R, p2.G, p2.B);

        string accentPrimary = HslToHex(h0, Math.Clamp(s0, 48, 86), Math.Clamp(l0, 62, 76));
        string accentSecondary = HslToHex(h1, Math.Clamp(s1, 44, 82), Math.Clamp(l1, 64, 78));
        string warmAlert = HslToHex(h2, Math.Clamp(s2, 55, 88), Math.Clamp(l2, 65, 76));

        // Derive harmonious obsidian dark-glass surfaces tinted subtly toward primary hue
        double baseSat = Math.Clamp(s0 * 0.34, 12, 28);
        string canvas = HslToHex(h0, baseSat, 7.5);
        string panel = HslToHex(h0, baseSat + 2, 11.5);
        string panelElev = HslToHex(h0, baseSat + 3, 16.0);
        string border = HslToHex(h0, Math.Clamp(baseSat + 10, 18, 40), 28.0);
        string hover = HslToHex(h0, baseSat + 5, 20.5);

        string txtPrimary = HslToHex(h0, 18, 92);
        string txtSecondary = HslToHex(h0, 14, 68);
        string txtMuted = HslToHex(h0, 12, 46);

        return new ThemeDefinition
        {
            Id = slug,
            Name = cleanName,
            Version = "1.0",
            Description = $"Generated in Color Lab ({accentPrimary} / {accentSecondary})",
            Surfaces = new ThemeSurfaces
            {
                Canvas = canvas,
                Panel = panel,
                PanelElevated = panelElev,
                BorderSubtle = border,
                Hover = hover,
            },
            Text = new ThemeText
            {
                Primary = txtPrimary,
                Secondary = txtSecondary,
                Muted = txtMuted,
            },
            Accents = new ThemeAccents
            {
                Primary = accentPrimary,
                Secondary = accentSecondary,
                WarmAlert = warmAlert,
                Destructive = "#F07F85",
                Success = "#7FE09E",
            },
        };
    }

    public static string SaveThemeToDisk(ThemeDefinition theme)
    {
        Directory.CreateDirectory(MothershipPaths.ThemesDir);
        var path = Path.Combine(MothershipPaths.ThemesDir, $"{theme.Id}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(theme, JsonOpts), new UTF8Encoding(false));
        return path;
    }

    public static double ContrastRatio(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
    {
        double l1 = RelativeLuminance(r1, g1, b1);
        double l2 = RelativeLuminance(r2, g2, b2);
        double hi = Math.Max(l1, l2);
        double lo = Math.Min(l1, l2);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static double RelativeLuminance(byte r, byte g, byte b)
    {
        static double Lin(byte ch)
        {
            double v = ch / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
    }

    public static (double H, double S, double L) RgbToHsl(byte rByte, byte gByte, byte bByte)
    {
        double r = rByte / 255.0, g = gByte / 255.0, b = bByte / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        double d = max - min;
        if (d < 1e-9) return (0, 0, l * 100.0);

        double s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h = max == r
            ? ((g - b) / d + (g < b ? 6 : 0)) * 60.0
            : max == g
                ? ((b - r) / d + 2) * 60.0
                : ((r - g) / d + 4) * 60.0;
        return (h, s * 100.0, l * 100.0);
    }

    public static string HslToHex(double h, double sPct, double lPct)
    {
        var (r, g, b) = HslToRgb(h, sPct, lPct);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static (byte R, byte G, byte B) HslToRgb(double h, double sPct, double lPct)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        double s = Math.Clamp(sPct, 0, 100) / 100.0;
        double l = Math.Clamp(lPct, 0, 100) / 100.0;
        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = l - c / 2.0;

        (double r1, double g1, double b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return (
            (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255));
    }

    private static SwatchColorInfo ShiftHueSwatch(SwatchColorInfo src, double deg)
    {
        var (h, s, l) = RgbToHsl(src.R, src.G, src.B);
        var (r, g, b) = HslToRgb(h + deg, Math.Max(s, 55), Math.Clamp(l, 55, 72));
        return CreateSwatch(r, g, b);
    }

    private static double ColorDist((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }
}
