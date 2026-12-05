using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Eintrag einer Auswahlliste mit Anzeigetext.</summary>
public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record AccountOption(int? Id, string Name, string? Detail = null, AccountType? Type = null)
{
    public override string ToString() => Name;
}

public sealed record CategoryOption(int? Id, string Name, string Path, int Depth, CategoryDirection? Direction, string? Color)
{
    public double Indent => Depth * 16;

    public override string ToString() => Path;
}
