using System.Globalization;
using System.Text;

namespace Mothership.App;

public sealed record GlyphItem(
    string Text,
    string Name,
    string Category,
    string SubGroup,
    string Keywords,
    bool IsWide = false,
    bool IsMultiline = false);

public sealed record UnicodeBlockInfo(string Name, int Start, int End)
{
    public string RangeLabel => $"U+{Start:X4}–U+{End:X4}";
    public override string ToString() => $"{Name} ({RangeLabel})";
}

public sealed record GlyphMetadata(
    string Text,
    string Name,
    string CodePointLabel,
    string HtmlEntity,
    string CodeEscape,
    string CssEscape,
    string Utf8Hex,
    int RuneCount,
    int ByteCount);

/// <summary>
/// Pure .NET 10 Character Map, Kaomoji Library, Special ASCII &amp; Unicode Block Engine ("Glyphs").
/// Zero external dependencies; designed for instant search and clean font previews.
/// </summary>
public static class GlyphCatalog
{
    public static readonly IReadOnlyList<UnicodeBlockInfo> UnicodeBlocks =
    [
        new("Basic Latin (ASCII)", 0x0020, 0x007E),
        new("Latin-1 Supplement", 0x00A0, 0x00FF),
        new("Latin Extended-A", 0x0100, 0x017F),
        new("Greek & Coptic", 0x0370, 0x03FF),
        new("Cyrillic", 0x0400, 0x04FF),
        new("General Punctuation", 0x2000, 0x206F),
        new("Superscripts & Subscripts", 0x2070, 0x209F),
        new("Currency Symbols", 0x20A0, 0x20CF),
        new("Letterlike Symbols", 0x2100, 0x214F),
        new("Number Forms", 0x2150, 0x218F),
        new("Arrows", 0x2190, 0x21FF),
        new("Mathematical Operators", 0x2200, 0x22FF),
        new("Misc Technical", 0x2300, 0x23FF),
        new("Enclosed Alphanumerics", 0x2460, 0x24FF),
        new("Box Drawing", 0x2500, 0x257F),
        new("Block Elements", 0x2580, 0x259F),
        new("Geometric Shapes", 0x25A0, 0x25FF),
        new("Misc Symbols", 0x2600, 0x26FF),
        new("Dingbats", 0x2700, 0x27BF),
        new("Supplemental Arrows-B", 0x2900, 0x297F),
        new("Braille Patterns", 0x2800, 0x28FF),
        new("Misc Symbols & Arrows", 0x2B00, 0x2BFF),
        new("CJK Symbols & Punctuation", 0x3000, 0x303F),
        new("Hiragana", 0x3041, 0x3096),
        new("Katakana", 0x30A1, 0x30FA),
        new("Fullwidth ASCII Forms", 0xFF01, 0xFF5E),
        new("Emoticons", 0x1F600, 0x1F64F),
        new("Transport & Space Symbols", 0x1F680, 0x1F6C5),
    ];

    public static readonly IReadOnlyList<string> SymbolCategories =
    [
        "Cosmic & Stars",
        "Arrows & Keys",
        "Box & Shapes",
        "Math & Tech",
        "Currency & Marks",
        "Latin Accents",
        "Greek & Cyrillic",
        "Hiragana & Katakana",
    ];

    public static readonly IReadOnlyList<string> KaomojiMoods =
    [
        "All Kaomoji",
        "Space & Alien",
        "Happy & Cozy",
        "Sparkle & Magic",
        "Love & Cute",
        "Shrug & Chill",
        "Surprised & Shock",
        "Sad & Crying",
        "Angry & Flip",
        "Cats & Animals",
        "Music & Dance",
        "Sleepy & Tired",
        "Waving & Hello",
    ];

    public static readonly IReadOnlyList<string> AsciiGroups =
    [
        "All ASCII",
        "Dividers & Rules",
        "Frames & Badges",
        "Space & Cosmic Art",
        "Cozy Mini Art",
    ];

    private static readonly Lazy<List<GlyphItem>> _allCurated = new(BuildAllCurated);

    public static IReadOnlyList<GlyphItem> AllCurated => _allCurated.Value;

    public static IReadOnlyList<GlyphItem> GetByCategory(string category) =>
        AllCurated.Where(g => g.Category.Equals(category, StringComparison.OrdinalIgnoreCase)).ToList();

    public static IReadOnlyList<GlyphItem> GetKaomoji(string mood = "All Kaomoji") =>
        mood.Equals("All Kaomoji", StringComparison.OrdinalIgnoreCase)
            ? AllCurated.Where(g => g.Category == "Kaomoji").ToList()
            : AllCurated.Where(g => g.Category == "Kaomoji" && g.SubGroup.Equals(mood, StringComparison.OrdinalIgnoreCase)).ToList();

    public static IReadOnlyList<GlyphItem> GetAscii(string group = "All ASCII") =>
        group.Equals("All ASCII", StringComparison.OrdinalIgnoreCase)
            ? AllCurated.Where(g => g.Category == "ASCII").ToList()
            : AllCurated.Where(g => g.Category == "ASCII" && g.SubGroup.Equals(group, StringComparison.OrdinalIgnoreCase)).ToList();

    public static List<GlyphItem> EnumerateUnicodeBlock(UnicodeBlockInfo block)
    {
        var items = new List<GlyphItem>(Math.Min(512, block.End - block.Start + 1));
        for (int cp = block.Start; cp <= block.End; cp++)
        {
            if (!Rune.TryCreate(cp, out var rune)) continue;
            var cat = Rune.GetUnicodeCategory(rune);
            if (cat is UnicodeCategory.Control or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
                continue;

            string text = rune.ToString();
            items.Add(new GlyphItem(
                Text: text,
                Name: $"U+{cp:X4} ({cat})",
                Category: "Unicode",
                SubGroup: block.Name,
                Keywords: $"U+{cp:X4} {cp:X4} {block.Name} {cat}"));
        }
        return items;
    }

    public static List<GlyphItem> Search(string query, int limit = 240)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0)
            return AllCurated.Take(limit).ToList();

        var results = new List<GlyphItem>();

        // 1. Direct Unicode hex jump: "U+2726", "0x2726", or 4-6 hex chars
        if (TryParseCodePoint(q, out int cp) && Rune.TryCreate(cp, out var directRune))
        {
            var cat = Rune.GetUnicodeCategory(directRune);
            if (cat is not (UnicodeCategory.Control or UnicodeCategory.Surrogate))
            {
                string directText = directRune.ToString();
                var existing = AllCurated.FirstOrDefault(g => g.Text == directText);
                results.Add(existing ?? new GlyphItem(
                    directText,
                    $"Unicode U+{cp:X4} ({cat})",
                    "Unicode",
                    "Codepoint",
                    $"U+{cp:X4}"));
            }
        }

        // 2. Literal match + keyword / name / subgroup match
        var tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var item in AllCurated)
        {
            if (results.Any(r => r.Text == item.Text && r.Name == item.Name))
                continue;

            bool match = item.Text.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (!match)
            {
                match = true;
                foreach (var t in tokens)
                {
                    if (!item.Name.Contains(t, StringComparison.OrdinalIgnoreCase) &&
                        !item.Category.Contains(t, StringComparison.OrdinalIgnoreCase) &&
                        !item.SubGroup.Contains(t, StringComparison.OrdinalIgnoreCase) &&
                        !item.Keywords.Contains(t, StringComparison.OrdinalIgnoreCase))
                    {
                        match = false;
                        break;
                    }
                }
            }

            if (match)
            {
                results.Add(item);
                if (results.Count >= limit) break;
            }
        }

        return results;
    }

    public static bool TryParseCodePoint(string input, out int codePoint)
    {
        codePoint = 0;
        var s = input.Trim();
        if (s.StartsWith("U+", StringComparison.OrdinalIgnoreCase) || s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            s = s[2..];
        else if (s.Length < 4 || s.Length > 6)
            return false;

        return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out codePoint)
               && codePoint is >= 0x20 and <= 0x10FFFF;
    }

    public static GlyphMetadata Inspect(string text, string? knownName = null)
    {
        text ??= "";
        var runes = text.EnumerateRunes().ToList();
        var bytes = Encoding.UTF8.GetBytes(text);

        string cpLabel = runes.Count switch
        {
            0 => "Empty",
            1 => $"U+{runes[0].Value:X4}",
            <= 4 => string.Join(" ", runes.Select(r => $"U+{r.Value:X4}")),
            _ => $"{runes.Count} chars ({bytes.Length} bytes)",
        };

        string html = runes.Count == 1
            ? $"&#x{runes[0].Value:X};"
            : string.Concat(runes.Take(8).Select(r => r.Value > 127 ? $"&#x{r.Value:X};" : r.ToString()));

        string codeEsc = runes.Count == 1
            ? (runes[0].Value <= 0xFFFF ? $"\\u{runes[0].Value:X4}" : $"\\U{runes[0].Value:X8}")
            : string.Concat(runes.Take(6).Select(r => r.Value <= 0xFFFF ? $"\\u{r.Value:X4}" : $"\\U{r.Value:X8}"));

        string cssEsc = runes.Count == 1
            ? $"\\{runes[0].Value:X4}"
            : string.Join(" ", runes.Take(4).Select(r => $"\\{r.Value:X4}"));

        string utf8 = bytes.Length <= 12
            ? string.Join(" ", bytes.Select(b => b.ToString("X2")))
            : string.Join(" ", bytes.Take(10).Select(b => b.ToString("X2"))) + " …";

        string name = !string.IsNullOrWhiteSpace(knownName)
            ? knownName
            : (runes.Count == 1 ? $"Unicode U+{runes[0].Value:X4}" : "Text Snippet");

        return new GlyphMetadata(text, name, cpLabel, html, codeEsc, cssEsc, utf8, runes.Count, bytes.Length);
    }

    // ------------------------------------------------------------------
    // UNICODE TEXT STYLER (FOR COMPOSE BAR)
    // ------------------------------------------------------------------
    public static string TransformText(string input, string styleId)
    {
        if (string.IsNullOrEmpty(input)) return "";
        return styleId switch
        {
            "bold" => MapMathAlpha(input, 0x1D400, 0x1D41A, 0x1D7CE),
            "italic" => MapMathItalic(input),
            "bold_italic" => MapMathAlpha(input, 0x1D468, 0x1D482, 0x1D7CE),
            "monospace" => MapMathAlpha(input, 0x1D670, 0x1D68A, 0x1D7F6),
            "double_struck" => MapDoubleStruck(input),
            "fullwidth" => MapFullwidth(input),
            "circled" => MapCircled(input),
            "small_caps" => MapSmallCaps(input),
            "superscript" => MapSuperscript(input),
            "upside_down" => MapUpsideDown(input),
            _ => input,
        };
    }

    private static string MapMathAlpha(string s, int upperBase, int lowerBase, int digitBase)
    {
        var sb = new StringBuilder(s.Length * 2);
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z') sb.Append(char.ConvertFromUtf32(upperBase + (c - 'A')));
            else if (c is >= 'a' and <= 'z') sb.Append(char.ConvertFromUtf32(lowerBase + (c - 'a')));
            else if (c is >= '0' and <= '9') sb.Append(char.ConvertFromUtf32(digitBase + (c - '0')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapMathItalic(string s)
    {
        var sb = new StringBuilder(s.Length * 2);
        foreach (char c in s)
        {
            if (c == 'h') sb.Append('ℎ');
            else if (c is >= 'A' and <= 'Z') sb.Append(char.ConvertFromUtf32(0x1D434 + (c - 'A')));
            else if (c is >= 'a' and <= 'z') sb.Append(char.ConvertFromUtf32(0x1D44E + (c - 'a')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapDoubleStruck(string s)
    {
        var sb = new StringBuilder(s.Length * 2);
        foreach (char c in s)
        {
            sb.Append(c switch
            {
                'C' => "ℂ", 'H' => "ℍ", 'N' => "ℕ", 'P' => "ℙ", 'Q' => "ℚ", 'R' => "ℝ", 'Z' => "ℤ",
                >= 'A' and <= 'Z' => char.ConvertFromUtf32(0x1D538 + (c - 'A')),
                >= 'a' and <= 'z' => char.ConvertFromUtf32(0x1D552 + (c - 'a')),
                >= '0' and <= '9' => char.ConvertFromUtf32(0x1D7D8 + (c - '0')),
                _ => c.ToString(),
            });
        }
        return sb.ToString();
    }

    private static string MapFullwidth(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c == ' ') sb.Append('\u3000');
            else if (c is >= '!' and <= '~') sb.Append((char)(0xFF01 + (c - '!')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapCircled(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z') sb.Append((char)(0x24B6 + (c - 'A')));
            else if (c is >= 'a' and <= 'z') sb.Append((char)(0x24D0 + (c - 'a')));
            else if (c is >= '1' and <= '9') sb.Append((char)(0x2460 + (c - '1')));
            else if (c == '0') sb.Append('⓪');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapSmallCaps(string s)
    {
        const string map = "ᴀʙᴄᴅᴇꜰɢʜɪᴊᴋʟᴍɴᴏᴘǫʀsᴛᴜᴠᴡxʏᴢ";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c is >= 'a' and <= 'z') sb.Append(map[c - 'a']);
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapSuperscript(string s)
    {
        const string lower = "ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖᑫʳˢᵗᵘᵛʷˣʸᶻ";
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c is >= 'a' and <= 'z') sb.Append(lower[c - 'a']);
            else if (c is >= 'A' and <= 'Z') sb.Append(lower[c - 'A']);
            else if (c is >= '0' and <= '9') sb.Append(digits[c - '0']);
            else sb.Append(c switch { '+' => '⁺', '-' => '⁻', '=' => '⁼', '(' => '⁽', ')' => '⁾', _ => c });
        }
        return sb.ToString();
    }

    private static string MapUpsideDown(string s)
    {
        var map = new Dictionary<char, string>
        {
            ['a'] = "ɐ", ['b'] = "q", ['c'] = "ɔ", ['d'] = "p", ['e'] = "ǝ", ['f'] = "ɟ", ['g'] = "ƃ",
            ['h'] = "ɥ", ['i'] = "ᴉ", ['j'] = "ɾ", ['k'] = "ʞ", ['l'] = "l", ['m'] = "ɯ", ['n'] = "u",
            ['o'] = "o", ['p'] = "d", ['q'] = "b", ['r'] = "ɹ", ['s'] = "s", ['t'] = "ʇ", ['u'] = "n",
            ['v'] = "ʌ", ['w'] = "ʍ", ['x'] = "x", ['y'] = "ʎ", ['z'] = "z",
            ['A'] = "∀", ['B'] = "𐐒", ['C'] = "Ɔ", ['D'] = "p", ['E'] = "Ǝ", ['F'] = "Ⅎ", ['G'] = "פ",
            ['H'] = "H", ['I'] = "I", ['J'] = "ſ", ['K'] = "ʞ", ['L'] = "˥", ['M'] = "W", ['N'] = "N",
            ['O'] = "O", ['P'] = "Ԁ", ['Q'] = "Q", ['R'] = "ɹ", ['S'] = "S", ['T'] = "┴", ['U'] = "∩",
            ['V'] = "Λ", ['W'] = "M", ['X'] = "X", ['Y'] = "⅄", ['Z'] = "Z",
            ['!'] = "¡", ['?'] = "¿", ['.'] = "˙", [','] = "'", ['('] = ")", [')'] = "(", ['['] = "]", [']'] = "[",
        };
        var chars = s.ToCharArray();
        Array.Reverse(chars);
        var sb = new StringBuilder(chars.Length);
        foreach (char c in chars)
            sb.Append(map.TryGetValue(c, out var mapped) ? mapped : c.ToString());
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // CURATED CATALOG BUILDER
    // ------------------------------------------------------------------
    private static List<GlyphItem> BuildAllCurated()
    {
        var list = new List<GlyphItem>(900);

        void Sym(string cat, string sub, params (string Ch, string Name, string Kw)[] items)
        {
            foreach (var (ch, name, kw) in items)
                list.Add(new GlyphItem(ch, name, cat, sub, kw));
        }

        void Chars(string cat, string sub, string chars, string kw)
        {
            foreach (var rune in chars.EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune)) continue;
                var s = rune.ToString();
                list.Add(new GlyphItem(s, $"{sub} U+{rune.Value:X4}", cat, sub, $"{kw} U+{rune.Value:X4}"));
            }
        }

        // 1. COSMIC & STARS
        Sym("Cosmic & Stars", "Stars",
            ("✦", "Four-Pointed Star", "star sparkle cosmic"),
            ("✧", "White Four-Pointed Star", "star sparkle outline"),
            ("★", "Black Star", "star solid favorite"),
            ("☆", "White Star", "star outline favorite"),
            ("✪", "Circled White Star", "star badge"),
            ("✫", "Open Centre Star", "star"),
            ("✬", "Black Centre Star", "star"),
            ("✭", "Outlined Black Star", "star"),
            ("✮", "Heavy Outlined Star", "star"),
            ("✯", "Pinwheel Star", "star"),
            ("✰", "Shadowed White Star", "star"),
            ("⋆", "Star Operator", "star small dot"),
            ("✵", "Eight-Pointed Pinwheel Star", "star burst"),
            ("✶", "Six-Pointed Star", "star"),
            ("✷", "Eight-Pointed Rectilinear Star", "star"),
            ("✸", "Heavy Eight-Pointed Star", "star"),
            ("✹", "Twelve-Pointed Star", "star sun"),
            ("✺", "Sixteen-Pointed Asterisk", "star burst"),
            ("✻", "Teardrop Asterisk", "star snowflake"),
            ("✼", "Open Centre Asterisk", "star flower"),
            ("✽", "Heavy Teardrop Asterisk", "star"),
            ("✾", "Six-Petalled Florette", "flower star"),
            ("✿", "Black Florette", "flower sakura blossom"),
            ("❀", "White Florette", "flower sakura blossom"),
            ("❁", "Eight-Petalled Florette", "flower"),
            ("❖", "Black Diamond Minus White X", "diamond cosmic ornament"),
            ("◇", "White Diamond", "diamond"),
            ("◆", "Black Diamond", "diamond"),
            ("◈", "White Diamond Containing Black Diamond", "diamond gem"),
            ("⟡", "Concave-Sided Diamond", "star diamond"),
            ("⟐", "White Diamond With Centred Dot", "diamond orbit"),
            ("Ω", "Greek Capital Omega", "omega mothership ohm"),
            ("ø", "Latin Small O With Stroke", "slashed o mothership"),
            ("Ø", "Latin Capital O With Stroke", "slashed o diameter"),
            ("☄", "Comet", "comet meteor space"),
            ("☀", "Black Sun With Rays", "sun weather star"),
            ("☼", "White Sun With Rays", "sun"),
            ("☽", "First Quarter Moon", "moon crescent night"),
            ("☾", "Last Quarter Moon", "moon crescent night"),
            ("☉", "Sun / Sol", "sun planet astro"),
            ("☿", "Mercury", "planet astro"),
            ("♀", "Venus", "planet astro female"),
            ("♁", "Earth", "planet astro earth"),
            ("♂", "Mars", "planet astro male"),
            ("♃", "Jupiter", "planet astro"),
            ("♄", "Saturn", "planet astro"),
            ("♅", "Uranus", "planet astro"),
            ("♆", "Neptune", "planet astro"),
            ("♇", "Pluto", "planet astro"),
            ("♈", "Aries", "zodiac astro"),
            ("♉", "Taurus", "zodiac astro"),
            ("♊", "Gemini", "zodiac astro"),
            ("♋", "Cancer", "zodiac astro"),
            ("♌", "Leo", "zodiac astro"),
            ("♍", "Virgo", "zodiac astro"),
            ("♎", "Libra", "zodiac astro"),
            ("♏", "Scorpio", "zodiac astro"),
            ("♐", "Sagittarius", "zodiac astro"),
            ("♑", "Capricorn", "zodiac astro"),
            ("♒", "Aquarius", "zodiac astro"),
            ("♓", "Pisces", "zodiac astro"));

        // 2. ARROWS & KEYS
        Sym("Arrows & Keys", "Arrows",
            ("←", "Leftwards Arrow", "arrow left"),
            ("↑", "Upwards Arrow", "arrow up"),
            ("→", "Rightwards Arrow", "arrow right"),
            ("↓", "Downwards Arrow", "arrow down"),
            ("↔", "Left Right Arrow", "arrow horizontal"),
            ("↕", "Up Down Arrow", "arrow vertical"),
            ("↖", "North West Arrow", "arrow diagonal"),
            ("↗", "North East Arrow", "arrow diagonal external"),
            ("↘", "South East Arrow", "arrow diagonal"),
            ("↙", "South West Arrow", "arrow diagonal"),
            ("⇐", "Leftwards Double Arrow", "arrow double"),
            ("⇑", "Upwards Double Arrow", "arrow double"),
            ("⇒", "Rightwards Double Arrow", "arrow double implies"),
            ("⇓", "Downwards Double Arrow", "arrow double"),
            ("⇔", "Left Right Double Arrow", "arrow double iff"),
            ("⇄", "Right Over Left Arrows", "arrow swap switch"),
            ("⇅", "Up Down Paired Arrows", "arrow sort"),
            ("⇆", "Left Over Right Arrows", "arrow swap"),
            ("↺", "Anticlockwise Open Circle Arrow", "arrow undo refresh"),
            ("↻", "Clockwise Open Circle Arrow", "arrow redo loop reload"),
            ("↩", "Leftwards Arrow With Hook", "arrow return back"),
            ("↪", "Rightwards Arrow With Hook", "arrow forward"),
            ("⤴", "Arrow Pointing Right Then Curving Up", "arrow curve"),
            ("⤵", "Arrow Pointing Right Then Curving Down", "arrow curve"),
            ("➜", "Heavy Round-Tipped Rightwards Arrow", "arrow pointer"),
            ("➔", "Heavy Wide-Headed Rightwards Arrow", "arrow pointer"),
            ("➤", "Black Rightwards Arrowhead", "arrow bullet"),
            ("➥", "Heavy Black Curved Downwards Arrow", "arrow"),
            ("➦", "Heavy Black Curved Upwards Arrow", "arrow"),
            ("➨", "Heavy Concave-Pointed Rightwards Arrow", "arrow"),
            ("⇥", "Rightwards Arrow To Bar (Tab)", "tab key"),
            ("⇤", "Leftwards Arrow To Bar (Shift+Tab)", "backtab key"),
            ("⇪", "Upwards White Arrow From Bar (Caps)", "caps lock key"),
            ("⌘", "Place Of Interest (Command)", "key command mac"),
            ("⌥", "Option Key", "key alt option"),
            ("⇧", "Upwards White Arrow (Shift)", "key shift"),
            ("⌃", "Up Arrowhead (Control)", "key ctrl control"),
            ("⏎", "Return Symbol", "key enter return"),
            ("⌫", "Erase To Left (Backspace)", "key backspace delete"),
            ("⌦", "Erase To Right (Delete)", "key delete"),
            ("⎋", "Broken Circle With NW Arrow (Esc)", "key escape"),
            ("⏏", "Eject Symbol", "media eject"),
            ("▶", "Play Triangle", "media play right"),
            ("⏸", "Pause Bars", "media pause"),
            ("⏹", "Stop Square", "media stop"),
            ("⏯", "Play / Pause", "media play pause"),
            ("⏭", "Next Track", "media next skip"),
            ("⏮", "Previous Track", "media prev back"),
            ("⏪", "Fast Reverse", "media rewind"),
            ("⏩", "Fast Forward", "media forward"));

        // 3. BOX DRAWING, BLOCKS & SHAPES
        Chars("Box & Shapes", "Box Light", "─│┌┐└┘├┤┬┴┼╭╮╰╯┄┆┈┊╱╲╳", "box border line tui ascii");
        Chars("Box & Shapes", "Box Double", "═║╔╗╚╝╠╣╦╩╬╒╓╕╖╘╙╛╜╞╟╡╢╤╥╧╨╪╫", "box double border tui ascii");
        Chars("Box & Shapes", "Box Heavy", "━┃┏┓┗┛┣┫┳┻╋╸╹╺╻", "box heavy thick line tui");
        Chars("Box & Shapes", "Blocks", "░▒▓█▀▄▌▐▛▜▙▟▖▗▘▝▚▞", "block shade progress bar ascii");
        Chars("Box & Shapes", "Geometric", "■□▪▫▬▭▲△▴▵▶▷▸▹▼▽▾▿◀◁◂◃●○◉◎◌◍◐◑◒◓◔◕◫◰◱◲◳", "shape square circle triangle");
        Chars("Box & Shapes", "Braille", "⠀⠁⠂⠃⠄⠅⠆⠇⠈⠉⠊⠋⠌⠍⠎⠏⠐⠑⠒⠓⠔⠕⠖⠗⠘⠙⠚⠛⠜⠝⠞⠟⠿⣿", "braille dots spinner");

        // 4. MATH & TECH
        Sym("Math & Tech", "Operators",
            ("±", "Plus-Minus", "math plus minus"),
            ("×", "Multiplication Sign", "math multiply times x"),
            ("÷", "Division Sign", "math divide"),
            ("≠", "Not Equal To", "math not equal"),
            ("≈", "Almost Equal To", "math approx roughly"),
            ("≡", "Identical To", "math equivalent triple bar"),
            ("≤", "Less Than Or Equal", "math leq"),
            ("≥", "Greater Than Or Equal", "math geq"),
            ("≪", "Much Less Than", "math"),
            ("≫", "Much Greater Than", "math"),
            ("∞", "Infinity", "math infinity forever"),
            ("√", "Square Root", "math sqrt radical"),
            ("∛", "Cube Root", "math"),
            ("∑", "N-Ary Summation", "math sum sigma"),
            ("∏", "N-Ary Product", "math product pi"),
            ("∫", "Integral", "math calculus"),
            ("∮", "Contour Integral", "math calculus"),
            ("∂", "Partial Differential", "math calculus"),
            ("∆", "Increment / Delta", "math delta change"),
            ("∇", "Nabla / Gradient", "math vector gradient"),
            ("∈", "Element Of", "math set in"),
            ("∉", "Not An Element Of", "math set"),
            ("⊂", "Subset Of", "math set"),
            ("⊃", "Superset Of", "math set"),
            ("⊆", "Subset Or Equal", "math set"),
            ("⊇", "Superset Or Equal", "math set"),
            ("∪", "Union", "math set"),
            ("∩", "Intersection", "math set"),
            ("∅", "Empty Set", "math null empty"),
            ("∀", "For All", "logic quantifier"),
            ("∃", "There Exists", "logic quantifier"),
            ("¬", "Not Sign", "logic negation"),
            ("∧", "Logical And", "logic and"),
            ("∨", "Logical Or", "logic or"),
            ("⊕", "Circled Plus (XOR)", "logic xor"),
            ("⊗", "Circled Times (Tensor)", "math tensor"),
            ("⊥", "Up Tack (Perpendicular)", "math perpendicular"),
            ("∥", "Parallel To", "math parallel"),
            ("∴", "Therefore", "logic therefore"),
            ("∵", "Because", "logic because"),
            ("∝", "Proportional To", "math"),
            ("°", "Degree Sign", "unit degree temp angle"),
            ("′", "Prime (Minutes/Feet)", "unit prime"),
            ("″", "Double Prime (Seconds/Inches)", "unit"),
            ("‰", "Per Mille", "percent math"),
            ("µ", "Micro Sign", "unit micro mu"),
            ("℃", "Degree Celsius", "unit temp celsius"),
            ("℉", "Degree Fahrenheit", "unit temp fahrenheit"),
            ("ℕ", "Double-Struck N (Naturals)", "math set"),
            ("ℤ", "Double-Struck Z (Integers)", "math set"),
            ("ℚ", "Double-Struck Q (Rationals)", "math set"),
            ("ℝ", "Double-Struck R (Reals)", "math set"),
            ("ℂ", "Double-Struck C (Complex)", "math set"));
        Chars("Math & Tech", "Fractions", "¼½¾⅐⅑⅒⅓⅔⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞", "fraction math number");
        Chars("Math & Tech", "Super & Sub", "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁿ₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎", "superscript subscript exponent");

        // 5. CURRENCY, MARKS & PUNCTUATION
        Sym("Currency & Marks", "Currency",
            ("¢", "Cent Sign", "currency money"),
            ("£", "Pound Sterling", "currency money gbp"),
            ("¥", "Yen / Yuan", "currency money jpy cny"),
            ("€", "Euro Sign", "currency money eur"),
            ("₹", "Indian Rupee", "currency money inr"),
            ("₽", "Russian Ruble", "currency money rub"),
            ("₩", "Korean Won", "currency money krw"),
            ("₿", "Bitcoin Sign", "currency crypto btc"),
            ("¤", "Generic Currency", "currency"));
        Sym("Currency & Marks", "Marks & Suits",
            ("©", "Copyright Sign", "copyright legal"),
            ("®", "Registered Sign", "registered legal"),
            ("™", "Trade Mark Sign", "trademark legal"),
            ("§", "Section Sign", "section legal"),
            ("¶", "Pilcrow (Paragraph)", "paragraph"),
            ("†", "Dagger", "dagger footnote"),
            ("‡", "Double Dagger", "dagger footnote"),
            ("•", "Bullet", "bullet dot"),
            ("·", "Middle Dot", "dot interpunct"),
            ("…", "Horizontal Ellipsis", "ellipsis dots"),
            ("—", "Em Dash", "dash em"),
            ("–", "En Dash", "dash en"),
            ("«", "Left Guillemet", "quote french"),
            ("»", "Right Guillemet", "quote french"),
            ("‹", "Single Left Guillemet", "quote"),
            ("›", "Single Right Guillemet", "quote"),
            ("“", "Left Double Quote", "quote"),
            ("”", "Right Double Quote", "quote"),
            ("‘", "Left Single Quote", "quote"),
            ("’", "Right Single Quote", "quote apostrophe"),
            ("¡", "Inverted Exclamation", "spanish punctuation"),
            ("¿", "Inverted Question", "spanish punctuation"),
            ("№", "Numero Sign", "number"),
            ("✓", "Check Mark", "check ok done yes"),
            ("✔", "Heavy Check Mark", "check ok done yes"),
            ("✕", "Multiplication X", "cross close cancel no"),
            ("✖", "Heavy Multiplication X", "cross close cancel"),
            ("✗", "Ballot X", "cross no fail"),
            ("✘", "Heavy Ballot X", "cross no fail"),
            ("⚠", "Warning Sign", "warning alert"),
            ("⚡", "High Voltage", "lightning zap power"),
            ("❄", "Snowflake", "snow cold winter"),
            ("♪", "Eighth Note", "music note audio"),
            ("♫", "Beamed Eighth Notes", "music note audio"),
            ("♬", "Beamed Sixteenth Notes", "music note"),
            ("♭", "Music Flat", "music flat"),
            ("♮", "Music Natural", "music"),
            ("♯", "Music Sharp", "music sharp"),
            ("♥", "Black Heart Suit", "heart love card"),
            ("♡", "White Heart Suit", "heart love outline"),
            ("❣", "Heart Exclamation", "heart love"),
            ("♠", "Spade Suit", "card spade"),
            ("♣", "Club Suit", "card club"),
            ("♦", "Diamond Suit", "card diamond"),
            ("♛", "Black Chess Queen", "crown chess"),
            ("♚", "Black Chess King", "crown chess"),
            ("☕", "Hot Beverage", "coffee tea cozy"),
            ("☂", "Umbrella", "rain weather"),
            ("☎", "Telephone", "phone"),
            ("✉", "Envelope", "mail email"),
            ("✎", "Pencil", "edit write"),
            ("✂", "Scissors", "cut snip"),
            ("⚙", "Gear", "settings cog"));

        // 6. LATIN ACCENTS
        Chars("Latin Accents", "Lowercase", "áàâäãåæçéèêëíìîïñóòôöõøœšúùûüýÿžßþð", "latin accent diacritic spanish french german nordic");
        Chars("Latin Accents", "Uppercase", "ÁÀÂÄÃÅÆÇÉÈÊËÍÌÎÏÑÓÒÔÖÕØŒŠÚÙÛÜÝŸŽÞÐ", "latin accent uppercase diacritic");

        // 7. GREEK & CYRILLIC
        Chars("Greek & Cyrillic", "Greek Upper", "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ", "greek alphabet alpha beta gamma delta omega pi sigma");
        Chars("Greek & Cyrillic", "Greek Lower", "αβγδεζηθικλμνξοπρςστυφχψω", "greek alphabet lowercase lambda pi theta mu omega");
        Chars("Greek & Cyrillic", "Cyrillic", "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя", "cyrillic russian slavic");

        // 8. HIRAGANA & KATAKANA
        Chars("Hiragana & Katakana", "Hiragana", "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをんがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽっゃゅょー", "japanese hiragana kana");
        Chars("Hiragana & Katakana", "Katakana", "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲンガギグゲゴザジズゼゾダヂヅデドバビブベボパピプペポッャュョー・", "japanese katakana kana");

        // 9. KAOMOJI (135+ CURATED EXPRESSIONS)
        void Kao(string mood, params (string Face, string Name, string Kw)[] items)
        {
            foreach (var (face, name, kw) in items)
                list.Add(new GlyphItem(face, name, "Kaomoji", mood, $"kaomoji {mood} {kw}", IsWide: true));
        }

        Kao("Space & Alien",
            ("⊂(◉‿◉)つ", "Friendly Alien", "alien space hug"),
            ("＼(◎o◎)／", "Abducted", "alien beam space"),
            ("( ͡° ͜ʖ ͡° )✧", "Cosmic Smirk", "space sparkle"),
            ("(ﾉ◕ヮ◕)ﾉ*:･ﾟ✧", "Starlight Toss", "stars sparkle magic"),
            ("✧･ﾟ: *✧･ﾟ:*", "Stardust Trail", "stars sparkle"),
            ("☆.。.:*・°☆", "Orbital Sparkles", "stars orbit"),
            ("(*ﾟ∀ﾟ*)☆", "Starstruck", "star happy"),
            ("(=^･ω･^=)☄", "Space Cat Comet", "cat comet"),
            ("ヾ(☆▽☆)", "Star Cheer", "star happy"),
            ("⊂((・▽・))⊃", "Zero-G Float", "space float"),
            ("(つ✧ω✧)つ", "Starry Reach", "star sparkle"),
            ("∠( ᐛ 」∠)＿", "Low-Gravity Lounge", "chill space"),
            ("~(˘▾˘~) ✦", "Cosmic Drift", "space dance"));

        Kao("Happy & Cozy",
            ("(◕‿◕)", "Cozy Smile", "happy smile"),
            ("(◕‿◕✿)", "Sakura Smile", "happy flower cute"),
            ("(｡◕‿◕｡)", "Soft Smile", "happy soft"),
            ("(*^▽^*)", "Big Grin", "happy joy"),
            ("(＾▽＾)", "Cheerful", "happy"),
            ("ヽ(>∀<☆)ノ", "Ecstatic", "happy star"),
            ("(≧◡≦)", "Delighted", "happy cute"),
            ("(o^▽^o)", "Sunny", "happy"),
            ("(´｡• ᵕ •｡`)", "Warm Glow", "cozy soft happy"),
            ("(◡‿◡✿)", "Peaceful Blossom", "calm cozy flower"),
            ("( ˙꒳˙ )", "Content", "cozy calm"),
            ("╰(*°▽°*)╯", "Yay!", "happy celebrate"),
            ("٩(◕‿◕｡)۶", "Happy Bounce", "happy cheer"),
            ("(b ᵔ▽ᵔ)b", "Thumbs Up", "happy approval"),
            ("(•̀ᴗ•́)و ̑̑", "You Got This", "encourage hype"));

        Kao("Sparkle & Magic",
            ("(ﾉ◕ヮ◕)ﾉ*:・ﾟ✧", "Magic Sparkle", "sparkle magic"),
            ("(∩^o^)⊃━☆ﾟ.*･｡ﾟ", "Wizard Cast", "magic wand spell"),
            ("(づ｡◕‿‿◕｡)づ*:･ﾟ✧", "Sparkle Hug", "magic hug"),
            ("(*✧×✧*)", "Glitter Eyes", "sparkle excited"),
            ("(★ω★)/", "Star Eyes", "star sparkle"),
            ("☆*:.｡.o(≧▽≦)o.｡.:*☆", "Sparkle Burst", "celebrate sparkle"),
            ("｡ﾟ(ﾟ´ω`ﾟ)ﾟ｡", "Glimmer", "sparkle"),
            ("(人´∀`)☆゜’・:*", "Wish Upon A Star", "wish sparkle"),
            ("✧٩(ˊωˋ*)و✧", "Sparkle Victory", "win sparkle"),
            ("(*・∀・*)人(*・∀・*)", "High Five", "friends cheer"));

        Kao("Love & Cute",
            ("(♥ω♥*)", "Heart Eyes", "love heart"),
            ("(´▽`ʃ♡ƪ)", "Sending Love", "love heart"),
            ("(づ￣ ³￣)づ", "Air Kiss", "love kiss hug"),
            ("( ˘ ³˘)♥", "Blow Kiss", "love kiss"),
            ("(◍•ᴗ•◍)❤", "Warm Heart", "love cute"),
            ("(灬º‿º灬)♡", "Blushing", "love blush cute"),
            ("♡(ŐωŐ人)", "Adoring", "love cute"),
            ("(｡♥‿♥｡)", "Smitten", "love heart"),
            ("(⁄ ⁄•⁄ω⁄•⁄ ⁄)", "Shy Blush", "shy cute blush"),
            ("(っ´▽`)っ", "Cozy Hug", "hug warm"),
            ("⊂(・﹏・⊂)", "Need Hug", "hug cute"),
            ("(っ˘̩╭╮˘̩)っ", "Comfort Hug", "hug"));

        Kao("Shrug & Chill",
            (@"¯\_(ツ)_/¯", "Classic Shrug", "shrug dunno whatever"),
            (@"¯\_(⊙_ʖ⊙)_/¯", "Confused Shrug", "shrug confused"),
            (@"┐(￣ヘ￣)┌", "Unbothered Shrug", "shrug chill"),
            (@"╮(╯▽╰)╭", "Oh Well", "shrug"),
            (@"(ー_ー)!!", "Deadpan", "chill unimpressed"),
            ("(￣ー￣)", "Smug Chill", "chill smug"),
            ("(⌐■_■)", "Deal With It", "cool sunglasses"),
            ("( •_•)>⌐■-■", "Putting On Shades", "cool sunglasses"),
            ("(¬‿¬)", "Sly", "smug chill"),
            ("(─‿─)", "Relaxed", "calm chill"),
            ("( ˘ω˘ )", "Zen Mode", "calm zen"));

        Kao("Surprised & Shock",
            ("(⊙_⊙)", "Wide Eyed", "surprised shock"),
            ("(°o°)", "Whoa", "surprised"),
            ("(ﾟДﾟ;)", "Panic Shock", "shock panic"),
            ("∑(O_O;)", "Jolted", "shock surprised"),
            ("(O_O;)", "Stunned", "shock"),
            ("(・_・;)", "Sweat Drop", "awkward nervous"),
            ("(⊙_◎)", "Dizzy Shock", "confused"),
            ("Σ(ﾟДﾟ；≡；ﾟдﾟ)", "Double Take", "panic surprised"),
            ("w(°ｏ°)w", "Amazed", "wow surprised"),
            ("┐(‘～`；)┌", "Wait What", "confused"));

        Kao("Sad & Crying",
            ("(T_T)", "Classic Cry", "sad cry tears"),
            ("(╥_╥)", "Waterfall Tears", "sad cry"),
            ("(;´༎ຶД༎ຶ`)", "Dramatic Sob", "cry sad"),
            ("(っ- ‸ – ς)", "Downcast", "sad gloomy"),
            ("(´；ω；`)", "Teary", "sad cute cry"),
            ("(个_个)", "Gloomy", "sad"),
            ("(╯︵╰,)", "Sighing", "sad"),
            ("(｡•́︿•̀｡)", "Pouting Sad", "sad pout"),
            ("( ; ω ; )", "Soft Cry", "sad tears"),
            ("(-_-;)", "Rough Day", "tired sad"));

        Kao("Angry & Flip",
            ("(╯°□°）╯︵ ┻━┻", "Table Flip", "angry flip table"),
            ("┻━┻ ︵ヽ(`Д´)ﾉ︵ ┻━┻", "Double Table Flip", "angry flip"),
            ("┬─┬ノ( º _ ºノ)", "Put Table Back", "calm unflip table"),
            ("(ノಠ益ಠ)ノ彡┻━┻", "Rage Flip", "angry flip"),
            ("(╬ಠ益ಠ)", "Furious", "angry"),
            ("(ಠ_ಠ)", "Look Of Disapproval", "glare stare"),
            ("(눈_눈)", "Suspicious Glare", "glare stare"),
            ("(ง •̀_•́)ง", "Ready To Fight", "fight determined"),
            ("(っ˘ڡ˘ς)", "Cheeky", "playful"),
            ("(｡•̀ᴗ-)✧", "Confident Wink", "wink"));

        Kao("Cats & Animals",
            ("(=^･ω･^=)", "Classic Cat", "cat neko"),
            ("(=^･ｪ･^=)", "Fluffy Cat", "cat neko"),
            ("(=｀ω´=)", "Feisty Cat", "cat neko"),
            ("(=^-ω-^=)", "Happy Cat", "cat neko"),
            ("/ᐠ｡ꞈ｡ᐟ\\", "Minimal Cat", "cat neko cute"),
            ("ฅ^•ﻌ•^ฅ", "Cat Paws", "cat paws neko"),
            ("ʕ•ᴥ•ʔ", "Little Bear", "bear cute"),
            ("ʕ •́؈•̀ ₎", "Shy Bear", "bear"),
            ("(ᵔᴥᵔ)", "Happy Dog", "dog puppy"),
            ("(\\_/) ( •_•) />🍪", "Cookie Bunny", "bunny rabbit cookie"),
            ("(・⊝・)", "Birb", "bird cute"),
            ("<><", "Tiny Fish", "fish"),
            ("くコ:彡", "Squid", "squid ocean"));

        Kao("Music & Dance",
            ("♪┏(・o･)┛♪", "Grooving", "music dance"),
            ("└(＾＾)┐", "Side Step", "dance happy"),
            ("┌(＾＾)┘", "Step Left", "dance happy"),
            ("~(˘▾˘~)", "Sway Right", "dance chill"),
            ("(~˘▾˘)~", "Sway Left", "dance chill"),
            ("ヾ(⌐■_■)ノ♪", "DJ Cool", "music cool dance"),
            ("♫.(◠‿◠).♫", "Humming", "music happy"),
            ("♪(๑ᴖ◡ᴖ๑)♪", "Singing", "music cute"),
            ("ヽ(o^ ^o)ﾉ♪", "Jamming", "music party"));

        Kao("Sleepy & Tired",
            ("(－_－) zzZ", "Fast Asleep", "sleep tired zzz"),
            ("(∪｡∪)｡｡｡zzZ", "Cozy Nap", "sleep nap"),
            ("(￣o￣) . z Z", "Snoozing", "sleep"),
            ("(´〜｀*) zzz", "Dreaming", "sleep"),
            ("(_ _).oO", "Daydreaming", "sleepy"),
            ("(っ˕ -｡)ᶻ 𝗓 𐰁", "Cozy Sleepy", "sleep cute"),
            ("(×_×)", "KO / Exhausted", "tired dead"),
            ("(:3[▓▓]", "Tucked In Bed", "sleep bed cozy"));

        Kao("Waving & Hello",
            ("(・ω・)ノ", "Friendly Wave", "hi hello wave"),
            ("( ´ ▽ ` )ﾉ", "Warm Hello", "hi hello wave"),
            ("ヾ(・ω・*)", "Little Wave", "hi bye wave"),
            ("( ^_^)／", "Hey There", "hi hello"),
            ("o(*^▽^*)┛", "Big Wave", "hi hello cheer"),
            ("(･ω･)ﾉﾞ", "Bye Wave", "bye wave"),
            ("(*・ω・)ﾉ", "Soft Hello", "hi wave"),
            ("＼(＾▽＾)／", "Welcome!", "welcome hello"));

        // 10. SPECIAL ASCII, DIVIDERS & MINI ART
        void Ascii(string sub, bool multi, params (string Art, string Name, string Kw)[] items)
        {
            foreach (var (art, name, kw) in items)
                list.Add(new GlyphItem(art, name, "ASCII", sub, $"ascii {sub} {kw}", IsWide: true, IsMultiline: multi));
        }

        Ascii("Dividers & Rules", false,
            ("────────── ✦ ──────────", "Star Rule", "divider line star"),
            ("══════════ ❖ ══════════", "Double Diamond Rule", "divider double"),
            ("· · ─────── ·✦· ─────── · ·", "Dotted Star Divider", "divider dots"),
            ("─── ✧ ── ✦ ── ✧ ───", "Triple Star Divider", "divider"),
            ("━━━━━━━━━━━━━━━━━━━━━━━", "Heavy Bar", "divider line"),
            ("┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄", "Dashed Rule", "divider dash"),
            ("░░░░▒▒▒▒▓▓▓▓████▓▓▓▓▒▒▒▒░░░░", "Gradient Shade Bar", "divider shade block"),
            ("╔═════════════════════╗", "Double Box Top", "box header"),
            ("╚═════════════════════╝", "Double Box Bottom", "box footer"),
            ("╭─────────────────────╮", "Rounded Box Top", "box rounded"),
            ("╰─────────────────────╯", "Rounded Box Bottom", "box rounded"),
            ("«────── « ⋅ʚ✦ɞ⋅ » ──────»", "Ornamental Wings", "divider fancy"),
            ("★·.·´¯`·.·★  ★·.·´¯`·.·★", "Retro Star Wave", "divider retro"),
            ("───[ Ω >_ ]───", "Møthership Tag Rule", "divider mothership"));

        Ascii("Frames & Badges", false,
            ("[ ✦  TITLE  ✦ ]", "Star Bracket Badge", "badge header"),
            ("【  HEADER  】", "Lenticular Header", "badge header japanese"),
            ("『  NOTICE  』", "Corner Bracket Tag", "badge quote"),
            ("❖  STATUS: ONLINE  ❖", "Online Status Tag", "status badge"),
            ("▓▒░  LOADING 75%  ░▒▓", "Shade Progress Badge", "progress loading"),
            ("[████████░░] 80%", "Block Progress Bar", "progress bar"),
            ("╭─[ ✦ NOTE ]─────────", "Callout Top", "callout box"),
            ("├── item", "Tree Branch", "tree list"),
            ("└── last", "Tree Leaf", "tree list"),
            ("▸  Bullet Point", "Arrow Bullet", "bullet list"));

        Ascii("Space & Cosmic Art", true,
            ("   .---.\n _/     \\_\n'-(-----)-'\n   /   \\", "Paper Saucer", "ufo saucer mothership space"),
            ("     /\\\n    /  \\\n   | Ω  |\n   |    |\n  /|____|\\\n /_/ || \\_\\", "Orbital Rocket", "rocket ship space"),
            ("   _.._\n .' .-'`\n/  /\n|  |\n\\  '.___.;\n '._  _.'", "Crescent Moon", "moon night space"),
            ("     ✦\n  ✧  |  ✧\n─── ✦ ───\n  ✧  |  ✧\n     ✦", "Star Compass", "star compass cosmic"),
            ("  .  *  .  ✦\n*   ___   .\n  .'   '.   *\n :  (o)  :\n  '.___.'  ✧", "Ringed Planet", "planet saturn space"),
            ("╔════════════════╗\n║ ✦ MØTHERSHIP Ω ║\n╚════════════════╝", "Bridge Banner", "banner box mothership"));

        Ascii("Cozy Mini Art", true,
            (" /\\_/\\\n( o.o )\n > ^ <", "Classic ASCII Cat", "cat kitty animal"),
            ("  ( (\n   ) )\n........\n|      |]\n\\      /\n `----'", "Steaming Mug", "coffee tea cozy"),
            ("╭───────────╮\n│  (◕‿◕✿)   │\n╰───────────╯", "Cozy Boxed Smile", "box cute smile"),
            ("  ♪ ♫\n (o_o)\n /| |\\\n  / \\", "Tiny Dancer", "music dance"),
            ("┌──────────────┐\n│  TODO LIST   │\n├──────────────┤\n│ [x] Launch   │\n│ [ ] Explore  │\n└──────────────┘", "ASCII Checklist Card", "todo checklist box"));

        return list;
    }
}
