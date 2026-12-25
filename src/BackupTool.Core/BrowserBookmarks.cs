namespace BackupTool.Core;

[Flags]
public enum Browsers
{
    None = 0,
    Edge = 1,
    Chrome = 2,
    Firefox = 4,
}

/// <summary>
/// Findet nur die Lesezeichen der Browser: keine Passwörter, kein Verlauf, keine Cookies.
/// Edge und Chrome: die Datei <c>Bookmarks</c> je Profil.
/// Firefox: der Ordner <c>bookmarkbackups</c> je Profil (<c>places.sqlite</c> enthält auch den Verlauf).
/// </summary>
public static class BrowserBookmarks
{
    public static IReadOnlyList<string> Find(Browsers browsers) => Find(
        browsers,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static IReadOnlyList<string> Find(Browsers browsers, string localAppData, string appData)
    {
        var found = new List<string>();
        if (browsers.HasFlag(Browsers.Edge))
        {
            found.AddRange(Chromium(Path.Combine(localAppData, "Microsoft", "Edge", "User Data")));
        }
        if (browsers.HasFlag(Browsers.Chrome))
        {
            found.AddRange(Chromium(Path.Combine(localAppData, "Google", "Chrome", "User Data")));
        }
        if (browsers.HasFlag(Browsers.Firefox))
        {
            found.AddRange(SubDirectories(Path.Combine(appData, "Mozilla", "Firefox", "Profiles"))
                .Select(profile => Path.Combine(profile, "bookmarkbackups"))
                .Where(Directory.Exists));
        }
        return found;
    }

    private static IEnumerable<string> Chromium(string userData) => SubDirectories(userData)
        .Select(profile => Path.Combine(profile, "Bookmarks"))
        .Where(File.Exists);

    private static string[] SubDirectories(string path)
    {
        try
        {
            return Directory.Exists(path) ? Directory.GetDirectories(path) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
