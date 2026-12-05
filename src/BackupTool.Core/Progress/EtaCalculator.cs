namespace BackupTool.Core.Progress;

/// <summary>
/// Schätzt Durchsatz und Restzeit über ein gleitendes Zeitfenster.
/// </summary>
/// <remarks>
/// Es werden zwei Raten gemessen: Bytes/s und Dateien/s. Bei großen Dateien bestimmt
/// die Datenmenge die Dauer, bei vielen kleinen Dateien der Overhead pro Datei
/// (über SMB erheblich). Die Restzeit ist das Maximum beider Schätzungen.
/// </remarks>
internal sealed class EtaCalculator
{
    private readonly Queue<Sample> _samples = new();

    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Unterhalb dieser Messdauer gibt es noch keine Schätzung.</summary>
    public TimeSpan MinimumSpan { get; init; } = TimeSpan.FromSeconds(2);

    public void AddSample(TimeSpan elapsed, long bytesDone, long filesDone)
    {
        _samples.Enqueue(new Sample(elapsed, bytesDone, filesDone));
        // Ältesten Eintrag behalten, der gerade noch das Fenster abdeckt.
        while (_samples.Count > 2 && elapsed - _samples.ElementAt(1).Elapsed >= Window)
        {
            _samples.Dequeue();
        }
    }

    public (double BytesPerSecond, TimeSpan? Eta) Estimate(long bytesRemaining, long filesRemaining)
    {
        if (_samples.Count < 2)
        {
            return (0, null);
        }

        var first = _samples.Peek();
        var last = _samples.Last();
        var seconds = (last.Elapsed - first.Elapsed).TotalSeconds;
        if (seconds < MinimumSpan.TotalSeconds)
        {
            return (0, null);
        }

        var byteRate = (last.Bytes - first.Bytes) / seconds;
        var fileRate = (last.Files - first.Files) / seconds;

        if (bytesRemaining <= 0 && filesRemaining <= 0)
        {
            return (byteRate, TimeSpan.Zero);
        }

        double? estimate = null;
        if (bytesRemaining > 0 && byteRate > 0)
        {
            estimate = bytesRemaining / byteRate;
        }
        if (filesRemaining > 0 && fileRate > 0)
        {
            var byFiles = filesRemaining / fileRate;
            estimate = estimate is null ? byFiles : Math.Max(estimate.Value, byFiles);
        }

        if (estimate is null || double.IsInfinity(estimate.Value) || estimate.Value > TimeSpan.FromDays(30).TotalSeconds)
        {
            return (byteRate, null);
        }
        return (byteRate, TimeSpan.FromSeconds(Math.Ceiling(estimate.Value)));
    }

    private readonly record struct Sample(TimeSpan Elapsed, long Bytes, long Files);
}
