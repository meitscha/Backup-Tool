using BackupTool.Core.Planning;
using BackupTool.Core.Scanning;
using BackupTool.Core.Target;
using BackupTool.Core.Tests.TestSupport;

namespace BackupTool.Core.Tests.Scanning;

public sealed class ScanningAndPlanningTests : IDisposable
{
    private readonly BackupTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Theory]
    [InlineData(@"C:\Users\Max\Desktop\Groß", true)]
    [InlineData(@"C:\Users\Max\Desktop\Groß\sub\datei.txt", true)]
    [InlineData(@"c:\users\max\desktop\GROSS", false)]
    [InlineData(@"C:\Users\Max\Desktop\Großartig", false)]
    [InlineData(@"C:\Users\Max\Desktop", false)]
    public void ExclusionMatcher_IsExcluded(string path, bool expected)
    {
        var matcher = new ExclusionMatcher([@"C:\Users\Max\Desktop\Groß"]);

        Assert.Equal(expected, matcher.IsExcluded(path));
    }

    [Fact]
    public void Scanner_FindsHiddenFiles_AndSkipsExcluded()
    {
        var hidden = _env.WriteSource("versteckt.txt", "h");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        _env.WriteSource(@"raus\x.txt", "x");
        _env.WriteSource(@"rein\y.txt", "y");

        var result = TreeScanner.Scan(_env.Source, rel => rel == "raus", isTarget: false, null, CancellationToken.None);

        Assert.Equal(["rein\\y.txt", "versteckt.txt"], result.Files.Keys.Order());
        Assert.Equal(["rein"], result.Directories);
    }

    [Fact]
    public void Scanner_SkipsJunctions()
    {
        _env.WriteSource(@"echt\a.txt", "a");
        var junction = _env.SourcePath("verknüpfung");
        // Junction (wie "Anwendungsdaten" im Benutzerprofil); braucht keine Admin-Rechte.
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "cmd.exe", $"/c mklink /J \"{junction}\" \"{_env.SourcePath("echt")}\"")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            mklink.WaitForExit();
            Assert.Equal(0, mklink.ExitCode);
        }

        try
        {
            var result = TreeScanner.Scan(_env.Source, null, isTarget: false, null, CancellationToken.None);

            Assert.Equal(["verknüpfung"], result.SkippedLinks);
            Assert.Equal(["echt\\a.txt"], result.Files.Keys);
        }
        finally
        {
            Directory.Delete(junction); // entfernt nur die Verknüpfung, nicht das Ziel
        }
    }

    [Fact]
    public void Planner_UnreadableSourceFolder_ProtectsTargetFiles()
    {
        var source = new ScanResult { RootExists = true };
        source.Errors.Add(new ScanError("gesperrt", "Zugriff verweigert"));
        var target = new ScanResult { RootExists = true };
        target.Files[@"gesperrt\wichtig.doc"] = new FileMeta(1, DateTime.UtcNow);
        target.Files["wirklich_geloescht.txt"] = new FileMeta(1, DateTime.UtcNow);
        target.Directories.Add("gesperrt");

        var plan = BackupPlanner.Plan(@"C:\src", @"Z:\C\src", source, target, incremental: true);

        Assert.Equal(["wirklich_geloescht.txt"], plan.Trash);
        Assert.Empty(plan.DirectoriesToRemove);
    }

    [Fact]
    public void Planner_UnreadableRoot_ProtectsEverything()
    {
        var source = new ScanResult { RootExists = true };
        source.Errors.Add(new ScanError("", "Zugriff verweigert"));
        var target = new ScanResult { RootExists = true };
        target.Files["a.txt"] = new FileMeta(1, DateTime.UtcNow);

        var plan = BackupPlanner.Plan(@"C:\src", @"Z:\C\src", source, target, incremental: true);

        Assert.Empty(plan.Trash);
    }

    [Fact]
    public void Planner_OrdersDirectories()
    {
        var source = new ScanResult { RootExists = true };
        source.Directories.UnionWith([@"a\b\c", "a", @"a\b"]);
        var target = new ScanResult { RootExists = true };
        target.Directories.UnionWith(["x", @"x\y\z", @"x\y"]);

        var plan = BackupPlanner.Plan(@"C:\src", @"Z:\C\src", source, target, incremental: true);

        Assert.Equal(["a", @"a\b", @"a\b\c"], plan.DirectoriesToCreate);
        Assert.Equal([@"x\y\z", @"x\y", "x"], plan.DirectoriesToRemove);
    }

    [Fact]
    public async Task TargetValidator_CreatesFolder_AndLeavesNoProbeFile()
    {
        var target = Path.Combine(_env.Target, "neu", "Backup");

        var result = await TargetValidator.CheckAsync(target);

        Assert.True(result.Success, result.Error);
        Assert.True(Directory.Exists(target));
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relativ\\pfad")]
    [InlineData(@"\\nur-server")]
    public async Task TargetValidator_InvalidPath(string target)
    {
        var result = await TargetValidator.CheckAsync(target);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
    }
}
