using System.Globalization;
using System.Windows.Data;
using BackupTool.Core.Backup;

namespace BackupTool.App.ViewModels;

/// <summary>Kürzt lange Pfade in der Mitte, damit Anfang und Dateiname sichtbar bleiben.</summary>
internal static class PathDisplay
{
    public static string Shorten(string path, int maxLength = 80)
    {
        if (path.Length <= maxLength)
        {
            return path;
        }

        var parts = path.Split('\\');
        if (parts.Length < 4)
        {
            return path;
        }

        // Kopf: Laufwerk bzw. \\Server\Freigabe + erster Ordner; Ende: so viele Segmente wie passen.
        var headCount = path.StartsWith(@"\\", StringComparison.Ordinal) ? 4 : 2;
        headCount = Math.Min(headCount, parts.Length - 1);
        var head = string.Join('\\', parts[..headCount]);

        var tail = parts[^1];
        for (var i = parts.Length - 2; i >= headCount; i--)
        {
            var candidate = parts[i] + '\\' + tail;
            if (head.Length + 3 + candidate.Length > maxLength)
            {
                break;
            }
            tail = candidate;
        }
        return $"{head}\\…\\{tail}";
    }

    public static string FolderName(string path)
    {
        var trimmed = path.TrimEnd('\\');
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }
}

/// <summary>Log-Text mit gekürztem Pfad.</summary>
public sealed class LogMessageConverter : IValueConverter
{
    public static LogMessageConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not LogEntry entry)
        {
            return "";
        }
        return entry.Path is { Length: > 0 } path && entry.Message.Contains(path, StringComparison.Ordinal)
            ? entry.Message.Replace(path, PathDisplay.Shorten(path, 60), StringComparison.Ordinal)
            : entry.Message;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Letztes Segment eines Pfads ("Desktop") für die Quellen-/Ausnahmenliste.</summary>
public sealed class FolderNameConverter : IValueConverter
{
    public static FolderNameConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string path ? PathDisplay.FolderName(path) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
