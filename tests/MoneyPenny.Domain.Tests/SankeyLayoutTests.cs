using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class SankeyLayoutTests
{
    /// <summary>Ohne Abstände, damit sich Lagen leicht nachrechnen lassen.</summary>
    private static readonly SankeyOptions NoGap = new(Height: 100, NodeGap: 0);

    private static SankeyNode Node(string id, int column, bool canMerge = false) => new(id, id, column, CanMerge: canMerge);

    private static PlacedSankeyNode Find(SankeyDiagram diagram, string id) => diagram.Nodes.Single(n => n.Node.Id == id);

    private static PlacedSankeyLink Band(SankeyDiagram diagram, string source, string target) =>
        diagram.Links.Single(l => l.SourceId == source && l.TargetId == target);

    [Fact]
    public void Bands_HaveTheWidthOfTheirAmount_AndStackAtBothEnds()
    {
        var diagram = SankeyLayout.Arrange(
            [Node("Giro", 0), Node("Wohnen", 1), Node("Essen", 1)],
            [new("Giro", "Wohnen", 60), new("Giro", "Essen", 40)], NoGap);

        Assert.Equal((2, 3), (diagram.Columns, diagram.Nodes.Count));
        Assert.Equal((0d, 100d), (Find(diagram, "Giro").Y, Find(diagram, "Giro").Height));
        Assert.Equal((0d, 60d), (Find(diagram, "Wohnen").Y, Find(diagram, "Wohnen").Height));
        Assert.Equal((60d, 40d), (Find(diagram, "Essen").Y, Find(diagram, "Essen").Height));
        Assert.Equal((0d, 0d, 60d), (Band(diagram, "Giro", "Wohnen").SourceY, Band(diagram, "Giro", "Wohnen").TargetY, Band(diagram, "Giro", "Wohnen").Thickness));
        Assert.Equal((60d, 60d, 40d), (Band(diagram, "Giro", "Essen").SourceY, Band(diagram, "Giro", "Essen").TargetY, Band(diagram, "Giro", "Essen").Thickness));
    }

    [Fact]
    public void Node_IsAsHighAsItsLargerFlow_TheRestEndsThere()
    {
        // „Lebensmittel“ hat Buchungen direkt auf sich (70) und eine Unterkategorie (30).
        var diagram = SankeyLayout.Arrange(
            [Node("Giro", 0), Node("Lebensmittel", 1), Node("Bäcker", 2)],
            [new("Giro", "Lebensmittel", 100), new("Lebensmittel", "Bäcker", 30)], NoGap);

        Assert.Equal((100m, 100d), (Find(diagram, "Lebensmittel").Value, Find(diagram, "Lebensmittel").Height));
        Assert.Equal((35d, 30d), (Find(diagram, "Bäcker").Y, Find(diagram, "Bäcker").Height));   // mittig in seiner Spalte
        Assert.Equal((0d, 35d), (Band(diagram, "Lebensmittel", "Bäcker").SourceY, Band(diagram, "Lebensmittel", "Bäcker").TargetY));
    }

    [Fact]
    public void OneScaleForAllColumns_TheFullestColumnFillsTheHeight()
    {
        // Spalte 1 bekommt zusätzlich Geld aus „Tagesgeld“ und ist doppelt so voll wie Spalte 0.
        var diagram = SankeyLayout.Arrange(
            [Node("Giro", 0), Node("Tagesgeld", 0), Node("Wohnen", 1), Node("Rest", 2)],
            [new("Giro", "Wohnen", 100), new("Tagesgeld", "Wohnen", 100), new("Wohnen", "Rest", 50)], NoGap);

        Assert.Equal(100d, Find(diagram, "Wohnen").Height);
        Assert.Equal(50d, Find(diagram, "Giro").Height);
        Assert.Equal(25d, Find(diagram, "Rest").Height);
        Assert.Equal(25d, Band(diagram, "Wohnen", "Rest").Thickness);
    }

    [Fact]
    public void Gaps_SeparateNodes_AndTheColumnIsCentred()
    {
        var diagram = SankeyLayout.Arrange(
            [Node("A", 0), Node("B", 0), Node("X", 1)],
            [new("A", "X", 50), new("B", "X", 50)], new SankeyOptions(Height: 110, NodeGap: 10));

        Assert.Equal((0d, 50d), (Find(diagram, "A").Y, Find(diagram, "A").Height));
        Assert.Equal(60d, Find(diagram, "B").Y);
        Assert.Equal((5d, 100d), (Find(diagram, "X").Y, Find(diagram, "X").Height));
    }

    [Fact]
    public void Bands_DoNotCross_TheyFollowTheOrderOfTheOtherSide()
    {
        // Bänder in „falscher“ Reihenfolge übergeben: am Quellknoten liegen sie trotzdem in der Reihenfolge ihrer Ziele.
        var diagram = SankeyLayout.Arrange(
            [Node("Giro", 0), Node("Oben", 1), Node("Unten", 1)],
            [new("Giro", "Unten", 30), new("Giro", "Oben", 70)], NoGap);

        Assert.Equal(0d, Band(diagram, "Giro", "Oben").SourceY);
        Assert.Equal(70d, Band(diagram, "Giro", "Unten").SourceY);
    }

    [Fact]
    public void SmallNodes_AreMergedIntoOther_WithTheirSubnodes_AndSummedBands()
    {
        var diagram = SankeyLayout.Arrange(
            [
                Node("Giro", 0), Node("Karte", 0),
                Node("Wohnen", 1, true), Node("Kino", 1, true), Node("Zoo", 1, true),
                Node("Kino Snacks", 2, true),
            ],
            [
                new("Giro", "Wohnen", 900), new("Karte", "Wohnen", 80),
                new("Giro", "Kino", 10), new("Karte", "Kino", 5), new("Giro", "Zoo", 5),
                new("Kino", "Kino Snacks", 4),
            ],
            new SankeyOptions(Height: 100, NodeGap: 0, MergeShare: 0.05));

        var other = diagram.Nodes.Where(n => n.Node.Label == "Sonstige").ToList();
        Assert.Equal(2, other.Count);
        Assert.Equal(["Kino", "Zoo"], other.Single(n => n.Node.Column == 1).MergedLabels);
        Assert.Equal(["Kino Snacks"], other.Single(n => n.Node.Column == 2).MergedLabels);
        Assert.Equal("Wohnen", diagram.Nodes.First(n => n.Node.Column == 1).Node.Id);   // „Sonstige“ steht unten
        var otherId = other.Single(n => n.Node.Column == 1).Node.Id;
        Assert.Equal(15m, Band(diagram, "Giro", otherId).Value);
        Assert.Equal(5m, Band(diagram, "Karte", otherId).Value);
        Assert.DoesNotContain(diagram.Nodes, n => n.Node.Id is "Kino" or "Zoo" or "Kino Snacks");
    }

    [Fact]
    public void SingleSmallNode_AndNodesThatMayNotMerge_StayVisible()
    {
        var diagram = SankeyLayout.Arrange(
            [Node("Giro", 0), Node("Tagesgeld", 0), Node("Wohnen", 1, true), Node("Kino", 1, true)],
            [new("Giro", "Wohnen", 990), new("Giro", "Kino", 10), new("Tagesgeld", "Wohnen", 1)],
            new SankeyOptions(MergeShare: 0.05));

        Assert.Equal(["Giro", "Tagesgeld", "Wohnen", "Kino"], diagram.Nodes.Select(n => n.Node.Id));
    }

    [Fact]
    public void ZeroBandsAndNodesWithoutFlow_AreLeftOut()
    {
        var diagram = SankeyLayout.Arrange([Node("Giro", 0), Node("Leer", 1), Node("Wohnen", 1)],
            [new("Giro", "Leer", 0), new("Giro", "Wohnen", 10)], NoGap);

        Assert.Equal(["Giro", "Wohnen"], diagram.Nodes.Select(n => n.Node.Id));
        Assert.Single(diagram.Links);
        Assert.Same(SankeyDiagram.Empty, SankeyLayout.Arrange([Node("Giro", 0)], []));
    }

    [Fact]
    public void BandsMustPointRight_AndKnowTheirNodes()
    {
        Assert.Throws<ArgumentException>(() => SankeyLayout.Arrange([Node("A", 1), Node("B", 0)], [new("A", "B", 1)]));
        Assert.Throws<ArgumentException>(() => SankeyLayout.Arrange([Node("A", 0)], [new("A", "Fehlt", 1)]));
    }
}
