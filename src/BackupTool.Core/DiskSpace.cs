using BackupTool.Core.Execution;

namespace BackupTool.Core;

/// <summary>Freier Speicherplatz eines Ordners – auch bei Netzwerkpfaden (UNC).</summary>
public static class DiskSpace
{
    /// <summary>Für den aktuellen Benutzer freie Bytes; null, wenn nicht ermittelbar.</summary>
    public static long? GetFreeBytes(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
        {
            return null;
        }
        // Netzwerkpfade verlangen einen abschließenden "\".
        var path = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        return NativeMethods.GetDiskFreeSpaceEx(path, out var free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : null;
    }

    /// <summary>
    /// Größe aller Dateien im Papierkorb eines Ziels; 0 ohne Papierkorb, null, wenn nicht ermittelbar.
    /// Kann auf Netzlaufwerken dauern, daher abbrechbar und nicht auf dem UI-Thread aufrufen.
    /// </summary>
    public static long? GetTrashBytes(string? target, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target))
        {
            return null;
        }

        try
        {
            if (!Directory.Exists(target))
            {
                return null;
            }
            var trash = new DirectoryInfo(Path.Combine(target, RecycleBin.FolderName));
            if (!trash.Exists)
            {
                return 0;
            }

            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            long sum = 0;
            foreach (var file in trash.EnumerateFiles("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                sum += file.Length;
            }
            return sum;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
