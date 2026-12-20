using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Mothership.Translator;

public partial class UniTranslatorView : UserControl
{
    private readonly ObservableCollection<TranslationPreviewItem> _items = [];
    private readonly Stack<List<RenameRecord>> _undoStack = new();
    private CancellationTokenSource? _cts;
    private bool _busy;

    public event EventHandler<string>? OpenDirectoryInExplorerRequested;

    public UniTranslatorView()
    {
        InitializeComponent();
        PreviewList.ItemsSource = _items;
        TxtFolderPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    public void LoadFolder(string folderPath, bool autoPreview = false)
    {
        if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath))
        {
            TxtFolderPath.Text = folderPath;
            _items.Clear();
            RefreshActionButtons();
            if (autoPreview)
                _ = RunPreviewAsync();
        }
    }

    private async Task RunPreviewAsync()
    {
        if (_busy) return;
        var dir = TxtFolderPath.Text?.Trim().Trim('"') ?? "";
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            TxtFooterSummary.Text = "! Choose an existing folder first.";
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();
        BtnPreview.IsEnabled = false;
        BtnApply.IsEnabled = false;
        BtnCancel.Visibility = Visibility.Visible;
        _items.Clear();

        string scope = (ComboScope.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Folders";
        string ext = TxtExtensions.Text ?? "";
        string sourceFilter = (ComboSourceLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "all";
        string targetLang = (ComboTargetLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "en";

        TxtStatusPill.Text = "Scanning...";
        TxtFooterSummary.Text = $"Scanning '{dir}' ({scope})...";

        try
        {
            var progress = new Progress<(int Done, int Total, string CurrentName)>(p =>
            {
                TxtStatusPill.Text = $"Translating {p.Done}/{p.Total}";
                TxtFooterSummary.Text = $"[{p.Done}/{p.Total}] Inspecting {p.CurrentName}...";
            });

            bool skipAscii = ChkSkipAscii.IsChecked == true;
            var results = await UniTranslatorService.BuildPreviewAsync(
                dir, scope, ext, sourceFilter, targetLang, skipAscii, progress, _cts.Token);

            foreach (var r in results)
                _items.Add(r);

            int ready = results.Count(r => r.IsSelected);
            int unchanged = results.Count(r => r.Status == "Unchanged");
            int conflicts = results.Count(r => r.Status.StartsWith("Conflict", StringComparison.OrdinalIgnoreCase));

            TxtStatusPill.Text = $"{ready} ready";
            TxtFooterSummary.Text = results.Count == 0
                ? $"No items matched scope '{scope}' / filter '{sourceFilter}'."
                : $"Preview ready: {ready} proposed  •  {unchanged} unchanged  •  {conflicts} conflict(s)";
        }
        catch (OperationCanceledException)
        {
            TxtStatusPill.Text = "Cancelled";
            TxtFooterSummary.Text = "Dry-Run preview cancelled.";
        }
        catch (Exception ex)
        {
            TxtStatusPill.Text = "Error";
            TxtFooterSummary.Text = $"! Preview error: {ex.Message}";
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            BtnPreview.IsEnabled = true;
            BtnCancel.Visibility = Visibility.Collapsed;
            RefreshActionButtons();
        }
    }

    private void RefreshActionButtons()
    {
        BtnApply.IsEnabled = !_busy && _items.Any(i => i.IsSelected);
        BtnUndo.IsEnabled = !_busy && _undoStack.Count > 0;
    }

    private void BtnPreview_Click(object sender, RoutedEventArgs e) => _ = RunPreviewAsync();

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _items.Count == 0) return;
        var res = UniTranslatorService.ApplyRenames(_items);
        if (res.Applied.Count > 0)
            _undoStack.Push(res.Applied);

        TxtStatusPill.Text = $"Renamed {res.Renamed}";
        TxtFooterSummary.Text = $"✓ Renamed {res.Renamed}  •  Skipped {res.Skipped}  •  Conflicts {res.Conflicts}  •  Errors {res.Errors}";
        RefreshActionButtons();
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _undoStack.Count == 0) return;
        var batch = _undoStack.Pop();
        var (restored, errors) = UniTranslatorService.UndoBatch(batch);
        TxtStatusPill.Text = $"Undid {restored}";
        TxtFooterSummary.Text = $"↩ Restored {restored} original name(s)" + (errors > 0 ? $" ({errors} error(s))" : "");
        RefreshActionButtons();
    }

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items)
            if (item.Status is "Ready") item.IsSelected = true;
        RefreshActionButtons();
    }

    private void BtnSelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items)
            item.IsSelected = false;
        RefreshActionButtons();
    }

    private void BtnBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Choose Folder for UniTranslator",
            InitialDirectory = Directory.Exists(TxtFolderPath.Text) ? TxtFolderPath.Text : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if (dlg.ShowDialog() == true)
            LoadFolder(dlg.FolderName, autoPreview: false);
    }

    private void BtnOpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        var dir = TxtFolderPath.Text?.Trim().Trim('"') ?? "";
        if (Directory.Exists(dir))
            OpenDirectoryInExplorerRequested?.Invoke(this, dir);
    }

    private void ComboScope_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ExtInputPanel is null) return;
        var scope = (ComboScope.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
        ExtInputPanel.Visibility = scope.Equals("Custom Ext", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ComboSourceLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ChkSkipAscii is null) return;
        var tag = (ComboSourceLang.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "all";
        // Automatically uncheck Skip pure-ASCII when targeting Latin-script languages like Spanish/German/French
        if (tag is "spanish" or "german" or "french" or "italian" or "portuguese")
            ChkSkipAscii.IsChecked = false;
        else if (tag is "japanese" or "chinese" or "korean" or "russian")
            ChkSkipAscii.IsChecked = true;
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
            var path = files[0];
            var dir = Directory.Exists(path) ? path : (Path.GetDirectoryName(path) ?? "");
            if (Directory.Exists(dir))
                LoadFolder(dir, autoPreview: false);
            e.Handled = true;
        }
    }
}
