namespace BackupTool.Core.Tests;

public sealed class BrowserBookmarksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bm_" + Guid.NewGuid().ToString("N"));

    private string Local => Path.Combine(_root, "Local");

    private string Roaming => Path.Combine(_root, "Roaming");

    private static string Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Find_ReturnsOnlyBookmarksOfSelectedBrowsers()
    {
        var edge = Path.Combine(Local, "Microsoft", "Edge", "User Data");
        var first = Touch(Path.Combine(edge, "Default", "Bookmarks"));
        var second = Touch(Path.Combine(edge, "Profile 1", "Bookmarks"));
        Touch(Path.Combine(edge, "Default", "Login Data"));
        Touch(Path.Combine(Local, "Google", "Chrome", "User Data", "Default", "Bookmarks"));

        var found = BrowserBookmarks.Find(Browsers.Edge, Local, Roaming);

        Assert.Equal([first, second], found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Find_FirefoxTakesBackupFolderNotHistory()
    {
        var profile = Path.Combine(Roaming, "Mozilla", "Firefox", "Profiles", "abc.default");
        Touch(Path.Combine(profile, "places.sqlite"));
        Touch(Path.Combine(profile, "bookmarkbackups", "bookmarks-2026-01-01.jsonlz4"));

        var found = BrowserBookmarks.Find(Browsers.Firefox, Local, Roaming);

        Assert.Equal([Path.Combine(profile, "bookmarkbackups")], found);
    }

    [Fact]
    public void Find_MissingBrowsersGiveNothing() =>
        Assert.Empty(BrowserBookmarks.Find(Browsers.Edge | Browsers.Chrome | Browsers.Firefox, Local, Roaming));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
