using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Mothership.Win32;

namespace Mothership.App;

public partial class LauncherWindow : Window
{
    private readonly LauncherCatalog _catalog;
    private CancellationTokenSource? _searchCts;
    private bool _suppressTextChanged;
    private bool _allowClose;

    public LauncherWindow(LauncherCatalog catalog)
    {
        InitializeComponent();
        _catalog = catalog;
        Closing += (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    public void Summon()
    {
        _searchCts?.Cancel();
        _suppressTextChanged = true;
        SearchBox.Text = string.Empty;
        _suppressTextChanged = false;

        // Instant render from cached RAM snapshot (zero disk / SQLite / WASAPI latency)
        ApplyMatches(_catalog.Search(string.Empty, includeFileSearch: false));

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

        // Refresh audio devices, notes, routines, and docked projects asynchronously off UI thread
        _ = _catalog.RefreshSnapshotAsync().ContinueWith(_ =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsVisible)
                    TriggerSearch(SearchBox.Text);
            });
        });
    }

    private void ApplyMatches(List<LauncherEntry> matches)
    {
        ResultsList.ItemsSource = matches;
        if (matches.Count > 0)
            ResultsList.SelectedIndex = 0;
    }

    private void TriggerSearch(string query)
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        var token = cts.Token;

        // Phase 1 (< 1ms, purely in-RAM): smart calc/color/unit/shell + cached apps/bays/notes/routines
        var fastMatches = _catalog.Search(query, includeFileSearch: false);
        ApplyMatches(fastMatches);

        // Phase 2 (background thread, 45ms debounce): append Everything/Index file hits without blocking typing
        var trimmed = query.Trim();
        if (trimmed.Length < 2 || trimmed.StartsWith('>') || trimmed.StartsWith('='))
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(45, token);
                if (token.IsCancellationRequested) return;
                var fullMatches = _catalog.Search(query, includeFileSearch: true);
                if (token.IsCancellationRequested) return;
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested && IsVisible && SearchBox.Text == query)
                        ApplyMatches(fullMatches);
                }, System.Windows.Threading.DispatcherPriority.Background);
            }
            catch (OperationCanceledException) { }
            catch { }
        }, token);
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_suppressTextChanged) return;
        TriggerSearch(SearchBox.Text);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _searchCts?.Cancel();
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

        _searchCts?.Cancel();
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
        _searchCts?.Cancel();
        if (IsVisible)
            Hide();
    }
}
