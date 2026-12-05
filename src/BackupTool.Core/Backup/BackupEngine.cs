using BackupTool.Core.Target;

namespace BackupTool.Core.Backup;

/// <summary>
/// Einstiegspunkt für einen Backup-Lauf. Ablauf:
/// <list type="number">
/// <item>Vorbereitung: Quellen/Ausnahmen prüfen, Ziel auf Erreichbarkeit und Schreibrecht testen</item>
/// <item>Analyse: Quelle und Ziel je Quelle parallel einlesen und vergleichen</item>
/// <item>Aufräumen: Gelöschtes in den Papierkorb, leere Ordner entfernen, neue Ordner anlegen</item>
/// <item>Kopieren: kleine Dateien parallel, große nacheinander – jeweils über Temp-Datei + Rename</item>
/// </list>
/// </summary>
public sealed class BackupEngine
{
    private readonly TimeProvider _timeProvider;

    public BackupEngine(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Gleichzeitige Kopiervorgänge insgesamt (davon höchstens einer für große Dateien).</summary>
    public int MaxParallelCopies { get; init; } = 4;

    /// <summary>Ab dieser Größe gilt eine Datei als groß und wird nicht parallel zu anderen großen kopiert.</summary>
    public long LargeFileThreshold { get; init; } = 64L * 1024 * 1024;

    public TimeSpan TargetCheckTimeout { get; init; } = TargetValidator.DefaultTimeout;

    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Führt einen Lauf aus. Wirft keine Exceptions für Backup-Fehler: Ergebnis und
    /// Fehlerliste stehen im <see cref="BackupResult"/>. Abbruch über <paramref name="cancellationToken"/>.
    /// </summary>
    public Task<BackupResult> RunAsync(BackupOptions options, IBackupObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var run = new BackupRun(this, _timeProvider, options, observer, cancellationToken);
        return Task.Run(run.ExecuteAsync, CancellationToken.None);
    }
}
