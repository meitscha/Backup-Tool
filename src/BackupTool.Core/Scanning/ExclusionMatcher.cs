using BackupTool.Core.Paths;

namespace BackupTool.Core.Scanning;

/// <summary>
/// Ausgeschlossene Ordner/Dateien (absolute, normalisierte Pfade).
/// </summary>
/// <remarks>
/// Beim Scannen reicht der exakte Vergleich (<see cref="IsExactlyExcluded"/>): Ein
/// ausgeschlossener Ordner wird gar nicht erst betreten, seine Kinder kommen also nie an.
/// </remarks>
public sealed class ExclusionMatcher
{
    private readonly HashSet<string> _paths;

    public ExclusionMatcher(IEnumerable<string> normalizedPaths)
    {
        _paths = new HashSet<string>(normalizedPaths, PathHelper.Comparer);
    }

    public int Count => _paths.Count;

    /// <summary>true, wenn genau dieser Pfad ausgeschlossen ist.</summary>
    public bool IsExactlyExcluded(string fullPath) => _paths.Count > 0 && _paths.Contains(fullPath);

    /// <summary>true, wenn der Pfad selbst oder ein übergeordneter Ordner ausgeschlossen ist.</summary>
    public bool IsExcluded(string fullPath)
    {
        foreach (var excluded in _paths)
        {
            if (string.Equals(fullPath, excluded, PathHelper.Comparison))
            {
                return true;
            }
            var prefix = excluded.EndsWith('\\') ? excluded : excluded + '\\';
            if (fullPath.StartsWith(prefix, PathHelper.Comparison))
            {
                return true;
            }
        }
        return false;
    }
}
