using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

public sealed class ClipboardVaultItemVm
{
    public ClipboardEntry Entry { get; }
    public string Label => Entry.Label;
    public Visibility PinVisibility => Entry.IsPinned ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LabelVisibility => string.IsNullOrWhiteSpace(Entry.Label) ? Visibility.Collapsed : Visibility.Visible;
    public string SourceBadge => string.IsNullOrWhiteSpace(Entry.SourceApp) ? "clipboard" : Entry.SourceApp;
    public string RelativeTime { get; }
    public string PreviewText { get; }

    public ClipboardVaultItemVm(ClipboardEntry entry)
    {
        Entry = entry;
        RelativeTime = FormatRelativeTime(entry.CreatedUtc);

        var compact = entry.Text.Replace("\r\n", " ↵ ").Replace("\n", " ↵ ").Replace("\t", " ").Trim();
        PreviewText = compact.Length > 150 ? compact[..150] + "…" : compact;
    }

    private static string FormatRelativeTime(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalSeconds < 45) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return utc.ToLocalTime().ToString("MMM d");
    }
}

public partial class ClipboardVaultWindow : Window
{
    private readonly ClipboardHistoryService _service;
    private readonly Action<string> _pasteToTerminal;
    private readonly Action<string> _insertInForge;

    private bool _pinnedOnly;
    private bool _composingNew;

    public ClipboardVaultWindow(
        ClipboardHistoryService service,
        Action<string> pasteToTerminal,
        Action<string> insertInForge)
    {
        InitializeComponent();
        _service = service;
        _pasteToTerminal = pasteToTerminal;
        _insertInForge = insertInForge;

        _service.HistoryChanged += (_, _) =>
        {
            if (IsVisible)
                Dispatcher.BeginInvoke(RefreshList);
        };
        _service.PauseStateChanged += (_, _) => Dispatcher.BeginInvoke(UpdatePauseButton);
        UpdatePauseButton();
    }

    public void Summon()
    {
        _composingNew = false;
        NewSnippetPane.Visibility = Visibility.Collapsed;
        InspectorPane.Visibility = Visibility.Visible;

        SearchBox.Text = string.Empty;
        UpdatePauseButton();
        RefreshList();

        Show();
        var monitors = MonitorService.GetMonitors();
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
        if (primary is not null)
        {
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            MonitorService.CenterWindowOnMonitor(hwnd, primary, (int)Width, (int)Height);
            MonitorService.BringToFront(hwnd);
        }

        Activate();
        SearchBox.Focus();
    }

    private void RefreshList()
    {
        long? prevId = (ClipsList.SelectedItem as ClipboardVaultItemVm)?.Entry.Id;

        var all = _service.Query(limit: 200);
        int pinnedCount = all.Count(x => x.IsPinned);
        TxtStatsBadge.Text = $"{all.Count} clips • {pinnedCount} pinned";

        var query = SearchBox.Text?.Trim() ?? "";
        var filtered = _service.Query(query, _pinnedOnly, limit: 150);

        // If query is non-empty, rank fuzzy matches nicely (pinned still gently favored)
        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered
                .Select(e =>
                {
                    var score = FuzzyMatcher.Score(query, e.Label, e.Text.Length > 400 ? e.Text[..400] : e.Text);
                    if (score <= 0) score = 10; // SQLite LIKE matched deeper in text
                    if (e.IsPinned) score += 25;
                    return (Entry: e, Score: score);
                })
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Entry.CreatedUtc)
                .Select(x => x.Entry)
                .ToList();
        }

        var vms = filtered.Select(e => new ClipboardVaultItemVm(e)).ToList();
        ClipsList.ItemsSource = vms;
        TxtEmptyList.Visibility = vms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (vms.Count == 0)
        {
            RenderSelected(null);
            return;
        }

        var toSelect = prevId.HasValue ? vms.FirstOrDefault(v => v.Entry.Id == prevId.Value) : null;
        ClipsList.SelectedItem = toSelect ?? vms[0];
        RenderSelected((ClipsList.SelectedItem as ClipboardVaultItemVm)?.Entry);
    }

    private void RenderSelected(ClipboardEntry? entry)
    {
        bool has = entry is not null;
        BtnCopy.IsEnabled = has;
        BtnPasteTerminal.IsEnabled = has;
        BtnInsertForge.IsEnabled = has;
        BtnPinToggle.IsEnabled = has;
        BtnDelete.IsEnabled = has;

        if (entry is null)
        {
            TxtLabelEdit.Text = "";
            TxtFullPreview.Text = "";
            TxtDetailMeta.Text = "No clip selected";
            BtnPinToggle.Content = "☆ Pin Snippet";
            return;
        }

        TxtLabelEdit.Text = entry.Label;
        TxtFullPreview.Text = entry.Text;
        int lineCount = entry.Text.Count(c => c == '\n') + 1;
        TxtDetailMeta.Text = $"{entry.Text.Length:N0} chars • {lineCount} {(lineCount == 1 ? "line" : "lines")}";
        BtnPinToggle.Content = entry.IsPinned ? "★ Unpin" : "☆ Pin Snippet";
    }

    private void UpdatePauseButton()
    {
        if (_service.IsPaused)
        {
            BtnPauseToggle.Content = "⏸ Paused";
            BtnPauseToggle.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushWarmAlert"];
        }
        else
        {
            BtnPauseToggle.Content = "● Recording";
            BtnPauseToggle.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushSuccess"];
        }
    }

    private void UpdateFilterButtons()
    {
        var accent = (Style)Resources["VaultAccentBtn"];
        var normal = (Style)Resources["VaultBtn"];
        BtnFilterAll.Style = _pinnedOnly ? normal : accent;
        BtnFilterPinned.Style = _pinnedOnly ? accent : normal;
    }

    private ClipboardEntry? SelectedEntry => (ClipsList.SelectedItem as ClipboardVaultItemVm)?.Entry;

    private void CopySelectedAndClose()
    {
        var entry = SelectedEntry;
        if (entry is null) return;
        _service.CopyEntryToClipboard(entry);
        Hide();
    }

    private void PasteSelectedToTerminalAndClose()
    {
        var entry = SelectedEntry;
        if (entry is null) return;
        _service.CopyEntryToClipboard(entry);
        Hide();
        _pasteToTerminal(entry.Text);
    }

    private void InsertSelectedInForgeAndClose()
    {
        var entry = SelectedEntry;
        if (entry is null) return;
        _service.CopyEntryToClipboard(entry);
        Hide();
        _insertInForge(entry.Text);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_composingNew)
            {
                CloseNewSnippetComposer();
            }
            else
            {
                Hide();
            }
            e.Handled = true;
            return;
        }

        if (_composingNew) return;

        bool editingLabel = TxtLabelEdit.IsKeyboardFocusWithin;
        if (editingLabel && e.Key == Key.Enter)
        {
            SaveLabel();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Down && !TxtFullPreview.IsKeyboardFocusWithin)
        {
            if (ClipsList.Items.Count > 0)
            {
                ClipsList.SelectedIndex = (ClipsList.SelectedIndex + 1) % ClipsList.Items.Count;
                ClipsList.ScrollIntoView(ClipsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up && !TxtFullPreview.IsKeyboardFocusWithin)
        {
            if (ClipsList.Items.Count > 0)
            {
                ClipsList.SelectedIndex = ClipsList.SelectedIndex <= 0
                    ? ClipsList.Items.Count - 1
                    : ClipsList.SelectedIndex - 1;
                ClipsList.ScrollIntoView(ClipsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !editingLabel)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                PasteSelectedToTerminalAndClose();
            else
                CopySelectedAndClose();
            e.Handled = true;
        }
        else if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (SelectedEntry is { } entry)
                _service.TogglePin(entry);
            e.Handled = true;
        }
    }

    private void SaveLabel()
    {
        if (SelectedEntry is not { } entry) return;
        _service.UpdateLabel(entry.Id, TxtLabelEdit.Text);
        TxtFeedback.Text = "☆ Tag saved!";
    }

    private void CloseNewSnippetComposer()
    {
        _composingNew = false;
        NewSnippetPane.Visibility = Visibility.Collapsed;
        InspectorPane.Visibility = Visibility.Visible;
        SearchBox.Focus();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshList();
    private void ClipsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RenderSelected(SelectedEntry);
    private void ClipsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => CopySelectedAndClose();

    private void BtnFilterAll_Click(object sender, RoutedEventArgs e) { _pinnedOnly = false; UpdateFilterButtons(); RefreshList(); }
    private void BtnFilterPinned_Click(object sender, RoutedEventArgs e) { _pinnedOnly = true; UpdateFilterButtons(); RefreshList(); }
    private void BtnPauseToggle_Click(object sender, RoutedEventArgs e) { _service.TogglePaused(); UpdatePauseButton(); }
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

    private void BtnCopy_Click(object sender, RoutedEventArgs e) => CopySelectedAndClose();
    private void BtnPasteTerminal_Click(object sender, RoutedEventArgs e) => PasteSelectedToTerminalAndClose();
    private void BtnInsertForge_Click(object sender, RoutedEventArgs e) => InsertSelectedInForgeAndClose();
    private void BtnSaveLabel_Click(object sender, RoutedEventArgs e) => SaveLabel();

    private void BtnPinToggle_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedEntry is { } entry)
            _service.TogglePin(entry);
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedEntry is { } entry)
            _service.Delete(entry.Id);
    }

    private void BtnClearUnpinned_Click(object sender, RoutedEventArgs e)
    {
        int removed = _service.ClearUnpinned();
        TxtFeedback.Text = removed > 0
            ? $"Cleared {removed} unpinned clip(s). Pinned Cosmic Snippets preserved."
            : "No unpinned clips to clear.";
    }

    private void BtnNewSnippet_Click(object sender, RoutedEventArgs e)
    {
        _composingNew = true;
        TxtNewSnippetLabel.Text = "";
        TxtNewSnippetBody.Text = "";
        InspectorPane.Visibility = Visibility.Collapsed;
        NewSnippetPane.Visibility = Visibility.Visible;
        TxtNewSnippetLabel.Focus();
    }

    private void BtnCancelNewSnippet_Click(object sender, RoutedEventArgs e) => CloseNewSnippetComposer();

    private void BtnSaveNewSnippet_Click(object sender, RoutedEventArgs e)
    {
        var body = TxtNewSnippetBody.Text;
        if (string.IsNullOrWhiteSpace(body))
        {
            TxtFeedback.Text = "Snippet text cannot be empty.";
            return;
        }
        var label = TxtNewSnippetLabel.Text.Trim();
        _service.AddSnippet(label, body);
        TxtFeedback.Text = string.IsNullOrWhiteSpace(label) ? "☆ Pinned snippet saved!" : $"☆ Pinned snippet '{label}' saved!";
        CloseNewSnippetComposer();
        RefreshList();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible && !_composingNew)
            Hide();
    }
}
