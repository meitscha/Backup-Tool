namespace BackupTool.Core;

/// <summary>Ergebnis des Sammelns: zu sichernde Quellen und Dateien, die nicht kopiert werden konnten.</summary>
public sealed record ExtrasResult(IReadOnlyList<string> Sources, IReadOnlyList<string> Failed);

/// <summary>
/// Sammelt die angehakten Extras in <c>%USERPROFILE%\BackupTool-Sicherung</c>; von dort werden sie mitgesichert.
/// <code>
/// Lesezeichen\Edge|Chrome|Firefox\&lt;Profil&gt;\…
/// Desktop-Hintergrund\…
/// </code>
/// Abgewählte Bereiche bleiben unverändert liegen. Gelöscht werden nur veraltete Dateien,
/// die das Tool selbst so benennt – eigene Dateien in dem Ordner bleiben unberührt.
/// </summary>
public static class ExtrasFolder
{
    public const string FolderName = "BackupTool-Sicherung";

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FolderName);

    public static ExtrasResult Update(Browsers browsers, bool wallpaper) => Update(
        DefaultPath, browsers, wallpaper,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    public static ExtrasResult Update(string folder, Browsers browsers, bool wallpaper, string localAppData, string appData)
    {
        if (browsers == Browsers.None && !wallpaper)
        {
            return new ExtrasResult([], []);
        }

        var failed = new List<string>();
        foreach (var browser in new[] { Browsers.Edge, Browsers.Chrome, Browsers.Firefox })
        {
            if (!browsers.HasFlag(browser))
            {
                continue;
            }
            var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var found in BrowserBookmarks.Find(browser, localAppData, appData))
            {
                // Edge/Chrome: …\<Profil>\Bookmarks, Firefox: …\<Profil>\bookmarkbackups
                var profile = Path.GetFileName(Path.GetDirectoryName(found))!;
                if (browser == Browsers.Firefox)
                {
                    foreach (var file in Directory.GetFiles(found))
                    {
                        wanted[Path.Combine(profile, Path.GetFileName(file))] = file;
                    }
                }
                else
                {
                    wanted[Path.Combine(profile, "Bookmarks")] = found;
                }
            }
            Mirror(Path.Combine(folder, "Lesezeichen", browser.ToString()), wanted,
                browser == Browsers.Firefox ? "bookmarks-*" : "Bookmarks", failed);
        }

        if (wallpaper)
        {
            var wanted = DesktopWallpaper.Find(appData)
                .ToDictionary(file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase);
            Mirror(Path.Combine(folder, "Desktop-Hintergrund"), wanted, "Transcoded*", failed);
        }

        return new ExtrasResult(Directory.Exists(folder) ? [folder] : [], failed);
    }

    private static void Mirror(string target, Dictionary<string, string> wanted, string ownPattern, List<string> failed)
    {
        // Nichts gefunden (z. B. Browser deinstalliert): die letzte Sicherung behalten.
        if (wanted.Count == 0)
        {
            return;
        }

        foreach (var (relative, source) in wanted)
        {
            var destination = Path.Combine(target, relative);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                var from = new FileInfo(source);
                var to = new FileInfo(destination);
                if (!to.Exists || to.Length != from.Length || to.LastWriteTimeUtc != from.LastWriteTimeUtc)
                {
                    File.Copy(source, destination, overwrite: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add(source);
            }
        }

        try
        {
            foreach (var file in Directory.GetFiles(target, ownPattern, SearchOption.AllDirectories))
            {
                if (!wanted.ContainsKey(Path.GetRelativePath(target, file)))
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed.Add(target);
        }
    }
}
