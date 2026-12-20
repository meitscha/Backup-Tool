using System.Runtime.Versioning;
using Microsoft.Win32;

namespace BackupTool.App.Services;

/// <summary>Verwaltet den Windows-Autostart über den Benutzer-Run-Key in der Registry.</summary>
[SupportedOSPlatform("windows")]
public static class AutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\CurrentVersion\Run";
    private const string ValueName = "BackupTool";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (key is null)
        {
            return;
        }

        if (enabled)
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                key.SetValue(ValueName, $"\"{exePath}\" --minimized");
            }
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
