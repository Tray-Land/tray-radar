namespace TrayRadar.Services;

/// <summary>Why the current weather alerts aren't known.</summary>
internal enum AlertProblem
{
    None,

    /// <summary>The last check failed.</summary>
    CheckFailed,

    /// <summary>The National Weather Service doesn't cover the location.</summary>
    NotCovered,
}

/// <summary>Words the flyout's notice for data that couldn't be fetched or is out of date.</summary>
internal static class ConnectionStatus
{
    /// <summary>
    /// Returns the notice to show, or null when everything loaded and is current. Unknown alerts and
    /// warnings always give a notice, because showing nothing would look like there are none. They
    /// come before delayed radar, whose age is on the toolbar anyway.
    /// </summary>
    public static (string Title, string Message)? Describe(
        bool radarFailed, bool radarDelayed, bool warningAreasFailed, AlertProblem alerts, bool isOnline)
    {
        bool alertsFailed = alerts == AlertProblem.CheckFailed;
        if (!isOnline && (radarFailed || warningAreasFailed || alertsFailed))
        {
            return ("No internet connection", "Radar and weather alerts will update when you're back online.");
        }

        if (radarFailed)
        {
            return alertsFailed
                ? ("Can't reach the weather services", "Radar and weather alerts aren't responding. Retrying shortly.")
                : ("Can't reach the radar service", "NOAA radar data isn't responding. Retrying shortly.");
        }

        if (alertsFailed)
        {
            return ("Can't check for weather alerts", "New alerts may be missing. Retrying shortly.");
        }

        if (warningAreasFailed)
        {
            return ("Can't update warnings on the map", "New warnings may be missing. Retrying shortly.");
        }

        if (radarDelayed)
        {
            return ("Radar data is delayed", "NOAA's newest scan is over 15 minutes old. Checking for newer ones.");
        }

        return alerts == AlertProblem.NotCovered
            ? ("Weather alerts aren't available here", "The National Weather Service covers only the United States.")
            : null;
    }
}
