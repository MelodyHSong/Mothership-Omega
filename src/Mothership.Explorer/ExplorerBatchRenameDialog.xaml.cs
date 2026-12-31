using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Mothership.Explorer;

public partial class ExplorerBatchRenameDialog : Window
{
    private readonly List<ExplorerEntry> _entries;
    public List<ExplorerFileOps.BatchRenamePlanItem> CurrentPlan { get; private set; } = [];

    public ExplorerBatchRenameDialog(IEnumerable<ExplorerEntry> entries)
    {
        InitializeComponent();
        _entries = entries.ToList();
        TxtHeaderCount.Text = $"  •  {_entries.Count} selected item(s)";
        Loaded += (_, _) =>
        {
            TxtFind.Focus();
            RebuildPreview();
        };
    }

    private void RebuildPreview()
    {
        if (!IsLoaded) return;

        int start = int.TryParse(TxtNumStart.Text.Trim(), out var s) ? s : 1;
        int pad = int.TryParse(TxtNumPad.Text.Trim(), out var p) ? Math.Clamp(p, 1, 6) : 3;

        var opt = new ExplorerFileOps.BatchRenameOptions(
            FindText: TxtFind.Text,
            ReplaceText: TxtReplace.Text,
            UseRegex: ChkRegex.IsChecked == true,
            CaseSensitive: ChkCaseSensitive.IsChecked == true,
            Prefix: TxtPrefix.Text,
            Suffix: TxtSuffix.Text,
            NumberMode: (ComboNumberMode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "None",
            StartNumber: start,
            NumberPad: pad,
            NumberSeparator: TxtNumSep.Text,
            CaseMode: (ComboCaseMode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Keep",
            SpaceMode: (ComboSpaceMode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Keep",
            IncludeExtension: ChkIncludeExt.IsChecked == true);

        CurrentPlan = ExplorerFileOps.BuildBatchRenamePlan(_entries, opt);
        PreviewList.ItemsSource = CurrentPlan;

        int changed = CurrentPlan.Count(x => x.IsChanged && !x.HasError);
        int errs = CurrentPlan.Count(x => x.HasError);
        TxtSummary.Text = errs > 0
            ? $"⚠ {errs} conflict/error(s) — fix before applying ({changed} ready)"
            : $"✓ {changed} of {CurrentPlan.Count} item(s) will be renamed";
        BtnApply.IsEnabled = changed > 0 && errs == 0;
    }

    private void Rule_Changed(object sender, RoutedEventArgs e) => RebuildPreview();

    private void BtnReset_Click(object sender, RoutedEventArgs e)
    {
        TxtFind.Text = "";
        TxtReplace.Text = "";
        ChkRegex.IsChecked = false;
        ChkCaseSensitive.IsChecked = false;
        TxtPrefix.Text = "";
        TxtSuffix.Text = "";
        ComboNumberMode.SelectedIndex = 0;
        TxtNumStart.Text = "1";
        TxtNumPad.Text = "3";
        TxtNumSep.Text = "_";
        ComboCaseMode.SelectedIndex = 0;
        ComboSpaceMode.SelectedIndex = 0;
        ChkIncludeExt.IsChecked = false;
        RebuildPreview();
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}
