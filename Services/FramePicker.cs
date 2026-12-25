namespace TrayRadar.Services;

/// <summary>
/// Decides which radar scans become animation frames, and which frame to show when they change.
/// Uses no Windows APIs, so tests can cover it.
/// </summary>
internal static class FramePicker
{
    /// <summary>Time between the fixed UTC marks that each contribute one frame.</summary>
    private static readonly TimeSpan s_spacing = TimeSpan.FromMinutes(6);

    /// <summary>
    /// Picks up to <paramref name="maxFrames"/> scans, oldest first: the scan nearest each 6-minute
    /// mark, plus the newest scan overall.
    /// </summary>
    /// <remarks>
    /// The marks are fixed in time rather than measured back from the newest scan, so a new scan
    /// leaves the earlier picks alone and their tiles don't have to be downloaded again. Scans land
    /// within seconds of even minutes, on either side of a mark, so taking the nearest keeps the
    /// frames evenly spaced where taking the first after each mark would not.
    /// </remarks>
    public static IReadOnlyList<DateTime> Pick(IEnumerable<DateTime> scanTimes, int maxFrames)
    {
        List<DateTime> scans = [.. scanTimes.Order()];
        if (scans.Count == 0)
        {
            return [];
        }

        List<DateTime> picked = [.. scans.GroupBy(NearestMark).Select(near => near.MinBy(scan => (scan - near.Key).Duration()))];
        if (picked[^1] != scans[^1])
        {
            picked.Add(scans[^1]);
        }

        return picked.TakeLast(maxFrames).ToList();
    }

    /// <summary>
    /// Returns the index in <paramref name="newTimes"/> of the frame to show after the frames
    /// change, or -1 when there are none. Both lists are oldest first; a null time is a frame whose
    /// scan time is unknown.
    /// </summary>
    /// <remarks>
    /// The newest frame keeps following new scans unless the loop is playing. Any other frame stays
    /// on screen. If it's gone, the next later frame takes its place, so a paused view moves as
    /// little as possible and a playing loop never steps back to a frame it has just shown.
    /// </remarks>
    public static int SelectAfterChange(
        IReadOnlyList<DateTime?> oldTimes, int oldIndex, IReadOnlyList<DateTime?> newTimes, bool isPlaying)
    {
        int newest = newTimes.Count - 1;
        bool followsNewest = !isPlaying && oldIndex == oldTimes.Count - 1;
        if (followsNewest || oldIndex < 0 || oldIndex >= oldTimes.Count || oldTimes[oldIndex] is not DateTime shown)
        {
            return newest;
        }

        for (int i = 0; i < newTimes.Count; i++)
        {
            if (newTimes[i] >= shown)
            {
                return i;
            }
        }

        return newest;
    }

    /// <summary>
    /// Returns the index in <paramref name="times"/> of the frame closest to <paramref name="time"/>,
    /// or the last index when no frame's scan time is known (-1 when there are no frames).
    /// </summary>
    /// <remarks>
    /// For switching between radar views, whose scans of the same moment are some seconds apart:
    /// <see cref="SelectAfterChange"/> would often move on to the next frame.
    /// </remarks>
    public static int SelectNearest(IReadOnlyList<DateTime?> times, DateTime time)
    {
        int nearest = times.Count - 1;
        TimeSpan shortest = TimeSpan.MaxValue;
        for (int i = 0; i < times.Count; i++)
        {
            if (times[i] is DateTime candidate && (candidate - time).Duration() < shortest)
            {
                nearest = i;
                shortest = (candidate - time).Duration();
            }
        }

        return nearest;
    }

    private static DateTime NearestMark(DateTime time)
    {
        long mark = (time.Ticks + (s_spacing.Ticks / 2)) / s_spacing.Ticks;
        return new DateTime(mark * s_spacing.Ticks, time.Kind);
    }
}
