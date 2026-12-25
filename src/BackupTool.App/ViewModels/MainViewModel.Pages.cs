using System.Diagnostics;
using System.Net.Http;
using BackupTool.App.Services;
using BackupTool.Core;
using BackupTool.Core.Updates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BackupTool.App.ViewModels;

public enum AppPage
{
    Main,
    Settings,
    Info,
}

/// <summary>Seiten (Einstellungen, Info) und Update-Funktion.</summary>
public sealed partial class MainViewModel
{
    private UpdateInfo? _update;
    private bool _checking;

    public static Version AppVersion { get; } = UpdateService.Normalize(typeof(MainViewModel).Assembly.GetName().Version!);

    public static string VersionText => $"Version {AppVersion}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMainPage), nameof(IsSettingsPage), nameof(IsInfoPage))]
    private AppPage page;

    public bool IsMainPage => Page == AppPage.Main;

    public bool IsSettingsPage => Page == AppPage.Settings;

    public bool IsInfoPage => Page == AppPage.Info;

    [ObservableProperty]
    private bool menuOpen;

    [ObservableProperty]
    private bool updateAvailable;

    [ObservableProperty]
    private bool updateBannerOpen;

    [ObservableProperty]
    private string updateText = "";

    [ObservableProperty]
    private string updateStatus = "Zum Prüfen auf die Version klicken.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(InstallUpdateCommand))]
    private bool isUpdating;

    [RelayCommand]
    private void ShowPage(string target)
    {
        MenuOpen = false;
        Page = Enum.Parse<AppPage>(target);
    }

    [RelayCommand]
    private static void OpenHomepage() =>
        Process.Start(new ProcessStartInfo("https://meitscha.at/") { UseShellExecute = true });

    [RelayCommand]
    private static void OpenLogsFolder()
    {
        Directory.CreateDirectory(AppPaths.LogsDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.LogsDirectory}\"") { UseShellExecute = true });
    }

    /// <summary>Vom Zeitgeber: nur prüfen, wenn seit der letzten Prüfung 6 Stunden vergangen sind.</summary>
    public async Task CheckForUpdateIfDueAsync()
    {
        var pending = _update is null && Version.TryParse(_settings.AvailableVersion, out var known) && known > AppVersion;
        if (pending || UpdateService.IsCheckDue(_settings.LastUpdateCheckUtc, DateTimeOffset.UtcNow))
        {
            await CheckForUpdateAsync();
        }
    }

    [RelayCommand]
    private async Task CheckForUpdateAsync()
    {
        if (_checking || IsUpdating)
        {
            return;
        }
        _checking = true;
        UpdateStatus = "Wird geprüft …";
        try
        {
            using var client = UpdateService.CreateClient();
            ShowUpdate(await UpdateService.CheckAsync(client, AppVersion));
            _settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            _settings.AvailableVersion = _update?.Version.ToString();
            SaveSettings();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                      or InvalidOperationException or KeyNotFoundException)
        {
            UpdateStatus = "Prüfung nicht möglich. Besteht eine Internetverbindung?";
        }
        finally
        {
            _checking = false;
        }
    }

    public void ShowUpdate(UpdateInfo? update)
    {
        _update = update;
        UpdateAvailable = update is not null;
        UpdateBannerOpen = update is not null;
        UpdateText = update is null ? "" : $"Neue Version {update.Version} verfügbar. Wollen Sie aktualisieren?";
        UpdateStatus = update is null ? "Du hast die neueste Version." : UpdateText;
        InstallUpdateCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void PostponeUpdate() => UpdateBannerOpen = false;

    private bool CanInstallUpdate() => _update is not null && !IsRunning && !IsUpdating;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (!SelfInstaller.IsInstalledCopy)
        {
            UpdateStatus = "Aktualisieren geht nur mit der installierten EXE.";
            ShowNotice(UpdateStatus);
            return;
        }

        IsUpdating = true; // sperrt auch „Backup starten“
        UpdateStatus = "Update wird heruntergeladen …";
        UpdateText = UpdateStatus;
        try
        {
            var temp = AppPaths.ExePath + ".new";
            using var client = UpdateService.CreateClient();
            await UpdateService.DownloadAsync(client, _update!, temp);
            UpdateService.Replace(AppPaths.ExePath, temp);
            SelfInstaller.StartInstalled([]);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                      or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            IsUpdating = false;
            UpdateStatus = $"Update fehlgeschlagen: {ex.Message}";
            UpdateText = UpdateStatus;
            ShowNotice(UpdateStatus);
        }
    }
}
