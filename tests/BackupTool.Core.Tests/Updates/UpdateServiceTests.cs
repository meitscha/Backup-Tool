using BackupTool.Core.Updates;
using Xunit;

namespace BackupTool.Core.Tests.Updates;

public sealed class UpdateServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("bt-update-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Release(string tag, string url, string name = "BackupTool.exe") =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"{{name}}","size":3,"digest":"sha256:abc","browser_download_url":"{{url}}"}]}""";

    private const string Url = "https://github.com/meitscha/Backup-Tool/releases/download/v3.3.0/BackupTool.exe";

    [Fact]
    public void Parse_ReturnsNewerRelease()
    {
        var update = UpdateService.Parse(Release("v3.3.0", Url), new Version(3, 2, 0, 0));

        Assert.NotNull(update);
        Assert.Equal(new Version(3, 3, 0), update.Version);
        Assert.Equal("abc", update.Sha256);
    }

    [Theory]
    [InlineData("v3.2.0")]
    [InlineData("v3.1.9")]
    [InlineData("unsinn")]
    public void Parse_IgnoresSameOlderOrInvalidTags(string tag) =>
        Assert.Null(UpdateService.Parse(Release(tag, Url), new Version(3, 2, 0, 0)));

    [Fact]
    public void Parse_RejectsForeignDownloadAddress() =>
        Assert.Null(UpdateService.Parse(Release("v9.0.0", "https://example.com/BackupTool.exe"), new Version(3, 2, 0)));

    [Fact]
    public void IsCheckDue_AfterSixHours()
    {
        var now = DateTimeOffset.UtcNow;

        Assert.True(UpdateService.IsCheckDue(null, now));
        Assert.False(UpdateService.IsCheckDue(now.AddHours(-5), now));
        Assert.True(UpdateService.IsCheckDue(now.AddHours(-6), now));
    }

    [Fact]
    public void Verify_RejectsWrongSizeAndHash()
    {
        var file = Path.Combine(_dir, "a");
        File.WriteAllText(file, "abc");
        var url = new Uri(Url);

        UpdateService.Verify(file, new UpdateInfo(new Version(1, 0, 0), url, 3,
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
        Assert.Throws<InvalidDataException>(() => UpdateService.Verify(file, new UpdateInfo(new Version(1, 0, 0), url, 4, null)));
        Assert.Throws<InvalidDataException>(() => UpdateService.Verify(file, new UpdateInfo(new Version(1, 0, 0), url, 3, "00")));
    }

    [Fact]
    public void Replace_SwapsFiles_AndKeepsOldOneOnFailure()
    {
        var exe = Path.Combine(_dir, "BackupTool.exe");
        var next = exe + ".new";
        File.WriteAllText(exe, "alt");
        File.WriteAllText(next, "neu");

        UpdateService.Replace(exe, next);
        Assert.Equal("neu", File.ReadAllText(exe));

        Assert.ThrowsAny<IOException>(() => UpdateService.Replace(exe, next));
        Assert.Equal("neu", File.ReadAllText(exe));
    }

    [Fact]
    public void MigrateSettings_CopiesOnce_AndNeverOverwrites()
    {
        var legacy = Path.Combine(_dir, "alt.json");
        var target = Path.Combine(_dir, "neu", "settings.json");
        File.WriteAllText(legacy, "1");

        Assert.True(AppPaths.MigrateSettings(legacy, target));
        File.WriteAllText(legacy, "2");
        Assert.False(AppPaths.MigrateSettings(legacy, target));
        Assert.Equal("1", File.ReadAllText(target));
    }
}
