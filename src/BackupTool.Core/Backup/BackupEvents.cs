namespace BackupTool.Core.Backup;

public enum LogKind
{
    Info,
    Copied,
    Trashed,
    Warning,
    Error,
}

/// <summary>Eine Zeile für das Live-Log.</summary>
public sealed record LogEntry(DateTime Time, LogKind Kind, string Message, string? Path = null);

public enum BackupPhase
{
    Preparing,
    Scanning,
    Cleaning,
    Copying,
    Finished,
}

/// <summary>Momentaufnahme des Fortschritts (wird etwa 4× pro Sekunde gemeldet).</summary>
public sealed record ProgressSnapshot(
    BackupPhase Phase,
    long FilesDone,
    long FilesTotal,
    long BytesDone,
    long BytesTotal,
    long FilesScanned,
    string? CurrentItem,
    double BytesPerSecond,
    TimeSpan? Eta,
    TimeSpan Elapsed)
{
    /// <summary>
    /// Gewichtet jede Datei zusätzlich wie 256 KB, damit der Balken auch bei
    /// vielen kleinen Dateien gleichmäßig läuft.
    /// </summary>
    internal const long PerFileWeightBytes = 256 * 1024;

    /// <summary>Fortschritt 0..1 der Kopierphase.</summary>
    public double Fraction
    {
        get
        {
            double total = BytesTotal + (FilesTotal * (double)PerFileWeightBytes);
            if (total <= 0)
            {
                return Phase == BackupPhase.Finished ? 1 : 0;
            }
            double done = Math.Min(BytesDone, BytesTotal) + (Math.Min(FilesDone, FilesTotal) * (double)PerFileWeightBytes);
            return Math.Clamp(done / total, 0, 1);
        }
    }
}

/// <summary>
/// Empfänger für Log und Fortschritt. Wird aus Hintergrund-Threads aufgerufen,
/// die UI muss selbst auf den UI-Thread wechseln (und das Log bündeln).
/// </summary>
public interface IBackupObserver
{
    void OnLog(LogEntry entry);

    void OnProgress(ProgressSnapshot snapshot);
}
