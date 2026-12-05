namespace MoneyPenny.Application.Receipts;

/// <summary>Ein erkanntes Wort mit seiner Lage; Koordinaten mit dem Ursprung oben links (y wächst nach unten).</summary>
public readonly record struct PositionedWord(string Text, double Left, double Top, double Width, double Height)
{
    public double CenterX => Left + Width / 2;
    public double CenterY => Top + Height / 2;
    public double Right => Left + Width;
}

/// <summary>
/// Setzt Wörter zu Zeilen zusammen – nach ihrer Lage, nicht nach der Zeilenbildung der Texterkennung: Auf Kassenbons stehen
/// Artikel links und Preis weit rechts, die OCR trennt das oft in zwei Zeilen. Ein schräg fotografierter Bon wird über die
/// Neigung (<c>slope</c> = Höhenänderung je Breite) gerade gerechnet.
/// </summary>
public static class TextLineBuilder
{
    /// <summary>Steht zwischen zwei Wörtern einer Zeile, die weit auseinanderliegen (Spalten wie Artikel und Preis).</summary>
    public const string ColumnGap = "  ";

    /// <summary>
    /// Zwei Wörter stehen in einer Zeile, wenn sich ihre Rahmen senkrecht um mindestens diesen Anteil der kleineren Höhe
    /// überlappen. Robuster als der Abstand der Mitten: Ein Preis mit Komma reicht unter die Grundlinie, sein Rahmen ist höher.
    /// </summary>
    private const double SameLineOverlap = 0.4;

    /// <summary>Ab diesem Abstand (in Worthöhen) gilt die Lücke als Spaltenwechsel statt Leerzeichen.</summary>
    private const double ColumnGapFactor = 1.5;

    public static IReadOnlyList<string> Build(IEnumerable<PositionedWord> words, double slope = 0) =>
        Group(words, slope).Select(Join).ToList();

    /// <summary>Die Wörter jeder Zeile von links nach rechts, Zeilen von oben nach unten.</summary>
    public static IReadOnlyList<IReadOnlyList<PositionedWord>> Group(IEnumerable<PositionedWord> words, double slope = 0)
    {
        var list = words.Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.Height > 0).ToList();
        if (list.Count == 0)
        {
            return [];
        }

        var lines = new List<LineBand>();
        foreach (var word in list.OrderBy(w => Straightened(w, slope)))
        {
            var top = Straightened(word, slope) - word.Height / 2;
            if (lines.Count > 0 && lines[^1].Overlaps(top, word.Height))
            {
                lines[^1].Add(word, top);
            }
            else
            {
                lines.Add(new LineBand(word, top));
            }
        }
        return lines.Select(l => (IReadOnlyList<PositionedWord>)l.Words.OrderBy(w => w.Left).ToList()).ToList();
    }

    /// <summary>
    /// Neigung aus Wortgruppen, die sicher in einer Zeile stehen (die Zeilen der Texterkennung): Median der Steigungen
    /// zwischen erstem und letztem Wort. Gruppen mit nur einem Wort oder sehr kurzer Breite sagen nichts aus.
    /// </summary>
    public static double EstimateSlope(IEnumerable<IReadOnlyList<PositionedWord>> lineGroups)
    {
        var slopes = lineGroups
            .Where(g => g.Count >= 2)
            .Select(g => (First: g.MinBy(w => w.Left), Last: g.MaxBy(w => w.Left)))
            .Where(p => p.Last.CenterX - p.First.CenterX > 2 * p.First.Height)
            .Select(p => (p.Last.CenterY - p.First.CenterY) / (p.Last.CenterX - p.First.CenterX))
            .ToList();
        return slopes.Count == 0 ? 0 : Median(slopes);
    }

    /// <summary>Höhe der Wortmitte, wenn der Bon gerade läge.</summary>
    private static double Straightened(PositionedWord word, double slope) => word.CenterY - slope * word.CenterX;

    private static string Join(IReadOnlyList<PositionedWord> line)
    {
        var height = Median(line.Select(w => w.Height));
        var text = new System.Text.StringBuilder(line[0].Text);
        for (var i = 1; i < line.Count; i++)
        {
            var gap = line[i].Left - line[i - 1].Right;
            text.Append(gap > ColumnGapFactor * height ? ColumnGap : " ").Append(line[i].Text);
        }
        return text.ToString();
    }

    /// <summary>Senkrechter Bereich einer entstehenden Zeile: mittlere Ober- und Unterkante ihrer (gerade gerechneten) Wörter.</summary>
    private sealed class LineBand
    {
        private double _topSum;
        private double _bottomSum;

        public LineBand(PositionedWord word, double top) => Add(word, top);

        public List<PositionedWord> Words { get; } = [];

        private double Top => _topSum / Words.Count;
        private double Bottom => _bottomSum / Words.Count;

        public bool Overlaps(double top, double height)
        {
            var overlap = Math.Min(Bottom, top + height) - Math.Max(Top, top);
            return overlap >= SameLineOverlap * Math.Min(height, Bottom - Top);
        }

        public void Add(PositionedWord word, double top)
        {
            Words.Add(word);
            _topSum += top;
            _bottomSum += top + word.Height;
        }
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
