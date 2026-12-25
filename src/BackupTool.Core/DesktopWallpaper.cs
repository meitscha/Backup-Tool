namespace BackupTool.Core;

/// <summary>
/// Die Kopien, die Windows selbst vom aktuellen Desktop-Hintergrund anlegt
/// (<c>TranscodedWallpaper</c>, bei mehreren Bildschirmen zusätzlich <c>Transcoded_000</c> …).
/// Das Originalbild wird nicht gesucht.
/// </summary>
public static class DesktopWallpaper
{
    public static IReadOnlyList<string> Find() =>
        Find(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static IReadOnlyList<string> Find(string appData)
    {
        var themes = Path.Combine(appData, "Microsoft", "Windows", "Themes");
        try
        {
            return Directory.Exists(themes) ? Directory.GetFiles(themes, "Transcoded*") : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
