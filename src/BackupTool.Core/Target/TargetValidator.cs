using BackupTool.Core.Paths;

namespace BackupTool.Core.Target;

/// <summary>Ergebnis der Zielprüfung.</summary>
public sealed record TargetCheckResult(bool Success, string? NormalizedPath, string? Error)
{
    internal static TargetCheckResult Ok(string path) => new(true, path, null);

    internal static TargetCheckResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// Prüft vor dem Start, ob das Ziel erreichbar und beschreibbar ist
/// (Laufwerksbuchstabe wie <c>Z:\</c> oder UNC wie <c>\\192.168.1.10\Backup</c>).
/// </summary>
public static class TargetValidator
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Prüft Erreichbarkeit, legt den Zielordner bei Bedarf an und macht einen
    /// Schreib-/Lesetest mit einer kleinen Testdatei. Nicht erreichbare SMB-Freigaben
    /// können unter Windows lange hängen, daher gibt es ein Timeout.
    /// </summary>
    public static async Task<TargetCheckResult> CheckAsync(string targetPath, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        if (!PathHelper.TryNormalize(targetPath, out var target))
        {
            return TargetCheckResult.Fail($"Zielpfad ist ungültig: \"{targetPath}\". Erwartet wird z. B. Z:\\Backup oder \\\\192.168.1.10\\Backup.");
        }

        var limit = timeout ?? DefaultTimeout;
        try
        {
            return await Task.Run(() => CheckCore(target), cancellationToken)
                .WaitAsync(limit, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return TargetCheckResult.Fail($"Ziel {target} antwortet nicht (Zeitlimit {limit.TotalSeconds:0} s). Ist das NAS eingeschaltet und im Netzwerk erreichbar?");
        }
    }

    private static TargetCheckResult CheckCore(string target)
    {
        var root = Path.GetPathRoot(target) ?? target;
        if (!Directory.Exists(root))
        {
            return TargetCheckResult.Fail(PathHelper.IsUnc(target)
                ? $"Netzwerkfreigabe {root} ist nicht erreichbar. Ist das NAS eingeschaltet und die Freigabe korrekt?"
                : $"Laufwerk {root} ist nicht verfügbar (Netzlaufwerk getrennt oder Datenträger nicht angeschlossen?).");
        }

        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return TargetCheckResult.Fail($"Zielordner {target} kann nicht angelegt werden: {ex.Message}");
        }

        var probe = Path.Combine(target, $".backuptool-schreibtest-{Guid.NewGuid():N}.tmp");
        try
        {
            var data = new byte[4096];
            Random.Shared.NextBytes(data);
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(data);
            }

            var readBack = File.ReadAllBytes(probe);
            if (!readBack.AsSpan().SequenceEqual(data))
            {
                return TargetCheckResult.Fail($"Schreibtest auf {target} fehlgeschlagen: gelesene Daten stimmen nicht überein.");
            }
        }
        catch (UnauthorizedAccessException)
        {
            return TargetCheckResult.Fail($"Keine Schreibrechte auf {target}. Bitte Berechtigungen der Freigabe prüfen.");
        }
        catch (IOException ex)
        {
            return TargetCheckResult.Fail($"Schreibtest auf {target} fehlgeschlagen: {ex.Message}");
        }
        finally
        {
            try
            {
                File.Delete(probe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Testdatei bleibt im Zweifel liegen; harmlos.
            }
        }

        return TargetCheckResult.Ok(target);
    }
}
