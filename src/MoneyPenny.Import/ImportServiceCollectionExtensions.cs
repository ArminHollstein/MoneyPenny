using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;
using MoneyPenny.Import.Prices;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.Import;

public static class ImportServiceCollectionExtensions
{
    public static IServiceCollection AddMoneyPennyImport(this IServiceCollection services, string userAgentVersion)
    {
        // Kursquellen: in dieser Reihenfolge abgefragt; spätere nur für Wertpapiere, die noch keinen Kurs haben.
        services.AddSingleton(_ => new LangSchwarzPriceProvider(CreatePriceHttpClient(userAgentVersion)));
        services.AddSingleton<IPriceProvider>(sp => sp.GetRequiredService<LangSchwarzPriceProvider>());
        services.AddSingleton<IPriceHistoryProvider>(sp => sp.GetRequiredService<LangSchwarzPriceProvider>());
        services.AddSingleton(sp => new PreciousMetalPriceProvider(sp.GetRequiredService<LangSchwarzPriceProvider>()));
        services.AddSingleton<IPriceProvider>(sp => sp.GetRequiredService<PreciousMetalPriceProvider>());
        services.AddSingleton<IPriceHistoryProvider>(sp => sp.GetRequiredService<PreciousMetalPriceProvider>());
        services.AddSingleton<IStatementParser, CsvStatementParser>();
        services.AddSingleton<IPdfStatementReader, IngAccountStatementReader>();
        services.AddSingleton<ISecurityDocumentReader, IngSecurityDocumentReader>();
        services.AddSingleton<PdfReceiptTextReader>();
        // Factory: Der Container wählte sonst den Konstruktor mit (leerer) Formatliste.
        services.AddSingleton<IReceiptParser>(_ => new ReceiptParser());
        return services;
    }

    /// <summary>Für Kursabrufe: kurzer Timeout, damit ein langsamer Server die Oberfläche nicht lange blockiert.</summary>
    private static HttpClient CreatePriceHttpClient(string userAgentVersion)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"MoneyPenny/{userAgentVersion}");
        return http;
    }
}
