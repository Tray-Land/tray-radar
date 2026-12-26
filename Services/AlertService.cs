using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrayRadar.Services;

/// <summary>Reads the National Weather Service alerts in effect at a point (api.weather.gov, no key needed).</summary>
internal static class AlertService
{
    /// <summary>
    /// Returns the alerts in effect at a location, most serious first. Throws when they can't be
    /// read, so an empty list always means there are none.
    /// </summary>
    public static async Task<IReadOnlyList<WeatherAlert>> GetAlertsAsync(string url, CancellationToken cancellationToken) =>
        Parse(await NoaaHttp.Client.GetStringAsync(url, cancellationToken));

    /// <summary>
    /// Builds the request address for a location. For privacy it's rounded to 2 decimal places
    /// (about 1 km), which is still much finer than the areas alerts are issued for.
    /// </summary>
    public static string BuildUrl(double lat, double lon) =>
        string.Create(CultureInfo.InvariantCulture, $"https://api.weather.gov/alerts/active?point={lat:0.##},{lon:0.##}");

    /// <summary>
    /// Reads an alert response, leaving out tests and alerts that are over. Throws
    /// <see cref="JsonException"/> when it isn't one.
    /// </summary>
    public static IReadOnlyList<WeatherAlert> Parse(string json)
    {
        AlertCollection collection = JsonSerializer.Deserialize(json, AlertJsonContext.Default.AlertCollection)
            ?? throw new JsonException("The alert response is empty.");
        return collection.Features
            .Select(feature => feature.Properties)
            .Where(IsInEffect)
            .Select(ToAlert)
            .OrderByDescending(alert => alert.Severity)
            .ThenByDescending(alert => alert.Urgency)
            .ThenByDescending(alert => alert.Sent)
            .ToList();
    }

    // A cancelled or replaced alert stays in the feed for a while as a notice with urgency "Past".
    private static bool IsInEffect(AlertProperties alert) => alert.Status == "Actual" && alert.Urgency != "Past";

    private static WeatherAlert ToAlert(AlertProperties alert) => new()
    {
        Event = string.IsNullOrWhiteSpace(alert.Event) ? "Weather alert" : alert.Event,
        Severity = Enum.TryParse(alert.Severity, out AlertSeverity severity) ? severity : AlertSeverity.Unknown,
        Urgency = Enum.TryParse(alert.Urgency, out AlertUrgency urgency) ? urgency : AlertUrgency.Unknown,
        Sent = alert.Sent,
        Onset = alert.Onset,
        Ends = alert.Ends,
        Sender = alert.SenderName,
        Description = WeatherAlert.Reflow(RemoveProductCode(alert.Description)),
        Instruction = WeatherAlert.Reflow(alert.Instruction),
    };

    // Many urgent alerts open with a line that holds only a 6-character routing code, such as "FFWGYX".
    private static string? RemoveProductCode(string? description) =>
        description?.Split('\n', 2) is [{ Length: 6 } code, string rest]
        && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c))
            ? rest
            : description;
}

/// <summary>The GeoJSON alert response. Features is required so an error document can't pass for "no alerts".</summary>
internal sealed record AlertCollection(IReadOnlyList<AlertFeature> Features);

internal sealed record AlertFeature(AlertProperties Properties);

internal sealed record AlertProperties
{
    public string? Event { get; init; }

    public string? Status { get; init; }

    public string? Severity { get; init; }

    public string? Urgency { get; init; }

    public DateTimeOffset? Sent { get; init; }

    public DateTimeOffset? Onset { get; init; }

    public DateTimeOffset? Ends { get; init; }

    public string? SenderName { get; init; }

    public string? Description { get; init; }

    public string? Instruction { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(AlertCollection))]
internal sealed partial class AlertJsonContext : JsonSerializerContext;
