using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Services;

namespace TrayRadar.Controls;

/// <summary>The next few hours at the home location, along the bottom of the flyout.</summary>
public sealed partial class ForecastStrip : UserControl
{
    public ForecastStrip() => InitializeComponent();

    /// <summary>Shows the hours, or hides the strip when there are none.</summary>
    internal void Show(IReadOnlyList<ForecastHour> hours)
    {
        Visibility = hours.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        // Cells are reused, so a routine check doesn't move a screen reader or close a tooltip.
        while (Hours.Children.Count > hours.Count)
        {
            Hours.Children.RemoveAt(Hours.Children.Count - 1);
            Hours.ColumnDefinitions.RemoveAt(Hours.ColumnDefinitions.Count - 1);
        }

        while (Hours.Children.Count < hours.Count)
        {
            ForecastCell cell = new();
            Grid.SetColumn(cell, Hours.Children.Count);
            Hours.ColumnDefinitions.Add(new ColumnDefinition());
            Hours.Children.Add(cell);
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        for (int i = 0; i < hours.Count; i++)
        {
            ((ForecastCell)Hours.Children[i]).Show(hours[i], now);
        }
    }
}
