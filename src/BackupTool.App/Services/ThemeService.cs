using BackupTool.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace BackupTool.App.Services;

internal static class ThemeService
{
    public static void Apply(AppTheme theme)
    {
        ApplicationThemeManager.Apply(
            theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
            WindowBackdropType.Mica,
            updateAccent: true);
    }
}
