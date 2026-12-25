namespace BackupTool.Core.Tests;

public sealed class DesktopWallpaperTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Find_ReturnsOnlyWallpaperCopies()
    {
        var themes = Path.Combine(_root, "Microsoft", "Windows", "Themes");
        Directory.CreateDirectory(themes);
        foreach (var name in new[] { "TranscodedWallpaper", "Transcoded_000", "slideshow.ini" })
        {
            File.WriteAllText(Path.Combine(themes, name), "x");
        }

        var found = DesktopWallpaper.Find(_root).Select(Path.GetFileName).Order(StringComparer.Ordinal);

        Assert.Equal(["TranscodedWallpaper", "Transcoded_000"], found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Find_WithoutThemesFolderGivesNothing() => Assert.Empty(DesktopWallpaper.Find(_root));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
