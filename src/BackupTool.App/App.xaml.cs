using System.Windows;
using System.Windows.Threading;
using BackupTool.App.Services;
using BackupTool.App.ViewModels;
using BackupTool.Core;
using BackupTool.Core.Backup;
using BackupTool.Core.Monitoring;
using BackupTool.Core.Settings;

namespace BackupTool.App;

public partial class App : System.Windows.Application, IDisposable
{
    private SingleInstanceService? _singleInstance;
    private TrayIconService? _trayIcon;
    private BackgroundMonitorController? _monitor;
    private ReminderPopupWindow? _activePopup;
    private DispatcherTimer? _updateTimer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var dev = DevOptions.Parse(e.Args);
        if (dev.ScreenshotPath is null)
        {
            SelfInstaller.WaitForPredecessor(e.Args);
            _singleInstance = SingleInstanceService.TryAcquire();
            if (!_singleInstance.IsPrimary)
            {
                _singleInstance.SignalExistingInstance();
                _singleInstance.Dispose();
                _singleInstance = null;
                Shutdown();
                return;
            }

            if (SelfInstaller.IsPublished && !SelfInstaller.IsInstalledCopy)
            {
                var firstInstall = SelfInstaller.IsFirstInstall;
                if ((firstInstall && !ConfirmInstallation()) || TryMoveToInstallFolder(e.Args, deleteSource: firstInstall))
                {
                    Shutdown();
                    return;
                }
            }
            PrepareHomeFolder();
            _ = SelfInstaller.DeleteDownloadedSourceAsync(e.Args);
        }

        var store = new SettingsStore(dev.SettingsPath);
        var loaded = store.Load();
        var settings = loaded.Settings;
        dev.ApplyTo(settings);

        ThemeService.Apply(settings.Theme);

        var viewModel = new MainViewModel(store, settings, new DialogService(), new BackupEngine());
        if (loaded.Warning is not null)
        {
            viewModel.ShowNotice(loaded.Warning);
        }

        var window = new MainWindow(viewModel);
        MainWindow = window;
        SessionEnding += (_, _) => window.AllowClose();

        // Autostart: Fenster gar nicht erst zeigen, nur das Symbol im Infobereich (unabhängig von MinimizeToTray).
        var startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        if (startMinimized)
        {
            window.WindowState = WindowState.Minimized;
        }
        else
        {
            window.Show();
        }

        if (dev.ScreenshotPath is null)
        {
            _singleInstance?.ListenForActivation(() => Dispatcher.BeginInvoke(window.RestoreFromTray));

            if (!startMinimized)
            {
                // Erst fragen, wenn das Fenster steht (greift nach Erstinstallation und Update).
                Dispatcher.BeginInvoke(async () => await viewModel.OfferDesktopShortcutAsync(), DispatcherPriority.ApplicationIdle);
            }

            _trayIcon = new TrayIconService(
                onOpen: () => Dispatcher.BeginInvoke(window.RestoreFromTray),
                onExit: () => Dispatcher.BeginInvoke(window.ExitApplication));
            _trayIcon.UpdateTooltip(viewModel.FormatTrayTooltip(null));

            _monitor = new BackgroundMonitorController(
                getSettings: viewModel.GetSettingsSnapshot,
                isBackupRunning: () => viewModel.IsRunning,
                onScanCompleted: scan => Dispatcher.BeginInvoke(() =>
                {
                    viewModel.UpdateBackgroundStatus(scan);
                    _trayIcon?.UpdateTooltip(viewModel.FormatTrayTooltip(scan));
                }),
                onReminderDue: (days, scan) => Dispatcher.BeginInvoke(() => ShowReminderPopup(window, viewModel, days, scan)))
            {
                ScanStarted = () => Dispatcher.BeginInvoke(viewModel.ShowScanStarted),
            };
            viewModel.RunFinished += (_, result) => _monitor?.BackupFinished(result.Status);
            _monitor.Start();

            // Bei jedem Start prüfen; danach alle 5 Minuten nachsehen, ob die 6 Stunden um sind (hält auch Standby aus).
            var startCheckDone = false;
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Interval = TimeSpan.FromMinutes(5);
                if (startCheckDone)
                {
                    await viewModel.CheckForUpdateIfDueAsync();
                }
                else
                {
                    startCheckDone = true;
                    await viewModel.CheckForUpdateCommand.ExecuteAsync(null);
                }
            };
            _updateTimer.Start();
        }

#if DEBUG
        if (dev.ScreenshotPath is not null)
        {
            _ = DevTools.ScreenshotRunner.RunAsync(window, viewModel, dev);
        }
#endif
    }

    private static bool ConfirmInstallation() =>
        System.Windows.MessageBox.Show(
            "Soll BackupTool auf diesem PC installiert werden?\n\n"
            + "Das Programm wird in deinen Benutzerordner (AppData) kopiert, die heruntergeladene Datei wird danach gelöscht.",
            "BackupTool installieren", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    /// <summary>Kopiert sich nach AppData und startet von dort; bei Fehlern läuft diese EXE weiter.</summary>
    private bool TryMoveToInstallFolder(string[] args, bool deleteSource)
    {
        try
        {
            SelfInstaller.Install();
            _singleInstance?.Dispose();
            _singleInstance = null;
            SelfInstaller.StartInstalled(args, deleteSource);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            System.Windows.MessageBox.Show(
                $"BackupTool konnte sich nicht installieren und läuft von hier weiter:\n\n{ex.Message}",
                "BackupTool", MessageBoxButton.OK, MessageBoxImage.Warning);
            _singleInstance ??= SingleInstanceService.TryAcquire();
            return false;
        }
    }

    private static void PrepareHomeFolder()
    {
        try
        {
            AppPaths.MigrateSettings(AppPaths.LegacySettingsPath, AppPaths.SettingsPath);
            if (SelfInstaller.IsInstalledCopy)
            {
                SelfInstaller.FinishInstallation();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                      or System.Reflection.TargetInvocationException or System.Runtime.InteropServices.COMException)
        {
            System.Windows.MessageBox.Show($"Einrichtung unvollständig:\n\n{ex.Message}", "BackupTool",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowReminderPopup(MainWindow window, MainViewModel viewModel, int daysSinceBackup, BackgroundScanResult? scan)
    {
        if (_activePopup is not null)
        {
            return;
        }

        var statusLine = scan is null
            ? "Zielstatus noch nicht geprüft."
            : scan.TargetReachable
                ? scan.PendingFiles == 0
                    ? "Ziel ist erreichbar • Keine neuen Änderungen gefunden."
                    : $"Ziel ist erreichbar • {scan.PendingFiles:N0} neue/geänderte Datei(en) ({ByteFormatter.Format(scan.PendingBytes)})"
                : "Ziel aktuell nicht erreichbar (z. B. NAS ausgeschaltet).";

        var popup = new ReminderPopupWindow(daysSinceBackup, statusLine);
        _activePopup = popup;
        popup.Closed += (_, _) =>
        {
            _activePopup = null;
            switch (popup.SelectedAction)
            {
                case ReminderAction.BackupNow:
                    window.RestoreFromTray();
                    viewModel.TryStartFromReminder();
                    break;
                case ReminderAction.Snooze:
                    viewModel.SnoozeReminder();
                    break;
            }
        };
        popup.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    public void Dispose()
    {
        _updateTimer?.Stop();
        _monitor?.Dispose();
        _monitor = null;
        _trayIcon?.Dispose();
        _trayIcon = null;
        _singleInstance?.Dispose();
        _singleInstance = null;
        GC.SuppressFinalize(this);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        System.Windows.MessageBox.Show(
            MainWindow,
            $"Unerwarteter Fehler:\n\n{e.Exception.Message}",
            "BackupTool",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
