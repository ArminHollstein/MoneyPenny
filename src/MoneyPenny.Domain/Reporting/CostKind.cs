namespace MoneyPenny.Domain.Reporting;

/// <summary>Art einer Ausgabe: regelmäßig und kaum beeinflussbar (Fixkosten) oder alles übrige.</summary>
public enum CostKind
{
    Fixed,
    Variable,
}
