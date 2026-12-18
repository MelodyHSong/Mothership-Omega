using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Mothership.Telemetry;

public partial class ImpactMapView : UserControl
{
    private readonly SystemTelemetryService _telemetry;
    private readonly DispatcherTimer _timer;
    private List<AppImpactGroup> _groups = [];
    private AppImpactGroup? _selected;
    private bool _sortByCpu;

    public event EventHandler<string>? OpenFolderRequested;
    public event EventHandler<(string Title, string PsCommand)>? InspectInPowerShellRequested;

    public ImpactMapView(SystemTelemetryService telemetry)
    {
        InitializeComponent();
        _telemetry = telemetry;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) =>
        {
            await RefreshAsync();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    public async Task RefreshAsync()
    {
        if (!IsVisible) return;

        var (sys, groups) = await Task.Run(() =>
        {
            var s = _telemetry.CaptureSystemMetrics();
            var g = _telemetry.CaptureAppImpactGroups(22);
            return (s, g);
        });

        _groups = _sortByCpu
            ? groups.OrderByDescending(g => g.CpuPercent).ThenByDescending(g => g.PrivateMemoryMb).ToList()
            : groups.OrderByDescending(g => g.PrivateMemoryMb).ToList();

        TxtSystemSummary.Text = $"  •  CPU {sys.CpuPercent:0.0}%  •  RAM {sys.RamUsedGb:0.1}/{sys.RamTotalGb:0} GB ({sys.RamPercent:0}%)  •  {groups.Count} grouped apps";
        RenderTreemap();
    }

    private void RenderTreemap()
    {
        TreemapCanvas.Children.Clear();
        double w = TreemapCanvas.ActualWidth;
        double h = TreemapCanvas.ActualHeight;
        if (w < 40 || h < 40 || _groups.Count == 0)
            return;

        var weighted = _groups
            .Select(g => (Group: g, Weight: _sortByCpu ? Math.Max(0.4, g.CpuPercent) : Math.Max(8.0, g.PrivateMemoryMb)))
            .ToList();

        var rects = new List<(AppImpactGroup Group, Rect Box)>();
        LayoutRecursive(weighted, new Rect(0, 0, w, h), rects);

        var paletteKeys = new[] { "BrushAccentPrimary", "BrushAccentSecondary", "BrushSuccess", "BrushPanelElevated", "BrushHover" };

        for (int i = 0; i < rects.Count; i++)
        {
            var (group, box) = rects[i];
            if (box.Width < 18 || box.Height < 18)
                continue;

            bool isSel = _selected is not null && _selected.DisplayName == group.DisplayName;
            var accentBrush = (Brush)Application.Current.Resources[group.IsSpiking ? "BrushWarmAlert" : paletteKeys[i % 3]];
            var bgBrush = (Brush)Application.Current.Resources[isSel ? "BrushHover" : "BrushPanel"];
            var borderBrush = isSel
                ? (Brush)Application.Current.Resources["BrushAccentPrimary"]
                : (group.IsSpiking ? (Brush)Application.Current.Resources["BrushWarmAlert"] : (Brush)Application.Current.Resources["BrushBorderSubtle"]);

            var tile = new Border
            {
                Width = Math.Max(10, box.Width - 4),
                Height = Math.Max(10, box.Height - 4),
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(isSel || group.IsSpiking ? 1.6 : 1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Cursor = Cursors.Hand,
                ToolTip = $"{group.DisplayName}\nProcesses: {group.ProcessCount}  |  RAM: {group.PrivateMemoryMb:0.0} MB  |  CPU: {group.CpuPercent:0.1}%\n{group.ExecutablePath ?? group.ProcessName}",
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            // Top thin bioluminescent accent bar
            stack.Children.Add(new Border
            {
                Height = 3,
                Background = accentBrush,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 0, 0, 5),
                Opacity = group.IsSpiking ? 1.0 : 0.72,
            });

            if (box.Width >= 65 && box.Height >= 36)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = group.DisplayName,
                    FontFamily = (FontFamily)Application.Current.Resources["FontUi"],
                    FontSize = box.Width > 160 ? 12.5 : 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            if (box.Width >= 85 && box.Height >= 54)
            {
                var metricLine = group.PrivateMemoryMb >= 1024
                    ? $"{group.PrivateMemoryMb / 1024.0:0.1} GB  •  {group.CpuPercent:0.1}% CPU"
                    : $"{group.PrivateMemoryMb:0} MB  •  {group.CpuPercent:0.1}% CPU";

                stack.Children.Add(new TextBlock
                {
                    Text = metricLine,
                    FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                    FontSize = 10,
                    Foreground = group.IsSpiking
                        ? (Brush)Application.Current.Resources["BrushWarmAlert"]
                        : (Brush)Application.Current.Resources["BrushTextSecondary"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }

            if (box.Width >= 115 && box.Height >= 76 && group.ProcessCount > 1)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"{group.ProcessCount} processes grouped",
                    FontFamily = (FontFamily)Application.Current.Resources["FontUi"],
                    FontSize = 9.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    Margin = new Thickness(0, 2, 0, 0),
                });
            }

            tile.Child = stack;
            tile.MouseLeftButtonDown += (_, _) => SelectGroup(group);

            Canvas.SetLeft(tile, box.X + 2);
            Canvas.SetTop(tile, box.Y + 2);
            TreemapCanvas.Children.Add(tile);
        }
    }

    private static void LayoutRecursive(
        List<(AppImpactGroup Group, double Weight)> items,
        Rect bounds,
        List<(AppImpactGroup Group, Rect Box)> output)
    {
        if (items.Count == 0 || bounds.Width <= 1 || bounds.Height <= 1)
            return;

        if (items.Count == 1)
        {
            output.Add((items[0].Group, bounds));
            return;
        }

        double total = items.Sum(i => i.Weight);
        double half = total / 2.0;
        double acc = 0;
        int split = 1;

        for (int i = 0; i < items.Count - 1; i++)
        {
            acc += items[i].Weight;
            split = i + 1;
            if (acc >= half) break;
        }

        double ratio = total > 0 ? acc / total : 0.5;
        var leftList = items.Take(split).ToList();
        var rightList = items.Skip(split).ToList();

        if (bounds.Width >= bounds.Height)
        {
            double lw = bounds.Width * ratio;
            LayoutRecursive(leftList, new Rect(bounds.X, bounds.Y, lw, bounds.Height), output);
            LayoutRecursive(rightList, new Rect(bounds.X + lw, bounds.Y, bounds.Width - lw, bounds.Height), output);
        }
        else
        {
            double lh = bounds.Height * ratio;
            LayoutRecursive(leftList, new Rect(bounds.X, bounds.Y, bounds.Width, lh), output);
            LayoutRecursive(rightList, new Rect(bounds.X, bounds.Y + lh, bounds.Width, bounds.Height - lh), output);
        }
    }

    private void SelectGroup(AppImpactGroup group)
    {
        _selected = group;
        TxtSelectedInfo.Text = $"{group.DisplayName}  •  {group.ProcessCount} proc(s)  •  RAM: {group.PrivateMemoryMb:0.0} MB  •  CPU: {group.CpuPercent:0.1}%  •  PIDs: {string.Join(", ", group.Pids.Take(6))}";
        BtnInspectPs.IsEnabled = true;
        BtnOpenFolder.IsEnabled = !string.IsNullOrEmpty(group.ExecutablePath);
        BtnLowerPriority.IsEnabled = true;
        BtnKillTree.IsEnabled = true;
        RenderTreemap();
    }

    private void TreemapCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderTreemap();

    private async void BtnByRam_Click(object sender, RoutedEventArgs e)
    {
        _sortByCpu = false;
        BtnByRam.Style = (Style)Resources["MapAccentBtn"];
        BtnByCpu.Style = (Style)Resources["MapBtn"];
        await RefreshAsync();
    }

    private async void BtnByCpu_Click(object sender, RoutedEventArgs e)
    {
        _sortByCpu = true;
        BtnByRam.Style = (Style)Resources["MapBtn"];
        BtnByCpu.Style = (Style)Resources["MapAccentBtn"];
        await RefreshAsync();
    }

    private async void BtnRefresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void BtnInspectPs_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var pidList = string.Join(",", _selected.Pids);
        var cmd = $"Get-Process -Id {pidList} -ErrorAction SilentlyContinue | Select-Object Id, ProcessName, CPU, @{{N='PrivateMB';E={{[Math]::Round($_.PrivateMemorySize64/1MB,1)}}}} | Format-Table -AutoSize; Get-NetTCPConnection -OwningProcess {pidList} -ErrorAction SilentlyContinue | Select-Object LocalAddress, LocalPort, State, OwningProcess | Format-Table -AutoSize";
        InspectInPowerShellRequested?.Invoke(this, ($"Ω {_selected.ProcessName}", cmd));
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_selected?.ExecutablePath is null) return;
        var dir = Path.GetDirectoryName(_selected.ExecutablePath);
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            OpenFolderRequested?.Invoke(this, dir);
    }

    private void BtnLowerPriority_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        int ok = 0;
        foreach (var pid in _selected.Pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.PriorityClass = ProcessPriorityClass.BelowNormal;
                ok++;
            }
            catch { }
        }
        TxtSelectedInfo.Text = $"☆ Lowered priority to BelowNormal for {ok}/{_selected.Pids.Length} process(es) in '{_selected.DisplayName}'.";
    }

    private async void BtnKillTree_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        var ans = MessageBox.Show(
            $"Terminate all {_selected.ProcessCount} process(es) belonging to '{_selected.DisplayName}'?",
            "Møthership Ω — End Process Tree",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (ans != MessageBoxResult.Yes) return;

        foreach (var pid in _selected.Pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Kill(entireProcessTree: true);
            }
            catch { }
        }

        _selected = null;
        BtnInspectPs.IsEnabled = BtnOpenFolder.IsEnabled = BtnLowerPriority.IsEnabled = BtnKillTree.IsEnabled = false;
        await Task.Delay(350);
        await RefreshAsync();
    }
}
