using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Mothership.Core;

namespace Mothership.App;

public partial class PrismBayView : UserControl
{
    private readonly List<PrismRecipeStep> _recipe = [];
    private bool _suppressBake;
    private bool _codeUiReady;
    private string _codeFormat = "qr";
    private byte[]? _lastCodePng;
    private BitmapSource? _lastCodeBitmap;
    private string _lastCodeTerminal = "";

    public PrismBayView()
    {
        InitializeComponent();
        _codeUiReady = true;
        RenderOperationsPalette("");
        RenderRecipe();
        RegenerateCodePreview();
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
                Text = "Click any operation on the left (e.g. JSON Prettify, AES-256-GCM Encrypt, From Base64, HTML Tidy) to chain steps in your Prism pipeline.",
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

    // ------------------------------------------------------------------
    // QR CODE & BARCODE STUDIO (ZERO-DEPENDENCY PNG + TERMINAL)
    // ------------------------------------------------------------------
    private void BtnModePipeline_Click(object sender, RoutedEventArgs e) => SetPrismMode(codesMode: false);
    private void BtnModeCodes_Click(object sender, RoutedEventArgs e) => SetPrismMode(codesMode: true);

    private void SetPrismMode(bool codesMode)
    {
        PipelineGrid.Visibility = codesMode ? Visibility.Collapsed : Visibility.Visible;
        PipelineHeaderTools.Visibility = codesMode ? Visibility.Collapsed : Visibility.Visible;
        CodesGrid.Visibility = codesMode ? Visibility.Visible : Visibility.Collapsed;
        BtnModePipeline.Style = (Style)Resources[codesMode ? "PrBtn" : "PrAccentBtn"];
        BtnModeCodes.Style = (Style)Resources[codesMode ? "PrAccentBtn" : "PrBtn"];
        if (codesMode)
            RegenerateCodePreview();
    }

    private void BtnCodeFormat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string fmt })
        {
            _codeFormat = fmt;
            BtnCodeQr.Style = (Style)Resources[fmt == "qr" ? "PrAccentBtn" : "PrBtn"];
            BtnCode128.Style = (Style)Resources[fmt == "code128" ? "PrAccentBtn" : "PrBtn"];
            BtnCode39.Style = (Style)Resources[fmt == "code39" ? "PrAccentBtn" : "PrBtn"];
            RegenerateCodePreview();
        }
    }

    private void BtnCodeTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string sample })
        {
            TxtCodePayload.Text = sample;
            RegenerateCodePreview();
        }
    }

    private void CodeInput_Changed(object sender, TextChangedEventArgs e)
    {
        if (_codeUiReady) RegenerateCodePreview();
    }

    private void CodeOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_codeUiReady) RegenerateCodePreview();
    }

    private void SliderCodeScale_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_codeUiReady) return;
        TxtCodeScaleLabel.Text = $"{(int)Math.Round(SliderCodeScale.Value)} px/mod";
        RegenerateCodePreview();
    }

    private void RegenerateCodePreview()
    {
        if (!_codeUiReady) return;
        var payload = TxtCodePayload.Text ?? "";
        bool darkOnLight = ChkCodeLightBg.IsChecked != false;
        int scale = (int)Math.Round(SliderCodeScale.Value);

        TxtCodeError.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(payload))
        {
            ImgCodePreview.Source = null;
            _lastCodePng = null;
            _lastCodeBitmap = null;
            _lastCodeTerminal = "";
            TxtCodeMeta.Text = "";
            TxtCodeCaption.Text = "";
            TxtCodeTerminalPreview.Text = "";
            return;
        }

        try
        {
            byte[] png;
            string meta;
            string term;

            if (_codeFormat == "qr")
            {
                var qr = BarcodeQrEngine.EncodeQr(payload);
                int n = qr.GetLength(0);
                int ver = (n - 17) / 4;
                png = BarcodeQrEngine.EncodeQrPng(qr, modulePx: scale, quietModules: 4, darkOnLight: darkOnLight);
                term = BarcodeQrEngine.RenderQrTerminalHalfBlocks(qr, quietZone: 2, invertForDarkTerminal: true);
                meta = $"QR v{ver} ({n}×{n}) • {Encoding.UTF8.GetByteCount(payload)}B • PNG {png.Length:N0}B";
                TxtCodeCaption.Text = "";
            }
            else if (_codeFormat == "code128")
            {
                var single = payload.Replace("\r", "").Replace("\n", " ").Trim();
                var bars = BarcodeQrEngine.EncodeCode128B(single);
                int barPx = Math.Clamp(scale / 3, 2, 6);
                png = BarcodeQrEngine.EncodeBarcodePng(bars, modulePx: barPx, barHeightPx: 110, quietModules: 10, darkOnLight: darkOnLight);
                term = BarcodeQrEngine.RenderBarcodeTerminal(bars, rows: 4, invertForDarkTerminal: true);
                meta = $"Code 128B ({bars.Length} modules) • PNG {png.Length:N0}B";
                TxtCodeCaption.Text = single;
            }
            else
            {
                var single = payload.Replace("\r", "").Replace("\n", " ").Trim().ToUpperInvariant();
                var bars = BarcodeQrEngine.EncodeCode39(single);
                int barPx = Math.Clamp(scale / 3, 2, 6);
                png = BarcodeQrEngine.EncodeBarcodePng(bars, modulePx: barPx, barHeightPx: 110, quietModules: 10, darkOnLight: darkOnLight);
                term = BarcodeQrEngine.RenderBarcodeTerminal(bars, rows: 4, invertForDarkTerminal: true);
                meta = $"Code 39 ({bars.Length} modules) • PNG {png.Length:N0}B";
                TxtCodeCaption.Text = $"*{single.Trim('*')}*";
            }

            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(png))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
            }

            _lastCodePng = png;
            _lastCodeBitmap = bmp;
            _lastCodeTerminal = term;
            ImgCodePreview.Source = bmp;
            TxtCodeMeta.Text = meta;
            TxtCodeTerminalPreview.Text = term;
            TxtBakeStatus.Text = $"✓ Generated {meta}";
        }
        catch (Exception ex)
        {
            ImgCodePreview.Source = null;
            _lastCodePng = null;
            _lastCodeBitmap = null;
            TxtCodeError.Text = ex.Message;
            TxtCodeError.Visibility = Visibility.Visible;
            TxtBakeStatus.Text = "⚠ Code generation error";
        }
    }

    private void BtnCodeSavePng_Click(object sender, RoutedEventArgs e)
    {
        if (_lastCodePng is null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Save QR / Barcode PNG",
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"{_codeFormat}_{DateTime.Now:yyyyMMdd_HHmmss}.png",
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllBytes(dlg.FileName, _lastCodePng);
            TxtBakeStatus.Text = $"💾 Saved PNG → {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void BtnCodeCopyImage_Click(object sender, RoutedEventArgs e)
    {
        if (_lastCodeBitmap is null) return;
        try
        {
            Clipboard.SetImage(_lastCodeBitmap);
            TxtBakeStatus.Text = "📋 Copied crisp image to clipboard";
        }
        catch { }
    }

    private void BtnCodeCopyAscii_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_lastCodeTerminal)) return;
        try
        {
            Clipboard.SetText(_lastCodeTerminal);
            TxtBakeStatus.Text = "📋 Copied terminal block code to clipboard";
        }
        catch { }
    }
}
