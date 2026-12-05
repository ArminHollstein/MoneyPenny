using System.Globalization;

namespace MoneyPenny.Domain.Categories;

/// <summary>
/// Farben von Unterkategorien als Abstufungen der Elternfarbe: Geschwister werden in ihrer Reihenfolge von dunkler zu
/// heller gestaffelt, mit leicht verschobenem Farbton – erkennbar als „Familie“, im Diagramm aber unterscheidbar.
/// Tiefere Ebenen stufen von der Farbe ihrer Eltern aus mit kleinerer Spanne ab. Kein Kind bekommt genau die Elternfarbe,
/// weil die Elternkategorie im Diagramm als „(direkt)“ neben ihren Kindern stehen kann.
/// </summary>
public static class CategoryColors
{
    /// <summary>Für Hauptkategorien ohne eigene Farbe.</summary>
    public const string Fallback = "#7F848E";

    private const double MinLightness = 0.28;
    private const double MaxLightness = 0.80;

    /// <summary>Helligkeits- und Farbton-Spanne je Ebene (1 = direkte Unterkategorien).</summary>
    private static (double Lightness, double Hue) SpreadFor(int depth) => depth <= 1 ? (0.18, 12) : (0.12, 7);

    /// <summary>Farbe des <paramref name="index"/>-ten von <paramref name="count"/> Geschwistern unter der Elternfarbe.</summary>
    public static string Variant(string parentColor, int index, int count, int depth)
    {
        var (h, s, l) = ToHsl(parentColor);
        var position = Position(index, count);
        var (lightnessSpread, hueSpread) = SpreadFor(depth);
        // Mitte so legen, dass die ganze Spanne in den lesbaren Bereich passt – sonst fielen Abstufungen sehr dunkler
        // oder heller Farben an der Grenze zusammen.
        var center = Math.Clamp(l, MinLightness + lightnessSpread, MaxLightness - lightnessSpread);
        var lightness = center + position * lightnessSpread;
        var hue = (h + position * hueSpread + 360) % 360;
        return ToHex(hue, s, lightness);
    }

    /// <summary>
    /// Gleichmäßig verteilte Position in [-1, 1], nie 0: bei ungerader Anzahl wird die Mitte übersprungen,
    /// damit kein Kind genau die Elternfarbe trägt (ein einzelnes Kind wird etwas dunkler).
    /// </summary>
    private static double Position(int index, int count)
    {
        if (count <= 1)
        {
            return -0.5;
        }
        var slots = count % 2 == 0 ? count : count + 1;
        var slot = count % 2 == 1 && index >= count / 2 ? index + 1 : index;
        return -1 + 2.0 * slot / (slots - 1);
    }

    private static (double H, double S, double L) ToHsl(string hex)
    {
        var (r, g, b) = Parse(hex);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max == min)
        {
            return (0, 0, l);
        }
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        var h = max == r ? (g - b) / d + (g < b ? 6 : 0)
            : max == g ? (b - r) / d + 2
            : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    private static string ToHex(double h, double s, double l)
    {
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        static int Byte(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return $"#{Byte(r + m):X2}{Byte(g + m):X2}{Byte(b + m):X2}";
    }

    private static (double R, double G, double B) Parse(string hex)
    {
        var value = hex.TrimStart('#');
        if (value.Length == 8)
        {
            value = value[2..]; // #AARRGGBB
        }
        if (value.Length != 6 || !int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return Parse(Fallback);
        }
        return (((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);
    }
}
