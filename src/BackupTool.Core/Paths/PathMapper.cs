namespace BackupTool.Core.Paths;

/// <summary>
/// Bildet einen Quellpfad vollständig unter dem Ziel ab:
/// <list type="bullet">
/// <item><c>C:\Users\Max\Desktop</c> → <c>&lt;Ziel&gt;\C\Users\Max\Desktop</c></item>
/// <item><c>\\nas2\daten\Fotos</c> → <c>&lt;Ziel&gt;\UNC\nas2\daten\Fotos</c></item>
/// </list>
/// Laufwerke werden als einzelner Buchstabe abgelegt, UNC-Quellen unter "UNC";
/// die beiden können also nicht kollidieren.
/// </summary>
public static class PathMapper
{
    public const string UncFolderName = "UNC";

    /// <summary>
    /// Zielpfad für einen Quellpfad (Ordner oder Datei).
    /// </summary>
    /// <remarks>
    /// Für Wurzeln gedacht (jede Quelle einmal pro Lauf). Einzeldateien beim Scannen
    /// werden später per <c>Path.Join(gemappteWurzel, relativerPfad)</c> angehängt.
    /// </remarks>
    public static string MapToTarget(string sourcePath, string targetRoot)
    {
        var source = PathHelper.Normalize(sourcePath);
        var target = PathHelper.Normalize(targetRoot);
        return Path.Join(target, GetRelativeTargetPath(source));
    }

    /// <summary>
    /// Der Teil unterhalb des Ziels, z. B. <c>C\Users\Max</c> oder <c>UNC\nas2\daten</c>.
    /// Erwartet einen bereits normalisierten Pfad.
    /// </summary>
    internal static string GetRelativeTargetPath(string normalizedSource)
    {
        if (PathHelper.IsUnc(normalizedSource))
        {
            // "\\server\share\x" → "UNC\server\share\x"
            return UncFolderName + '\\' + normalizedSource[2..];
        }

        // "C:\Users\Max" → "C\Users\Max", "C:\" → "C"
        var drive = char.ToUpperInvariant(normalizedSource[0]);
        var rest = normalizedSource[2..].TrimStart('\\');
        return rest.Length == 0 ? drive.ToString() : $"{drive}\\{rest}";
    }
}
