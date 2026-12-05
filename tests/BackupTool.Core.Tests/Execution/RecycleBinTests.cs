using BackupTool.Core.Execution;
using BackupTool.Core.Tests.TestSupport;

namespace BackupTool.Core.Tests.Execution;

public sealed class RecycleBinTests : IDisposable
{
    private readonly BackupTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Theory]
    [InlineData("datei.txt", 1, "datei_1.txt")]
    [InlineData("datei.txt", 2, "datei_2.txt")]
    [InlineData("archiv.tar.gz", 1, "archiv.tar_1.gz")]
    [InlineData("Makefile", 1, "Makefile_1")]
    [InlineData(".gitignore", 1, ".gitignore_1")]
    public void NumberedName(string name, int counter, string expected)
    {
        Assert.Equal(expected, RecycleBin.NumberedName(name, counter));
    }

    [Fact]
    public void FolderName_UsesRunStart()
    {
        var bin = new RecycleBin(@"Z:\Backup", new DateTime(2026, 3, 7, 9, 5, 0));

        Assert.Equal(@"Z:\Backup\_Papierkorb\2026-03-07_0905", bin.FolderPath);
    }

    [Fact]
    public void Move_CountsUpOnCollision_IncludingFilesFromEarlierRunInSameMinute()
    {
        var bin = new RecycleBin(_env.Target, new DateTime(2026, 3, 7, 9, 5, 0));
        Directory.CreateDirectory(bin.FolderPath);
        File.WriteAllText(Path.Combine(bin.FolderPath, "x.txt"), "früherer Lauf");

        var first = CreateTargetFile(@"a\x.txt");
        var second = CreateTargetFile(@"b\x.txt");

        Assert.Equal("x_1.txt", Path.GetFileName(bin.Move(first)));
        Assert.Equal("x_2.txt", Path.GetFileName(bin.Move(second)));
        Assert.False(File.Exists(first));
        Assert.Equal(2, bin.MovedCount);
    }

    private string CreateTargetFile(string relative)
    {
        var path = Path.Combine(_env.Target, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, relative);
        return path;
    }
}
