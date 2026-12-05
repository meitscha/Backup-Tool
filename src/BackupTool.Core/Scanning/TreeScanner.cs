using System.IO.Enumeration;
using System.Security;
using BackupTool.Core.Execution;
using BackupTool.Core.Paths;

namespace BackupTool.Core.Scanning;

/// <summary>Größe und Änderungszeit einer Datei – mehr braucht der Vergleich nicht.</summary>
internal readonly record struct FileMeta(long Length, DateTime LastWriteUtc);

/// <summary>Ein Ordner, der nicht (vollständig) gelesen werden konnte.</summary>
internal sealed record ScanError(string RelativePath, string Message);

/// <summary>Inhalt eines Verzeichnisbaums, alle Pfade relativ zur Wurzel.</summary>
internal sealed class ScanResult
{
    public bool RootExists { get; set; }

    public Dictionary<string, FileMeta> Files { get; } = new(PathHelper.Comparer);

    /// <summary>Unterordner (ohne die Wurzel selbst).</summary>
    public HashSet<string> Directories { get; } = new(PathHelper.Comparer);

    public List<ScanError> Errors { get; } = [];

    /// <summary>Übersprungene Junctions/Symlinks auf Ordner (z. B. "Anwendungsdaten" im Benutzerprofil).</summary>
    public List<string> SkippedLinks { get; } = [];

    /// <summary>Nur am Ziel: übrig gebliebene Temp-Dateien eines abgebrochenen Laufs.</summary>
    public List<string> TempFiles { get; } = [];
}

/// <summary>
/// Liest einen Verzeichnisbaum ein. Jeder Ordner wird einzeln aufgezählt, damit ein
/// Fehler (z. B. Zugriff verweigert) nur diesen Ordner betrifft und nicht den ganzen Lauf.
/// </summary>
internal static class TreeScanner
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0, // versteckte und Systemdateien gehören zur 1:1-Kopie dazu
        ReturnSpecialDirectories = false,
    };

    /// <param name="root">Normalisierter Wurzelordner.</param>
    /// <param name="skip">Liefert true für relative Pfade, die ignoriert werden (Ausnahmen).</param>
    /// <param name="isTarget">Am Ziel werden Temp-Dateien (<see cref="FileCopier.TempSuffix"/>) gesondert erfasst.</param>
    /// <param name="onFileFound">Optionaler Zähler für die Fortschrittsanzeige.</param>
    public static ScanResult Scan(string root, Func<string, bool>? skip, bool isTarget, Action? onFileFound, CancellationToken cancellationToken)
    {
        var result = new ScanResult();
        if (!Directory.Exists(root))
        {
            return result;
        }
        result.RootExists = true;

        var pending = new Stack<string>();
        pending.Push("");

        while (pending.TryPop(out var relativeDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = PathHelper.Combine(root, relativeDir);

            try
            {
                var entries = new FileSystemEnumerable<Entry>(
                    directory,
                    static (ref FileSystemEntry e) => new Entry(
                        e.FileName.ToString(), e.IsDirectory, e.Length, e.LastWriteTimeUtc.UtcDateTime, e.Attributes),
                    Options);

                foreach (var entry in entries)
                {
                    var relative = relativeDir.Length == 0 ? entry.Name : string.Concat(relativeDir, "\\", entry.Name);
                    if (skip?.Invoke(relative) == true)
                    {
                        continue;
                    }

                    if (entry.IsDirectory)
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && IsLink(PathHelper.Combine(root, relative)))
                        {
                            result.SkippedLinks.Add(relative);
                            continue;
                        }
                        result.Directories.Add(relative);
                        pending.Push(relative);
                    }
                    else if (isTarget && entry.Name.EndsWith(FileCopier.TempSuffix, StringComparison.OrdinalIgnoreCase))
                    {
                        result.TempFiles.Add(relative);
                    }
                    else
                    {
                        result.Files[relative] = new FileMeta(entry.Length, entry.LastWriteUtc);
                        onFileFound?.Invoke();
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                result.Errors.Add(new ScanError(relativeDir, ex.Message));
            }
        }

        return result;
    }

    /// <summary>
    /// Junctions und Symlinks auf Ordner werden nicht verfolgt (Endlosschleifen,
    /// doppelte Daten). Andere Reparse-Points wie OneDrive-Ordner werden normal gelesen.
    /// </summary>
    private static bool IsLink(string path)
    {
        try
        {
            return new DirectoryInfo(path).LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private readonly record struct Entry(string Name, bool IsDirectory, long Length, DateTime LastWriteUtc, FileAttributes Attributes);
}
