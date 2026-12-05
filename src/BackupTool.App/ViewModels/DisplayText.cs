using BackupTool.Core.Backup;

namespace BackupTool.App.ViewModels;

/// <summary>Deutsche Anzeigetexte.</summary>
internal static class DisplayText
{
    public static string Eta(TimeSpan? eta)
    {
        if (eta is null)
        {
            return "wird berechnet …";
        }
        var value = eta.Value;
        if (value < TimeSpan.FromMinutes(1))
        {
            return $"ca. {Math.Max(1, (int)Math.Ceiling(value.TotalSeconds))} s";
        }
        if (value < TimeSpan.FromHours(1))
        {
            return $"ca. {(int)Math.Ceiling(value.TotalMinutes)} Min";
        }
        return $"ca. {(int)value.TotalHours} Std {value.Minutes} Min";
    }

    public static string Duration(TimeSpan duration) =>
        duration < TimeSpan.FromHours(1)
            ? $"{(int)duration.TotalMinutes}:{duration.Seconds:00} Min"
            : $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00} Std";

    public static string Phase(BackupPhase phase) => phase switch
    {
        BackupPhase.Preparing => "Prüfe Ziel …",
        BackupPhase.Scanning => "Analysiere Quellen und Ziel …",
        BackupPhase.Cleaning => "Verschiebe Gelöschtes in den Papierkorb …",
        BackupPhase.Copying => "Kopiere Dateien …",
        _ => "Fertig",
    };

    public static string FailureKind(FailureKind kind) => kind switch
    {
        Core.Backup.FailureKind.Locked => "Gesperrt",
        Core.Backup.FailureKind.AccessDenied => "Zugriff verweigert",
        Core.Backup.FailureKind.SourceUnavailable => "Quelle fehlt",
        Core.Backup.FailureKind.ReadError => "Nicht lesbar",
        Core.Backup.FailureKind.TrashFailed => "Papierkorb",
        _ => "Fehler",
    };
}

/// <summary>Zeile in der Fehlerliste der Abschluss-Zusammenfassung.</summary>
public sealed record FailureRow(string Kind, string Path, string Message)
{
    public string DisplayPath => PathDisplay.Shorten(Path, 70);
}
