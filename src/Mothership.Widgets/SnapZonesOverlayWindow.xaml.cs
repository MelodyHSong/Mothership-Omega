using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Win32;

namespace Mothership.Widgets;

public partial class SnapZonesOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    private readonly DispatcherTimer _previewHideTimer;
    private string _lastSig = "";

    public SnapZonesOverlayWindow()
    {
        InitializeComponent();
        _previewHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _previewHideTimer.Tick += (_, _) =>
        {
            _previewHideTimer.Stop();
            HideOverlay();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, ex | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public void ShowZones(MonitorDescriptor mon, IReadOnlyList<SnapZoneRect> zones, int hoveredIndex, string? customHint = null)
    {
        _previewHideTimer.Stop();
        var sig = $"{mon.Index}:{zones.Count}:{hoveredIndex}:{customHint}";
        if (IsVisible && sig == _lastSig) return;
        _lastSig = sig;

        if (!IsVisible) Show();

        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        double sx = m.M11 > 0 ? m.M11 : 1.0;
        double sy = m.M22 > 0 ? m.M22 : 1.0;

        Left = mon.WorkX * sx;
        Top = mon.WorkY * sy;
        Width = mon.WorkWidth * sx;
        Height = mon.WorkHeight * sy;

        TxtHint.Text = customHint ?? "⊞ Møthership Ω Docking Zones  •  Release while holding Shift to Snap";

        var accent = Application.Current?.Resources["BrushAccentPrimary"] as SolidColorBrush ?? new SolidColorBrush(Color.FromRgb(94, 214, 198));
        var accentColor = accent.Color;
        var borderSubtle = Application.Current?.Resources["BrushBorderSubtle"] as Brush ?? Brushes.SlateGray;

        ZonesCanvas.Children.Clear();
        for (int i = 0; i < zones.Count; i++)
        {
            var z = zones[i];
            bool active = i == hoveredIndex;

            var tile = new Border
            {
                Width = Math.Max(40, z.Width * sx),
                Height = Math.Max(40, z.Height * sy),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(active
                    ? Color.FromArgb(95, accentColor.R, accentColor.G, accentColor.B)
                    : Color.FromArgb(62, 16, 24, 32)),
                BorderBrush = active ? accent : borderSubtle,
                BorderThickness = new Thickness(active ? 2.4 : 1.2),
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = z.Index.ToString(),
                FontFamily = Application.Current?.Resources["FontMono"] as FontFamily ?? new FontFamily("Cascadia Code"),
                FontSize = active ? 32 : 24,
                FontWeight = FontWeights.Bold,
                Foreground = active ? Brushes.White : accent,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            stack.Children.Add(new TextBlock
            {
                Text = z.Label,
                FontFamily = Application.Current?.Resources["FontUi"] as FontFamily ?? new FontFamily("Segoe UI Variable"),
                FontSize = 12,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Brushes.White,
                Opacity = active ? 1.0 : 0.78,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            tile.Child = stack;

            Canvas.SetLeft(tile, (z.X - mon.WorkX) * sx);
            Canvas.SetTop(tile, (z.Y - mon.WorkY) * sy);
            ZonesCanvas.Children.Add(tile);
        }
    }

    public void PreviewOnMonitor(MonitorDescriptor mon, string layoutId, int gapPx)
    {
        var zones = WindowSnapHookService.ComputeZones(mon, layoutId, gapPx);
        ShowZones(mon, zones, hoveredIndex: 0, customHint: $"⊞ Preview: {layoutId.ToUpperInvariant()} ({zones.Count} zones, {gapPx}px gap) — Hold Shift while dragging any window to snap!");
        _previewHideTimer.Stop();
        _previewHideTimer.Start();
    }

    public void HideOverlay()
    {
        _previewHideTimer.Stop();
        _lastSig = "";
        if (IsVisible) Hide();
    }
}
