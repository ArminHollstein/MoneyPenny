namespace MoneyPenny.App.Infrastructure;

/// <summary>Der WPF-DatePicker arbeitet mit <see cref="DateTime"/>, die Domain mit <see cref="DateOnly"/>.</summary>
public static class DateConversions
{
    public static DateOnly? ToDateOnly(this DateTime? value) => value is { } d ? DateOnly.FromDateTime(d) : null;

    public static DateTime? ToDateTime(this DateOnly? value) => value?.ToDateTime(TimeOnly.MinValue);

    public static DateTime ToDateTime(this DateOnly value) => value.ToDateTime(TimeOnly.MinValue);

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
}

public static class ColorPalette
{
    public static IReadOnlyList<string> Colors { get; } =
    [
        "#5B8DEF", "#3FB68B", "#F2A93B", "#E06C75", "#8E7CC3", "#56B6C2",
        "#C678DD", "#D19A66", "#2EA043", "#FF6200", "#7F848E", "#E5C07B",
    ];
}
