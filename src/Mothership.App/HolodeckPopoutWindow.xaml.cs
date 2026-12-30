using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Mothership.Win32;

namespace Mothership.App;

public partial class HolodeckPopoutWindow : Window
{
    public event EventHandler? DockBackRequested;
    public event EventHandler<bool>? ClickThroughChanged;

    private bool _closingForDock;
    private bool _clickThrough;

    public bool IsClickThrough => _clickThrough;

    public HolodeckPopoutWindow()
    {
        InitializeComponent();
    }

    public void AttachHolodeck(HolodeckControl control)
    {
        PopoutHost.Content = control;
        UpdateTitle(control.CurrentTitle);
    }

    public void DetachHolodeck()
    {
        PopoutHost.Content = null;
    }

    public void UpdateTitle(string title)
    {
        var label = string.IsNullOrWhiteSpace(title) ? "📡 Holodeck" : $"📡 {title}";
        TxtPopoutTitle.Text = label;
        Title = label;
    }

    public void SetClickThrough(bool enabled)
    {
        _clickThrough = enabled;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
            DesktopWidgetWin32.SetWidgetClickThroughOnly(hwnd, enabled);

        BtnClickThrough.Content = enabled ? "🔓 Locked" : "🔒 Pass";
        BtnClickThrough.BorderBrush = (Brush)Application.Current.Resources[enabled ? "BrushWarmAlert" : "BrushBorderSubtle"];
        BtnClickThrough.Foreground = (Brush)Application.Current.Resources[enabled ? "BrushWarmAlert" : "BrushTextPrimary"];
        ClickThroughChanged?.Invoke(this, enabled);
    }

    public void CloseForDock()
    {
        if (_clickThrough) SetClickThrough(false);
        _closingForDock = true;
        DetachHolodeck();
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void SliderPopoutOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Opacity = Math.Clamp(e.NewValue, 0.45, 1.0);
        if (TxtOpacityPct is not null)
            TxtOpacityPct.Text = $"{Opacity * 100:0}%";
    }

    private void BtnClickThrough_Click(object sender, RoutedEventArgs e) => SetClickThrough(!_clickThrough);

    private void BtnPinTop_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        BtnPinTop.Content = Topmost ? "📌 Top" : "Unpinned";
        BtnPinTop.BorderBrush = (Brush)Application.Current.Resources[Topmost ? "BrushAccentPrimary" : "BrushBorderSubtle"];
        BtnPinTop.Foreground = (Brush)Application.Current.Resources[Topmost ? "BrushAccentPrimary" : "BrushTextSecondary"];
    }

    private void BtnDockBack_Click(object sender, RoutedEventArgs e) => DockBackRequested?.Invoke(this, EventArgs.Empty);
    private void BtnClose_Click(object sender, RoutedEventArgs e) => DockBackRequested?.Invoke(this, EventArgs.Empty);

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_closingForDock)
        {
            e.Cancel = true;
            DockBackRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
