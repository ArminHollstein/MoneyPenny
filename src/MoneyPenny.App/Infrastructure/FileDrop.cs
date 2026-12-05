using System.Windows;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Ziehen und Ablegen von Dateien auf Seiten, die Importdateien annehmen.</summary>
public static class FileDrop
{
    public static void OnDragOver(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    public static async Task OpenAsync(DragEventArgs e, ImportFileRouter router)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            await router.OpenAsync(files);
        }
    }
}
