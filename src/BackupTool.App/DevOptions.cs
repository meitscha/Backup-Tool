using BackupTool.Core.Settings;

namespace BackupTool.App;

/// <summary>
/// Entwickler-Schalter für automatisierte UI-Prüfungen (nur in Debug-Builds wirksam):
/// <c>--screenshot datei.png [--theme dark] [--source X]… [--exclude X]… [--target X] [--full] [--autostart]</c>,
/// dazu <c>--midshot datei.png --midshot-after Sek</c> (Screenshot während des Laufs),
/// <c>--cancel-after Sek</c> (Abbrechen-Button nach X Sekunden) und <c>--report datei.txt</c> (Ergebnis als Text).
/// Im Screenshot-Modus wird eine temporäre Einstellungsdatei verwendet,
/// die echten Einstellungen bleiben unberührt.
/// </summary>
internal sealed class DevOptions
{
    public string? ScreenshotPath { get; private set; }
    public string? SettingsPath { get; private set; }
    public bool AutoStart { get; private set; }
    public string? MidShotPath { get; private set; }
    public double MidShotAfterSeconds { get; private set; } = 5;
    public double? CancelAfterSeconds { get; private set; }
    public string? ReportPath { get; private set; }
    public string? Page { get; private set; }
    public bool FakeUpdate { get; private set; }
    public bool FakeStatus { get; private set; }
    public bool FakeLog { get; private set; }
    public string? FakeRun { get; private set; }

#pragma warning disable CS0649 // Im Release-Build werden die Entwickler-Schalter nie gesetzt.
    private AppTheme? _theme;
    private bool _full;
    private string? _target;
#pragma warning restore CS0649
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
                case "--midshot": options.MidShotPath = Next(); break;
                case "--midshot-after": options.MidShotAfterSeconds = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
                case "--cancel-after": options.CancelAfterSeconds = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
                case "--report": options.ReportPath = Next(); break;
                case "--page": options.Page = Next(); break;
                case "--fake-update": options.FakeUpdate = true; break;
                case "--fake-status": options.FakeStatus = true; break;
                case "--fake-log": options.FakeLog = true; break;
                case "--fake-run": options.FakeRun = Next(); break;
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
