using System.Globalization;
using BackupTool.Core.Paths;

namespace BackupTool.Core.Execution;

/// <summary>
/// Papierkorb am Ziel: <c>&lt;Ziel&gt;\_Papierkorb\YYYY-MM-DD_HHMM\</c>.
/// Flach (ohne Ordnerstruktur); gleiche Namen werden hochgezählt
/// (<c>datei.txt</c>, <c>datei_1.txt</c>, <c>datei_2.txt</c> …). Wird nie automatisch geleert.
/// </summary>
internal sealed class RecycleBin
{
    public const string FolderName = "_Papierkorb";

    private readonly HashSet<string> _usedNames = new(PathHelper.Comparer);
    private readonly Lock _lock = new();
    private bool _created;

    public RecycleBin(string targetRoot, DateTime runStartLocal)
    {
        FolderPath = PathHelper.Combine(
            PathHelper.Combine(targetRoot, FolderName),
            runStartLocal.ToString("yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture));
    }

    public string FolderPath { get; }

    public int MovedCount { get; private set; }

    /// <summary>Verschiebt eine Datei oder einen ganzen Ordner vom Ziel in den Papierkorb und gibt den neuen Pfad zurück.</summary>
    /// <exception cref="IOException">Verschieben fehlgeschlagen; die Datei bleibt dann unverändert liegen.</exception>
    public string Move(string targetFilePath)
    {
        lock (_lock)
        {
            if (!_created)
            {
                Directory.CreateDirectory(FolderPath);
                _created = true;
            }

            var destination = ReserveName(Path.GetFileName(targetFilePath));
            // Liegt auf derselben Freigabe → reines Umbenennen, kein Kopieren.
            if (Directory.Exists(targetFilePath))
            {
                Directory.Move(targetFilePath, destination);
            }
            else
            {
                File.Move(targetFilePath, destination, overwrite: false);
            }
            MovedCount++;
            return destination;
        }
    }

    private string ReserveName(string fileName)
    {
        var candidate = fileName;
        var counter = 0;
        while (_usedNames.Contains(candidate) || Path.Exists(PathHelper.Combine(FolderPath, candidate)))
        {
            counter++;
            candidate = NumberedName(fileName, counter);
        }
        _usedNames.Add(candidate);
        return PathHelper.Combine(FolderPath, candidate);
    }

    /// <summary><c>bericht.pdf</c> → <c>bericht_1.pdf</c>, <c>.gitignore</c> → <c>.gitignore_1</c>.</summary>
    internal static string NumberedName(string fileName, int counter)
    {
        var extension = Path.GetExtension(fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.Length == 0)
        {
            return $"{fileName}_{counter}";
        }
        return $"{stem}_{counter}{extension}";
    }
}
