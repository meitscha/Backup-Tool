using System.Diagnostics;
using System.Net.Http;
using BackupTool.App.Services;
using BackupTool.Core;
using BackupTool.Core.Backup;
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

    private long? _neededBytes;
    private bool _neededScanning;
    private int _spaceRequest;

    /// <summary>Rechts neben „Ziel“: freier und (nach der Prüfung) benötigter Platz.</summary>
    [ObservableProperty]
    private string targetSpaceText = "";

    [ObservableProperty]
    private bool targetSpaceLow;

    private async Task RefreshTargetSpaceAsync(bool delay = false)
    {
        _trashCts?.Cancel(); // eine noch laufende Zählung ist überholt
        var request = ++_spaceRequest;
        if (delay)
        {
            await Task.Delay(600); // nicht bei jedem getippten Zeichen aufs Netzwerk
        }

        long? free = null;
        if (request == _spaceRequest)
        {
            var target = TargetPath;
            if (!string.IsNullOrWhiteSpace(target) && TargetSpaceText.Length == 0)
            {
                TargetSpaceText = $"Frei: {DisplayText.Determining}";
            }
            try
            {
                free = await Task.Run(() => DiskSpace.GetFreeBytes(target)).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
                // Ziel antwortet nicht: keine Angabe.
            }
        }
        if (request != _spaceRequest)
        {
            return;
        }

        TargetSpaceLow = free is { } f && _neededBytes > f;
        var text = free is not { } available
            ? ""
            : _neededScanning
                ? $"Frei: {ByteFormatter.Format(available)} · benötigt: {DisplayText.Determining}"
                : _neededBytes is { } needed
                    ? $"Frei: {ByteFormatter.Format(available)} · benötigt: ca. {ByteFormatter.Format(needed)}"
                    : $"Frei: {ByteFormatter.Format(available)}";
        TargetSpaceText = text;
        TrashSizeText = "";
        if (text.Length > 0)
        {
            await UpdateTrashSizeAsync(request, TargetPath);
        }
    }

    private CancellationTokenSource? _trashCts;

    // ------------------------------------------------------------------ Herunterfahren

    private const int ShutdownDelaySeconds = 60;
    private CancellationTokenSource? _shutdownCts;

    /// <summary>Wird bewusst nicht gespeichert: gilt nur, solange das Programm läuft.</summary>
    [ObservableProperty]
    private bool shutdownAfterBackup;

    /// <summary>0 = nur bei Erfolg, 1 = auch bei Fehlern, 2 = auch bei Fehlschlag.</summary>
    [ObservableProperty]
    private int shutdownMode;

    /// <summary>Nach einem Abbruch durch den Benutzer wird nie heruntergefahren.</summary>
    private bool ShouldShutdown(BackupStatus status) => ShutdownAfterBackup && status switch
    {
        BackupStatus.Success => true,
        BackupStatus.CompletedWithErrors => ShutdownMode >= 1,
        BackupStatus.Failed => ShutdownMode == 2,
        _ => false,
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowShutdownChoice))]
    private bool shutdownPending;

    public bool ShowShutdownChoice => !ShutdownPending;

    [ObservableProperty]
    private string shutdownText = "";

    /// <summary>Der Countdown läuft: das Fenster soll sichtbar werden.</summary>
    public event EventHandler? ShutdownCountdownStarted;

    partial void OnShutdownAfterBackupChanged(bool value)
    {
        if (!value)
        {
            CancelShutdown();
        }
    }

    [RelayCommand]
    private void CancelShutdown() => _shutdownCts?.Cancel();

    private async Task CountdownAndShutdownAsync()
    {
        CancelShutdown();
        using var cts = new CancellationTokenSource();
        _shutdownCts = cts;
        ShutdownPending = true;
        ShutdownCountdownStarted?.Invoke(this, EventArgs.Empty);
        try
        {
            for (var seconds = ShutdownDelaySeconds; seconds > 0; seconds--)
            {
                ShutdownText = $"PC fährt in {seconds} Sekunden herunter.";
                await Task.Delay(TimeSpan.FromSeconds(1), cts.Token);
            }

            // Ohne /f: Programme mit ungespeicherten Änderungen können das Herunterfahren aufhalten.
            Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (OperationCanceledException)
        {
            // Vom Benutzer abgebrochen.
        }
        finally
        {
            if (_shutdownCts == cts)
            {
                _shutdownCts = null;
                ShutdownPending = false;
            }
        }
    }

    private bool CanOpenTarget() => !string.IsNullOrWhiteSpace(TargetPath);

    /// <summary>Öffnet das Ziel im Explorer (z. B. um den Papierkorb selbst zu leeren).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenTarget))]
    private async Task OpenTargetAsync()
    {
        var target = TargetPath.Trim();
        var reachable = false;
        try
        {
            reachable = await Task.Run(() => Path.IsPathFullyQualified(target) && Directory.Exists(target))
                .WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (TimeoutException)
        {
            // NAS antwortet nicht.
        }

        if (reachable)
        {
            // Der Ordner existiert (oben geprüft): die Shell öffnet ihn im Explorer.
            Process.Start(new ProcessStartInfo(Path.TrimEndingDirectorySeparator(target) + Path.DirectorySeparatorChar) { UseShellExecute = true });
        }
        else
        {
            ShowNotice($"Das Ziel {target} ist gerade nicht erreichbar.");
        }
    }

    /// <summary>Größe des Papierkorbs, rechtsbündig neben der Platzangabe.</summary>
    [ObservableProperty]
    private string trashSizeText = "";

    /// <summary>Zählt den Papierkorb im Hintergrund.</summary>
    private async Task UpdateTrashSizeAsync(int request, string target)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        _trashCts = cts;
        TrashSizeText = $"Papierkorb: {DisplayText.Determining}";
        long? size = null;
        try
        {
            size = await Task.Run(() => DiskSpace.GetTrashBytes(target, cts.Token), cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Zu langsam oder überholt: ohne Angabe.
        }
        finally
        {
            if (_trashCts == cts)
            {
                _trashCts = null;
            }
        }
        if (request == _spaceRequest)
        {
            TrashSizeText = size is { } bytes ? $"Papierkorb: {ByteFormatter.Format(bytes)}" : "";
        }
    }

    /// <summary>Protokoll-Anzeige auf Fehler und Warnungen (z. B. gesperrte Dateien) beschränken.</summary>
    [ObservableProperty]
    private bool showErrorsOnly;

    partial void OnShowErrorsOnlyChanged(bool value) =>
        System.Windows.Data.CollectionViewSource.GetDefaultView(Log).Filter = value
            ? item => item is BackupTool.Core.Backup.LogEntry
            {
                Kind: BackupTool.Core.Backup.LogKind.Error or BackupTool.Core.Backup.LogKind.Warning,
            }
            : null;

    public bool BookmarkEdge
    {
        get => _settings.BookmarkBrowsers.HasFlag(Browsers.Edge);
        set => SetBookmarks(Browsers.Edge, value);
    }

    public bool BookmarkChrome
    {
        get => _settings.BookmarkBrowsers.HasFlag(Browsers.Chrome);
        set => SetBookmarks(Browsers.Chrome, value);
    }

    public bool BookmarkFirefox
    {
        get => _settings.BookmarkBrowsers.HasFlag(Browsers.Firefox);
        set => SetBookmarks(Browsers.Firefox, value);
    }

    public static bool EdgeFound => BrowserBookmarks.Find(Browsers.Edge).Count > 0;

    public static bool ChromeFound => BrowserBookmarks.Find(Browsers.Chrome).Count > 0;

    public static bool FirefoxFound => BrowserBookmarks.Find(Browsers.Firefox).Count > 0;

    public bool BackupWallpaper
    {
        get => _settings.BackupWallpaper;
        set
        {
            _settings.BackupWallpaper = value;
            SaveSettings();
        }
    }

    public static bool WallpaperFound => DesktopWallpaper.Find().Count > 0;

    private void SetBookmarks(Browsers browser, bool on)
    {
        _settings.BookmarkBrowsers = on ? _settings.BookmarkBrowsers | browser : _settings.BookmarkBrowsers & ~browser;
        SaveSettings();
    }

    public static string ExtrasHint => $"Alles Angehakte wird in {ExtrasFolder.DefaultPath} gesammelt und von dort mitgesichert.";

    /// <summary>Gewählte Quellen plus der Sammelordner mit allem, was zusätzlich angehakt ist.</summary>
    private List<string> SourcesWithExtras()
    {
        var extras = ExtrasFolder.Update(_settings.BookmarkBrowsers, _settings.BackupWallpaper);
        if (extras.Failed.Count > 0)
        {
            ShowNotice($"Nicht alles konnte gesammelt werden: {string.Join(", ", extras.Failed)}");
        }
        return [.. Sources, .. extras.Sources];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderVersionText))]
    private bool updateAvailable;

    /// <summary>Kopfzeile: Version und ob es eine neuere gibt.</summary>
    public string HeaderVersionText
    {
        get
        {
            if (UpdateAvailable || (Version.TryParse(_settings.AvailableVersion, out var known) && known > AppVersion))
            {
                return $"{VersionText} · Neue Version verfügbar";
            }
            return _settings.LastUpdateCheckUtc is null ? VersionText : $"{VersionText} · aktuell";
        }
    }

    [ObservableProperty]
    private bool updateBannerOpen;

    [ObservableProperty]
    private string updateText = "";

    [ObservableProperty]
    private string updateStatus = "Zum Prüfen auf die Version klicken.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(InstallUpdateCommand))]
    private bool isUpdating;

    /// <summary>Einmalig nach einer Desktop-Verknüpfung fragen, falls noch keine auf die installierte EXE zeigt.</summary>
    public async Task OfferDesktopShortcutAsync()
    {
        if (_settings.DesktopShortcutAsked || !SelfInstaller.IsInstalledCopy || AppPaths.IsOverridden)
        {
            return;
        }

        try
        {
            if (!SelfInstaller.HasDesktopShortcut()
                && await _dialogs.ConfirmAsync("Desktop-Verknüpfung",
                    "Soll eine Verknüpfung auf dem Desktop angelegt werden?", "Ja, anlegen", "Nein"))
            {
                SelfInstaller.CreateDesktopShortcut();
            }
            _settings.DesktopShortcutAsked = true;
            SaveSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                      or System.Reflection.TargetInvocationException or System.Runtime.InteropServices.COMException)
        {
            ShowNotice($"Desktop-Verknüpfung nicht möglich: {ex.Message}");
        }
    }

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
            OnPropertyChanged(nameof(HeaderVersionText));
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

    /// <summary>Klick auf die Version in der Kopfzeile: prüfen und das Ergebnis melden.</summary>
    [RelayCommand]
    private async Task CheckForUpdateFromHeaderAsync()
    {
        if (IsUpdating)
        {
            return;
        }
        while (_checking)
        {
            await Task.Delay(100); // Die automatische Prüfung läuft gerade.
        }
        var before = _settings.LastUpdateCheckUtc;
        await CheckForUpdateAsync();

        var message = _settings.LastUpdateCheckUtc == before
            ? UpdateStatus // Prüfung fehlgeschlagen.
            : _update is null
                ? $"Keine neue Version. Du hast bereits die neueste ({VersionText})."
                : $"Neue Version {_update.Version} verfügbar. Zum Installieren oben auf „Aktualisieren“ klicken.";
        await _dialogs.ShowMessageAsync("Update-Prüfung", message);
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

    private bool CanInstallUpdate() => _update is not null && !IsUpdating;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (!SelfInstaller.IsInstalledCopy)
        {
            UpdateStatus = "Aktualisieren geht nur mit der installierten EXE.";
            ShowNotice(UpdateStatus);
            return;
        }

        if (!await _dialogs.ConfirmAsync("Aktualisieren",
                "Achtung: Falls gerade ein Backup läuft, wird es abgebrochen.\nWillst du wirklich aktualisieren?", "Ja, aktualisieren"))
        {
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

            // Erst jetzt abbrechen: scheitert der Download, läuft das Backup ungestört weiter.
            if (IsRunning)
            {
                Cancel();
                while (IsRunning)
                {
                    await Task.Delay(200);
                }
            }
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
