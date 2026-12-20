using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Mothership.Core;

namespace Mothership.Notes;

public partial class StellarNotesView : UserControl, IDisposable
{
    private readonly NotesVaultService _vault;
    private readonly TalkingNotesService _speech;
    private readonly DispatcherTimer _autosaveTimer;
    private readonly DispatcherTimer _searchTimer;

    private string? _currentNotePath;
    private bool _isExternalFile;
    private bool _isDirty;
    private bool _suppressEvents;
    private bool _pinnedOnly;
    private bool _disposed;

    public event EventHandler? NotesCatalogChanged;

    public StellarNotesView(NotesVaultService vault)
    {
        InitializeComponent();
        _vault = vault;
        _speech = new TalkingNotesService();
        _speech.SpeakingStateChanged += (_, speaking) => Dispatcher.BeginInvoke(() => UpdateSpeechUi(speaking));

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _autosaveTimer.Tick += (_, _) =>
        {
            _autosaveTimer.Stop();
            SaveCurrentNote();
        };

        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            RenderCatalog();
        };

        InitVoiceSelectors();
        UpdateVaultBadge();
        RefreshCatalogAndSelectInitial();
    }

    private void InitVoiceSelectors()
    {
        ComboVoice.ItemsSource = _speech.AvailableVoices;
        if (_speech.AvailableVoices.Count > 0)
        {
            var idx = _speech.AvailableVoices.ToList().IndexOf(_speech.SelectedVoice);
            ComboVoice.SelectedIndex = idx >= 0 ? idx : 0;
        }
        else
        {
            ComboVoice.IsEnabled = false;
            TxtSpeechStatus.Text = "🔊 Ship Audio: No voices";
        }
    }

    private void UpdateVaultBadge()
    {
        var parent = Directory.GetParent(_vault.VaultDirectory)?.Name ?? "";
        var leaf = Path.GetFileName(_vault.VaultDirectory.TrimEnd('\\'));
        BtnVaultPath.Content = string.IsNullOrEmpty(parent) ? $"📁 {leaf}" : $"📁 {parent}\\{leaf}";
        BtnVaultPath.ToolTip = $"Notes Vault: {_vault.VaultDirectory}\nClick to choose a different folder";
    }

    public void RefreshCatalogAndSelectInitial()
    {
        var all = _vault.ListNotes();
        if (all.Count == 0)
            _vault.EnsureDefaultGuideNote();

        var list = _vault.ListNotes(TxtSearch.Text, _pinnedOnly);
        RenderCatalog(list);

        if (_currentNotePath is null || !File.Exists(_currentNotePath))
        {
            all = _vault.ListNotes();
            if (all.Count > 0)
                LoadNote(all[0].FullPath, isExternal: false);
            else
                CreateNewNote();
        }
    }

    public void OpenExternalNote(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        FlushPendingSave();
        _speech.Stop();

        bool inVault = Path.GetFullPath(filePath)
            .StartsWith(Path.GetFullPath(_vault.VaultDirectory), StringComparison.OrdinalIgnoreCase);
        LoadNote(filePath, isExternal: !inVault);
        RenderCatalog();
    }

    private void RenderCatalog(List<StellarNoteItem>? preloaded = null)
    {
        CatalogPanel.Children.Clear();
        var items = preloaded ?? _vault.ListNotes(TxtSearch.Text, _pinnedOnly);

        if (items.Count == 0)
        {
            CatalogPanel.Children.Add(new TextBlock
            {
                Text = _pinnedOnly
                    ? "No pinned transmissions yet.\nPress Ctrl+P to star a note."
                    : "No transmissions found.\nClick '+ New' to begin.",
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                FontSize = 11.5,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(8, 28, 8, 8),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var note in items)
        {
            var item = note;
            bool isActive = string.Equals(_currentNotePath, item.FullPath, StringComparison.OrdinalIgnoreCase);

            var card = new Border
            {
                Background = (Brush)Application.Current.Resources[isActive ? "BrushHover" : "BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources[isActive ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
            };

            var stack = new StackPanel();
            var titleRow = new DockPanel();
            if (item.IsPinned)
            {
                var star = new TextBlock
                {
                    Text = "☆ ",
                    Foreground = (Brush)Application.Current.Resources["BrushWarmAlert"],
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                };
                DockPanel.SetDock(star, Dock.Left);
                titleRow.Children.Add(star);
            }

            titleRow.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources[item.IsPinned ? "BrushWarmAlert" : "BrushTextPrimary"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(titleRow);

            stack.Children.Add(new TextBlock
            {
                Text = item.Preview,
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 3),
            });

            stack.Children.Add(new TextBlock
            {
                Text = item.FormattedDate,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            });

            card.Child = stack;
            card.MouseLeftButtonDown += (_, _) =>
            {
                FlushPendingSave();
                _speech.Stop();
                LoadNote(item.FullPath, isExternal: false);
                RenderCatalog();
            };

            CatalogPanel.Children.Add(card);
        }
    }

    private void LoadNote(string fullPath, bool isExternal)
    {
        try
        {
            _suppressEvents = true;
            var content = _vault.ReadNoteContent(fullPath);
            var (title, _) = _vault.GetTitleAndPreview(fullPath);
            bool pinned = !isExternal && _vault.IsPinned(fullPath);

            _currentNotePath = fullPath;
            _isExternalFile = isExternal;
            _isDirty = false;

            TxtTitle.Text = title;
            TxtEditor.Text = content;
            TxtPinBadge.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
            BtnPin.Content = pinned ? "★ Unpin" : "☆ Pin";
            BtnPin.IsEnabled = !isExternal;

            if (isExternal)
            {
                TxtExternalBadge.Text = $"EXTERNAL • {Path.GetFileName(fullPath)}";
                TxtExternalBadge.ToolTip = fullPath;
                TxtExternalBadge.Visibility = Visibility.Visible;
            }
            else
            {
                TxtExternalBadge.Visibility = Visibility.Collapsed;
            }

            UpdateStats();
            SetSaveStatus("● Synchronized to Base", "BrushSuccess");
        }
        catch (Exception ex)
        {
            SetSaveStatus($"○ Load error: {ex.Message}", "BrushDestructive");
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void CreateNewNote()
    {
        FlushPendingSave();
        _speech.Stop();

        var path = _vault.CreateNewNote();
        _pinnedOnly = false;
        UpdateTabStyles();
        LoadNote(path, isExternal: false);
        RenderCatalog();
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);

        TxtTitle.Focus();
        TxtTitle.SelectAll();
    }

    private void SaveCurrentNote()
    {
        if (string.IsNullOrWhiteSpace(_currentNotePath)) return;
        try
        {
            _vault.SaveNoteContent(_currentNotePath, TxtEditor.Text);
            _isDirty = false;
            SetSaveStatus($"● Saved at {DateTime.Now:HH:mm:ss}", "BrushSuccess");
            RenderCatalog();
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            SetSaveStatus($"○ Save failed: {ex.Message}", "BrushDestructive");
        }
    }

    private void FlushPendingSave()
    {
        _autosaveTimer.Stop();
        if (_isDirty)
            SaveCurrentNote();
    }

    private void ScheduleAutosave()
    {
        _isDirty = true;
        SetSaveStatus("○ Unsaved Changes", "BrushWarmAlert");
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    private void UpdateStats()
    {
        var text = TxtEditor.Text ?? "";
        int chars = text.Length;
        int words = string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        int lines = string.IsNullOrEmpty(text) ? 0 : text.Count(c => c == '\n') + 1;
        TxtStats.Text = $"Words: {words}  •  Chars: {chars}  •  Lines: {lines}";
    }

    private void SetSaveStatus(string text, string brushKey)
    {
        TxtSaveStatus.Text = text;
        if (Application.Current?.Resources[brushKey] is Brush b)
            TxtSaveStatus.Foreground = b;
    }

    private void UpdateSpeechUi(bool speaking)
    {
        BtnSpeech.Content = speaking ? "⏹ Stop Audio" : "🔊 Read Aloud";
        BtnSpeech.Foreground = (Brush)Application.Current.Resources[speaking ? "BrushDestructive" : "BrushSuccess"];
        TxtSpeechStatus.Text = speaking ? "🔊 Ship Audio: Narrating..." : "🔊 Ship Audio: Idle";
        TxtSpeechStatus.Foreground = (Brush)Application.Current.Resources[speaking ? "BrushSuccess" : "BrushTextSecondary"];
    }

    private void ToggleSpeech()
    {
        if (_speech.IsSpeaking)
        {
            _speech.Stop();
            return;
        }

        var text = !string.IsNullOrWhiteSpace(TxtEditor.SelectedText) ? TxtEditor.SelectedText : TxtEditor.Text;
        if (!_speech.StartSpeaking(text))
            TxtSpeechStatus.Text = "🔊 Nothing to narrate";
    }

    private void TogglePin()
    {
        if (string.IsNullOrWhiteSpace(_currentNotePath) || _isExternalFile) return;
        bool nowPinned = _vault.TogglePin(_currentNotePath);
        TxtPinBadge.Visibility = nowPinned ? Visibility.Visible : Visibility.Collapsed;
        BtnPin.Content = nowPinned ? "★ Unpin" : "☆ Pin";
        RenderCatalog();
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    private void DeleteCurrentNote()
    {
        if (string.IsNullOrWhiteSpace(_currentNotePath)) return;
        var title = string.IsNullOrWhiteSpace(TxtTitle.Text) ? Path.GetFileName(_currentNotePath) : TxtTitle.Text;
        var res = MessageBox.Show(
            $"Permanently delete '{title}' from disk?",
            "Purge Stellar Transmission",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (res != MessageBoxResult.Yes) return;

        _autosaveTimer.Stop();
        _speech.Stop();
        _vault.DeleteNote(_currentNotePath);
        _currentNotePath = null;
        _isDirty = false;
        RefreshCatalogAndSelectInitial();
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateTabStyles()
    {
        var accent = (Style)Resources["NoteAccentBtn"];
        var normal = (Style)Resources["NoteBtn"];
        BtnTabAll.Style = _pinnedOnly ? normal : accent;
        BtnTabPinned.Style = _pinnedOnly ? accent : normal;
    }

    // ------------------------------------------------------------------
    // EVENT HANDLERS
    // ------------------------------------------------------------------
    private void TxtTitle_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || string.IsNullOrWhiteSpace(_currentNotePath)) return;

        // Keep line 1 (# Title) in sync with the edited title cleanly
        _suppressEvents = true;
        try
        {
            var newTitle = TxtTitle.Text.Trim();
            var content = TxtEditor.Text ?? "";
            var nlIdx = content.IndexOf('\n');
            var heading = string.IsNullOrEmpty(newTitle) ? "# Untitled" : $"# {newTitle}";

            if (nlIdx < 0)
            {
                TxtEditor.Text = heading;
            }
            else
            {
                var firstLine = content[..nlIdx].TrimEnd('\r').TrimStart();
                if (firstLine.StartsWith('#'))
                    TxtEditor.Text = heading + "\n" + content[(nlIdx + 1)..];
                else
                    TxtEditor.Text = heading + "\n\n" + content;
            }
            UpdateStats();
        }
        finally
        {
            _suppressEvents = false;
        }
        ScheduleAutosave();
    }

    private void TxtEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents) return;
        UpdateStats();
        ScheduleAutosave();
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void BtnNew_Click(object sender, RoutedEventArgs e) => CreateNewNote();
    private void BtnSave_Click(object sender, RoutedEventArgs e) => SaveCurrentNote();
    private void BtnPin_Click(object sender, RoutedEventArgs e) => TogglePin();
    private void BtnSpeech_Click(object sender, RoutedEventArgs e) => ToggleSpeech();
    private void BtnDelete_Click(object sender, RoutedEventArgs e) => DeleteCurrentNote();

    private void BtnTabAll_Click(object sender, RoutedEventArgs e)
    {
        _pinnedOnly = false;
        UpdateTabStyles();
        RenderCatalog();
    }

    private void BtnTabPinned_Click(object sender, RoutedEventArgs e)
    {
        _pinnedOnly = true;
        UpdateTabStyles();
        RenderCatalog();
    }

    private void BtnOpenExternal_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Stellar Transmission",
            Filter = "Markdown & Text (*.md;*.markdown;*.txt;*.note)|*.md;*.markdown;*.txt;*.note|All Files (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true)
            OpenExternalNote(dlg.FileName);
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentNotePath)) return;
        var dlg = new SaveFileDialog
        {
            Title = "Export Transmission",
            FileName = Path.GetFileName(_currentNotePath),
            DefaultExt = ".md",
            Filter = "Markdown (*.md)|*.md|Plain Text (*.txt)|*.txt|All Files (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                _vault.SaveNoteContent(dlg.FileName, TxtEditor.Text);
                SetSaveStatus($"● Exported -> {Path.GetFileName(dlg.FileName)}", "BrushSuccess");
            }
            catch (Exception ex)
            {
                SetSaveStatus($"○ Export failed: {ex.Message}", "BrushDestructive");
            }
        }
    }

    private void BtnChooseVault_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Select Stellar Notes Vault Folder",
            InitialDirectory = _vault.VaultDirectory,
        };
        if (dlg.ShowDialog() == true)
        {
            FlushPendingSave();
            _speech.Stop();
            _vault.SetVaultDirectory(dlg.FolderName);
            _currentNotePath = null;
            UpdateVaultBadge();
            RefreshCatalogAndSelectInitial();
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ComboVoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_speech is not null && ComboVoice.SelectedItem is string v)
            _speech.SetVoice(v);
    }

    private void ComboSpeed_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_speech is not null && ComboSpeed.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int rate))
            _speech.SetRate(rate);
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N:
                    CreateNewNote();
                    e.Handled = true;
                    break;
                case Key.S:
                    SaveCurrentNote();
                    e.Handled = true;
                    break;
                case Key.F:
                    TxtSearch.Focus();
                    TxtSearch.SelectAll();
                    e.Handled = true;
                    break;
                case Key.P:
                    TogglePin();
                    e.Handled = true;
                    break;
                case Key.D:
                    DeleteCurrentNote();
                    e.Handled = true;
                    break;
                case Key.Space:
                    ToggleSpeech();
                    e.Handled = true;
                    break;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FlushPendingSave();
        _speech.Dispose();
    }
}
