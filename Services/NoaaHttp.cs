namespace TrayRadar.Services;

/// <summary>The one HTTP client for requests to NOAA and the National Weather Service.</summary>
internal static class NoaaHttp
{
    public static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };

        // api.weather.gov refuses requests that have no user agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayRadar/1.0");
        return client;
    }
}
