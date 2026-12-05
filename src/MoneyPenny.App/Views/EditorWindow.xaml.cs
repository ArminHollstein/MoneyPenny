using System.Windows;
using MoneyPenny.App.Controls;
using MoneyPenny.App.ViewModels.Editors;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Views;

/// <summary>Gemeinsamer Rahmen aller Bearbeitungsdialoge; der Inhalt kommt per DataTemplate aus EditorTemplates.xaml.</summary>
public partial class EditorWindow
{
    public EditorWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        ContentRendered += (_, _) => FocusInitialField();
    }

    /// <summary>Ohne Eingabefeld der Hauptbutton – bei Löschdialogen „Abbrechen“, damit ein versehentliches Enter nichts löscht.</summary>
    private void FocusInitialField()
    {
        var destructive = DataContext is EditorViewModel { IsDestructive: true };
        InitialFocus.FocusInitial(Body, destructive ? [CancelButton] : [SaveButton, CancelButton]);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is EditorViewModel old)
        {
            old.CloseRequested -= OnCloseRequested;
        }
        if (e.NewValue is EditorViewModel editor)
        {
            editor.CloseRequested += OnCloseRequested;
            Width = editor.DialogWidth;
            SaveButton.Appearance = editor.IsDestructive ? ControlAppearance.Danger : ControlAppearance.Primary;
        }
    }

    private void OnCloseRequested(bool saved) => DialogResult = saved;
}
