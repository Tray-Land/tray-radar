using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Services;

namespace TrayRadar.Controls;

/// <summary>One hour in the <see cref="ForecastStrip"/>: time, temperature and chance of precipitation.</summary>
public sealed partial class ForecastCell : UserControl
{
    public ForecastCell() => InitializeComponent();

    internal void Show(ForecastHour hour, DateTimeOffset now)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        string time = hour.Start <= now ? "Now" : ForecastService.HourLabel(hour.Start.ToLocalTime().DateTime, culture);
        string degrees = Math.Round(hour.Temperature).ToString("0", culture);
        string? chance = hour.PrecipitationChance is { } percent ? (percent / 100.0).ToString("P0", culture) : null;

        TimeText.Text = time;
        TemperatureText.Text = $"{degrees}°";
        ChanceText.Text = chance ?? "–";
        DropIcon.Visibility = chance is null ? Visibility.Collapsed : Visibility.Visible;

        string unit = hour.TemperatureUnit == "C" ? "Celsius" : "Fahrenheit";
        string description = $"{time}: {degrees} degrees {unit}";
        if (chance is not null)
        {
            description += $", {chance} chance of precipitation";
        }

        if (hour.Summary.Length > 0)
        {
            description += $", {hour.Summary}";
        }

        AutomationProperties.SetName(TimeText, description);
        ToolTipService.SetToolTip(Panel, description);
    }
}
