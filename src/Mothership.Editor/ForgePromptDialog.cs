using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Mothership.Editor;

/// <summary>
/// Sleek cosmic dark modal input dialog for Forge file/folder creation and renaming.
/// </summary>
internal sealed class ForgePromptDialog : Window
{
    private readonly TextBox _input;

    public string ResultText => _input.Text.Trim();

    public ForgePromptDialog(string title, string prompt, string initialValue = "")
    {
        Title = title;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var res = Application.Current?.Resources;
        var bg = res?["BrushCanvasOpaque"] as Brush ?? new SolidColorBrush(Color.FromRgb(18, 20, 30));
        var panelElev = res?["BrushPanelElevated"] as Brush ?? new SolidColorBrush(Color.FromRgb(28, 34, 48));
        var accent = res?["BrushAccentPrimary"] as Brush ?? new SolidColorBrush(Color.FromRgb(94, 214, 198));
        var subtle = res?["BrushBorderSubtle"] as Brush ?? new SolidColorBrush(Color.FromRgb(60, 72, 88));
        var fg = res?["BrushTextPrimary"] as Brush ?? Brushes.White;
        var muted = res?["BrushTextSecondary"] as Brush ?? Brushes.LightGray;
        var darkInk = res?["BrushCanvasOpaque"] as Brush ?? Brushes.Black;
        var mono = res?["FontMono"] as FontFamily ?? new FontFamily("Cascadia Code");
        var ui = res?["FontUi"] as FontFamily ?? new FontFamily("Segoe UI Variable");

        var root = new Border
        {
            Background = bg,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16),
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = mono,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = accent,
            Margin = new Thickness(0, 0, 0, 6),
        });

        stack.Children.Add(new TextBlock
        {
            Text = prompt,
            FontFamily = ui,
            FontSize = 11.5,
            Foreground = muted,
            Margin = new Thickness(0, 0, 0, 10),
            TextWrapping = TextWrapping.Wrap,
        });

        _input = new TextBox
        {
            Text = initialValue,
            Background = panelElev,
            Foreground = fg,
            CaretBrush = accent,
            BorderBrush = subtle,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            FontFamily = mono,
            FontSize = 12,
        };
        stack.Children.Add(_input);

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
        };

        var cancelBtn = new Button
        {
            Content = "Cancel",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 0),
            Background = panelElev,
            Foreground = fg,
            BorderBrush = subtle,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };

        var okBtn = new Button
        {
            Content = "Confirm",
            Padding = new Thickness(14, 5, 14, 5),
            Background = accent,
            Foreground = darkInk,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
        };
        okBtn.Click += (_, _) => { DialogResult = true; Close(); };

        btnRow.Children.Add(cancelBtn);
        btnRow.Children.Add(okBtn);
        stack.Children.Add(btnRow);

        root.Child = stack;
        Content = root;

        Loaded += (_, _) =>
        {
            _input.Focus();
            // Select filename stem without extension for effortless renaming
            var dotIdx = initialValue.LastIndexOf('.');
            if (dotIdx > 0 && !initialValue.StartsWith('.'))
                _input.Select(0, dotIdx);
            else
                _input.SelectAll();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { DialogResult = true; Close(); e.Handled = true; }
            else if (e.Key == Key.Escape) { DialogResult = false; Close(); e.Handled = true; }
        };
    }

    public static string? Show(DependencyObject ownerElement, string title, string prompt, string initialValue = "")
    {
        var dlg = new ForgePromptDialog(title, prompt, initialValue)
        {
            Owner = Window.GetWindow(ownerElement),
        };
        return dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ResultText)
            ? dlg.ResultText
            : null;
    }
}
