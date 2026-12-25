using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrayRadar.Services;

/// <summary>One hour of the forecast.</summary>
internal sealed record ForecastHour(
    DateTimeOffset Start,
    DateTimeOffset End,
    double Temperature,
    string TemperatureUnit,
    int? PrecipitationChance,
    string Summary);

/// <summary>
/// Reads the National Weather Service hourly forecast (api.weather.gov, no key needed). A point's
/// address says where its hourly forecast is, and that address holds the hours.
/// </summary>
internal static class ForecastService
{
    /// <summary>
    /// Builds the address that describes a location. For privacy it's rounded to 2 decimal places
    /// (about 1 km), which is finer than the forecast grid.
    /// </summary>
    public static string BuildPointUrl(double lat, double lon) =>
        string.Create(CultureInfo.InvariantCulture, $"https://api.weather.gov/points/{lat:0.##},{lon:0.##}");

    /// <summary>Reads the hourly forecast's address. Throws <see cref="JsonException"/> when there isn't one.</summary>
    public static string ParseHourlyUrl(string json)
    {
        PointResponse response = JsonSerializer.Deserialize(json, ForecastJsonContext.Default.PointResponse)
            ?? throw new JsonException("The point response is empty.");
        return response.Properties.ForecastHourly;
    }

    /// <summary>Reads an hourly forecast. Throws <see cref="JsonException"/> when it isn't one.</summary>
    public static IReadOnlyList<ForecastHour> ParseHours(string json)
    {
        HourlyResponse response = JsonSerializer.Deserialize(json, ForecastJsonContext.Default.HourlyResponse)
            ?? throw new JsonException("The forecast response is empty.");
        return response.Properties.Periods
            .Select(period => new ForecastHour(
                period.StartTime,
                period.EndTime,
                period.Temperature,
                period.TemperatureUnit,
                period.ProbabilityOfPrecipitation?.Value is { } chance ? (int)Math.Round(chance) : null,
                period.ShortForecast ?? string.Empty))
            .OrderBy(hour => hour.Start)
            .ToList();
    }

    /// <summary>Returns the hour in progress and those after it, up to <paramref name="count"/>.</summary>
    public static IReadOnlyList<ForecastHour> SelectHours(IReadOnlyList<ForecastHour> hours, DateTimeOffset now, int count) =>
        hours.Where(hour => hour.End > now).Take(count).ToList();

    /// <summary>Words an hour of the day briefly, on a 12 or 24-hour clock as the culture does.</summary>
    public static string HourLabel(DateTime localTime, CultureInfo culture) =>
        culture.DateTimeFormat.ShortTimePattern.Contains('H', StringComparison.Ordinal)
            ? localTime.ToString("HH:mm", culture)
            : localTime.ToString("h tt", culture);
}

// The properties that must be there are required, so an error document can't pass for a forecast.
internal sealed record PointResponse(PointProperties Properties);

internal sealed record PointProperties(string ForecastHourly);

internal sealed record HourlyResponse(HourlyProperties Properties);

internal sealed record HourlyProperties(IReadOnlyList<HourlyPeriod> Periods);

internal sealed record HourlyPeriod
{
    public required DateTimeOffset StartTime { get; init; }

    public required DateTimeOffset EndTime { get; init; }

    public required double Temperature { get; init; }

    public required string TemperatureUnit { get; init; }

    public PrecipitationProbability? ProbabilityOfPrecipitation { get; init; }

    public string? ShortForecast { get; init; }
}

internal sealed record PrecipitationProbability(double? Value);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(PointResponse))]
[JsonSerializable(typeof(HourlyResponse))]
internal sealed partial class ForecastJsonContext : JsonSerializerContext;
