using Microsoft.EntityFrameworkCore;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.SampleData;

/// <summary>
/// Füllt eine frisch angelegte Datenbank mit erfundenen, reproduzierbaren Beispieldaten (3 Jahre bis heute). Weitere Teile:
/// Sparbrief und Steuern, Edelmetalle, Vormerkungen und Importe, Kassenbons (je eine eigene Datei).
/// </summary>
internal sealed partial class SampleDataBuilder(MoneyPennyDbContext db, DateOnly today)
{
    /// <summary>Für die übrigen Teildateien, die die Parameter des Primärkonstruktors nicht sehen.</summary>
    private MoneyPennyDbContext Db => db;

    private DateOnly Today => today;

    private const int Years = 3;

    private readonly Random _random = new(42);
    private readonly DateOnly _start = new(today.Year - Years, today.Month, 1);
    private Dictionary<string, Category> _categories = [];
    private Account _checking = null!, _savings = null!, _card = null!, _settlement = null!, _loan = null!;
    private Depot _depot = null!;

    public async Task BuildAsync()
    {
        _categories = await db.Categories.ToDictionaryAsync(c => c.Name);
        var ing = await db.Banks.FirstAsync();
        var testbank = new Bank { Name = "Testbank", Bic = "TESTDEFFXXX", Color = "#2D7DD2" };
        db.Banks.Add(testbank);

        _checking = NewAccount("Girokonto", ing, AccountType.Checking, "DE02500105170137075030", 7500, "#FF6200", 0);
        _savings = NewAccount("Tagesgeld", ing, AccountType.Savings, "DE89370400440532013000", 10000, "#2EA043", 1, interest: 2.5m);
        _card = NewAccount("Kreditkarte", testbank, AccountType.CreditCard, null, 0, "#8E7CC3", 2);
        _settlement = NewAccount("Depot-Verrechnung", ing, AccountType.Checking, "DE75512108001245126199", 4500, "#56B6C2", 3);
        _loan = NewAccount("Autokredit", testbank, AccountType.Loan, null, -9000, "#E06C75", 4, interest: 4.9m);
        db.Accounts.AddRange(_checking, _savings, _card, _settlement, _loan);
        await db.SaveChangesAsync();

        var tags = new Dictionary<string, Tag>
        {
            ["Urlaub"] = new() { Name = "Urlaub", Color = "#E5C07B" },
            ["Geschenk"] = new() { Name = "Geschenk", Color = "#C678DD" },
            ["Steuerrelevant"] = new() { Name = "Steuerrelevant", Color = "#D19A66" },
        };
        db.Tags.AddRange(tags.Values);

        for (var month = _start; month <= today; month = month.AddMonths(1))
        {
            AddMonth(month, tags);
        }
        AddRefundsAndOddities(tags);
        AddSavingsCertificate();
        AddPensionContract();
        AddTaxDetails();
        AddPendingBookings();
        AddWebsitesAndNotes();
        await db.SaveChangesAsync();

        await AddDepotAsync();
        await db.SaveChangesAsync();
        await AddPreciousMetalsAsync();
        await db.SaveChangesAsync();

        await AddReceiptsAsync();

        AddRulesBudgetsAndRecurring();
        AddImportBatches();
        await db.SaveChangesAsync();
    }

    private Account NewAccount(string name, Bank bank, AccountType type, string? iban, decimal opening, string color, int order,
        decimal? interest = null) => new()
    {
        Name = name, Bank = bank, Type = type, Iban = iban, OpeningBalance = opening, OpeningDate = _start,
        Color = color, InterestRate = interest, SortOrder = order,
    };

    // ---------- Monatliche Buchungen ----------

    private void AddMonth(DateOnly month, Dictionary<string, Tag> tags)
    {
        var raise = ((month.Year - _start.Year) * 12 + month.Month - _start.Month) / 12; // jährliche Erhöhungen

        AddSalary(month, 3200m + raise * 120m);
        AddFixedCosts(month, raise);
        AddGroceries(month);
        AddEverydayExpenses(month);
        AddSeasonal(month, tags);
        AddTransfers(month);
    }

    private void AddSalary(DateOnly month, decimal net)
    {
        Add(_checking, Day(month, 28), net, "Beispiel Software GmbH", "Gehalt " + month.ToString("MM/yyyy"), "Gehalt");
        if (month.Month == 11)
        {
            Add(_checking, Day(month, 29), Math.Round(net * 0.6m, 2), "Beispiel Software GmbH", "Sonderzahlung", "Gehalt");
        }
    }

    private void AddFixedCosts(DateOnly month, int raise)
    {
        Add(_checking, Day(month, 3), -(950m + raise * 30m), "Hausverwaltung Muster", "Miete " + month.ToString("MM/yyyy"), "Miete");
        Add(_checking, Day(month, 5), -(68m + raise * 6m), "Stadtwerke Beispielstadt", "Abschlag Strom", "Strom");
        Add(_checking, Day(month, 6), -39.99m, "Telekom Beispiel", "Internet & Telefon", "Internet & Telefon");
        Add(_checking, Day(month, 7), -218.40m, "Beispiel Krankenkasse", "Zusatzbeitrag", "Krankenversicherung");
        Add(_checking, Day(month, 10), -13.99m, "StreamFlix", "Abo", "Streaming & Abos");
        Add(_checking, Day(month, 10), -10.99m, "Klangwelt Music", "Abo", "Streaming & Abos");
        Add(_checking, Day(month, 12), -29.90m, "FitZone Studio", "Mitgliedsbeitrag", "Sport & Fitness");
        Add(_checking, Day(month, 15), -4.90m, "ING", "Kontoführung", "Kontoführung");

        if (month.Month is 1 or 4 or 7 or 10)
        {
            Add(_checking, Day(month, 15), -55.08m, "ARD ZDF Deutschlandradio", "Rundfunkbeitrag", "Rundfunkbeitrag");
        }
        if (month.Month == 1)
        {
            Add(_checking, Day(month, 20), -84.20m, "Beispiel Versicherung", "Privathaftpflicht", "Haftpflicht");
        }
        if (month.Month is 3 or 9)
        {
            Add(_checking, Day(month, 20), -(298m + raise * 12m), "Beispiel Autoversicherung", "Kfz-Versicherung", "Kfz-Versicherung");
        }
        if (month.Month == 6)
        {
            Add(_checking, Day(month, 18), -147m, "Zulassungsstelle", "Kfz-Steuer", "Kfz-Steuer");
        }
        if (month.Month == 12)
        {
            Add(_checking, Day(month, 12), -60m, "Tierhilfe Beispiel e.V.", "Spende", "Spenden");
        }
        if (month.Month is 3 or 6 or 9 or 12)
        {
            Add(_savings, Day(month, 28), Amount(18, 45), "ING", "Zinsen Tagesgeld", "Zinsen");
        }
    }

    private void AddGroceries(DateOnly month)
    {
        string[] shops = ["REWE Markt", "EDEKA Beispiel", "LIDL Filiale", "ALDI SUED"];
        for (var i = 0; i < _random.Next(7, 11); i++)
        {
            var date = Day(month, _random.Next(1, 29));
            var amount = -Amount(14, 92);
            if (_random.Next(10) == 0)
            {
                AddSplitGrocery(date, amount, -Amount(6, 18), Pick(shops));
                continue;
            }
            Add(_checking, date, amount, Pick(shops), "Kartenzahlung", "Supermarkt");
        }
        for (var i = 0; i < _random.Next(2, 5); i++)
        {
            Add(_checking, Day(month, _random.Next(1, 29)), -Amount(3, 14), "Backstube Muster", "Kartenzahlung", "Bäckerei");
        }
    }

    /// <summary>Einkauf mit Drogerieartikeln: eine Buchung, auf zwei Kategorien aufgeteilt.</summary>
    private void AddSplitGrocery(DateOnly date, decimal groceries, decimal drugstore, string shop)
    {
        if (date > today)
        {
            return;
        }
        var tx = Transaction.Create(_checking.Id, date, groceries + drugstore, shop, "Kartenzahlung");
        tx.SetAmountAndSplits(groceries + drugstore,
            [new SplitLine(groceries, Id("Supermarkt")), new SplitLine(drugstore, Id("Drogerie"), "Drogerieartikel")]);
        db.Transactions.Add(tx);
    }

    private void AddEverydayExpenses(DateOnly month)
    {
        for (var i = 0; i < _random.Next(2, 6); i++)
        {
            Add(_card, RandomDay(month), -Amount(18, 74), Pick("Trattoria Roma", "Cafe Sonnenschein", "Burgerhaus", "Sushi Bar Kyoto"),
                "Kreditkartenzahlung", "Restaurant & Café");
        }
        for (var i = 0; i < 2; i++)
        {
            Add(_checking, RandomDay(month), -Amount(48, 82), Pick("Aral Tankstelle", "Shell Station", "JET Tankstelle"), "Kraftstoff", "Kraftstoff");
        }
        Add(_checking, Day(month, 2), -49m, "Verkehrsverbund Beispiel", "Deutschlandticket", "ÖPNV");
        if (_random.Next(3) == 0)
        {
            Add(_checking, RandomDay(month), -Amount(5, 38), "Apotheke am Markt", "Kartenzahlung", "Apotheke");
        }
        if (_random.Next(4) == 0)
        {
            Add(_card, RandomDay(month), -Amount(25, 140), Pick("Modehaus Beispiel", "Schuh & Co", "Outdoor Express"), "Onlinekauf", "Kleidung");
        }
        if (_random.Next(6) == 0)
        {
            Add(_card, RandomDay(month), -Amount(35, 320), Pick("Elektro Markt", "Technikwelt Shop"), "Onlinekauf", "Elektronik");
        }
        if (_random.Next(5) == 0)
        {
            Add(_checking, RandomDay(month), -Amount(12, 60), "Kino & Theater", "Eintritt", "Kultur");
        }
        if (_random.Next(8) == 0)
        {
            Add(_checking, RandomDay(month), -Amount(30, 190), "Werkstatt Meier", "Inspektion/Reparatur", "Werkstatt");
        }
        // Absichtlich unkategorisiert
        if (_random.Next(2) == 0)
        {
            Add(_checking, RandomDay(month), -Amount(5, 60), Pick("PayPal Europe", "Amazon Payments", "Bargeldauszahlung"), "Kartenzahlung", null);
        }
        if (_random.Next(7) == 0)
        {
            Add(_checking, RandomDay(month), Amount(10, 80), "Privatperson Beispiel", "Rückzahlung Auslage", null);
        }
    }

    private void AddSeasonal(DateOnly month, Dictionary<string, Tag> tags)
    {
        if (month.Month is 7 or 8)
        {
            Add(_card, Day(month, 10), -Amount(700, 1300), "Hotel Meerblick", "Unterkunft Sommerurlaub", "Urlaub").Tags.Add(tags["Urlaub"]);
            Add(_card, Day(month, 4), -Amount(250, 520), "Beispiel Airlines", "Flug", "Urlaub").Tags.Add(tags["Urlaub"]);
        }
        if (month.Month == 12)
        {
            for (var i = 0; i < 4; i++)
            {
                Add(_card, Day(month, _random.Next(5, 22)), -Amount(20, 90),
                    Pick("Spielwaren Bunt", "Buchhandlung Lesezeit", "Geschenkideen24"), "Weihnachtsgeschenk", "Geschenke").Tags.Add(tags["Geschenk"]);
            }
        }
        if (month.Month == 4)
        {
            Add(_checking, Day(month, 22), Amount(250, 900), "Finanzamt Beispielstadt", "Einkommensteuererstattung", "Erstattungen")
                .Tags.Add(tags["Steuerrelevant"]);
        }
    }

    /// <summary>Umbuchungen: Tagesgeld, Verrechnungskonto, Kreditrate, Kreditkartenabrechnung.</summary>
    private void AddTransfers(DateOnly month)
    {
        AddTransfer(_checking, _savings, Day(month, 29), 250, "Sparrate");
        AddTransfer(_checking, _settlement, Day(month, 29), 400, "Sparplan Depot");
        AddTransfer(_checking, _loan, Day(month, 15), 230, "Kreditrate");

        var cardSpent = db.ChangeTracker.Entries<Transaction>()
            .Select(e => e.Entity)
            .Where(t => t.AccountId == _card.Id && t.BookingDate.Year == month.Year && t.BookingDate.Month == month.Month)
            .Sum(t => -t.Amount);
        if (cardSpent > 0)
        {
            AddTransfer(_checking, _card, Day(month, 28), cardSpent, "Kreditkartenabrechnung " + month.ToString("MM/yyyy"));
        }
    }

    private void AddTransfer(Account from, Account to, DateOnly date, decimal amount, string purpose)
    {
        if (date <= today)
        {
            db.Transfers.Add(Transfer.Create(from, to, date, amount, purpose));
        }
    }

    private void AddRefundsAndOddities(Dictionary<string, Tag> tags)
    {
        // Erstattungsüberschuss: Retoure höher als die sonstigen Käufe der Kategorie im Monat
        Add(_card, today.AddDays(-40), Amount(380, 480), "Technikwelt Shop", "Erstattung Retoure", "Elektronik");
        Add(_checking, today.AddDays(-75), Amount(30, 70), "Krankenkasse Bonus", "Bonusprogramm", "Erstattungen");
        Add(_checking, today.AddDays(-200), Amount(80, 150), "Beispiel Software GmbH", "Reisekostenabrechnung", "Nebeneinkünfte")
            .Tags.Add(tags["Steuerrelevant"]);
    }

    // ---------- Depot ----------

    private async Task AddDepotAsync()
    {
        _depot = new Depot { Name = "Hauptdepot", DepotNumber = "1234567890", SettlementAccountId = _settlement.Id, BankId = _settlement.BankId };
        db.Depots.Add(_depot);

        var etf = NewSecurity("iShares Core MSCI World (Beispiel)", "IE00B4L5Y983", "A0RPWH", SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Accumulating, 78m, 0.011m);
        var allWorld = NewSecurity("Vanguard FTSE All-World Dist (Beispiel)", "IE00B3RBWM25", "A1JX51", SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Distributing, 90m, 0.010m);
        var software = NewSecurity("Beispiel Software AG", "DE0007164600", "716460", SecurityType.Stock, AssetClass.Equities, DistributionPolicy.Distributing, 105m, 0.016m);
        var devices = NewSecurity("Beispiel Devices Inc.", "US0378331005", "865985", SecurityType.Stock, AssetClass.Equities, DistributionPolicy.Distributing, 150m, 0.018m);
        var bonds = NewSecurity("Staatsanleihen ETF (Beispiel)", "IE00B3F81R35", "A0RGCW", SecurityType.Etf, AssetClass.Bonds, DistributionPolicy.Accumulating, 125m, 0.002m);
        (etf.Security.TerPercent, allWorld.Security.TerPercent, bonds.Security.TerPercent) = (0.20m, 0.22m, 0.07m);
        PricedSecurity[] all = [etf, allWorld, software, devices, bonds];
        db.Securities.AddRange(all.Select(s => s.Security));
        await db.SaveChangesAsync();

        var plan = new SavingsPlan { DepotId = _depot.Id, SecurityId = etf.Security.Id, Amount = 300, DayOfMonth = 3, StartDate = _start.AddMonths(1) };
        var plan2 = new SavingsPlan { DepotId = _depot.Id, SecurityId = allWorld.Security.Id, Amount = 100, DayOfMonth = 5, StartDate = _start.AddMonths(6) };
        db.SavingsPlans.AddRange(plan, plan2);
        await db.SaveChangesAsync();

        db.SecurityPrices.AddRange(all.SelectMany(s => s.CreatePrices()));

        foreach (var date in plan.DueDates(today)) Buy(etf, date, plan.Amount, plan.Id);
        foreach (var date in plan2.DueDates(today)) Buy(allWorld, date, plan2.Amount, plan2.Id);

        var stockBuy = _start.AddMonths(4).AddDays(11);
        Buy(software, _start.AddMonths(2).AddDays(9), 2000, null);
        Buy(devices, stockBuy, 1500, null);
        Buy(bonds, _start.AddMonths(8).AddDays(6), 1000, null);
        Sell(devices, _start.AddMonths(26), 0.5m, stockBuy);

        AddDividends(software, [5], 2.35m);
        AddDividends(allWorld, [3, 6, 9, 12], 0.42m);
        AddDividends(devices, [2, 5, 8, 11], 0.24m);
        AddDepotFees();
    }

    private PricedSecurity NewSecurity(string name, string isin, string wkn, SecurityType type, AssetClass assetClass,
        DistributionPolicy distribution, decimal startPrice, decimal weeklyVolatility)
    {
        if (type != SecurityType.PreciousMetal && !Isin.TryNormalize(isin, out _))
        {
            throw new InvalidOperationException($"Ungültige ISIN {isin}.");
        }
        var security = new Security { Name = name, Isin = isin, Wkn = wkn, Type = type, AssetClass = assetClass, DistributionPolicy = distribution };
        return new PricedSecurity(security, _start, today, startPrice, weeklyVolatility, _random);
    }

    private void Buy(PricedSecurity s, DateOnly date, decimal amount, int? planId)
    {
        if (date > today) return;
        var price = s.PriceAt(date);
        Record(new SecurityTransaction
        {
            Type = SecurityTransactionType.Buy, SecurityId = s.Security.Id, Date = date, Price = price,
            Quantity = Math.Round(amount / price, 4), Fees = planId is null ? 1.50m : 0m, SavingsPlanId = planId,
        }, s.Security.Name);
    }

    private void Sell(PricedSecurity s, DateOnly date, decimal fraction, DateOnly boughtOn)
    {
        if (date > today) return;
        var quantity = Math.Round(HeldAt(s.Security.Id, date) * fraction, 4);
        var price = s.PriceAt(date);
        var gain = Math.Max(0, (price - s.PriceAt(boughtOn)) * quantity);
        Record(new SecurityTransaction
        {
            Type = SecurityTransactionType.Sell, SecurityId = s.Security.Id, Date = date, Price = price,
            Quantity = quantity, Fees = 1.50m, Taxes = Math.Round(gain * 0.26375m, 2),
        }, s.Security.Name);
    }

    private void AddDividends(PricedSecurity s, int[] months, decimal perShare)
    {
        for (var year = _start.Year; year <= today.Year; year++)
        {
            foreach (var month in months)
            {
                var date = new DateOnly(year, month, 15);
                var quantity = HeldAt(s.Security.Id, date);
                if (date > today || quantity <= 0)
                {
                    continue;
                }
                var gross = Math.Round(quantity * perShare, 2);
                Record(new SecurityTransaction
                {
                    Type = SecurityTransactionType.Dividend, SecurityId = s.Security.Id, Date = date,
                    Quantity = quantity, Amount = gross, Taxes = Math.Round(gross * 0.26375m, 2),
                }, s.Security.Name);
            }
        }
    }

    private void AddDepotFees()
    {
        for (var date = new DateOnly(_start.Year, 12, 31); date <= today; date = date.AddYears(1))
        {
            Record(new SecurityTransaction { Type = SecurityTransactionType.Fee, Date = date, Amount = 12.50m }, "Depotgebühr");
        }
    }

    private decimal HeldAt(int securityId, DateOnly date) => db.ChangeTracker.Entries<SecurityTransaction>()
        .Select(e => e.Entity)
        .Where(t => t.SecurityId == securityId && t.Date <= date && t.ChangesQuantity)
        .Sum(t => t.Type is SecurityTransactionType.Sell or SecurityTransactionType.DeliveryOut ? -t.Quantity : t.Quantity);

    /// <summary>Legt den Depotvorgang samt Buchung auf dem Verrechnungskonto an.</summary>
    private void Record(SecurityTransaction st, string counterparty)
    {
        st.DepotId = _depot.Id;
        st.Validate();
        if (st.CashAmount is { } cash)
        {
            var tx = Transaction.Create(_settlement.Id, st.Date, cash, counterparty, st.Type.ToString(), kind: st.CashKind);
            tx.SetAmountAndSplits(cash, st.CashSplits(SystemCategoryId));
            st.CashTransaction = tx;
        }
        db.SecurityTransactions.Add(st);
    }

    private int? SystemCategoryId(SystemCategoryKey key) => _categories.Values.FirstOrDefault(c => c.SystemKey == key)?.Id;

    // ---------- Regeln, Budgets, Daueraufträge ----------

    private void AddRulesBudgetsAndRecurring()
    {
        AddRule("Supermärkte", 10, "Supermarkt", "REWE", "EDEKA", "LIDL", "ALDI");
        AddRule("Tankstellen", 20, "Kraftstoff", "Aral", "Shell", "JET");
        AddRule("Streaming", 30, "Streaming & Abos", "StreamFlix", "Klangwelt");
        AddRule("Restaurants", 40, "Restaurant & Café", "Trattoria", "Cafe", "Burgerhaus", "Sushi");

        foreach (var (category, amount) in new[] { ("Lebensmittel", 420m), ("Freizeit", 250m), ("Mobilität", 280m), ("Shopping", 150m) })
        {
            db.Budgets.Add(new Budget { CategoryId = Id(category), MonthlyAmount = amount, ValidFrom = _start });
        }

        AddRecurring("Miete", "Hausverwaltung Muster", -980m, "Miete", RecurrenceInterval.Monthly, 3);
        AddRecurring("Gehalt", "Beispiel Software", 3440m, "Gehalt", RecurrenceInterval.Monthly, 28);
        AddRecurring("StreamFlix", "StreamFlix", -13.99m, "Streaming & Abos", RecurrenceInterval.Monthly, 10);
        AddRecurring("Rundfunkbeitrag", "ARD ZDF", -55.08m, "Rundfunkbeitrag", RecurrenceInterval.Quarterly, 15);
    }

    private void AddRule(string name, int priority, string category, params string[] counterpartyParts) =>
        db.CategoryRules.Add(new CategoryRule
        {
            Name = name,
            Priority = priority,
            CategoryId = Id(category),
            Conditions = [new RuleCondition { Field = RuleField.Counterparty, Operator = RuleOperator.Regex, Text = string.Join("|", counterpartyParts) }],
        });

    private void AddRecurring(string name, string pattern, decimal amount, string category, RecurrenceInterval interval, int day)
    {
        var next = Day(today, day);
        if (next <= today)
        {
            next = interval == RecurrenceInterval.Monthly ? next.AddMonths(1) : interval.AddTo(next);
        }
        db.RecurringTransactions.Add(new RecurringTransaction
        {
            AccountId = _checking.Id, Name = name, CounterpartyPattern = pattern, ExpectedAmount = amount,
            CategoryId = Id(category), Interval = interval, NextDueDate = next,
        });
    }

    // ---------- Helfer ----------

    private Transaction Add(Account account, DateOnly date, decimal amount, string counterparty, string purpose, string? category)
    {
        var tx = Transaction.Create(account.Id, date, amount, counterparty, purpose, category is null ? null : Id(category));
        if (date <= today)
        {
            db.Transactions.Add(tx);
        }
        return tx;
    }

    private int Id(string category) => _categories.TryGetValue(category, out var c)
        ? c.Id
        : throw new InvalidOperationException($"Kategorie „{category}“ nicht gefunden.");

    private DateOnly RandomDay(DateOnly month) => Day(month, _random.Next(1, 29));

    private decimal Amount(int min, int max) => Math.Round(min + (decimal)_random.NextDouble() * (max - min), 2);

    private string Pick(params string[] values) => values[_random.Next(values.Length)];

    private static DateOnly Day(DateOnly month, int day) =>
        new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
}
