using System.Globalization;

namespace BackupTool.Core;

/// <summary>Formatiert Bytes lesbar, z. B. "1,5 GB".</summary>
public static class ByteFormatter
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Format(long bytes, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        if (bytes < 1024)
        {
            return string.Format(provider, "{0} {1}", bytes, Units[0]);
        }

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return string.Format(provider, "{0:0.0} {1}", value, Units[unit]);
    }
}
