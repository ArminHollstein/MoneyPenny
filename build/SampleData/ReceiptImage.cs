using SkiaSharp;

namespace MoneyPenny.SampleData;

/// <summary>Zeile eines gezeichneten Bons: Text links, Betrag rechtsbündig, oder mittig (Kopf und Fuß).</summary>
internal sealed record BonLine(string Text, string? Amount = null, bool Centered = false);

/// <summary>Zeichnet einen Kassenbon als PNG – schlichtes Thermopapier mit Festbreitenschrift, damit „Bon anzeigen“ etwas zeigt.</summary>
internal static class ReceiptImage
{
    private const int Width = 420, LineHeight = 22, Margin = 26;

    public static byte[] Render(IReadOnlyList<BonLine> lines)
    {
        var height = Margin * 2 + lines.Count * LineHeight;
        using var surface = SKSurface.Create(new SKImageInfo(Width, height));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(0xFB, 0xFA, 0xF4));
        using var typeface = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;
        using var paint = new SKPaint { Typeface = typeface, TextSize = 15, IsAntialias = true, Color = new SKColor(0x26, 0x26, 0x26) };

        var y = Margin + LineHeight - 6f;
        foreach (var line in lines)
        {
            var x = line.Centered ? (Width - paint.MeasureText(line.Text)) / 2 : Margin;
            canvas.DrawText(line.Text, x, y, paint);
            if (line.Amount is { } amount)
            {
                canvas.DrawText(amount, Width - Margin - paint.MeasureText(amount), y, paint);
            }
            y += LineHeight;
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }
}
