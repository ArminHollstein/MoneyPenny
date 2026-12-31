using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using MoneyPenny.App.ViewModels.Editors;

namespace MoneyPenny.App.Tests;

/// <summary>
/// Lädt die Dialogvorlagen mit den echten Ressourcen der App. Ein fehlender StaticResource-Schlüssel fiele sonst erst beim
/// Öffnen des Dialogs auf (Absturz zur Laufzeit).
/// </summary>
public class EditorTemplateTests
{
    [Fact]
    public void AllEditorTemplates_Load_AndReceiptDialogAndArticlesPageRender()
    {
        Exception? error = null;
        var loaded = 0;
        object? rowStyle = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                // Die Buchungsliste baut ihren Zeilenstil darauf auf; greift stattdessen der WPF-Grundstil, wird die Tabelle weiß.
                rowStyle = app.TryFindResource("DefaultDataGridRowStyle");
                // Wie der Theme-Dienst beim Start: WPF-UI braucht die Akzentfarben als Ressourcen.
                Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(System.Windows.Media.Color.FromRgb(0x63, 0x66, 0xF1),
                    Wpf.Ui.Appearance.ApplicationTheme.Dark);
                foreach (var template in AllDataTemplates(app.Resources))
                {
                    template.LoadContent();
                    loaded++;
                }

                var editor = new ReceiptEditorViewModel(null!, null!, null!, null!, null!, null!, NullLogger<ReceiptEditorViewModel>.Instance);
                var host = new ContentControl { Content = editor };
                host.Measure(new Size(1180, 900));
                host.Arrange(new Rect(0, 0, 1180, 900));
                host.UpdateLayout();

                var profileEditor = new ReceiptProfileEditorViewModel(null!);
                profileEditor.Initialize(Domain.Receipts.BuiltInReceiptProfiles.All[0]);
                host.Content = profileEditor;
                host.Measure(new Size(620, 900));
                host.Arrange(new Rect(0, 0, 620, 900));
                host.UpdateLayout();

                var page = new Views.Pages.ArticlesPage(new ViewModels.ArticlesViewModel(null!, null!, null!, null!, null!, new ViewModels.ReceiptPreviewViewModel(null!, null!, null!), null!, null!) { GroupByCategory = true });
                page.Measure(new Size(1400, 900));
                page.Arrange(new Rect(0, 0, 1400, 900));
                page.UpdateLayout();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.True(loaded > 20, $"{loaded} Vorlagen geladen");
        Assert.Equal(typeof(DataGridRow), Assert.IsType<Style>(rowStyle).TargetType);
    }

    /// <summary>
    /// Die Dialogvorlagen der eigenen Wörterbücher, gezielt über ihre Schlüssel: Alle Werte aufzuzählen würde auch Stile erzeugen,
    /// die auf WPF-UI-Ressourcen aufbauen, die erst der laufende Theme-Dienst vollständig setzt.
    /// </summary>
    private static IEnumerable<DataTemplate> AllDataTemplates(ResourceDictionary dictionary) =>
        dictionary.MergedDictionaries
            .Where(d => d.Source?.OriginalString.Contains("Resources/", StringComparison.OrdinalIgnoreCase) == true)
            .SelectMany(d => d.Keys.OfType<DataTemplateKey>().Select(key => (DataTemplate)d[key]));
}
