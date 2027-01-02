using BackupTool.Core.Backup;
using BackupTool.Core.Monitoring;
using BackupTool.Core.Settings;
using Xunit;

namespace BackupTool.Core.Tests;

public sealed class BackgroundMonitorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"BackupToolMonitorTest_{Guid.NewGuid():N}");

    public BackgroundMonitorTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void ReminderPolicy_ReturnsFalse_WhenNoBackupRecordedYet()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        Assert.False(BackupReminderPolicy.ShouldRemind(now, null, null, 5));
    }

    [Fact]
    public void ReminderPolicy_ReturnsTrue_WhenLastBackupIsFiveOrMoreDaysOld()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var fiveDaysAgo = now.AddDays(-5);
        var fourDaysAgo = now.AddDays(-4).AddHours(-23);

        Assert.True(BackupReminderPolicy.ShouldRemind(now, fiveDaysAgo, null, 5));
        Assert.False(BackupReminderPolicy.ShouldRemind(now, fourDaysAgo, null, 5));
    }

    [Fact]
    public void ReminderPolicy_RespectsSnooze()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var sixDaysAgo = now.AddDays(-6);
        var snoozedUntil = now.AddHours(6);

        Assert.False(BackupReminderPolicy.ShouldRemind(now, sixDaysAgo, snoozedUntil, 5));
        Assert.True(BackupReminderPolicy.ShouldRemind(now.AddHours(7), sixDaysAgo, snoozedUntil, 5));
    }

    [Fact]
    public void SettingsNormalize_ResetsInvalidIntervals()
    {
        var settings = new AppSettings
        {
            ReminderDays = 0,
            BackgroundScanIntervalMinutes = 1,
        }.Normalize();

        Assert.Equal(5, settings.ReminderDays);
        Assert.Equal(60, settings.BackgroundScanIntervalMinutes);
    }

    [Fact]
    public async Task OwnLogs_AreNeverBackedUp_AndSettingsAreBackedUpButNotPending()
    {
        var source = Path.Combine(_tempRoot, "User");
        var home = Path.Combine(source, "AppData", "BackupTool");
        var target = Path.Combine(_tempRoot, "Dst");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(source, "a.txt"), "12345");
        var settingsFile = Path.Combine(home, "settings.json");
        File.WriteAllText(settingsFile, "{}");
        var logFile = Path.Combine(home, "Protokolle", "Protokoll.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
        File.WriteAllText(logFile, "Log");
        var options = new BackupOptions([source], [], target, true);

        var before = Environment.GetEnvironmentVariable(AppPaths.HomeVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.HomeVariable, home);
            Assert.Equal(1, (await PendingChangesScanner.ScanAsync(options)).PendingFiles);

            var result = await new BackupEngine().RunAsync(options, null, CancellationToken.None);
            Assert.Equal(BackupStatus.Success, result.Status);
            Assert.True(File.Exists(BackupTool.Core.Paths.PathMapper.MapToTarget(settingsFile, target)));
            Assert.False(File.Exists(BackupTool.Core.Paths.PathMapper.MapToTarget(logFile, target)));

            File.WriteAllText(settingsFile, "{ \"neu\": 1 }");
            Assert.Equal(0, (await PendingChangesScanner.ScanAsync(options)).PendingFiles);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.HomeVariable, before);
        }
    }

    [Fact]
    public async Task PendingChangesScanner_GroupsChangesByFolder()
    {
        var source = Path.Combine(_tempRoot, "Src");
        var target = Path.Combine(_tempRoot, "Dst");
        Directory.CreateDirectory(Path.Combine(source, "Sub"));
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(source, "a.txt"), "12345");
        File.WriteAllText(Path.Combine(source, "Sub", "b.txt"), "12");
        var mapped = BackupTool.Core.Paths.PathMapper.MapToTarget(source, target);
        Directory.CreateDirectory(Path.Combine(mapped, "Sub"));
        File.WriteAllText(Path.Combine(mapped, "Sub", "b.txt"), "anderer Inhalt");

        var result = await PendingChangesScanner.ScanAsync(new BackupOptions([source], [], target, true));

        Assert.Equal(
            [new PendingFolder(source, 1, 0, 5), new PendingFolder(Path.Combine(source, "Sub"), 0, 1, 2)],
            result.Folders);
    }

    [Fact]
    public async Task PendingChangesScanner_ReportsReachableAndCountsNewFiles()
    {
        var sourceDir = Path.Combine(_tempRoot, "Source");
        var targetDir = Path.Combine(_tempRoot, "Target");
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(targetDir);

        await File.WriteAllTextAsync(Path.Combine(sourceDir, "a.txt"), "hello");
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "b.txt"), "world!");

        var options = new BackupOptions([sourceDir], [], targetDir, Incremental: true);

        var result = await PendingChangesScanner.ScanAsync(options);

        Assert.True(result.TargetReachable);
        Assert.Null(result.TargetError);
        Assert.Equal(2, result.PendingFiles);
        Assert.Equal(11, result.PendingBytes);
    }

    [Fact]
    public async Task PendingChangesScanner_ReportsUnreachableTarget()
    {
        var sourceDir = Path.Combine(_tempRoot, "Source");
        Directory.CreateDirectory(sourceDir);

        var options = new BackupOptions([sourceDir], [], @"Q:\DoesNotExist\Backup", Incremental: true);

        var result = await PendingChangesScanner.ScanAsync(options);

        Assert.False(result.TargetReachable);
        Assert.NotNull(result.TargetError);
    }
}
