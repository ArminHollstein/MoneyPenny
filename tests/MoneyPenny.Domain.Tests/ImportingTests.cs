using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class ImportFingerprintTests
{
    private static readonly DateOnly Day = new(2026, 10, 20);

    [Fact]
    public void IdenticalBookingsInOneFile_GetDifferentHashes()
    {
        var coffee = new FingerprintSource(Day, -3.50m, "Bäckerei", "Kartenzahlung");

        var hashes = ImportFingerprint.ComputeAll(1, [coffee, coffee]);

        Assert.NotEqual(hashes[0], hashes[1]);
    }

    [Fact]
    public void OverlappingExports_ProduceSameHashes()
    {
        var a = new FingerprintSource(Day, -3.50m, "Bäckerei", "x");
        var b = new FingerprintSource(Day.AddDays(1), 2000m, "Arbeitgeber", "Gehalt");

        var first = ImportFingerprint.ComputeAll(1, [a, a, b]);
        var second = ImportFingerprint.ComputeAll(1, [a, a]);

        Assert.Equal(first.Take(2), second);
    }

    [Fact]
    public void Normalization_IgnoresCaseAndWhitespace()
    {
        var a = ImportFingerprint.ComputeAll(1, [new FingerprintSource(Day, -1m, "REWE  Markt", " Einkauf ")]);
        var b = ImportFingerprint.ComputeAll(1, [new FingerprintSource(Day, -1m, "rewe markt", "einkauf")]);

        Assert.Equal(a, b);
    }

    [Fact]
    public void DifferentAccounts_GetDifferentHashes()
    {
        var row = new FingerprintSource(Day, -1m, "x", "y");

        Assert.NotEqual(ImportFingerprint.ComputeAll(1, [row]), ImportFingerprint.ComputeAll(2, [row]));
    }
}

public class DuplicateDetectorTests
{
    private static readonly DateOnly Day = new(2026, 10, 20);

    [Fact]
    public void Classify_DistinguishesImportedManualAndNew()
    {
        var row = new FingerprintSource(Day, -50m, "Stadtwerke", "Abschlag");
        var hash = ImportFingerprint.ComputeAll(1, [row])[0];

        var imported = new DuplicateDetector([new ExistingBooking(hash, Day, -50m, "Stadtwerke")]);
        var manual = new DuplicateDetector([new ExistingBooking(null, Day, -50m, "STADTWERKE")]);
        var otherImport = new DuplicateDetector([new ExistingBooking("anderer-hash", Day, -50m, "Stadtwerke")]);

        Assert.Equal(DuplicateStatus.Duplicate, imported.ClassifyAll([new(hash, null, row)])[0]);
        Assert.Equal(DuplicateStatus.PossibleDuplicate, manual.ClassifyAll([new(hash, null, row)])[0]);
        Assert.Equal(DuplicateStatus.New, new DuplicateDetector([new ExistingBooking("anderer-hash", Day.AddDays(1), -50m, "Stadtwerke")])
            .ClassifyAll([new(hash, null, row)])[0]);
        Assert.Equal(DuplicateStatus.PossibleDuplicate, otherImport.ClassifyAll([new(hash, null, row)])[0]);
    }

    [Fact]
    public void ClassifyAll_CountsImportedBookingsWithSameDateAndAmount()
    {
        // Schon importiert (z. B. aus der CSV): zwei Einkäufe über 4,90 € am selben Tag; die PDF-Datei hat andere Texte.
        var existing = new[] { new ExistingBooking("csv-1", Day, -4.90m, "Bäcker"), new ExistingBooking("csv-2", Day, -4.90m, "Bäcker") };
        var detector = new DuplicateDetector(existing);
        FingerprintSource Pdf(string purpose) => new(Day, -4.90m, "VISA Bäcker", purpose);

        var statuses = detector.ClassifyAll([new("pdf-1", null, Pdf("Karte 1")), new("pdf-2", null, Pdf("Karte 2")), new("pdf-3", null, Pdf("Karte 3"))]);

        Assert.Equal([DuplicateStatus.PossibleDuplicate, DuplicateStatus.PossibleDuplicate, DuplicateStatus.New], statuses);
    }

    [Fact]
    public void ClassifyAll_SameFingerprintConsumesItsBookingFirst()
    {
        var known = new ExistingBooking("a", Day, -4.90m, "Bäcker");
        var detector = new DuplicateDetector([known]);
        var row = new FingerprintSource(Day, -4.90m, "Bäcker", "");

        // Die zweite Zeile ist die bekannte – die erste ist trotzdem neu, weil die vorhandene Buchung schon vergeben ist.
        var statuses = detector.ClassifyAll([new("b", null, row), new("a", null, row)]);

        Assert.Equal([DuplicateStatus.New, DuplicateStatus.Duplicate], statuses);
    }
}

public class TransferMatcherTests
{
    private static readonly DateOnly Day = new(2026, 11, 2);

    [Fact]
    public void Match_FindsOppositeAmountOnOtherAccountWithinThreeDays()
    {
        var result = TransferMatcher.Match(
            [new TransferProbe(0, 1, Day, -500m)],
            [
                new TransferCandidate(10, 2, Day.AddDays(4), 500m),
                new TransferCandidate(11, 2, Day.AddDays(1), 500m),
                new TransferCandidate(12, 1, Day, 500m),
                new TransferCandidate(13, 3, Day, -500m),
            ]);

        Assert.Equal(11, result[0].TransactionId);
    }

    [Fact]
    public void Match_UsesEachCandidateOnlyOnce_PreferringClosestDate()
    {
        var result = TransferMatcher.Match(
            [new TransferProbe(0, 1, Day, -500m), new TransferProbe(1, 1, Day.AddDays(2), -500m)],
            [new TransferCandidate(10, 2, Day.AddDays(2), 500m)]);

        Assert.Equal(10, Assert.Single(result).Value.TransactionId);
        Assert.True(result.ContainsKey(1));
    }

    [Fact]
    public void Match_ReturnsNothingWithoutCandidates()
    {
        Assert.Empty(TransferMatcher.Match([new TransferProbe(0, 1, Day, -5m)], []));
    }
}

public class StatementBalancesTests
{
    [Fact]
    public void Analyze_DescendingFile_LikeIng()
    {
        // ING: neueste Buchung zuerst, Saldo jeweils nach der Buchung.
        BalanceRow[] rows =
        [
            new(new DateOnly(2026, 11, 3), -20m, 1480m),
            new(new DateOnly(2026, 11, 3), -500m, 1500m),
            new(new DateOnly(2026, 11, 1), 2000m, 2000m),
        ];

        var (closing, opening) = StatementBalances.Analyze(rows)!.Value;

        Assert.Equal(new DatedBalance(new DateOnly(2026, 11, 3), 1480m), closing);
        Assert.Equal(new DatedBalance(new DateOnly(2026, 11, 1), 0m), opening);
    }

    [Fact]
    public void Analyze_AscendingFile()
    {
        BalanceRow[] rows =
        [
            new(new DateOnly(2026, 11, 1), 2000m, 2100m),
            new(new DateOnly(2026, 11, 1), -100m, 2000m),
        ];

        var (closing, opening) = StatementBalances.Analyze(rows)!.Value;

        Assert.Equal(2000m, closing.Balance);
        Assert.Equal(100m, opening.Balance);
    }

    [Fact]
    public void Analyze_EmptyFile_ReturnsNull() => Assert.Null(StatementBalances.Analyze([]));
}
