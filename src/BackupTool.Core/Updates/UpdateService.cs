using System.Security.Cryptography;
using System.Text.Json;

namespace BackupTool.Core.Updates;

public sealed record UpdateInfo(Version Version, Uri DownloadUrl, long Size, string? Sha256);

/// <summary>Sucht neue Versionen in den GitHub-Releases, lädt sie und tauscht die EXE aus.</summary>
public static class UpdateService
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/meitscha/Backup-Tool/releases/latest";
    private const string DownloadPrefix = "https://github.com/meitscha/Backup-Tool/releases/download/";
    private const string AssetName = "BackupTool.exe";

    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    public static bool IsCheckDue(DateTimeOffset? lastCheckUtc, DateTimeOffset nowUtc) =>
        lastCheckUtc is not { } last || nowUtc - last >= CheckInterval || last > nowUtc;

    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BackupTool");
        return client;
    }

    /// <summary>Liefert das neuere Release oder null, wenn <paramref name="current"/> aktuell ist.</summary>
    public static async Task<UpdateInfo?> CheckAsync(HttpClient client, Version current, CancellationToken cancellationToken = default)
    {
        var json = await client.GetStringAsync(new Uri(LatestReleaseUrl), cancellationToken).ConfigureAwait(false);
        return Parse(json, current);
    }

    public static UpdateInfo? Parse(string json, Version current)
    {
        ArgumentNullException.ThrowIfNull(current);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
        if (tag is null || !Version.TryParse(tag.TrimStart('v'), out var version) || Normalize(version) <= Normalize(current)
            || !root.TryGetProperty("assets", out var assets))
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            var url = asset.GetProperty("browser_download_url").GetString();
            // Nur Downloads aus den eigenen Releases annehmen.
            if (asset.GetProperty("name").GetString() != AssetName
                || url is null || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal))
            {
                continue;
            }
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            var sha256 = digest?.StartsWith("sha256:", StringComparison.Ordinal) == true ? digest[7..] : null;
            return new UpdateInfo(Normalize(version), new Uri(url), asset.GetProperty("size").GetInt64(), sha256);
        }
        return null;
    }

    public static Version Normalize(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
    }

    /// <summary>Lädt die neue EXE und prüft Größe und Prüfsumme. Bei Fehlern bleibt keine Datei zurück.</summary>
    public static async Task DownloadAsync(HttpClient client, UpdateInfo update, string targetPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(update);
        try
        {
            using (var source = await client.GetStreamAsync(update.DownloadUrl, cancellationToken).ConfigureAwait(false))
            using (var target = File.Create(targetPath))
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }
            Verify(targetPath, update);
        }
        catch
        {
            File.Delete(targetPath);
            throw;
        }
    }

    public static void Verify(string path, UpdateInfo update)
    {
        ArgumentNullException.ThrowIfNull(update);
        using var stream = File.OpenRead(path);
        if (stream.Length != update.Size)
        {
            throw new InvalidDataException("Der Download ist unvollständig.");
        }
        if (update.Sha256 is { } expected
            && !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Die Prüfsumme des Downloads stimmt nicht.");
        }
    }

    /// <summary>
    /// Ersetzt die EXE durch die neue Datei. Eine laufende EXE darf unter Windows umbenannt,
    /// aber nicht überschrieben werden. Schlägt das Einsetzen fehl, kommt die alte zurück.
    /// </summary>
    public static void Replace(string exePath, string newPath)
    {
        var oldPath = OldPath(exePath);
        var hadExe = File.Exists(exePath);
        if (hadExe)
        {
            File.Move(exePath, oldPath, overwrite: true);
        }
        try
        {
            File.Move(newPath, exePath);
        }
        catch
        {
            if (hadExe)
            {
                File.Move(oldPath, exePath);
            }
            throw;
        }
    }

    public static string OldPath(string exePath) => exePath + ".old";
}
