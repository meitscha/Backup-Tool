using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text;
using System.Diagnostics;
using System.Windows.Threading;
using BackupTool.App.Services;
using BackupTool.Core;
using BackupTool.Core.Backup;
using BackupTool.Core.Monitoring;
using BackupTool.Core.Paths;
using BackupTool.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace BackupTool.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly BackupEngine _engine;
    private readonly DispatcherTimer _uiTimer;
    private readonly bool _initialized;

    private CancellationTokenSource? _cts;
    private QueueObserver? _observer;

    public MainViewModel(SettingsStore store, AppSettings settings, IDialogService dialogs, BackupEngine engine)
    {
        _store = store;
        _settings = settings;
        _dialogs = dialogs;
        _engine = engine;

        Sources = new ObservableCollection<string>(settings.Sources);
        Exclusions = new ObservableCollection<string>(settings.Exclusions);
        targetPath = settings.TargetPath;
        incremental = settings.Incremental;
        isDarkTheme = settings.Theme == AppTheme.Dark;
        minimizeToTray = settings.MinimizeToTray;
        autostartEnabled = settings.AutostartEnabled || AutostartService.IsEnabled();
        UpdateLastBackupText();

        Sources.CollectionChanged += OnListChanged;
        Exclusions.CollectionChanged += OnListChanged;
        Log.CollectionChanged += (_, _) => ExportLogCommand.NotifyCanExecuteChanged();

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _uiTimer.Tick += (_, _) => PumpEngineEvents();
        _initialized = true;
        _ = RefreshTargetSpaceAsync();
    }

    /// <summary>Nach jedem Schub neuer Logzeilen (für automatisches Scrollen).</summary>
    public event EventHandler? LogAppended;

    /// <summary>Wenn ein Lauf endet (Erfolg, Fehler oder Abbruch).</summary>
    public event EventHandler<BackupResult>? RunFinished;

    // ------------------------------------------------------------------ Konfiguration

    public ObservableCollection<string> Sources { get; }

    public ObservableCollection<string> Exclusions { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveSourceCommand))]
    private string? selectedSource;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveExclusionCommand))]
    private string? selectedExclusion;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(OpenTargetCommand))]
    private string targetPath;

    [ObservableProperty]
    private bool incremental;

    [ObservableProperty]
    private bool isDarkTheme;

    [ObservableProperty]
    private bool minimizeToTray;

    [ObservableProperty]
    private bool autostartEnabled;

    [ObservableProperty]
    private string lastBackupText = "Noch kein Backup";

    [ObservableProperty]
    private string backgroundStatusText = "Änderungen werden ermittelt …";

    /// <summary>null = noch nicht geprüft.</summary>
    [ObservableProperty]
    private bool? targetReachable;

    /// <summary>Anzahl offener Änderungen; leer, solange nichts bekannt ist.</summary>
    [ObservableProperty]
    private string pendingText = "";

    [ObservableProperty]
    private bool noticeOpen;

    [ObservableProperty]
    private string noticeText = "";

    partial void OnTargetPathChanged(string value)
    {
        SaveSettings();
        _neededBytes = null;
        _ = RefreshTargetSpaceAsync(delay: true);
    }

    partial void OnIncrementalChanged(bool value) => SaveSettings();

    partial void OnIsDarkThemeChanged(bool value)
    {
        ThemeService.Apply(value ? AppTheme.Dark : AppTheme.Light);
        SaveSettings();
    }

    partial void OnMinimizeToTrayChanged(bool value) => SaveSettings();

    partial void OnAutostartEnabledChanged(bool value)
    {
        if (!_initialized)
        {
            return;
        }
        try
        {
            AutostartService.SetEnabled(value);
        }
        catch (Exception ex)
        {
            ShowNotice($"Autostart konnte nicht geändert werden: {ex.Message}");
        }
        SaveSettings();
    }

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        StartCommand.NotifyCanExecuteChanged();
        SaveSettings();
    }

    public void ShowNotice(string text)
    {
        NoticeText = text;
        NoticeOpen = true;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddSourceFolders()
    {
        AddSources(_dialogs.PickFolders("Quellordner auswählen", null, multiselect: true));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddSourceFiles()
    {
        AddSources(_dialogs.PickFiles("Quelldateien auswählen", null));
    }

    /// <summary>Auch für Drag &amp; Drop aus dem Explorer.</summary>
    public void AddSources(IEnumerable<string> paths)
    {
        foreach (var raw in paths)
        {
            if (!PathHelper.TryNormalize(raw, out var path))
            {
                ShowNotice($"Ungültiger Pfad: {raw}");
                continue;
            }
            if (Sources.Any(s => string.Equals(s, path, PathHelper.Comparison)))
            {
                continue;
            }
            var container = Sources.FirstOrDefault(s => PathHelper.TryNormalize(s, out var n) && PathHelper.IsSameOrChildOf(path, n));
            if (container is not null)
            {
                ShowNotice($"{path} liegt bereits in der Quelle {container} und wird ohnehin gesichert.");
                continue;
            }
            _settings.RemovedSources.RemoveAll(s => string.Equals(s, path, PathHelper.Comparison));
            Sources.Add(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSource))]
    private void RemoveSource()
    {
        if (SelectedSource is { } selected)
        {
            var index = Sources.IndexOf(selected);
            _settings.RemovedSources.Add(selected);
            Sources.Remove(selected);
            ShowNotice($"Beim nächsten Backup wandert die Sicherung von {selected} in den Papierkorb am Ziel.");
            SelectedSource = Sources.Count == 0 ? null : Sources[Math.Min(index, Sources.Count - 1)];
        }
    }

    private bool CanRemoveSource() => IsIdle && SelectedSource is not null;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddExclusionFolders()
    {
        AddExclusions(_dialogs.PickFolders("Auszuschließende Ordner auswählen", SelectedSource ?? Sources.FirstOrDefault(), multiselect: true));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddExclusionFiles()
    {
        AddExclusions(_dialogs.PickFiles("Auszuschließende Dateien auswählen", SelectedSource ?? Sources.FirstOrDefault()));
    }

    public void AddExclusions(IEnumerable<string> paths)
    {
        foreach (var raw in paths)
        {
            if (!PathHelper.TryNormalize(raw, out var path))
            {
                ShowNotice($"Ungültiger Pfad: {raw}");
                continue;
            }
            if (Exclusions.Any(x => string.Equals(x, path, PathHelper.Comparison)))
            {
                continue;
            }
            var insideSource = Sources.Any(s => PathHelper.TryNormalize(s, out var n)
                && PathHelper.IsSameOrChildOf(path, n)
                && !string.Equals(path, n, PathHelper.Comparison));
            if (!insideSource)
            {
                ShowNotice($"Ausnahmen müssen innerhalb einer Quelle liegen: {path}");
                continue;
            }
            Exclusions.Add(path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveExclusion))]
    private void RemoveExclusion()
    {
        if (SelectedExclusion is { } selected)
        {
            var index = Exclusions.IndexOf(selected);
            Exclusions.Remove(selected);
            SelectedExclusion = Exclusions.Count == 0 ? null : Exclusions[Math.Min(index, Exclusions.Count - 1)];
        }
    }

    private bool CanRemoveExclusion() => IsIdle && SelectedExclusion is not null;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void BrowseTarget()
    {
        var picked = _dialogs.PickFolders("Ziel auswählen (Netzlaufwerk, NAS-Freigabe oder Laufwerk)", TargetPath, multiselect: false);
        if (picked.Count > 0)
        {
            TargetPath = picked[0];
        }
    }

    private void SaveSettings()
    {
        if (!_initialized)
        {
            return;
        }
        _settings.Sources = [.. Sources];
        _settings.Exclusions = [.. Exclusions];
        _settings.TargetPath = TargetPath;
        _settings.Incremental = Incremental;
        _settings.Theme = IsDarkTheme ? AppTheme.Dark : AppTheme.Light;
        _settings.MinimizeToTray = MinimizeToTray;
        _settings.AutostartEnabled = AutostartEnabled;
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice($"Einstellungen konnten nicht gespeichert werden: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ Lauf

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(
        nameof(StartCommand), nameof(CancelCommand),
        nameof(AddSourceFoldersCommand), nameof(AddSourceFilesCommand), nameof(RemoveSourceCommand),
        nameof(AddExclusionFoldersCommand), nameof(AddExclusionFilesCommand), nameof(RemoveExclusionCommand),
        nameof(BrowseTargetCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool isRunning;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool cancelRequested;

    public bool IsIdle => !IsRunning;

    public LogCollection Log { get; } = new(maxEntries: 5000, trimBlock: 1000);

    [ObservableProperty]
    private bool autoScroll = true;

    private bool CanStart() => !IsRunning && !IsUpdating && Sources.Count > 0 && !string.IsNullOrWhiteSpace(TargetPath);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        CancelShutdown();
        SaveSettings();
        ResetForRun();

        _cts = new CancellationTokenSource();
        _observer = new QueueObserver();
        IsRunning = true;
        _uiTimer.Start();

        BackupResult result;
        try
        {
            var options = BackupOptions.FromSettings(_settings);
            options = options with { Sources = SourcesWithExtras() };
            result = await _engine.RunAsync(options, _observer, _cts.Token);
        }
        finally
        {
            _uiTimer.Stop();
            PumpEngineEvents(drainAll: true);
            ClearUndeterminedStats(); // nach dem Lauf wird nichts mehr ermittelt
            _observer = null;
            _cts.Dispose();
            _cts = null;
            CancelRequested = false;
            IsRunning = false;
        }

        if (result.HandledRemovedSources.Count > 0)
        {
            _settings.RemovedSources.RemoveAll(result.HandledRemovedSources.Contains);
            SaveSettings();
        }

        if (result.Status is BackupStatus.Success or BackupStatus.CompletedWithErrors)
        {
            _settings.LastBackupUtc = DateTimeOffset.UtcNow;
            _settings.ReminderSnoozedUntilUtc = null;
            SaveSettings();
            UpdateLastBackupText();
        }

        _neededBytes = null;
        _ = RefreshTargetSpaceAsync();
        ShowSummary(result);
        RunFinished?.Invoke(this, result);

        if (ShouldShutdown(result.Status))
        {
            _ = CountdownAndShutdownAsync();
        }
    }

    private bool CanCancel() => IsRunning && !CancelRequested;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    public void Cancel()
    {
        CancelRequested = true;
        PhaseText = "Wird abgebrochen … (aktuelle Datei wird sauber beendet)";
        _cts?.Cancel();
    }

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    private static string CreateLogsDirectory()
    {
        Directory.CreateDirectory(BackupTool.Core.AppPaths.LogsDirectory);
        return BackupTool.Core.AppPaths.LogsDirectory;
    }

    private bool CanExportLog() => Log.Count > 0;

    /// <summary>Speichert das angezeigte Protokoll als Textdatei (Vorschlag: Ordner „Protokolle“).</summary>
    [RelayCommand(CanExecute = nameof(CanExportLog))]
    private void ExportLog()
    {
        // Kopie ziehen: während der Dialog offen ist, kann ein laufendes Backup weiter protokollieren.
        var entries = Log.ToList();
        var path = _dialogs.PickSaveTextFile(
            "Protokoll exportieren", CreateLogsDirectory(), $"Protokoll_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
        if (path is null)
        {
            return;
        }

        try
        {
            File.WriteAllLines(path, entries.Select(DisplayText.LogLine), Encoding.UTF8);
            ShowNotice($"Protokoll gespeichert: {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice($"Protokoll konnte nicht gespeichert werden: {ex.Message}");
        }
    }

    private void ResetForRun()
    {
        Log.Clear();
        Failures.Clear();
        SummaryOpen = false;
        SummaryDetailsVisible = false;
        TrashFolder = null;
        ProgressPercent = 0;
        IsProgressIndeterminate = true;
        PhaseText = DisplayText.Phase(BackupPhase.Preparing);
        FilesText = DisplayText.Determining;
        BytesText = DisplayText.Determining;
        SpeedText = DisplayText.Determining;
        EtaText = DisplayText.Determining;
        CurrentItem = "";
        ProgressVisible = true;
    }

    private void PumpEngineEvents(bool drainAll = false)
    {
        var observer = _observer;
        if (observer is null)
        {
            return;
        }

        var batch = observer.DrainLogs(drainAll ? int.MaxValue : 2000);
        if (batch.Count > 0)
        {
            Log.AddRange(batch);
            LogAppended?.Invoke(this, EventArgs.Empty);
        }

        if (observer.LatestProgress is { } snapshot)
        {
            UpdateProgress(snapshot);
        }
    }

    // ------------------------------------------------------------------ Fortschritt

    [ObservableProperty]
    private bool progressVisible;

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    private bool isProgressIndeterminate;

    [ObservableProperty]
    private string phaseText = "Bereit";

    [ObservableProperty]
    private string filesText = "–";

    [ObservableProperty]
    private string bytesText = "–";

    [ObservableProperty]
    private string speedText = "–";

    [ObservableProperty]
    private string etaText = "–";

    [ObservableProperty]
    private string currentItem = "";

    private void ClearUndeterminedStats()
    {
        if (FilesText == DisplayText.Determining) FilesText = "–";
        if (BytesText == DisplayText.Determining) BytesText = "–";
        if (SpeedText == DisplayText.Determining) SpeedText = "–";
        if (EtaText == DisplayText.Determining) EtaText = "–";
    }

    private void UpdateProgress(ProgressSnapshot s)
    {
        if (!CancelRequested)
        {
            PhaseText = s.Phase == BackupPhase.Scanning && s.FilesScanned > 0
                ? $"Analysiere Quellen und Ziel … ({s.FilesScanned:N0} Dateien gefunden)"
                : DisplayText.Phase(s.Phase);
        }

        var copying = s.Phase is BackupPhase.Copying or BackupPhase.Finished;
        IsProgressIndeterminate = !copying;
        ProgressPercent = copying ? s.Fraction * 100 : 0;

        if (copying || s.Phase == BackupPhase.Cleaning)
        {
            FilesText = $"{s.FilesDone:N0} / {s.FilesTotal:N0}";
            BytesText = $"{ByteFormatter.Format(Math.Min(s.BytesDone, s.BytesTotal))} / {ByteFormatter.Format(s.BytesTotal)}";
        }

        if (s.Phase == BackupPhase.Copying)
        {
            SpeedText = s.BytesPerSecond > 0 ? $"{ByteFormatter.Format((long)s.BytesPerSecond)}/s" : DisplayText.Determining;
            EtaText = s.FilesDone >= s.FilesTotal ? "–" : DisplayText.Eta(s.Eta);
        }
        else if (s.Phase == BackupPhase.Finished)
        {
            SpeedText = "–";
            EtaText = "–";
        }

        CurrentItem = s.CurrentItem ?? "";
    }

    // ------------------------------------------------------------------ Zusammenfassung

    [ObservableProperty]
    private bool summaryOpen;

    [ObservableProperty]
    private string summaryTitle = "";

    [ObservableProperty]
    private string summaryMessage = "";

    [ObservableProperty]
    private InfoBarSeverity summarySeverity;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenTrashCommand))]
    private string? trashFolder;

    public ObservableCollection<FailureRow> Failures { get; } = [];

    /// <summary>Karte mit Fehlerliste / Papierkorb-Button nur zeigen, wenn es etwas zu zeigen gibt.</summary>
    [ObservableProperty]
    private bool summaryDetailsVisible;

    private void ShowSummary(BackupResult r)
    {
        foreach (var failure in r.Failures)
        {
            Failures.Add(new FailureRow(DisplayText.FailureKind(failure.Kind), failure.Path, failure.Message));
        }
        TrashFolder = r.TrashFolder;
        SummaryDetailsVisible = Failures.Count > 0 || TrashFolder is not null;

        var stats = $"{r.CopiedFiles:N0} Datei(en) kopiert ({ByteFormatter.Format(r.CopiedBytes)}), " +
                    $"{r.UnchangedFiles:N0} unverändert, {r.TrashedFiles:N0} in den Papierkorb verschoben. " +
                    $"Dauer {DisplayText.Duration(r.Duration)}.";
        if (r.VanishedFiles > 0)
        {
            stats += $" {r.VanishedFiles:N0} Datei(en) waren beim Kopieren nicht mehr vorhanden.";
        }

        (SummarySeverity, SummaryTitle, SummaryMessage) = r.Status switch
        {
            BackupStatus.Success => (InfoBarSeverity.Success, "Backup erfolgreich", stats),
            BackupStatus.CompletedWithErrors => (InfoBarSeverity.Warning, "Backup mit Problemen abgeschlossen",
                $"{r.Failures.Count:N0} Element(e) konnten nicht gesichert werden (siehe Liste). {stats}"),
            BackupStatus.Cancelled => (InfoBarSeverity.Informational, "Backup abgebrochen",
                $"{r.CopiedFiles:N0} Datei(en) wurden vollständig kopiert. Es sind keine halbfertigen Dateien am Ziel."),
            _ => (InfoBarSeverity.Error, "Backup fehlgeschlagen", r.FatalError ?? "Unbekannter Fehler."),
        };
        SummaryOpen = true;

        PhaseText = r.Status switch
        {
            BackupStatus.Success => "Fertig",
            BackupStatus.CompletedWithErrors => "Fertig (mit Problemen)",
            BackupStatus.Cancelled => "Abgebrochen",
            _ => "Fehlgeschlagen",
        };
        IsProgressIndeterminate = false;
        if (r.Status == BackupStatus.Failed && r.CopiedFiles == 0)
        {
            ProgressPercent = 0;
        }
        CurrentItem = "";
    }

    private bool CanOpenTrash() => TrashFolder is not null;

    [RelayCommand(CanExecute = nameof(CanOpenTrash))]
    private void OpenTrash()
    {
        if (TrashFolder is { } folder && Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
    }

    public AppSettings GetSettingsSnapshot() => new AppSettings
    {
        SchemaVersion = _settings.SchemaVersion,
        Sources = SourcesWithExtras(),
        Exclusions = [.. Exclusions],
        TargetPath = TargetPath,
        Incremental = Incremental,
        Theme = IsDarkTheme ? AppTheme.Dark : AppTheme.Light,
        MinimizeToTray = MinimizeToTray,
        AutostartEnabled = AutostartEnabled,
        LastBackupUtc = _settings.LastBackupUtc,
        ReminderSnoozedUntilUtc = _settings.ReminderSnoozedUntilUtc,
        ReminderDays = _settings.ReminderDays,
        BackgroundScanIntervalMinutes = _settings.BackgroundScanIntervalMinutes,
    }.Normalize();

    public void SnoozeReminder()
    {
        _settings.ReminderSnoozedUntilUtc = DateTimeOffset.UtcNow.AddHours(24);
        SaveSettings();
    }

    public void TryStartFromReminder()
    {
        if (StartCommand.CanExecute(null))
        {
            StartCommand.Execute(null);
        }
    }

    public void ShowScanStarted()
    {
        BackgroundStatusText = "Änderungen werden ermittelt …";
        _neededScanning = true;
        _ = RefreshTargetSpaceAsync();
    }

    /// <summary>Liste unter der Anzeige "neue/geänderte Dateien".</summary>
    [ObservableProperty]
    private IReadOnlyList<PendingFolderRow> pendingFolders = [];

    [ObservableProperty]
    private bool pendingOpen;

    public void UpdateBackgroundStatus(BackgroundScanResult? scan)
    {
        PendingFolders = [.. (scan?.Folders ?? []).Select(f => new PendingFolderRow(
            f.Path,
            BackupTool.Core.Paths.PathShortener.Middle(f.Path, 48),
            string.Join(" · ", new[] { (f.NewFiles, "neu"), (f.ChangedFiles, "geändert") }
                .Where(s => s.Item1 > 0).Select(s => $"{s.Item1:N0} {s.Item2}")),
            ByteFormatter.Format(f.Bytes)))];
        if (PendingFolders.Count == 0)
        {
            PendingOpen = false;
        }

        _neededScanning = false;
        TargetReachable = scan?.TargetReachable;
        _neededBytes = scan is { TargetReachable: true } ? scan.PendingBytes : null;
        _ = RefreshTargetSpaceAsync();
        if (scan is null)
        {
            BackgroundStatusText = "Keine Quelle oder kein Ziel eingestellt";
            PendingText = "";
            return;
        }

        BackgroundStatusText = scan.TargetReachable ? "Ziel erreichbar" : "Ziel nicht erreichbar";
        PendingText = !scan.TargetReachable
            ? ""
            : scan.PendingFiles == 0
                ? "Alles aktuell"
                : $"{scan.PendingFiles:N0} neue/geänderte Datei(en) · {ByteFormatter.Format(scan.PendingBytes)}";
    }

    public string FormatTrayTooltip(BackgroundScanResult? scan)
    {
        var targetLine = scan is null
            ? "Ziel: nicht geprüft"
            : scan.TargetReachable
                ? $"Ziel OK • {scan.PendingFiles:N0} Änderungen ({ByteFormatter.Format(scan.PendingBytes)})"
                : "Ziel nicht erreichbar";
        return $"BackupTool\n{targetLine}\n{LastBackupText}";
    }

    private void UpdateLastBackupText()
    {
        LastBackupText = _settings.LastBackupUtc is { } utc
            ? $"Letztes Backup: {utc.ToLocalTime():dd.MM.yyyy HH:mm}"
            : "Noch kein Backup";
    }

    public void Dispose()
    {
        _uiTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
    }
}

public sealed record PendingFolderRow(string Path, string ShortPath, string Status, string Size);
