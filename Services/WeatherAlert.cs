using System.Text;

namespace TrayRadar.Services;

/// <summary>
/// How serious an alert is, mildest first. Unknown ranks above Minor because unrated alerts include
/// civil emergency messages, which shouldn't sit below a frost advisory.
/// </summary>
internal enum AlertSeverity
{
    Minor,
    Unknown,
    Moderate,
    Severe,
    Extreme,
}

/// <summary>How soon to act on an alert, least pressing first.</summary>
internal enum AlertUrgency
{
    Unknown,
    Future,
    Expected,
    Immediate,
}

/// <summary>One active National Weather Service watch, warning, advisory or statement.</summary>
internal sealed record WeatherAlert
{
    /// <summary>What the alert is, such as "Winter Storm Warning".</summary>
    public required string Event { get; init; }

    public AlertSeverity Severity { get; init; } = AlertSeverity.Unknown;

    public AlertUrgency Urgency { get; init; } = AlertUrgency.Unknown;

    public DateTimeOffset? Sent { get; init; }

    public DateTimeOffset? Onset { get; init; }

    /// <summary>When the event ends, or null if the alert doesn't say (such as "until further notice").</summary>
    public DateTimeOffset? Ends { get; init; }

    public string? Sender { get; init; }

    public string? Description { get; init; }

    public string? Instruction { get; init; }

    /// <summary>Says when the alert applies, in local time, such as "Until Sat 7:00 AM".</summary>
    public string DescribeTiming(DateTimeOffset now)
    {
        string? start = Onset is { } onset && onset > now ? FormatTime(onset, now) : null;
        string? end = Ends is { } ends ? FormatTime(ends, now) : null;
        return (start, end) switch
        {
            (not null, not null) => $"{start} to {end}",
            (not null, null) => $"From {start}",
            (null, not null) => $"Until {end}",
            _ => "In effect now",
        };
    }

    /// <summary>Says when the alert was issued and by which office, or returns null if neither is known.</summary>
    public string? DescribeSource(DateTimeOffset now)
    {
        string? sent = Sent is { } time ? FormatTime(time, now) : null;
        return (sent, Sender) switch
        {
            (not null, not null) => $"Issued {sent} by {Sender}",
            (not null, null) => $"Issued {sent}",
            (null, not null) => $"Issued by {Sender}",
            _ => null,
        };
    }

    /// <summary>
    /// Removes the hard line breaks that alert text carries for 69-column displays, so it wraps to
    /// the flyout instead. Paragraphs, bullets, lists and tables keep their breaks.
    /// </summary>
    public static string? Reflow(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        StringBuilder result = new();
        string previous = string.Empty;
        foreach (string line in text.Trim().ReplaceLineEndings("\n").Split('\n'))
        {
            if (result.Length > 0)
            {
                result.Append(ContinuesParagraph(previous, line) ? ' ' : '\n');
            }

            result.Append(line);
            previous = line;
        }

        return result.ToString();
    }

    private static bool ContinuesParagraph(string previous, string line) =>
        !string.IsNullOrWhiteSpace(previous)
        && !string.IsNullOrWhiteSpace(line)
        && !line.StartsWith("- ", StringComparison.Ordinal)
        && !line.StartsWith("* ", StringComparison.Ordinal)
        && !previous.EndsWith("...", StringComparison.Ordinal) // A heading or list item.
        && !IsTableRow(previous)
        && !IsTableRow(line);

    private static bool IsTableRow(string line) => line.Contains("   ", StringComparison.Ordinal);

    private static string FormatTime(DateTimeOffset time, DateTimeOffset now)
    {
        DateTime local = time.LocalDateTime;
        return Math.Abs((local.Date - now.LocalDateTime.Date).Days) switch
        {
            0 => $"{local:t}",
            < 7 => $"{local:ddd} {local:t}",
            _ => $"{local:MMM d}, {local:t}",
        };
    }
}
