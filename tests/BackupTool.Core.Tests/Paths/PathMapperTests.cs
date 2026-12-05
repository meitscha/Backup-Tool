using BackupTool.Core.Paths;

namespace BackupTool.Core.Tests.Paths;

public class PathMapperTests
{
    [Theory]
    [InlineData(@"C:\Users\Max\Desktop", @"Z:\", @"Z:\C\Users\Max\Desktop")]
    [InlineData(@"C:\Users\Max\Desktop\", @"Z:\", @"Z:\C\Users\Max\Desktop")]
    [InlineData(@"c:\users\max", @"Z:\", @"Z:\C\users\max")]
    [InlineData(@"C:/Users/Max", @"Z:\", @"Z:\C\Users\Max")]
    [InlineData(@"C:\", @"Z:\", @"Z:\C")]
    [InlineData(@"D:\Daten\Fotos", @"Z:\Backup", @"Z:\Backup\D\Daten\Fotos")]
    [InlineData(@"D:\Daten\Fotos", @"Z:\Backup\", @"Z:\Backup\D\Daten\Fotos")]
    [InlineData(@"C:\Users\Max\..\Anna", @"Z:\", @"Z:\C\Users\Anna")]
    public void MapToTarget_DriveSources(string source, string target, string expected)
    {
        Assert.Equal(expected, PathMapper.MapToTarget(source, target));
    }

    [Theory]
    [InlineData(@"C:\Users\Max", @"\\192.168.1.10\Backup", @"\\192.168.1.10\Backup\C\Users\Max")]
    [InlineData(@"C:\Users\Max", @"\\192.168.1.10\Backup\", @"\\192.168.1.10\Backup\C\Users\Max")]
    [InlineData(@"C:\Users\Max", @"\\nas\Backup\PC1", @"\\nas\Backup\PC1\C\Users\Max")]
    [InlineData(@"C:\Users\Max", @"\\?\UNC\nas\Backup", @"\\nas\Backup\C\Users\Max")]
    public void MapToTarget_UncTargets(string source, string target, string expected)
    {
        Assert.Equal(expected, PathMapper.MapToTarget(source, target));
    }

    [Theory]
    [InlineData(@"\\nas2\daten\Fotos", @"Z:\", @"Z:\UNC\nas2\daten\Fotos")]
    [InlineData(@"\\nas2\daten", @"Z:\", @"Z:\UNC\nas2\daten")]
    [InlineData(@"\\?\UNC\nas2\daten\x", @"Z:\", @"Z:\UNC\nas2\daten\x")]
    public void MapToTarget_UncSources(string source, string target, string expected)
    {
        Assert.Equal(expected, PathMapper.MapToTarget(source, target));
    }

    [Fact]
    public void MapToTarget_LongPrefixedSource()
    {
        Assert.Equal(@"Z:\C\Users\Max", PathMapper.MapToTarget(@"\\?\C:\Users\Max", @"Z:\"));
    }

    [Fact]
    public void MapToTarget_SupportsPathsLongerThan260()
    {
        var deep = string.Join('\\', Enumerable.Repeat("SehrLangerOrdnername_0123456789", 15));
        var source = @"C:\" + deep;
        Assert.True(source.Length > 260);

        var mapped = PathMapper.MapToTarget(source, @"\\nas\Backup");

        Assert.Equal(@"\\nas\Backup\C\" + deep, mapped);
    }

    [Theory]
    [InlineData(@"Users\Max")]
    [InlineData(@"C:Users")]
    [InlineData(@"\Users\Max")]
    [InlineData(@"\\nas")]
    [InlineData("   ")]
    public void MapToTarget_InvalidSource_Throws(string source)
    {
        Assert.ThrowsAny<ArgumentException>(() => PathMapper.MapToTarget(source, @"Z:\"));
    }

    [Theory]
    [InlineData(@"\\.\C:\x")]
    [InlineData(@"\\?\Volume{12345678-1234-1234-1234-123456789abc}\x")]
    public void MapToTarget_DevicePaths_NotSupported(string source)
    {
        Assert.Throws<NotSupportedException>(() => PathMapper.MapToTarget(source, @"Z:\"));
    }
}
