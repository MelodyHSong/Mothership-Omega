using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Mothership.Translator;

public partial class UniTranslatorView : UserControl
{
    private sealed record RecentTextEntry(string Source, string Target, string SrcCode, string TgtCode, string Romanization);

    private readonly ObservableCollection<TranslationPreviewItem> _items = [];
    private readonly Stack<List<RenameRecord>> _undoStack = new();
    private readonly List<RecentTextEntry> _recentText = [];
    private readonly DispatcherTimer _autoTranslateTimer;

    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _textCts;
    private bool _busy;
    private bool _isTextMode = true;
    private bool _uiReady;
    private string _lastDetectedCode = "";

    public event EventHandler<string>? OpenDirectoryInExplorerRequested;

    public UniTranslatorView()
    {
        InitializeComponent();
        PreviewList.ItemsSource = _items;
        TxtFolderPath.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        ComboTextSource.ItemsSource = UniTranslatorService.SupportedLanguages;
        ComboTextSource.SelectedIndex = 0; // Auto-Detect

        var targetLangs = UniTranslatorService.SupportedLanguages.Where(l => l.Code != "auto").ToList();
        ComboTextTarget.ItemsSource = targetLangs;
        ComboTextTarget.SelectedIndex = 0; // English

        _autoTranslateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        _autoTranslateTimer.Tick += (_, _) =>
        {
            _autoTranslateTimer.Stop();
            _ = RunTextTranslateAsync();
        };

        _uiReady = true;
        SetMode(textMode: true);
    }

    public void SetMode(bool textMode)
    {
        _isTextMode = textMode;
        TextModeGrid.Visibility = textMode ? Visibility.Visible : Visibility.Collapsed;
        FilesModeGrid.Visibility = textMode ? Visibility.Collapsed : Visibility.Visible;
        BtnModeText.Style = (Style)Resources[textMode ? "TrAccentBtn" : "TrBtn"];
        BtnModeFiles.Style = (Style)Resources[textMode ? "TrBtn" : "TrAccentBtn"];
        TxtStatusPill.Text = textMode ? "Text Translator" : "Dry-Run Safe Mode";
    }

    public void LoadFolder(string folderPath, bool autoPreview = false)
    {
        if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath))
        {
            SetMode(textMode: false);
            TxtFolderPath.Text = folderPath;
            _items.Clear();
            RefreshActionButtons();
            if (autoPreview)
                _ = RunPreviewAsync();
        }
    }

    // ------------------------------------------------------------------
    // MODE 1: TEXT TRANSLATOR STUDIO
    // ------------------------------------------------------------------
    private void BtnModeText_Click(object sender, RoutedEventArgs e) => SetMode(textMode: true);
    private void BtnModeFiles_Click(object sender, RoutedEventArgs e) => SetMode(textMode: false);

    private void TextLang_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || !_isTextMode) return;
        if (!string.IsNullOrWhiteSpace(TxtSourceText.Text))
            _ = RunTextTranslateAsync();
    }

    private void TxtSourceText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_uiReady) return;
        var raw = TxtSourceText.Text ?? "";
        int words = string.IsNullOrWhiteSpace(raw) ? 0 : raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        TxtSourceCounts.Text = $"{raw.Length:N0} chars • {words:N0} words";

        if (string.IsNullOrWhiteSpace(raw))
        {
            _autoTranslateTimer.Stop();
            _textCts?.Cancel();
            TxtTargetText.Text = "";
            TxtDetectedBadge.Text = "";
            RomanizationBar.Visibility = Visibility.Collapsed;
            TxtTargetMeta.Text = "Type or paste text on the left to translate";
            TxtStatusPill.Text = "Text Translator";
            return;
        }

        if (ChkAutoTranslate.IsChecked == true)
        {
            _autoTranslateTimer.Stop();
            _autoTranslateTimer.Start();
        }
    }

    private void TxtSourceText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            _autoTranslateTimer.Stop();
            _ = RunTextTranslateAsync();
        }
    }

    private void BtnTranslateText_Click(object sender, RoutedEventArgs e)
    {
        _autoTranslateTimer.Stop();
        _ = RunTextTranslateAsync();
    }

    private async Task RunTextTranslateAsync()
    {
        var input = TxtSourceText.Text ?? "";
        if (string.IsNullOrWhiteSpace(input)) return;

        _textCts?.Cancel();
        _textCts?.Dispose();
        _textCts = new CancellationTokenSource();
        var ct = _textCts.Token;

        var srcCode = (ComboTextSource.SelectedItem as LanguageOption)?.Code ?? "auto";
        var tgtCode = (ComboTextTarget.SelectedItem as LanguageOption)?.Code ?? "en";

        TxtStatusPill.Text = "Translating...";
        TxtTargetMeta.Text = "Translating...";

        try
        {
            var res = await UniTranslatorService.TranslateDocumentTextAsync(input, srcCode, tgtCode, ct);
            if (ct.IsCancellationRequested) return;

            TxtTargetText.Text = res.TranslatedText;
            _lastDetectedCode = res.DetectedCode;

            TxtDetectedBadge.Text = srcCode == "auto" && !string.IsNullOrWhiteSpace(res.DetectedLabel)
                ? $"Detected: {res.DetectedLabel}"
                : "";

            if (!string.IsNullOrWhiteSpace(res.Romanization) &&
                !string.Equals(res.Romanization, res.TranslatedText, StringComparison.OrdinalIgnoreCase))
            {
                TxtRomanization.Text = res.Romanization;
                RomanizationBar.Visibility = Visibility.Visible;
            }
            else
            {
                RomanizationBar.Visibility = Visibility.Collapsed;
            }

            TxtStatusPill.Text = $"{res.DetectedCode.ToUpperInvariant()} → {tgtCode.ToUpperInvariant()}";
            TxtTargetMeta.Text = $"✓ Translated via {res.ProviderUsed} in {res.ElapsedMs:0}ms  •  {res.TranslatedText.Length:N0} chars";

            RecordRecentText(new RecentTextEntry(input, res.TranslatedText, res.DetectedCode, tgtCode, res.Romanization));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            TxtStatusPill.Text = "Error";
            TxtTargetMeta.Text = $"! Translation failed: {ex.Message}";
        }
    }

    private void RecordRecentText(RecentTextEntry entry)
    {
        if (entry.Source.Length > 2000) return;
        _recentText.RemoveAll(r => r.Source.Equals(entry.Source, StringComparison.Ordinal) && r.TgtCode == entry.TgtCode);
        _recentText.Insert(0, entry);
        if (_recentText.Count > 10) _recentText.RemoveRange(10, _recentText.Count - 10);

        RecentTextChips.Children.Clear();
        foreach (var item in _recentText)
        {
            var captured = item;
            var compact = captured.Source.Replace("\r", "").Replace("\n", " ").Trim();
            if (compact.Length > 26) compact = compact[..26] + "…";
            var btn = new Button
            {
                Content = $"{captured.SrcCode.ToUpperInvariant()}→{captured.TgtCode.ToUpperInvariant()}: {compact}",
                Style = (Style)Resources["TrBtn"],
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 10,
                Margin = new Thickness(0, 0, 5, 0),
                ToolTip = $"{captured.Source}\n→\n{captured.Target}",
            };
            btn.Click += (_, _) =>
            {
                _autoTranslateTimer.Stop();
                TxtSourceText.Text = captured.Source;
                TxtTargetText.Text = captured.Target;
                if (!string.IsNullOrWhiteSpace(captured.Romanization))
                {
                    TxtRomanization.Text = captured.Romanization;
                    RomanizationBar.Visibility = Visibility.Visible;
                }
                else
                {
                    RomanizationBar.Visibility = Visibility.Collapsed;
                }
            };
            RecentTextChips.Children.Add(btn);
        }
        RecentTextBar.Visibility = _recentText.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnSwapLanguages_Click(object sender, RoutedEventArgs e)
    {
        var curSrc = (ComboTextSource.SelectedItem as LanguageOption)?.Code ?? "auto";
        var curTgt = (ComboTextTarget.SelectedItem as LanguageOption)?.Code ?? "en";

        // If source was Auto, use the last detected language as the new target
        string nextTargetCode = curSrc == "auto"
            ? (!string.IsNullOrWhiteSpace(_lastDetectedCode) && _lastDetectedCode != "auto" ? _lastDetectedCode : "ja")
            : curSrc;

        _uiReady = false;
        SelectLanguage(ComboTextSource, curTgt);
        SelectLanguage(ComboTextTarget, nextTargetCode);
        _uiReady = true;

        if (!string.IsNullOrWhiteSpace(TxtTargetText.Text))
        {
            TxtSourceText.Text = TxtTargetText.Text;
            _ = RunTextTranslateAsync();
        }
    }

    private static void SelectLanguage(ComboBox combo, string code)
    {
        if (combo.ItemsSource is IEnumerable<LanguageOption> opts)
        {
            var match = opts.FirstOrDefault(o => o.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                        ?? opts.FirstOrDefault(o => o.Code.StartsWith(code.Split('-')[0], StringComparison.OrdinalIgnoreCase));
            if (match is not null) combo.SelectedItem = match;
        }
    }

    private void BtnPasteText_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                TxtSourceText.Text = Clipboard.GetText();
                _autoTranslateTimer.Stop();
                _ = RunTextTranslateAsync();
            }
        }
        catch { }
    }

    private void BtnClearText_Click(object sender, RoutedEventArgs e)
    {
        TxtSourceText.Text = "";
        TxtSourceText.Focus();
    }

    private void BtnLoadTextFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Load Text File into Lexicon",
            Filter = "Text & Subtitle Files (*.txt;*.md;*.srt;*.vtt;*.csv;*.json)|*.txt;*.md;*.srt;*.vtt;*.csv;*.json|All Files|*.*",
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                TxtSourceText.Text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                _autoTranslateTimer.Stop();
                _ = RunTextTranslateAsync();
            }
            catch (Exception ex)
            {
                TxtTargetMeta.Text = $"! Could not read file: {ex.Message}";
            }
        }
    }

    private void BtnCopyTranslation_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtTargetText.Text)) return;
        try
        {
            Clipboard.SetText(TxtTargetText.Text);
            TxtTargetMeta.Text = "📋 Copied translation to clipboard";
        }
        catch { }
    }

    private void BtnCopyRomanization_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtRomanization.Text)) return;
        try
        {
            Clipboard.SetText(TxtRomanization.Text);
            TxtTargetMeta.Text = "📋 Copied romanization to clipboard";
        }
        catch { }
    }

    private void BtnSaveTranslation_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(TxtTargetText.Text)) return;
        var tgtCode = (ComboTextTarget.SelectedItem as LanguageOption)?.Code ?? "en";
        var dlg = new SaveFileDialog
        {
            Title = "Save Translated Text",
            Filter = "Text File (*.txt)|*.txt|Markdown (*.md)|*.md|All Files|*.*",
            FileName = $"translation_{tgtCode}_{DateTime.Now:yyyyMMdd_HHmm}.txt",
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, TxtTargetText.Text, new UTF8Encoding(false));
            TxtTargetMeta.Text = $"💾 Saved → {Path.GetFileName(dlg.FileName)}";
        }
    }

    // ------------------------------------------------------------------
    // MODE 2: BULK FILE & FOLDER NAME TRANSLATOR
    // ------------------------------------------------------------------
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
            Title = "Choose Folder for Lexicon",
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
            if (_isTextMode && File.Exists(path))
            {
                try
                {
                    TxtSourceText.Text = File.ReadAllText(path, Encoding.UTF8);
                    _autoTranslateTimer.Stop();
                    _ = RunTextTranslateAsync();
                }
                catch { }
            }
            else
            {
                var dir = Directory.Exists(path) ? path : (Path.GetDirectoryName(path) ?? "");
                if (Directory.Exists(dir))
                    LoadFolder(dir, autoPreview: false);
            }
            e.Handled = true;
        }
    }
}
