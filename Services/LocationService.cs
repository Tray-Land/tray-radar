using Windows.Devices.Geolocation;

namespace TrayRadar.Services;

internal static class LocationService
{
    /// <summary>
    /// Requests the device's current location. Returns null (with a user-facing reason) when
    /// access is denied, the position is unavailable, or the lookup times out.
    /// </summary>
    public static async Task<(double Lat, double Lon)?> TryGetDeviceLocationAsync(TimeSpan timeout, Action<string>? onError = null)
    {
        try
        {
            GeolocationAccessStatus access = await Geolocator.RequestAccessAsync();
            if (access != GeolocationAccessStatus.Allowed)
            {
                onError?.Invoke("Location access is turned off. Enable it in Windows Settings > Privacy & security > Location, or enter a ZIP code.");
                return null;
            }

            Geolocator locator = new() { DesiredAccuracy = PositionAccuracy.Default };
            Geoposition position = await locator
                .GetGeopositionAsync(maximumAge: TimeSpan.FromMinutes(10), timeout: timeout);
            BasicGeoposition p = position.Coordinate.Point.Position;
            return (p.Latitude, p.Longitude);
        }
        catch (Exception)
        {
            onError?.Invoke("Couldn't determine your location. Try again or enter a ZIP code.");
            return null;
        }
    }
}
