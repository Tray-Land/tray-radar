using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Controls;
using TrayRadar.Services;

namespace TrayRadar.Views;

/// <summary>The full text of the weather alerts for the home location, shown inside the flyout over the map.</summary>
public sealed partial class AlertsPage : Page
{
    private readonly Action _goBack;

    public AlertsPage(Action goBack)
    {
        _goBack = goBack;
        InitializeComponent();
    }

    /// <summary>Lists the alerts, most serious first (call when the page is shown).</summary>
    internal void OnShown(IReadOnlyList<WeatherAlert> alerts)
    {
        AlertList.Children.Clear();
        foreach (WeatherAlert alert in alerts)
        {
            AlertList.Children.Add(new AlertCard(alert));
        }

        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        BackButton.Focus(FocusState.Programmatic);
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => _goBack();
}
