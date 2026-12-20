using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Mothership.Core;

namespace Mothership.App;

/// <summary>
/// Zero-CPU bioluminescent constellation & cosmic spore backdrop behind ClearGlass.
/// Rendered once into a cached layer so AllowsTransparency="True" windows never suffer
/// background UpdateLayeredWindow repaints during scrolling in Forge, Audio Deck, or Explorer.
/// </summary>
public sealed class AmbientStarfieldCanvas : Canvas
{
    private const int MoteCount = 26;
    private readonly List<(Ellipse Shape, int ColorSlot)> _motes = [];
    private readonly Random _rng = new(42);
    private bool _enabled = true;
    private bool _initialized;

    public AmbientStarfieldCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Background = Brushes.Transparent;
        CacheMode = new BitmapCache { EnableClearType = false, RenderAtScale = 1.0 };

        SizeChanged += (_, _) =>
        {
            if (ActualWidth > 80 && ActualHeight > 80)
                RebuildMotes();
        };
    }

    public void NotifyUserInteraction()
    {
        // Static cached starfield emits 0 background repaints during interaction.
    }

    public void Configure(bool enabled, ThemeDefinition theme)
    {
        _enabled = enabled;
        Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        ApplyThemeColors(theme);
    }

    private void RebuildMotes()
    {
        if (_initialized && Math.Abs(ActualWidth - _lastW) < 40 && Math.Abs(ActualHeight - _lastH) < 40)
            return;

        _initialized = true;
        _lastW = ActualWidth;
        _lastH = ActualHeight;

        Children.Clear();
        _motes.Clear();

        var rng = new Random(42);
        double w = Math.Max(400, ActualWidth);
        double h = Math.Max(300, ActualHeight);

        for (int i = 0; i < MoteCount; i++)
        {
            double size = 2.0 + rng.NextDouble() * 4.8;
            var el = new Ellipse
            {
                Width = size,
                Height = size,
                IsHitTestVisible = false,
                Opacity = 0.14 + rng.NextDouble() * 0.28,
            };

            SetLeft(el, rng.NextDouble() * w);
            SetTop(el, rng.NextDouble() * h);
            Children.Add(el);
            _motes.Add((el, i % 3));
        }

        ApplyThemeColors(null);
    }

    private double _lastW;
    private double _lastH;

    private void ApplyThemeColors(ThemeDefinition? theme)
    {
        var c0 = theme is not null
            ? ThemeResourceManager.ParseColor(theme.Accents.Primary, "#5ED6C6")
            : ResolveResourceColor("ColorAccentPrimary", Color.FromRgb(94, 214, 198));
        var c1 = theme is not null
            ? ThemeResourceManager.ParseColor(theme.Accents.Secondary, "#A79BFF")
            : Color.FromRgb(167, 155, 255);
        var c2 = theme is not null
            ? ThemeResourceManager.ParseColor(theme.Accents.WarmAlert, "#F2B866")
            : Color.FromRgb(242, 184, 102);

        Brush[] brushes = [MakeGlowBrush(c0), MakeGlowBrush(c1), MakeGlowBrush(c2)];
        foreach (var (shape, slot) in _motes)
            shape.Fill = brushes[slot];
    }

    private static RadialGradientBrush MakeGlowBrush(Color c)
    {
        var b = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(110, c.R, c.G, c.B), 0.45));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
        b.Freeze();
        return b;
    }

    private static Color ResolveResourceColor(string key, Color fallback) =>
        Application.Current?.Resources[key] is Color c ? c : fallback;
}
