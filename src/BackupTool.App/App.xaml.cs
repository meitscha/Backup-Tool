using System.Windows;
using System.Windows.Threading;
using BackupTool.App.Services;
using BackupTool.App.ViewModels;
using BackupTool.Core.Backup;
using BackupTool.Core.Settings;

namespace BackupTool.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var dev = DevOptions.Parse(e.Args);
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
        window.Show();

#if DEBUG
        if (dev.ScreenshotPath is not null)
        {
            _ = DevTools.ScreenshotRunner.RunAsync(window, viewModel, dev);
        }
#endif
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
