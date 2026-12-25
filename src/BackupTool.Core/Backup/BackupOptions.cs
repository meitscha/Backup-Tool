using BackupTool.Core.Settings;

namespace BackupTool.Core.Backup;

/// <summary>Eingaben für einen Backup-Lauf.</summary>
public sealed record BackupOptions(
    IReadOnlyList<string> Sources,
    IReadOnlyList<string> Exclusions,
    string TargetPath,
    bool Incremental)
{
    /// <summary>Entfernte Quellen, deren Sicherung in den Papierkorb soll.</summary>
    public IReadOnlyList<string> RemovedSources { get; init; } = [];

    public static BackupOptions FromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new BackupOptions([.. settings.Sources], [.. settings.Exclusions], settings.TargetPath, settings.Incremental)
        {
            RemovedSources = [.. settings.RemovedSources],
        };
    }
}
