using System.Globalization;
using System.Text.RegularExpressions;

namespace Mothership.Search;

public sealed record SmartQueryResult(
    string Key,
    string Category,
    string Title,
    string Subtitle,
    string CopyValue,
    string? ShellCommand = null,
    string? SwatchHex = null);

/// <summary>
/// Pure C# zero-dependency inline evaluator for the Alt+Space Launcher:
/// calculator (= expr or math), color converter (#HEX / rgb()), unit converter (4.2 gb to mb),
/// and quick PowerShell runner (> command).
/// </summary>
public static partial class SmartQueryEvaluator
{
    [GeneratedRegex(@"^\s*(?<val>[-+]?\d+(?:\.\d+)?)\s*(?<from>[a-zA-Z°]+)\s+(?:to|in|->|=>)\s+(?<to>[a-zA-Z°]+)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UnitRegex();

    [GeneratedRegex(@"^\s*#(?<hex>[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\s*$")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex(@"^\s*rgba?\(\s*(?<r>\d{1,3})\s*,\s*(?<g>\d{1,3})\s*,\s*(?<b>\d{1,3})(?:\s*,\s*(?<a>\d+(?:\.\d+)?))?\s*\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex RgbColorRegex();

    public static List<SmartQueryResult> Evaluate(string? rawQuery)
    {
        var results = new List<SmartQueryResult>();
        if (string.IsNullOrWhiteSpace(rawQuery))
            return results;

        var q = rawQuery.Trim();

        // 1. Instant Shell Command (> command)
        if (q.StartsWith('>'))
        {
            var cmd = q[1..].Trim();
            if (!string.IsNullOrWhiteSpace(cmd))
            {
                results.Add(new SmartQueryResult(
                    Key: $"smart:shell:{cmd}",
                    Category: "Shell",
                    Title: $"▶ {cmd}",
                    Subtitle: "Press Enter to run in Møthership Ω PowerShell 7 tab",
                    CopyValue: cmd,
                    ShellCommand: cmd));
            }
            return results;
        }

        // 2. Color Converter (#HEX or rgb/rgba)
        if (TryEvaluateColor(q, results))
            return results;

        // 3. Unit Converter (e.g. "4.2 gb to mb", "72 f in c", "1080 px to rem")
        if (TryEvaluateUnit(q, results))
            return results;

        // 4. Calculator ("= expr" or implicit math expression with digits + operator/function)
        bool explicitCalc = q.StartsWith('=');
        var exprText = explicitCalc ? q[1..].Trim() : q;
        if (!string.IsNullOrWhiteSpace(exprText) && (explicitCalc || LooksLikeMathExpression(exprText)))
        {
            if (TryEvaluateMath(exprText, out double val))
            {
                string formatted = FormatNumber(val);
                string rawCopy = FormatRawNumber(val);
                string extra = "";
                if (Math.Abs(val - Math.Truncate(val)) < 1e-10 && val >= 0 && val <= 0xFFFFFFFF)
                    extra = $"  •  0x{(long)val:X}";

                results.Add(new SmartQueryResult(
                    Key: "smart:calc:result",
                    Category: "Calc",
                    Title: $"= {formatted}",
                    Subtitle: $"{exprText}{extra}  •  Enter copies {rawCopy}",
                    CopyValue: rawCopy));
            }
        }

        return results;
    }

    private static bool TryEvaluateColor(string q, List<SmartQueryResult> results)
    {
        byte a = 255, r, g, b;
        var mHex = HexColorRegex().Match(q);
        if (mHex.Success)
        {
            var hex = mHex.Groups["hex"].Value;
            if (hex.Length == 3)
            {
                r = Convert.ToByte(new string(hex[0], 2), 16);
                g = Convert.ToByte(new string(hex[1], 2), 16);
                b = Convert.ToByte(new string(hex[2], 2), 16);
            }
            else if (hex.Length == 6)
            {
                r = Convert.ToByte(hex[..2], 16);
                g = Convert.ToByte(hex[2..4], 16);
                b = Convert.ToByte(hex[4..6], 16);
            }
            else
            {
                a = Convert.ToByte(hex[..2], 16);
                r = Convert.ToByte(hex[2..4], 16);
                g = Convert.ToByte(hex[4..6], 16);
                b = Convert.ToByte(hex[6..8], 16);
            }
        }
        else
        {
            var mRgb = RgbColorRegex().Match(q);
            if (!mRgb.Success) return false;
            if (!int.TryParse(mRgb.Groups["r"].Value, out int ri) ||
                !int.TryParse(mRgb.Groups["g"].Value, out int gi) ||
                !int.TryParse(mRgb.Groups["b"].Value, out int bi) ||
                ri > 255 || gi > 255 || bi > 255)
                return false;
            r = (byte)ri; g = (byte)gi; b = (byte)bi;
            if (mRgb.Groups["a"].Success && double.TryParse(mRgb.Groups["a"].Value, CultureInfo.InvariantCulture, out double af))
                a = (byte)Math.Clamp(af <= 1.0 ? Math.Round(af * 255.0) : Math.Round(af), 0, 255);
        }

        string hexStr = a < 255 ? $"#{a:X2}{r:X2}{g:X2}{b:X2}" : $"#{r:X2}{g:X2}{b:X2}";
        string rgbStr = a < 255 ? $"rgba({r}, {g}, {b}, {a / 255.0:0.##})" : $"rgb({r}, {g}, {b})";
        var (h, s, l) = RgbToHsl(r, g, b);
        string hslStr = $"hsl({h:0}, {s:0}%, {l:0}%)";
        string swatch = $"#{r:X2}{g:X2}{b:X2}";

        results.Add(new SmartQueryResult("smart:color:hex", "Color", $"🎨 {hexStr}", $"RGB: {rgbStr}  •  HSL: {hslStr}  •  Enter copies HEX", hexStr, SwatchHex: swatch));
        results.Add(new SmartQueryResult("smart:color:rgb", "Color", $"🎨 {rgbStr}", $"HEX: {hexStr}  •  Enter copies RGB", rgbStr, SwatchHex: swatch));
        results.Add(new SmartQueryResult("smart:color:hsl", "Color", $"🎨 {hslStr}", $"HEX: {hexStr}  •  Enter copies HSL", hslStr, SwatchHex: swatch));
        return true;
    }

    private static (double H, double S, double L) RgbToHsl(byte rByte, byte gByte, byte bByte)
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

    private static bool TryEvaluateUnit(string q, List<SmartQueryResult> results)
    {
        var m = UnitRegex().Match(q);
        if (!m.Success) return false;
        if (!double.TryParse(m.Groups["val"].Value, CultureInfo.InvariantCulture, out double val))
            return false;

        string from = m.Groups["from"].Value.TrimStart('°').ToLowerInvariant();
        string to = m.Groups["to"].Value.TrimStart('°').ToLowerInvariant();

        if (!TryConvertUnit(val, from, to, out double converted, out string toLabel))
            return false;

        string formatted = FormatNumber(converted);
        string rawCopy = $"{FormatRawNumber(converted)} {toLabel}";
        results.Add(new SmartQueryResult(
            Key: "smart:unit:result",
            Category: "Unit",
            Title: $"⇄ {formatted} {toLabel}",
            Subtitle: $"{FormatNumber(val)} {from} → {formatted} {toLabel}  •  Enter copies result",
            CopyValue: rawCopy));
        return true;
    }

    private static bool TryConvertUnit(double val, string from, string to, out double result, out string toLabel)
    {
        result = 0;
        toLabel = to;

        // Temperature
        if (from is "c" or "f" or "k" && to is "c" or "f" or "k")
        {
            double c = from switch
            {
                "f" => (val - 32.0) * 5.0 / 9.0,
                "k" => val - 273.15,
                _ => val,
            };
            result = to switch
            {
                "f" => c * 9.0 / 5.0 + 32.0,
                "k" => c + 273.15,
                _ => c,
            };
            toLabel = to == "k" ? "K" : $"°{to.ToUpperInvariant()}";
            return true;
        }

        // Data storage (1024-based standard Windows/dev units)
        var data = new Dictionary<string, (double Factor, string Label)>
        {
            ["b"] = (1.0, "B"), ["byte"] = (1.0, "B"), ["bytes"] = (1.0, "B"),
            ["kb"] = (1024.0, "KB"), ["kib"] = (1024.0, "KiB"),
            ["mb"] = (1024.0 * 1024.0, "MB"), ["mib"] = (1024.0 * 1024.0, "MiB"),
            ["gb"] = (1024.0 * 1024.0 * 1024.0, "GB"), ["gib"] = (1024.0 * 1024.0 * 1024.0, "GiB"),
            ["tb"] = (1024.0 * 1024.0 * 1024.0 * 1024.0, "TB"), ["tib"] = (1024.0 * 1024.0 * 1024.0 * 1024.0, "TiB"),
        };
        if (data.TryGetValue(from, out var df) && data.TryGetValue(to, out var dt))
        {
            result = val * df.Factor / dt.Factor;
            toLabel = dt.Label;
            return true;
        }

        // Length (meters)
        var length = new Dictionary<string, (double Factor, string Label)>
        {
            ["mm"] = (0.001, "mm"), ["cm"] = (0.01, "cm"), ["m"] = (1.0, "m"), ["km"] = (1000.0, "km"),
            ["in"] = (0.0254, "in"), ["inch"] = (0.0254, "in"), ["ft"] = (0.3048, "ft"),
            ["yd"] = (0.9144, "yd"), ["mi"] = (1609.344, "mi"),
        };
        if (length.TryGetValue(from, out var lf) && length.TryGetValue(to, out var lt))
        {
            result = val * lf.Factor / lt.Factor;
            toLabel = lt.Label;
            return true;
        }

        // Mass (grams)
        var mass = new Dictionary<string, (double Factor, string Label)>
        {
            ["mg"] = (0.001, "mg"), ["g"] = (1.0, "g"), ["kg"] = (1000.0, "kg"),
            ["oz"] = (28.349523125, "oz"), ["lb"] = (453.59237, "lb"), ["lbs"] = (453.59237, "lb"),
        };
        if (mass.TryGetValue(from, out var mf) && mass.TryGetValue(to, out var mt))
        {
            result = val * mf.Factor / mt.Factor;
            toLabel = mt.Label;
            return true;
        }

        // CSS / Design (pixels @ 96 DPI, 16px root)
        var css = new Dictionary<string, (double Factor, string Label)>
        {
            ["px"] = (1.0, "px"), ["rem"] = (16.0, "rem"), ["em"] = (16.0, "em"), ["pt"] = (96.0 / 72.0, "pt"),
        };
        if (css.TryGetValue(from, out var cf) && css.TryGetValue(to, out var ct))
        {
            result = val * cf.Factor / ct.Factor;
            toLabel = ct.Label;
            return true;
        }

        // Time (seconds)
        var time = new Dictionary<string, (double Factor, string Label)>
        {
            ["ms"] = (0.001, "ms"), ["s"] = (1.0, "s"), ["sec"] = (1.0, "s"),
            ["m"] = (60.0, "min"), ["min"] = (60.0, "min"),
            ["h"] = (3600.0, "hr"), ["hr"] = (3600.0, "hr"), ["d"] = (86400.0, "days"), ["day"] = (86400.0, "days"),
        };
        if (time.TryGetValue(from, out var tf) && time.TryGetValue(to, out var tt))
        {
            result = val * tf.Factor / tt.Factor;
            toLabel = tt.Label;
            return true;
        }

        return false;
    }

    private static bool LooksLikeMathExpression(string s)
    {
        bool hasDigit = false, hasOp = false;
        foreach (char c in s)
        {
            if (char.IsDigit(c)) hasDigit = true;
            else if (c is '+' or '-' or '*' or '/' or '%' or '^' or '(' or ')') hasOp = true;
            else if (!char.IsWhiteSpace(c) && !char.IsLetter(c) && c != '.' && c != ',')
                return false;
        }
        return hasDigit && hasOp;
    }

    public static bool TryEvaluateMath(string expr, out double result)
    {
        result = 0;
        try
        {
            var p = new MathParser(expr);
            result = p.ParseExpression();
            p.SkipWs();
            if (!p.AtEnd || double.IsNaN(result) || double.IsInfinity(result))
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatNumber(double v)
    {
        if (Math.Abs(v - Math.Round(v)) < 1e-9 && Math.Abs(v) < 1e15)
            return ((long)Math.Round(v)).ToString("N0", CultureInfo.InvariantCulture);
        return v.ToString("#,##0.######", CultureInfo.InvariantCulture);
    }

    private static string FormatRawNumber(double v)
    {
        if (Math.Abs(v - Math.Round(v)) < 1e-9 && Math.Abs(v) < 1e15)
            return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
        return v.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private sealed class MathParser(string text)
    {
        private readonly string _s = text;
        private int _pos;

        public bool AtEnd => _pos >= _s.Length;
        public void SkipWs() { while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++; }

        public double ParseExpression()
        {
            double left = ParseTerm();
            while (true)
            {
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == '+') { _pos++; left += ParseTerm(); }
                else if (_pos < _s.Length && _s[_pos] == '-') { _pos++; left -= ParseTerm(); }
                else break;
            }
            return left;
        }

        private double ParseTerm()
        {
            double left = ParsePower();
            while (true)
            {
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == '*') { _pos++; left *= ParsePower(); }
                else if (_pos < _s.Length && _s[_pos] == '/') { _pos++; left /= ParsePower(); }
                else if (_pos < _s.Length && _s[_pos] == '%') { _pos++; left %= ParsePower(); }
                else break;
            }
            return left;
        }

        private double ParsePower()
        {
            double left = ParseUnary();
            SkipWs();
            if (_pos < _s.Length && _s[_pos] == '^')
            {
                _pos++;
                return Math.Pow(left, ParsePower());
            }
            return left;
        }

        private double ParseUnary()
        {
            SkipWs();
            if (_pos < _s.Length && _s[_pos] == '+') { _pos++; return ParseUnary(); }
            if (_pos < _s.Length && _s[_pos] == '-') { _pos++; return -ParseUnary(); }
            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWs();
            if (_pos >= _s.Length) throw new FormatException("Unexpected end");

            if (_s[_pos] == '(')
            {
                _pos++;
                double inner = ParseExpression();
                SkipWs();
                if (_pos >= _s.Length || _s[_pos] != ')') throw new FormatException("Missing )");
                _pos++;
                return inner;
            }

            // Hex literal 0x...
            if (_pos + 2 < _s.Length && _s[_pos] == '0' && (_s[_pos + 1] is 'x' or 'X'))
            {
                _pos += 2;
                int start = _pos;
                while (_pos < _s.Length && Uri.IsHexDigit(_s[_pos])) _pos++;
                return Convert.ToInt64(_s[start.._pos], 16);
            }

            // Number
            if (char.IsDigit(_s[_pos]) || _s[_pos] == '.')
            {
                int start = _pos;
                while (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '.')) _pos++;
                return double.Parse(_s[start.._pos], CultureInfo.InvariantCulture);
            }

            // Identifier (constant or function)
            if (char.IsLetter(_s[_pos]))
            {
                int start = _pos;
                while (_pos < _s.Length && char.IsLetterOrDigit(_s[_pos])) _pos++;
                string id = _s[start.._pos].ToLowerInvariant();
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == '(')
                {
                    _pos++;
                    var args = new List<double> { ParseExpression() };
                    while (true)
                    {
                        SkipWs();
                        if (_pos < _s.Length && _s[_pos] == ',') { _pos++; args.Add(ParseExpression()); }
                        else break;
                    }
                    SkipWs();
                    if (_pos >= _s.Length || _s[_pos] != ')') throw new FormatException("Missing )");
                    _pos++;
                    return id switch
                    {
                        "sqrt" => Math.Sqrt(args[0]),
                        "abs" => Math.Abs(args[0]),
                        "round" => Math.Round(args[0]),
                        "floor" => Math.Floor(args[0]),
                        "ceil" => Math.Ceiling(args[0]),
                        "sin" => Math.Sin(args[0]),
                        "cos" => Math.Cos(args[0]),
                        "tan" => Math.Tan(args[0]),
                        "log" => Math.Log10(args[0]),
                        "ln" => Math.Log(args[0]),
                        "min" => args.Min(),
                        "max" => args.Max(),
                        _ => throw new FormatException($"Unknown function '{id}'"),
                    };
                }

                return id switch
                {
                    "pi" => Math.PI,
                    "e" => Math.E,
                    _ => throw new FormatException($"Unknown constant '{id}'"),
                };
            }

            throw new FormatException("Invalid token");
        }
    }
}
