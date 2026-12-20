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

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var dev = DevOptions.Parse(e.Args);
        if (dev.ScreenshotPath is null)
        {
            _singleInstance = SingleInstanceService.TryAcquire();
            if (!_singleInstance.IsPrimary)
            {
                _singleInstance.SignalExistingInstance();
                _singleInstance.Dispose();
                _singleInstance = null;
                Shutdown();
                return;
            }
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

        var startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                             && settings.MinimizeToTray;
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

            _trayIcon = new TrayIconService(
                onOpen: () => Dispatcher.BeginInvoke(window.RestoreFromTray),
                onExit: () => Dispatcher.BeginInvoke(window.Close));
            _trayIcon.UpdateTooltip(viewModel.FormatTrayTooltip(null));

            _monitor = new BackgroundMonitorController(
                getSettings: viewModel.GetSettingsSnapshot,
                isBackupRunning: () => viewModel.IsRunning,
                onScanCompleted: scan => Dispatcher.BeginInvoke(() =>
                {
                    viewModel.UpdateBackgroundStatus(scan);
                    _trayIcon?.UpdateTooltip(viewModel.FormatTrayTooltip(scan));
                }),
                onReminderDue: (days, scan) => Dispatcher.BeginInvoke(() => ShowReminderPopup(window, viewModel, days, scan)));
            _monitor.Start();
        }

#if DEBUG
        if (dev.ScreenshotPath is not null)
        {
            _ = DevTools.ScreenshotRunner.RunAsync(window, viewModel, dev);
        }
#endif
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
