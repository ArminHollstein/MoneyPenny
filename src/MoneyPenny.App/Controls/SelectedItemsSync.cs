using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Gleicht die Mehrfachauswahl eines <see cref="MultiSelector"/> (z. B. DataGrid) oder einer <see cref="ListBox"/> mit einer
/// Liste des ViewModels ab – in beide Richtungen. <c>SelectedItems</c> ist dort schreibgeschützt und lässt sich nicht binden.
/// </summary>
public static class SelectedItemsSync
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target", typeof(IList), typeof(SelectedItemsSync), new PropertyMetadata(null, OnTargetChanged));

    /// <summary>Handler auf der Ziel-Liste, gemerkt zum Abmelden beim Wechsel der Liste.</summary>
    private static readonly DependencyProperty TargetHandlerProperty = DependencyProperty.RegisterAttached(
        "TargetHandler", typeof(NotifyCollectionChangedEventHandler), typeof(SelectedItemsSync));

    /// <summary>Verhindert, dass eine Seite die Änderung der anderen wieder zurückspiegelt.</summary>
    private static readonly DependencyProperty IsSyncingProperty = DependencyProperty.RegisterAttached(
        "IsSyncing", typeof(bool), typeof(SelectedItemsSync));

    public static IList? GetTarget(DependencyObject element) => (IList?)element.GetValue(TargetProperty);

    public static void SetTarget(DependencyObject element, IList? value) => element.SetValue(TargetProperty, value);

    private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Selector selector || SelectedItemsOf(selector) is null)
        {
            return;
        }
        selector.SelectionChanged -= OnSelectionChanged;
        if (e.OldValue is INotifyCollectionChanged oldTarget && selector.GetValue(TargetHandlerProperty) is NotifyCollectionChangedEventHandler oldHandler)
        {
            oldTarget.CollectionChanged -= oldHandler;
        }
        if (e.NewValue is IList)
        {
            selector.SelectionChanged += OnSelectionChanged;
            if (e.NewValue is INotifyCollectionChanged newTarget)
            {
                NotifyCollectionChangedEventHandler handler = (_, _) => CopyToSelector(selector);
                selector.SetValue(TargetHandlerProperty, handler);
                newTarget.CollectionChanged += handler;
            }
            CopyToTarget(selector);
        }
    }

    private static void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged von Kind-Elementen (z. B. ComboBox in einer Zelle) bubbelt hoch – nur die eigene Auswahl zählt.
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            CopyToTarget((Selector)sender);
        }
    }

    private static void CopyToTarget(Selector selector)
    {
        if (GetTarget(selector) is { } target && SelectedItemsOf(selector) is { } selected)
        {
            Sync(selector, () =>
            {
                target.Clear();
                foreach (var item in selected)
                {
                    target.Add(item);
                }
            });
        }
    }

    private static void CopyToSelector(Selector selector)
    {
        if (GetTarget(selector) is { } target && SelectedItemsOf(selector) is { } selected)
        {
            Sync(selector, () =>
            {
                selected.Clear();
                foreach (var item in target)
                {
                    if (selector.Items.Contains(item))
                    {
                        selected.Add(item);
                    }
                }
            });
        }
    }

    /// <summary>DataGrid und ListBox haben je ein eigenes <c>SelectedItems</c> – es gibt keine gemeinsame Basis dafür.</summary>
    private static IList? SelectedItemsOf(Selector selector) => selector switch
    {
        MultiSelector multi => multi.SelectedItems,
        ListBox list => list.SelectedItems,
        _ => null,
    };

    private static void Sync(Selector selector, Action copy)
    {
        if ((bool)selector.GetValue(IsSyncingProperty))
        {
            return;
        }
        selector.SetValue(IsSyncingProperty, true);
        try
        {
            copy();
        }
        finally
        {
            selector.SetValue(IsSyncingProperty, false);
        }
    }
}
