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
}
