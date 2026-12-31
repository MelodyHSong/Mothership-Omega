using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Mothership.App;

public partial class PrismBayView : UserControl
{
    private readonly List<PrismRecipeStep> _recipe = [];
    private bool _suppressBake;

    public PrismBayView()
    {
        InitializeComponent();
        RenderOperationsPalette("");
        RenderRecipe();
    }

    private void RenderOperationsPalette(string query)
    {
        OperationsPanel.Children.Clear();
        var q = query.Trim();

        var filtered = string.IsNullOrEmpty(q)
            ? PrismChefEngine.Catalog
            : PrismChefEngine.Catalog.Where(o =>
                o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                o.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                o.Description.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var group in filtered.GroupBy(o => o.Category))
        {
            OperationsPanel.Children.Add(new TextBlock
            {
                Text = group.Key.ToUpperInvariant(),
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
                Margin = new Thickness(3, 7, 2, 3),
            });

            foreach (var op in group)
            {
                var captured = op;
                var btn = new Button
                {
                    Content = new TextBlock
                    {
                        Text = $"+ {op.Name}",
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    },
                    Style = (Style)Resources["PrBtn"],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 0, 3),
                    ToolTip = op.Description,
                };
                btn.Click += (_, _) => AddStep(captured);
                OperationsPanel.Children.Add(btn);
            }
        }
    }

    private void AddStep(PrismOpDescriptor op, string? p1 = null, string? p2 = null)
    {
        _recipe.Add(new PrismRecipeStep
        {
            Op = op,
            Param1 = p1 ?? op.Param1Default,
            Param2 = p2 ?? op.Param2Default,
        });
        RenderRecipe();
        if (ChkAutoBake.IsChecked == true) BakeNow();
    }

    private void RenderRecipe()
    {
        TxtRecipeHeader.Text = $"RECIPE CHAIN ({_recipe.Count})";
        RecipePanel.Children.Clear();

        if (_recipe.Count == 0)
        {
            RecipePanel.Children.Add(new TextBlock
            {
                Text = "Click any operation on the left (e.g. JSON Prettify, AES-256-GCM Encrypt, From Base64, HTML Tidy) to add steps to your CyberChef pipeline.",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 8, 4, 4),
            });
            return;
        }

        for (int i = 0; i < _recipe.Count; i++)
        {
            int idx = i;
            var step = _recipe[i];

            var card = new Border
            {
                Background = (Brush)Application.Current.Resources[step.Enabled ? "BrushPanelElevated" : "BrushCanvas"],
                BorderBrush = (Brush)Application.Current.Resources[step.Enabled ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Opacity = step.Enabled ? 1.0 : 0.55,
            };

            var stack = new StackPanel();
            var hdr = new DockPanel();

            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Right);

            Button Mini(string txt, Action act, string tip)
            {
                var b = new Button
                {
                    Content = txt,
                    Style = (Style)Resources["PrBtn"],
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4, 1, 4, 1),
                    FontSize = 9.5,
                    ToolTip = tip,
                };
                b.Click += (_, _) => act();
                return b;
            }

            if (idx > 0) btns.Children.Add(Mini("↑", () => MoveStep(idx, -1), "Move step up"));
            if (idx + 1 < _recipe.Count) btns.Children.Add(Mini("↓", () => MoveStep(idx, +1), "Move step down"));
            btns.Children.Add(Mini(step.Enabled ? "●" : "○", () => { step.Enabled = !step.Enabled; RenderRecipe(); if (ChkAutoBake.IsChecked == true) BakeNow(); }, "Toggle step enabled"));
            btns.Children.Add(Mini("✕", () => { _recipe.RemoveAt(idx); RenderRecipe(); if (ChkAutoBake.IsChecked == true) BakeNow(); }, "Remove step"));
            hdr.Children.Add(btns);

            hdr.Children.Add(new TextBlock
            {
                Text = $"{idx + 1}. {step.Op.Name}",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(hdr);

            if (!string.IsNullOrEmpty(step.Op.Param1Label))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = step.Op.Param1Label,
                    FontSize = 9.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    Margin = new Thickness(0, 5, 0, 2),
                });
                var tb1 = new TextBox
                {
                    Text = step.Param1,
                    Background = (Brush)Application.Current.Resources["BrushCanvas"],
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                    FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                    FontSize = 10.5,
                    Padding = new Thickness(6, 3, 6, 3),
                };
                tb1.TextChanged += (_, _) => { step.Param1 = tb1.Text; if (ChkAutoBake.IsChecked == true) BakeNow(); };
                stack.Children.Add(tb1);
            }

            if (!string.IsNullOrEmpty(step.Op.Param2Label))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = step.Op.Param2Label,
                    FontSize = 9.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    Margin = new Thickness(0, 5, 0, 2),
                });
                var tb2 = new TextBox
                {
                    Text = step.Param2,
                    Background = (Brush)Application.Current.Resources["BrushCanvas"],
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                    FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                    FontSize = 10.5,
                    Padding = new Thickness(6, 3, 6, 3),
                };
                tb2.TextChanged += (_, _) => { step.Param2 = tb2.Text; if (ChkAutoBake.IsChecked == true) BakeNow(); };
                stack.Children.Add(tb2);
            }

            card.Child = stack;
            RecipePanel.Children.Add(card);
        }
    }

    private void MoveStep(int idx, int delta)
    {
        int target = idx + delta;
        if (target < 0 || target >= _recipe.Count) return;
        (_recipe[idx], _recipe[target]) = (_recipe[target], _recipe[idx]);
        RenderRecipe();
        if (ChkAutoBake.IsChecked == true) BakeNow();
    }

    private void BakeNow()
    {
        if (_suppressBake) return;
        var res = PrismChefEngine.Bake(TxtInput.Text, _recipe);
        TxtOutput.Text = res.Output;
        if (res.Success)
        {
            TxtOutputHeader.Text = $"BAKED OUTPUT  ({res.Output.Length:N0} chars)";
            TxtBakeStatus.Text = $"✓ Baked {res.StepsExecuted} step(s) in {res.ElapsedMs:0.0} ms";
            TxtBakeStatus.Foreground = (Brush)Application.Current.Resources["BrushSuccess"];
        }
        else
        {
            TxtOutputHeader.Text = "BAKED OUTPUT  (ERROR)";
            TxtBakeStatus.Text = $"⚠ {res.Error}";
            TxtBakeStatus.Foreground = (Brush)Application.Current.Resources["BrushDanger"];
        }
    }

    private void TxtOpFilter_TextChanged(object sender, TextChangedEventArgs e) => RenderOperationsPalette(TxtOpFilter.Text);
    private void TxtInput_TextChanged(object sender, TextChangedEventArgs e) { if (ChkAutoBake.IsChecked == true) BakeNow(); }
    private void ChkAutoBake_Click(object sender, RoutedEventArgs e) { if (ChkAutoBake.IsChecked == true) BakeNow(); }
    private void BtnBakeNow_Click(object sender, RoutedEventArgs e) => BakeNow();

    private void BtnClearRecipe_Click(object sender, RoutedEventArgs e)
    {
        _recipe.Clear();
        RenderRecipe();
        BakeNow();
    }

    private void ComboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var tag = (ComboPresets.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (string.IsNullOrEmpty(tag)) return;

        _suppressBake = true;
        _recipe.Clear();
        switch (tag)
        {
            case "aes_enc":
                if (PrismChefEngine.FindOp("aes_enc") is { } ae) _recipe.Add(new PrismRecipeStep { Op = ae, Param1 = "" });
                break;
            case "aes_dec":
                if (PrismChefEngine.FindOp("aes_dec") is { } ad) _recipe.Add(new PrismRecipeStep { Op = ad, Param1 = "" });
                break;
            case "jwt":
                if (PrismChefEngine.FindOp("jwt_dec") is { } jw) _recipe.Add(new PrismRecipeStep { Op = jw });
                break;
            case "json_tidy":
                if (PrismChefEngine.FindOp("json_sort") is { } js) _recipe.Add(new PrismRecipeStep { Op = js });
                break;
            case "b64_gz":
                if (PrismChefEngine.FindOp("gzip_dec") is { } gz) _recipe.Add(new PrismRecipeStep { Op = gz });
                break;
            case "sha256":
                if (PrismChefEngine.FindOp("sha256") is { } sh) _recipe.Add(new PrismRecipeStep { Op = sh });
                break;
            case "gen_pass":
                if (PrismChefEngine.FindOp("gen_pass") is { } gp) _recipe.Add(new PrismRecipeStep { Op = gp, Param1 = "24" });
                break;
        }
        ComboPresets.SelectedIndex = 0;
        _suppressBake = false;
        RenderRecipe();
        BakeNow();
    }

    private void BtnLoadInput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Load Text / Code File into Prism" };
        if (dlg.ShowDialog() == true)
        {
            TxtInput.Text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
            BakeNow();
        }
    }

    private void BtnPasteInput_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                TxtInput.Text = Clipboard.GetText();
                BakeNow();
            }
        }
        catch { }
    }

    private void BtnClearInput_Click(object sender, RoutedEventArgs e) => TxtInput.Text = "";

    private void BtnSwapOutput_Click(object sender, RoutedEventArgs e)
    {
        TxtInput.Text = TxtOutput.Text;
        BakeNow();
    }

    private void BtnCopyOutput_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(TxtOutput.Text))
        {
            Clipboard.SetText(TxtOutput.Text);
            TxtBakeStatus.Text = "📋 Copied baked output to clipboard";
        }
    }

    private void BtnSaveOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Title = "Save Prism Output", FileName = "prism-output.txt" };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, TxtOutput.Text, new UTF8Encoding(false));
            TxtBakeStatus.Text = $"💾 Saved → {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && File.Exists(files[0]))
        {
            try
            {
                TxtInput.Text = File.ReadAllText(files[0], Encoding.UTF8);
                BakeNow();
            }
            catch { }
            e.Handled = true;
        }
    }
}
