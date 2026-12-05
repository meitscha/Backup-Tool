using System.Collections.Concurrent;
using BackupTool.Core.Backup;
using BackupTool.Core.Execution;
using BackupTool.Core.Paths;

namespace BackupTool.Core.Tests.TestSupport;

/// <summary>Temporäre Quelle + Ziel im Temp-Ordner, wird nach dem Test gelöscht.</summary>
internal sealed class BackupTestEnvironment : IDisposable
{
    public BackupTestEnvironment()
    {
        Root = Path.Combine(Path.GetTempPath(), "BackupToolTests_" + Guid.NewGuid().ToString("N")[..12]);
        Source = Path.Combine(Root, "src");
        Target = Path.Combine(Root, "dst");
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Target);
    }

    public string Root { get; }

    public string Source { get; }

    public string Target { get; }

    /// <summary>Wo eine Quelldatei am Ziel landet.</summary>
    public string Mapped(string sourcePath) => PathMapper.MapToTarget(sourcePath, Target);

    public string MappedRel(string relative) => Mapped(Path.Combine(Source, relative));

    public string SourcePath(string relative) => Path.Combine(Source, relative);

    public string WriteSource(string relative, string content, DateTime? lastWriteUtc = null)
    {
        var path = SourcePath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        if (lastWriteUtc is not null)
        {
            File.SetLastWriteTimeUtc(path, lastWriteUtc.Value);
        }
        return path;
    }

    public BackupOptions Options(bool incremental = true, params string[] exclusions) =>
        new([Source], exclusions, Target, incremental);

    public static Task<BackupResult> RunAsync(BackupOptions options, IBackupObserver? observer = null, int parallel = 4, CancellationToken cancellationToken = default) =>
        new BackupEngine { ProgressInterval = TimeSpan.FromMilliseconds(20), MaxParallelCopies = parallel }
            .RunAsync(options, observer, cancellationToken);

    public string TrashRoot => Path.Combine(Target, RecycleBin.FolderName);

    public string[] TrashFiles() =>
        Directory.Exists(TrashRoot) ? Directory.GetFiles(TrashRoot, "*", SearchOption.AllDirectories) : [];

    public string[] TempFilesInTarget() =>
        Directory.GetFiles(Target, "*" + FileCopier.TempSuffix, SearchOption.AllDirectories);

    public void Dispose()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Directory.Delete(Root, recursive: true);
    }
}

/// <summary>Sammelt Log und Fortschritt; optional mit Hook pro Logzeile.</summary>
internal sealed class CollectingObserver : IBackupObserver
{
    public ConcurrentQueue<LogEntry> Logs { get; } = new();

    public ConcurrentQueue<ProgressSnapshot> Snapshots { get; } = new();

    public Action<LogEntry>? OnLogHook { get; init; }

    public void OnLog(LogEntry entry)
    {
        Logs.Enqueue(entry);
        OnLogHook?.Invoke(entry);
    }

    public void OnProgress(ProgressSnapshot snapshot) => Snapshots.Enqueue(snapshot);
}
