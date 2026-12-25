namespace BackupTool.Core.Tests;

public sealed class ExtrasFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ex_" + Guid.NewGuid().ToString("N"));

    private string Local => Path.Combine(_root, "Local");

    private string Roaming => Path.Combine(_root, "Roaming");

    private string Folder => Path.Combine(_root, ExtrasFolder.FolderName);

    private static string Touch(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private ExtrasResult Update(Browsers browsers, bool wallpaper) =>
        ExtrasFolder.Update(Folder, browsers, wallpaper, Local, Roaming);

    [Fact]
    public void Update_CollectsIntoReadableFolders()
    {
        Touch(Path.Combine(Local, "Microsoft", "Edge", "User Data", "Default", "Bookmarks"), "edge");
        Touch(Path.Combine(Roaming, "Mozilla", "Firefox", "Profiles", "a.default", "bookmarkbackups", "bookmarks-1.jsonlz4"));
        Touch(Path.Combine(Roaming, "Microsoft", "Windows", "Themes", "TranscodedWallpaper"));

        var result = Update(Browsers.Edge | Browsers.Firefox, wallpaper: true);

        Assert.Equal([Folder], result.Sources);
        Assert.Empty(result.Failed);
        Assert.Equal("edge", File.ReadAllText(Path.Combine(Folder, "Lesezeichen", "Edge", "Default", "Bookmarks")));
        Assert.True(File.Exists(Path.Combine(Folder, "Lesezeichen", "Firefox", "a.default", "bookmarks-1.jsonlz4")));
        Assert.True(File.Exists(Path.Combine(Folder, "Desktop-Hintergrund", "TranscodedWallpaper")));
    }

    [Fact]
    public void Update_RemovesOutdatedCopiesButNotOwnFiles()
    {
        var backups = Path.Combine(Roaming, "Mozilla", "Firefox", "Profiles", "a.default", "bookmarkbackups");
        var old = Touch(Path.Combine(backups, "bookmarks-1.jsonlz4"));
        Update(Browsers.Firefox, wallpaper: false);
        var copies = Path.Combine(Folder, "Lesezeichen", "Firefox", "a.default");
        var own = Touch(Path.Combine(copies, "notiz.txt"));

        File.Delete(old);
        Touch(Path.Combine(backups, "bookmarks-2.jsonlz4"));
        Update(Browsers.Firefox, wallpaper: false);

        Assert.False(File.Exists(Path.Combine(copies, "bookmarks-1.jsonlz4")));
        Assert.True(File.Exists(Path.Combine(copies, "bookmarks-2.jsonlz4")));
        Assert.True(File.Exists(own));
    }

    [Fact]
    public void Update_KeepsLastCopyWhenBrowserIsGone()
    {
        var source = Touch(Path.Combine(Local, "Google", "Chrome", "User Data", "Default", "Bookmarks"));
        Update(Browsers.Chrome, wallpaper: false);

        File.Delete(source);
        Update(Browsers.Chrome, wallpaper: false);

        Assert.True(File.Exists(Path.Combine(Folder, "Lesezeichen", "Chrome", "Default", "Bookmarks")));
    }

    [Fact]
    public void Update_NothingSelectedCreatesNothing()
    {
        var result = Update(Browsers.None, wallpaper: false);

        Assert.Empty(result.Sources);
        Assert.False(Directory.Exists(Folder));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
