using System.Text.Json;
using System.Text.Json.Serialization;

namespace BackupTool.Core.Settings;

/// <summary>Ergebnis von <see cref="SettingsStore.Load"/>.</summary>
/// <param name="Settings">Die geladenen (oder Standard-)Einstellungen.</param>
/// <param name="Warning">Hinweis für das Log, falls die Datei defekt war; sonst null.</param>
public sealed record SettingsLoadResult(AppSettings Settings, string? Warning);

/// <summary>
/// Lädt und speichert <see cref="AppSettings"/> als JSON,
/// standardmäßig unter <c>%APPDATA%\BackupTool\settings.json</c>.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new TolerantEnumConverter<AppTheme>(AppTheme.Light) },
    };

    public SettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? DefaultFilePath;
    }

    public static string DefaultFilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BackupTool",
        "settings.json");

    public string FilePath { get; }

    /// <summary>
    /// Lädt die Einstellungen. Fehlt die Datei, gibt es Standardwerte.
    /// Ist sie defekt, wird sie als <c>settings.corrupt-*.json</c> beiseitegelegt
    /// (nichts geht verloren) und es gibt Standardwerte plus Warnung.
    /// </summary>
    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new SettingsLoadResult(new AppSettings(), null);
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                ?? throw new JsonException("Datei enthält keine Einstellungen.");
            return new SettingsLoadResult(settings.Normalize(), null);
        }
        catch (JsonException ex)
        {
            var backup = MoveCorruptFileAside();
            var warning = $"Einstellungen konnten nicht gelesen werden ({ex.Message}). " +
                          $"Standardwerte werden verwendet. Defekte Datei gesichert als: {backup}";
            return new SettingsLoadResult(new AppSettings(), warning);
        }
    }

    /// <summary>
    /// Speichert atomar: erst in eine Temp-Datei, dann per Rename ersetzen.
    /// So bleibt bei Absturz/Stromausfall immer eine gültige Datei übrig.
    /// </summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tempPath, FilePath, overwrite: true);
    }

    private string MoveCorruptFileAside()
    {
        var directory = Path.GetDirectoryName(FilePath) ?? "";
        var name = Path.GetFileNameWithoutExtension(FilePath);
        var backup = Path.Combine(directory, $"{name}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            File.Move(FilePath, backup, overwrite: true);
            return backup;
        }
        catch (IOException)
        {
            return "(Sichern fehlgeschlagen, Original unverändert)";
        }
        catch (UnauthorizedAccessException)
        {
            return "(Sichern fehlgeschlagen, Original unverändert)";
        }
    }

    /// <summary>
    /// Liest Enums als Text; unbekannte Werte führen zum Standardwert statt zu einem Fehler,
    /// damit z. B. ein falscher Theme-Name nicht die ganze Konfiguration verwirft.
    /// </summary>
    private sealed class TolerantEnumConverter<TEnum>(TEnum fallback) : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String
                && Enum.TryParse<TEnum>(reader.GetString(), ignoreCase: true, out var value)
                && Enum.IsDefined(value))
            {
                return value;
            }
            if (reader.TokenType == JsonTokenType.Number
                && reader.TryGetInt32(out var number)
                && Enum.IsDefined(typeof(TEnum), number))
            {
                return (TEnum)Enum.ToObject(typeof(TEnum), number);
            }
            reader.Skip();
            return fallback;
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToString());
    }
}
