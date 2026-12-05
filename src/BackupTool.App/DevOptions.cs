using BackupTool.Core.Settings;

namespace BackupTool.App;

/// <summary>
/// Entwickler-Schalter für automatisierte UI-Prüfungen (nur in Debug-Builds wirksam):
/// <c>--screenshot datei.png [--theme dark] [--source X]… [--exclude X]… [--target X] [--full] [--autostart]</c>.
/// Im Screenshot-Modus wird eine temporäre Einstellungsdatei verwendet,
/// die echten Einstellungen bleiben unberührt.
/// </summary>
internal sealed class DevOptions
{
    public string? ScreenshotPath { get; private set; }
    public string? SettingsPath { get; private set; }
    public bool AutoStart { get; private set; }

    private AppTheme? _theme;
    private bool _full;
    private string? _target;
    private readonly List<string> _sources = [];
    private readonly List<string> _exclusions = [];

    public static DevOptions Parse(string[] args)
    {
        var options = new DevOptions();
#if DEBUG
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (args[i])
            {
                case "--screenshot": options.ScreenshotPath = Next(); break;
                case "--theme": options._theme = Next() == "dark" ? AppTheme.Dark : AppTheme.Light; break;
                case "--source": options._sources.Add(Next()); break;
                case "--exclude": options._exclusions.Add(Next()); break;
                case "--target": options._target = Next(); break;
                case "--full": options._full = true; break;
                case "--autostart": options.AutoStart = true; break;
            }
        }
        if (options.ScreenshotPath is not null)
        {
            options.SettingsPath = Path.Combine(Path.GetTempPath(), $"BackupTool-dev-{Guid.NewGuid():N}.json");
        }
#endif
        return options;
    }

    public void ApplyTo(AppSettings settings)
    {
        if (ScreenshotPath is null)
        {
            return;
        }
        if (_theme is not null)
        {
            settings.Theme = _theme.Value;
        }
        settings.Sources = [.. _sources];
        settings.Exclusions = [.. _exclusions];
        settings.TargetPath = _target ?? "";
        settings.Incremental = !_full;
    }
}
