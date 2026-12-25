namespace TrayRadar.Services;

/// <summary>Words how old a radar scan is, and decides when that means NOAA's data is delayed.</summary>
internal static class ScanAge
{
    // A new scan comes about every 2 minutes and is up to 4 minutes old by the time it's published.
    private static readonly TimeSpan s_delayedAfter = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Says how long ago a scan was taken, such as "3 min ago". A negative age, from a PC clock that
    /// runs slow, reads as "just now".
    /// </summary>
    public static string Describe(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        return age < TimeSpan.FromHours(1) ? $"{(int)age.TotalMinutes} min ago" : $"{(int)age.TotalHours} hr ago";
    }

    /// <summary>
    /// Returns true when the newest scan on offer was already old at <paramref name="fetchedUtc"/>,
    /// so the service answers but has stopped publishing.
    /// </summary>
    /// <remarks>
    /// Compare with the time of the request, not the present. After the PC sleeps or the flyout stays
    /// on another page, the scans on screen are old only because the app hasn't asked for new ones yet.
    /// </remarks>
    public static bool IsDelayed(DateTime newestScanUtc, DateTime fetchedUtc) => fetchedUtc - newestScanUtc > s_delayedAfter;
}
