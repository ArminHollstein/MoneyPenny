using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace MoneyPenny.Platform.Logging;

/// <summary>
/// Schreibt ein Protokoll je Tag (moneypenny-JJJJ-MM-TT.log) in einen lokalen Ordner und löscht Dateien,
/// die älter als <see cref="RetentionDays"/> sind. Bewusst schlicht: eine Zeile je Eintrag, Ausnahmen darunter.
/// Mit eigenem <c>filePrefix</c> (z. B. „mcp-“) schreiben mehrere Programme in denselben Ordner, ohne sich gegenseitig
/// Dateien zu löschen.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public const int RetentionDays = 30;
    public const string DefaultFilePrefix = "moneypenny-";

    private readonly Lock _gate = new();
    private readonly string _folder;
    private readonly string _filePrefix;

    public FileLoggerProvider(string folder, string filePrefix = DefaultFilePrefix)
    {
        _folder = folder;
        _filePrefix = filePrefix;
        Directory.CreateDirectory(folder);
        DeleteOldFiles();
    }

    public string CurrentFile => Path.Combine(_folder, $"{_filePrefix}{DateTime.Now:yyyy-MM-dd}.log");

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, ShortName(categoryName));

    public void Dispose()
    {
    }

    internal void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var text = new StringBuilder()
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ').Append(LevelText(level)).Append(' ').Append(category).Append(": ")
            .AppendLine(LogSanitizer.Mask(message));
        if (exception is not null)
        {
            text.AppendLine(LogSanitizer.Mask(exception.ToString()));
        }

        lock (_gate)
        {
            try
            {
                File.AppendAllText(CurrentFile, text.ToString(), Encoding.UTF8);
            }
            catch (IOException)
            {
                // Protokollieren darf die App nie zum Absturz bringen (z. B. Datei kurz von einem Editor gesperrt).
            }
        }
    }

    private void DeleteOldFiles()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, $"{_filePrefix}*.log"))
        {
            if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-RetentionDays))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // Beim nächsten Start erneut versuchen.
                }
            }
        }
    }

    /// <summary>"MoneyPenny.App.ViewModels.ImportViewModel" → "ImportViewModel".</summary>
    private static string ShortName(string category) => category[(category.LastIndexOf('.') + 1)..];

    private static string LevelText(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---",
    };
}

internal sealed partial class FileLogger(FileLoggerProvider provider, string category) : ILogger
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            provider.Write(category, logLevel, FormatGerman(state) ?? formatter(state, exception), exception);
        }
    }

    /// <summary>
    /// Setzt die Platzhalter der Meldungsvorlage selbst ein: Microsoft.Extensions.Logging formatiert kulturunabhängig
    /// ("11/10/2026", "-1146.90"), im Protokoll sollen Datum und Beträge deutsch erscheinen.
    /// </summary>
    private static string? FormatGerman<TState>(TState state)
    {
        if (state is not IReadOnlyList<KeyValuePair<string, object?>> { Count: > 0 } values
            || values[^1] is not { Key: "{OriginalFormat}", Value: string template })
        {
            return null;
        }
        var index = 0;
        return Placeholder().Replace(template, m =>
        {
            var value = index < values.Count - 1 ? values[index++].Value : null;
            var format = m.Groups["format"].Success ? m.Groups["format"].Value : DefaultFormat(value);
            return value switch
            {
                null => "–",
                IFormattable formattable => formattable.ToString(format, German),
                _ => value.ToString() ?? "",
            };
        });
    }

    private static string? DefaultFormat(object? value) => value switch
    {
        DateOnly => "dd.MM.yyyy",
        DateTime => "dd.MM.yyyy HH:mm:ss",
        decimal => "#,##0.00##",
        _ => null,
    };

    [GeneratedRegex(@"(?<!\{)\{(?<name>[^{}:,]+)(?:,[^{}:]*)?(?::(?<format>[^{}]*))?\}(?!\})")]
    private static partial Regex Placeholder();
}

/// <summary>Kürzt IBANs auf die letzten vier Stellen – das Protokoll soll ohne Bedenken weitergegeben werden können.</summary>
public static partial class LogSanitizer
{
    public static string Mask(string text) =>
        IbanPattern().Replace(text, m =>
        {
            var compact = m.Value.Replace(" ", "");
            return $"{compact[..2]}…{compact[^4..]}";
        });

    // Lookarounds statt \b: IBANs stehen auch in Dateinamen wie "20250119_Umsatzanzeige_DE…csv" direkt hinter "_".
    [GeneratedRegex(@"(?<![0-9A-Z])[A-Z]{2}\d{2}(?: ?[0-9A-Z]{4}){3,7}(?: ?[0-9A-Z]{1,3})?(?![0-9A-Z])")]
    private static partial Regex IbanPattern();
}
