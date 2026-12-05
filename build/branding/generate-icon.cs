#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property OutputType=Exe
#:property PublishAot=false
#:property PublishTrimmed=false

// Erzeugt das App-Icon von MoneyPenny in allen Größen (WPF-Rendering; .ico mit BMP bis 128 px und PNG für 256 px).
// Aufruf aus dem Repo-Stamm:  dotnet run build/branding/generate-icon.cs
// Ergebnis: src/MoneyPenny.App/Assets/MoneyPenny.ico und MoneyPenny.png (256 px, für das Login-Fenster)

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var root = FindRepoRoot(AppContext.BaseDirectory) ?? FindRepoRoot(Directory.GetCurrentDirectory())
           ?? throw new InvalidOperationException("Repo-Stamm (MoneyPenny.sln) nicht gefunden.");
var assets = Path.Combine(root, "src", "MoneyPenny.App", "Assets");
Directory.CreateDirectory(assets);

// WPF-Rendering braucht einen STA-Thread.
var thread = new Thread(() =>
{
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    var images = sizes.Select(size => IconRenderer.Render(size)).ToList();
    File.WriteAllBytes(Path.Combine(assets, "MoneyPenny.ico"), IcoWriter.Write(images));
    File.WriteAllBytes(Path.Combine(assets, "MoneyPenny.png"), Encode(images.Single(i => i.PixelWidth == 256)));
    if (args.FirstOrDefault() is { } previewPath)
    {
        File.WriteAllBytes(previewPath, Encode(IconRenderer.Render(512)));
    }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();
Console.WriteLine($"Icon geschrieben nach {assets}");

static byte[] Encode(BitmapSource bitmap)
{
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using var stream = new MemoryStream();
    encoder.Save(stream);
    return stream.ToArray();
}

static string? FindRepoRoot(string start)
{
    for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "MoneyPenny.sln")))
        {
            return dir.FullName;
        }
    }
    return null;
}

/// <summary>Zeichnet das Motiv: Verlaufskachel, drei aufsteigende Balken, goldene Euro-Münze.</summary>
static class IconRenderer
{
    private static readonly Color Indigo = Color.FromRgb(0x4F, 0x46, 0xE5);
    private static readonly Color Violet = Color.FromRgb(0x7C, 0x3A, 0xED);
    private static readonly Color Magenta = Color.FromRgb(0xC0, 0x26, 0xD3);

    public static BitmapSource Render(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size, size));
            DrawTile(dc, size);
            DrawBars(dc);
            DrawCoin(dc, detailed: size >= 40);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    // Koordinaten im Einheitsquadrat 0..1.
    private static void DrawTile(DrawingContext dc, int size)
    {
        var inset = size <= 24 ? 0.0 : 0.03;
        var tile = new Rect(inset, inset, 1 - 2 * inset, 1 - 2 * inset);
        var radius = 0.22;

        var gradient = new LinearGradientBrush(
            new GradientStopCollection { new(Indigo, 0), new(Violet, 0.55), new(Magenta, 1) },
            new Point(0, 0), new Point(1, 1));
        dc.DrawRoundedRectangle(gradient, null, tile, radius, radius);

        // Weicher Glanz in der oberen Hälfte für Tiefe.
        var gloss = new LinearGradientBrush(
            new GradientStopCollection { new(Color.FromArgb(70, 255, 255, 255), 0), new(Color.FromArgb(0, 255, 255, 255), 1) },
            new Point(0.5, 0), new Point(0.5, 0.6));
        dc.DrawRoundedRectangle(gloss, null, tile, radius, radius);

        if (size >= 48)
        {
            var rim = new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 0.012);
            dc.DrawRoundedRectangle(null, rim, new Rect(tile.X + 0.006, tile.Y + 0.006, tile.Width - 0.012, tile.Height - 0.012), radius, radius);
        }
    }

    private static void DrawBars(DrawingContext dc)
    {
        const double baseline = 0.79;
        const double width = 0.135;
        (double X, double Height, byte Alpha)[] bars = [(0.20, 0.20, 190), (0.375, 0.31, 225), (0.55, 0.43, 255)];

        foreach (var (x, height, alpha) in bars)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
            dc.DrawRoundedRectangle(brush, null, new Rect(x, baseline - height, width, height), 0.035, 0.035);
        }
    }

    private static void DrawCoin(DrawingContext dc, bool detailed)
    {
        var center = new Point(0.715, 0.295);
        const double radius = 0.145;

        // Schatten unter der Münze
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 30, 0, 60)), null, new Point(center.X + 0.012, center.Y + 0.02), radius, radius);

        var gold = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Color.FromRgb(0xFE, 0xF3, 0xC7), 0),
                new(Color.FromRgb(0xFB, 0xBF, 0x24), 0.45),
                new(Color.FromRgb(0xD9, 0x77, 0x06), 1),
            },
            new Point(0.2, 0.1), new Point(0.85, 0.95));
        dc.DrawEllipse(gold, new Pen(new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)), 0.012), center, radius, radius);

        if (!detailed)
        {
            return;
        }

        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 0xB4, 0x53, 0x09)), 0.008), center, radius * 0.78, radius * 0.78);

        var text = new FormattedText("€", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            0.17, new SolidColorBrush(Color.FromRgb(0x92, 0x40, 0x0E)), 1.0);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }
}

/// <summary>
/// Schreibt ein .ico: kleine Größen als 32-Bit-BMP (verstehen alle Windows-Komponenten, auch GDI+),
/// 256 px als PNG (sonst unnötig groß).
/// </summary>
static class IcoWriter
{
    public static byte[] Write(IReadOnlyList<BitmapSource> images)
    {
        var entries = images.Select(i => (Size: i.PixelWidth, Data: i.PixelWidth >= 256 ? EncodePng(i) : EncodeDib(i))).ToList();

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((short)0);               // reserviert
        writer.Write((short)1);               // Typ: Icon
        writer.Write((short)entries.Count);

        var offset = 6 + 16 * entries.Count;
        foreach (var (size, data) in entries)
        {
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);            // Palette
            writer.Write((byte)0);            // reserviert
            writer.Write((short)1);           // Farbebenen
            writer.Write((short)32);          // Bit pro Pixel
            writer.Write(data.Length);
            writer.Write(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in entries)
        {
            writer.Write(data);
        }
        return stream.ToArray();
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>BITMAPINFOHEADER + BGRA-Pixel von unten nach oben + leere UND-Maske (Transparenz kommt aus dem Alphakanal).</summary>
    private static byte[] EncodeDib(BitmapSource image)
    {
        var size = image.PixelWidth;
        var straight = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var stride = size * 4;
        var pixels = new byte[stride * size];
        straight.CopyPixels(pixels, stride, 0);

        var maskStride = (size + 31) / 32 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);                     // Headergröße
        writer.Write(size);                   // Breite
        writer.Write(size * 2);               // Höhe: Farbbild + Maske
        writer.Write((short)1);               // Ebenen
        writer.Write((short)32);              // Bit pro Pixel
        writer.Write(0);                      // BI_RGB
        writer.Write(stride * size + maskStride * size);
        writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(0);
        for (var row = size - 1; row >= 0; row--)
        {
            writer.Write(pixels, row * stride, stride);
        }
        writer.Write(new byte[maskStride * size]);
        return stream.ToArray();
    }
}
