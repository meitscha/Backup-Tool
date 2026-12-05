#if DEBUG
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BackupTool.App.ViewModels;

namespace BackupTool.App.DevTools;

/// <summary>
/// Nur Debug: startet optional einen echten Lauf über die UI, rendert das Fenster
/// als PNG und beendet die App. Dient zur automatischen Sichtprüfung.
/// </summary>
internal static class ScreenshotRunner
{
    public static async Task RunAsync(MainWindow window, MainViewModel viewModel, DevOptions options)
    {
        try
        {
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(500);

            if (options.AutoStart && viewModel.StartCommand.CanExecute(null))
            {
                await viewModel.StartCommand.ExecuteAsync(null);
                await Task.Delay(600);
            }

            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Render(window, options.ScreenshotPath!);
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
