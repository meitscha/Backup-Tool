using BackupTool.Core.Progress;

namespace BackupTool.Core.Tests.Progress;

public class EtaCalculatorTests
{
    [Fact]
    public void NoEstimate_BeforeMinimumSpan()
    {
        var eta = new EtaCalculator();
        eta.AddSample(TimeSpan.Zero, 0, 0);
        eta.AddSample(TimeSpan.FromSeconds(1), 1000, 1);

        Assert.Null(eta.Estimate(1000, 1).Eta);
    }

    [Fact]
    public void ConstantByteRate()
    {
        var eta = new EtaCalculator();
        for (var s = 0; s <= 10; s++)
        {
            eta.AddSample(TimeSpan.FromSeconds(s), s * 10_000_000L, s); // 10 MB/s, 1 Datei/s
        }

        var (rate, remaining) = eta.Estimate(bytesRemaining: 100_000_000, filesRemaining: 2);

        Assert.Equal(10_000_000, rate, precision: 0);
        Assert.Equal(TimeSpan.FromSeconds(10), remaining);
    }

    [Fact]
    public void ManySmallFiles_FileRateDominates()
    {
        var eta = new EtaCalculator();
        for (var s = 0; s <= 10; s++)
        {
            eta.AddSample(TimeSpan.FromSeconds(s), s * 1_000_000L, s * 10L); // 1 MB/s, 10 Dateien/s
        }

        var (_, remaining) = eta.Estimate(bytesRemaining: 5_000_000, filesRemaining: 1000);

        Assert.Equal(TimeSpan.FromSeconds(100), remaining);
    }

    [Fact]
    public void UsesSlidingWindow()
    {
        var eta = new EtaCalculator { Window = TimeSpan.FromSeconds(5) };
        // Erst langsam (1 MB/s), dann schnell (10 MB/s).
        long bytes = 0;
        for (var s = 0; s <= 20; s++)
        {
            eta.AddSample(TimeSpan.FromSeconds(s), bytes, 0);
            bytes += s < 10 ? 1_000_000 : 10_000_000;
        }

        var (rate, _) = eta.Estimate(1, 0);

        Assert.Equal(10_000_000, rate, precision: 0);
    }

    [Fact]
    public void Stalled_NoEstimate()
    {
        var eta = new EtaCalculator();
        eta.AddSample(TimeSpan.Zero, 500, 1);
        eta.AddSample(TimeSpan.FromSeconds(5), 500, 1);

        Assert.Null(eta.Estimate(1000, 1).Eta);
    }
}
