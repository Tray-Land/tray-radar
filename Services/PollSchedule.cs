namespace TrayRadar.Services;

/// <summary>Decides how long a poller waits before its next request.</summary>
internal static class PollSchedule
{
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Returns the normal interval after a success. After a failure it retries soon, then doubles
    /// the wait each time, so a brief outage is over quickly and a long one isn't hammered.
    /// </summary>
    public static TimeSpan NextDelay(TimeSpan interval, int consecutiveFailures)
    {
        if (consecutiveFailures <= 0)
        {
            return interval;
        }

        TimeSpan delay = FirstRetry * Math.Pow(2, Math.Min(consecutiveFailures - 1, 10));
        return delay < LongestRetry ? delay : LongestRetry;
    }
}
