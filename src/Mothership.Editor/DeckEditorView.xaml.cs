using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Highlighting;
using Microsoft.Win32;
using Mothership.Core;
using Mothership.PowerShell;

namespace Mothership.Editor;

public partial class DeckEditorView : UserControl
{
    private string? _currentFilePath;
    private bool _hasUtf8Bom;
    private string _lineEnding = "\r\n";
    private DateTime _lastKnownWriteUtc;
    private bool _isDirty;
    private bool _suppressDirty;

    public Func<string>? GetActiveThemePath { get; set; }
    public Func<string>? GetWidgetConfigPath { get; set; }

    public event EventHandler<(TerminalProfileKind Runtime, string Directory, string Command, string TabTitle)>? RunScriptRequested;
    public event EventHandler<string>? FileSaved;

    public DeckEditorView()
    {
        InitializeComponent();
        CodeEditor.Options.IndentationSize = 4;
        CodeEditor.Options.ConvertTabsToSpaces = true;
    }

    public void OpenFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;

        try
        {
            var doc = EditorDocumentHelper.Load(filePath);
            _suppressDirty = true;
            _currentFilePath = doc.FilePath;
            _hasUtf8Bom = doc.HasUtf8Bom;
            _lineEnding = doc.LineEnding;
            _lastKnownWriteUtc = doc.LastWriteUtc;
            _isDirty = false;

            CodeEditor.IsReadOnly = doc.IsReadOnlyTail;
            CodeEditor.Text = doc.Content;
            CodeEditor.SyntaxHighlighting = ResolveHighlighting(filePath);
            _suppressDirty = false;

            UpdateHeaderAndBadges(doc.Notice ?? $"Loaded {Path.GetFileName(filePath)}");
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"Could not open file: {ex.Message}";
        }
    }

    public bool SaveCurrentFile()
    {
        if (CodeEditor.IsReadOnly)
        {
            TxtEditorStatus.Text = "Read-only large-file tail preview cannot be overwritten.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_currentFilePath))
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save Script or Config",
                Filter = "Scripts & Config|*.ps1;*.psm1;*.py;*.json;*.md;*.txt|All Files|*.*",
                InitialDirectory = MothershipPaths.Root,
            };
            if (dlg.ShowDialog() != true)
                return false;
            _currentFilePath = dlg.FileName;
        }

        // External file-change guard
        if (File.Exists(_currentFilePath))
        {
            var diskWriteUtc = File.GetLastWriteTimeUtc(_currentFilePath);
            if (_lastKnownWriteUtc != default && Math.Abs((diskWriteUtc - _lastKnownWriteUtc).TotalSeconds) > 1.5)
            {
                var ans = MessageBox.Show(
                    $"'{Path.GetFileName(_currentFilePath)}' was modified outside the editor.\n\nOverwrite disk version anyway?",
                    "Møthership Ω Editor — External Change Detected",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes)
                    return false;
            }
        }

        try
        {
            _lastKnownWriteUtc = EditorDocumentHelper.Save(_currentFilePath, CodeEditor.Text, _hasUtf8Bom, _lineEnding);
            _isDirty = false;
            UpdateHeaderAndBadges($"☆ Saved {Path.GetFileName(_currentFilePath)} ({DateTime.Now:HH:mm:ss})");
            FileSaved?.Invoke(this, _currentFilePath);
            return true;
        }
        catch (Exception ex)
        {
            TxtEditorStatus.Text = $"Save error: {ex.Message}";
            return false;
        }
    }

    private static IHighlightingDefinition? ResolveHighlighting(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".json")
            return HighlightingManager.Instance.GetDefinition("JavaScript");
        if (ext is ".xaml" or ".csproj" or ".manifest")
            return HighlightingManager.Instance.GetDefinition("XML");
        if (ext is ".ps1" or ".psm1" or ".psd1")
            return HighlightingManager.Instance.GetDefinition("PowerShell");
        return HighlightingManager.Instance.GetDefinitionByExtension(ext);
    }

    private void UpdateHeaderAndBadges(string? statusMsg = null)
    {
        var name = string.IsNullOrWhiteSpace(_currentFilePath) ? "Untitled" : Path.GetFileName(_currentFilePath);
        TxtFileName.Text = _isDirty ? $"● {name}" : name;
        BtnToggleLineEnding.Content = _lineEnding == "\r\n" ? "CRLF" : "LF";
        BtnToggleBom.Content = _hasUtf8Bom ? "UTF-8 BOM" : "UTF-8";
        if (statusMsg is not null)
            TxtEditorStatus.Text = statusMsg;
    }

    private void CodeEditor_TextChanged(object? sender, EventArgs e)
    {
        if (_suppressDirty) return;
        if (!_isDirty)
        {
            _isDirty = true;
            UpdateHeaderAndBadges();
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SaveCurrentFile();
            e.Handled = true;
        }
    }

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Script, Theme, or Config",
            Filter = "Scripts & Config|*.ps1;*.psm1;*.py;*.json;*.cs;*.xaml;*.md;*.txt;*.bat|All Files|*.*",
            InitialDirectory = MothershipPaths.Root,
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

    private void BtnToggleLineEnding_Click(object sender, RoutedEventArgs e)
    {
        _lineEnding = _lineEnding == "\r\n" ? "\n" : "\r\n";
        _isDirty = true;
        UpdateHeaderAndBadges($"Line ending set to {(_lineEnding == "\r\n" ? "CRLF" : "LF")}.");
    }

    private void BtnToggleBom_Click(object sender, RoutedEventArgs e)
    {
        _hasUtf8Bom = !_hasUtf8Bom;
        _isDirty = true;
        UpdateHeaderAndBadges($"Encoding set to {(_hasUtf8Bom ? "UTF-8 with BOM" : "UTF-8 (no BOM)")}.");
    }

    private void BtnRunPs7_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell7, isPython: false);
    private void BtnRunPs51_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell51, isPython: false);
    private void BtnRunPy_Click(object sender, RoutedEventArgs e) => RunWith(TerminalProfileKind.PowerShell7, isPython: true);

    private void RunWith(TerminalProfileKind runtime, bool isPython)
    {
        if (!string.IsNullOrWhiteSpace(_currentFilePath) && _isDirty)
            SaveCurrentFile();

        string targetPath;
        if (!string.IsNullOrWhiteSpace(_currentFilePath) && File.Exists(_currentFilePath))
        {
            targetPath = _currentFilePath;
        }
        else
        {
            var ext = isPython ? ".py" : ".ps1";
            targetPath = Path.Combine(Path.GetTempPath(), $"mship_scratch{ext}");
            EditorDocumentHelper.Save(targetPath, CodeEditor.Text, !isPython && runtime == TerminalProfileKind.PowerShell51, "\r\n");
        }

        var dir = Path.GetDirectoryName(targetPath) ?? MothershipPaths.Root;
        var esc = targetPath.Replace("'", "''");
        var cmd = isPython ? $"python '{esc}'" : $"& '{esc}'";
        var title = isPython ? $"Py {Path.GetFileName(targetPath)}" : $"Ω {Path.GetFileName(targetPath)}";

        RunScriptRequested?.Invoke(this, (runtime, dir, cmd, title));
    }
}
