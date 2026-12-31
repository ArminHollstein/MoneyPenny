using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels;

/// <summary>Eine Zeile des Bons in der Vorschau; die Positionen des gewählten Artikels sind hervorgehoben.</summary>
public sealed record ReceiptPreviewLine(ReceiptViewLine Line, bool IsHighlighted)
{
    public string Text => Line.Text;
    public bool IsDiscount => Line.IsDiscount;
    public string AmountText => MoneyFormat.Format(Line.Amount);

    /// <summary>Eigener Artikelname, falls er vom Bontext abweicht (z. B. „Milch 1,5%“ statt „JA H-MILCH 1,5% 1L“).</summary>
    public string? ArticleName => Line.ArticleName.Length > 0 && !Line.ArticleName.Equals(Line.Text, StringComparison.CurrentCultureIgnoreCase)
        ? Line.ArticleName
        : null;

    public string? QuantityText => Line.Quantity is { } quantity and not 1m ? $"{quantity.ToString("0.###", MoneyFormat.Culture)} ×" : null;
}

/// <summary>
/// Vorschau eines gespeicherten Bons auf der Artikelseite: Bild (Foto oder erste PDF-Seite) und Positionen, die des gewählten
/// Artikels hervorgehoben. Wechselt die Auswahl schnell, gewinnt der zuletzt angeforderte Bon.
/// </summary>
public sealed partial class ReceiptPreviewViewModel(ReceiptService receipts, ReceiptPreviewRenderer renderer, ILogger<ReceiptPreviewViewModel> log)
    : ObservableObject
{
    private int _request;

    public ObservableCollection<ReceiptPreviewLine> Lines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    public partial ImageSource? Image { get; set; }

    public bool HasImage => Image is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>„Musterladen · 28.11.2026 · Summe 4,24 €“ – auch Titel der Großansicht.</summary>
    [ObservableProperty]
    public partial string? Caption { get; set; }

    [ObservableProperty]
    public partial string? NoImageText { get; set; }

    /// <summary>Die mit dem Bon verknüpfte Buchung; <c>null</c>, wenn der Bon nur abgelegt ist.</summary>
    [ObservableProperty]
    public partial int? TransactionId { get; set; }

    public async Task LoadAsync(int receiptId, int highlightArticleId)
    {
        var request = ++_request;
        IsLoading = true;
        try
        {
            var view = await receipts.GetViewAsync(receiptId);
            var image = view.Image is { } stored ? await RenderAsync(stored.Data) : null;
            if (request != _request)
            {
                return;
            }
            Caption = $"{view.Merchant} · {view.PurchaseDate:dd.MM.yyyy} · Summe {MoneyFormat.Format(view.Total)}";
            TransactionId = view.TransactionId;
            Lines.ReplaceWith(view.Lines.Select(l => new ReceiptPreviewLine(l, l.ArticleId == highlightArticleId)));
            Image = image;
            NoImageText = image is not null ? null
                : view.Image is null ? "Zu diesem Bon ist kein Bild abgelegt."
                : "Das Bild des Bons lässt sich nicht anzeigen.";
        }
        finally
        {
            if (request == _request)
            {
                IsLoading = false;
            }
        }
    }

    public void Clear()
    {
        _request++;
        Lines.Clear();
        Image = null;
        Caption = null;
        NoImageText = null;
        TransactionId = null;
        IsLoading = false;
    }

    private async Task<ImageSource?> RenderAsync(byte[] content)
    {
        try
        {
            return await renderer.RenderImageAsync(content);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            log.LogWarning(ex, "Vorschau des Kassenbons nicht darstellbar");
            return null;
        }
    }
}
