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

    /// <summary>Zielordner, z. B. <c>Z:\Backup</c> oder <c>\\192.168.1.10\Backup</c>.</summary>
    public string TargetPath { get; set; } = "";

    /// <summary>true = nur neue/geänderte Dateien kopieren; false = Vollkopie.</summary>
    public bool Incremental { get; set; } = true;

    public AppTheme Theme { get; set; } = AppTheme.Light;

    /// <summary>
    /// Bereinigt geladene oder von der UI kommende Werte: null-Listen, Leerzeichen,
    /// leere Einträge und Duplikate (Groß-/Kleinschreibung egal, Reihenfolge bleibt).
    /// </summary>
    public AppSettings Normalize()
    {
        Sources = CleanList(Sources);
        Exclusions = CleanList(Exclusions);
        TargetPath = (TargetPath ?? "").Trim();
        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.Light;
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
