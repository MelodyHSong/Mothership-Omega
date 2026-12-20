using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Mothership.App;

public partial class QuickLookWindow : Window
{
    private string? _currentPath;
    private readonly Action<string> _promoteToInspector;
    private readonly Action<string> _openInForge;

    public QuickLookWindow(Action<string> promoteToInspector, Action<string> openInForge)
    {
        InitializeComponent();
        _promoteToInspector = promoteToInspector;
        _openInForge = openInForge;
        PeekViewer.OpenInForgeRequested += (_, file) =>
        {
            HideAndSilence();
            _openInForge(file);
        };
    }

    public void PeekFile(string filePath, Window owner)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

        // Pressing Space on the same already-open file toggles Quick Peek closed
        if (IsVisible && string.Equals(_currentPath, filePath, StringComparison.OrdinalIgnoreCase))
        {
            HideAndSilence();
            return;
        }

        if (Owner is null && owner.IsLoaded)
            Owner = owner;

        _currentPath = Path.GetFullPath(filePath);
        TxtQuickFile.Text = Path.GetFileName(_currentPath);
        TxtQuickFile.ToolTip = _currentPath;
        PeekViewer.OpenFile(_currentPath);

        if (!IsVisible)
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Show();
        }
        Activate();
        Focus();
    }

    public void UpdateIfOpen(string filePath)
    {
        if (!IsVisible || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        if (string.Equals(_currentPath, filePath, StringComparison.OrdinalIgnoreCase)) return;
        _currentPath = Path.GetFullPath(filePath);
        TxtQuickFile.Text = Path.GetFileName(_currentPath);
        TxtQuickFile.ToolTip = _currentPath;
        PeekViewer.OpenFile(_currentPath);
    }

    public void HideAndSilence()
    {
        PeekViewer.CloseAsset();
        _currentPath = null;
        Hide();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void BtnPromoteInspector_Click(object sender, RoutedEventArgs e)
    {
        var path = _currentPath;
        HideAndSilence();
        if (!string.IsNullOrWhiteSpace(path))
            _promoteToInspector(path);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => HideAndSilence();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;

        if (e.Key is Key.Escape or Key.Space)
        {
            HideAndSilence();
            e.Handled = true;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        PeekViewer.Dispose();
        base.OnClosing(e);
    }
}
