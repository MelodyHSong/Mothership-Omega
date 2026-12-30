using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Mothership.App;

public partial class HolodeckPopoutWindow : Window
{
    public event EventHandler? DockBackRequested;
    private bool _closingForDock;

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

    public void CloseForDock()
    {
        _closingForDock = true;
        DetachHolodeck();
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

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
