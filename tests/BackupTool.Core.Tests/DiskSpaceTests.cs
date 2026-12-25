namespace BackupTool.Core.Tests;

public class DiskSpaceTests
{
    [Fact]
    public void GetFreeBytes_ExistingFolder() => Assert.True(DiskSpace.GetFreeBytes(Path.GetTempPath()) > 0);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"nur\relativ")]
    public void GetFreeBytes_InvalidPathGivesNull(string? path) => Assert.Null(DiskSpace.GetFreeBytes(path));

    [Fact]
    public void GetFreeBytes_MissingFolderGivesNull() =>
        Assert.Null(DiskSpace.GetFreeBytes(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));

    [Fact]
    public void TrashBytes_SumsAllFilesInRecycleBin()
    {
        var target = Path.Combine(Path.GetTempPath(), "BackupToolTrash_" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            Assert.Null(DiskSpace.GetTrashBytes(target));
            Directory.CreateDirectory(target);
            Assert.Equal(0, DiskSpace.GetTrashBytes(target));

            var folder = Directory.CreateDirectory(Path.Combine(target, "_Papierkorb", "2026-01-01_1000", "sub"));
            File.WriteAllText(Path.Combine(folder.FullName, "a.txt"), "12345");
            File.WriteAllText(Path.Combine(folder.Parent!.FullName, "b.txt"), "12");
            File.WriteAllText(Path.Combine(target, "nicht-im-papierkorb.txt"), "123");

            Assert.Equal(7, DiskSpace.GetTrashBytes(target));
        }
        finally
        {
            Directory.Delete(target, recursive: true);
        }
    }
}
