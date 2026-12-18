using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Mothership.Core;

namespace Mothership.Snooper;

public partial class StellarSnooperView : UserControl, IDisposable
{
    private readonly List<DriveSummary> _drives;
    private CancellationTokenSource? _activeCts;
    private string _activeMode = "storage"; // storage | search | mapper
    private string _storageSub = "files";   // files | folders | ext
    private bool _ready;
    private bool _disposed;

    private StorageScanResult? _lastStorage;
    private SearchScanResult? _lastSearch;
    private DirectoryTreeResult? _lastTree;

    public event EventHandler<string>? OpenDirectoryInExplorerRequested;

    public StellarSnooperView()
    {
        InitializeComponent();
        _drives = SnooperEngine.GetReadyDrives();
        ComboDrive.ItemsSource = _drives.Select(d => d.DisplayLabel).ToList();
        if (_drives.Count > 0)
            ComboDrive.SelectedIndex = 0;

        TxtTarget.Text = MothershipPaths.Root;
        RefreshDriveGauge(MothershipPaths.Root);
        _ready = true;
    }

    public void OpenAndSnoopFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        TxtTarget.Text = folderPath;
        RefreshDriveGauge(folderPath);
        SwitchMode("storage");
        _ = RunStorageScanAsync();
    }

    public void OpenAndMapFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        TxtTarget.Text = folderPath;
        RefreshDriveGauge(folderPath);
        SwitchMode("mapper");
        _ = RunDirectoryMapAsync();
    }

    private void RefreshDriveGauge(string path)
    {
        var summary = SnooperEngine.TryGetDriveForPath(path);
        if (summary is null)
        {
            TxtDriveSummary.Text = "--";
            DriveUsageFill.Width = 0;
            return;
        }

        DriveUsageFill.Width = Math.Clamp(summary.UsedPercent / 100.0 * 54.0, 2, 54);
        TxtDriveSummary.Text = $"{summary.UsedPercent:0.0}% • {SnooperEngine.FormatBytes(summary.FreeBytes)} free";
    }

    private void SwitchMode(string mode)
    {
        _activeMode = mode;
        var accent = (Style)Resources["SnpAccentBtn"];
        var normal = (Style)Resources["SnpBtn"];

        BtnModeStorage.Style = mode == "storage" ? accent : normal;
        BtnModeSearch.Style = mode == "search" ? accent : normal;
        BtnModeMapper.Style = mode == "mapper" ? accent : normal;

        PaneStorage.Visibility = mode == "storage" ? Visibility.Visible : Visibility.Collapsed;
        PaneSearch.Visibility = mode == "search" ? Visibility.Visible : Visibility.Collapsed;
        PaneMapper.Visibility = mode == "mapper" ? Visibility.Visible : Visibility.Collapsed;

        BtnRunAction.Content = mode switch
        {
            "search" => "▶ Search Files",
            "mapper" => "▶ Map Tree",
            _ => "▶ Scan Storage",
        };
    }

    private void SwitchStorageSub(string sub)
    {
        _storageSub = sub;
        var accent = (Style)Resources["SnpAccentBtn"];
        var normal = (Style)Resources["SnpBtn"];

        BtnSubFiles.Style = sub == "files" ? accent : normal;
        BtnSubFolders.Style = sub == "folders" ? accent : normal;
        BtnSubExt.Style = sub == "ext" ? accent : normal;

        ListTopFiles.Visibility = sub == "files" ? Visibility.Visible : Visibility.Collapsed;
        ListTopFolders.Visibility = sub == "folders" ? Visibility.Visible : Visibility.Collapsed;
        ListExtensions.Visibility = sub == "ext" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        BtnRunAction.IsEnabled = !busy;
        BtnStopAction.IsEnabled = busy;
    }

    private void CancelActive()
    {
        try { _activeCts?.Cancel(); } catch { }
    }

    private string? ValidateTarget()
    {
        var path = TxtTarget.Text.Trim();
        if (path.Length == 1 && char.IsLetter(path[0]))
            path = $"{char.ToUpperInvariant(path[0])}:\\";
        else if (path.Length == 2 && char.IsLetter(path[0]) && path[1] == ':')
            path = $"{char.ToUpperInvariant(path[0])}:\\";

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            TxtTelemetry.Text = $"! Target folder not found: '{path}'";
            return null;
        }
        TxtTarget.Text = path;
        RefreshDriveGauge(path);
        return path;
    }

    // ------------------------------------------------------------------
    // ASYNC OPERATIONS
    // ------------------------------------------------------------------
    private async Task RunStorageScanAsync()
    {
        var target = ValidateTarget();
        if (target is null) return;

        CancelActive();
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        int limit = int.TryParse(GetComboText(ComboTopLimit, "50"), out var n) ? n : 50;
        bool includeHidden = ChkIncludeHidden.IsChecked == true;

        SetBusy(true);
        TxtTelemetry.Text = $"☆ Scanning {target}...";

        var prog = new Progress<StorageScanProgress>(p =>
        {
            TxtTelemetry.Text = $"☆ {p.FilesScanned:N0} files ({SnooperEngine.FormatBytes(p.TotalBytes)}) • {p.FilesPerSecond:0} files/s • {p.ElapsedSeconds:0.0}s • {p.CurrentDirectory}";
        });

        try
        {
            var res = await SnooperEngine.ScanStorageAsync(target, limit, Math.Min(limit, 50), includeHidden, prog, ct);
            if (_disposed) return;

            _lastStorage = res;
            ListTopFiles.ItemsSource = res.TopFiles;
            ListTopFolders.ItemsSource = res.TopFolders;
            ListExtensions.ItemsSource = res.ExtensionBreakdown;

            var statusTag = res.WasCancelled ? "Cancelled" : "Complete";
            double rate = res.TotalFiles / Math.Max(0.001, res.DurationSeconds);
            TxtTelemetry.Text = $"✓ {statusTag}: {res.TotalFiles:N0} files in {res.TotalFolders:N0} folders • {SnooperEngine.FormatBytes(res.TotalBytes)} • {res.DurationSeconds:0.00}s ({rate:0} files/s)";
        }
        catch (Exception ex)
        {
            TxtTelemetry.Text = $"! Scan failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunSearchAsync()
    {
        var target = ValidateTarget();
        if (target is null) return;

        CancelActive();
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        var query = TxtSearchQuery.Text.Trim();
        var ext = ComboSearchExt.Text.Trim();
        var limitText = GetComboText(ComboSearchLimit, "100");
        int? limit = limitText.Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? null
            : (int.TryParse(limitText, out var parsed) ? parsed : 100);

        SetBusy(true);
        TxtTelemetry.Text = $"🔍 Searching '{(string.IsNullOrEmpty(query) ? "*" : query)}' in {target}...";

        var prog = new Progress<SearchScanProgress>(p =>
        {
            TxtTelemetry.Text = $"🔍 Checked {p.FilesChecked:N0} files ({p.MatchesFound:N0} hits) • {p.ElapsedSeconds:0.0}s • {p.CurrentDirectory}";
        });

        try
        {
            var res = await SnooperEngine.SearchFilesAsync(target, query, ext, limit, prog, ct);
            if (_disposed) return;

            _lastSearch = res;
            ListSearchResults.ItemsSource = res.Results;

            var tag = res.WasCancelled ? "Cancelled" : "Found";
            TxtTelemetry.Text = $"✓ {tag} {res.TotalMatches:N0} match(es) (showing {res.Results.Count}) across {res.TotalFilesChecked:N0} files in {res.DurationSeconds:0.00}s";
        }
        catch (Exception ex)
        {
            TxtTelemetry.Text = $"! Search failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunDirectoryMapAsync()
    {
        var target = ValidateTarget();
        if (target is null) return;

        CancelActive();
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        var depthStr = GetComboText(ComboMapDepth, "3");
        int? maxDepth = depthStr.Equals("Full", StringComparison.OrdinalIgnoreCase)
            ? null
            : (int.TryParse(depthStr, out var d) ? d : 3);
        bool ignoreHidden = ChkMapIgnoreHidden.IsChecked == true;
        bool foldersOnly = ChkMapFoldersOnly.IsChecked == true;

        SetBusy(true);
        TxtTelemetry.Text = $"🗺 Mapping directory tree for {target}...";

        var prog = new Progress<(int Dirs, int Files)>(p =>
        {
            TxtTelemetry.Text = $"🗺 Mapped {p.Dirs:N0} folders, {p.Files:N0} files...";
        });

        try
        {
            var res = await SnooperEngine.MapDirectoryAsync(target, maxDepth, ignoreHidden, foldersOnly, prog, ct);
            if (_disposed) return;

            _lastTree = res;
            TxtTreeOutput.Text = res.TreeText;
            var tag = res.WasCancelled ? "Cancelled" : "Mapped";
            TxtTelemetry.Text = $"✓ {tag} {res.DirectoryCount:N0} folders & {res.FileCount:N0} files in {res.DurationSeconds:0.00}s" +
                                (res.PermissionDeniedCount > 0 ? $" ({res.PermissionDeniedCount} denied)" : "");
        }
        catch (Exception ex)
        {
            TxtTelemetry.Text = $"! Map failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static string GetComboText(ComboBox cb, string fallback) =>
        (cb.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? cb.SelectedItem?.ToString() ?? fallback;

    // ------------------------------------------------------------------
    // EVENT HANDLERS
    // ------------------------------------------------------------------
    private void ComboDrive_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || ComboDrive.SelectedIndex < 0 || ComboDrive.SelectedIndex >= _drives.Count) return;
        var d = _drives[ComboDrive.SelectedIndex];
        TxtTarget.Text = d.RootPath;
        RefreshDriveGauge(d.RootPath);
    }

    private void TxtTarget_LostFocus(object sender, RoutedEventArgs e) => RefreshDriveGauge(TxtTarget.Text.Trim());

    private void BtnBrowseTarget_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Choose Folder to Snoop",
            InitialDirectory = Directory.Exists(TxtTarget.Text) ? TxtTarget.Text : MothershipPaths.Root,
        };
        if (dlg.ShowDialog() == true)
        {
            TxtTarget.Text = dlg.FolderName;
            RefreshDriveGauge(dlg.FolderName);
        }
    }

    private void BtnModeStorage_Click(object sender, RoutedEventArgs e) => SwitchMode("storage");
    private void BtnModeSearch_Click(object sender, RoutedEventArgs e) => SwitchMode("search");
    private void BtnModeMapper_Click(object sender, RoutedEventArgs e) => SwitchMode("mapper");

    private void BtnSubFiles_Click(object sender, RoutedEventArgs e) => SwitchStorageSub("files");
    private void BtnSubFolders_Click(object sender, RoutedEventArgs e) => SwitchStorageSub("folders");
    private void BtnSubExt_Click(object sender, RoutedEventArgs e) => SwitchStorageSub("ext");

    private void BtnRunAction_Click(object sender, RoutedEventArgs e)
    {
        switch (_activeMode)
        {
            case "search": _ = RunSearchAsync(); break;
            case "mapper": _ = RunDirectoryMapAsync(); break;
            default: _ = RunStorageScanAsync(); break;
        }
    }

    private void BtnStopAction_Click(object sender, RoutedEventArgs e) => CancelActive();

    private void TxtSearchQuery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = RunSearchAsync();
        }
    }

    private void BtnCopyTree_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtTreeOutput.Text)) return;
        try
        {
            Clipboard.SetText(TxtTreeOutput.Text);
            TxtTelemetry.Text = "✓ ASCII directory tree copied to clipboard!";
        }
        catch { }
    }

    private void BtnExportReport_Click(object sender, RoutedEventArgs e)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        if (_activeMode == "mapper")
        {
            if (_lastTree is null) { TxtTelemetry.Text = "! Map a directory first before exporting."; return; }
            var dlg = new SaveFileDialog
            {
                Title = "Export Directory Tree Map",
                FileName = $"directory_map_{stamp}.txt",
                Filter = "Text Document (*.txt)|*.txt|All Files (*.*)|*.*",
            };
            if (dlg.ShowDialog() == true)
            {
                SnooperEngine.ExportTreeReport(_lastTree, dlg.FileName);
                TxtTelemetry.Text = $"✓ Exported tree -> {Path.GetFileName(dlg.FileName)}";
            }
            return;
        }

        if (_activeMode == "search")
        {
            if (_lastSearch is null) { TxtTelemetry.Text = "! Run a file search first before exporting."; return; }
            var dlg = new SaveFileDialog
            {
                Title = "Export Search Results",
                FileName = $"snooper_search_{stamp}.json",
                Filter = "JSON (*.json)|*.json|CSV (*.csv)|*.csv|Plain Text (*.txt)|*.txt",
            };
            if (dlg.ShowDialog() == true)
            {
                SnooperEngine.ExportSearchResults(_lastSearch, dlg.FileName);
                TxtTelemetry.Text = $"✓ Exported search -> {Path.GetFileName(dlg.FileName)}";
            }
            return;
        }

        if (_lastStorage is null) { TxtTelemetry.Text = "! Run a storage scan first before exporting."; return; }
        var sdlg = new SaveFileDialog
        {
            Title = "Export Storage Report",
            FileName = $"snooper_storage_{stamp}.json",
            Filter = "JSON (*.json)|*.json|CSV (*.csv)|*.csv|Plain Text (*.txt)|*.txt",
        };
        if (sdlg.ShowDialog() == true)
        {
            SnooperEngine.ExportStorageReport(_lastStorage, sdlg.FileName);
            TxtTelemetry.Text = $"✓ Exported report -> {Path.GetFileName(sdlg.FileName)}";
        }
    }

    private void ListTopFiles_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListTopFiles.SelectedItem is SnooperFileEntry item && Directory.Exists(item.Directory))
            OpenDirectoryInExplorerRequested?.Invoke(this, item.Directory);
    }

    private void ListTopFolders_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListTopFolders.SelectedItem is SnooperFolderEntry item && Directory.Exists(item.FullPath))
            OpenDirectoryInExplorerRequested?.Invoke(this, item.FullPath);
    }

    private void ListSearchResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListSearchResults.SelectedItem is SnooperSearchEntry item && Directory.Exists(item.Directory))
            OpenDirectoryInExplorerRequested?.Invoke(this, item.Directory);
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelActive();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            BtnRunAction_Click(sender, e);
            e.Handled = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelActive();
        try { _activeCts?.Dispose(); } catch { }
    }
}
