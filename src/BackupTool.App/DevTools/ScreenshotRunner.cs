#if DEBUG
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BackupTool.App.ViewModels;

namespace BackupTool.App.DevTools;

/// <summary>
/// Nur Debug: startet optional einen echten Lauf über die UI, macht Screenshots
/// (auch während des Laufs), kann abbrechen, schreibt einen Textbericht und beendet die App.
/// </summary>
internal static class ScreenshotRunner
{
    public static async Task RunAsync(MainWindow window, MainViewModel viewModel, DevOptions options)
    {
        var report = new StringBuilder();
        try
        {
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(500);

            if (options.AutoStart && viewModel.StartCommand.CanExecute(null))
            {
                var stopwatch = Stopwatch.StartNew();
                var run = viewModel.StartCommand.ExecuteAsync(null);
                var side = new List<Task>();

                if (options.MidShotPath is not null)
                {
                    side.Add(Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(options.MidShotAfterSeconds));
                        await window.Dispatcher.InvokeAsync(() =>
                        {
                            if (viewModel.IsRunning)
                            {
                                Render(window, options.MidShotPath);
                                report.AppendLine($"Midshot nach {options.MidShotAfterSeconds} s: {viewModel.PhaseText} | {viewModel.FilesText} | {viewModel.BytesText} | {viewModel.SpeedText} | Rest {viewModel.EtaText} | {viewModel.ProgressPercent:0.0} %");
                            }
                            else
                            {
                                report.AppendLine("Midshot: Lauf war schon beendet.");
                            }
                        });
                    }));
                }

                if (options.CancelAfterSeconds is { } cancelAfter)
                {
                    side.Add(Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(cancelAfter));
                        await window.Dispatcher.InvokeAsync(() =>
                        {
                            if (viewModel.CancelCommand.CanExecute(null))
                            {
                                report.AppendLine($"Abbrechen gedrückt nach {cancelAfter} s, aktuelle Datei: {viewModel.CurrentItem}");
                                viewModel.CancelCommand.Execute(null);
                            }
                        });
                    }));
                }

                await run;
                report.AppendLine($"Laufzeit (Klick bis Ende): {stopwatch.Elapsed.TotalSeconds:0.0} s");
                await Task.WhenAll(side);
                await Task.Delay(600);
            }

            if (options.FakeLog)
            {
                foreach (var kind in new[] { BackupTool.Core.Backup.LogKind.Info, BackupTool.Core.Backup.LogKind.Copied,
                             BackupTool.Core.Backup.LogKind.Warning, BackupTool.Core.Backup.LogKind.Copied, BackupTool.Core.Backup.LogKind.Error })
                {
                    viewModel.Log.Add(new BackupTool.Core.Backup.LogEntry(DateTime.Now, kind, $"Beispiel: {kind}"));
                }
                viewModel.ShowErrorsOnly = true;
                await Task.Delay(300);
            }
            if (options.FakeRun is { } fakeRun)
            {
                // Beispielwerte wie während eines Laufs, "determining" = noch nichts bekannt.
                var unknown = fakeRun == "determining";
                viewModel.PhaseText = unknown ? "Analysiere Quellen und Ziel …" : "Kopiere Dateien …";
                viewModel.ProgressPercent = unknown ? 0 : 63;
                viewModel.FilesText = unknown ? DisplayText.Determining : "128.450 / 204.318";
                viewModel.BytesText = unknown ? DisplayText.Determining : "148,6 GB / 236,4 GB";
                viewModel.SpeedText = unknown ? DisplayText.Determining : "112,4 MB/s";
                viewModel.EtaText = unknown ? DisplayText.Determining : "ca. 1 Std 12 Min";
                if (fakeRun == "shutdown")
                {
                    // Nur Anzeige, es wird nichts heruntergefahren.
                    viewModel.ShutdownAfterBackup = true;
                    viewModel.PhaseText = "Fertig";
                    viewModel.ProgressPercent = 100;
                    viewModel.ShutdownText = "PC fährt in 60 Sekunden herunter.";
                    viewModel.ShutdownPending = true;
                }
                await Task.Delay(300);
            }
            if (options.FakeStatus)
            {
                viewModel.UpdateBackgroundStatus(new BackupTool.Core.Monitoring.BackgroundScanResult(true, null, 132, 48_000_000, 0)
                {
                    Folders =
                    [
                        new(@"C:\Users\User\Desktop", 2, 0, 40_000),
                        new(@"C:\Users\User\Documents\Rechnungen", 3, 7, 2_000_000),
                        new(@"C:\Users\User\Pictures\Fotos\2026\Sommerurlaub\Italien\Strand", 120, 0, 45_960_000),
                    ],
                });
                await Task.Delay(300);
            }
            if (options.FakeUpdate)
            {
                viewModel.ShowUpdate(new BackupTool.Core.Updates.UpdateInfo(new Version(9, 9, 9), new Uri("https://example.invalid"), 0, null));
            }
            if (options.Page is not null)
            {
                viewModel.ShowPageCommand.Execute(options.Page);
                await Task.Delay(600);
            }
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Render(window, options.ScreenshotPath!);

            // Popups sind eigene Fenster: die Ordnerliste als zweites Bild speichern.
            if (options.FakeStatus && window.FindName("PendingPopup") is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement list } popup)
            {
                viewModel.PendingOpen = true;
                await Task.Delay(600);
                var image = new RenderTargetBitmap((int)list.ActualWidth, (int)list.ActualHeight + 6, 96, 96, PixelFormats.Pbgra32);
                image.Render(list);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(Path.ChangeExtension(options.ScreenshotPath!, ".ordner.png")))
                {
                    png.Save(file);
                }
                popup.IsOpen = false;
            }

            if (options.ReportPath is not null)
            {
                report.AppendLine($"Titel: {viewModel.SummaryTitle}");
                report.AppendLine($"Meldung: {viewModel.SummaryMessage}");
                foreach (var failure in viewModel.Failures)
                {
                    report.AppendLine($"Fehler: [{failure.Kind}] {failure.Path} – {failure.Message}");
                }
                report.AppendLine("--- Log (letzte 15) ---");
                foreach (var entry in viewModel.Log.TakeLast(15))
                {
                    report.AppendLine($"{entry.Time:HH:mm:ss} {entry.Kind,-8} {entry.Message}");
                }
                File.WriteAllText(options.ReportPath, report.ToString());
            }
        }
        finally
        {
            if (options.SettingsPath is not null)
            {
                try { File.Delete(options.SettingsPath); } catch (IOException) { }
            }
            Application.Current.Shutdown();
        }
    }

    private static void Render(Window window, string path)
    {
        var content = (FrameworkElement)window.Content;
        var size = new Size(content.ActualWidth, content.ActualHeight);
        var dpi = VisualTreeHelper.GetDpi(window);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Mica ist im Bitmap transparent → Theme-Hintergrund darunterlegen.
            dc.DrawRectangle((Brush)window.FindResource("ApplicationBackgroundBrush"), null, new Rect(size));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(size));
        }

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(size.Width * dpi.DpiScaleX),
            (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
#endif
