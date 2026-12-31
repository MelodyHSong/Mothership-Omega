using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Mothership.Capture;

public sealed class AlchemyQueueItem : INotifyPropertyChanged
{
    private string _resultText = "Pending";
    private string _status = "Queued";

    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public required string OrigSizeText { get; init; }
    public string OutputPath { get; set; } = "";

    public string ResultText
    {
        get => _resultText;
        set { _resultText = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public partial class AlchemyBayView : UserControl
{
    private readonly ObservableCollection<AlchemyQueueItem> _items = [];
    private string? _lastOutputDir;

    public event EventHandler<string>? OpenDirectoryInExplorerRequested;

    public AlchemyBayView()
    {
        InitializeComponent();
        QueueList.ItemsSource = _items;
    }

    public void EnqueuePaths(IEnumerable<string> paths)
    {
        var existing = _items.Select(x => x.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0;

        foreach (var raw in paths)
        {
            if (Directory.Exists(raw))
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(raw))
                    {
                        if (ImageAlchemyService.IsSupportedImage(f) && existing.Add(f))
                        {
                            AddItem(f);
                            added++;
                        }
                    }
                }
                catch { }
            }
            else if (File.Exists(raw) && ImageAlchemyService.IsSupportedImage(raw) && existing.Add(raw))
            {
                AddItem(raw);
                added++;
            }
        }

        if (added > 0)
            TxtStatus.Text = $"Queued {_items.Count} image(s) ready to transmute";
    }

    private void AddItem(string filePath)
    {
        var fi = new FileInfo(filePath);
        _items.Add(new AlchemyQueueItem
        {
            FullPath = fi.FullName,
            Name = fi.Name,
            OrigSizeText = ImageAlchemyService.FormatBytes(fi.Length),
        });
    }

    private AlchemyOptions ReadOptions()
    {
        int w = int.TryParse(TxtCustomW.Text.Trim(), out var cw) ? cw : 1024;
        int h = int.TryParse(TxtCustomH.Text.Trim(), out var ch) ? ch : 1024;
        int rot = int.TryParse((ComboRotate.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out var r) ? r : 0;

        return new AlchemyOptions(
            OutputFormat: (ComboFormat.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "PNG",
            JpegQuality: (int)Math.Round(SliderJpgQual.Value),
            ResizeMode: (ComboResize.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Keep",
            CustomMaxWidth: w,
            CustomMaxHeight: h,
            StripMetadata: ChkStripExif.IsChecked == true,
            Grayscale: ChkGrayscale.IsChecked == true,
            InvertColors: ChkInvert.IsChecked == true,
            FlipHorizontal: ChkFlipH.IsChecked == true,
            RotateDegrees: rot,
            OutputDirectory: TxtOutDir.Text.Trim());
    }

    private async void BtnRunAlchemy_Click(object sender, RoutedEventArgs e)
    {
        if (_items.Count == 0)
        {
            TxtStatus.Text = "Add images or drop a folder first!";
            return;
        }

        var opt = ReadOptions();
        BtnRunAlchemy.IsEnabled = false;
        BatchProgress.Value = 0;
        int ok = 0, fail = 0;
        int total = _items.Count;

        for (int i = 0; i < total; i++)
        {
            var item = _items[i];
            item.Status = "Working...";
            var res = await Task.Run(() => ImageAlchemyService.ProcessOne(item.FullPath, opt));
            if (res.Success)
            {
                ok++;
                item.OutputPath = res.OutputPath;
                item.ResultText = $"{res.Message} • {ImageAlchemyService.FormatBytes(res.NewBytes)}";
                item.Status = "✓ Done";
                _lastOutputDir = Path.GetDirectoryName(res.OutputPath);
            }
            else
            {
                fail++;
                item.ResultText = res.Message;
                item.Status = "✕ Error";
            }
            BatchProgress.Value = (i + 1) * 100.0 / total;
        }

        BtnRunAlchemy.IsEnabled = true;
        BtnOpenOut.IsEnabled = !string.IsNullOrWhiteSpace(_lastOutputDir) && Directory.Exists(_lastOutputDir);
        TxtStatus.Text = fail == 0
            ? $"🧪 Transmuted {ok} image(s) cleanly!"
            : $"🧪 Completed: {ok} succeeded, {fail} failed";
    }

    private void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Images / Textures for Alchemy",
            Multiselect = true,
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.ico|All Files|*.*",
        };
        if (dlg.ShowDialog() == true)
            EnqueuePaths(dlg.FileNames);
    }

    private void BtnAddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Folder of Images / Textures" };
        if (dlg.ShowDialog() == true)
            EnqueuePaths([dlg.FolderName]);
    }

    private void BtnPickOutDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose Output Folder" };
        if (dlg.ShowDialog() == true)
            TxtOutDir.Text = dlg.FolderName;
    }

    private void BtnOpenOut_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_lastOutputDir) && Directory.Exists(_lastOutputDir))
            OpenDirectoryInExplorerRequested?.Invoke(this, _lastOutputDir);
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        _items.Clear();
        BatchProgress.Value = 0;
        TxtStatus.Text = "Queue cleared — drop images or folders here";
    }

    private void SliderJpgQual_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtJpgQual is not null)
            TxtJpgQual.Text = $"{e.NewValue:0}%";
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            EnqueuePaths(paths);
            e.Handled = true;
        }
    }
}
