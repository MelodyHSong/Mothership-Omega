using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Mothership.Maintenance;

public sealed class LockRowVm
{
    public required string DisplayLabel { get; init; }
    public required string PidTag { get; init; }
    public required Brush RowBrush { get; init; }
}

public partial class ForceDeleteView : UserControl
{
    private readonly ObservableCollection<LockRowVm> _lockRows = [];
    private readonly ObservableCollection<string> _logs = [];
    private bool _busy;

    public event EventHandler? OpenNetworkCleanupRequested;

    public ForceDeleteView()
    {
        InitializeComponent();
        LocksListBox.ItemsSource = _lockRows;
        LogListBox.ItemsSource = _logs;
        AppendLog("Force Deleter ready. Select a folder/file or drag-and-drop to scan for locks.");
    }

    public void LoadTargetAndScan(string targetPath)
    {
        TxtTargetPath.Text = targetPath;
        TxtConfirmDelete.Text = "";
        _ = RunScanAsync();
    }

    private void AppendLog(string line)
    {
        _logs.Add($"[{DateTime.Now:HH:mm:ss}] {line}");
        while (_logs.Count > 150) _logs.RemoveAt(0);
        if (_logs.Count > 0) LogListBox.ScrollIntoView(_logs[^1]);
    }

    private void RefreshSafetyState()
    {
        var raw = TxtTargetPath.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(raw))
        {
            TxtSafetyBanner.Text = "☆ Choose a stubborn folder or file, or right-click any item in Explorer -> Force Unlock & Delete.";
            TxtSafetyBanner.Foreground = GetResBrush("BrushTextMuted");
            BtnForceDelete.IsEnabled = false;
            BtnQueueReboot.IsEnabled = false;
            return;
        }

        var (safe, msg) = ForceDeleteService.ValidateTargetPath(raw);
        if (!safe)
        {
            TxtSafetyBanner.Text = $"⚠ {msg}";
            TxtSafetyBanner.Foreground = GetResBrush("BrushDestructive");
            BtnForceDelete.IsEnabled = false;
            BtnQueueReboot.IsEnabled = false;
            return;
        }

        TxtSafetyBanner.Text = $"✓ Target verified: {msg}";
        TxtSafetyBanner.Foreground = GetResBrush("BrushSuccess");
        bool confirmed = string.Equals(TxtConfirmDelete.Text?.Trim(), "DELETE", StringComparison.Ordinal);
        BtnForceDelete.IsEnabled = !_busy && confirmed;
        BtnQueueReboot.IsEnabled = !_busy && confirmed;
    }

    private async Task RunScanAsync()
    {
        if (_busy) return;
        var (safe, resolvedOrReason) = ForceDeleteService.ValidateTargetPath(TxtTargetPath.Text);
        if (!safe)
        {
            AppendLog($"Scan skipped: {resolvedOrReason}");
            RefreshSafetyState();
            return;
        }

        _busy = true;
        BtnScanLocks.IsEnabled = false;
        TxtLockSummary.Text = "Scanning...";
        _lockRows.Clear();
        RefreshSafetyState();

        try
        {
            AppendLog($"Dry-Run Lock Scan: {resolvedOrReason}");
            var locks = await ForceDeleteService.ScanLocksAsync(resolvedOrReason);
            if (locks.Count == 0)
            {
                TxtLockSummary.Text = "0 locks found";
                _lockRows.Add(new LockRowVm
                {
                    DisplayLabel = "✓ No active file locks detected.",
                    PidTag = "READY",
                    RowBrush = GetResBrush("BrushSuccess"),
                });
                AppendLog("No active locks detected.");
            }
            else
            {
                TxtLockSummary.Text = $"{locks.Count} lock(s)";
                foreach (var lk in locks)
                {
                    var tag = lk.IsSystemCritical ? "[SYSTEM]" : "[LOCK]";
                    _lockRows.Add(new LockRowVm
                    {
                        DisplayLabel = $"{tag} {lk.ProcessName} ({lk.AppName})",
                        PidTag = $"PID {lk.ProcessId}",
                        RowBrush = GetResBrush(lk.IsSystemCritical ? "BrushWarmAlert" : "BrushDestructive"),
                    });
                    AppendLog($"  {tag} {lk.ProcessName} (PID {lk.ProcessId})");
                }
            }
        }
        finally
        {
            _busy = false;
            BtnScanLocks.IsEnabled = true;
            RefreshSafetyState();
        }
    }

    private async void BtnForceDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var target = TxtTargetPath.Text?.Trim() ?? "";
        _busy = true;
        BtnScanLocks.IsEnabled = false;
        RefreshSafetyState();

        try
        {
            var progress = new Progress<string>(AppendLog);
            var res = await ForceDeleteService.ForceDeleteAsync(
                target,
                killLockingProcesses: ChkKillLocks.IsChecked == true,
                allowRobocopyFallback: ChkRobocopyFallback.IsChecked == true,
                log: progress);

            if (res.Success)
            {
                TxtConfirmDelete.Text = "";
                _lockRows.Clear();
                TxtLockSummary.Text = "Eliminated";
            }
        }
        finally
        {
            _busy = false;
            BtnScanLocks.IsEnabled = true;
            RefreshSafetyState();
        }
    }

    private void BtnQueueReboot_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var res = ForceDeleteService.QueueDeleteOnReboot(TxtTargetPath.Text?.Trim() ?? "");
        AppendLog($"[{res.MethodUsed}] {res.Summary}");
        if (res.Success)
            TxtConfirmDelete.Text = "";
        RefreshSafetyState();
    }

    private void BtnScanLocks_Click(object sender, RoutedEventArgs e) => _ = RunScanAsync();

    private void BtnPickFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose Folder to Inspect / Force Delete" };
        if (dlg.ShowDialog() == true)
            LoadTargetAndScan(dlg.FolderName);
    }

    private void BtnPickFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Choose File to Inspect / Force Delete", Filter = "All Files|*.*" };
        if (dlg.ShowDialog() == true)
            LoadTargetAndScan(dlg.FileName);
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            LoadTargetAndScan(files[0]);
            e.Handled = true;
        }
    }

    private void TxtTargetPath_TextChanged(object sender, TextChangedEventArgs e) => RefreshSafetyState();
    private void TxtConfirmDelete_TextChanged(object sender, TextChangedEventArgs e) => RefreshSafetyState();
    private void BtnClearLog_Click(object sender, RoutedEventArgs e) => _logs.Clear();
    private void BtnOpenNetworkCleanup_Click(object sender, RoutedEventArgs e) => OpenNetworkCleanupRequested?.Invoke(this, EventArgs.Empty);

    private static Brush GetResBrush(string key) =>
        Application.Current.TryFindResource(key) as Brush ?? Brushes.White;
}
