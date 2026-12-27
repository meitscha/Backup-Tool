using BackupTool.Core.Paths;
using Xunit;

namespace BackupTool.Core.Tests;

public sealed class PathShortenerTests
{
    [Fact]
    public void Middle_KeepsShortPaths() =>
        Assert.Equal(@"C:\Users\User\Desktop", PathShortener.Middle(@"C:\Users\User\Desktop", 46));

    [Theory]
    [InlineData(@"C:\Users\User\Documents\Projekte\2026\Kunden\Rechnungen", 30, @"C:\Users\…\Kunden\Rechnungen")]
    [InlineData(@"\\nas\daten\Fotos\2026\Sommer\Italien\Strand", 30, @"\\nas\daten\…\Italien\Strand")]
    public void Middle_CutsTheMiddle(string path, int max, string expected) =>
        Assert.Equal(expected, PathShortener.Middle(path, max));

    [Fact]
    public void Middle_NeverExceedsLimit_AndKeepsTheEnd()
    {
        var result = PathShortener.Middle(@"C:\Users\User\Ein_wirklich_sehr_sehr_langer_Ordnername_ohne_Ende", 30);
        Assert.Equal(30, result.Length);
        Assert.EndsWith("ohne_Ende", result, StringComparison.Ordinal);
    }
}
