using System.Collections.Concurrent;
using BackupTool.Core.Backup;

namespace BackupTool.App.Services;

/// <summary>
/// Puffert Meldungen der Engine (Hintergrund-Threads). Die UI holt sie per Timer
/// gebündelt ab – so bleibt das Fenster auch bei tausenden Dateien pro Minute flüssig.
/// </summary>
internal sealed class QueueObserver : IBackupObserver
{
    private readonly ConcurrentQueue<LogEntry> _logs = new();
    private volatile ProgressSnapshot? _latest;

    public ProgressSnapshot? LatestProgress => _latest;

    public void OnLog(LogEntry entry) => _logs.Enqueue(entry);

    public void OnProgress(ProgressSnapshot snapshot) => _latest = snapshot;

    public List<LogEntry> DrainLogs(int max)
    {
        var batch = new List<LogEntry>();
        while (batch.Count < max && _logs.TryDequeue(out var entry))
        {
            batch.Add(entry);
        }
        return batch;
    }
}
