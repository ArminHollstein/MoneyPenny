using System.Diagnostics;
using System.IO;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Öffnet den Windows-Explorer – mit markierter Datei, oder im Ordner, wenn es die Datei (noch) nicht gibt.</summary>
public static class Explorer
{
    public static void ShowFile(string path)
    {
        var arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{Path.GetDirectoryName(path)}\"";
        Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
    }

    /// <summary>„Im Explorer zeigen“ als Folgeschritt einer Meldung.</summary>
    public static MessageAction ShowFileAction(string path) => new("Im Explorer zeigen", () =>
    {
        ShowFile(path);
        return Task.CompletedTask;
    });
}
