using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Mothership.Core;

namespace Mothership.App;

public partial class GlyphsBayView : UserControl
{
    private const string SettingFavoritesKey = "glyphs_favorites_json";
    private const string SettingRecentKey = "glyphs_recent_json";
    private const int MaxRecent = 48;

    private readonly MothershipDatabase _db;
    private readonly List<GlyphItem> _favorites = [];
    private readonly List<GlyphItem> _recent = [];

    private string _activeNav = "cat:Cosmic & Stars";
    private string _activeKaomojiMood = "All Kaomoji";
    private string _activeAsciiGroup = "All ASCII";
    private UnicodeBlockInfo _activeUnicodeBlock = GlyphCatalog.UnicodeBlocks[0];
    private FontFamily _previewFont = new("Segoe UI Symbol, Segoe UI");
    private double _glyphFontSize = 22.0;
    private GlyphItem _inspected = GlyphCatalog.AllCurated[0];
    private bool _suppressEvents = true;

    public event EventHandler<string>? SendToTerminalRequested;
    public event EventHandler<string>? InsertInForgeRequested;

    public GlyphsBayView(MothershipDatabase db)
    {
        InitializeComponent();
        _db = db;

        LoadPersistedLists();
        PopulateFontPicker();
        PopulateUnicodeBlocks();

        _suppressEvents = false;
        SelectNav("cat:Cosmic & Stars");
        UpdateInspector(_inspected, copiedNote: null);
    }

    private void LoadPersistedLists()
    {
        try
        {
            var favJson = _db.GetSetting(SettingFavoritesKey, "");
            if (!string.IsNullOrWhiteSpace(favJson))
            {
                var loaded = JsonSerializer.Deserialize<List<GlyphItem>>(favJson);
                if (loaded is not null) _favorites.AddRange(loaded);
            }
        }
        catch { }

        if (_favorites.Count == 0)
        {
            // Seed a few handy cosmic favorites on first launch
            _favorites.AddRange([
                new("✦", "Four-Pointed Star", "Favorites", "Pinned", "star cosmic"),
                new("Ω", "Greek Capital Omega", "Favorites", "Pinned", "omega mothership"),
                new("ø", "Slashed o", "Favorites", "Pinned", "mothership"),
                new("(ﾉ◕ヮ◕)ﾉ*:･ﾟ✧", "Starlight Toss", "Favorites", "Pinned", "kaomoji sparkle", IsWide: true),
                new(@"¯\_(ツ)_/¯", "Classic Shrug", "Favorites", "Pinned", "kaomoji shrug", IsWide: true),
                new("────────── ✦ ──────────", "Star Rule", "Favorites", "Pinned", "ascii divider", IsWide: true),
            ]);
        }

        try
        {
            var recJson = _db.GetSetting(SettingRecentKey, "");
            if (!string.IsNullOrWhiteSpace(recJson))
            {
                var loaded = JsonSerializer.Deserialize<List<GlyphItem>>(recJson);
                if (loaded is not null) _recent.AddRange(loaded);
            }
        }
        catch { }
    }

    private void SaveFavorites()
    {
        try { _db.SetSetting(SettingFavoritesKey, JsonSerializer.Serialize(_favorites)); } catch { }
    }

    private void SaveRecent()
    {
        try { _db.SetSetting(SettingRecentKey, JsonSerializer.Serialize(_recent)); } catch { }
    }

    private void RecordRecent(GlyphItem item)
    {
        _recent.RemoveAll(r => r.Text == item.Text);
        _recent.Insert(0, item);
        if (_recent.Count > MaxRecent)
            _recent.RemoveRange(MaxRecent, _recent.Count - MaxRecent);
        SaveRecent();
    }

    private void PopulateFontPicker()
    {
        var preferred = new[]
        {
            "Segoe UI",
            "Segoe UI Symbol",
            "Cascadia Mono",
            "Consolas",
            "Cambria Math",
            "Segoe UI Emoji",
            "Yu Gothic UI",
            "Arial",
        };

        var installed = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var ordered = new List<string>();
        foreach (var p in preferred)
        {
            if (installed.Contains(p))
                ordered.Add(p);
        }
        foreach (var f in installed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            if (!ordered.Contains(f, StringComparer.OrdinalIgnoreCase))
                ordered.Add(f);
        }

        ComboFont.ItemsSource = ordered;
        ComboFont.SelectedIndex = 0;
        if (ordered.Count > 0)
            _previewFont = new FontFamily($"{ordered[0]}, Segoe UI Symbol, Segoe UI");
    }

    private void PopulateUnicodeBlocks()
    {
        ComboUnicodeBlock.ItemsSource = GlyphCatalog.UnicodeBlocks;
        ComboUnicodeBlock.SelectedIndex = 14; // Box Drawing / interesting default, or Arrows (10)
        _activeUnicodeBlock = GlyphCatalog.UnicodeBlocks[14];
    }

    private void SelectNav(string navTag)
    {
        _activeNav = navTag;

        // Highlight active sidebar button
        var accent = (Brush)Application.Current.Resources["BrushHover"];
        var accentBdr = (Brush)Application.Current.Resources["BrushAccentPrimary"];
        foreach (var child in CategoryRail.Children)
        {
            if (child is Button btn && btn.Tag is string tag)
            {
                bool active = tag.Equals(navTag, StringComparison.OrdinalIgnoreCase);
                btn.Background = active ? accent : Brushes.Transparent;
                btn.BorderBrush = active ? accentBdr : Brushes.Transparent;
                btn.BorderThickness = new Thickness(active ? 1 : 0);
            }
        }

        RebuildSubFilterBar();
        RenderCurrentItems();
    }

    private void RebuildSubFilterBar()
    {
        SubChipPanel.Children.Clear();
        UnicodeBlockPanel.Visibility = Visibility.Collapsed;
        BtnSaveCustomFav.Visibility = Visibility.Collapsed;

        bool isSearching = !string.IsNullOrWhiteSpace(TxtSearch.Text);
        if (isSearching)
        {
            SubFilterBar.Visibility = Visibility.Collapsed;
            return;
        }

        if (_activeNav == "fav")
        {
            SubFilterBar.Visibility = Visibility.Visible;
            BtnSaveCustomFav.Visibility = Visibility.Visible;
            SubChipPanel.Children.Add(new TextBlock
            {
                Text = "Your pinned characters, kaomoji, and ASCII snippets (right-click any tile to pin/unpin).",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                VerticalAlignment = VerticalAlignment.Center,
            });
            return;
        }

        if (_activeNav == "unicode")
        {
            SubFilterBar.Visibility = Visibility.Visible;
            UnicodeBlockPanel.Visibility = Visibility.Visible;
            return;
        }

        if (_activeNav == "kaomoji")
        {
            SubFilterBar.Visibility = Visibility.Visible;
            foreach (var mood in GlyphCatalog.KaomojiMoods)
            {
                var m = mood;
                var btn = new Button
                {
                    Content = m,
                    Style = (Style)Resources[m == _activeKaomojiMood ? "GlAccentBtn" : "GlBtn"],
                    Padding = new Thickness(8, 3, 8, 3),
                    FontSize = 10.5,
                    Margin = new Thickness(0, 0, 5, 4),
                };
                btn.Click += (_, _) =>
                {
                    _activeKaomojiMood = m;
                    RebuildSubFilterBar();
                    RenderCurrentItems();
                };
                SubChipPanel.Children.Add(btn);
            }
            return;
        }

        if (_activeNav == "ascii")
        {
            SubFilterBar.Visibility = Visibility.Visible;
            foreach (var grp in GlyphCatalog.AsciiGroups)
            {
                var g = grp;
                var btn = new Button
                {
                    Content = g,
                    Style = (Style)Resources[g == _activeAsciiGroup ? "GlAccentBtn" : "GlBtn"],
                    Padding = new Thickness(8, 3, 8, 3),
                    FontSize = 10.5,
                    Margin = new Thickness(0, 0, 5, 4),
                };
                btn.Click += (_, _) =>
                {
                    _activeAsciiGroup = g;
                    RebuildSubFilterBar();
                    RenderCurrentItems();
                };
                SubChipPanel.Children.Add(btn);
            }
            return;
        }

        SubFilterBar.Visibility = Visibility.Collapsed;
    }

    private void RenderCurrentItems()
    {
        IReadOnlyList<GlyphItem> items;
        var q = TxtSearch.Text.Trim();

        if (!string.IsNullOrEmpty(q))
        {
            items = GlyphCatalog.Search(q);
            TxtHeaderCount.Text = $"{items.Count} match(es) for \"{q}\"";
        }
        else if (_activeNav == "fav")
        {
            items = _favorites;
            TxtHeaderCount.Text = $"{items.Count} favorite(s)";
        }
        else if (_activeNav == "recent")
        {
            items = _recent;
            TxtHeaderCount.Text = $"{items.Count} recent item(s)";
        }
        else if (_activeNav == "kaomoji")
        {
            items = GlyphCatalog.GetKaomoji(_activeKaomojiMood);
            TxtHeaderCount.Text = $"{items.Count} kaomoji ({_activeKaomojiMood})";
        }
        else if (_activeNav == "ascii")
        {
            items = GlyphCatalog.GetAscii(_activeAsciiGroup);
            TxtHeaderCount.Text = $"{items.Count} ASCII item(s)";
        }
        else if (_activeNav == "unicode")
        {
            items = GlyphCatalog.EnumerateUnicodeBlock(_activeUnicodeBlock);
            TxtHeaderCount.Text = $"{items.Count} glyphs in {_activeUnicodeBlock.Name} ({_activeUnicodeBlock.RangeLabel})";
        }
        else if (_activeNav.StartsWith("cat:", StringComparison.Ordinal))
        {
            var cat = _activeNav[4..];
            items = GlyphCatalog.GetByCategory(cat);
            TxtHeaderCount.Text = $"{items.Count} glyphs in {cat}";
        }
        else
        {
            items = GlyphCatalog.AllCurated;
            TxtHeaderCount.Text = $"{items.Count} glyphs";
        }

        GlyphGridPanel.Children.Clear();
        TxtEmptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count == 0)
        {
            TxtEmptyHint.Text = _activeNav == "recent" && string.IsNullOrEmpty(q)
                ? "Click any character, kaomoji, or ASCII art to copy it and it will appear here."
                : "No matching glyphs found. Try a keyword like 'star', 'shrug', 'cat', 'arrow', or a hex codepoint like 'U+2726'.";
            return;
        }

        var tileStyle = (Style)Resources["GlBtn"];
        var monoFont = (FontFamily)Application.Current.Resources["FontMono"];
        var mutedBrush = (Brush)Application.Current.Resources["BrushTextMuted"];
        var accentBrush = (Brush)Application.Current.Resources["BrushAccentPrimary"];

        foreach (var item in items)
        {
            var g = item;
            var btn = new Button
            {
                Style = tileStyle,
                Margin = new Thickness(0, 0, 5, 5),
                ToolTip = $"{g.Name}  •  Click to copy, double-click to compose",
            };

            if (g.IsMultiline)
            {
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = g.Text,
                    FontFamily = monoFont,
                    FontSize = Math.Clamp(_glyphFontSize * 0.56, 10, 14),
                    HorizontalAlignment = HorizontalAlignment.Left,
                });
                stack.Children.Add(new TextBlock
                {
                    Text = g.Name,
                    FontSize = 9.5,
                    Foreground = mutedBrush,
                    Margin = new Thickness(0, 4, 0, 0),
                });
                btn.Content = stack;
                btn.Padding = new Thickness(10, 7, 10, 6);
                btn.MinWidth = 150;
            }
            else if (g.IsWide)
            {
                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                stack.Children.Add(new TextBlock
                {
                    Text = g.Text,
                    FontFamily = g.Category == "ASCII" ? monoFont : _previewFont,
                    FontSize = Math.Clamp(_glyphFontSize * 0.68, 12, 18),
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
                stack.Children.Add(new TextBlock
                {
                    Text = g.Name,
                    FontSize = 9.5,
                    Foreground = mutedBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0),
                });
                btn.Content = stack;
                btn.Padding = new Thickness(10, 6, 10, 5);
                btn.MinWidth = 122;
            }
            else
            {
                double tileSize = Math.Clamp(_glyphFontSize * 2.15, 38, 76);
                btn.Width = tileSize;
                btn.Height = tileSize;
                btn.Padding = new Thickness(0);
                btn.HorizontalContentAlignment = HorizontalAlignment.Center;
                btn.Content = new TextBlock
                {
                    Text = g.Text,
                    FontFamily = _previewFont,
                    FontSize = _glyphFontSize,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }

            if (IsFavorited(g.Text))
                btn.BorderBrush = accentBrush;

            btn.Click += (_, _) => OnGlyphClicked(g);
            btn.MouseDoubleClick += (_, e) =>
            {
                e.Handled = true;
                AppendToCompose(g.Text);
            };
            btn.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowTileContextMenu(btn, g);
            };

            GlyphGridPanel.Children.Add(btn);
        }

        GlyphScrollViewer.ScrollToTop();
    }

    private void OnGlyphClicked(GlyphItem item)
    {
        try { Clipboard.SetText(item.Text); } catch { }
        RecordRecent(item);
        UpdateInspector(item, $"✓ Copied '{TruncatePreview(item.Text)}' to clipboard");
    }

    private void AppendToCompose(string text)
    {
        TxtCompose.Text += text;
        TxtCompose.CaretIndex = TxtCompose.Text.Length;
        TxtInspectStatus.Text = $"  •  + Added '{TruncatePreview(text)}' to Compose";
    }

    private void ShowTileContextMenu(Button anchor, GlyphItem item)
    {
        var menu = new ContextMenu();
        var miCopy = new MenuItem { Header = "📋 Copy" };
        miCopy.Click += (_, _) => OnGlyphClicked(item);
        menu.Items.Add(miCopy);

        var miComp = new MenuItem { Header = "+ Append to Compose" };
        miComp.Click += (_, _) => AppendToCompose(item.Text);
        menu.Items.Add(miComp);

        var miTerm = new MenuItem { Header = "⌨ Send to Active Terminal" };
        miTerm.Click += (_, _) => SendToTerminalRequested?.Invoke(this, item.Text);
        menu.Items.Add(miTerm);

        var miForge = new MenuItem { Header = "⚒ Insert in Forge" };
        miForge.Click += (_, _) => InsertInForgeRequested?.Invoke(this, item.Text);
        menu.Items.Add(miForge);

        menu.Items.Add(new Separator());
        bool isFav = IsFavorited(item.Text);
        var miFav = new MenuItem { Header = isFav ? "✕ Remove from Favorites" : "☆ Pin to Favorites" };
        miFav.Click += (_, _) => ToggleFavorite(item);
        menu.Items.Add(miFav);

        menu.PlacementTarget = anchor;
        menu.IsOpen = true;
    }

    private bool IsFavorited(string text) => _favorites.Any(f => f.Text == text);

    private void ToggleFavorite(GlyphItem item)
    {
        if (IsFavorited(item.Text))
        {
            _favorites.RemoveAll(f => f.Text == item.Text);
            TxtInspectStatus.Text = $"  •  Removed '{TruncatePreview(item.Text)}' from Favorites";
        }
        else
        {
            _favorites.Insert(0, item);
            TxtInspectStatus.Text = $"  •  ☆ Pinned '{TruncatePreview(item.Text)}' to Favorites";
        }
        SaveFavorites();
        UpdateInspector(_inspected, copiedNote: null);
        if (_activeNav == "fav")
            RenderCurrentItems();
    }

    private void UpdateInspector(GlyphItem item, string? copiedNote)
    {
        _inspected = item;
        var meta = GlyphCatalog.Inspect(item.Text, item.Name);

        TxtInspectGlyph.Text = item.IsMultiline ? item.Text.Split('\n')[0] : item.Text;
        TxtInspectGlyph.FontFamily = item.Category == "ASCII"
            ? (FontFamily)Application.Current.Resources["FontMono"]
            : _previewFont;
        TxtInspectGlyph.FontSize = item.IsWide ? 14 : 22;

        TxtInspectName.Text = meta.Name;
        if (copiedNote is not null)
            TxtInspectStatus.Text = $"  •  {copiedNote}";

        ChipCodePoint.Content = meta.CodePointLabel;
        ChipCodePoint.Tag = meta.CodePointLabel;
        ChipHtml.Content = meta.HtmlEntity;
        ChipHtml.Tag = meta.HtmlEntity;
        ChipCodeEsc.Content = meta.CodeEscape;
        ChipCodeEsc.Tag = meta.CodeEscape;
        ChipCss.Content = meta.CssEscape;
        ChipCss.Tag = meta.CssEscape;
        ChipUtf8.Content = $"UTF-8: {meta.Utf8Hex}";
        ChipUtf8.Tag = meta.Utf8Hex;

        bool fav = IsFavorited(item.Text);
        BtnToggleFav.Content = fav ? "★ Favorited" : "☆ Favorite";
        BtnToggleFav.Style = (Style)Resources[fav ? "GlAccentBtn" : "GlBtn"];
    }

    private static string TruncatePreview(string s)
    {
        var single = s.Replace("\r", "").Replace("\n", " ↵ ");
        return single.Length <= 22 ? single : single[..22] + "…";
    }

    // ------------------------------------------------------------------
    // EVENT HANDLERS
    // ------------------------------------------------------------------
    private void NavCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            if (!string.IsNullOrEmpty(TxtSearch.Text))
                TxtSearch.Text = "";
            SelectNav(tag);
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents) return;
        bool hasText = !string.IsNullOrEmpty(TxtSearch.Text);
        TxtSearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        BtnClearSearch.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        RebuildSubFilterBar();
        RenderCurrentItems();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        TxtSearch.Text = "";
        TxtSearch.Focus();
    }

    private void ComboFont_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || ComboFont.SelectedItem is not string fontName) return;
        _previewFont = new FontFamily($"{fontName}, Segoe UI Symbol, Segoe UI");
        RenderCurrentItems();
        UpdateInspector(_inspected, copiedNote: null);
    }

    private void SliderSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressEvents) return;
        _glyphFontSize = SliderSize.Value;
        TxtSizeLabel.Text = $"{_glyphFontSize:0}pt";
        RenderCurrentItems();
    }

    private void ComboUnicodeBlock_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || ComboUnicodeBlock.SelectedItem is not UnicodeBlockInfo blk) return;
        _activeUnicodeBlock = blk;
        RenderCurrentItems();
    }

    private void GlyphScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            double next = Math.Clamp(SliderSize.Value + (e.Delta > 0 ? 2 : -2), SliderSize.Minimum, SliderSize.Maximum);
            SliderSize.Value = next;
        }
    }

    private void InspectorChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string val } && !string.IsNullOrEmpty(val))
        {
            try { Clipboard.SetText(val); } catch { }
            TxtInspectStatus.Text = $"  •  ✓ Copied '{val}'";
        }
    }

    private void BtnToggleFav_Click(object sender, RoutedEventArgs e) => ToggleFavorite(_inspected);

    private void BtnAppendInspected_Click(object sender, RoutedEventArgs e) => AppendToCompose(_inspected.Text);

    private void BtnCopyInspected_Click(object sender, RoutedEventArgs e) => OnGlyphClicked(_inspected);

    private void BtnSaveCustomFav_Click(object sender, RoutedEventArgs e)
    {
        var text = TxtCompose.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            TxtInspectStatus.Text = "  •  Type or compose something in the Compose box first";
            return;
        }
        var custom = new GlyphItem(
            Text: text,
            Name: "Custom Favorite",
            Category: "Favorites",
            SubGroup: "Custom",
            Keywords: "custom favorite",
            IsWide: text.Length > 2,
            IsMultiline: text.Contains('\n'));
        if (!IsFavorited(text))
        {
            _favorites.Insert(0, custom);
            SaveFavorites();
            RenderCurrentItems();
            TxtInspectStatus.Text = $"  •  ☆ Saved '{TruncatePreview(text)}' to Favorites";
        }
    }

    private void BtnApplyTextStyle_Click(object sender, RoutedEventArgs e)
    {
        var styleId = (ComboTextStyle.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "none";
        if (styleId == "none" || string.IsNullOrEmpty(TxtCompose.Text)) return;
        TxtCompose.Text = GlyphCatalog.TransformText(TxtCompose.Text, styleId);
        TxtCompose.CaretIndex = TxtCompose.Text.Length;
        TxtInspectStatus.Text = $"  •  Styled Compose text ({styleId})";
    }

    private void BtnComposeCopy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtCompose.Text)) return;
        try { Clipboard.SetText(TxtCompose.Text); } catch { }
        TxtInspectStatus.Text = $"  •  ✓ Copied Compose ({TxtCompose.Text.Length} chars)";
    }

    private void BtnComposeTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtCompose.Text)) return;
        SendToTerminalRequested?.Invoke(this, TxtCompose.Text);
    }

    private void BtnComposeForge_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtCompose.Text)) return;
        InsertInForgeRequested?.Invoke(this, TxtCompose.Text);
    }

    private void BtnComposeClear_Click(object sender, RoutedEventArgs e)
    {
        TxtCompose.Text = "";
        TxtCompose.Focus();
    }
}
