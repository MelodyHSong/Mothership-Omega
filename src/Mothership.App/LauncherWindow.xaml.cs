using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Mothership.Win32;

namespace Mothership.App;

public partial class LauncherWindow : Window
{
    private readonly LauncherCatalog _catalog;

    public LauncherWindow(LauncherCatalog catalog)
    {
        InitializeComponent();
        _catalog = catalog;
    }

    public void Summon()
    {
        SearchBox.Text = string.Empty;
        RefreshResults();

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

    private void RefreshResults()
    {
        var matches = _catalog.Search(SearchBox.Text);
        ResultsList.ItemsSource = matches;
        if (matches.Count > 0)
            ResultsList.SelectedIndex = 0;
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        RefreshResults();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (ResultsList.Items.Count > 0)
            {
                ResultsList.SelectedIndex = (ResultsList.SelectedIndex + 1) % ResultsList.Items.Count;
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (ResultsList.Items.Count > 0)
            {
                ResultsList.SelectedIndex = ResultsList.SelectedIndex <= 0
                    ? ResultsList.Items.Count - 1
                    : ResultsList.SelectedIndex - 1;
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            LaunchSelected();
            e.Handled = true;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        LaunchSelected();
    }

    private void LaunchSelected()
    {
        if (ResultsList.SelectedItem is not LauncherEntry entry)
            return;

        Hide();
        try
        {
            _catalog.ExecuteAndRecord(entry);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not launch '{entry.Title}':\n{ex.Message}", "Møthership Ω", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible)
            Hide();
    }
}
