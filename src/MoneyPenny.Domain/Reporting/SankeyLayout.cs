namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Knoten eines Sankey-Diagramms in einer Spalte (0 = links). <see cref="CanMerge"/>: darf mit anderen kleinen Knoten seiner
/// Spalte zu „Sonstige“ zusammengefasst werden (Kategorien ja, Konten nicht).
/// </summary>
/// <param name="Members">Fasst der Knoten schon selbst mehrere zusammen (z. B. „Weitere“ Gegenseiten), deren Namen für den Tooltip.</param>
public sealed record SankeyNode(string Id, string Label, int Column, string? Color = null, bool CanMerge = false,
    IReadOnlyList<string>? Members = null);

/// <summary>Fluss von einem Knoten zu einem Knoten weiter rechts; Bandbreite = Betrag.</summary>
public sealed record SankeyLink(string SourceId, string TargetId, decimal Value);

/// <param name="Height">Höhe der Zeichenfläche in beliebigen Einheiten; das Steuerelement skaliert.</param>
/// <param name="NodeGap">Abstand zwischen Knoten einer Spalte, in denselben Einheiten.</param>
/// <param name="MergeShare">Knoten unter diesem Anteil ihrer Spalte gelten als klein.</param>
public sealed record SankeyOptions(double Height = 1000, double NodeGap = 12, double MergeShare = 0.02, string OtherLabel = "Sonstige");

/// <summary>
/// Platzierter Knoten: oben bei <see cref="Y"/>, so hoch wie sein größerer Fluss (hinein oder hinaus).
/// <see cref="MergedLabels"/> nennt bei „Sonstige“ die zusammengefassten Knoten.
/// </summary>
public sealed record PlacedSankeyNode(SankeyNode Node, decimal Value, double Y, double Height, IReadOnlyList<string> MergedLabels);

/// <summary>Platziertes Band: Oberkante am Quellknoten (<see cref="SourceY"/>) und am Zielknoten (<see cref="TargetY"/>).</summary>
public sealed record PlacedSankeyLink(string SourceId, string TargetId, decimal Value, double SourceY, double TargetY, double Thickness);

public sealed record SankeyDiagram(IReadOnlyList<PlacedSankeyNode> Nodes, IReadOnlyList<PlacedSankeyLink> Links, int Columns, double Height)
{
    public static readonly SankeyDiagram Empty = new([], [], 0, 0);
}

/// <summary>
/// Ordnet ein Sankey-Diagramm an, unabhängig von der Darstellung: Knoten je Spalte untereinander (Reihenfolge wie übergeben,
/// Spalte senkrecht mittig), ein Maßstab für alle Spalten – gleicher Betrag, gleiche Breite. Ein Knoten ist so hoch wie sein
/// größerer Fluss; was nicht weiterfließt (z. B. Buchungen direkt auf einer Oberkategorie), endet an ihm. Bänder liegen an
/// beiden Enden in der Reihenfolge der Gegenseite, damit sie sich nicht kreuzen.
/// </summary>
public static class SankeyLayout
{
    public static SankeyDiagram Arrange(IReadOnlyList<SankeyNode> nodes, IReadOnlyList<SankeyLink> links, SankeyOptions? options = null)
    {
        options ??= new SankeyOptions();
        var byId = nodes.ToDictionary(n => n.Id);
        var valid = links.Where(l => l.Value > 0).ToList();
        foreach (var link in valid)
        {
            if (!byId.TryGetValue(link.SourceId, out var source) || !byId.TryGetValue(link.TargetId, out var target))
            {
                throw new ArgumentException($"Band {link.SourceId} → {link.TargetId} verweist auf einen unbekannten Knoten.", nameof(links));
            }
            if (source.Column >= target.Column)
            {
                throw new ArgumentException($"Band {link.SourceId} → {link.TargetId} muss nach rechts zeigen.", nameof(links));
            }
        }

        var merged = SankeyMerge.Apply(nodes, valid, options);
        return Place(merged.Nodes, merged.Links, merged.MergedLabels, options);
    }

    private static SankeyDiagram Place(IReadOnlyList<SankeyNode> nodes, IReadOnlyList<SankeyLink> links,
        IReadOnlyDictionary<string, IReadOnlyList<string>> mergedLabels, SankeyOptions options)
    {
        var values = Values(nodes, links);
        var visible = nodes.Where(n => values[n.Id] > 0).ToList();
        if (visible.Count == 0)
        {
            return SankeyDiagram.Empty;
        }
        var columns = visible.GroupBy(n => n.Column).ToDictionary(g => g.Key, g => g.ToList());
        var scale = columns.Values.Min(column => ScaleFor(column, values, options));

        var placed = new Dictionary<string, PlacedSankeyNode>();
        foreach (var column in columns.Values)
        {
            var used = column.Sum(n => (double)values[n.Id] * scale) + options.NodeGap * (column.Count - 1);
            var y = (options.Height - used) / 2;
            foreach (var node in column)
            {
                var height = (double)values[node.Id] * scale;
                placed[node.Id] = new PlacedSankeyNode(node, values[node.Id], y, height, mergedLabels.GetValueOrDefault(node.Id) ?? node.Members ?? []);
                y += height + options.NodeGap;
            }
        }

        var bands = links.Where(l => placed.ContainsKey(l.SourceId) && placed.ContainsKey(l.TargetId)).ToList();
        var sourceOffsets = Offsets(bands, l => l.SourceId, l => placed[l.TargetId].Y, placed, scale);
        var targetOffsets = Offsets(bands, l => l.TargetId, l => placed[l.SourceId].Y, placed, scale);
        var placedLinks = bands
            .Select(l => new PlacedSankeyLink(l.SourceId, l.TargetId, l.Value, sourceOffsets[l], targetOffsets[l], (double)l.Value * scale))
            .ToList();

        return new SankeyDiagram(visible.Select(n => placed[n.Id]).ToList(), placedLinks, columns.Keys.Max() + 1, options.Height);
    }

    /// <summary>Wert je Knoten: der größere der Flüsse hinein und hinaus.</summary>
    internal static Dictionary<string, decimal> Values(IEnumerable<SankeyNode> nodes, IReadOnlyList<SankeyLink> links)
    {
        var incoming = links.GroupBy(l => l.TargetId).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        var outgoing = links.GroupBy(l => l.SourceId).ToDictionary(g => g.Key, g => g.Sum(l => l.Value));
        return nodes.ToDictionary(n => n.Id, n => Math.Max(incoming.GetValueOrDefault(n.Id), outgoing.GetValueOrDefault(n.Id)));
    }

    /// <summary>Maßstab, bei dem diese Spalte samt Abständen genau die Höhe füllt.</summary>
    private static double ScaleFor(List<SankeyNode> column, Dictionary<string, decimal> values, SankeyOptions options)
    {
        var available = Math.Max(options.Height - options.NodeGap * (column.Count - 1), options.Height * 0.1);
        return available / (double)column.Sum(n => values[n.Id]);
    }

    /// <summary>Oberkante jedes Bands an einem Ende: am Knoten gestapelt, sortiert nach der Lage der Gegenseite.</summary>
    private static Dictionary<SankeyLink, double> Offsets(List<SankeyLink> links, Func<SankeyLink, string> end,
        Func<SankeyLink, double> otherY, Dictionary<string, PlacedSankeyNode> placed, double scale)
    {
        var offsets = new Dictionary<SankeyLink, double>(ReferenceEqualityComparer.Instance);
        foreach (var group in links.GroupBy(end))
        {
            var y = placed[group.Key].Y;
            foreach (var link in group.OrderBy(otherY))
            {
                offsets[link] = y;
                y += (double)link.Value * scale;
            }
        }
        return offsets;
    }
}

/// <summary>
/// Fasst je Spalte kleine Knoten (unter <see cref="SankeyOptions.MergeShare"/>) zu „Sonstige“ zusammen – erst ab zweien, ein
/// einzelner bleibt sichtbar. Unterknoten eines zusammengefassten Knotens wandern in „Sonstige“ der nächsten Spalte.
/// </summary>
internal static class SankeyMerge
{
    public sealed record Result(IReadOnlyList<SankeyNode> Nodes, IReadOnlyList<SankeyLink> Links,
        IReadOnlyDictionary<string, IReadOnlyList<string>> MergedLabels);

    public static Result Apply(IReadOnlyList<SankeyNode> nodes, IReadOnlyList<SankeyLink> links, SankeyOptions options)
    {
        var values = SankeyLayout.Values(nodes, links);
        var sources = links.GroupBy(l => l.TargetId).ToDictionary(g => g.Key, g => g.Select(l => l.SourceId).ToList());
        var representative = new Dictionary<string, string>();

        foreach (var column in nodes.GroupBy(n => n.Column).OrderBy(g => g.Key))
        {
            var total = column.Sum(n => values[n.Id]);
            var underMergedParent = column
                .Where(n => n.CanMerge && sources.TryGetValue(n.Id, out var from) && from.All(representative.ContainsKey))
                .ToList();
            var small = column.Where(n => n.CanMerge && values[n.Id] > 0 && (double)values[n.Id] < options.MergeShare * (double)total).ToList();
            var toMerge = underMergedParent.Union(small).ToList();
            if (underMergedParent.Count == 0 && toMerge.Count < 2)
            {
                continue;
            }
            foreach (var node in toMerge)
            {
                representative[node.Id] = OtherId(column.Key);
            }
        }
        if (representative.Count == 0)
        {
            return new Result(nodes, links, new Dictionary<string, IReadOnlyList<string>>());
        }

        string Map(string id) => representative.GetValueOrDefault(id, id);
        var others = representative
            .GroupBy(r => r.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)nodes.Where(n => g.Any(r => r.Key == n.Id)).Select(n => n.Label).ToList());
        var mergedNodes = nodes
            .Where(n => !representative.ContainsKey(n.Id))
            .Concat(others.Keys.Select(id => new SankeyNode(id, options.OtherLabel, ColumnOf(id), CanMerge: true)))
            .OrderBy(n => n.Id.StartsWith(OtherPrefix, StringComparison.Ordinal))   // „Sonstige“ ans Ende der Spalte
            .ToList();
        var mergedLinks = links
            .GroupBy(l => (Source: Map(l.SourceId), Target: Map(l.TargetId)))
            .Select(g => new SankeyLink(g.Key.Source, g.Key.Target, g.Sum(l => l.Value)))
            .ToList();
        return new Result(mergedNodes, mergedLinks, others);
    }

    /// <summary>Id der „Sonstige“-Knoten; kann mit keiner Id aus den Daten (Konto, Kategorie) zusammenfallen.</summary>
    private const string OtherPrefix = "sankey:sonstige:";

    private static string OtherId(int column) => OtherPrefix + column;

    private static int ColumnOf(string otherId) => int.Parse(otherId[OtherPrefix.Length..]);
}
