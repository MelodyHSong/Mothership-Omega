using System.IO;
using System.Windows;
using System.Windows.Input;

namespace Mothership.Explorer;

public partial class ExplorerPromptDialog : Window
{
    private readonly string _directory;
    private readonly string? _originalName;
    private readonly bool _isDirectory;
    private readonly bool _selectStemOnly;

    public string EnteredName => InputBox.Text.Trim();
    public bool OpenInForgeAfterCreate => ChkOpenInForge.Visibility == Visibility.Visible && ChkOpenInForge.IsChecked == true;

    public ExplorerPromptDialog(
        string title,
        string subtitle,
        string initialValue,
        string directory,
        string confirmLabel = "Confirm",
        string? originalName = null,
        bool isDirectory = false,
        bool showOpenInForge = false,
        bool defaultOpenInForge = false)
    {
        InitializeComponent();
        _directory = directory;
        _originalName = originalName;
        _isDirectory = isDirectory;
        _selectStemOnly = !isDirectory;

        TxtTitle.Text = title;
        TxtSubtitle.Text = subtitle;
        BtnConfirm.Content = confirmLabel;
        InputBox.Text = initialValue;

        if (showOpenInForge)
        {
            ChkOpenInForge.Visibility = Visibility.Visible;
            ChkOpenInForge.IsChecked = defaultOpenInForge;
        }

        Loaded += (_, _) =>
        {
            InputBox.Focus();
            SelectInitialSpan();
            ValidateNow();
        };
    }

    private void SelectInitialSpan()
    {
        var text = InputBox.Text;
        if (string.IsNullOrEmpty(text)) return;

        if (_selectStemOnly)
        {
            int dot = text.LastIndexOf('.');
            if (dot > 0)
            {
                InputBox.Select(0, dot);
                return;
            }
        }
        InputBox.SelectAll();
    }

    private bool ValidateNow()
    {
        var name = InputBox.Text.Trim();
        var err = ExplorerFileOps.ValidateEntryName(name);
        if (err is null && !string.IsNullOrEmpty(_directory))
        {
            bool sameCaseInsensitive = _originalName is not null &&
                string.Equals(_originalName, name, StringComparison.OrdinalIgnoreCase);

            if (!sameCaseInsensitive)
            {
                var candidate = Path.Combine(_directory, name);
                if (File.Exists(candidate) || Directory.Exists(candidate))
                    err = $"'{name}' already exists in this folder.";
            }
        }

        if (err is not null)
        {
            TxtError.Text = err;
            TxtError.Visibility = Visibility.Visible;
            BtnConfirm.IsEnabled = false;
            return false;
        }

        TxtError.Visibility = Visibility.Collapsed;
        BtnConfirm.IsEnabled = true;
        return true;
    }

    private void InputBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (IsLoaded) ValidateNow();
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateNow()) return;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (ValidateNow())
            {
                DialogResult = true;
                Close();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}
