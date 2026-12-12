using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MoneyPenny.Application;
using MoneyPenny.Data;
using MoneyPenny.Mcp;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Platform;
using MoneyPenny.Platform.Logging;
using MoneyPenny.Platform.Security;

// Ohne UTF-8 schreibt .NET unter Windows in der OEM-Codepage; Claude liest stderr als UTF-8 („›“, Umlaute).
Console.OutputEncoding = Encoding.UTF8;

// stdout gehört dem MCP-Protokoll – Meldungen vor dem Start gehen ausschließlich nach stderr.
if (!DatabasePathArgument.TryResolve(args, out var databasePath))
{
    Console.Error.WriteLine("Nach --db fehlt der Pfad zur Datenbank.");
    return 1;
}

var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { Args = args });
builder.Logging.AddProvider(new FileLoggerProvider(AppPaths.LogFolder, filePrefix: "mcp-"));

// Bewusst nur lesende Dienste: keine Import-, Regel- oder Sicherungsdienste, auch wenn sie in der Application-Schicht liegen.
builder.Services.AddMoneyPennyData(databasePath);
builder.Services.AddMoneyPennyApplication();
builder.Services.AddSingleton<IHelloVault>(_ => new WindowsHelloVault(databasePath, AppPaths.DataFolder));
builder.Services.AddSingleton<DatabaseAccess>();

// Maskierung: Eine Registry für die ganze Sitzung, damit dieselbe Person überall dasselbe Pseudonym behält.
builder.Services.AddSingleton<ICounterpartyClassifier>(CounterpartyClassifier.CreateDefault());
builder.Services.AddSingleton<PseudonymRegistry>();
builder.Services.AddSingleton<KnownContractNumbers>();
builder.Services.AddSingleton<TransactionMasker>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new() { Name = "MoneyPenny", Version = ServerVersion.Text };
        options.ServerInstructions = ServerInstructions.Text;
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
return 0;
