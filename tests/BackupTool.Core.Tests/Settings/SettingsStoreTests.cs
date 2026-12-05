using BackupTool.Core.Settings;

namespace BackupTool.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "BackupToolTests_" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var result = new SettingsStore(FilePath).Load();

        Assert.Null(result.Warning);
        Assert.Empty(result.Settings.Sources);
        Assert.Empty(result.Settings.Exclusions);
        Assert.Equal("", result.Settings.TargetPath);
        Assert.True(result.Settings.Incremental);
        Assert.Equal(AppTheme.Light, result.Settings.Theme);
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_CreatesDirectory()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings
        {
            Sources = [@"C:\Users\Max\Desktop", @"D:\Fotos"],
            Exclusions = [@"C:\Users\Max\Desktop\GroßerOrdner"],
            TargetPath = @"\\192.168.1.10\Backup",
            Incremental = false,
            Theme = AppTheme.Dark,
        });

        var loaded = store.Load();

        Assert.Null(loaded.Warning);
        Assert.Equal([@"C:\Users\Max\Desktop", @"D:\Fotos"], loaded.Settings.Sources);
        Assert.Equal([@"C:\Users\Max\Desktop\GroßerOrdner"], loaded.Settings.Exclusions);
        Assert.Equal(@"\\192.168.1.10\Backup", loaded.Settings.TargetPath);
        Assert.False(loaded.Settings.Incremental);
        Assert.Equal(AppTheme.Dark, loaded.Settings.Theme);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Save_WritesThemeAsText()
    {
        new SettingsStore(FilePath).Save(new AppSettings { Theme = AppTheme.Dark });

        Assert.Contains("\"Dark\"", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefaultsAndKeepsBackup()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ das ist kein json");

        var result = new SettingsStore(FilePath).Load();

        Assert.NotNull(result.Warning);
        Assert.Empty(result.Settings.Sources);
        Assert.False(File.Exists(FilePath));
        var backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "settings.corrupt-*.json"));
        Assert.Equal("{ das ist kein json", File.ReadAllText(backup));
    }

    [Fact]
    public void Load_UnknownTheme_FallsBackWithoutLosingOtherSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """
            {
              "Sources": ["C:\\Daten"],
              "Theme": "Neon",
              "Incremental": false
            }
            """);

        var result = new SettingsStore(FilePath).Load();

        Assert.Null(result.Warning);
        Assert.Equal(AppTheme.Light, result.Settings.Theme);
        Assert.Equal([@"C:\Daten"], result.Settings.Sources);
        Assert.False(result.Settings.Incremental);
    }

    [Fact]
    public void Load_NullListsAndMissingFields_AreNormalized()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{ "Sources": null, "TargetPath": null }""");

        var result = new SettingsStore(FilePath).Load();

        Assert.Empty(result.Settings.Sources);
        Assert.Empty(result.Settings.Exclusions);
        Assert.Equal("", result.Settings.TargetPath);
        Assert.True(result.Settings.Incremental);
    }

    [Fact]
    public void Normalize_RemovesBlanksAndDuplicates_KeepsOrder()
    {
        var settings = new AppSettings
        {
            Sources = [@"C:\B", "  ", @"C:\A", @"c:\b\", @" C:\A "],
        }.Normalize();

        Assert.Equal([@"C:\B", @"C:\A"], settings.Sources);
    }
}
