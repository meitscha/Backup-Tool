using BackupTool.Core.Execution;
using BackupTool.Core.Tests.TestSupport;

namespace BackupTool.Core.Tests.Execution;

public sealed class FileCopierTests : IDisposable
{
    private readonly BackupTestEnvironment _env = new();
    private readonly FileCopier _copier = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public void Copy_PreservesContentAndTimestamp_ReportsBytes()
    {
        var time = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var source = _env.WriteSource("a.bin", new string('z', 50_000), time);
        var target = Path.Combine(_env.Target, "a.bin");
        long reported = 0;

        var outcome = _copier.Copy(source, target, 50_000, b => reported += b, CancellationToken.None);

        Assert.Equal(CopyStatus.Success, outcome.Status);
        Assert.Equal(50_000, reported);
        Assert.Equal(File.ReadAllText(source), File.ReadAllText(target));
        Assert.Equal(time, File.GetLastWriteTimeUtc(target));
        Assert.False(File.Exists(target + FileCopier.TempSuffix));
    }

    [Fact]
    public void Cancel_MidFile_LeavesExistingTargetUntouched_AndNoTempFile()
    {
        var source = Path.Combine(_env.Source, "gross.bin");
        var data = new byte[48 * 1024 * 1024];
        Random.Shared.NextBytes(data);
        File.WriteAllBytes(source, data);
        var target = Path.Combine(_env.Target, "gross.bin");
        File.WriteAllText(target, "alte Version");

        using var cts = new CancellationTokenSource();
        var outcome = _copier.Copy(source, target, data.Length, _ => cts.Cancel(), cts.Token);

        Assert.Equal(CopyStatus.Cancelled, outcome.Status);
        Assert.Equal("alte Version", File.ReadAllText(target));
        Assert.False(File.Exists(target + FileCopier.TempSuffix));
    }

    [Fact]
    public void LockedSource_ReturnsLocked()
    {
        var source = _env.WriteSource("gesperrt.txt", "x");
        var target = Path.Combine(_env.Target, "gesperrt.txt");

        using var _ = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var outcome = _copier.Copy(source, target, 1, null, CancellationToken.None);

        Assert.Equal(CopyStatus.Locked, outcome.Status);
        Assert.False(File.Exists(target));
        Assert.False(File.Exists(target + FileCopier.TempSuffix));
    }

    [Fact]
    public void MissingSource_ReturnsSourceMissing()
    {
        var outcome = _copier.Copy(Path.Combine(_env.Source, "gibtsnicht.txt"), Path.Combine(_env.Target, "x.txt"), 1, null, CancellationToken.None);

        Assert.Equal(CopyStatus.SourceMissing, outcome.Status);
    }

    [Fact]
    public void LeftoverTempFile_IsReplaced()
    {
        var source = _env.WriteSource("a.txt", "neu");
        var target = Path.Combine(_env.Target, "a.txt");
        File.WriteAllText(target + FileCopier.TempSuffix, "Rest");

        var outcome = _copier.Copy(source, target, 3, null, CancellationToken.None);

        Assert.Equal(CopyStatus.Success, outcome.Status);
        Assert.Equal("neu", File.ReadAllText(target));
        Assert.False(File.Exists(target + FileCopier.TempSuffix));
    }
}
