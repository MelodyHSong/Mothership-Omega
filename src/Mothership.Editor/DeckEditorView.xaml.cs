using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using Microsoft.Win32;
using Mothership.Core;
using Mothership.PowerShell;

namespace Mothership.Editor;

internal sealed class ForgeTabState
{
    public string? FilePath { get; set; }
    public string DisplayName => string.IsNullOrWhiteSpace(FilePath) ? UntitledLabel : Path.GetFileName(FilePath);
    public string UntitledLabel { get; init; } = "Untitled";
    public TextDocument Document { get; set; } = new();
    public bool HasUtf8Bom { get; set; }
    public string LineEnding { get; set; } = "\r\n";
    public DateTime LastKnownWriteUtc { get; set; }
    public bool IsReadOnlyTail { get; set; }
    public bool IsDirty { get; set; }
    public int CaretOffset { get; set; }
    public IHighlightingDefinition? Highlighting { get; set; }
}

public partial class DeckEditorView : UserControl
{
    private static readonly HashSet<string> NoisyFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "bin", "obj", "node_modules", "__pycache__", ".vs", "dist", "build", ".venv", "venv"
    };

    private readonly List<ForgeTabState> _tabs = [];
    private int _activeTabIndex = -1;
    private int _untitledCounter = 1;
    private bool _suppressDirty;
    private bool _suppressBranchEvent;
    private bool _sidebarVisible = true;
    private bool _showingDiff;
    private bool _mdPreviewVisible;
    private bool _quickOpenVisible;
    private string _workspaceRoot = MothershipPaths.Root;
    private GitRepoSnapshot? _gitSnapshot;
    private List<WorkspaceFileItem> _workspaceFileCache = [];
    private List<int> _findMatchOffsets = [];
    private int _findMatchIndex = -1;
    private readonly System.Windows.Threading.DispatcherTimer _mdDebounceTimer;
    private readonly System.Windows.Threading.DispatcherTimer _findDebounceTimer;

    private ForgeTabState? ActiveTab =>
        (_activeTabIndex >= 0 && _activeTabIndex < _tabs.Count) ? _tabs[_activeTabIndex] : null;

    public string WorkspaceRoot => _workspaceRoot;
    public Func<string>? GetActiveThemePath { get; set; }
    public Func<string>? GetWidgetConfigPath { get; set; }

    public event EventHandler<(TerminalProfileKind Runtime, string Directory, string Command, string TabTitle)>? RunScriptRequested;
    public event EventHandler<string>? FileSaved;
    public event EventHandler? SessionChanged;

    public DeckEditorView()
    {
        InitializeComponent();
        CodeEditor.Options.IndentationSize = 4;
        CodeEditor.Options.ConvertTabsToSpaces = true;
        // Disable per-scroll regex hyperlink/email scanning for silky 60fps scrolling on ClearGlass
        CodeEditor.Options.EnableHyperlinks = false;
        CodeEditor.Options.EnableEmailHyperlinks = false;
        CodeEditor.Options.EnableRectangularSelection = true;

        _mdDebounceTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(200),
        };
        _mdDebounceTimer.Tick += (_, _) =>
        {
            _mdDebounceTimer.Stop();
            RefreshMarkdownPreviewNow();
        };

        _findDebounceTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(140),
        };
        _findDebounceTimer.Tick += (_, _) =>
        {
            _findDebounceTimer.Stop();
            if (FindReplaceBar.Visibility == Visibility.Visible)
                RecomputeFindMatches(selectNearest: false);
        };

        OpenNewUntitledTab();
        OpenWorkspaceFolder(MothershipPaths.Root);
    }

    public (string WorkspaceRoot, List<string> OpenFiles, string ActiveFile) ExportSession()
    {
        var open = _tabs
            .Where(t => !string.IsNullOrWhiteSpace(t.FilePath) && File.Exists(t.FilePath))
            .Select(t => t.FilePath!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var active = ActiveTab?.FilePath ?? "";
        return (_workspaceRoot, open, active);
    }

    public void RestoreSession(string? workspaceRoot, IEnumerable<string>? openFiles, string? activeFile)
    {
        if (!string.IsNullOrWhiteSpace(workspaceRoot) && Directory.Exists(workspaceRoot))
            OpenWorkspaceFolder(workspaceRoot);

        if (openFiles is not null)
        {
            foreach (var f in openFiles)
            {
                if (!string.IsNullOrWhiteSpace(f) && File.Exists(f))
                    OpenFile(f);
            }
        }

        if (!string.IsNullOrWhiteSpace(activeFile))
        {
            var idx = _tabs.FindIndex(t => string.Equals(t.FilePath, activeFile, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
                ActivateTab(idx);
        }
    }

    // ------------------------------------------------------------------
    // PUBLIC WORKSPACE & TAB API
    // ------------------------------------------------------------------
    public void OpenWorkspaceFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        _workspaceRoot = Path.GetFullPath(folderPath);
        var leaf = Path.GetFileName(_workspaceRoot.TrimEnd('\\'));
        TxtWorkspaceRoot.Text = string.IsNullOrEmpty(leaf) ? _workspaceRoot : leaf;
        TxtWorkspaceRoot.ToolTip = _workspaceRoot;
        _workspaceFileCache = [];

        _ = RefreshWorkspaceAndGitAsync();
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void InsertTextAtCaret(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        HideDiffView();
        if (ActiveTab is null)
            OpenNewUntitledTab();

        var doc = CodeEditor.Document;
        if (doc is null) return;

        int offset = Math.Clamp(CodeEditor.SelectionStart, 0, doc.TextLength);
        int len = Math.Clamp(CodeEditor.SelectionLength, 0, doc.TextLength - offset);
        doc.Replace(offset, len, text);
        CodeEditor.CaretOffset = offset + text.Length;
        CodeEditor.Focus();
        UpdateFooterBadges($"Inserted {text.Length:N0} chars from Clipboard Vault");
    }

    public void OpenFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;

        var fullPath = Path.GetFullPath(filePath);

        // If already open in a tab, just activate it!
        var existingIdx = _tabs.FindIndex(t => string.Equals(t.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));
        if (existingIdx >= 0)
        {
            HideDiffView();
            ActivateTab(existingIdx);
            return;
        }

        try
        {
            var doc = EditorDocumentHelper.Load(fullPath);
            var tab = new ForgeTabState
            {
                FilePath = doc.FilePath,
                Document = new TextDocument(doc.Content),
                HasUtf8Bom = doc.HasUtf8Bom,
                LineEnding = doc.LineEnding,
                LastKnownWriteUtc = doc.LastWriteUtc,
                IsReadOnlyTail = doc.IsReadOnlyTail,
                IsDirty = false,
                Highlighting = ResolveHighlighting(fullPath),
            };

            // Replace a single pristine empty Untitled tab cleanly instead of leaving it dangling
            if (_tabs.Count == 1 && _tabs[0].FilePath is null && !_tabs[0].IsDirty && _tabs[0].Document.TextLength == 0)
                _tabs[0] = tab;
            else
                _tabs.Add(tab);

            HideDiffView();
            ActivateTab(_tabs.IndexOf(tab));
            UpdateFooterBadges(doc.Notice ?? $"Loaded {Path.GetFileName(fullPath)}");

            // If file is outside current workspace root, gently sync workspace tree to its containing folder
            if (!fullPath.StartsWith(_workspaceRoot, StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                    OpenWorkspaceFolder(parent);
            }
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"Could not open file: {ex.Message}";
        }
    }

    private void OpenNewUntitledTab()
    {
        var tab = new ForgeTabState
        {
            UntitledLabel = _untitledCounter == 1 ? "Untitled" : $"Untitled-{_untitledCounter}",
            Document = new TextDocument(""),
        };
        _untitledCounter++;
        _tabs.Add(tab);
        HideDiffView();
        ActivateTab(_tabs.Count - 1);
    }

    private void ActivateTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;

        // Save caret offset of previous tab
        if (ActiveTab is { } prev)
            prev.CaretOffset = CodeEditor.CaretOffset;

        _activeTabIndex = index;
        var tab = _tabs[index];

        _suppressDirty = true;
        CodeEditor.Document = tab.Document;
        CodeEditor.IsReadOnly = tab.IsReadOnlyTail;
        CodeEditor.SyntaxHighlighting = tab.Highlighting;
        CodeEditor.CaretOffset = Math.Clamp(tab.CaretOffset, 0, tab.Document.TextLength);
        _suppressDirty = false;

        RenderTabStrip();
        UpdateFooterBadges();
        if (_mdPreviewVisible)
            RefreshMarkdownPreviewNow();
        if (FindReplaceBar.Visibility == Visibility.Visible)
            RecomputeFindMatches(selectNearest: false);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CloseTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var tab = _tabs[index];

        if (tab.IsDirty)
        {
            var ans = MessageBox.Show(
                $"'{tab.DisplayName}' has unsaved changes.\n\nSave before closing tab?",
                "Møthership Ω Forge — Unsaved Changes",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);

            if (ans == MessageBoxResult.Cancel) return;
            if (ans == MessageBoxResult.Yes)
            {
                ActivateTab(index);
                if (!SaveCurrentFile()) return;
            }
        }

        _tabs.RemoveAt(index);

        if (_tabs.Count == 0)
        {
            _activeTabIndex = -1;
            OpenNewUntitledTab();
            return;
        }

        int nextIdx = Math.Clamp(_activeTabIndex >= index ? _activeTabIndex - 1 : _activeTabIndex, 0, _tabs.Count - 1);
        _activeTabIndex = -1;
        ActivateTab(nextIdx);
    }

    private void RenderTabStrip()
    {
        TabStripPanel.Children.Clear();
        for (int i = 0; i < _tabs.Count; i++)
        {
            int idx = i;
            var tab = _tabs[i];
            bool active = idx == _activeTabIndex;

            var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            inner.Children.Add(new TextBlock
            {
                Text = tab.IsDirty ? $"● {tab.DisplayName}" : tab.DisplayName,
                FontFamily = (FontFamily)Application.Current.Resources["FontUi"],
                FontSize = 11,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (Brush)Application.Current.Resources[active ? "BrushTextPrimary" : "BrushTextSecondary"],
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 150,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 6, 0),
            });

            var closeBtn = new Button
            {
                Content = "×",
                Width = 15,
                Height = 15,
                Padding = new Thickness(0),
                FontSize = 11,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Close tab (Ctrl+W)",
            };
            closeBtn.Click += (_, e) =>
            {
                e.Handled = true;
                CloseTab(idx);
            };
            inner.Children.Add(closeBtn);

            var pill = new Border
            {
                Child = inner,
                Background = (Brush)Application.Current.Resources[active ? "BrushHover" : "BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources[active ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 5, 3),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                ToolTip = tab.FilePath ?? tab.DisplayName,
            };

            pill.MouseLeftButtonDown += (_, _) =>
            {
                HideDiffView();
                ActivateTab(idx);
            };
            pill.MouseDown += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    e.Handled = true;
                    CloseTab(idx);
                }
            };

            TabStripPanel.Children.Add(pill);
        }
    }

    // ------------------------------------------------------------------
    // SAVE & ENCODING GUARDRAILS
    // ------------------------------------------------------------------
    public bool SaveCurrentFile()
    {
        var tab = ActiveTab;
        if (tab is null) return false;

        if (tab.IsReadOnlyTail)
        {
            TxtEditorStatus.Text = "Read-only large-file tail preview cannot be overwritten.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(tab.FilePath))
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save Script or Config",
                Filter = "Scripts & Config|*.ps1;*.psm1;*.py;*.json;*.cs;*.xaml;*.md;*.txt|All Files|*.*",
                InitialDirectory = _workspaceRoot,
            };
            if (dlg.ShowDialog() != true)
                return false;
            tab.FilePath = dlg.FileName;
            tab.Highlighting = ResolveHighlighting(tab.FilePath);
            CodeEditor.SyntaxHighlighting = tab.Highlighting;
        }

        if (File.Exists(tab.FilePath))
        {
            var diskWriteUtc = File.GetLastWriteTimeUtc(tab.FilePath);
            if (tab.LastKnownWriteUtc != default && Math.Abs((diskWriteUtc - tab.LastKnownWriteUtc).TotalSeconds) > 1.5)
            {
                var ans = MessageBox.Show(
                    $"'{Path.GetFileName(tab.FilePath)}' was modified outside Forge.\n\nOverwrite disk version anyway?",
                    "Møthership Ω Forge — External Change Detected",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes)
                    return false;
            }
        }

        try
        {
            tab.LastKnownWriteUtc = EditorDocumentHelper.Save(tab.FilePath, tab.Document.Text, tab.HasUtf8Bom, tab.LineEnding);
            tab.IsDirty = false;
            RenderTabStrip();
            UpdateFooterBadges($"☆ Saved {Path.GetFileName(tab.FilePath)} ({DateTime.Now:HH:mm:ss})");
            FileSaved?.Invoke(this, tab.FilePath);
            _ = RefreshGitOnlyAsync();
            return true;
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"Save error: {ex.Message}";
            return false;
        }
    }

    // ------------------------------------------------------------------
    // CONTAINING FOLDER TREE & LIVE GIT VIEWER
    // ------------------------------------------------------------------
    private async Task RefreshWorkspaceAndGitAsync()
    {
        _gitSnapshot = await ForgeGitService.GetRepoSnapshotAsync(_workspaceRoot);
        PopulateFileTree();
        RenderGitPane();
    }

    private async Task RefreshGitOnlyAsync()
    {
        _gitSnapshot = await ForgeGitService.GetRepoSnapshotAsync(_workspaceRoot);
        RenderGitPane();
    }

    private void PopulateFileTree()
    {
        FileTreeView.Items.Clear();
        if (!Directory.Exists(_workspaceRoot)) return;
        PopulateDirectoryChildren(FileTreeView.Items, _workspaceRoot);
    }

    private void PopulateDirectoryChildren(ItemCollection target, string dirPath)
    {
        bool showAll = ChkShowAllFiles.IsChecked == true;
        List<DirectoryInfo> dirs = [];
        List<FileInfo> files = [];

        try
        {
            var di = new DirectoryInfo(dirPath);
            foreach (var sub in di.EnumerateDirectories())
            {
                if (!showAll && (NoisyFolders.Contains(sub.Name) || sub.Name.StartsWith('.')))
                    continue;
                dirs.Add(sub);
            }
            foreach (var fi in di.EnumerateFiles())
            {
                if (!showAll && fi.Name.StartsWith('.'))
                    continue;
                files.Add(fi);
            }
        }
        catch { return; }

        dirs.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

        foreach (var d in dirs)
        {
            var dirNode = new TreeViewItem
            {
                Header = BuildTreeRow("📁", d.Name, gitBadge: null, isDir: true),
                Tag = d.FullName,
            };
            // Lazy dummy child so expand arrow appears without walking entire disk
            dirNode.Items.Add("...");
            dirNode.Expanded += FolderNode_Expanded;
            target.Add(dirNode);
        }

        foreach (var f in files)
        {
            string? badge = null;
            _gitSnapshot?.BadgeByFullPath.TryGetValue(f.FullName, out badge);

            var fileNode = new TreeViewItem
            {
                Header = BuildTreeRow(PickFileGlyph(f.Extension), f.Name, badge, isDir: false),
                Tag = f.FullName,
                ToolTip = f.FullName,
            };
            fileNode.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenFile(f.FullName);
            };
            target.Add(fileNode);
        }
    }

    private void FolderNode_Expanded(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem item || item.Tag is not string dirPath) return;
        if (item.Items.Count == 1 && item.Items[0] is string s && s == "...")
        {
            item.Items.Clear();
            PopulateDirectoryChildren(item.Items, dirPath);
        }
        e.Handled = true;
    }

    private static UIElement BuildTreeRow(string glyph, string name, string? gitBadge, bool isDir)
    {
        var dp = new DockPanel();
        if (!string.IsNullOrEmpty(gitBadge))
        {
            var badgeTb = new TextBlock
            {
                Text = gitBadge,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = ResolveGitBadgeBrush(gitBadge),
                Margin = new Thickness(6, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(badgeTb, Dock.Right);
            dp.Children.Add(badgeTb);
        }

        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(new TextBlock
        {
            Text = glyph,
            FontSize = 11,
            Margin = new Thickness(0, 0, 5, 0),
            Foreground = (Brush)Application.Current.Resources[isDir ? "BrushWarmAlert" : "BrushTextSecondary"],
            VerticalAlignment = VerticalAlignment.Center,
        });
        left.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources[string.IsNullOrEmpty(gitBadge) ? "BrushTextPrimary" : "BrushWarmAlert"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        dp.Children.Add(left);
        return dp;
    }

    private void RenderGitPane()
    {
        GitChangesPanel.Children.Clear();
        GitCommitsPanel.Children.Clear();

        var snap = _gitSnapshot;
        if (snap is null || !snap.IsGitRepo)
        {
            _suppressBranchEvent = true;
            ComboGitBranch.ItemsSource = new[] { "Not a Git repo" };
            ComboGitBranch.SelectedIndex = 0;
            ComboGitBranch.IsEnabled = false;
            _suppressBranchEvent = false;

            BtnSideGit.Content = "⎇ Git";
            TxtFooterGit.Text = "";
            BtnStageAll.IsEnabled = false;
            BtnNewBranch.IsEnabled = false;
            BtnGitPull.IsEnabled = false;
            BtnGitPush.IsEnabled = false;
            BtnGitStash.IsEnabled = false;
            BtnGitPop.IsEnabled = false;
            BtnGitPop.Content = "⊞ Pop";

            GitChangesPanel.Children.Add(new TextBlock
            {
                Text = "Open a Git repository folder to inspect live status, branches, diffs, & commits.",
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 10, 4, 4),
            });
            return;
        }

        _suppressBranchEvent = true;
        ComboGitBranch.ItemsSource = snap.LocalBranches;
        ComboGitBranch.SelectedItem = snap.BranchName;
        ComboGitBranch.IsEnabled = true;
        _suppressBranchEvent = false;

        BtnStageAll.IsEnabled = true;
        BtnNewBranch.IsEnabled = true;
        BtnGitPull.IsEnabled = true;
        BtnGitPush.IsEnabled = true;
        BtnGitStash.IsEnabled = true;
        BtnGitPop.IsEnabled = snap.StashCount > 0;
        BtnGitPop.Content = snap.StashCount > 0 ? $"⊞ Pop ({snap.StashCount})" : "⊞ Pop";

        BtnSideGit.Content = snap.ChangedFiles.Count > 0 ? $"⎇ Git ({snap.ChangedFiles.Count})" : "⎇ Git";
        TxtFooterGit.Text = $"⎇ {snap.BranchName}" + (snap.ChangedFiles.Count > 0 ? $" ({snap.ChangedFiles.Count}*)" : " ✓");

        if (snap.ChangedFiles.Count == 0)
        {
            GitChangesPanel.Children.Add(new TextBlock
            {
                Text = "✓ Working tree clean",
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["BrushSuccess"],
                Margin = new Thickness(4, 8, 4, 4),
            });
        }
        else
        {
            foreach (var ch in snap.ChangedFiles)
            {
                var item = ch;
                var row = new Border
                {
                    Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                    BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 4, 4, 4),
                    Margin = new Thickness(0, 0, 0, 4),
                };

                var dp = new DockPanel();

                // Right mini action buttons: Diff + Stage/Unstage
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(btns, Dock.Right);

                var diffBtn = MakeMiniBtn("Diff", async () => await ShowFileDiffAsync(item.FullPath, item.IsUntracked));
                var stageBtn = MakeMiniBtn(item.IsStaged ? "−" : "+", async () =>
                {
                    if (item.IsStaged)
                        await ForgeGitService.UnstageFileAsync(snap.RepoRoot, item.RelativePath);
                    else
                        await ForgeGitService.StageFileAsync(snap.RepoRoot, item.RelativePath);
                    await RefreshWorkspaceAndGitAsync();
                });
                stageBtn.ToolTip = item.IsStaged ? "Unstage file" : "Stage file";
                btns.Children.Add(diffBtn);
                btns.Children.Add(stageBtn);
                dp.Children.Add(btns);

                // Left clickable status badge + filename
                var info = new StackPanel { Cursor = Cursors.Hand };
                var topLine = new StackPanel { Orientation = Orientation.Horizontal };
                topLine.Children.Add(new TextBlock
                {
                    Text = item.IsStaged ? $"●{item.Badge} " : $"{item.Badge} ",
                    FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = ResolveGitBadgeBrush(item.Badge),
                });
                topLine.Children.Add(new TextBlock
                {
                    Text = item.FileName,
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                info.Children.Add(topLine);
                if (!string.IsNullOrEmpty(item.FolderHint))
                {
                    info.Children.Add(new TextBlock
                    {
                        Text = item.FolderHint,
                        FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                        FontSize = 8.5,
                        Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    });
                }
                info.MouseLeftButtonDown += (_, _) =>
                {
                    if (File.Exists(item.FullPath))
                        OpenFile(item.FullPath);
                };
                dp.Children.Add(info);

                row.Child = dp;
                GitChangesPanel.Children.Add(row);
            }
        }

        foreach (var commit in snap.RecentCommits)
        {
            var c = commit;
            var row = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 4, 5, 4),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                ToolTip = $"{c.ShortHash} — {c.Subject} ({c.RelativeDate})\nClick to view commit diff",
            };
            var sp = new StackPanel();
            var line1 = new DockPanel();
            var dt = new TextBlock
            {
                Text = c.RelativeDate,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 8.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            };
            DockPanel.SetDock(dt, Dock.Right);
            line1.Children.Add(dt);
            line1.Children.Add(new TextBlock
            {
                Text = c.ShortHash,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
            });
            sp.Children.Add(line1);
            sp.Children.Add(new TextBlock
            {
                Text = c.Subject,
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextSecondary"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            row.Child = sp;
            row.MouseEnter += (_, _) => row.Background = (Brush)Application.Current.Resources["BrushHover"];
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonDown += async (_, _) => await ShowCommitDiffAsync(c);
            GitCommitsPanel.Children.Add(row);
        }
    }

    private Button MakeMiniBtn(string text, Func<Task> action)
    {
        var b = new Button
        {
            Content = text,
            Style = (Style)Resources["EdBtn"],
            Padding = new Thickness(5, 1, 5, 1),
            FontSize = 9.5,
            Margin = new Thickness(3, 0, 0, 0),
        };
        b.Click += async (_, e) =>
        {
            e.Handled = true;
            await action();
        };
        return b;
    }

    // ------------------------------------------------------------------
    // LIVE COLOR-CODED UNIFIED DIFF VIEWER
    // ------------------------------------------------------------------
    private async Task ShowFileDiffAsync(string fullPath, bool isUntracked = false)
    {
        var snap = _gitSnapshot ?? await ForgeGitService.GetRepoSnapshotAsync(_workspaceRoot);
        if (!snap.IsGitRepo)
        {
            TxtEditorStatus.Text = "Not inside a Git repository.";
            return;
        }

        var diff = await ForgeGitService.GetFileDiffAsync(snap.RepoRoot, fullPath, isUntracked);
        RenderDiffText($"⎇ Diff: {Path.GetFileName(fullPath)}", diff);
    }

    private async Task ShowCommitDiffAsync(GitCommitInfo commit)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        var patch = await ForgeGitService.GetCommitPatchAsync(_gitSnapshot.RepoRoot, commit.ShortHash);
        RenderDiffText($"⎇ Commit {commit.ShortHash} — {commit.Subject}", patch);
    }

    private void RenderDiffText(string header, string diffText)
    {
        TxtDiffHeader.Text = header;
        DiffLinesPanel.Children.Clear();

        var mono = (FontFamily)Application.Current.Resources["FontMono"];
        var okBrush = (Brush)Application.Current.Resources["BrushSuccess"];
        var delBrush = (Brush)Application.Current.Resources["BrushDestructive"];
        var hunkBrush = (Brush)Application.Current.Resources["BrushAccentPrimary"];
        var hdrBrush = (Brush)Application.Current.Resources["BrushWarmAlert"];
        var normBrush = (Brush)Application.Current.Resources["BrushTextPrimary"];

        var addBg = new SolidColorBrush(Color.FromArgb(34, 127, 224, 158));
        var delBg = new SolidColorBrush(Color.FromArgb(34, 240, 127, 133));
        addBg.Freeze();
        delBg.Freeze();

        foreach (var raw in diffText.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            Brush fg = normBrush;
            Brush bg = Brushes.Transparent;

            if (line.StartsWith("+++") || line.StartsWith("---") || line.StartsWith("diff ") || line.StartsWith("# ──"))
                fg = hdrBrush;
            else if (line.StartsWith("@@"))
                fg = hunkBrush;
            else if (line.StartsWith('+'))
            {
                fg = okBrush;
                bg = addBg;
            }
            else if (line.StartsWith('-'))
            {
                fg = delBrush;
                bg = delBg;
            }

            DiffLinesPanel.Children.Add(new Border
            {
                Background = bg,
                Padding = new Thickness(4, 1, 4, 1),
                Child = new TextBlock
                {
                    Text = line,
                    FontFamily = mono,
                    FontSize = 11.5,
                    Foreground = fg,
                },
            });
        }

        _showingDiff = true;
        EditorSplitGrid.Visibility = Visibility.Collapsed;
        DiffOverlay.Visibility = Visibility.Visible;
        BtnToggleDiff.Style = (Style)Resources["EdAccentBtn"];
    }

    private void HideDiffView()
    {
        if (!_showingDiff) return;
        _showingDiff = false;
        DiffOverlay.Visibility = Visibility.Collapsed;
        EditorSplitGrid.Visibility = Visibility.Visible;
        BtnToggleDiff.Style = (Style)Resources["EdBtn"];
    }

    // ------------------------------------------------------------------
    // HELPERS & EVENT HANDLERS
    // ------------------------------------------------------------------
    private static Brush ResolveGitBadgeBrush(string badge)
    {
        var key = badge switch
        {
            "?" or "A" => "BrushSuccess",
            "D" => "BrushDestructive",
            _ => "BrushWarmAlert",
        };
        return (Brush)Application.Current.Resources[key];
    }

    private static string PickFileGlyph(string ext) => ext.ToLowerInvariant() switch
    {
        ".ps1" or ".psm1" or ".psd1" => "Ω",
        ".py" => "🐍",
        ".cs" => "◈",
        ".xaml" or ".xml" or ".csproj" => "◇",
        ".json" => "{}",
        ".md" or ".txt" => "☆",
        ".bat" or ".cmd" => "⌘",
        _ => "·",
    };

    private static IHighlightingDefinition? ResolveHighlighting(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        IHighlightingDefinition? def;
        if (ext is ".json")
            def = HighlightingManager.Instance.GetDefinition("JavaScript");
        else if (ext is ".xaml" or ".csproj" or ".manifest")
            def = HighlightingManager.Instance.GetDefinition("XML");
        else if (ext is ".ps1" or ".psm1" or ".psd1")
            def = HighlightingManager.Instance.GetDefinition("PowerShell");
        else
            def = HighlightingManager.Instance.GetDefinitionByExtension(ext);

        if (def is not null)
            ApplyCosmicDarkSyntaxPalette(def);
        return def;
    }

    private static readonly HashSet<string> PatchedHighlightings = new(StringComparer.OrdinalIgnoreCase);

    private static void ApplyCosmicDarkSyntaxPalette(IHighlightingDefinition def)
    {
        if (!PatchedHighlightings.Add(def.Name)) return;

        foreach (var hc in def.NamedHighlightingColors)
        {
            var name = hc.Name ?? "";
            Color? mapped = null;
            if (name.Contains("Comment", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(126, 152, 148); // Calm sage muted
            else if (name.Contains("String", StringComparison.OrdinalIgnoreCase) || name.Contains("Char", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(245, 198, 138); // Warm cosmic peach-gold
            else if (name.Contains("Keyword", StringComparison.OrdinalIgnoreCase) || name.Contains("Control", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(186, 168, 255); // Soft nebula lavender
            else if (name.Contains("Variable", StringComparison.OrdinalIgnoreCase) || name.Contains("Attribute", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(124, 224, 206); // Bioluminescent seafoam
            else if (name.Contains("Number", StringComparison.OrdinalIgnoreCase) || name.Contains("Digit", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(162, 232, 180); // Pastel mint
            else if (name.Contains("Tag", StringComparison.OrdinalIgnoreCase) || name.Contains("Type", StringComparison.OrdinalIgnoreCase) || name.Contains("Class", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(138, 200, 255); // Starlight sky blue
            else if (name.Contains("Method", StringComparison.OrdinalIgnoreCase) || name.Contains("Function", StringComparison.OrdinalIgnoreCase) || name.Contains("Command", StringComparison.OrdinalIgnoreCase))
                mapped = Color.FromRgb(243, 210, 133); // Celestial gold
            else if (hc.Foreground?.GetColor(null) is Color orig)
            {
                // Auto-lift any dark ink (luminance < 120) so nothing ever disappears on dark ClearGlass
                double lum = 0.299 * orig.R + 0.587 * orig.G + 0.114 * orig.B;
                if (lum < 125)
                    mapped = Color.FromRgb(
                        (byte)Math.Min(255, orig.R + 120),
                        (byte)Math.Min(255, orig.G + 120),
                        (byte)Math.Min(255, orig.B + 135));
            }

            if (mapped.HasValue)
                hc.Foreground = new SimpleHighlightingBrush(mapped.Value);
        }
    }

    private void UpdateFooterBadges(string? statusMsg = null)
    {
        var tab = ActiveTab;
        if (tab is not null)
        {
            BtnToggleLineEnding.Content = tab.LineEnding == "\r\n" ? "CRLF" : "LF";
            BtnToggleBom.Content = tab.HasUtf8Bom ? "UTF-8 BOM" : "UTF-8";
        }
        if (statusMsg is not null)
            TxtEditorStatus.Text = statusMsg;
    }

    private void CodeEditor_TextChanged(object? sender, EventArgs e)
    {
        if (_suppressDirty || ActiveTab is null) return;
        if (!ActiveTab.IsDirty)
        {
            ActiveTab.IsDirty = true;
            RenderTabStrip();
        }
        if (_mdPreviewVisible)
            ScheduleMarkdownPreviewRefresh();
        if (FindReplaceBar.Visibility == Visibility.Visible)
        {
            _findDebounceTimer.Stop();
            _findDebounceTimer.Start();
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_quickOpenVisible)
            {
                CloseQuickOpen();
                e.Handled = true;
                return;
            }
            if (FindReplaceBar.Visibility == Visibility.Visible)
            {
                CloseFindBar();
                e.Handled = true;
                return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.S)
            {
                SaveCurrentFile();
                e.Handled = true;
            }
            else if (e.Key == Key.P)
            {
                OpenQuickOpen();
                e.Handled = true;
            }
            else if (e.Key == Key.F)
            {
                OpenFindBar(showReplace: false);
                e.Handled = true;
            }
            else if (e.Key == Key.H)
            {
                OpenFindBar(showReplace: true);
                e.Handled = true;
            }
            else if (e.Key == Key.W)
            {
                CloseTab(_activeTabIndex);
                e.Handled = true;
            }
            else if (e.Key == Key.Tab && _tabs.Count > 1)
            {
                ActivateTab((_activeTabIndex + 1) % _tabs.Count);
                e.Handled = true;
            }
        }
    }

    // ------------------------------------------------------------------
    // CTRL+P QUICK-OPEN FUZZY FILE SWITCHER
    // ------------------------------------------------------------------
    public async void OpenQuickOpen()
    {
        _quickOpenVisible = true;
        QuickOpenOverlay.Visibility = Visibility.Visible;
        TxtQuickOpenQuery.Text = "";
        TxtQuickOpenQuery.Focus();

        if (_workspaceFileCache.Count == 0)
        {
            TxtQuickOpenHint.Text = "Scanning workspace files...";
            _workspaceFileCache = await ForgeGitService.CollectWorkspaceFilesAsync(
                _workspaceRoot,
                includeHidden: ChkShowAllFiles.IsChecked == true);
        }

        TxtQuickOpenHint.Text = $"{_workspaceFileCache.Count:N0} files in {Path.GetFileName(_workspaceRoot.TrimEnd('\\'))}";
        FilterQuickOpenResults();
    }

    private void CloseQuickOpen()
    {
        _quickOpenVisible = false;
        QuickOpenOverlay.Visibility = Visibility.Collapsed;
        CodeEditor.Focus();
    }

    private void FilterQuickOpenResults()
    {
        var query = TxtQuickOpenQuery.Text?.Trim() ?? "";
        List<WorkspaceFileItem> matches;
        if (string.IsNullOrWhiteSpace(query))
        {
            matches = _workspaceFileCache.Take(40).ToList();
        }
        else
        {
            matches = _workspaceFileCache
                .Select(f => (File: f, Score: FuzzyMatcher.Score(query, f.FileName, f.RelativePath)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.File.RelativePath.Length)
                .Take(40)
                .Select(x => x.File)
                .ToList();
        }

        QuickOpenList.ItemsSource = matches;
        if (matches.Count > 0)
            QuickOpenList.SelectedIndex = 0;
    }

    private void OpenSelectedQuickOpenItem()
    {
        if (QuickOpenList.SelectedItem is WorkspaceFileItem item && File.Exists(item.FullPath))
        {
            CloseQuickOpen();
            OpenFile(item.FullPath);
        }
    }

    private void BtnQuickOpen_Click(object sender, RoutedEventArgs e) => OpenQuickOpen();
    private void QuickOpenBackdrop_MouseDown(object sender, MouseButtonEventArgs e) => CloseQuickOpen();
    private void QuickOpenCard_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
    private void TxtQuickOpenQuery_TextChanged(object sender, TextChangedEventArgs e) => FilterQuickOpenResults();
    private void QuickOpenList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedQuickOpenItem();

    private void TxtQuickOpenQuery_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseQuickOpen();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && QuickOpenList.Items.Count > 0)
        {
            QuickOpenList.SelectedIndex = (QuickOpenList.SelectedIndex + 1) % QuickOpenList.Items.Count;
            QuickOpenList.ScrollIntoView(QuickOpenList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && QuickOpenList.Items.Count > 0)
        {
            QuickOpenList.SelectedIndex = QuickOpenList.SelectedIndex <= 0
                ? QuickOpenList.Items.Count - 1
                : QuickOpenList.SelectedIndex - 1;
            QuickOpenList.ScrollIntoView(QuickOpenList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            OpenSelectedQuickOpenItem();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    // CTRL+F / CTRL+H INLINE FIND & REPLACE BAR
    // ------------------------------------------------------------------
    public void OpenFindBar(bool showReplace = false)
    {
        HideDiffView();
        FindReplaceBar.Visibility = Visibility.Visible;
        if (showReplace)
            ReplaceRow.Visibility = Visibility.Visible;

        if (!string.IsNullOrEmpty(CodeEditor.SelectedText) && !CodeEditor.SelectedText.Contains('\n'))
            TxtFindQuery.Text = CodeEditor.SelectedText;

        RecomputeFindMatches(selectNearest: true);
        TxtFindQuery.Focus();
        TxtFindQuery.SelectAll();
    }

    private void CloseFindBar()
    {
        FindReplaceBar.Visibility = Visibility.Collapsed;
        ReplaceRow.Visibility = Visibility.Collapsed;
        CodeEditor.Focus();
    }

    private void RecomputeFindMatches(bool selectNearest)
    {
        _findMatchOffsets.Clear();
        _findMatchIndex = -1;

        var query = TxtFindQuery.Text ?? "";
        var text = CodeEditor.Document?.Text ?? "";
        if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(text))
        {
            TxtFindMatches.Text = "0 / 0";
            return;
        }

        var cmp = ChkFindCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int pos = 0;
        while ((pos = text.IndexOf(query, pos, cmp)) >= 0)
        {
            _findMatchOffsets.Add(pos);
            pos += Math.Max(1, query.Length);
        }

        if (_findMatchOffsets.Count == 0)
        {
            TxtFindMatches.Text = "0 / 0";
            return;
        }

        if (selectNearest)
        {
            int caret = CodeEditor.CaretOffset;
            int idx = _findMatchOffsets.FindIndex(o => o >= caret);
            _findMatchIndex = idx >= 0 ? idx : 0;
            HighlightCurrentFindMatch(query.Length);
        }
        else
        {
            TxtFindMatches.Text = $"{Math.Max(0, _findMatchIndex + 1)} / {_findMatchOffsets.Count}";
        }
    }

    private void NavigateFindMatch(int delta)
    {
        var query = TxtFindQuery.Text ?? "";
        if (string.IsNullOrEmpty(query)) return;
        if (_findMatchOffsets.Count == 0)
        {
            RecomputeFindMatches(selectNearest: true);
            return;
        }

        _findMatchIndex = (_findMatchIndex + delta) % _findMatchOffsets.Count;
        if (_findMatchIndex < 0) _findMatchIndex += _findMatchOffsets.Count;
        HighlightCurrentFindMatch(query.Length);
    }

    private void HighlightCurrentFindMatch(int queryLength)
    {
        if (_findMatchIndex < 0 || _findMatchIndex >= _findMatchOffsets.Count) return;
        int offset = _findMatchOffsets[_findMatchIndex];
        CodeEditor.Select(offset, queryLength);
        var loc = CodeEditor.Document.GetLocation(offset);
        CodeEditor.ScrollTo(loc.Line, loc.Column);
        TxtFindMatches.Text = $"{_findMatchIndex + 1} / {_findMatchOffsets.Count}";
    }

    private void ReplaceCurrentMatch()
    {
        var query = TxtFindQuery.Text ?? "";
        var replacement = TxtReplaceText.Text ?? "";
        if (string.IsNullOrEmpty(query) || CodeEditor.Document is null) return;

        var cmp = ChkFindCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (string.Equals(CodeEditor.SelectedText, query, cmp))
        {
            int start = CodeEditor.SelectionStart;
            CodeEditor.Document.Replace(start, CodeEditor.SelectionLength, replacement);
            CodeEditor.CaretOffset = start + replacement.Length;
            RecomputeFindMatches(selectNearest: true);
            TxtEditorStatus.Text = "✓ Replaced 1 match.";
        }
        else
        {
            NavigateFindMatch(+1);
        }
    }

    private void ReplaceAllMatches()
    {
        var query = TxtFindQuery.Text ?? "";
        var replacement = TxtReplaceText.Text ?? "";
        if (string.IsNullOrEmpty(query) || CodeEditor.Document is null) return;

        RecomputeFindMatches(selectNearest: false);
        if (_findMatchOffsets.Count == 0)
        {
            TxtEditorStatus.Text = "No matches found to replace.";
            return;
        }

        int count = _findMatchOffsets.Count;
        using (CodeEditor.Document.RunUpdate())
        {
            for (int i = _findMatchOffsets.Count - 1; i >= 0; i--)
                CodeEditor.Document.Replace(_findMatchOffsets[i], query.Length, replacement);
        }
        RecomputeFindMatches(selectNearest: false);
        TxtEditorStatus.Text = $"✓ Replaced {count:N0} occurrence(s).";
    }

    private void BtnFindBar_Click(object sender, RoutedEventArgs e)
    {
        if (FindReplaceBar.Visibility == Visibility.Visible) CloseFindBar();
        else OpenFindBar(showReplace: false);
    }

    private void BtnToggleReplaceRow_Click(object sender, RoutedEventArgs e)
    {
        ReplaceRow.Visibility = ReplaceRow.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (ReplaceRow.Visibility == Visibility.Visible)
            TxtReplaceText.Focus();
    }

    private void BtnCloseFindBar_Click(object sender, RoutedEventArgs e) => CloseFindBar();
    private void ChkFindCase_Click(object sender, RoutedEventArgs e) => RecomputeFindMatches(selectNearest: true);
    private void TxtFindQuery_TextChanged(object sender, TextChangedEventArgs e) => RecomputeFindMatches(selectNearest: true);
    private void BtnFindNext_Click(object sender, RoutedEventArgs e) => NavigateFindMatch(+1);
    private void BtnFindPrev_Click(object sender, RoutedEventArgs e) => NavigateFindMatch(-1);
    private void BtnReplaceOne_Click(object sender, RoutedEventArgs e) => ReplaceCurrentMatch();
    private void BtnReplaceAll_Click(object sender, RoutedEventArgs e) => ReplaceAllMatches();

    private void TxtFindQuery_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NavigateFindMatch((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? -1 : +1);
            e.Handled = true;
        }
    }

    private void TxtReplaceText_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ReplaceCurrentMatch();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    // LIVE SPLIT MARKDOWN PREVIEW
    // ------------------------------------------------------------------
    public void ToggleMarkdownPreview()
    {
        HideDiffView();
        _mdPreviewVisible = !_mdPreviewVisible;
        MdPreviewBorder.Visibility = _mdPreviewVisible ? Visibility.Visible : Visibility.Collapsed;
        MdPreviewSplitter.Visibility = _mdPreviewVisible ? Visibility.Visible : Visibility.Collapsed;
        MdPreviewSplitterCol.Width = _mdPreviewVisible ? new GridLength(6) : new GridLength(0);
        MdPreviewCol.Width = _mdPreviewVisible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        BtnMdPreview.Style = (Style)Resources[_mdPreviewVisible ? "EdAccentBtn" : "EdBtn"];

        if (_mdPreviewVisible)
            RefreshMarkdownPreviewNow();
    }

    private void ScheduleMarkdownPreviewRefresh()
    {
        _mdDebounceTimer.Stop();
        _mdDebounceTimer.Start();
    }

    private void RefreshMarkdownPreviewNow()
    {
        if (!_mdPreviewVisible) return;
        MdPreviewViewer.Document = CosmicMarkdownRenderer.Render(CodeEditor.Text ?? "");
    }

    private void BtnMdPreview_Click(object sender, RoutedEventArgs e) => ToggleMarkdownPreview();

    private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        _sidebarVisible = !_sidebarVisible;
        SidebarCol.Width = _sidebarVisible ? new GridLength(252) : new GridLength(0);
        SidebarSplitterCol.Width = _sidebarVisible ? new GridLength(7) : new GridLength(0);
        WorkspaceSidebar.Visibility = _sidebarVisible ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceSplitter.Visibility = _sidebarVisible ? Visibility.Visible : Visibility.Collapsed;
        BtnToggleSidebar.Style = (Style)Resources[_sidebarVisible ? "EdAccentBtn" : "EdBtn"];
    }

    private void BtnSideFiles_Click(object sender, RoutedEventArgs e)
    {
        PaneFiles.Visibility = Visibility.Visible;
        PaneGit.Visibility = Visibility.Collapsed;
        BtnSideFiles.Style = (Style)Resources["EdAccentBtn"];
        BtnSideGit.Style = (Style)Resources["EdBtn"];
    }

    private void BtnSideGit_Click(object sender, RoutedEventArgs e)
    {
        PaneFiles.Visibility = Visibility.Collapsed;
        PaneGit.Visibility = Visibility.Visible;
        BtnSideFiles.Style = (Style)Resources["EdBtn"];
        BtnSideGit.Style = (Style)Resources["EdAccentBtn"];
        _ = RefreshGitOnlyAsync();
    }

    private void BtnRefreshWorkspace_Click(object sender, RoutedEventArgs e) => _ = RefreshWorkspaceAndGitAsync();
    private void ChkShowAllFiles_Click(object sender, RoutedEventArgs e) => PopulateFileTree();
    private void BtnNewTab_Click(object sender, RoutedEventArgs e) => OpenNewUntitledTab();

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Open Workspace Folder in Forge",
            InitialDirectory = _workspaceRoot,
        };
        if (dlg.ShowDialog() == true)
        {
            if (!_sidebarVisible) BtnToggleSidebar_Click(sender, e);
            OpenWorkspaceFolder(dlg.FolderName);
        }
    }

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Script, Theme, or Config in Forge",
            Filter = "Scripts & Config|*.ps1;*.psm1;*.py;*.json;*.cs;*.xaml;*.md;*.txt;*.bat|All Files|*.*",
            InitialDirectory = _workspaceRoot,
        };
        if (dlg.ShowDialog() == true)
            OpenFile(dlg.FileName);
    }

    private void BtnEditActiveTheme_Click(object sender, RoutedEventArgs e)
    {
        var p = GetActiveThemePath?.Invoke();
        if (!string.IsNullOrEmpty(p) && File.Exists(p))
            OpenFile(p);
    }

    private void BtnEditWidget_Click(object sender, RoutedEventArgs e)
    {
        var p = GetWidgetConfigPath?.Invoke();
        if (!string.IsNullOrEmpty(p) && File.Exists(p))
            OpenFile(p);
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e) => SaveCurrentFile();

    private async void BtnToggleDiff_Click(object sender, RoutedEventArgs e)
    {
        if (_showingDiff)
        {
            HideDiffView();
            return;
        }
        if (ActiveTab?.FilePath is { Length: > 0 } fp)
        {
            bool untracked = _gitSnapshot?.BadgeByFullPath.TryGetValue(fp, out var b) == true && b == "?";
            await ShowFileDiffAsync(fp, untracked);
        }
        else
        {
            TxtEditorStatus.Text = "Open a saved file in a Git repo to inspect its live diff.";
        }
    }

    private void BtnCloseDiff_Click(object sender, RoutedEventArgs e) => HideDiffView();

    private async void BtnStageAll_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        await ForgeGitService.StageAllAsync(_gitSnapshot.RepoRoot);
        await RefreshWorkspaceAndGitAsync();
        TxtEditorStatus.Text = "✓ Staged all changes (git add -A)";
    }

    private async void ComboGitBranch_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressBranchEvent || _gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        if (ComboGitBranch.SelectedItem is not string targetBranch ||
            string.IsNullOrWhiteSpace(targetBranch) ||
            string.Equals(targetBranch, _gitSnapshot.BranchName, StringComparison.Ordinal))
            return;

        TxtEditorStatus.Text = $"Switching to branch '{targetBranch}'...";
        var res = await ForgeGitService.CheckoutBranchAsync(_gitSnapshot.RepoRoot, targetBranch);
        if (res.Success)
        {
            await RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"⎇ Switched to branch '{targetBranch}'.";
        }
        else
        {
            TxtEditorStatus.Text = $"! Branch switch failed: {(string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut : res.StdErr).Trim()}";
            RenderGitPane();
        }
    }

    private async void BtnNewBranch_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        var name = ForgePromptDialog.Show(this, "⎇ Create New Git Branch", "New branch name:", "feat/new-branch");
        if (string.IsNullOrWhiteSpace(name)) return;

        var res = await ForgeGitService.CreateBranchAsync(_gitSnapshot.RepoRoot, name);
        if (res.Success)
        {
            await RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"⎇ Created & switched to '{name}'.";
        }
        else
        {
            TxtEditorStatus.Text = $"! Could not create branch: {(string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut : res.StdErr).Trim()}";
        }
    }

    private async void BtnGitPull_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        TxtEditorStatus.Text = "↓ Pulling remote updates...";
        var res = await ForgeGitService.PullAsync(_gitSnapshot.RepoRoot);
        await RefreshWorkspaceAndGitAsync();
        var msg = (res.Success ? res.StdOut : res.StdErr).Trim();
        TxtEditorStatus.Text = res.Success
            ? $"✓ Pull complete: {(string.IsNullOrWhiteSpace(msg) ? "up to date" : msg.Split('\n')[0])}"
            : $"! Pull failed: {msg.Split('\n')[0]}";
    }

    private async void BtnGitPush_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        TxtEditorStatus.Text = "↑ Pushing branch to remote...";
        var res = await ForgeGitService.PushAsync(_gitSnapshot.RepoRoot);
        await RefreshWorkspaceAndGitAsync();
        var msg = (string.IsNullOrWhiteSpace(res.StdOut) ? res.StdErr : res.StdOut).Trim();
        TxtEditorStatus.Text = res.Success
            ? $"✓ Push complete ({_gitSnapshot.BranchName})"
            : $"! Push failed: {msg.Split('\n')[0]}";
    }

    private async void BtnGitStash_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        var res = await ForgeGitService.StashPushAsync(_gitSnapshot.RepoRoot);
        await RefreshWorkspaceAndGitAsync();
        var msg = (res.Success ? res.StdOut : res.StdErr).Trim();
        TxtEditorStatus.Text = res.Success
            ? $"⊟ Stashed changes: {msg.Split('\n')[0]}"
            : $"! Stash failed: {msg.Split('\n')[0]}";
    }

    private async void BtnGitPop_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        var res = await ForgeGitService.StashPopAsync(_gitSnapshot.RepoRoot);
        await RefreshWorkspaceAndGitAsync();
        var msg = (res.Success ? res.StdOut : res.StdErr).Trim();
        TxtEditorStatus.Text = res.Success
            ? "⊞ Popped latest stash."
            : $"! Stash pop failed: {msg.Split('\n')[0]}";
    }

    private async void BtnGitCommit_Click(object sender, RoutedEventArgs e)
    {
        if (_gitSnapshot is null || !_gitSnapshot.IsGitRepo) return;
        var msg = TxtCommitMsg.Text.Trim();
        if (string.IsNullOrWhiteSpace(msg))
        {
            TxtEditorStatus.Text = "! Enter a commit message first.";
            return;
        }
        var res = await ForgeGitService.CommitAsync(_gitSnapshot.RepoRoot, msg);
        if (res.Success)
        {
            TxtCommitMsg.Text = "";
            await RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"✓ Committed: {msg}";
        }
        else
        {
            TxtEditorStatus.Text = $"! Commit failed: {(string.IsNullOrWhiteSpace(res.StdErr) ? res.StdOut : res.StdErr).Trim()}";
        }
    }

    private void BtnToggleLineEnding_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is null) return;
        ActiveTab.LineEnding = ActiveTab.LineEnding == "\r\n" ? "\n" : "\r\n";
        ActiveTab.IsDirty = true;
        RenderTabStrip();
        UpdateFooterBadges($"Line ending set to {(ActiveTab.LineEnding == "\r\n" ? "CRLF" : "LF")}.");
    }

    private void BtnToggleBom_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is null) return;
        ActiveTab.HasUtf8Bom = !ActiveTab.HasUtf8Bom;
        ActiveTab.IsDirty = true;
        RenderTabStrip();
        UpdateFooterBadges($"Encoding set to {(ActiveTab.HasUtf8Bom ? "UTF-8 with BOM" : "UTF-8 (no BOM)")}.");
    }

    private void BtnRunPs7_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell7, isPython: false);
    private void BtnRunPs51_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell51, isPython: false);
    private void BtnRunPy_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell7, isPython: true);

    // ------------------------------------------------------------------
    // FORGE FILE TREE RIGHT-CLICK CONTEXT MENU & DRAG-IN SUPPORT
    // ------------------------------------------------------------------
    private void FileTreeView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = FindVisualAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (item is not null)
        {
            item.IsSelected = true;
            item.Focus();
        }
        else if (FileTreeView.SelectedItem is TreeViewItem prev)
        {
            prev.IsSelected = false;
        }
    }

    private void FileTreeView_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        TreeContextMenu.Items.Clear();

        var selectedItem = FileTreeView.SelectedItem as TreeViewItem;
        var targetPath = selectedItem?.Tag as string;

        if (string.IsNullOrWhiteSpace(targetPath) || (!File.Exists(targetPath) && !Directory.Exists(targetPath)))
        {
            // Right-clicked empty tree background -> workspace root actions
            BuildFolderContextMenu(_workspaceRoot, isRoot: true);
            return;
        }

        if (Directory.Exists(targetPath))
            BuildFolderContextMenu(targetPath, isRoot: false);
        else
            BuildFileContextMenu(targetPath);
    }

    private void BuildFileContextMenu(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var dir = Path.GetDirectoryName(filePath) ?? _workspaceRoot;

        AddTreeMenuItem("⚒ Open in Forge Tab", () => OpenFile(filePath));

        if (_gitSnapshot?.IsGitRepo == true)
        {
            bool untracked = _gitSnapshot.BadgeByFullPath.TryGetValue(filePath, out var b) && b == "?";
            AddTreeMenuItem("⎇ View Live Git Diff", () => _ = ShowFileDiffAsync(filePath, untracked));
        }

        if (ext is ".ps1" or ".psm1")
        {
            TreeContextMenu.Items.Add(new Separator());
            AddTreeMenuItem("▶ Run in PowerShell 7", () =>
                RunScriptRequested?.Invoke(this, (TerminalProfileKind.PowerShell7, dir, $"& '{filePath.Replace("'", "''")}'", $"Ω {fileName}")));
            AddTreeMenuItem("▶ Run in PowerShell 5.1", () =>
                RunScriptRequested?.Invoke(this, (TerminalProfileKind.PowerShell51, dir, $"& '{filePath.Replace("'", "''")}'", $"PS5.1 {fileName}")));
        }
        else if (ext == ".py")
        {
            TreeContextMenu.Items.Add(new Separator());
            AddTreeMenuItem("▶ Run Python Script", () =>
                RunScriptRequested?.Invoke(this, (TerminalProfileKind.PowerShell7, dir, $"python '{filePath.Replace("'", "''")}'", $"Py {fileName}")));
        }
        else if (ext is ".bat" or ".cmd")
        {
            TreeContextMenu.Items.Add(new Separator());
            AddTreeMenuItem("▶ Run Batch Script", () =>
                RunScriptRequested?.Invoke(this, (TerminalProfileKind.PowerShell7, dir, $"& '{filePath.Replace("'", "''")}'", $"BAT {fileName}")));
        }

        TreeContextMenu.Items.Add(new Separator());
        AddTreeMenuItem("✎ Rename...", () => RenamePath(filePath, isDir: false));
        AddTreeMenuItem("📋 Copy Full Path", () => CopyToClipboard(filePath, "Copied full path."));
        AddTreeMenuItem("📋 Copy Relative Path", () =>
            CopyToClipboard(Path.GetRelativePath(_workspaceRoot, filePath).Replace('\\', '/'), "Copied relative path."));
        AddTreeMenuItem("📂 Reveal in Windows Explorer", () => RevealInWindowsExplorer(filePath, isDir: false));

        TreeContextMenu.Items.Add(new Separator());
        AddTreeMenuItem("🗑 Delete File", () => DeletePath(filePath, isDir: false));
    }

    private void BuildFolderContextMenu(string folderPath, bool isRoot)
    {
        AddTreeMenuItem("+ New File...", () => CreateNewFileIn(folderPath));
        AddTreeMenuItem("+ New Folder...", () => CreateNewFolderIn(folderPath));

        TreeContextMenu.Items.Add(new Separator());
        if (!isRoot)
            AddTreeMenuItem("⚒ Set as Forge Workspace Root", () => OpenWorkspaceFolder(folderPath));
        AddTreeMenuItem("Ω Open PowerShell 7 Here", () =>
            RunScriptRequested?.Invoke(this, (TerminalProfileKind.PowerShell7, folderPath, "", $"Ω {Path.GetFileName(folderPath.TrimEnd('\\'))}")));

        TreeContextMenu.Items.Add(new Separator());
        if (!isRoot)
            AddTreeMenuItem("✎ Rename Folder...", () => RenamePath(folderPath, isDir: true));
        AddTreeMenuItem("📋 Copy Folder Path", () => CopyToClipboard(folderPath, "Copied folder path."));
        AddTreeMenuItem("📂 Reveal in Windows Explorer", () => RevealInWindowsExplorer(folderPath, isDir: true));

        if (!isRoot)
        {
            TreeContextMenu.Items.Add(new Separator());
            AddTreeMenuItem("🗑 Delete Folder", () => DeletePath(folderPath, isDir: true));
        }
    }

    private void AddTreeMenuItem(string header, Action action)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => action();
        TreeContextMenu.Items.Add(mi);
    }

    private void CreateNewFileIn(string folderPath)
    {
        var name = ForgePromptDialog.Show(this, "⚒ New File in Forge", $"Create a new file inside '{Path.GetFileName(folderPath.TrimEnd('\\'))}':", "script.ps1");
        if (string.IsNullOrWhiteSpace(name)) return;

        var fullPath = Path.Combine(folderPath, name);
        try
        {
            if (File.Exists(fullPath))
            {
                OpenFile(fullPath);
                TxtEditorStatus.Text = $"Opened existing file '{name}'.";
                return;
            }
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(fullPath, "");
            OpenFile(fullPath);
            _ = RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"☆ Created '{name}'.";
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"! Could not create file: {ex.Message}";
        }
    }

    private void CreateNewFolderIn(string folderPath)
    {
        var name = ForgePromptDialog.Show(this, "⚒ New Folder", $"Create a subfolder inside '{Path.GetFileName(folderPath.TrimEnd('\\'))}':", "new-folder");
        if (string.IsNullOrWhiteSpace(name)) return;

        try
        {
            Directory.CreateDirectory(Path.Combine(folderPath, name));
            _ = RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"☆ Created folder '{name}'.";
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"! Could not create folder: {ex.Message}";
        }
    }

    private void RenamePath(string oldPath, bool isDir)
    {
        var oldName = Path.GetFileName(oldPath.TrimEnd('\\'));
        var newName = ForgePromptDialog.Show(this, isDir ? "⚒ Rename Folder" : "⚒ Rename File", $"Rename '{oldName}' to:", oldName);
        if (string.IsNullOrWhiteSpace(newName) || newName.Equals(oldName, StringComparison.Ordinal)) return;

        var parent = Path.GetDirectoryName(oldPath.TrimEnd('\\'));
        if (string.IsNullOrWhiteSpace(parent)) return;
        var newPath = Path.Combine(parent, newName);

        try
        {
            if (isDir)
                Directory.Move(oldPath, newPath);
            else
                File.Move(oldPath, newPath);

            // Keep any open Forge tab synced to the renamed path!
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (!isDir && string.Equals(_tabs[i].FilePath, oldPath, StringComparison.OrdinalIgnoreCase))
                {
                    _tabs[i].FilePath = newPath;
                    _tabs[i].Highlighting = ResolveHighlighting(newPath);
                    if (i == _activeTabIndex)
                        CodeEditor.SyntaxHighlighting = _tabs[i].Highlighting;
                }
                else if (isDir && _tabs[i].FilePath is { Length: > 0 } tp &&
                         tp.StartsWith(oldPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    _tabs[i].FilePath = newPath.TrimEnd('\\') + tp[oldPath.TrimEnd('\\').Length..];
                }
            }

            RenderTabStrip();
            _ = RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"☆ Renamed '{oldName}' → '{newName}'.";
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"! Rename failed: {ex.Message}";
        }
    }

    private void DeletePath(string targetPath, bool isDir)
    {
        var name = Path.GetFileName(targetPath.TrimEnd('\\'));
        var ans = MessageBox.Show(
            $"Permanently delete {(isDir ? "folder" : "file")} '{name}'?",
            "Møthership Ω Forge — Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (ans != MessageBoxResult.Yes) return;

        try
        {
            if (isDir)
                Directory.Delete(targetPath, recursive: true);
            else
                File.Delete(targetPath);

            // Close open tab if it pointed to the deleted file
            var openIdx = _tabs.FindIndex(t => string.Equals(t.FilePath, targetPath, StringComparison.OrdinalIgnoreCase));
            if (openIdx >= 0)
            {
                _tabs[openIdx].IsDirty = false;
                CloseTab(openIdx);
            }

            _ = RefreshWorkspaceAndGitAsync();
            TxtEditorStatus.Text = $"✓ Deleted '{name}'.";
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"! Delete failed: {ex.Message}";
        }
    }

    private void CopyToClipboard(string text, string statusMsg)
    {
        try
        {
            Clipboard.SetText(text);
            TxtEditorStatus.Text = $"☆ {statusMsg}";
        }
        catch { }
    }

    private static void RevealInWindowsExplorer(string path, bool isDir)
    {
        try
        {
            if (isDir)
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private void ForgeSurface_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.Any(p => File.Exists(p) || Directory.Exists(p)))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void ForgeSurface_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;

        e.Handled = true;
        foreach (var p in paths)
        {
            if (File.Exists(p))
                OpenFile(p);
            else if (Directory.Exists(p))
                OpenWorkspaceFolder(p);
        }
    }

    private static T? FindVisualAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void RunWith(TerminalProfileKind runtime, bool isPython)
    {
        var tab = ActiveTab;
        if (tab is null) return;

        if (!string.IsNullOrWhiteSpace(tab.FilePath) && tab.IsDirty)
            SaveCurrentFile();

        string targetPath;
        if (!string.IsNullOrWhiteSpace(tab.FilePath) && File.Exists(tab.FilePath))
        {
            targetPath = tab.FilePath;
        }
        else
        {
            var ext = isPython ? ".py" : ".ps1";
            targetPath = Path.Combine(Path.GetTempPath(), $"mship_scratch{ext}");
            EditorDocumentHelper.Save(targetPath, tab.Document.Text, !isPython && runtime == TerminalProfileKind.PowerShell51, "\r\n");
        }

        var dir = Path.GetDirectoryName(targetPath) ?? _workspaceRoot;
        var esc = targetPath.Replace("'", "''");
        var cmd = isPython ? $"python '{esc}'" : $"& '{esc}'";
        var title = isPython ? $"Py {Path.GetFileName(targetPath)}" : $"Ω {Path.GetFileName(targetPath)}";

        RunScriptRequested?.Invoke(this, (runtime, dir, cmd, title));
    }
}
