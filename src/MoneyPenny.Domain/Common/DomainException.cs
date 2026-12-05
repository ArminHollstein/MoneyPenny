namespace MoneyPenny.Domain.Common;

/// <summary>Verletzung einer fachlichen Regel; die Meldung ist für die Anzeige gedacht.</summary>
public class DomainException(string message) : Exception(message);
