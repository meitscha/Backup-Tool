using BackupTool.Core.Paths;

namespace BackupTool.Core.Tests.Paths;

public class PathHelperTests
{
    [Theory]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:\\", @"C:\")]
    [InlineData(@"C:\Users\", @"C:\Users")]
    [InlineData(@"C:\Users\\\", @"C:\Users")]
    [InlineData(@"\\nas\share\", @"\\nas\share")]
    [InlineData(@"\\nas\share\dir\", @"\\nas\share\dir")]
    [InlineData(@"  C:\Users  ", @"C:\Users")]
    public void Normalize_TrimsTrailingSeparatorsButKeepsDriveRoot(string input, string expected)
    {
        Assert.Equal(expected, PathHelper.Normalize(input));
    }

    [Theory]
    [InlineData(@"C:\Users\Max", @"C:\Users", true)]
    [InlineData(@"C:\Users", @"C:\Users", true)]
    [InlineData(@"c:\users\max", @"C:\Users\", true)]
    [InlineData(@"C:\Users\Max", @"C:\", true)]
    [InlineData(@"C:\UsersX", @"C:\Users", false)]
    [InlineData(@"C:\Users", @"C:\Users\Max", false)]
    [InlineData(@"D:\Users", @"C:\Users", false)]
    [InlineData(@"\\nas\share\a\b", @"\\nas\share", true)]
    [InlineData(@"\\nas\share2", @"\\nas\share", false)]
    public void IsSameOrChildOf(string path, string parent, bool expected)
    {
        Assert.Equal(expected, PathHelper.IsSameOrChildOf(path, parent));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relativ")]
    [InlineData(@"\\nur-server")]
    public void TryNormalize_InvalidInput_ReturnsFalse(string? input)
    {
        Assert.False(PathHelper.TryNormalize(input, out _));
    }
}
