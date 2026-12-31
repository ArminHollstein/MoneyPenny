using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using MoneyPenny.App.Controls;
using MoneyPenny.App.ViewModels.Editors;

namespace MoneyPenny.App.Tests;

/// <summary>
/// Jede Schaltfläche mit Text ist per Alt+Buchstabe bedienbar: Die Steuerelemente zeigen „_“ als Zugriffstaste an, jeder feste
/// Text in den XAML-Dateien hat eine, und innerhalb eines Bereichs (Seite samt Navigation, Reiter, Dialog samt Fußleiste,
/// Kontextmenü) kommt kein Buchstabe doppelt vor – sonst springt Alt+Buchstabe nur zwischen den Treffern hin und her.
/// </summary>
public class AccessKeyTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly HashSet<string> TextControls =
        ["Button", "ToggleButton", "CheckBox", "RadioButton", "ToggleSwitch", "HyperlinkButton", "DropDownButton", "SplitButton"];

    /// <summary>Bereiche mit eigenem Fenster bzw. Popup: Die Buchstaben der Umgebung gelten dort nicht.</summary>
    private static readonly HashSet<string> IsolatedScopes = ["ContextMenu", "DropDownButton.Flyout"];

    private static readonly HashSet<string> NestedScopes = ["TabItem", "DataTemplate"];

    [Fact]
    public void Controls_ShowUnderscoreAsAccessKey()
    {
        var report = new List<string>();
        RunOnSta(() =>
        {
            // Nur die WPF-UI-Wörterbücher: Eine zweite App-Instanz im selben Prozess (siehe EditorTemplateTests) ist nicht erlaubt.
            var navItem = new Wpf.Ui.Controls.NavigationViewItem { Content = "Konten" };
            NavigationAccessKey.SetText(navItem, "_Konten");
            Control[] controls =
            [
                new Wpf.Ui.Controls.Button { Content = "_Speichern" },
                new CheckBox { Content = "_Fixkosten" },
                new RadioButton { Content = "_Ausgabe" },
                new Wpf.Ui.Controls.ToggleSwitch { Content = "_Aktiv" },
                new Wpf.Ui.Controls.HyperlinkButton { Content = "_Alle anzeigen" },
                navItem,
            ];
            var panel = new StackPanel();
            panel.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Dark });
            panel.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
            foreach (var control in controls.Where(c => c != navItem))
            {
                panel.Children.Add(control);
            }
            // Die Vorlage des Eintrags greift erst innerhalb einer Navigation.
            var navigation = new Wpf.Ui.Controls.NavigationView();
            navigation.MenuItems.Add(navItem);
            panel.Children.Add(navigation);
            panel.Measure(new Size(800, 800));
            panel.Arrange(new Rect(0, 0, 800, 800));
            panel.UpdateLayout();
            report.AddRange(controls.Where(c => !Descendants(c).OfType<AccessText>().Any()).Select(c => c.GetType().Name));
        });
        Assert.Empty(report);
    }

    [Fact]
    public void EveryTextButton_HasAccessKey()
    {
        var entries = AllEntries().ToList();
        var missing = entries.Where(e => e.Key is null).Select(e => $"{e.File}: „{e.Text}“").ToList();
        Assert.True(entries.Count > 100, $"Nur {entries.Count} Texte gefunden – liest der Test die XAML-Dateien noch?");
        Assert.True(missing.Count == 0, "Ohne Zugriffstaste:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void AccessKeys_AreUniquePerScope()
    {
        var entries = AllEntries().Where(e => e.Key is not null).ToList();
        var conflicts = new List<string>();
        foreach (var group in entries.GroupBy(e => e.File))
        {
            var list = group.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                for (var j = i + 1; j < list.Count; j++)
                {
                    if (list[i].Key == list[j].Key && Overlap(list[i].Scope, list[j].Scope))
                    {
                        conflicts.Add($"{group.Key}: „{list[i].Text}“ und „{list[j].Text}“ ({list[i].Key})");
                    }
                }
            }
        }
        Assert.True(conflicts.Count == 0, "Doppelte Zugriffstasten:\n" + string.Join("\n", conflicts));
    }

    /// <summary>Zwei Bereiche sind gleichzeitig sichtbar, wenn einer den anderen enthält (z. B. Seite und Reiter).</summary>
    private static bool Overlap(string a, string b) => a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal);

    private sealed record Entry(string File, string Scope, string Text, char? Key);

    private static IEnumerable<Entry> AllEntries()
    {
        var app = Path.Combine(SourceRoot(), "src", "MoneyPenny.App");
        var navKeys = NavigationKeys(Path.Combine(app, "Views", "MainWindow.xaml")).ToList();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(app, "Views", "Pages"), "*.xaml"))
        {
            var name = Path.GetFileName(file);
            foreach (var nav in navKeys)
            {
                yield return new Entry(name, "/", "Navigation " + nav, KeyOf(nav));
            }
            foreach (var entry in Scan(name, XDocument.Load(file).Root!, "/"))
            {
                yield return entry;
            }
        }
        foreach (var file in new[] { Path.Combine(app, "Views", "LoginWindow.xaml"), Path.Combine(app, "Views", "EditorWindow.xaml") })
        {
            foreach (var entry in Scan(Path.GetFileName(file), XDocument.Load(file).Root!, "/"))
            {
                yield return entry;
            }
        }
        foreach (var entry in EditorTemplateEntries(Path.Combine(app, "Resources", "EditorTemplates.xaml")))
        {
            yield return entry;
        }
    }

    /// <summary>Jede Dialogvorlage zusammen mit der Fußleiste ihres Dialogs: „Abbrechen“ (bzw. „Schließen“) und dem Text des Hauptbuttons.</summary>
    private static IEnumerable<Entry> EditorTemplateEntries(string file)
    {
        var root = XDocument.Load(file).Root!;
        foreach (var template in root.Elements().Where(e => e.Name.LocalName == "DataTemplate"))
        {
            var scope = $"/{template.Attribute("DataType")?.Value}/";
            foreach (var footer in FooterTexts(template.Attribute("DataType")?.Value))
            {
                yield return new Entry("EditorTemplates.xaml", scope, footer, KeyOf(footer));
            }
            foreach (var entry in Scan("EditorTemplates.xaml", template, scope, nested: false))
            {
                yield return entry;
            }
        }
    }

    private static IEnumerable<string> FooterTexts(string? dataType)
    {
        var typeName = dataType?.Split(':').Last().TrimEnd('}');
        var type = typeof(EditorViewModel).Assembly.GetTypes().FirstOrDefault(t => t.Name == typeName);
        if (type is null || !typeof(EditorViewModel).IsAssignableFrom(type))
        {
            yield return "_Abbrechen";
            yield break;
        }
        var editor = (EditorViewModel)RuntimeHelpers.GetUninitializedObject(type);
        // Ein Dialog, der nie speichert (z. B. die Bild-Großansicht), zeigt den Hauptbutton nicht – sein Text zählt dann nicht. Hängt
        // ShowSaveButton vom Inhalt ab, wirft es am leeren Objekt, und der Text wird geprüft.
        var saveText = TryGet<bool?>(() => editor.ShowSaveButton) == false ? null : TryGet(() => editor.SaveButtonText);
        foreach (var text in new[] { TryGet(() => editor.CancelButtonText) ?? "_Abbrechen", saveText, TryGet(() => editor.SecondaryButtonText) })
        {
            if (text is not null)
            {
                yield return text;
            }
        }
    }

    private static T? TryGet<T>(Func<T?> getter)
    {
        try
        {
            return getter();
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static IEnumerable<Entry> Scan(string file, XElement element, string scope, bool nested = true)
    {
        foreach (var child in element.Elements())
        {
            var name = child.Name.LocalName;
            if (name.EndsWith(".ItemTemplate", StringComparison.Ordinal) || name.EndsWith(".CellTemplate", StringComparison.Ordinal))
            {
                continue; // Wiederholte Zeilen: Buttons dort haben bewusst keine Zugriffstaste.
            }
            var childScope = IsolatedScopes.Contains(name) ? $"#{file}{child.GetHashCode()}/"
                : nested && NestedScopes.Contains(name) ? $"{scope}{name}{child.GetHashCode()}/"
                : scope;
            var text = name == "MenuItem" ? child.Attribute("Header")?.Value
                : TextControls.Contains(name) ? child.Attribute("Content")?.Value
                : null;
            if (text is not null && !text.StartsWith('{'))
            {
                yield return new Entry(file, childScope, text, KeyOf(text));
            }
            foreach (var entry in Scan(file, child, childScope, nested))
            {
                yield return entry;
            }
        }
    }

    private static IEnumerable<string> NavigationKeys(string mainWindow) =>
        XDocument.Load(mainWindow).Descendants()
            .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "NavigationAccessKey.Text")?.Value)
            .OfType<string>();

    private static char? KeyOf(string text)
    {
        var index = text.IndexOf('_');
        return index >= 0 && index + 1 < text.Length ? char.ToLowerInvariant(text[index + 1]) : null;
    }

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "MoneyPenny.App")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new DirectoryNotFoundException("Quellverzeichnis nicht gefunden.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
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
    }
}
