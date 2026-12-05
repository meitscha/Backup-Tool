namespace BackupTool.Core.Paths;

/// <summary>
/// Präfixe für Windows-Pfade über 260 Zeichen.
/// </summary>
/// <remarks>
/// Die .NET-Datei-APIs (File, Directory, FileStream …) können lange Pfade von sich aus.
/// Das Präfix ist nur für direkte Win32-Aufrufe per P/Invoke nötig (z. B. CopyFileEx):
/// <list type="bullet">
/// <item><c>C:\a\b</c> → <c>\\?\C:\a\b</c></item>
/// <item><c>\\server\share\a</c> → <c>\\?\UNC\server\share\a</c></item>
/// </list>
/// Mit Präfix normalisiert Windows nichts mehr ("..", "/" wären Teil des Namens),
/// deshalb wird vorher immer <see cref="PathHelper.Normalize"/> angewendet.
/// </remarks>
public static class LongPath
{
    public const string Prefix = @"\\?\";
    public const string UncPrefix = @"\\?\UNC\";

    /// <summary>Normalisiert den Pfad und setzt das passende <c>\\?\</c>-Präfix.</summary>
    public static string AddPrefix(string path) => AddPrefixToFullPath(PathHelper.Normalize(path));

    /// <summary>
    /// Setzt das Präfix ohne erneute Normalisierung. Nur für Pfade, die bereits
    /// kanonisch sind (normalisierte Wurzel + beim Scannen gefundene Namen).
    /// </summary>
    internal static string AddPrefixToFullPath(string fullPath)
    {
        if (fullPath.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return fullPath;
        }
        return PathHelper.IsUnc(fullPath)
            ? string.Concat(UncPrefix, fullPath.AsSpan(2))
            : Prefix + fullPath;
    }

    /// <summary>
    /// Entfernt ein <c>\\?\</c>- bzw. <c>\\?\UNC\</c>-Präfix. Andere Pfade
    /// (auch Volume-Pfade wie <c>\\?\Volume{…}</c>) bleiben unverändert.
    /// </summary>
    public static string RemovePrefix(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (path.StartsWith(UncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + path[UncPrefix.Length..];
        }

        // Nur \\?\X:… entfernen, nicht \\?\Volume{GUID}\…
        if (path.Length >= Prefix.Length + 2
            && path.StartsWith(Prefix, StringComparison.Ordinal)
            && char.IsAsciiLetter(path[Prefix.Length])
            && path[Prefix.Length + 1] == ':')
        {
            return path[Prefix.Length..];
        }

        return path;
    }
}
