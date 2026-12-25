using BackupTool.Core.Paths;

namespace BackupTool.Core.Settings;

public enum AppTheme
{
    Light,
    Dark,
}

/// <summary>
/// Die eine, feste Konfiguration des Tools. Wird als JSON gespeichert.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Schema-Version für spätere Migrationen.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Zu sichernde Ordner oder Dateien (absolute Pfade).</summary>
    public List<string> Sources { get; set; } = [];

    /// <summary>Ausgeschlossene Unterordner oder Dateien innerhalb der Quellen (absolute Pfade).</summary>
    public List<string> Exclusions { get; set; } = [];

    /// <summary>
    /// Aus der Liste entfernte Quellen, deren Sicherung am Ziel beim nächsten Lauf
    /// in den Papierkorb verschoben werden soll.
    /// </summary>
    public List<string> RemovedSources { get; set; } = [];

    /// <summary>Zielordner, z. B. <c>Z:\Backup</c> oder <c>\\192.168.1.10\Backup</c>.</summary>
    public string TargetPath { get; set; } = "";

    /// <summary>true = nur neue/geänderte Dateien kopieren; false = Vollkopie.</summary>
    public bool Incremental { get; set; } = true;

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>Fenster beim Minimieren in den Infobereich (Taskleiste) ausblenden.</summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>BackupTool automatisch mit Windows starten (minimiert in die Taskleiste).</summary>
    public bool AutostartEnabled { get; set; }

    /// <summary>Browser, deren Lesezeichen mitgesichert werden.</summary>
    public Browsers BookmarkBrowsers { get; set; }

    /// <summary>Die Windows-Kopie des Desktop-Hintergrunds mitsichern.</summary>
    public bool BackupWallpaper { get; set; }

    /// <summary>Die Frage nach einer Desktop-Verknüpfung wurde schon gestellt (oder war unnötig).</summary>
    public bool DesktopShortcutAsked { get; set; }

    /// <summary>Zeitpunkt der letzten erfolgreichen Sicherung (UTC).</summary>
    public DateTimeOffset? LastBackupUtc { get; set; }

    /// <summary>Erinnerungs-Pop-up bis zu diesem Zeitpunkt (UTC) pausieren.</summary>
    public DateTimeOffset? ReminderSnoozedUntilUtc { get; set; }

    /// <summary>Letzte erfolgreiche Suche nach Updates (UTC).</summary>
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }

    /// <summary>Zuletzt gefundene neuere Version; dann wird beim Start sofort erneut geprüft.</summary>
    public string? AvailableVersion { get; set; }

    /// <summary>Nach wie vielen Tagen ohne Sicherung erinnert wird.</summary>
    public int ReminderDays { get; set; } = 5;

    /// <summary>Intervall für den Hintergrund-Check (Ziel-Erreichbarkeit &amp; Änderungen) in Minuten.</summary>
    public int BackgroundScanIntervalMinutes { get; set; } = 60;

    /// <summary>
    /// Bereinigt geladene oder von der UI kommende Werte: null-Listen, Leerzeichen,
    /// leere Einträge und Duplikate (Groß-/Kleinschreibung egal, Reihenfolge bleibt).
    /// </summary>
    public AppSettings Normalize()
    {
        Sources = CleanList(Sources);
        Exclusions = CleanList(Exclusions);
        RemovedSources = CleanList(RemovedSources);
        TargetPath = (TargetPath ?? "").Trim();
        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.Dark;
        }
        if (ReminderDays < 1)
        {
            ReminderDays = 5;
        }
        if (BackgroundScanIntervalMinutes < 5)
        {
            BackgroundScanIntervalMinutes = 60;
        }
        return this;
    }

    private static List<string> CleanList(List<string>? items)
    {
        var seen = new HashSet<string>(PathHelper.Comparer);
        var result = new List<string>();
        foreach (var raw in items ?? [])
        {
            var item = raw?.Trim();
            if (string.IsNullOrEmpty(item))
            {
                continue;
            }
            // Duplikate auch dann erkennen, wenn sich nur ein abschließender "\" unterscheidet.
            var key = PathHelper.TryNormalize(item, out var normalized) ? normalized : item;
            if (seen.Add(key))
            {
                result.Add(item);
            }
        }
        return result;
    }
}
