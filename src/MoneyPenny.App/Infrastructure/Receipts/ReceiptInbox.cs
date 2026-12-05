using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>
/// Überwacht den in den Einstellungen gewählten Bon-Ordner (z. B. OneDrive „Kassenbons“, in den das Handy Fotos legt). Neue
/// Dateien werden nur gemeldet – „Prüfen“ öffnet den Bon-Dialog für jede nacheinander; nichts wird automatisch gebucht,
/// nichts im Ordner verschoben oder gelöscht.
/// </summary>
public sealed partial class ReceiptInbox(ReceiptService receipts, AppSettingsStore settings, ReceiptScanner scanner, DialogService dialogs,
    ILogger<ReceiptInbox> log) : ObservableObject
{
    /// <summary>Schreibt das Handy oder OneDrive eine Datei, kommen mehrere Ereignisse kurz hintereinander.</summary>
    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(2);

    /// <summary>Gesperrte oder noch nicht geladene Dateien werden nach dieser Zeit erneut versucht.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private readonly ReceiptFolderScan _scan = new();
    private readonly HashSet<string> _announced = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> _pending = [];
    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _timer;
    private bool _scanning;
    private bool _reviewing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPending), nameof(PendingText))]
    public partial int PendingCount { get; set; }

    public bool HasPending => PendingCount > 0;

    public string PendingText => PendingCount == 1 ? "1 neuer Kassenbon im Bon-Ordner" : $"{PendingCount} neue Kassenbons im Bon-Ordner";

    public bool IsActive => _watcher is not null;

    /// <summary>Nach dem Entsperren und nach jeder Änderung der Einstellung: Überwachung (neu) starten oder beenden.</summary>
    public void Restart()
    {
        Stop();
        var folder = settings.Current.ReceiptFolder;
        if (!settings.Current.WatchReceiptFolder || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return;
        }

        _timer = new DispatcherTimer { Interval = Debounce };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await ScanAsync();
        };
        _watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, EnableRaisingEvents = true };
        _watcher.Created += OnFolderChanged;
        _watcher.Renamed += OnFolderChanged;
        _watcher.Changed += OnFolderChanged;
        log.LogInformation("Bon-Ordner wird überwacht");
        _ = ScanAsync();
    }

    private void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        _timer?.Stop();
        _timer = null;
        _pending = [];
        PendingCount = 0;
    }

    /// <summary>Ereignisse kommen aus einem Hintergrund-Thread; gesucht wird auf dem UI-Thread, gebündelt nach kurzer Pause.</summary>
    private void OnFolderChanged(object sender, FileSystemEventArgs e)
    {
        if (ReceiptFolderScan.Extensions.Contains(Path.GetExtension(e.FullPath)))
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Schedule(Debounce));
        }
    }

    private void Schedule(TimeSpan delay)
    {
        if (_timer is null)
        {
            return;
        }
        _timer.Stop();
        _timer.Interval = delay;
        _timer.Start();
    }

    public async Task ScanAsync()
    {
        if (_scanning || _reviewing || settings.Current.ReceiptFolder is not { } folder)
        {
            return;
        }
        _scanning = true;
        try
        {
            var result = await _scan.FindNewAsync(folder, await receipts.GetKnownFileHashesAsync());
            _pending = result.NewFiles;
            PendingCount = _pending.Count;
            AnnounceNew();
            if (result.HasUnreadableFiles)
            {
                Schedule(RetryAfter);
            }
        }
        catch (Exception ex)
        {
            // Ordner weg, keine Rechte, Datenbank gesperrt: still protokollieren, die nächste Änderung versucht es erneut.
            log.LogWarning(ex, "Bon-Ordner konnte nicht durchsucht werden");
        }
        finally
        {
            _scanning = false;
        }
    }

    /// <summary>Jede Datei wird nur einmal gemeldet, auch wenn sie länger ungeprüft bleibt; der Zähler zeigt sie weiter an.</summary>
    private void AnnounceNew()
    {
        var fresh = _pending.Where(_announced.Add).Count();
        if (fresh > 0)
        {
            dialogs.ShowInfo(fresh == 1 ? "Neuer Kassenbon" : "Neue Kassenbons",
                $"{(fresh == 1 ? "Ein neuer Kassenbon liegt" : $"{fresh} neue Kassenbons liegen")} im Bon-Ordner. Prüfen und übernehmen?",
                new MessageAction("Prüfen", ReviewAsync));
        }
    }

    /// <summary>Bon-Dialog für jede neue Datei nacheinander; Abbrechen beendet die Reihe, die übrigen bleiben offen.</summary>
    public async Task ReviewAsync()
    {
        if (_reviewing)
        {
            return;
        }
        _reviewing = true;
        try
        {
            foreach (var path in _pending.Where(File.Exists).ToList())
            {
                if (await scanner.ScanAsync(path, fromInbox: true) == ReceiptScanOutcome.Cancelled)
                {
                    break;
                }
            }
        }
        finally
        {
            _reviewing = false;
        }
        await ScanAsync();
    }
}
