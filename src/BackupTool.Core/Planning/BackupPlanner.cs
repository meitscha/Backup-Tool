using BackupTool.Core.Paths;
using BackupTool.Core.Scanning;

namespace BackupTool.Core.Planning;

internal enum CopyReason
{
    New,
    Changed,
    Full,
}

/// <param name="RelativePath">Relativ zur Quell- bzw. Zielwurzel; leer bei einer Einzeldatei als Quelle.</param>
internal sealed record CopyItem(string RelativePath, long Length, CopyReason Reason);

/// <summary>Was für eine Quelle zu tun ist.</summary>
internal sealed class RootPlan
{
    public required string SourceRoot { get; init; }
    public required string TargetRoot { get; init; }

    /// <summary>true, wenn die Quelle eine einzelne Datei ist (keine Ordnerstruktur, kein Löschabgleich).</summary>
    public bool IsFileRoot { get; init; }

    public List<CopyItem> Copies { get; } = [];

    /// <summary>Dateien am Ziel, die lokal nicht mehr existieren → Papierkorb.</summary>
    public List<string> Trash { get; } = [];

    /// <summary>Fehlende Ordner am Ziel, flachste zuerst.</summary>
    public List<string> DirectoriesToCreate { get; } = [];

    /// <summary>Ordner am Ziel ohne Gegenstück in der Quelle, tiefste zuerst. Werden nur gelöscht, wenn leer.</summary>
    public List<string> DirectoriesToRemove { get; } = [];

    /// <summary>Temp-Dateien abgebrochener Läufe.</summary>
    public List<string> StaleTempFiles { get; } = [];

    public long UnchangedFiles { get; set; }
    public long UnchangedBytes { get; set; }
}

/// <summary>
/// Vergleicht Quelle und Ziel und erstellt daraus einen <see cref="RootPlan"/>.
/// </summary>
internal static class BackupPlanner
{
    /// <summary>
    /// Toleranz beim Zeitvergleich: NAS-Dateisysteme und FAT/exFAT speichern
    /// Zeitstempel teils gröber (bis 2 s), sonst würde jedes Mal alles neu kopiert.
    /// </summary>
    public static readonly TimeSpan TimestampTolerance = TimeSpan.FromSeconds(2);

    public static bool IsUnchanged(FileMeta source, FileMeta target) =>
        source.Length == target.Length
        && (source.LastWriteUtc - target.LastWriteUtc).Duration() <= TimestampTolerance;

    /// <param name="source">Scan der Quelle (Ausnahmen bereits herausgefiltert).</param>
    /// <param name="target">Scan des Ziels (Ausnahmen ebenfalls herausgefiltert, damit sie dort liegen bleiben).</param>
    public static RootPlan Plan(string sourceRoot, string targetRoot, ScanResult source, ScanResult target, bool incremental, bool isFileRoot = false)
    {
        var plan = new RootPlan { SourceRoot = sourceRoot, TargetRoot = targetRoot, IsFileRoot = isFileRoot };

        foreach (var (relative, meta) in source.Files)
        {
            if (!target.Files.TryGetValue(relative, out var existing))
            {
                plan.Copies.Add(new CopyItem(relative, meta.Length, CopyReason.New));
            }
            else if (!incremental)
            {
                plan.Copies.Add(new CopyItem(relative, meta.Length, CopyReason.Full));
            }
            else if (IsUnchanged(meta, existing))
            {
                plan.UnchangedFiles++;
                plan.UnchangedBytes += meta.Length;
            }
            else
            {
                plan.Copies.Add(new CopyItem(relative, meta.Length, CopyReason.Changed));
            }
        }

        // Ordner, die in der Quelle nicht gelesen werden konnten (oder Links), sind geschützt:
        // Was am Ziel darunter liegt, darf nicht als "gelöscht" gelten.
        var protectedPaths = new HashSet<string>(PathHelper.Comparer);
        foreach (var error in source.Errors)
        {
            protectedPaths.Add(error.RelativePath);
        }
        foreach (var link in source.SkippedLinks)
        {
            protectedPaths.Add(link);
        }

        foreach (var relative in target.Files.Keys)
        {
            if (!source.Files.ContainsKey(relative) && !IsProtected(relative, protectedPaths))
            {
                plan.Trash.Add(relative);
            }
        }

        foreach (var directory in source.Directories)
        {
            if (!target.Directories.Contains(directory))
            {
                plan.DirectoriesToCreate.Add(directory);
            }
        }

        foreach (var directory in target.Directories)
        {
            if (!source.Directories.Contains(directory) && !IsProtected(directory, protectedPaths))
            {
                plan.DirectoriesToRemove.Add(directory);
            }
        }

        plan.DirectoriesToCreate.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
        plan.DirectoriesToRemove.Sort((a, b) => Depth(b).CompareTo(Depth(a)));
        plan.StaleTempFiles.AddRange(target.TempFiles);

        return plan;
    }

    /// <summary>true, wenn der Pfad selbst oder ein übergeordneter Ordner (inkl. Wurzel "") geschützt ist.</summary>
    private static bool IsProtected(string relative, HashSet<string> protectedPaths)
    {
        if (protectedPaths.Count == 0)
        {
            return false;
        }

        var current = relative;
        while (true)
        {
            if (protectedPaths.Contains(current))
            {
                return true;
            }
            if (current.Length == 0)
            {
                return false;
            }
            var separator = current.LastIndexOf('\\');
            current = separator < 0 ? "" : current[..separator];
        }
    }

    private static int Depth(string relative) => relative.Count(c => c == '\\');
}
