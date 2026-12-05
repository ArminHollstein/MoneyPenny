using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Rules;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class RuleConditionViewModel : ObservableObject
{
    public static IReadOnlyList<Option<RuleField>> Fields { get; } =
        Enum.GetValues<RuleField>().Select(f => new Option<RuleField>(f, DisplayNames.Of(f))).ToList();

    public RuleConditionViewModel()
    {
        SelectedField = Fields[0];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAmount), nameof(Operators))]
    public partial Option<RuleField> SelectedField { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBetween))]
    public partial Option<RuleOperator>? SelectedOperator { get; set; }

    [ObservableProperty]
    public partial string? Text { get; set; }

    [ObservableProperty]
    public partial string? AmountFromText { get; set; }

    [ObservableProperty]
    public partial string? AmountToText { get; set; }

    public bool IsAmount => SelectedField.Value == RuleField.Amount;
    public bool IsBetween => SelectedOperator?.Value == RuleOperator.Between;

    public IReadOnlyList<Option<RuleOperator>> Operators =>
        Enum.GetValues<RuleOperator>().Where(o => o.AppliesTo(SelectedField.Value))
            .Select(o => new Option<RuleOperator>(o, DisplayNames.Of(o))).ToList();

    partial void OnSelectedFieldChanged(Option<RuleField> value)
    {
        var current = SelectedOperator?.Value;
        SelectedOperator = Operators.FirstOrDefault(o => o.Value == current) ?? Operators[0];
    }

    public static RuleConditionViewModel From(RuleCondition c)
    {
        var vm = new RuleConditionViewModel { SelectedField = Fields.First(f => f.Value == c.Field) };
        vm.SelectedOperator = vm.Operators.First(o => o.Value == c.Operator);
        vm.Text = c.Text;
        vm.AmountFromText = c.AmountFrom is { } from ? AmountParser.Format(from) : null;
        vm.AmountToText = c.AmountTo is { } to ? AmountParser.Format(to) : null;
        return vm;
    }

    public RuleConditionDraft ToDraft()
    {
        var op = SelectedOperator?.Value ?? RuleOperator.Contains;
        if (!IsAmount)
        {
            return new RuleConditionDraft(SelectedField.Value, op, Text, null, null);
        }

        var from = AmountParser.ParseOrNull(AmountFromText) ?? throw new DomainException("Bitte einen gültigen Betrag angeben (Ausgaben negativ).");
        decimal? to = null;
        if (op == RuleOperator.Between)
        {
            to = AmountParser.ParseOrNull(AmountToText) ?? throw new DomainException("Bitte beide Beträge für „zwischen“ angeben.");
        }
        return new RuleConditionDraft(SelectedField.Value, op, null, from, to);
    }
}
