using System.Diagnostics;
using BackupTool.Core.Backup;

namespace BackupTool.Core.Progress;

/// <summary>Thread-sichere Zähler für den Fortschritt eines Laufs.</summary>
internal sealed class ProgressTracker
{
    private readonly Stopwatch _total = Stopwatch.StartNew();
    private readonly Stopwatch _copying = new();
    private readonly EtaCalculator _eta = new();
    private readonly Lock _snapshotLock = new();

    private long _filesDone;
    private long _bytesDone;
    private long _filesScanned;
    private volatile string? _currentItem;
    private volatile BackupPhase _phase = BackupPhase.Preparing;

    public long FilesTotal { get; set; }

    public long BytesTotal { get; set; }

    public BackupPhase Phase => _phase;

    public TimeSpan Elapsed => _total.Elapsed;

    public string? CurrentItem
    {
        get => _currentItem;
        set => _currentItem = value;
    }

    public void SetPhase(BackupPhase phase)
    {
        _phase = phase;
        if (phase == BackupPhase.Copying)
        {
            _copying.Restart();
        }
        else
        {
            _copying.Stop();
        }
    }

    public void AddBytes(long bytes) => Interlocked.Add(ref _bytesDone, bytes);

    public void FileDone() => Interlocked.Increment(ref _filesDone);

    public void FileScanned() => Interlocked.Increment(ref _filesScanned);

    public ProgressSnapshot Snapshot()
    {
        lock (_snapshotLock)
        {
            var files = Interlocked.Read(ref _filesDone);
            var bytes = Interlocked.Read(ref _bytesDone);
            var phase = _phase;

            double rate = 0;
            TimeSpan? eta = null;
            if (phase == BackupPhase.Copying)
            {
                _eta.AddSample(_copying.Elapsed, bytes, files);
                (rate, eta) = _eta.Estimate(BytesTotal - bytes, FilesTotal - files);
            }

            return new ProgressSnapshot(
                phase,
                files,
                FilesTotal,
                bytes,
                BytesTotal,
                Interlocked.Read(ref _filesScanned),
                phase == BackupPhase.Finished ? null : _currentItem,
                rate,
                phase == BackupPhase.Finished ? TimeSpan.Zero : eta,
                _total.Elapsed);
        }
    }
}
