using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

/// <summary>Positionen einer Art (Aktien, ETFs, …) als aufklappbare Tabelle der Depotseite.</summary>
public sealed partial class PositionGroupViewModel : ObservableObject
{
    private readonly ISet<SecurityType> _collapsed;

    /// <param name="collapsed">Eingeklappte Arten; geteilt mit der Seite, damit der Zustand beim Neuaufbau erhalten bleibt.</param>
    public PositionGroupViewModel(SecurityType type, IReadOnlyList<PositionView> positions, decimal depotValue, ISet<SecurityType> collapsed)
    {
        _collapsed = collapsed;
        Type = type;
        Positions = positions;
        var group = PositionGroup.Of(positions);
        Share = group.ShareOf(depotValue);
        HeaderText = HeaderOf(type, group, depotValue);
        IsExpanded = !collapsed.Contains(type);
    }

    public SecurityType Type { get; }

    public IReadOnlyList<PositionView> Positions { get; }

    /// <summary>Anteil am Depotwert; <c>null</c> bei einem Depot ohne Wert.</summary>
    public decimal? Share { get; }

    /// <summary>Tooltip des Diagramm-Symbols in der Gruppenzeile.</summary>
    public string ChartToolTip => $"Wertverlauf der {DisplayNames.Plural(Type)} anzeigen";

    /// <summary>„ETFs · 4 Positionen · 52.310,40 € · G/V +9.120,00 € (21,1 %) · 68,0 % des Depots“.</summary>
    public string HeaderText { get; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            _collapsed.Remove(Type);
        }
        else
        {
            _collapsed.Add(Type);
        }
    }

    /// <summary>Gruppiert die Positionen nach Art in der Reihenfolge Aktie, ETF, Fonds, Anleihe; je Gruppe nach Name.</summary>
    public static IReadOnlyList<PositionGroupViewModel> Build(IEnumerable<PositionView> positions, decimal depotValue, ISet<SecurityType> collapsed) =>
        positions.GroupBy(p => p.Security.Type)
            .OrderBy(g => g.Key)
            .Select(g => new PositionGroupViewModel(g.Key, g.OrderBy(p => p.Security.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), depotValue, collapsed))
            .ToList();

    private static string HeaderOf(SecurityType type, PositionGroup group, decimal depotValue)
    {
        var parts = new List<string>
        {
            DisplayNames.Plural(type),
            group.Count == 1 ? "1 Position" : $"{group.Count} Positionen",
            MoneyFormat.Format(group.MarketValue),
            $"G/V {MoneyFormat.Format(group.UnrealizedGain, signed: true)} ({MoneyFormat.Percent(group.UnrealizedGainPercent)})",
        };
        if (group.ShareOf(depotValue) is { } share)
        {
            parts.Add($"{MoneyFormat.Percent(share)} des Depots");
        }
        return string.Join(" · ", parts);
    }
}
