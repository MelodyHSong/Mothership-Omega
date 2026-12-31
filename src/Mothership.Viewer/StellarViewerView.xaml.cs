using System.Data;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Mothership.Core;
using Path = System.IO.Path;

namespace Mothership.Viewer;

public partial class StellarViewerView : UserControl, IDisposable
{
    private string? _currentFile;
    private string _currentMode = "WELCOME";
    private bool _hexOverride;
    private List<string> _siblingFiles = [];
    private int _siblingIndex = -1;

    // 3D viewport state
    private Mesh3DData? _currentMesh;
    private double _camYaw = 0.72;
    private double _camPitch = 0.38;
    private double _camDist = 5.4;
    private Point3D _camTarget = new(0, 0, 0);
    private bool _orbiting;
    private bool _panning;
    private bool _dollying;
    private Point _lastMouse;
    private string _materialPreset = "cosmic";
    private readonly DispatcherTimer _turntableTimer;
    private bool _telemetryVisible = true;
    private GridLength _lastTelemetryWidth = new(265);

    // Image inspector state
    private BitmapSource? _sourceBitmap;
    private byte[]? _rawBgra;
    private int _imgW, _imgH, _imgStride;
    private string _activeChannel = "RGBA";
    private string _lastHexColor = "";
    private double _imageZoom = 1.0;
    private bool _imageFitMode = true;
    private bool _imagePanning;
    private Point _imagePanStart;
    private double _imagePanStartH, _imagePanStartV;

    // Font studio state
    private FontFamily? _loadedFontFamily;
    private double _fontZoom = 1.0;

    // Audio player state
    private readonly MediaPlayer _audioPlayer = new();
    private readonly DispatcherTimer _audioTimer;
    private WavWaveformData? _waveform;
    private bool _audioPlaying;
    private bool _disposed;

    // Document / WebView2 state
    private static Task<CoreWebView2Environment>? _sharedDocEnvTask;
    private static readonly object DocEnvLock = new();
    private bool _docWebReady;
    private string _docPlainOrSourceText = "";
    private string? _docMappedFolder;

    public event EventHandler<string>? OpenInForgeRequested;

    public StellarViewerView()
    {
        InitializeComponent();

        _turntableTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _turntableTimer.Tick += (_, _) =>
        {
            if (!IsVisible || _currentMode != "3D" || _hexOverride) return;
            _camYaw += 0.015;
            UpdateCamera3D();
        };

        _audioTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _audioTimer.Tick += (_, _) => UpdateAudioPlayhead();
        _audioPlayer.MediaEnded += (_, _) =>
        {
            if (ChkAudioLoop.IsChecked == true)
            {
                _audioPlayer.Position = TimeSpan.Zero;
                _audioPlayer.Play();
            }
            else
            {
                _audioPlaying = false;
                BtnAudioPlayPause.Content = "▶ Play";
                _audioTimer.Stop();
            }
        };
    }

    public void OpenFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

        StopAudioInternal();
        _turntableTimer.Stop();
        _currentFile = Path.GetFullPath(filePath);
        _hexOverride = false;
        BtnHexToggle.Style = (Style)Resources["VwBtn"];
        BtnHexToggle.IsEnabled = true;
        BtnOpenForge.IsEnabled = true;
        BtnCloseAsset.IsEnabled = true;
        TxtFileName.Text = Path.GetFileName(_currentFile);
        TxtFileName.ToolTip = _currentFile;

        RefreshSiblingList(_currentFile);

        _currentMode = AssetInspectors.ClassifyFile(_currentFile);
        RenderCurrentMode();
    }

    public void CloseAsset()
    {
        StopAudioInternal();
        try { _audioPlayer.Close(); } catch { }
        _turntableTimer.Stop();

        _currentFile = null;
        _currentMode = "WELCOME";
        _hexOverride = false;
        _currentMesh = null;
        SceneRoot3D.Content = null;
        _sourceBitmap = null;
        _rawBgra = null;
        ImgPreview.Source = null;
        _waveform = null;
        _siblingFiles = [];
        _siblingIndex = -1;

        HideAllPanels();
        PanelWelcome.Visibility = Visibility.Visible;
        InspectorStack.Children.Clear();

        TxtModeBadge.Text = "READY";
        TxtFileName.Text = "Drop any 3D model, texture, font, audio, CSV, ZIP, or file";
        TxtFileName.ToolTip = null;

        BtnHexToggle.Style = (Style)Resources["VwBtn"];
        BtnHexToggle.IsEnabled = false;
        BtnOpenForge.IsEnabled = false;
        BtnCloseAsset.IsEnabled = false;
        BtnPrevFile.IsEnabled = false;
        BtnNextFile.IsEnabled = false;
    }

    private void RefreshSiblingList(string filePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                _siblingFiles = Directory.EnumerateFiles(dir)
                    .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                    .Take(500)
                    .ToList();
                _siblingIndex = _siblingFiles.FindIndex(f => f.Equals(filePath, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch
        {
            _siblingFiles = [];
            _siblingIndex = -1;
        }
        BtnPrevFile.IsEnabled = _siblingFiles.Count > 1;
        BtnNextFile.IsEnabled = _siblingFiles.Count > 1;
    }

    private void HideAllPanels()
    {
        PanelWelcome.Visibility = Visibility.Collapsed;
        Panel3D.Visibility = Visibility.Collapsed;
        PanelImage.Visibility = Visibility.Collapsed;
        PanelFont.Visibility = Visibility.Collapsed;
        PanelAudio.Visibility = Visibility.Collapsed;
        PanelCsv.Visibility = Visibility.Collapsed;
        PanelArchive.Visibility = Visibility.Collapsed;
        PanelTextHex.Visibility = Visibility.Collapsed;
        PanelWebDoc.Visibility = Visibility.Collapsed;
        PanelRtf.Visibility = Visibility.Collapsed;
        TextToolsBar.Visibility = Visibility.Collapsed;
    }

    private void RenderCurrentMode()
    {
        if (string.IsNullOrWhiteSpace(_currentFile) || !File.Exists(_currentFile)) return;
        HideAllPanels();
        InspectorStack.Children.Clear();

        var fi = new FileInfo(_currentFile);
        AddInspectorSection("FILE");
        AddInspectorRow("Name", fi.Name);
        AddInspectorRow("Size", AssetInspectors.FormatBytes(fi.Length));
        AddInspectorRow("Modified", fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));

        if (_hexOverride)
        {
            TxtModeBadge.Text = "HEX";
            PanelTextHex.Visibility = Visibility.Visible;
            TxtCodeHex.Text = AssetInspectors.BuildHexDump(_currentFile);
            return;
        }

        try
        {
            switch (_currentMode)
            {
                case "3D":
                    Load3DMode(_currentFile);
                    break;
                case "IMAGE":
                    LoadImageMode(_currentFile);
                    break;
                case "FONT":
                    LoadFontMode(_currentFile);
                    break;
                case "AUDIO":
                    LoadAudioMode(_currentFile);
                    break;
                case "MARKDOWN":
                    _ = LoadMarkdownModeAsync(_currentFile);
                    break;
                case "HTML":
                    _ = LoadHtmlOrSvgModeAsync(_currentFile);
                    break;
                case "PDF":
                    _ = LoadPdfModeAsync(_currentFile);
                    break;
                case "DOCUMENT":
                    _ = LoadRichDocumentModeAsync(_currentFile);
                    break;
                case "RTF":
                    LoadRtfMode(_currentFile);
                    break;
                case "CSV":
                    LoadCsvMode(_currentFile);
                    break;
                case "ARCHIVE":
                    LoadArchiveMode(_currentFile);
                    break;
                case "CODE":
                    LoadCodeMode(_currentFile);
                    break;
                default:
                    TxtModeBadge.Text = "HEX";
                    PanelTextHex.Visibility = Visibility.Visible;
                    TxtCodeHex.Text = AssetInspectors.BuildHexDump(_currentFile);
                    break;
            }
        }
        catch (Exception ex)
        {
            TxtModeBadge.Text = "HEX FALLBACK";
            PanelTextHex.Visibility = Visibility.Visible;
            TxtCodeHex.Text = $"[Preview note: {ex.Message}]\n\n" + AssetInspectors.BuildHexDump(_currentFile);
        }
    }

    // =========================================================================
    // 1. 3D MODEL STUDIO (WPF Direct3D Viewport3D)
    // =========================================================================
    private void Load3DMode(string filePath)
    {
        var mesh = Mesh3DParser.Load(filePath);
        _currentMesh = mesh;
        TxtModeBadge.Text = "3D MODEL";
        Panel3D.Visibility = Visibility.Visible;

        _camYaw = 0.72;
        _camPitch = 0.38;
        _camDist = 5.4;
        _camTarget = new Point3D(0, 0, 0);

        RebuildScene3D();
        UpdateCamera3D();
        if (Chk3DTurntable.IsChecked == true) _turntableTimer.Start();

        AddInspectorSection("3D GEOMETRY");
        AddInspectorRow("Format", mesh.FormatName);
        AddInspectorRow("Vertices", mesh.Vertices.Count.ToString("N0"));
        AddInspectorRow("Triangles", mesh.Triangles.Count.ToString("N0"));
        AddInspectorRow("Dimensions", $"{mesh.Dimensions.X:0.##} × {mesh.Dimensions.Y:0.##} × {mesh.Dimensions.Z:0.##}");
        if (mesh.UvCount > 0) AddInspectorRow("UV Coords", mesh.UvCount.ToString("N0"));
        if (mesh.NormalCount > 0) AddInspectorRow("Normals", mesh.NormalCount.ToString("N0"));

        foreach (var kv in mesh.Metadata)
            AddInspectorRow(kv.Key, kv.Value);

        if (mesh.Submeshes.Count > 0)
        {
            AddInspectorSection($"SUBMESHES ({mesh.Submeshes.Count})");
            foreach (var sm in mesh.Submeshes.Take(20))
                AddInspectorRow(sm.Name, $"{sm.TriangleCount:N0} tris");
        }
        if (mesh.Materials.Count > 0)
        {
            AddInspectorSection($"MATERIALS ({mesh.Materials.Count})");
            foreach (var m in mesh.Materials.Take(16))
                AddInspectorRow("•", m);
        }
        if (mesh.Textures.Count > 0)
        {
            AddInspectorSection($"TEXTURES ({mesh.Textures.Count})");
            foreach (var t in mesh.Textures.Take(16))
                AddInspectorRow(t.ExistsOnDisk ? "✓ Found" : "! Missing", t.FileName);
        }
        if (mesh.Bones.Count > 0)
        {
            AddInspectorSection($"BONES ({mesh.Bones.Count})");
            foreach (var b in mesh.Bones.Take(24))
                AddInspectorRow("•", b);
        }
        if (mesh.Animations.Count > 0)
        {
            AddInspectorSection($"ANIMATIONS ({mesh.Animations.Count})");
            foreach (var a in mesh.Animations.Take(12))
                AddInspectorRow("▶", a);
        }
    }

    private void RebuildScene3D()
    {
        var group = new Model3DGroup();

        // Cozy 3-point studio lighting with crisp facet separation
        group.Children.Add(new AmbientLight(Color.FromRgb(38, 46, 62)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(215, 228, 245), new Vector3D(-0.7, -1.0, -0.8)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(65, 145, 145), new Vector3D(0.9, 0.25, 0.6)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(125, 92, 185), new Vector3D(0.1, 0.7, -1.0)));

        if (_currentMesh is not null && _currentMesh.NormalizedVertices.Count > 0 && _currentMesh.Triangles.Count > 0)
        {
            var geom = new MeshGeometry3D();
            var verts = _currentMesh.NormalizedVertices;
            var tris = _currentMesh.Triangles;

            // Cap stride gracefully only on ultra-massive meshes (>120k tris) so UI stays 60fps
            int maxTris = 120_000;
            double stride = tris.Count > maxTris ? (double)tris.Count / maxTris : 1.0;
            int drawCount = Math.Min(tris.Count, maxTris);

            // Flat-shaded faceted positions so normals are always crisp even without smooth normals
            var positions = new Point3DCollection(drawCount * 3);
            var indices = new Int32Collection(drawCount * 3);

            int outIdx = 0;
            for (int i = 0; i < drawCount; i++)
            {
                var tri = tris[(int)(i * stride)];
                if (tri.A < 0 || tri.A >= verts.Count || tri.B < 0 || tri.B >= verts.Count || tri.C < 0 || tri.C >= verts.Count)
                    continue;
                var a = verts[tri.A];
                var b = verts[tri.B];
                var c = verts[tri.C];
                positions.Add(new Point3D(a.X, a.Y, a.Z));
                positions.Add(new Point3D(b.X, b.Y, b.Z));
                positions.Add(new Point3D(c.X, c.Y, c.Z));
                indices.Add(outIdx++);
                indices.Add(outIdx++);
                indices.Add(outIdx++);
            }

            positions.Freeze();
            indices.Freeze();
            geom.Positions = positions;
            geom.TriangleIndices = indices;
            geom.Freeze();

            Material mat = _materialPreset switch
            {
                "clay" => new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(215, 205, 195))),
                "holo" => new MaterialGroup
                {
                    Children =
                    {
                        new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(145, 94, 214, 198))),
                        new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(75, 167, 155, 255))),
                    },
                },
                _ => new MaterialGroup
                {
                    Children =
                    {
                        new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(124, 206, 202))),
                        new SpecularMaterial(new SolidColorBrush(Color.FromArgb(140, 240, 248, 255)), 48),
                    },
                },
            };

            var model = new GeometryModel3D(geom, mat) { BackMaterial = mat };
            group.Children.Add(model);
        }

        if (Chk3DGrid.IsChecked == true)
            group.Children.Add(BuildGroundGrid3D());

        SceneRoot3D.Content = group;
    }

    private static GeometryModel3D BuildGroundGrid3D()
    {
        var geom = new MeshGeometry3D();
        double y = -1.05;
        double half = 2.0;
        double thickness = 0.008;
        int lines = 9;
        double step = (half * 2.0) / (lines - 1);
        int idx = 0;

        for (int i = 0; i < lines; i++)
        {
            double pos = -half + i * step;
            AddQuad(geom, ref idx, new Point3D(-half, y, pos - thickness), new Point3D(half, y, pos - thickness), new Point3D(half, y, pos + thickness), new Point3D(-half, y, pos + thickness));
            AddQuad(geom, ref idx, new Point3D(pos - thickness, y, -half), new Point3D(pos + thickness, y, -half), new Point3D(pos + thickness, y, half), new Point3D(pos - thickness, y, half));
        }

        var mat = new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(75, 140, 175, 195)));
        return new GeometryModel3D(geom, mat) { BackMaterial = mat };
    }

    private static void AddQuad(MeshGeometry3D geom, ref int idx, Point3D p0, Point3D p1, Point3D p2, Point3D p3)
    {
        geom.Positions.Add(p0); geom.Positions.Add(p1); geom.Positions.Add(p2); geom.Positions.Add(p3);
        geom.TriangleIndices.Add(idx); geom.TriangleIndices.Add(idx + 1); geom.TriangleIndices.Add(idx + 2);
        geom.TriangleIndices.Add(idx); geom.TriangleIndices.Add(idx + 2); geom.TriangleIndices.Add(idx + 3);
        idx += 4;
    }

    private void UpdateCamera3D()
    {
        _camPitch = Math.Clamp(_camPitch, -1.48, 1.48);
        _camDist = Math.Clamp(_camDist, 0.5, 25.0);
        double x = _camTarget.X + _camDist * Math.Cos(_camPitch) * Math.Sin(_camYaw);
        double y = _camTarget.Y + _camDist * Math.Sin(_camPitch);
        double z = _camTarget.Z + _camDist * Math.Cos(_camPitch) * Math.Cos(_camYaw);
        Cam3D.Position = new Point3D(x, y, z);
        Cam3D.LookDirection = new Vector3D(_camTarget.X - x, _camTarget.Y - y, _camTarget.Z - z);
    }

    private void Viewport3D_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.Middle or MouseButton.Left or MouseButton.Right))
            return;

        ViewportHost.Focus();
        _lastMouse = e.GetPosition(ViewportHost);
        var mods = Keyboard.Modifiers;
        bool shift = mods.HasFlag(ModifierKeys.Shift);
        bool ctrl = mods.HasFlag(ModifierKeys.Control);

        // Blender-native navigation:
        //   MMB = Orbit, Shift+MMB = Pan, Ctrl+MMB = Dolly Zoom
        // Trackpad / 2-button fallback:
        //   Left = Orbit, Shift+Left or Right = Pan, Ctrl+Left = Dolly Zoom
        _dollying = ctrl && (e.ChangedButton is MouseButton.Middle or MouseButton.Left);
        _panning = !_dollying && (shift || e.ChangedButton == MouseButton.Right);
        _orbiting = !_dollying && !_panning;

        ViewportHost.CaptureMouse();
        e.Handled = true;
    }

    private void Viewport3D_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_orbiting && !_panning && !_dollying) return;
        _orbiting = false;
        _panning = false;
        _dollying = false;
        ViewportHost.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void Viewport3D_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_orbiting && !_panning && !_dollying) return;
        var cur = e.GetPosition(ViewportHost);
        double dx = cur.X - _lastMouse.X;
        double dy = cur.Y - _lastMouse.Y;
        _lastMouse = cur;

        if (_orbiting)
        {
            _camYaw -= dx * 0.009;
            _camPitch += dy * 0.009;
        }
        else if (_panning)
        {
            // True screen-space camera-right & camera-up vectors (works cleanly at any pitch, like Blender)
            double panScale = _camDist * 0.0019;
            var look = Cam3D.LookDirection;
            if (look.LengthSquared > 1e-9) look.Normalize();
            var right = Vector3D.CrossProduct(look, new Vector3D(0, 1, 0));
            if (right.LengthSquared < 1e-9) right = new Vector3D(1, 0, 0);
            else right.Normalize();
            var up = Vector3D.CrossProduct(right, look);
            up.Normalize();

            _camTarget = new Point3D(
                _camTarget.X - right.X * dx * panScale + up.X * dy * panScale,
                _camTarget.Y - right.Y * dx * panScale + up.Y * dy * panScale,
                _camTarget.Z - right.Z * dx * panScale + up.Z * dy * panScale);
        }
        else if (_dollying)
        {
            // Blender Ctrl+MMB vertical dolly zoom
            _camDist *= Math.Exp(dy * 0.012);
        }
        UpdateCamera3D();
    }

    private void Viewport3D_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _camDist *= e.Delta > 0 ? 0.88 : 1.14;
        UpdateCamera3D();
        e.Handled = true;
    }

    private void BtnCamIso_Click(object sender, RoutedEventArgs e) { _camYaw = 0.72; _camPitch = 0.38; _camDist = 5.4; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); }
    private void BtnCamFront_Click(object sender, RoutedEventArgs e) { _camYaw = 0.0; _camPitch = 0.0; _camDist = 5.4; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); }
    private void BtnCamRight_Click(object sender, RoutedEventArgs e) { _camYaw = Math.PI / 2; _camPitch = 0.0; _camDist = 5.4; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); }
    private void BtnCamTop_Click(object sender, RoutedEventArgs e) { _camYaw = 0.0; _camPitch = 1.45; _camDist = 5.4; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); }

    private void Btn3DMat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string preset }) return;
        _materialPreset = preset;
        var accent = (Style)Resources["VwAccentBtn"];
        var normal = (Style)Resources["VwBtn"];
        Btn3DMatCosmic.Style = preset == "cosmic" ? accent : normal;
        Btn3DMatClay.Style = preset == "clay" ? accent : normal;
        Btn3DMatHolo.Style = preset == "holo" ? accent : normal;
        RebuildScene3D();
    }

    private void Chk3DGrid_Click(object sender, RoutedEventArgs e) => RebuildScene3D();

    private void Chk3DTurntable_Click(object sender, RoutedEventArgs e)
    {
        if (Chk3DTurntable.IsChecked == true) _turntableTimer.Start();
        else _turntableTimer.Stop();
    }

    private void Btn3DSnapshot_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save 3D Viewport Snapshot",
            Filter = "PNG Image|*.png",
            FileName = $"{Path.GetFileNameWithoutExtension(_currentFile ?? "model")}_snapshot.png",
        };
        if (dlg.ShowDialog() != true) return;

        int w = Math.Max(320, (int)ViewportHost.ActualWidth);
        int h = Math.Max(240, (int)ViewportHost.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(MeshViewport);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(dlg.FileName);
        enc.Save(fs);
    }

    // =========================================================================
    // 2. IMAGE & TEXTURE INSPECTOR
    // =========================================================================
    private void LoadImageMode(string filePath)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.UriSource = new Uri(filePath, UriKind.Absolute);
        bmp.EndInit();
        bmp.Freeze();

        _sourceBitmap = bmp;
        _activeChannel = "RGBA";
        ApplyImageChannel("RGBA");
        ResetImageZoomToFit();

        TxtModeBadge.Text = "IMAGE";
        PanelImage.Visibility = Visibility.Visible;

        AddInspectorSection("TEXTURE TELEMETRY");
        AddInspectorRow("Dimensions", $"{bmp.PixelWidth} × {bmp.PixelHeight} px");
        AddInspectorRow("DPI", $"{bmp.DpiX:0} × {bmp.DpiY:0}");
        AddInspectorRow("Format", bmp.Format.ToString());
        AddInspectorRow("Aspect", bmp.PixelHeight > 0 ? $"{(double)bmp.PixelWidth / bmp.PixelHeight:0.##}:1" : "-");
    }

    private void ApplyImageChannel(string channel)
    {
        if (_sourceBitmap is null) return;
        _activeChannel = channel;
        var (display, raw, w, h, stride) = AssetInspectors.BuildChannelBitmap(_sourceBitmap, channel);
        _rawBgra = raw; _imgW = w; _imgH = h; _imgStride = stride;
        ImgPreview.Source = display;
    }

    private void BtnChannel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string ch })
            ApplyImageChannel(ch);
    }

    private void BtnImgBg_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string bg }) return;
        ImgCanvasBg.Background = bg switch
        {
            "black" => Brushes.Black,
            "white" => Brushes.White,
            "obsidian" => (Brush)Application.Current.Resources["BrushCanvas"],
            _ => (Brush)Resources["CheckerBrush"],
        };
    }

    private void ResetImageZoomToFit()
    {
        _imageFitMode = true;
        _imageZoom = 1.0;
        ImgPreview.Stretch = Stretch.Uniform;
        ImgPreview.Width = double.NaN;
        ImgPreview.Height = double.NaN;
        ImgZoomScale.ScaleX = 1.0;
        ImgZoomScale.ScaleY = 1.0;
        RenderOptions.SetBitmapScalingMode(ImgPreview, BitmapScalingMode.HighQuality);
        TxtImgZoom.Text = "Fit";
    }

    private void ApplyImageZoom(double zoom)
    {
        if (_sourceBitmap is null) return;
        _imageFitMode = false;
        _imageZoom = Math.Clamp(zoom, 0.15, 16.0);
        ImgPreview.Stretch = Stretch.Fill;
        ImgPreview.Width = _imgW;
        ImgPreview.Height = _imgH;
        ImgZoomScale.ScaleX = _imageZoom;
        ImgZoomScale.ScaleY = _imageZoom;
        RenderOptions.SetBitmapScalingMode(ImgPreview, _imageZoom >= 2.5 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        TxtImgZoom.Text = $"{Math.Round(_imageZoom * 100)}%";
    }

    private void BtnImgZoomFit_Click(object sender, RoutedEventArgs e) => ResetImageZoomToFit();

    private void BtnImgZoom100_Click(object sender, RoutedEventArgs e) => ApplyImageZoom(1.0);

    private void ImgScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _sourceBitmap is null)
            return;

        if (_imageFitMode && _imgW > 0 && ImgPreview.ActualWidth > 0)
            _imageZoom = ImgPreview.ActualWidth / _imgW;

        double factor = e.Delta > 0 ? 1.18 : (1.0 / 1.18);
        ApplyImageZoom(_imageZoom * factor);
        e.Handled = true;
    }

    private void ImgPreview_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_imageFitMode) return;
        _imagePanning = true;
        _imagePanStart = e.GetPosition(ImgScrollViewer);
        _imagePanStartH = ImgScrollViewer.HorizontalOffset;
        _imagePanStartV = ImgScrollViewer.VerticalOffset;
        ImgPreview.CaptureMouse();
    }

    private void ImgPreview_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_imagePanning) return;
        _imagePanning = false;
        ImgPreview.ReleaseMouseCapture();
    }

    private void ImgPreview_MouseMove(object sender, MouseEventArgs e)
    {
        if (_imagePanning && e.LeftButton == MouseButtonState.Pressed)
        {
            var cur = e.GetPosition(ImgScrollViewer);
            ImgScrollViewer.ScrollToHorizontalOffset(_imagePanStartH - (cur.X - _imagePanStart.X));
            ImgScrollViewer.ScrollToVerticalOffset(_imagePanStartV - (cur.Y - _imagePanStart.Y));
        }

        if (_rawBgra is null || ImgPreview.ActualWidth <= 0 || ImgPreview.ActualHeight <= 0) return;
        var pt = e.GetPosition(ImgPreview);
        int px = Math.Clamp((int)(pt.X / ImgPreview.ActualWidth * _imgW), 0, _imgW - 1);
        int py = Math.Clamp((int)(pt.Y / ImgPreview.ActualHeight * _imgH), 0, _imgH - 1);
        int off = py * _imgStride + px * 4;
        if (off + 3 >= _rawBgra.Length) return;

        byte b = _rawBgra[off], g = _rawBgra[off + 1], r = _rawBgra[off + 2], a = _rawBgra[off + 3];
        _lastHexColor = $"#{r:X2}{g:X2}{b:X2}";
        SwatchPixel.Background = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        TxtEyedropper.Text = $"({px}, {py})   {_lastHexColor}   RGBA({r}, {g}, {b}, {a})   [{_activeChannel}]  •  Ctrl+Wheel: Zoom  •  Right-click copies HEX";
    }

    private void ImgPreview_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_lastHexColor))
        {
            Clipboard.SetText(_lastHexColor);
            TxtEyedropper.Text = $"✓ Copied {_lastHexColor} to clipboard!";
        }
    }

    // =========================================================================
    // 3. FONT SPECIMEN & GLYPH STUDIO
    // =========================================================================
    private void LoadFontMode(string filePath)
    {
        var meta = FontSfntParser.Parse(filePath);
        TxtModeBadge.Text = "FONT";
        PanelFont.Visibility = Visibility.Visible;

        _loadedFontFamily = null;
        _fontZoom = 1.0;
        try
        {
            var dirUri = new Uri(Path.GetDirectoryName(filePath)!.TrimEnd('\\') + "\\", UriKind.Absolute);
            var families = Fonts.GetFontFamilies(dirUri, Path.GetFileName(filePath));
            _loadedFontFamily = families.FirstOrDefault() ?? new FontFamily(dirUri, $"./#{meta.FamilyName}");
        }
        catch { }

        RenderFontWaterfall();
        RenderFontGlyphGrid();

        AddInspectorSection("FONT METADATA");
        AddInspectorRow("Format", meta.FormatType);
        AddInspectorRow("Family", meta.FamilyName);
        AddInspectorRow("Subfamily", meta.SubfamilyName);
        foreach (var kv in meta.Names.Take(10))
            if (kv.Key is not ("Font Family" or "Font Subfamily" or "Preferred Family" or "Preferred Subfamily"))
                AddInspectorRow(kv.Key, kv.Value);

        if (meta.Metrics.Count > 0)
        {
            AddInspectorSection("SFNT METRICS");
            foreach (var kv in meta.Metrics)
                AddInspectorRow(kv.Key, kv.Value);
        }

        if (meta.Tables.Count > 0)
        {
            AddInspectorSection($"TABLES ({meta.Tables.Count})");
            foreach (var tb in meta.Tables.Take(18))
                AddInspectorRow(tb.Tag, $"{tb.Length:N0} B  ({tb.Checksum})");
        }
    }

    private void RenderFontWaterfall()
    {
        if (FontWaterfallPanel is null) return;
        FontWaterfallPanel.Children.Clear();
        var sample = string.IsNullOrWhiteSpace(TxtFontSpecimen.Text)
            ? "The quick brown fox jumps over the lazy dog 0123456789"
            : TxtFontSpecimen.Text;

        foreach (int baseSz in new[] { 12, 18, 26, 36, 52 })
        {
            double sz = Math.Round(baseSz * _fontZoom, 1);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var lbl = new TextBlock
            {
                Text = $"{sz:0}pt",
                Width = 42,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(lbl, Dock.Left);
            row.Children.Add(lbl);
            row.Children.Add(new TextBlock
            {
                Text = sample,
                FontFamily = _loadedFontFamily ?? (FontFamily)Application.Current.Resources["FontUi"],
                FontSize = sz,
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            FontWaterfallPanel.Children.Add(row);
        }
    }

    private void FontScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        _fontZoom = Math.Clamp(_fontZoom * (e.Delta > 0 ? 1.12 : (1.0 / 1.12)), 0.5, 2.5);
        RenderFontWaterfall();
        e.Handled = true;
    }

    private void TxtCodeHex_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        TxtCodeHex.FontSize = Math.Clamp(TxtCodeHex.FontSize + (e.Delta > 0 ? 1.0 : -1.0), 8.0, 28.0);
        e.Handled = true;
    }

    private void RenderFontGlyphGrid()
    {
        FontGlyphGrid.Children.Clear();
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*()_+-=[]{}|;:',.<>/?☆✦✿Ωø";
        var ff = _loadedFontFamily ?? (FontFamily)Application.Current.Resources["FontUi"];
        foreach (char ch in chars)
        {
            var s = ch.ToString();
            var btn = new Button
            {
                Content = s,
                Width = 34,
                Height = 34,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                FontFamily = ff,
                FontSize = 16,
                Style = (Style)Resources["VwBtn"],
                ToolTip = $"U+{(int)ch:X4} — Click to copy '{s}'",
            };
            btn.Click += (_, _) => Clipboard.SetText(s);
            FontGlyphGrid.Children.Add(btn);
        }
    }

    private void TxtFontSpecimen_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_currentMode == "FONT") RenderFontWaterfall();
    }

    private void BtnFontPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string txt })
            TxtFontSpecimen.Text = txt;
    }

    // =========================================================================
    // 4. AUDIO WAVEFORM & PLAYER
    // =========================================================================
    private void LoadAudioMode(string filePath)
    {
        TxtModeBadge.Text = "AUDIO";
        PanelAudio.Visibility = Visibility.Visible;

        _waveform = Path.GetExtension(filePath).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            ? AssetInspectors.ParseWavWaveform(filePath)
            : null;

        _audioPlayer.Open(new Uri(filePath, UriKind.Absolute));
        _audioPlayer.Volume = SliderAudioVol.Value;
        BtnAudioPlayPause.Content = "▶ Play";
        _audioPlaying = false;

        RenderWaveform();

        AddInspectorSection("AUDIO TELEMETRY");
        AddInspectorRow("Format", Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant());
        if (_waveform is not null)
        {
            AddInspectorRow("Sample Rate", $"{_waveform.SampleRate:N0} Hz");
            AddInspectorRow("Channels", _waveform.Channels == 1 ? "Mono (1)" : $"Stereo ({_waveform.Channels})");
            AddInspectorRow("Bit Depth", $"{_waveform.BitsPerSample}-bit PCM");
            AddInspectorRow("Duration", _waveform.Duration.ToString(@"mm\:ss\.f"));
            AddInspectorRow("Peak Level", $"{_waveform.PeakDbfs:0.1} dBFS");
        }
    }

    private void RenderWaveform()
    {
        WaveformCanvas.Children.Clear();
        double w = WaveformCanvas.ActualWidth;
        double h = WaveformCanvas.ActualHeight;
        if (w < 20 || h < 20) return;

        double midY = h * 0.5;
        var accent = (Brush)Application.Current.Resources["BrushAccentPrimary"];
        var muted = (Brush)Application.Current.Resources["BrushBorderSubtle"];

        WaveformCanvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = midY, Y2 = midY, Stroke = muted, StrokeThickness = 1 });

        var peaks = _waveform?.Peaks ?? Enumerable.Range(0, 120).Select(i => 0.18 + 0.35 * Math.Abs(Math.Sin(i * 0.17))).ToArray();
        double barW = Math.Max(2.0, (w / peaks.Length) - 1.5);

        double progress = 0.0;
        if (_audioPlayer.NaturalDuration.HasTimeSpan && _audioPlayer.NaturalDuration.TimeSpan.TotalSeconds > 0.01)
            progress = Math.Clamp(_audioPlayer.Position.TotalSeconds / _audioPlayer.NaturalDuration.TimeSpan.TotalSeconds, 0, 1);

        var playedBrush = (Brush)Application.Current.Resources["BrushWarmAlert"];

        for (int i = 0; i < peaks.Length; i++)
        {
            double x = (double)i / peaks.Length * w;
            double barH = Math.Max(3.0, peaks[i] * (h * 0.84));
            var rect = new Rectangle
            {
                Width = barW,
                Height = barH,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = ((double)i / peaks.Length <= progress) ? playedBrush : accent,
                Opacity = ((double)i / peaks.Length <= progress) ? 0.95 : 0.55,
            };
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, midY - barH * 0.5);
            WaveformCanvas.Children.Add(rect);
        }

        double headX = progress * w;
        WaveformCanvas.Children.Add(new Line { X1 = headX, X2 = headX, Y1 = 4, Y2 = h - 4, Stroke = playedBrush, StrokeThickness = 2 });
    }

    private void UpdateAudioPlayhead()
    {
        if (!_audioPlaying) return;
        var pos = _audioPlayer.Position;
        var dur = _audioPlayer.NaturalDuration.HasTimeSpan ? _audioPlayer.NaturalDuration.TimeSpan : (_waveform?.Duration ?? TimeSpan.Zero);
        TxtAudioTime.Text = $"{pos:mm\\:ss} / {dur:mm\\:ss}";
        RenderWaveform();
    }

    private void WaveformCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_currentMode == "AUDIO") RenderWaveform();
    }

    private void WaveformCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (WaveformCanvas.ActualWidth <= 0 || !_audioPlayer.NaturalDuration.HasTimeSpan) return;
        double frac = Math.Clamp(e.GetPosition(WaveformCanvas).X / WaveformCanvas.ActualWidth, 0, 1);
        _audioPlayer.Position = TimeSpan.FromSeconds(_audioPlayer.NaturalDuration.TimeSpan.TotalSeconds * frac);
        UpdateAudioPlayhead();
    }

    private void BtnAudioPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_audioPlaying)
        {
            _audioPlayer.Pause();
            _audioPlaying = false;
            BtnAudioPlayPause.Content = "▶ Play";
            _audioTimer.Stop();
        }
        else
        {
            _audioPlayer.Play();
            _audioPlaying = true;
            BtnAudioPlayPause.Content = "⏸ Pause";
            _audioTimer.Start();
        }
    }

    private void BtnAudioStop_Click(object sender, RoutedEventArgs e) => StopAudioInternal();

    private void StopAudioInternal()
    {
        _audioTimer.Stop();
        _audioPlaying = false;
        try { _audioPlayer.Stop(); } catch { }
        if (BtnAudioPlayPause is not null) BtnAudioPlayPause.Content = "▶ Play";
    }

    private void SliderAudioVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _audioPlayer.Volume = e.NewValue;
    }

    // =========================================================================
    // 5. CSV / ARCHIVE / CODE MODES
    // =========================================================================
    private void LoadCsvMode(string filePath)
    {
        var csv = AssetInspectors.ParseCsv(filePath);
        TxtModeBadge.Text = "CSV TABLE";
        PanelCsv.Visibility = Visibility.Visible;

        var dt = new DataTable();
        for (int i = 0; i < csv.Headers.Count; i++)
        {
            var colName = string.IsNullOrWhiteSpace(csv.Headers[i]) ? $"Col{i + 1}" : csv.Headers[i];
            if (dt.Columns.Contains(colName)) colName = $"{colName}_{i + 1}";
            dt.Columns.Add(colName);
        }
        foreach (var row in csv.Rows) dt.Rows.Add(row);
        PanelCsv.ItemsSource = dt.DefaultView;

        AddInspectorSection("DATA TABLE");
        AddInspectorRow("Columns", csv.Headers.Count.ToString());
        AddInspectorRow("Preview Rows", csv.Rows.Count.ToString("N0") + (csv.Truncated ? "+" : ""));
    }

    private void LoadArchiveMode(string filePath)
    {
        var entries = AssetInspectors.InspectZip(filePath);
        TxtModeBadge.Text = "ARCHIVE";
        PanelArchive.Visibility = Visibility.Visible;
        PanelArchive.ItemsSource = entries;

        AddInspectorSection("ZIP ARCHIVE");
        AddInspectorRow("Entries", entries.Count.ToString("N0"));
    }

    private void LoadCodeMode(string filePath)
    {
        TxtModeBadge.Text = Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant();
        PanelTextHex.Visibility = Visibility.Visible;
        if (Path.GetExtension(filePath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            TextToolsBar.Visibility = Visibility.Visible;

        var raw = File.ReadAllText(filePath, Encoding.UTF8);
        const int maxChars = 180_000;
        TxtCodeHex.Text = raw.Length > maxChars ? raw[..maxChars] + "\n\n... [truncated for preview — open in Forge for full edit]" : raw;

        int lines = raw.Count(c => c == '\n') + 1;
        AddInspectorSection("TEXT / CODE");
        AddInspectorRow("Lines", lines.ToString("N0"));
        AddInspectorRow("Characters", raw.Length.ToString("N0"));
    }

    private void BtnPrettifyJson_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(TxtCodeHex.Text);
            TxtCodeHex.Text = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch { }
    }

    // =========================================================================
    // INSPECTOR & NAVIGATION HELPERS
    // =========================================================================
    private void AddInspectorSection(string title)
    {
        InspectorStack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["BrushAccentSecondary"],
            Margin = new Thickness(0, InspectorStack.Children.Count == 0 ? 0 : 10, 0, 4),
        });
    }

    private void AddInspectorRow(string key, string val)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 1.5, 0, 1.5) };
        var k = new TextBlock
        {
            Text = key,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            Margin = new Thickness(0, 0, 8, 0),
        };
        DockPanel.SetDock(k, Dock.Left);
        dp.Children.Add(k);
        dp.Children.Add(new TextBlock
        {
            Text = val,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = val,
        });
        InspectorStack.Children.Add(dp);
    }

    private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Asset in Inspector",
            Filter = "All Supported Assets|*.fbx;*.obj;*.stl;*.glb;*.gltf;*.ply;*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.ico;*.svg;*.ttf;*.otf;*.woff;*.wav;*.mp3;*.flac;*.ogg;*.pdf;*.docx;*.odt;*.epub;*.rtf;*.md;*.markdown;*.html;*.htm;*.csv;*.tsv;*.zip;*.json;*.txt;*.cs;*.py;*.ps1|Documents & Web|*.pdf;*.docx;*.odt;*.epub;*.rtf;*.md;*.markdown;*.html;*.htm;*.svg|3D & Textures|*.fbx;*.obj;*.stl;*.glb;*.gltf;*.ply;*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|All Files|*.*",
        };
        if (dlg.ShowDialog() == true)
            OpenFile(dlg.FileName);
    }

    private void BtnPrevFile_Click(object sender, RoutedEventArgs e)
    {
        if (_siblingFiles.Count < 2) return;
        _siblingIndex = (_siblingIndex - 1 + _siblingFiles.Count) % _siblingFiles.Count;
        OpenFile(_siblingFiles[_siblingIndex]);
    }

    private void BtnNextFile_Click(object sender, RoutedEventArgs e)
    {
        if (_siblingFiles.Count < 2) return;
        _siblingIndex = (_siblingIndex + 1) % _siblingFiles.Count;
        OpenFile(_siblingFiles[_siblingIndex]);
    }

    private void BtnHexToggle_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentFile)) return;
        _hexOverride = !_hexOverride;
        BtnHexToggle.Style = (Style)Resources[_hexOverride ? "VwAccentBtn" : "VwBtn"];
        RenderCurrentMode();
    }

    private void BtnOpenForge_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_currentFile))
            OpenInForgeRequested?.Invoke(this, _currentFile);
    }

    private void BtnCloseAsset_Click(object sender, RoutedEventArgs e) => CloseAsset();

    private void BtnToggleTelemetry_Click(object sender, RoutedEventArgs e)
    {
        _telemetryVisible = !_telemetryVisible;
        if (_telemetryVisible)
        {
            TelemetryPanel.Visibility = Visibility.Visible;
            TelemetrySplitter.Visibility = Visibility.Visible;
            TelemetrySplitterCol.Width = new GridLength(8);
            TelemetryCol.MinWidth = 165;
            TelemetryCol.Width = _lastTelemetryWidth.Value >= 165 ? _lastTelemetryWidth : new GridLength(265);
            BtnToggleTelemetry.Style = (Style)Resources["VwAccentBtn"];
        }
        else
        {
            if (TelemetryCol.ActualWidth >= 165)
                _lastTelemetryWidth = new GridLength(TelemetryCol.ActualWidth);
            TelemetryPanel.Visibility = Visibility.Collapsed;
            TelemetrySplitter.Visibility = Visibility.Collapsed;
            TelemetrySplitterCol.Width = new GridLength(0);
            TelemetryCol.MinWidth = 0;
            TelemetryCol.Width = new GridLength(0);
            BtnToggleTelemetry.Style = (Style)Resources["VwBtn"];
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
            OpenFile(files[0]);
            e.Handled = true;
        }
    }

    private void Root_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible)
        {
            _turntableTimer.Stop();
            if (_audioPlaying)
            {
                _audioPlayer.Pause();
                _audioPlaying = false;
                BtnAudioPlayPause.Content = "▶ Play";
                _audioTimer.Stop();
            }
        }
        else if (_currentMode == "3D" && Chk3DTurntable.IsChecked == true)
        {
            _turntableTimer.Start();
        }
    }

    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            BtnOpenFile_Click(sender, e);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W && !string.IsNullOrWhiteSpace(_currentFile))
        {
            CloseAsset();
            e.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Left) || e.Key == Key.PageUp)
        {
            BtnPrevFile_Click(sender, e);
            e.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Right) || e.Key == Key.PageDown)
        {
            BtnNextFile_Click(sender, e);
            e.Handled = true;
            return;
        }

        // Blender Numpad camera shortcuts in 3D mode (skip when typing inside a TextBox)
        if (_currentMode == "3D" && !_hexOverride && Keyboard.FocusedElement is not TextBox)
        {
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            switch (e.Key)
            {
                case Key.NumPad1:
                    _camYaw = ctrl ? Math.PI : 0.0; _camPitch = 0.0; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); e.Handled = true; break;
                case Key.NumPad3:
                    _camYaw = ctrl ? -Math.PI / 2 : Math.PI / 2; _camPitch = 0.0; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); e.Handled = true; break;
                case Key.NumPad7:
                    _camYaw = 0.0; _camPitch = ctrl ? -1.45 : 1.45; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); e.Handled = true; break;
                case Key.NumPad0:
                case Key.Decimal:
                case Key.Home:
                    _camYaw = 0.72; _camPitch = 0.38; _camDist = 5.4; _camTarget = new Point3D(0, 0, 0); UpdateCamera3D(); e.Handled = true; break;
            }
        }
    }

    // ------------------------------------------------------------------
    // v1.6 PHASE 2: DOCUMENT, MARKDOWN, HTML, SVG, PDF & RTF MODES
    // ------------------------------------------------------------------
    private async Task<bool> EnsureDocWebViewAsync()
    {
        if (_disposed) return false;
        if (_docWebReady && DocWebView.CoreWebView2 is not null) return true;
        try
        {
            Task<CoreWebView2Environment> envTask;
            lock (DocEnvLock)
            {
                if (_sharedDocEnvTask is null)
                {
                    var dataDir = Path.Combine(MothershipPaths.AppDataDir, "WebView2Data");
                    Directory.CreateDirectory(dataDir);
                    _sharedDocEnvTask = CoreWebView2Environment.CreateAsync(null, dataDir);
                }
                envTask = _sharedDocEnvTask;
            }
            var env = await envTask;
            if (_disposed) return false;
            await DocWebView.EnsureCoreWebView2Async(env);
            if (_disposed || DocWebView.CoreWebView2 is null) return false;
            DocWebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            DocWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _docWebReady = true;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void SetDocSubView(bool showRendered, bool allowSourceToggle = true)
    {
        BtnDocSource.Visibility = allowSourceToggle ? Visibility.Visible : Visibility.Collapsed;
        BtnDocCopyText.Visibility = string.IsNullOrEmpty(_docPlainOrSourceText) ? Visibility.Collapsed : Visibility.Visible;
        DocWebView.Visibility = showRendered ? Visibility.Visible : Visibility.Collapsed;
        TxtDocSource.Visibility = showRendered ? Visibility.Collapsed : Visibility.Visible;
        BtnDocRendered.Style = (Style)Resources[showRendered ? "VwAccentBtn" : "VwBtn"];
        BtnDocSource.Style = (Style)Resources[!showRendered ? "VwAccentBtn" : "VwBtn"];
    }

    private async Task LoadMarkdownModeAsync(string filePath)
    {
        TxtModeBadge.Text = "MARKDOWN";
        PanelWebDoc.Visibility = Visibility.Visible;
        var res = DocumentInspectors.RenderMarkdownFile(filePath);
        _docPlainOrSourceText = res.PlainText;
        TxtDocSource.Text = res.PlainText;
        AddDocumentTelemetry(res);
        SetDocSubView(showRendered: true, allowSourceToggle: true);

        if (await EnsureDocWebViewAsync())
            DocWebView.NavigateToString(res.HtmlDocument);
        else
            SetDocSubView(showRendered: false, allowSourceToggle: true);
    }

    private async Task LoadRichDocumentModeAsync(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        TxtModeBadge.Text = ext.TrimStart('.').ToUpperInvariant();
        PanelWebDoc.Visibility = Visibility.Visible;

        DocumentInspectResult res = ext switch
        {
            ".docx" => DocumentInspectors.ParseDocx(filePath),
            ".odt" => DocumentInspectors.ParseOdt(filePath),
            ".epub" => DocumentInspectors.ParseEpub(filePath),
            _ => throw new NotSupportedException($"Unsupported document: {ext}"),
        };

        _docPlainOrSourceText = res.PlainText;
        TxtDocSource.Text = res.PlainText;
        AddDocumentTelemetry(res);
        SetDocSubView(showRendered: true, allowSourceToggle: true);

        if (await EnsureDocWebViewAsync())
            DocWebView.NavigateToString(res.HtmlDocument);
        else
            SetDocSubView(showRendered: false, allowSourceToggle: true);
    }

    private async Task LoadHtmlOrSvgModeAsync(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        TxtModeBadge.Text = ext == ".svg" ? "SVG VECTOR" : "HTML WEB";
        PanelWebDoc.Visibility = Visibility.Visible;

        var raw = File.ReadAllText(filePath, Encoding.UTF8);
        _docPlainOrSourceText = raw;
        TxtDocSource.Text = raw;

        AddInspectorSection(ext == ".svg" ? "SVG VECTOR" : "WEB DOCUMENT");
        AddInspectorRow("Lines", raw.Split('\n').Length.ToString("N0"));
        AddInspectorRow("Characters", raw.Length.ToString("N0"));
        SetDocSubView(showRendered: true, allowSourceToggle: true);

        if (await EnsureDocWebViewAsync() && DocWebView.CoreWebView2 is not null)
        {
            var dir = Path.GetDirectoryName(filePath);
            var file = Path.GetFileName(filePath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                if (!string.Equals(_docMappedFolder, dir, StringComparison.OrdinalIgnoreCase))
                {
                    DocWebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                        "mothership.inspectdoc", dir, CoreWebView2HostResourceAccessKind.Allow);
                    _docMappedFolder = dir;
                }
                DocWebView.CoreWebView2.Navigate($"https://mothership.inspectdoc/{Uri.EscapeDataString(file)}");
            }
            else
            {
                DocWebView.NavigateToString(raw);
            }
        }
        else
        {
            SetDocSubView(showRendered: false, allowSourceToggle: true);
        }
    }

    private async Task LoadPdfModeAsync(string filePath)
    {
        TxtModeBadge.Text = "PDF";
        PanelWebDoc.Visibility = Visibility.Visible;
        _docPlainOrSourceText = "";
        AddInspectorSection("PDF DOCUMENT");
        AddInspectorRow("Engine", "Native Chromium PDF");
        SetDocSubView(showRendered: true, allowSourceToggle: false);

        if (await EnsureDocWebViewAsync() && DocWebView.CoreWebView2 is not null)
            DocWebView.CoreWebView2.Navigate(new Uri(filePath).AbsoluteUri);
    }

    private void LoadRtfMode(string filePath)
    {
        TxtModeBadge.Text = "RTF";
        PanelRtf.Visibility = Visibility.Visible;
        PanelRtf.Document = new FlowDocument();
        using var fs = File.OpenRead(filePath);
        var range = new TextRange(PanelRtf.Document.ContentStart, PanelRtf.Document.ContentEnd);
        range.Load(fs, DataFormats.Rtf);

        var plain = range.Text ?? "";
        var words = DocumentInspectors.CountWords(plain);
        AddInspectorSection("RTF DOCUMENT");
        AddInspectorRow("Words", words.ToString("N0"));
        AddInspectorRow("Read Time", $"~{Math.Max(1, words / 220)} min");
    }

    private void AddDocumentTelemetry(DocumentInspectResult res)
    {
        AddInspectorSection(res.FormatLabel.ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(res.Title)) AddInspectorRow("Title", res.Title);
        if (!string.IsNullOrWhiteSpace(res.Author)) AddInspectorRow("Author", res.Author);
        AddInspectorRow("Words", res.WordCount.ToString("N0"));
        AddInspectorRow("Paragraphs", res.ParagraphCount.ToString("N0"));
        AddInspectorRow("Sections", res.SectionCount.ToString("N0"));
        AddInspectorRow("Read Time", $"~{Math.Max(1, res.WordCount / 220)} min");
    }

    private void BtnDocRendered_Click(object sender, RoutedEventArgs e) => SetDocSubView(showRendered: true, allowSourceToggle: BtnDocSource.Visibility == Visibility.Visible);
    private void BtnDocSource_Click(object sender, RoutedEventArgs e) => SetDocSubView(showRendered: false, allowSourceToggle: true);

    private void BtnDocCopyText_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_docPlainOrSourceText))
            Clipboard.SetText(_docPlainOrSourceText);
    }

    private void BtnDocOpenExternal_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_currentFile) && File.Exists(_currentFile))
        {
            try { Process.Start(new ProcessStartInfo(_currentFile) { UseShellExecute = true }); } catch { }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _turntableTimer.Stop();
        StopAudioInternal();
        try { _audioPlayer.Close(); } catch { }
        try { DocWebView.Dispose(); } catch { }
    }
}
