using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

/// <summary>
/// Ultra-low-CPU ambient bioluminescent spore / starfield drift layer behind ClearGlass.
/// Automatically pauses when hidden, minimized, disabled, or when a fullscreen game/video
/// is detected on the primary monitor.
/// </summary>
public sealed class AmbientStarfieldCanvas : Canvas
{
    private sealed class Mote
    {
        public required Ellipse Shape { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Phase { get; set; }
        public double BaseOpacity { get; set; }
        public int ColorSlot { get; init; } // 0=Primary, 1=Secondary, 2=WarmAlert
    }

    private const int MoteCount = 28;
    private readonly List<Mote> _motes = [];
    private readonly Random _rng = new(42);
    private readonly DispatcherTimer _timer;
    private int _tickCounter;
    private bool _enabled = true;
    private bool _pausedForFullscreen;
    private bool _initialized;

    public AmbientStarfieldCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Background = Brushes.Transparent;

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(55), // ~18 FPS gentle drift
        };
        _timer.Tick += OnTick;

        SizeChanged += (_, _) =>
        {
            if (!_initialized && ActualWidth > 80 && ActualHeight > 80)
                InitializeMotes();
        };
        IsVisibleChanged += (_, _) => UpdateTimerState();
    }

    public void Configure(bool enabled, ThemeDefinition theme)
    {
        _enabled = enabled;
        Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        ApplyThemeColors(theme);
        UpdateTimerState();
    }

    private void InitializeMotes()
    {
        _initialized = true;
        Children.Clear();
        _motes.Clear();

        double w = Math.Max(400, ActualWidth);
        double h = Math.Max(300, ActualHeight);

        for (int i = 0; i < MoteCount; i++)
        {
            double size = 2.0 + _rng.NextDouble() * 4.2;
            var el = new Ellipse
            {
                Width = size,
                Height = size,
                IsHitTestVisible = false,
            };

            var mote = new Mote
            {
                Shape = el,
                X = _rng.NextDouble() * w,
                Y = _rng.NextDouble() * h,
                Vx = (_rng.NextDouble() - 0.35) * 0.28,
                Vy = -(0.12 + _rng.NextDouble() * 0.32),
                Phase = _rng.NextDouble() * Math.PI * 2,
                BaseOpacity = 0.14 + _rng.NextDouble() * 0.28,
                ColorSlot = i % 3,
            };

            SetLeft(el, mote.X);
            SetTop(el, mote.Y);
            Children.Add(el);
            _motes.Add(mote);
        }

        ApplyThemeColors(null);
    }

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
        foreach (var m in _motes)
            m.Shape.Fill = brushes[m.ColorSlot];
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

    private void UpdateTimerState()
    {
        bool shouldRun = _enabled && IsVisible;
        if (shouldRun && !_timer.IsEnabled)
            _timer.Start();
        else if (!shouldRun && _timer.IsEnabled)
            _timer.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_enabled || !IsVisible)
        {
            _timer.Stop();
            return;
        }

        // Check fullscreen gaming/video status every ~3 seconds (55 * 55ms ≈ 3s)
        _tickCounter++;
        if (_tickCounter % 55 == 0)
        {
            var owner = Window.GetWindow(this);
            if (owner is null || owner.WindowState == WindowState.Minimized || !owner.IsVisible)
                return;

            var selfHwnd = new WindowInteropHelper(owner).Handle;
            _pausedForFullscreen = FullscreenDetector.IsFullscreenAppOnPrimaryMonitor(selfHwnd);
        }

        if (_pausedForFullscreen || !_initialized) return;

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 60 || h < 60) return;

        double t = _tickCounter * 0.055;
        foreach (var m in _motes)
        {
            m.X += m.Vx + Math.Sin(t * 0.6 + m.Phase) * 0.09;
            m.Y += m.Vy;

            if (m.Y < -10) { m.Y = h + 8; m.X = _rng.NextDouble() * w; }
            if (m.X < -10) m.X = w + 8;
            if (m.X > w + 10) m.X = -8;

            SetLeft(m.Shape, m.X);
            SetTop(m.Shape, m.Y);
            m.Shape.Opacity = m.BaseOpacity * (0.65 + 0.35 * Math.Sin(t * 1.1 + m.Phase));
        }
    }
}
