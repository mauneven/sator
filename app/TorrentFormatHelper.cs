using System.Globalization;

namespace Sator;

public static class TorrentFormatHelper
{
    public static string Inv(string format, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, format, args);

    public static string FormatBytes(ulong bytes)
    {
        if (bytes < 1024UL) return Inv("{0} B", bytes);
        double kb = bytes / 1024.0;
        if (kb < 1024.0) return Inv("{0:0.0} KiB", kb);
        double mb = kb / 1024.0;
        if (mb < 1024.0) return Inv("{0:0.00} MiB", mb);
        double gb = mb / 1024.0;
        if (gb < 1024.0) return Inv("{0:0.00} GiB", gb);
        return Inv("{0:0.00} TiB", gb / 1024.0);
    }

    public static string FormatSpeed(ulong bytesPerSec)
    {
        if (bytesPerSec == 0) return "0 B/s";
        if (bytesPerSec < 1024UL) return Inv("{0} B/s", bytesPerSec);
        double kib = bytesPerSec / 1024.0;
        if (kib < 1024.0) return Inv("{0:0.0} KiB/s", kib);
        double mib = kib / 1024.0;
        if (mib < 1024.0) return Inv("{0:0.00} MiB/s", mib);
        return Inv("{0:0.00} GiB/s", mib / 1024.0);
    }

    public static string FormatSpeedLimit(uint kibPerSec) =>
        kibPerSec == 0 ? "∞" : FormatSpeed((ulong)kibPerSec * 1024UL);

    public static string FormatEta(ulong? etaSecs, bool finished, bool paused)
    {
        if (finished || paused || !etaSecs.HasValue) return "∞";
        ulong s = etaSecs.Value;
        if (s >= 86400UL * 100UL) return "∞";
        if (s < 60) return Inv("{0}s", s);
        if (s < 3600) return Inv("{0}m {1:00}s", s / 60, s % 60);
        if (s < 86400) return Inv("{0}h {1:00}m", s / 3600, (s % 3600) / 60);
        return Inv("{0}d {1}h", s / 86400, (s % 86400) / 3600);
    }

    public static string FormatDuration(ulong secs)
    {
        if (secs < 60) return Inv("{0}s", secs);
        if (secs < 3600) return Inv("{0}m {1:00}s", secs / 60, secs % 60);
        if (secs < 86400) return Inv("{0}h {1:00}m", secs / 3600, (secs % 3600) / 60);
        return Inv("{0}d {1}h", secs / 86400, (secs % 86400) / 3600);
    }

    public static string FormatPercent(double pct) =>
        Inv("{0:0.0}%", Math.Clamp(pct, 0.0, 100.0));

    public static string FormatRatio(double ratio) =>
        double.IsFinite(ratio) && ratio >= 0 ? Inv("{0:0.00}", ratio) : "0.00";

    public static string FormatTimestamp(ulong unixMs)
    {
        if (unixMs == 0) return "—";
        try
        {
            var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)unixMs).ToLocalTime();
            return dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
        catch { return "—"; }
    }

    public static string ExtractTrackerHost(string trackerUrl)
    {
        if (Uri.TryCreate(trackerUrl, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
            return uri.Host;
        return trackerUrl;
    }

    public static bool IsMagnetOrTorrentSource(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return false;
        var s = input.Trim();
        if (s.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)) return true;
        return s.Length == 40 && s.All(Uri.IsHexDigit);
    }
}
