using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mothership.Capture;

public sealed record AlchemyOptions(
    string OutputFormat = "PNG",        // Keep | PNG | JPG | BMP | TIFF | ICO
    int JpegQuality = 90,
    string ResizeMode = "Keep",         // Keep | Max2048 | Max1024 | Max512 | Max256 | Max128 | Square1024 | Square512 | Scale50 | Scale25 | Custom
    int CustomMaxWidth = 1024,
    int CustomMaxHeight = 1024,
    bool StripMetadata = true,
    bool Grayscale = false,
    bool InvertColors = false,
    bool FlipHorizontal = false,
    int RotateDegrees = 0,              // 0 | 90 | 180 | 270
    string OutputDirectory = "");

public sealed record AlchemyFileResult(
    string SourcePath,
    string OutputPath,
    int OrigWidth,
    int OrigHeight,
    int NewWidth,
    int NewHeight,
    long OrigBytes,
    long NewBytes,
    bool Success,
    string Message);

/// <summary>
/// Pure native WPF WIC batch texture &amp; image processor ("Alchemy"):
/// - Zero external dependencies
/// - High-quality Fant/Bicubic resizing with Unity/VRChat Power-of-2 presets
/// - Format conversion (PNG, JPG, BMP, TIFF, and multi-resolution PNG-embedded Windows .ICO!)
/// - Automatic EXIF/metadata stripping, grayscale, invert, flip, and 90° rotation
/// </summary>
public static class ImageAlchemyService
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".ico",
    };

    public static bool IsSupportedImage(string path) =>
        !string.IsNullOrWhiteSpace(path) && SupportedExtensions.Contains(Path.GetExtension(path));

    public static AlchemyFileResult ProcessOne(string sourcePath, AlchemyOptions opt)
    {
        try
        {
            if (!File.Exists(sourcePath))
                return new AlchemyFileResult(sourcePath, "", 0, 0, 0, 0, 0, 0, false, "File not found");

            var origBytes = new FileInfo(sourcePath).Length;

            // Load into clean memory stream so source file is never locked
            BitmapSource src;
            using (var fs = File.OpenRead(sourcePath))
            {
                var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                src = decoder.Frames[0];
            }

            int origW = src.PixelWidth;
            int origH = src.PixelHeight;

            // Normalize to Bgra32 for clean EXIF-free pixel pipeline & transforms
            BitmapSource work = src.Format == PixelFormats.Bgra32
                ? src
                : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);

            // 1. Optional Rotation / Flip
            if (opt.RotateDegrees is 90 or 180 or 270)
            {
                work = new TransformedBitmap(work, new RotateTransform(opt.RotateDegrees));
            }
            if (opt.FlipHorizontal)
            {
                work = new TransformedBitmap(work, new ScaleTransform(-1, 1));
            }

            // 2. Resize calculation
            var (targetW, targetH) = ComputeTargetSize(work.PixelWidth, work.PixelHeight, opt);
            if (targetW != work.PixelWidth || targetH != work.PixelHeight)
            {
                work = ResizeHighQuality(work, targetW, targetH);
            }

            // 3. Pixel effects (Grayscale / Invert) + clean EXIF strip via fresh BitmapSource.Create
            if (opt.Grayscale || opt.InvertColors || opt.StripMetadata)
            {
                work = ApplyPixelPassAndStripMetadata(work, opt.Grayscale, opt.InvertColors);
            }

            // 4. Resolve output path & extension
            string targetFmt = opt.OutputFormat.Equals("Keep", StringComparison.OrdinalIgnoreCase)
                ? ExtensionToFormat(Path.GetExtension(sourcePath))
                : opt.OutputFormat.ToUpperInvariant();

            string outExt = targetFmt switch
            {
                "JPG" or "JPEG" => ".jpg",
                "BMP" => ".bmp",
                "TIFF" or "TIF" => ".tif",
                "ICO" => ".ico",
                _ => ".png",
            };

            string outDir = string.IsNullOrWhiteSpace(opt.OutputDirectory)
                ? Path.Combine(Path.GetDirectoryName(sourcePath) ?? "", "alchemy_out")
                : opt.OutputDirectory;
            Directory.CreateDirectory(outDir);

            string outPath = Path.Combine(outDir, Path.GetFileNameWithoutExtension(sourcePath) + outExt);

            if (targetFmt == "ICO")
            {
                SaveMultiSizeIcon(work, outPath);
            }
            else
            {
                BitmapEncoder encoder = targetFmt switch
                {
                    "JPG" or "JPEG" => new JpegBitmapEncoder { QualityLevel = Math.Clamp(opt.JpegQuality, 35, 100) },
                    "BMP" => new BmpBitmapEncoder(),
                    "TIFF" or "TIF" => new TiffBitmapEncoder(),
                    _ => new PngBitmapEncoder(),
                };
                encoder.Frames.Add(BitmapFrame.Create(work));
                using var outFs = File.Create(outPath);
                encoder.Save(outFs);
            }

            var newBytes = new FileInfo(outPath).Length;
            double deltaPct = origBytes > 0 ? ((newBytes - origBytes) * 100.0 / origBytes) : 0;
            string sign = deltaPct >= 0 ? "+" : "";
            return new AlchemyFileResult(
                sourcePath, outPath, origW, origH, work.PixelWidth, work.PixelHeight,
                origBytes, newBytes, true, $"{work.PixelWidth}×{work.PixelHeight} ({sign}{deltaPct:0}%)");
        }
        catch (Exception ex)
        {
            return new AlchemyFileResult(sourcePath, "", 0, 0, 0, 0, 0, 0, false, ex.Message);
        }
    }

    public static (int Width, int Height) ComputeTargetSize(int w, int h, AlchemyOptions opt)
    {
        if (w <= 0 || h <= 0) return (1, 1);

        static (int, int) FitWithin(int cw, int ch, int maxW, int maxH)
        {
            if (cw <= maxW && ch <= maxH) return (cw, ch);
            double scale = Math.Min((double)maxW / cw, (double)maxH / ch);
            return (Math.Max(1, (int)Math.Round(cw * scale)), Math.Max(1, (int)Math.Round(ch * scale)));
        }

        return opt.ResizeMode switch
        {
            "Max2048" => FitWithin(w, h, 2048, 2048),
            "Max1024" => FitWithin(w, h, 1024, 1024),
            "Max512" => FitWithin(w, h, 512, 512),
            "Max256" => FitWithin(w, h, 256, 256),
            "Max128" => FitWithin(w, h, 128, 128),
            "Square1024" => (1024, 1024),
            "Square512" => (512, 512),
            "Scale50" => (Math.Max(1, w / 2), Math.Max(1, h / 2)),
            "Scale25" => (Math.Max(1, w / 4), Math.Max(1, h / 4)),
            "Custom" => FitWithin(w, h, Math.Clamp(opt.CustomMaxWidth, 8, 8192), Math.Clamp(opt.CustomMaxHeight, 8, 8192)),
            _ => (w, h),
        };
    }

    private static BitmapSource ResizeHighQuality(BitmapSource source, int targetW, int targetH)
    {
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
            dc.DrawImage(source, new Rect(0, 0, targetW, targetH));

        var rtb = new RenderTargetBitmap(targetW, targetH, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static BitmapSource ApplyPixelPassAndStripMetadata(BitmapSource src, bool grayscale, bool invert)
    {
        var bgra = src.Format == PixelFormats.Bgra32
            ? src
            : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);

        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        int stride = w * 4;
        var pixels = new byte[stride * h];
        bgra.CopyPixels(pixels, stride, 0);

        if (grayscale || invert)
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (grayscale)
                {
                    byte lum = (byte)Math.Clamp((int)Math.Round(0.299 * r + 0.587 * g + 0.114 * b), 0, 255);
                    r = g = b = lum;
                }
                if (invert)
                {
                    r = (byte)(255 - r);
                    g = (byte)(255 - g);
                    b = (byte)(255 - b);
                }
                pixels[i] = b; pixels[i + 1] = g; pixels[i + 2] = r;
            }
        }

        var clean = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        clean.Freeze();
        return clean;
    }

    /// <summary>
    /// Writes a crisp multi-resolution Windows .ICO embedding PNG frames (16, 32, 48, 64, 128, 256px).
    /// </summary>
    private static void SaveMultiSizeIcon(BitmapSource src, string outPath)
    {
        int[] sizes = [16, 32, 48, 64, 128, 256];
        var frames = new List<(int Size, byte[] PngBytes)>();

        foreach (int sz in sizes)
        {
            var resized = ResizeHighQuality(src, sz, sz);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(resized));
            using var ms = new MemoryStream();
            enc.Save(ms);
            frames.Add((sz, ms.ToArray()));
        }

        using var fs = File.Create(outPath);
        using var bw = new BinaryWriter(fs);
        // ICONDIR header
        bw.Write((ushort)0);                 // Reserved
        bw.Write((ushort)1);                 // Type = ICO
        bw.Write((ushort)frames.Count);      // Image count

        int offset = 6 + frames.Count * 16;
        foreach (var (sz, png) in frames)
        {
            bw.Write((byte)(sz >= 256 ? 0 : sz));
            bw.Write((byte)(sz >= 256 ? 0 : sz));
            bw.Write((byte)0);               // Palette
            bw.Write((byte)0);               // Reserved
            bw.Write((ushort)1);             // Color planes
            bw.Write((ushort)32);            // Bits per pixel
            bw.Write(png.Length);
            bw.Write(offset);
            offset += png.Length;
        }

        foreach (var (_, png) in frames)
            bw.Write(png);
    }

    private static string ExtensionToFormat(string ext) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "JPG",
        ".bmp" => "BMP",
        ".tif" or ".tiff" => "TIFF",
        ".ico" => "ICO",
        _ => "PNG",
    };

    public static string FormatBytes(long b) => b switch
    {
        >= 1024 * 1024 => $"{b / (1024.0 * 1024):0.00} MB",
        >= 1024 => $"{b / 1024.0:0.0} KB",
        _ => $"{b} B",
    };
}
