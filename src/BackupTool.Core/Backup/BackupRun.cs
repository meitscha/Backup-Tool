using System.Collections.Concurrent;
using BackupTool.Core.Execution;
using BackupTool.Core.Paths;
using BackupTool.Core.Planning;
using BackupTool.Core.Progress;
using BackupTool.Core.Scanning;
using BackupTool.Core.Target;

namespace BackupTool.Core.Backup;

/// <summary>Zustand und Ablauf eines einzelnen Laufs (siehe <see cref="BackupEngine"/>).</summary>
internal sealed class BackupRun
{
    private readonly BackupEngine _engine;
    private readonly TimeProvider _time;
    private readonly BackupOptions _options;
    private readonly IBackupObserver? _observer;
    private readonly CancellationToken _userToken;
    private readonly CancellationTokenSource _runCts;
    private readonly ProgressTracker _tracker = new();
    private readonly FileCopier _copier = new();
    private readonly ConcurrentQueue<BackupFailure> _failures = new();
    private readonly DateTime _startLocal;

    private readonly List<string> _handledRemovedSources = [];

    private string? _fatalError;
    private int _reportingProgress;
    private long _copiedFiles;
    private long _copiedBytes;
    private long _unchangedFiles;
    private long _trashedFiles;
    private long _vanishedFiles;
    private long _createdDirectories;
    private long _removedDirectories;

    public BackupRun(BackupEngine engine, TimeProvider time, BackupOptions options, IBackupObserver? observer, CancellationToken cancellationToken)
    {
        _engine = engine;
        _time = time;
        _options = options;
        _observer = observer;
        _userToken = cancellationToken;
        _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _startLocal = time.GetLocalNow().DateTime;
    }

    private CancellationToken Token => _runCts.Token;

    public async Task<BackupResult> ExecuteAsync()
    {
        BackupStatus status;
        RecycleBin? recycleBin = null;

        var timer = new Timer(_ => ReportProgress(), null, TimeSpan.Zero, _engine.ProgressInterval);
        try
        {
            var (roots, exclusions, target) = await PrepareAsync().ConfigureAwait(false);
            var plans = await AnalyzeAsync(roots, exclusions, target).ConfigureAwait(false);
            if (DiskSpace.GetFreeBytes(target) is { } free && _tracker.BytesTotal > free)
            {
                // Nur warnen: überschriebene Dateien geben Platz frei, der Wert ist eine Obergrenze.
                Log(LogKind.Warning, $"Der Platz am Ziel reicht möglicherweise nicht: frei {ByteFormatter.Format(free)}, benötigt bis zu {ByteFormatter.Format(_tracker.BytesTotal)}.");
            }
            recycleBin = new RecycleBin(target, _startLocal);
            PurgeRemovedSources(roots, target, recycleBin);
            Clean(plans, recycleBin);
            await CopyAsync(plans).ConfigureAwait(false);
            status = _failures.IsEmpty ? BackupStatus.Success : BackupStatus.CompletedWithErrors;
        }
        catch (FatalBackupException ex)
        {
            _fatalError ??= ex.Message;
            status = BackupStatus.Failed;
        }
        catch (OperationCanceledException) when (_fatalError is not null)
        {
            status = BackupStatus.Failed;
        }
        catch (OperationCanceledException) when (_userToken.IsCancellationRequested)
        {
            status = BackupStatus.Cancelled;
        }
#pragma warning disable CA1031 // Unerwartete Fehler sollen als Ergebnis gemeldet werden, nicht die App beenden
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _fatalError = $"Unerwarteter Fehler: {ex.Message}";
            status = BackupStatus.Failed;
        }
        finally
        {
            await timer.DisposeAsync().ConfigureAwait(false);
            _tracker.SetPhase(BackupPhase.Finished);
            _runCts.Dispose();
        }

        var result = new BackupResult
        {
            Status = status,
            FatalError = status == BackupStatus.Failed ? _fatalError : null,
            Failures = [.. _failures],
            CopiedFiles = _copiedFiles,
            CopiedBytes = _copiedBytes,
            UnchangedFiles = _unchangedFiles,
            TrashedFiles = _trashedFiles,
            VanishedFiles = _vanishedFiles,
            HandledRemovedSources = [.. _handledRemovedSources],
            CreatedDirectories = _createdDirectories,
            RemovedDirectories = _removedDirectories,
            TrashFolder = recycleBin is { MovedCount: > 0 } ? recycleBin.FolderPath : null,
            Duration = _tracker.Elapsed,
        };

        LogSummary(result);
        ReportProgress(force: true);
        return result;
    }

    // ------------------------------------------------------------------ 1. Vorbereitung

    private async Task<(List<string> Roots, ExclusionMatcher Exclusions, string Target)> PrepareAsync()
    {
        _tracker.SetPhase(BackupPhase.Preparing);
        Log(LogKind.Info, _options.Incremental
            ? "Backup gestartet (inkrementell: nur neue und geänderte Dateien)."
            : "Backup gestartet (Vollkopie: alle Dateien werden neu kopiert).");

        var normalized = new List<string>();
        foreach (var source in _options.Sources)
        {
            if (PathHelper.TryNormalize(source, out var path))
            {
                normalized.Add(path);
            }
            else
            {
                AddFailure(source, FailureKind.SourceUnavailable, "Ungültiger Quellpfad – übersprungen.");
            }
        }

        // Verschachtelte Quellen (C:\Users und C:\Users\Max\Desktop) nur einmal sichern.
        var roots = new List<string>();
        foreach (var path in normalized)
        {
            var container = normalized.FirstOrDefault(other =>
                !ReferenceEquals(other, path)
                && !string.Equals(other, path, PathHelper.Comparison)
                && PathHelper.IsSameOrChildOf(path, other));
            if (container is not null)
            {
                Log(LogKind.Info, $"Quelle {path} ist bereits in {container} enthalten und wird nicht doppelt gesichert.");
            }
            else if (!roots.Contains(path, PathHelper.Comparer))
            {
                roots.Add(path);
            }
        }

        if (roots.Count == 0)
        {
            throw new FatalBackupException("Keine gültige Quelle ausgewählt.");
        }

        // Eigene Protokolle sind fest ausgenommen (steht bewusst nicht in der Liste der Ausnahmen).
        var exclusions = new List<string>();
        foreach (var exclusion in _options.Exclusions.Append(AppPaths.LogsDirectory))
        {
            if (PathHelper.TryNormalize(exclusion, out var path))
            {
                exclusions.Add(path);
            }
            else
            {
                Log(LogKind.Warning, $"Ungültige Ausnahme wird ignoriert: {exclusion}");
            }
        }

        if (string.IsNullOrWhiteSpace(_options.TargetPath))
        {
            throw new FatalBackupException("Kein Ziel ausgewählt.");
        }

        Log(LogKind.Info, $"Prüfe Ziel {_options.TargetPath} …");
        var check = await TargetValidator.CheckAsync(_options.TargetPath, _engine.TargetCheckTimeout, Token).ConfigureAwait(false);
        if (!check.Success)
        {
            throw new FatalBackupException(check.Error!);
        }
        var target = check.NormalizedPath!;

        foreach (var root in roots)
        {
            if (PathHelper.IsSameOrChildOf(target, root))
            {
                throw new FatalBackupException($"Das Ziel {target} liegt innerhalb der Quelle {root}. Das Backup würde sich selbst sichern – bitte anderes Ziel wählen.");
            }
            if (PathHelper.IsSameOrChildOf(root, target))
            {
                throw new FatalBackupException($"Die Quelle {root} liegt innerhalb des Ziels {target}. Bitte Quelle oder Ziel ändern.");
            }
        }

        Log(LogKind.Info, $"Ziel ist erreichbar und beschreibbar: {target}");
        return (roots, new ExclusionMatcher(exclusions), target);
    }

    // ------------------------------------------------------------------ 2. Analyse

    private async Task<List<RootPlan>> AnalyzeAsync(List<string> roots, ExclusionMatcher exclusions, string target)
    {
        _tracker.SetPhase(BackupPhase.Scanning);
        var plans = new List<RootPlan>();

        foreach (var root in roots)
        {
            Token.ThrowIfCancellationRequested();

            if (exclusions.IsExcluded(root))
            {
                Log(LogKind.Info, $"Quelle {root} ist als Ausnahme eingetragen und wird übersprungen.");
                continue;
            }

            var targetRoot = PathMapper.MapToTarget(root, target);
            _tracker.CurrentItem = root;

            if (File.Exists(root))
            {
                plans.Add(PlanSingleFile(root, targetRoot));
                continue;
            }

            if (!Directory.Exists(root))
            {
                AddFailure(root, FailureKind.SourceUnavailable,
                    "Quelle nicht erreichbar – übersprungen. Am Ziel wurde für diese Quelle nichts gelöscht.");
                continue;
            }

            Log(LogKind.Info, $"Analysiere {root} …");
            bool Skip(string relative) => exclusions.IsExactlyExcluded(PathHelper.Combine(root, relative));

            var sourceTask = Task.Run(() => TreeScanner.Scan(root, Skip, isTarget: false, _tracker.FileScanned, Token), Token);
            var targetTask = Task.Run(() => TreeScanner.Scan(targetRoot, Skip, isTarget: true, null, Token), Token);
            await Task.WhenAll(sourceTask, targetTask).ConfigureAwait(false);
            var sourceScan = await sourceTask.ConfigureAwait(false);
            var targetScan = await targetTask.ConfigureAwait(false);

            if (targetScan.Errors.Count > 0)
            {
                var error = targetScan.Errors[0];
                throw new FatalBackupException(
                    $"Ziel konnte nicht gelesen werden ({PathHelper.Combine(targetRoot, error.RelativePath)}): {error.Message}");
            }

            foreach (var error in sourceScan.Errors)
            {
                AddFailure(PathHelper.Combine(root, error.RelativePath), FailureKind.ReadError,
                    $"Ordner konnte nicht gelesen werden ({error.Message}). Inhalt übersprungen, am Ziel wurde hier nichts gelöscht.");
            }
            foreach (var link in sourceScan.SkippedLinks)
            {
                Log(LogKind.Info, $"Verknüpfung (Junction/Symlink) übersprungen: {PathHelper.Combine(root, link)}");
            }

            plans.Add(BackupPlanner.Plan(root, targetRoot, sourceScan, targetScan, _options.Incremental));
        }

        _tracker.FilesTotal = plans.Sum(p => p.Copies.Count);
        _tracker.BytesTotal = plans.Sum(p => p.Copies.Sum(c => c.Length));
        _unchangedFiles = plans.Sum(p => p.UnchangedFiles);

        var newCount = plans.Sum(p => p.Copies.Count(c => c.Reason == CopyReason.New));
        var changedCount = plans.Sum(p => p.Copies.Count(c => c.Reason == CopyReason.Changed));
        var trashCount = plans.Sum(p => p.Trash.Count);
        Log(LogKind.Info, _options.Incremental
            ? $"Analyse fertig: {newCount} neu, {changedCount} geändert ({ByteFormatter.Format(_tracker.BytesTotal)}), {_unchangedFiles} unverändert, {trashCount} gelöscht → Papierkorb."
            : $"Analyse fertig: {_tracker.FilesTotal} Dateien ({ByteFormatter.Format(_tracker.BytesTotal)}) werden kopiert, {trashCount} gelöscht → Papierkorb.");

        return plans;
    }

    private RootPlan PlanSingleFile(string sourceFile, string targetFile)
    {
        var source = new ScanResult { RootExists = true };
        var info = new FileInfo(sourceFile);
        source.Files[""] = new FileMeta(info.Length, info.LastWriteTimeUtc);
        _tracker.FileScanned();

        var target = new ScanResult();
        var targetInfo = new FileInfo(targetFile);
        if (targetInfo.Exists)
        {
            target.RootExists = true;
            target.Files[""] = new FileMeta(targetInfo.Length, targetInfo.LastWriteTimeUtc);
        }

        return BackupPlanner.Plan(sourceFile, targetFile, source, target, _options.Incremental, isFileRoot: true);
    }

    // ------------------------------------------------------------------ 3. Aufräumen

    /// <summary>Verschiebt die Sicherung von Quellen, die aus der Liste entfernt wurden, in den Papierkorb.</summary>
    private void PurgeRemovedSources(List<string> roots, string target, RecycleBin recycleBin)
    {
        _tracker.SetPhase(BackupPhase.Cleaning);

        foreach (var entry in _options.RemovedSources)
        {
            Token.ThrowIfCancellationRequested();

            // Liegt sie in einer anderen Quelle, wird sie weiterhin gesichert.
            if (!PathHelper.TryNormalize(entry, out var removed)
                || roots.Any(root => PathHelper.IsSameOrChildOf(removed, root)))
            {
                _handledRemovedSources.Add(entry);
                continue;
            }

            var mapped = PathMapper.MapToTarget(removed, target);
            try
            {
                if (Path.Exists(mapped))
                {
                    Purge(removed, mapped, roots, recycleBin);
                    RemoveEmptyParents(mapped, target);
                }
                _handledRemovedSources.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (Win32Errors.IsFatal(Win32Errors.FromException(ex)))
                {
                    throw new FatalBackupException($"Verbindung zum Ziel verloren: {ex.Message}");
                }
                // Bleibt vorgemerkt und wird beim nächsten Lauf erneut versucht.
                AddFailure(mapped, FailureKind.TrashFailed, $"Entfernte Quelle konnte nicht in den Papierkorb verschoben werden: {ex.Message}");
            }
        }
    }

    /// <summary>Verschiebt <paramref name="mapped"/>, lässt dabei aber darin liegende aktuelle Quellen stehen.</summary>
    private void Purge(string source, string mapped, List<string> roots, RecycleBin recycleBin)
    {
        Token.ThrowIfCancellationRequested();
        if (roots.Any(root => PathHelper.IsSameOrChildOf(source, root)))
        {
            return;
        }

        if (Directory.Exists(mapped) && roots.Any(root => PathHelper.IsSameOrChildOf(root, source)))
        {
            foreach (var child in Directory.GetFileSystemEntries(mapped))
            {
                var name = Path.GetFileName(child);
                Purge(PathHelper.Combine(source, name), child, roots, recycleBin);
            }
            return;
        }

        _tracker.CurrentItem = mapped;
        var destination = recycleBin.Move(mapped);
        Interlocked.Increment(ref _trashedFiles);
        Log(LogKind.Trashed, $"Quelle entfernt – in Papierkorb verschoben: {mapped} → {Path.GetFileName(destination)}", mapped);
    }

    /// <summary>Entfernt leer gewordene Ordner oberhalb, höchstens bis zum Ziel.</summary>
    private static void RemoveEmptyParents(string path, string target)
    {
        var parent = Path.GetDirectoryName(path);
        while (parent is not null
            && PathHelper.IsSameOrChildOf(parent, target)
            && !string.Equals(parent, target, PathHelper.Comparison)
            && Directory.Exists(parent)
            && !Directory.EnumerateFileSystemEntries(parent).Any())
        {
            Directory.Delete(parent, recursive: false);
            parent = Path.GetDirectoryName(parent);
        }
    }

    private void Clean(List<RootPlan> plans, RecycleBin recycleBin)
    {
        _tracker.SetPhase(BackupPhase.Cleaning);

        foreach (var plan in plans)
        {
            foreach (var temp in plan.StaleTempFiles)
            {
                FileCopier.TryDeleteFile(PathHelper.Combine(plan.TargetRoot, temp));
            }
            if (plan.StaleTempFiles.Count > 0)
            {
                Log(LogKind.Info, $"{plan.StaleTempFiles.Count} unvollständige Datei(en) eines früheren Laufs entfernt.");
            }

            foreach (var relative in plan.Trash)
            {
                Token.ThrowIfCancellationRequested();
                var path = PathHelper.Combine(plan.TargetRoot, relative);
                _tracker.CurrentItem = path;
                try
                {
                    var destination = recycleBin.Move(path);
                    Interlocked.Increment(ref _trashedFiles);
                    Log(LogKind.Trashed, $"In Papierkorb verschoben: {path} → {Path.GetFileName(destination)}", path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    var code = Win32Errors.FromException(ex);
                    if (Win32Errors.IsFatal(code))
                    {
                        throw new FatalBackupException($"Verbindung zum Ziel verloren: {ex.Message}");
                    }
                    if (code is not (Win32Errors.FileNotFound or Win32Errors.PathNotFound))
                    {
                        AddFailure(path, FailureKind.TrashFailed, $"Konnte nicht in den Papierkorb verschoben werden: {ex.Message}");
                    }
                }
            }

            foreach (var relative in plan.DirectoriesToRemove)
            {
                TryRemoveEmptyDirectory(PathHelper.Combine(plan.TargetRoot, relative));
            }

            Token.ThrowIfCancellationRequested();
            var rootDirectory = plan.IsFileRoot ? Path.GetDirectoryName(plan.TargetRoot)! : plan.TargetRoot;
            CreateDirectory(rootDirectory, countIfNew: true);
            foreach (var relative in plan.DirectoriesToCreate)
            {
                CreateDirectory(PathHelper.Combine(plan.TargetRoot, relative), countIfNew: false);
                Interlocked.Increment(ref _createdDirectories);
            }
        }
    }

    private void TryRemoveEmptyDirectory(string path)
    {
        try
        {
            if (!Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path, recursive: false);
                Interlocked.Increment(ref _removedDirectories);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht leer (z. B. ausgeschlossene Dateien) oder nicht löschbar – Ordner bleibt einfach stehen.
        }
    }

    private void CreateDirectory(string path, bool countIfNew)
    {
        try
        {
            if (countIfNew && !Directory.Exists(path))
            {
                Interlocked.Increment(ref _createdDirectories);
            }
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var code = Win32Errors.FromException(ex);
            if (Win32Errors.IsFatal(code))
            {
                throw new FatalBackupException($"Verbindung zum Ziel verloren: {ex.Message}");
            }
            AddFailure(path, ex is UnauthorizedAccessException ? FailureKind.AccessDenied : FailureKind.Other,
                $"Ordner konnte am Ziel nicht angelegt werden: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ 4. Kopieren

    private async Task CopyAsync(List<RootPlan> plans)
    {
        _tracker.SetPhase(BackupPhase.Copying);

        var all = plans.SelectMany(plan => plan.Copies.Select(item => (Plan: plan, Item: item))).ToList();
        var small = all.Where(x => x.Item.Length < _engine.LargeFileThreshold).ToList();
        var large = all.Where(x => x.Item.Length >= _engine.LargeFileThreshold).ToList();

        // Kleine Dateien parallel (SMB-Latenz verstecken), große nacheinander (keine
        // konkurrierenden Lesezugriffe auf Festplatten im NAS). Beides läuft gleichzeitig.
        var smallParallelism = Math.Max(1, _engine.MaxParallelCopies - 1);
        await Task.WhenAll(
            RunCopiesAsync(small, smallParallelism),
            RunCopiesAsync(large, 1)).ConfigureAwait(false);
    }

    private Task RunCopiesAsync(List<(RootPlan Plan, CopyItem Item)> items, int parallelism)
    {
        if (items.Count == 0)
        {
            return Task.CompletedTask;
        }

        var options = new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = Token };
        return Parallel.ForEachAsync(items, options, (entry, token) =>
        {
            CopyOne(entry.Plan, entry.Item, token);
            return ValueTask.CompletedTask;
        });
    }

    private void CopyOne(RootPlan plan, CopyItem item, CancellationToken token)
    {
        var source = PathHelper.Combine(plan.SourceRoot, item.RelativePath);
        var target = PathHelper.Combine(plan.TargetRoot, item.RelativePath);
        _tracker.CurrentItem = source;

        long reported = 0;
        void OnBytes(long delta)
        {
            // Pro Datei höchstens die erwartete Größe melden (Datei kann seit dem Scan gewachsen sein).
            var allowed = Math.Min(delta, item.Length - reported);
            reported += delta;
            if (allowed > 0)
            {
                _tracker.AddBytes(allowed);
            }
        }

        var outcome = _copier.Copy(source, target, item.Length, OnBytes, token);

        if (outcome.Status == CopyStatus.Cancelled)
        {
            return;
        }

        // Datei gilt als abgearbeitet – auch bei Fehlern, damit der Balken 100 % erreicht.
        var rest = item.Length - reported;
        if (rest > 0)
        {
            _tracker.AddBytes(rest);
        }
        _tracker.FileDone();

        switch (outcome.Status)
        {
            case CopyStatus.Success:
                Interlocked.Increment(ref _copiedFiles);
                Interlocked.Add(ref _copiedBytes, item.Length);
                var verb = item.Reason switch
                {
                    CopyReason.New => "Neu",
                    CopyReason.Changed => "Geändert",
                    _ => "Kopiert",
                };
                Log(LogKind.Copied, $"{verb}: {source} ({ByteFormatter.Format(item.Length)})", source);
                break;

            case CopyStatus.SourceMissing:
                Interlocked.Increment(ref _vanishedFiles);
                Log(LogKind.Warning, $"Datei existiert nicht mehr und wurde übersprungen: {source}", source);
                break;

            case CopyStatus.Locked:
                AddFailure(source, FailureKind.Locked, "Datei ist geöffnet oder gesperrt – übersprungen.");
                break;

            case CopyStatus.AccessDenied:
                AddFailure(source, FailureKind.AccessDenied, $"Zugriff verweigert: {outcome.Message}");
                break;

            case CopyStatus.DiskFull:
                Abort($"Ziel ist voll – Backup abgebrochen. ({outcome.Message})");
                break;

            case CopyStatus.TargetUnavailable:
                Abort($"Verbindung zum Ziel verloren – Backup abgebrochen. ({outcome.Message})");
                break;

            default:
                AddFailure(source, FailureKind.Other, outcome.Message ?? "Unbekannter Fehler beim Kopieren.");
                break;
        }
    }

    /// <summary>Fataler Fehler während des parallelen Kopierens: alle Kopiervorgänge stoppen.</summary>
    private void Abort(string message)
    {
        if (Interlocked.CompareExchange(ref _fatalError, message, null) is null)
        {
            Log(LogKind.Error, message);
        }
        try
        {
            _runCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // ------------------------------------------------------------------ Melden

    private void AddFailure(string path, FailureKind kind, string message)
    {
        _failures.Enqueue(new BackupFailure(path, kind, message));
        Log(kind == FailureKind.Locked ? LogKind.Warning : LogKind.Error, $"{message} {path}", path);
    }

    private void Log(LogKind kind, string message, string? path = null)
    {
        if (_observer is null)
        {
            return;
        }
        try
        {
            _observer.OnLog(new LogEntry(_time.GetLocalNow().DateTime, kind, message, path));
        }
#pragma warning disable CA1031 // Fehler im Beobachter (UI) dürfen das Backup nicht stören
        catch
        {
        }
#pragma warning restore CA1031
    }

    private void ReportProgress(bool force = false)
    {
        if (_observer is null)
        {
            return;
        }
        if (!force && Interlocked.Exchange(ref _reportingProgress, 1) == 1)
        {
            return; // vorheriger Aufruf läuft noch
        }
        try
        {
            _observer.OnProgress(_tracker.Snapshot());
        }
#pragma warning disable CA1031
        catch
        {
        }
#pragma warning restore CA1031
        finally
        {
            if (!force)
            {
                Volatile.Write(ref _reportingProgress, 0);
            }
        }
    }

    private void LogSummary(BackupResult result)
    {
        var duration = result.Duration.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        switch (result.Status)
        {
            case BackupStatus.Success:
                Log(LogKind.Info, $"Backup erfolgreich: {result.CopiedFiles} kopiert ({ByteFormatter.Format(result.CopiedBytes)}), {result.UnchangedFiles} unverändert, {result.TrashedFiles} in Papierkorb. Dauer {duration}.");
                break;
            case BackupStatus.CompletedWithErrors:
                Log(LogKind.Warning, $"Backup mit Problemen beendet: {result.CopiedFiles} kopiert ({ByteFormatter.Format(result.CopiedBytes)}), {result.UnchangedFiles} unverändert, {result.Failures.Count} fehlgeschlagen/übersprungen. Dauer {duration}.");
                break;
            case BackupStatus.Cancelled:
                Log(LogKind.Warning, $"Backup abgebrochen. Bis dahin {result.CopiedFiles} Datei(en) vollständig kopiert – keine halbfertigen Dateien am Ziel.");
                break;
            case BackupStatus.Failed:
                Log(LogKind.Error, $"Backup fehlgeschlagen: {result.FatalError}");
                break;
        }

        if (result.Failures.Count > 0)
        {
            Log(LogKind.Warning, $"Fehlerprotokoll ({result.Failures.Count} nicht gesicherte Elemente):");
            foreach (var failure in result.Failures)
            {
                Log(LogKind.Error, $"{failure.Path} – {failure.Message}", failure.Path);
            }
        }
    }
}

/// <summary>Fehler, der den ganzen Lauf beendet (Ziel nicht erreichbar, keine Quelle …).</summary>
internal sealed class FatalBackupException(string message) : Exception(message);
