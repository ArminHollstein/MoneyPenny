namespace MoneyPenny.Application.Navigation;

/// <summary>
/// Seite, deren Filter- und Auswahlstand sich sichern und später wiederherstellen lässt (Memento).
/// Der Snapshot ist für den Verlauf undurchsichtig; nur die Seite selbst kennt seinen Aufbau.
/// </summary>
/// <remarks>
/// <see cref="Capture"/> läuft beim Verlassen der Seite, <see cref="Restore"/> beim Zurückspringen vor dem Laden der Seite.
/// <c>Restore</c> lädt nicht selbst neu; Auswahlen aus Listen, die erst das Laden aufbaut (Konto, Kategorie, Depot), merkt
/// es sich über ihre Id vor – wie die Vorbelegung über <c>PrepareFilter</c>.
/// </remarks>
public interface IFilterState
{
    object Capture();

    void Restore(object snapshot);
}
