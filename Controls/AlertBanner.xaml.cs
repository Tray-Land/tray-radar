using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Services;

namespace TrayRadar.Controls;

/// <summary>Shows the most serious weather alert in one bar, and how many more there are.</summary>
public sealed partial class AlertBanner : UserControl
{
    private string? _announced;

    public AlertBanner()
    {
        InitializeComponent();
    }

    /// <summary>Raised when the user asks for the full text of the alerts.</summary>
    public event EventHandler? DetailsRequested;

    /// <summary>Shows the first of <paramref name="alerts"/> (most serious first), or hides the bar when there are none.</summary>
    internal void Show(IReadOnlyList<WeatherAlert> alerts)
    {
        Visibility = alerts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (alerts.Count == 0)
        {
            _announced = null;
            return;
        }

        WeatherAlert top = alerts[0];
        EventText.Text = top.Event;
        SummaryText.Text = top.DescribeTiming(DateTimeOffset.Now) + (alerts.Count - 1) switch
        {
            0 => string.Empty,
            1 => " · 1 more alert",
            int others => $" · {others} more alerts",
        };
        VisualStateManager.GoToState(this, StateFor(top.Severity), useTransitions: false);

        string name = $"Weather alert for your location: {top.Event}. {SummaryText.Text}";
        AutomationProperties.SetName(DetailsButton, name);
        Announce(name);
    }

    private static string StateFor(AlertSeverity severity) => severity switch
    {
        AlertSeverity.Extreme or AlertSeverity.Severe => nameof(Critical),
        AlertSeverity.Moderate => nameof(Caution),
        _ => nameof(Informational),
    };

    // An InfoBar tells screen readers when it opens; a plain button has to do that itself.
    private void Announce(string text)
    {
        if (text != _announced)
        {
            _announced = text;
            FrameworkElementAutomationPeer.CreatePeerForElement(DetailsButton).RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, text, "WeatherAlert");
        }
    }

    private void DetailsButton_Click(object sender, RoutedEventArgs e) => DetailsRequested?.Invoke(this, EventArgs.Empty);
}
