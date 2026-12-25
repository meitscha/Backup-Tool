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
}
