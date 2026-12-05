using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Importing;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Data.Seeding;

/// <summary>Legt beim ersten Start Standardkategorien und die ING als Bank an.</summary>
internal static class DataSeeder
{
    private sealed record Seed(string Name, bool Fixed = false, SystemCategoryKey? Key = null, Seed[]? Children = null);

    private static Seed S(string name, params Seed[] children) => new(name, Children: children);
    private static Seed Fix(string name) => new(name, Fixed: true);
    private static Seed Sys(string name, SystemCategoryKey key, params Seed[] children) => new(name, Key: key, Children: children);

    private static readonly (Seed Root, string Color)[] Expenses =
    [
        (S("Wohnen", Fix("Miete"), Fix("Nebenkosten"), Fix("Strom"), Fix("Internet & Telefon"), Fix("Rundfunkbeitrag"), S("Einrichtung")), "#5B8DEF"),
        (S("Lebensmittel", S("Supermarkt"), S("Bäckerei"), S("Getränke")), "#3FB68B"),
        (S("Mobilität", S("Kraftstoff"), S("ÖPNV"), Fix("Kfz-Versicherung"), Fix("Kfz-Steuer"), S("Werkstatt"), S("Parken")), "#F2A93B"),
        (S("Versicherungen", Fix("Haftpflicht"), Fix("Hausrat"), Fix("Krankenversicherung"), Fix("Berufsunfähigkeit"), Fix("Rechtsschutz")), "#8E7CC3"),
        (S("Gesundheit", S("Apotheke"), S("Arzt"), S("Sport & Fitness")), "#E06C75"),
        (S("Freizeit", S("Restaurant & Café"), S("Hobbys"), S("Urlaub"), Fix("Streaming & Abos"), S("Kultur")), "#E5C07B"),
        (S("Shopping", S("Kleidung"), S("Elektronik"), S("Drogerie"), S("Geschenke")), "#C678DD"),
        (S("Bildung", S("Bücher"), S("Kurse")), "#56B6C2"),
        (S("Spenden"), "#98C379"),
        (S("Gebühren", Fix("Kontoführung"), Sys("Depotgebühren", SystemCategoryKey.DepotFees)), "#ABB2BF"),
        (S("Steuern", Sys("Kapitalertragsteuer", SystemCategoryKey.CapitalGainsTax), S("Einkommensteuer")), "#D19A66"),
        (S("Sonstige Ausgaben"), "#7F848E"),
    ];

    private static readonly (Seed Root, string Color)[] Income =
    [
        (S("Gehalt"), "#2EA043"),
        (Sys("Kapitalerträge", SystemCategoryKey.CapitalIncome,
            Sys("Dividenden", SystemCategoryKey.Dividends), Sys("Zinsen", SystemCategoryKey.Interest)), "#1F9E89"),
        (S("Nebeneinkünfte"), "#3FB950"),
        (S("Erstattungen"), "#56D364"),
        (S("Geschenke erhalten"), "#7EE787"),
        (S("Sonstige Einnahmen"), "#8B949E"),
    ];

    public static async Task SeedAsync(MoneyPennyDbContext db, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(ct))
        {
            AddCategories(db, Income, CategoryDirection.Income);
            AddCategories(db, Expenses, CategoryDirection.Expense);
        }
        if (!await db.Banks.AnyAsync(ct))
        {
            db.Banks.Add(new Bank { Name = "ING", Bic = "INGDDEFFXXX", Color = "#FF6200" });
        }
        await SeedBuiltInProfilesAsync(db, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Mitgelieferte Profile pflegt die App selbst: Sie werden bei jedem Start auf den aktuellen Stand gebracht,
    /// damit Korrekturen (z. B. neue ING-Spalten) auch in bestehenden Datenbanken ankommen.
    /// </summary>
    private static async Task SeedBuiltInProfilesAsync(MoneyPennyDbContext db, CancellationToken ct)
    {
        const string ingName = "ING (CSV-Export)";
        var ing = await db.ImportProfiles.FirstOrDefaultAsync(p => p.IsBuiltIn && p.Name == ingName, ct);
        if (ing is null)
        {
            ing = new ImportProfile { Name = ingName, IsBuiltIn = true };
            db.ImportProfiles.Add(ing);
        }
        CsvLayout.Ing.ApplyTo(ing);
    }

    private static void AddCategories(MoneyPennyDbContext db, (Seed Root, string Color)[] roots, CategoryDirection direction)
    {
        var order = 0;
        foreach (var (root, color) in roots)
        {
            db.Categories.Add(Build(root, direction, color, order++));
        }
    }

    private static Category Build(Seed seed, CategoryDirection direction, string? color, int order) => new()
    {
        Name = seed.Name,
        Direction = direction,
        IsFixedCost = seed.Fixed,
        SystemKey = seed.Key,
        Color = color,
        SortOrder = order,
        Children = (seed.Children ?? []).Select((child, i) => Build(child, direction, null, i)).ToList(),
    };
}
