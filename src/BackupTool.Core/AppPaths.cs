namespace BackupTool.Core;

/// <summary>
/// Der eine Ordner für alles: Programm, Einstellungen und exportierte Protokolle,
/// standardmäßig <c>%LOCALAPPDATA%\Programs\BackupTool</c>.
/// </summary>
public static class AppPaths
{
    /// <summary>Umgebungsvariable, die für Tests einen anderen Ordner vorgibt.</summary>
    public const string HomeVariable = "BACKUPTOOL_HOME";

    public static bool IsOverridden => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(HomeVariable));

    public static string Home => IsOverridden
        ? Environment.GetEnvironmentVariable(HomeVariable)!
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "BackupTool");

    public static string ExePath => Path.Combine(Home, "BackupTool.exe");

    public static string SettingsPath => Path.Combine(Home, "settings.json");

    public static string LogsDirectory => Path.Combine(Home, "Protokolle");

    /// <summary>Speicherort der Einstellungen bis Version 3.1.</summary>
    public static string LegacySettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BackupTool", "settings.json");

    /// <summary>
    /// Übernimmt alte Einstellungen einmalig. Die alte Datei bleibt liegen,
    /// vorhandene neue Einstellungen werden nie überschrieben.
    /// </summary>
    public static bool MigrateSettings(string legacyPath, string newPath)
    {
        if (File.Exists(newPath) || !File.Exists(legacyPath))
        {
            return false;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
        File.Copy(legacyPath, newPath);
        return true;
    }
}
