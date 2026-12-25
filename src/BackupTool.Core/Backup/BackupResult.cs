namespace BackupTool.Core.Backup;

public enum BackupStatus
{
    /// <summary>Alles erledigt, keine Fehler.</summary>
    Success,

    /// <summary>Durchgelaufen, aber einzelne Dateien/Quellen fehlgeschlagen (siehe <see cref="BackupResult.Failures"/>).</summary>
    CompletedWithErrors,

    /// <summary>Vom Benutzer abgebrochen. Bereits kopierte Dateien sind vollständig, es gibt keine halben Dateien.</summary>
    Cancelled,

    /// <summary>Lauf konnte nicht (weiter) durchgeführt werden, z. B. Ziel nicht erreichbar (siehe <see cref="BackupResult.FatalError"/>).</summary>
    Failed,
}

public enum FailureKind
{
    /// <summary>Datei war gesperrt/geöffnet und wurde übersprungen.</summary>
    Locked,

    /// <summary>Zugriff verweigert (Quelle oder Ziel).</summary>
    AccessDenied,

    /// <summary>Quelle nicht erreichbar oder ungültig; für sie wurde am Ziel nichts gelöscht.</summary>
    SourceUnavailable,

    /// <summary>Ordner der Quelle konnte nicht gelesen werden; sein Inhalt wurde übersprungen.</summary>
    ReadError,

    /// <summary>Datei konnte nicht in den Papierkorb verschoben werden.</summary>
    TrashFailed,

    /// <summary>Sonstiger Fehler.</summary>
    Other,
}

/// <summary>Eine fehlgeschlagene oder übersprungene Datei bzw. Quelle.</summary>
public sealed record BackupFailure(string Path, FailureKind Kind, string Message);

/// <summary>Zusammenfassung eines Laufs.</summary>
public sealed class BackupResult
{
    public required BackupStatus Status { get; init; }

    /// <summary>Grund für <see cref="BackupStatus.Failed"/>, sonst null.</summary>
    public string? FatalError { get; init; }

    public required IReadOnlyList<BackupFailure> Failures { get; init; }

    public long CopiedFiles { get; init; }
    public long CopiedBytes { get; init; }
    public long UnchangedFiles { get; init; }
    public long TrashedFiles { get; init; }

    /// <summary>Entfernte Quellen, die erledigt sind und nicht erneut geprüft werden müssen.</summary>
    public IReadOnlyList<string> HandledRemovedSources { get; init; } = [];

    /// <summary>Dateien, die zwischen Analyse und Kopieren lokal verschwunden sind (nur Hinweis, kein Fehler).</summary>
    public long VanishedFiles { get; init; }

    public long CreatedDirectories { get; init; }
    public long RemovedDirectories { get; init; }

    /// <summary>Papierkorb-Ordner dieses Laufs, falls etwas verschoben wurde.</summary>
    public string? TrashFolder { get; init; }

    public TimeSpan Duration { get; init; }
}
