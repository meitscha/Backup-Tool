using BackupTool.Core;
using BackupTool.Core.Backup;
using BackupTool.Core.Monitoring;
using BackupTool.Core.Settings;

namespace BackupTool.App.Services;

/// <summary>
/// Führt beim Start und danach regelmäßig Hintergrund-Checks durch:
/// Ziel-Erreichbarkeit, anstehende Änderungen und die 5-Tage-Backup-Erinnerung.
/// </summary>
public sealed class BackgroundMonitorController : IDisposable
{
    /// <summary>Ist das Ziel beim Start noch nicht erreichbar: so bald wird erneut geprüft.</summary>
    public static readonly TimeSpan StartupRetry = TimeSpan.FromMinutes(5);

    private readonly Func<AppSettings> _getSettings;
    private readonly Func<bool> _isBackupRunning;
    private readonly Action<BackgroundScanResult?> _onScanCompleted;
    private readonly Action<int, BackgroundScanResult?> _onReminderDue;
    private readonly CancellationTokenSource _cts = new();

    private Task? _loopTask;
    private bool _reminderShownThisSession;

    public BackgroundMonitorController(
        Func<AppSettings> getSettings,
        Func<bool> isBackupRunning,
        Action<BackgroundScanResult?> onScanCompleted,
        Action<int, BackgroundScanResult?> onReminderDue)
    {
        _getSettings = getSettings;
        _isBackupRunning = isBackupRunning;
        _onScanCompleted = onScanCompleted;
        _onReminderDue = onReminderDue;
    }

    /// <summary>Wird gemeldet, sobald das Ziel geprüft wird (vom Hintergrund-Thread).</summary>
    public Action? ScanStarted { get; init; }

    public void Start()
    {
        if (_loopTask is not null)
        {
            return;
        }
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token), CancellationToken.None);
    }

    public void ResetSessionReminder() => _reminderShownThisSession = false;

    private async Task RunLoopAsync(CancellationToken ct)
    {
        try
        {
            // Gleich beim Start prüfen. Direkt nach dem Windows-Start sind Netzwerk/NAS
            // oft noch nicht bereit: dann nach kurzer Zeit erneut, erst dann ggf. erinnern.
            var first = await CheckOnceAsync(remindOnlyIfReachable: true, ct).ConfigureAwait(false);
            var wait = first is { TargetReachable: false }
                ? StartupRetry
                : TimeSpan.FromMinutes(Math.Max(5, _getSettings().BackgroundScanIntervalMinutes));
            await Task.Delay(wait, ct).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                await CheckOnceAsync(ct: ct).ConfigureAwait(false);

                var intervalMinutes = Math.Max(5, _getSettings().BackgroundScanIntervalMinutes);
                await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task<BackgroundScanResult?> CheckOnceAsync(bool remindOnlyIfReachable = false, CancellationToken ct = default)
    {
        var settings = _getSettings();
        if (_isBackupRunning())
        {
            return null;
        }

        BackgroundScanResult? scanResult = null;
        if (settings.Sources.Count > 0 && !string.IsNullOrWhiteSpace(settings.TargetPath))
        {
            ScanStarted?.Invoke();
            try
            {
                scanResult = await PendingChangesScanner.ScanAsync(
                    BackupOptions.FromSettings(settings),
                    TimeSpan.FromSeconds(10),
                    ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch
            {
                scanResult = new BackgroundScanResult(false, "Hintergrundprüfung fehlgeschlagen.", 0, 0, 0);
            }
        }

        _onScanCompleted(scanResult);

        var now = DateTimeOffset.UtcNow;
        if (!_reminderShownThisSession
            && !(remindOnlyIfReachable && scanResult is { TargetReachable: false })
            && BackupReminderPolicy.ShouldRemind(now, settings.LastBackupUtc, settings.ReminderSnoozedUntilUtc, settings.ReminderDays)
            && settings.LastBackupUtc is { } lastBackup)
        {
            _reminderShownThisSession = true;
            var days = BackupReminderPolicy.DaysSinceLastBackup(now, lastBackup);
            _onReminderDue(days, scanResult);
        }

        return scanResult;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
