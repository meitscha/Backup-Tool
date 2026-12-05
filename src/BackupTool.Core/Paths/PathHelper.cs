using System.Diagnostics.CodeAnalysis;

namespace BackupTool.Core.Paths;

/// <summary>
/// Normalisierung und Vergleich von Windows-Pfaden (Laufwerk und UNC).
/// Windows-Pfade sind nicht case-sensitiv, daher wird überall OrdinalIgnoreCase verwendet.
/// </summary>
public static class PathHelper
{
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    public const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// Macht aus einer Benutzereingabe einen kanonischen absoluten Pfad:
    /// <c>\\?\</c>-Präfix entfernt, "/" → "\", "." und ".." aufgelöst,
    /// abschließender "\" entfernt (außer beim Laufwerks-Root <c>C:\</c>).
    /// </summary>
    /// <remarks>
    /// Gedacht für Wurzelpfade (Quellen, Ausnahmen, Ziel), nicht für jede einzelne
    /// beim Scannen gefundene Datei: GetFullPath entfernt abschließende Punkte/Leerzeichen
    /// im letzten Segment, was bei exotischen Dateinamen den Namen verfälschen würde.
    /// </remarks>
    /// <exception cref="ArgumentException">Pfad leer, relativ oder unvollständiger UNC-Pfad.</exception>
    /// <exception cref="NotSupportedException">Geräte-/Volume-Pfade wie <c>\\.\</c> oder <c>\\?\Volume{…}</c>.</exception>
    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var p = LongPath.RemovePrefix(path.Trim()).Replace('/', '\\');

        if (p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Geräte- oder Volume-Pfade werden nicht unterstützt: {path}");
        }

        if (!Path.IsPathFullyQualified(p))
        {
            throw new ArgumentException($"Pfad muss absolut sein (z. B. C:\\Ordner oder \\\\Server\\Freigabe): {path}", nameof(path));
        }

        if (IsUnc(p) && !HasServerAndShare(p))
        {
            throw new ArgumentException($"UNC-Pfad braucht Server und Freigabe (\\\\Server\\Freigabe): {path}", nameof(path));
        }

        p = Path.GetFullPath(p);
        return TrimTrailingSeparators(p);
    }

    /// <summary>Wie <see cref="Normalize"/>, aber ohne Exception.</summary>
    public static bool TryNormalize(string? path, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        try
        {
            normalized = Normalize(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// Hängt einen relativen Pfad (ohne führenden "\") an eine normalisierte Wurzel.
    /// Ohne GetFullPath, damit Namen exakt erhalten bleiben. Leerer relativer Pfad = Wurzel.
    /// </summary>
    public static string Combine(string root, string relative)
    {
        if (relative.Length == 0)
        {
            return root;
        }
        return root.EndsWith('\\') ? root + relative : string.Concat(root, "\\", relative);
    }

    /// <summary>true für <c>\\Server\Freigabe\…</c> (ohne <c>\\?\</c>-Präfix).</summary>
    public static bool IsUnc(string path) =>
        path.Length >= 2 && path[0] == '\\' && path[1] == '\\';

    /// <summary>
    /// true, wenn <paramref name="path"/> gleich <paramref name="parent"/> ist oder darin liegt.
    /// Beide Pfade werden normalisiert. <c>C:\Users\Max</c> liegt in <c>C:\Users</c>,
    /// <c>C:\UsersX</c> aber nicht.
    /// </summary>
    public static bool IsSameOrChildOf(string path, string parent)
    {
        var p = Normalize(path);
        var root = Normalize(parent);

        if (string.Equals(p, root, Comparison))
        {
            return true;
        }

        var rootWithSeparator = root.EndsWith('\\') ? root : root + '\\';
        return p.StartsWith(rootWithSeparator, Comparison);
    }

    private static bool HasServerAndShare(string uncPath)
    {
        var segments = uncPath.TrimStart('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2;
    }

    private static string TrimTrailingSeparators(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? "";
        var end = fullPath.Length;
        while (end > root.Length && fullPath[end - 1] == '\\')
        {
            end--;
        }
        // UNC-Root "\\server\share\" → "\\server\share"
        if (end == root.Length && IsUnc(fullPath))
        {
            while (end > 2 && fullPath[end - 1] == '\\')
            {
                end--;
            }
        }
        return fullPath[..end];
    }
}
