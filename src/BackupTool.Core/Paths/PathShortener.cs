namespace BackupTool.Core.Paths;

/// <summary>Kürzt lange Pfade für die Anzeige in der Mitte: Anfang und letzte Ordner bleiben lesbar.</summary>
public static class PathShortener
{
    private const string Gap = "…";

    public static string Middle(string path, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length <= maxLength)
        {
            return path;
        }

        var unc = path.StartsWith(@"\\", StringComparison.Ordinal);
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        // Anfang: "C:\Users" bzw. "\\Server\Freigabe".
        if (parts.Length > 3)
        {
            var head = (unc ? @"\\" : "") + parts[0] + '\\' + parts[1];
            var tail = parts[^1];
            var shortened = $@"{head}\{Gap}\{tail}";
            if (shortened.Length <= maxLength)
            {
                // Weitere Ordner von hinten dazunehmen, solange Platz ist.
                for (var i = parts.Length - 2; i > 2; i--)
                {
                    var longer = $@"{head}\{Gap}\{parts[i]}\{tail}";
                    if (longer.Length > maxLength)
                    {
                        break;
                    }
                    tail = $@"{parts[i]}\{tail}";
                    shortened = longer;
                }
                return shortened;
            }
        }

        // Selbst Anfang + letzter Ordner sind zu lang: zeichenweise in der Mitte, das Ende bekommt mehr Platz.
        var keep = Math.Max(2, maxLength - Gap.Length);
        var start = keep / 3;
        return path[..start] + Gap + path[^(keep - start)..];
    }
}
