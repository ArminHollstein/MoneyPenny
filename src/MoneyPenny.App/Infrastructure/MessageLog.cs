using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MoneyPenny.App.Infrastructure;

public enum MessageKind
{
    Success,
    Info,
    Warning,
    Error,
}

/// <summary>Folgeschritt zu einer Meldung, z. B. „Anzeigen“ für die betroffenen Buchungen.</summary>
public sealed record MessageAction(string Text, Func<Task> Execute);

/// <summary>Eine angezeigte Meldung mit Zeitpunkt – für den Meldungsverlauf.</summary>
public sealed record AppMessage(DateTime Time, MessageKind Kind, string Title, string Text, MessageAction? Action = null)
{
    /// <summary>Titel nur, wenn er mehr sagt als die Art („Erledigt“ statt „Erledigt · Erledigt“).</summary>
    public string Heading => Title == KindText ? KindText : $"{KindText} · {Title}";

    public string TimeText => Time.ToString("HH:mm:ss");
    public string KindText => Kind switch
    {
        MessageKind.Success => "Erledigt",
        MessageKind.Info => "Hinweis",
        MessageKind.Warning => "Warnung",
        _ => "Fehler",
    };
}

/// <summary>
/// Meldungen der laufenden Sitzung, die neueste zuerst. Snackbars verschwinden nach einigen Sekunden; hier lassen sie sich
/// vollständig nachlesen. Ungelesene zählt die Glocke in der Navigation.
/// </summary>
public sealed partial class MessageLog : ObservableObject
{
    private const int MaxEntries = 200;

    public ObservableCollection<AppMessage> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    public partial int UnreadCount { get; private set; }

    public bool HasUnread => UnreadCount > 0;

    public void Add(MessageKind kind, string title, string text, MessageAction? action = null)
    {
        Entries.Insert(0, new AppMessage(DateTime.Now, kind, title, text, action));
        if (Entries.Count > MaxEntries)
        {
            Entries.RemoveAt(Entries.Count - 1);
        }
        UnreadCount++;
    }

    public void MarkAllRead() => UnreadCount = 0;

    public void Clear()
    {
        Entries.Clear();
        UnreadCount = 0;
    }
}
