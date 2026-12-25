using BackupTool.Core.Backup;
using BackupTool.Core.Tests.TestSupport;

namespace BackupTool.Core.Tests.Backup;

public sealed class BackupEngineTests : IDisposable
{
    private static readonly DateTime BaseTime = new(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);
    private readonly BackupTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private BackupOptions WithRemoved(string[] sources, params string[] removed) =>
        new(sources, [], _env.Target, true) { RemovedSources = removed };

    [Fact]
    public async Task RemovedSource_IsMovedToRecycleBin()
    {
        _env.WriteSource(@"behalten\a.txt", "A", BaseTime);
        _env.WriteSource(@"weg\sub\b.txt", "B", BaseTime);
        var keep = _env.SourcePath("behalten");
        var gone = _env.SourcePath("weg");
        await BackupTestEnvironment.RunAsync(WithRemoved([keep, gone]));

        var result = await BackupTestEnvironment.RunAsync(WithRemoved([keep], gone));

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.False(Directory.Exists(_env.Mapped(gone)));
        Assert.True(File.Exists(_env.MappedRel(@"behalten\a.txt")));
        Assert.Contains(_env.TrashFiles(), f => Path.GetFileName(f) == "b.txt");
        Assert.Equal([gone], result.HandledRemovedSources);
    }

    [Fact]
    public async Task RemovedSource_InsideAnotherSource_Stays()
    {
        _env.WriteSource(@"sub\b.txt", "B", BaseTime);
        await BackupTestEnvironment.RunAsync(_env.Options());

        var result = await BackupTestEnvironment.RunAsync(WithRemoved([_env.Source], _env.SourcePath("sub")));

        Assert.True(File.Exists(_env.MappedRel(@"sub\b.txt")));
        Assert.Empty(_env.TrashFiles());
        Assert.Single(result.HandledRemovedSources);
    }

    [Fact]
    public async Task RemovedSource_ContainingCurrentSource_KeepsThatPart()
    {
        _env.WriteSource(@"alt\neu\bleibt.txt", "B", BaseTime);
        _env.WriteSource(@"alt\weg.txt", "W", BaseTime);
        var parent = _env.SourcePath("alt");
        var child = _env.SourcePath(@"alt\neu");
        await BackupTestEnvironment.RunAsync(WithRemoved([parent]));

        var result = await BackupTestEnvironment.RunAsync(WithRemoved([child], parent));

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.True(File.Exists(_env.MappedRel(@"alt\neu\bleibt.txt")));
        Assert.False(File.Exists(_env.MappedRel(@"alt\weg.txt")));
        Assert.Contains(_env.TrashFiles(), f => Path.GetFileName(f) == "weg.txt");
    }

    [Fact]
    public async Task RemovedSource_SingleFile_IsMovedToRecycleBin()
    {
        var keep = _env.WriteSource(@"x\a.txt", "A", BaseTime);
        var gone = _env.WriteSource(@"y\b.txt", "B", BaseTime);
        await BackupTestEnvironment.RunAsync(WithRemoved([keep, gone]));

        await BackupTestEnvironment.RunAsync(WithRemoved([keep], gone));

        Assert.False(File.Exists(_env.Mapped(gone)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(_env.Mapped(gone))));
        Assert.Contains(_env.TrashFiles(), f => Path.GetFileName(f) == "b.txt");
    }

    [Fact]
    public async Task FirstRun_CopiesEverything_MirroringFullSourcePath()
    {
        _env.WriteSource("a.txt", "A", BaseTime);
        _env.WriteSource(@"sub\deeper\b.txt", "BB", BaseTime);
        Directory.CreateDirectory(_env.SourcePath("leer"));

        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal(2, result.CopiedFiles);
        Assert.Equal(3, result.CopiedBytes);
        Assert.Equal("A", File.ReadAllText(_env.MappedRel("a.txt")));
        Assert.Equal("BB", File.ReadAllText(_env.MappedRel(@"sub\deeper\b.txt")));
        Assert.True(Directory.Exists(_env.MappedRel("leer")), "Leere Ordner gehören zur 1:1-Kopie.");
        Assert.Equal(BaseTime, File.GetLastWriteTimeUtc(_env.MappedRel("a.txt")));

        // <Ziel>\C\Users\...\src\a.txt
        var drive = char.ToUpperInvariant(_env.Source[0]).ToString();
        Assert.StartsWith(Path.Combine(_env.Target, drive) + @"\", _env.MappedRel("a.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_env.TempFilesInTarget());
    }

    [Fact]
    public async Task SecondRun_Incremental_CopiesNothing()
    {
        _env.WriteSource("a.txt", "A", BaseTime);
        _env.WriteSource(@"sub\b.txt", "B", BaseTime);
        await BackupTestEnvironment.RunAsync(_env.Options());

        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal(0, result.CopiedFiles);
        Assert.Equal(2, result.UnchangedFiles);
    }

    [Fact]
    public async Task ChangedFile_IsOverwritten()
    {
        var path = _env.WriteSource("a.txt", "alt", BaseTime);
        _env.WriteSource("b.txt", "bleibt", BaseTime);
        await BackupTestEnvironment.RunAsync(_env.Options());

        File.WriteAllText(path, "neuer Inhalt");
        File.SetLastWriteTimeUtc(path, BaseTime.AddMinutes(5));
        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(1, result.CopiedFiles);
        Assert.Equal(1, result.UnchangedFiles);
        Assert.Equal("neuer Inhalt", File.ReadAllText(_env.MappedRel("a.txt")));
        Assert.Empty(_env.TrashFiles());
    }

    [Fact]
    public async Task FullMode_CopiesEverythingAgain()
    {
        _env.WriteSource("a.txt", "A", BaseTime);
        _env.WriteSource("b.txt", "B", BaseTime);
        await BackupTestEnvironment.RunAsync(_env.Options());

        var result = await BackupTestEnvironment.RunAsync(_env.Options(incremental: false));

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal(2, result.CopiedFiles);
        Assert.Equal(0, result.UnchangedFiles);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-2, 0)]
    [InlineData(5, 1)]
    [InlineData(-3600, 1)]
    public async Task TimestampTolerance(int offsetSeconds, int expectedCopies)
    {
        _env.WriteSource("a.txt", "A", BaseTime);
        await BackupTestEnvironment.RunAsync(_env.Options());
        File.SetLastWriteTimeUtc(_env.MappedRel("a.txt"), BaseTime.AddSeconds(offsetSeconds));

        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(expectedCopies, result.CopiedFiles);
    }

    [Fact]
    public async Task DeletedFiles_GoFlatIntoDatedTrash_WithNumbering_AndEmptyFoldersRemoved()
    {
        _env.WriteSource(@"a\bericht.txt", "von a");
        _env.WriteSource(@"b\bericht.txt", "von b");
        _env.WriteSource(@"weg\tief\x.dat", "x");
        _env.WriteSource("bleibt.txt", "ok");
        await BackupTestEnvironment.RunAsync(_env.Options());

        File.Delete(_env.SourcePath(@"a\bericht.txt"));
        File.Delete(_env.SourcePath(@"b\bericht.txt"));
        Directory.Delete(_env.SourcePath("weg"), recursive: true);
        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal(3, result.TrashedFiles);
        Assert.NotNull(result.TrashFolder);

        // Ein Datumsordner YYYY-MM-DD_HHMM, darin flach alle Dateien.
        var dated = Assert.Single(Directory.GetDirectories(_env.TrashRoot));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}_\d{4}$", Path.GetFileName(dated));
        Assert.Empty(Directory.GetDirectories(dated));
        var names = Directory.GetFiles(dated).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["bericht.txt", "bericht_1.txt", "x.dat"], names);
        var contents = Directory.GetFiles(dated, "bericht*").Select(File.ReadAllText).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["von a", "von b"], contents);

        Assert.False(Directory.Exists(_env.MappedRel("weg")), "Leerer Ordner ohne Quelle wird entfernt.");
        Assert.True(Directory.Exists(_env.MappedRel("a")), "Ordner existiert in der Quelle noch.");
        Assert.True(File.Exists(_env.MappedRel("bleibt.txt")));
    }

    [Fact]
    public async Task Exclusions_AreNotCopied()
    {
        _env.WriteSource("normal.txt", "1");
        _env.WriteSource(@"GroßerOrdner\riesig.bin", "2");
        _env.WriteSource("geheim.txt", "3");

        var result = await BackupTestEnvironment.RunAsync(
            _env.Options(true, _env.SourcePath("GroßerOrdner"), _env.SourcePath("geheim.txt")));

        Assert.Equal(1, result.CopiedFiles);
        Assert.True(File.Exists(_env.MappedRel("normal.txt")));
        Assert.False(Directory.Exists(_env.MappedRel("GroßerOrdner")));
        Assert.False(File.Exists(_env.MappedRel("geheim.txt")));
    }

    [Fact]
    public async Task ExcludedLater_StaysOnTarget_AndIsNotTrashed()
    {
        _env.WriteSource(@"GroßerOrdner\riesig.bin", "alt");
        _env.WriteSource("normal.txt", "1");
        await BackupTestEnvironment.RunAsync(_env.Options());

        var result = await BackupTestEnvironment.RunAsync(_env.Options(true, _env.SourcePath("GroßerOrdner")));

        Assert.Equal(0, result.TrashedFiles);
        Assert.Empty(_env.TrashFiles());
        Assert.True(File.Exists(_env.MappedRel(@"GroßerOrdner\riesig.bin")));
    }

    [Fact]
    public async Task LockedFile_IsSkipped_OthersCopied_AndReported()
    {
        var locked = _env.WriteSource("offen.pst", "gesperrt");
        _env.WriteSource("frei.txt", "frei");

        BackupResult result;
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = await BackupTestEnvironment.RunAsync(_env.Options());
        }

        Assert.Equal(BackupStatus.CompletedWithErrors, result.Status);
        Assert.Equal(1, result.CopiedFiles);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(FailureKind.Locked, failure.Kind);
        Assert.Equal(locked, failure.Path, ignoreCase: true);
        Assert.False(File.Exists(_env.MappedRel("offen.pst")));
        Assert.Empty(_env.TempFilesInTarget());
    }

    [Fact]
    public async Task Cancel_StopsCleanly_WithoutPartialFiles()
    {
        for (var i = 0; i < 300; i++)
        {
            _env.WriteSource($@"viele\datei_{i:000}.txt", new string('x', 2000 + i));
        }

        using var cts = new CancellationTokenSource();
        var observer = new CollectingObserver
        {
            OnLogHook = entry =>
            {
                if (entry.Kind == LogKind.Copied)
                {
                    cts.Cancel();
                }
            },
        };

        var result = await BackupTestEnvironment.RunAsync(_env.Options(), observer, parallel: 2, cancellationToken: cts.Token);

        Assert.Equal(BackupStatus.Cancelled, result.Status);
        Assert.InRange(result.CopiedFiles, 1, 299);
        Assert.Empty(_env.TempFilesInTarget());

        // Alles, was am Ziel liegt, ist vollständig.
        var copied = Directory.GetFiles(_env.MappedRel("viele"));
        Assert.Equal(result.CopiedFiles, copied.Length);
        foreach (var file in copied)
        {
            Assert.Equal(File.ReadAllText(_env.SourcePath(Path.Combine("viele", Path.GetFileName(file)))), File.ReadAllText(file));
        }

        // Ein weiterer Lauf macht den Rest.
        var next = await BackupTestEnvironment.RunAsync(_env.Options());
        Assert.Equal(BackupStatus.Success, next.Status);
        Assert.Equal(300 - result.CopiedFiles, next.CopiedFiles);
    }

    [Fact]
    public async Task StaleTempFiles_FromAbortedRun_AreRemoved()
    {
        _env.WriteSource("a.txt", "A");
        await BackupTestEnvironment.RunAsync(_env.Options());
        var stale = _env.MappedRel("halb.bin.~bktmp");
        File.WriteAllText(stale, "halb");

        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.False(File.Exists(stale));
        Assert.Empty(_env.TrashFiles());
    }

    [Fact]
    public async Task UnreachableSource_NothingIsDeletedForIt()
    {
        var missing = Path.Combine(_env.Root, "USB-Stick");
        var existingBackup = Path.Combine(_env.Mapped(missing), "wichtig.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(existingBackup)!);
        File.WriteAllText(existingBackup, "darf nicht weg");
        _env.WriteSource("a.txt", "A");

        var result = await BackupTestEnvironment.RunAsync(new BackupOptions([_env.Source, missing], [], _env.Target, true));

        Assert.Equal(BackupStatus.CompletedWithErrors, result.Status);
        Assert.Equal(1, result.CopiedFiles);
        Assert.Contains(result.Failures, f => f.Kind == FailureKind.SourceUnavailable);
        Assert.True(File.Exists(existingBackup));
        Assert.Empty(_env.TrashFiles());
    }

    [Fact]
    public async Task UnreachableTarget_Fails_WithoutDoingAnything()
    {
        _env.WriteSource("a.txt", "A");
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = Enumerable.Range('D', 23).Select(c => (char)c).Reverse().First(c => !used.Contains(c));

        var result = await BackupTestEnvironment.RunAsync(new BackupOptions([_env.Source], [], $@"{free}:\Backup", true));

        Assert.Equal(BackupStatus.Failed, result.Status);
        Assert.Contains($"{free}:", result.FatalError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, result.CopiedFiles);
    }

    [Fact]
    public async Task TargetInsideSource_Fails()
    {
        _env.WriteSource("a.txt", "A");

        var result = await BackupTestEnvironment.RunAsync(new BackupOptions([_env.Root], [], _env.Target, true));

        Assert.Equal(BackupStatus.Failed, result.Status);
        Assert.Contains("innerhalb", result.FatalError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NestedSources_AreBackedUpOnce()
    {
        _env.WriteSource(@"sub\a.txt", "A");

        var result = await BackupTestEnvironment.RunAsync(
            new BackupOptions([_env.SourcePath("sub"), _env.Source], [], _env.Target, true));

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal(1, result.CopiedFiles);
    }

    [Fact]
    public async Task ReadOnlyFileOnTarget_IsReplaced()
    {
        var path = _env.WriteSource("schreibgeschützt.txt", "v1", BaseTime);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        await BackupTestEnvironment.RunAsync(_env.Options());
        Assert.True(File.GetAttributes(_env.MappedRel("schreibgeschützt.txt")).HasFlag(FileAttributes.ReadOnly));

        File.SetAttributes(path, FileAttributes.Normal);
        File.WriteAllText(path, "version 2");
        File.SetLastWriteTimeUtc(path, BaseTime.AddHours(1));
        var result = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal("version 2", File.ReadAllText(_env.MappedRel("schreibgeschützt.txt")));
    }

    [Fact]
    public async Task LongPaths_CopyAndTrash()
    {
        var deep = Path.Combine(Enumerable.Repeat("Ordner_mit_einem_sehr_langen_Namen", 9).ToArray());
        var relative = Path.Combine(deep, "datei_mit_langem_pfad.txt");
        _env.WriteSource(relative, "lang");
        Assert.True(_env.MappedRel(relative).Length > 300);

        var first = await BackupTestEnvironment.RunAsync(_env.Options());
        Assert.Equal(BackupStatus.Success, first.Status);
        Assert.Equal("lang", File.ReadAllText(_env.MappedRel(relative)));

        File.Delete(_env.SourcePath(relative));
        var second = await BackupTestEnvironment.RunAsync(_env.Options());

        Assert.Equal(BackupStatus.Success, second.Status);
        Assert.Equal(1, second.TrashedFiles);
        Assert.Equal("datei_mit_langem_pfad.txt", Path.GetFileName(Assert.Single(_env.TrashFiles())));
    }

    [Fact]
    public async Task SingleFileAsSource()
    {
        var file = _env.WriteSource("einzeln.txt", "solo");

        var result = await BackupTestEnvironment.RunAsync(new BackupOptions([file], [], _env.Target, true));

        Assert.Equal(BackupStatus.Success, result.Status);
        Assert.Equal("solo", File.ReadAllText(_env.Mapped(file)));
    }

    [Fact]
    public async Task Progress_ReachesTotals_AndLogsEveryCopy()
    {
        for (var i = 0; i < 20; i++)
        {
            _env.WriteSource($"f{i}.txt", new string('a', 1000));
        }
        var observer = new CollectingObserver();

        var result = await BackupTestEnvironment.RunAsync(_env.Options(), observer);

        var last = observer.Snapshots.Last();
        Assert.Equal(BackupPhase.Finished, last.Phase);
        Assert.Equal(20, last.FilesTotal);
        Assert.Equal(20, last.FilesDone);
        Assert.Equal(20_000, last.BytesDone);
        Assert.Equal(1.0, last.Fraction);
        Assert.Equal(20, observer.Logs.Count(l => l.Kind == LogKind.Copied));
        Assert.Equal(BackupStatus.Success, result.Status);
    }
}
