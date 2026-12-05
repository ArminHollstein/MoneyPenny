using System.IO;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Receipts;
using Wpf.Ui;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Verteilt abgelegte oder per „Öffnen mit“ übergebene Dateien nach Inhalt: Kontoauszüge (CSV oder PDF) in die
/// Importvorschau, erkannte Depot-Belege in den Beleg-Import, Fotos und übrige PDFs in den Kassenbon-Dialog – egal, auf welcher
/// Seite sie abgelegt wurden.
/// </summary>
public sealed class ImportFileRouter(ImportService imports, ImportViewModel import, DepotsViewModel depots, INavigationService navigation,
    DialogService dialogs, ISecurityDocumentReader securityDocuments, ReceiptScanner receipts)
{
    private enum FileKind { Statement, SecurityDocument, Receipt }

    public async Task OpenAsync(IReadOnlyList<string> paths)
    {
        var statements = new List<string>();
        var documents = new List<string>();
        var receiptFiles = new List<string>();
        foreach (var path in paths.Where(File.Exists))
        {
            switch (await ClassifyAsync(path))
            {
                case FileKind.SecurityDocument: documents.Add(path); break;
                case FileKind.Receipt: receiptFiles.Add(path); break;
                default: statements.Add(path); break;
            }
        }

        foreach (var receipt in receiptFiles)
        {
            await receipts.ScanAsync(receipt);
        }

        if (documents.Count > 0)
        {
            navigation.Navigate(typeof(DepotsPage));
            await depots.OnNavigatedToAsync();
            await depots.ImportDocumentFilesAsync(documents);
        }
        if (statements.Count > 0)
        {
            navigation.Navigate(typeof(ImportPage));
            await import.OnNavigatedToAsync();
            await import.LoadFileAsync(statements[0]);
            if (statements.Count > 1)
            {
                dialogs.ShowInfo("Ein Kontoauszug nach dem anderen",
                    $"Geöffnet ist „{Path.GetFileName(statements[0])}“. Die übrigen {statements.Count - 1} Kontoauszug-Datei(en) bitte nach diesem Import einzeln ablegen.");
            }
        }
    }

    /// <summary>
    /// Fotos sind Kassenbons. Ein PDF ist Kontoauszug, erkannter Depot-Beleg oder sonst Kassenbon; alles andere (CSV) geht in
    /// den Kontoauszug-Import, der unbekannte Formate selbst meldet.
    /// </summary>
    private async Task<FileKind> ClassifyAsync(string path)
    {
        var content = await File.ReadAllBytesAsync(path);
        return ReceiptFileType.Detect(content) switch
        {
            ReceiptFileKind.Jpeg or ReceiptFileKind.Png or ReceiptFileKind.Heic => FileKind.Receipt,
            ReceiptFileKind.Pdf when imports.IsPdfStatement(content) => FileKind.Statement,
            ReceiptFileKind.Pdf => IsRecognizedSecurityDocument(content) ? FileKind.SecurityDocument : FileKind.Receipt,
            _ => FileKind.Statement,
        };
    }

    private bool IsRecognizedSecurityDocument(byte[] content)
    {
        try
        {
            return securityDocuments.Read(content).Kind != SecurityDocumentKind.Unknown;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
