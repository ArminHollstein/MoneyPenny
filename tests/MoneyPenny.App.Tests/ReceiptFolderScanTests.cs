using System.IO;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.Tests;

/// <summary>Suche im Bon-Ordner mit einem echten temporären Ordner und erfundenen Dateien.</summary>
public sealed class ReceiptFolderScanTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"moneypenny-bons-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, params byte[] content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public async Task FindsNewPhotosAndPdfs_IgnoringKnownContentOtherFilesAndSubfolders()
    {
        var photo = Write("IMG_0001.jpg", 0xFF, 0xD8, 0xFF, 1);
        var pdf = Write("Scan 28.11.pdf", 0x25, 0x50, 0x44, 0x46);
        Write("known-under-new-name.HEIC", 7, 7, 7);
        Write("notiz.txt", 1, 2, 3);
        Directory.CreateDirectory(Path.Combine(_folder, "alt"));
        File.WriteAllBytes(Path.Combine(_folder, "alt", "IMG_0002.jpg"), [0xFF, 0xD8, 0xFF, 2]);
        var known = new HashSet<string> { ReceiptFileHash.Of([7, 7, 7]) };

        var result = await new ReceiptFolderScan().FindNewAsync(_folder, known);

        Assert.Equal(new[] { photo, pdf }.Order(), result.NewFiles.Order());
        Assert.False(result.HasUnreadableFiles);
    }

    [Fact]
    public async Task LockedFile_IsReportedForRetry_AndFoundOnceReadable()
    {
        var path = Write("IMG_0003.jpg", 0xFF, 0xD8, 0xFF, 3);
        var scan = new ReceiptFolderScan();

        FolderScanResult locked;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            locked = await scan.FindNewAsync(_folder, new HashSet<string>());
        }
        var later = await scan.FindNewAsync(_folder, new HashSet<string>());

        Assert.Empty(locked.NewFiles);
        Assert.True(locked.HasUnreadableFiles);
        Assert.Equal([path], later.NewFiles);
    }

    [Fact]
    public async Task MissingFolder_FindsNothing()
    {
        var result = await new ReceiptFolderScan().FindNewAsync(Path.Combine(_folder, "gibt-es-nicht"), new HashSet<string>());

        Assert.Empty(result.NewFiles);
    }
}
