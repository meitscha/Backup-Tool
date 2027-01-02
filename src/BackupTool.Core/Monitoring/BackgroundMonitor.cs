using BackupTool.Core.Backup;
using BackupTool.Core.Paths;
using BackupTool.Core.Planning;
using BackupTool.Core.Scanning;
using BackupTool.Core.Target;

namespace BackupTool.Core.Monitoring;

/// <summary>Ergebnis eines Hintergrund-Scans auf Ziel-Erreichbarkeit und ausstehende Änderungen.</summary>
public sealed record BackgroundScanResult(
    bool TargetReachable,
    string? TargetError,
    long PendingFiles,
    long PendingBytes,
    long TrashedFiles)
{
    /// <summary>Ordner mit neuen oder geänderten Dateien, nach Pfad sortiert.</summary>
    public IReadOnlyList<PendingFolder> Folders { get; init; } = [];
}

/// <summary>Ein Quellordner und wie viel darin (ohne Unterordner) zu sichern ist.</summary>
public sealed record PendingFolder(string Path, long NewFiles, long ChangedFiles, long Bytes);

/// <summary>
/// Prüft im Hintergrund ohne Schreibzugriff auf die Sicherung, ob das Ziel erreichbar ist
/// und wie viele neue/geänderte Dateien anstehen.
/// </summary>
public static class PendingChangesScanner
{
    public static async Task<BackgroundScanResult> ScanAsync(
        BackupOptions options,
        TimeSpan? targetTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.TargetPath))
        {
            return new BackgroundScanResult(false, "Kein Ziel ausgewählt.", 0, 0, 0);
        }

        var check = await TargetValidator.CheckAsync(options.TargetPath, targetTimeout ?? TimeSpan.FromSeconds(10), cancellationToken)
            .ConfigureAwait(false);
        if (!check.Success || check.NormalizedPath is null)
        {
            return new BackgroundScanResult(false, check.Error ?? "Ziel nicht erreichbar.", 0, 0, 0);
        }

        var target = check.NormalizedPath;
        var roots = NormalizeDistinctRoots(options.Sources);
        // Protokolle werden nie gesichert. Die Einstellungen schon, sie zählen hier aber nicht:
        // jeder Lauf schreibt sie neu, sie stünden sonst sofort wieder als geändert da.
        var exclusions = BuildExclusions([.. options.Exclusions, AppPaths.LogsDirectory, AppPaths.SettingsPath]);

        long pendingFiles = 0;
        long pendingBytes = 0;
        long trashedFiles = 0;
        var folders = new Dictionary<string, (long New, long Changed, long Bytes)>(PathHelper.Comparer);

        void AddToFolder(string file, long bytes, bool isNew)
        {
            var folder = Path.GetDirectoryName(file) ?? file;
            var sum = folders.GetValueOrDefault(folder);
            folders[folder] = (sum.New + (isNew ? 1 : 0), sum.Changed + (isNew ? 0 : 1), sum.Bytes + bytes);
        }

        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (exclusions.IsExcluded(root))
            {
                continue;
            }

            var targetRoot = PathMapper.MapToTarget(root, target);
            if (File.Exists(root))
            {
                var sourceInfo = new FileInfo(root);
                var sourceMeta = new FileMeta(sourceInfo.Length, sourceInfo.LastWriteTimeUtc);
                var targetExists = File.Exists(targetRoot);
                if (!targetExists)
                {
                    pendingFiles++;
                    pendingBytes += sourceMeta.Length;
                    AddToFolder(root, sourceMeta.Length, isNew: true);
                }
                else
                {
                    var targetInfo = new FileInfo(targetRoot);
                    var targetMeta = new FileMeta(targetInfo.Length, targetInfo.LastWriteTimeUtc);
                    if (!options.Incremental || !BackupPlanner.IsUnchanged(sourceMeta, targetMeta))
                    {
                        pendingFiles++;
                        pendingBytes += sourceMeta.Length;
                        AddToFolder(root, sourceMeta.Length, isNew: false);
                    }
                }
                continue;
            }

            if (!Directory.Exists(root))
            {
                continue;
            }

            bool Skip(string relative) => exclusions.IsExactlyExcluded(PathHelper.Combine(root, relative));
            var sourceTask = Task.Run(() => TreeScanner.Scan(root, Skip, isTarget: false, null, cancellationToken), cancellationToken);
            var targetTask = Task.Run(() => TreeScanner.Scan(targetRoot, Skip, isTarget: true, null, cancellationToken), cancellationToken);
            await Task.WhenAll(sourceTask, targetTask).ConfigureAwait(false);

            var plan = BackupPlanner.Plan(root, targetRoot, await sourceTask.ConfigureAwait(false), await targetTask.ConfigureAwait(false), options.Incremental);
            pendingFiles += plan.Copies.Count;
            pendingBytes += plan.Copies.Sum(c => c.Length);
            trashedFiles += plan.Trash.Count;
            foreach (var copy in plan.Copies)
            {
                AddToFolder(PathHelper.Combine(root, copy.RelativePath), copy.Length, copy.Reason == CopyReason.New);
            }
        }

        return new BackgroundScanResult(true, null, pendingFiles, pendingBytes, trashedFiles)
        {
            Folders = [.. folders
                .OrderBy(f => f.Key, PathHelper.Comparer)
                .Select(f => new PendingFolder(f.Key, f.Value.New, f.Value.Changed, f.Value.Bytes))],
        };
    }

    private static List<string> NormalizeDistinctRoots(IReadOnlyList<string> sources)
    {
        var normalized = new List<string>();
        foreach (var source in sources)
        {
            if (PathHelper.TryNormalize(source, out var path))
            {
                normalized.Add(path);
            }
        }

        var roots = new List<string>();
        foreach (var path in normalized)
        {
            var container = normalized.FirstOrDefault(other =>
                !ReferenceEquals(other, path)
                && !string.Equals(other, path, PathHelper.Comparison)
                && PathHelper.IsSameOrChildOf(path, other));
            if (container is null && !roots.Contains(path, PathHelper.Comparer))
            {
                roots.Add(path);
            }
        }
        return roots;
    }

    private static ExclusionMatcher BuildExclusions(IReadOnlyList<string> rawExclusions)
    {
        var normalized = new List<string>();
        foreach (var item in rawExclusions)
        {
            if (PathHelper.TryNormalize(item, out var path))
            {
                normalized.Add(path);
            }
        }
        return new ExclusionMatcher(normalized);
    }
}

/// <summary>Regeln für die 5-Tage-Erinnerung.</summary>
public static class BackupReminderPolicy
{
    public static bool ShouldRemind(
        DateTimeOffset nowUtc,
        DateTimeOffset? lastBackupUtc,
        DateTimeOffset? snoozedUntilUtc,
        int reminderDays)
    {
        if (reminderDays < 1 || lastBackupUtc is null)
        {
            return false;
        }

        if (snoozedUntilUtc is { } snooze && nowUtc < snooze)
        {
            return false;
        }

        return (nowUtc - lastBackupUtc.Value) >= TimeSpan.FromDays(reminderDays);
    }

    public static int DaysSinceLastBackup(DateTimeOffset nowUtc, DateTimeOffset lastBackupUtc)
        => Math.Max(0, (int)(nowUtc - lastBackupUtc).TotalDays);
}
