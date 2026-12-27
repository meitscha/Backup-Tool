using System.Diagnostics;
using BackupTool.Core;
using BackupTool.Core.Updates;

namespace BackupTool.App.Services;

/// <summary>Kopiert die veröffentlichte EXE beim Start in den festen Ordner unter AppData.</summary>
internal static class SelfInstaller
{
    /// <summary>Nur die veröffentlichte Einzel-EXE installiert sich (nicht <c>dotnet run</c>).</summary>
    public static bool IsPublished => !File.Exists(Path.Combine(AppContext.BaseDirectory, "BackupTool.dll"));

    public static bool IsInstalledCopy =>
        string.Equals(Environment.ProcessPath, AppPaths.ExePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Kopiert sich bei Bedarf. Eine neuere installierte Version bleibt unangetastet.</summary>
    public static void Install()
    {
        var source = Environment.ProcessPath!;
        var target = AppPaths.ExePath;
        Directory.CreateDirectory(AppPaths.Home);
        if (File.Exists(target) && FileVersion(target) > FileVersion(source))
        {
            return;
        }
        var temp = target + ".new";
        File.Copy(source, temp, overwrite: true);
        UpdateService.Replace(target, temp);
    }

    /// <summary>Startet die installierte EXE; sie wartet, bis dieser Prozess beendet ist.</summary>
    public static void StartInstalled(IEnumerable<string> args)
    {
        var start = new ProcessStartInfo(AppPaths.ExePath) { UseShellExecute = false };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }
        start.ArgumentList.Add("--wait-for");
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var process = Process.Start(start);
    }

    public static void WaitForPredecessor(string[] args)
    {
        var index = Array.IndexOf(args, "--wait-for");
        if (index < 0 || index + 1 >= args.Length || !int.TryParse(args[index + 1], out var id))
        {
            return;
        }
        try
        {
            using var process = Process.GetProcessById(id);
            process.WaitForExit(30_000);
        }
        catch (ArgumentException)
        {
            // Schon beendet.
        }
    }

    /// <summary>Verknüpfung im Startmenü, Autostart auf die installierte EXE, Reste entfernen.</summary>
    public static void FinishInstallation()
    {
        try
        {
            File.Delete(UpdateService.OldPath(AppPaths.ExePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Beim nächsten Start erneut.
        }

        if (AppPaths.IsOverridden)
        {
            return; // Testlauf: Startmenü und Registry nicht anfassen.
        }
        AutostartService.MigrateLegacyEntry();
        if (AutostartService.IsEnabled())
        {
            AutostartService.SetEnabled(true);
        }
        CreateStartMenuShortcut();
    }

    private static void CreateStartMenuShortcut() =>
        CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "BackupTool.lnk"));

    /// <summary>Zeigt auf dem eigenen oder gemeinsamen Desktop schon eine Verknüpfung auf die installierte EXE?</summary>
    public static bool HasDesktopShortcut() =>
        new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory }
            .Select(Environment.GetFolderPath)
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*.lnk"))
            .Any(link => OpenShortcut(link) is { } shortcut
                && string.Equals(
                    shortcut.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null,
                        System.Globalization.CultureInfo.InvariantCulture) as string,
                    AppPaths.ExePath, StringComparison.OrdinalIgnoreCase));

    public static void CreateDesktopShortcut() =>
        CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BackupTool.lnk"));

    /// <summary>Öffnet eine vorhandene oder neue .lnk-Datei über WScript.Shell.</summary>
    private static object? OpenShortcut(string link)
    {
        if (Type.GetTypeFromProgID("WScript.Shell") is not { } type || Activator.CreateInstance(type) is not { } shell)
        {
            return null;
        }
        return type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, [link],
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void CreateShortcut(string link)
    {
        if (OpenShortcut(link) is not { } shortcut)
        {
            return;
        }
        var type = shortcut.GetType();
        type.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, [AppPaths.ExePath], System.Globalization.CultureInfo.InvariantCulture);
        type.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, [AppPaths.Home], System.Globalization.CultureInfo.InvariantCulture);
        type.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, null, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Version FileVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }
}
