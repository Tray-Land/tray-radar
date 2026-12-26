using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Services;

namespace TrayRadar.Controls;

/// <summary>The full text of one weather alert.</summary>
public sealed partial class AlertCard : UserControl
{
    internal AlertCard(WeatherAlert alert)
    {
        InitializeComponent();

        DateTimeOffset now = DateTimeOffset.Now;
        EventText.Text = alert.Event;
        TimingText.Text = alert.DescribeTiming(now);
        SetText(SourceText, SourceText, alert.DescribeSource(now));
        SetText(DescriptionText, DescriptionText, alert.Description);
        SetText(InstructionText, InstructionPanel, alert.Instruction);
    }

    /// <summary>Fills in <paramref name="block"/>, or hides <paramref name="section"/> when there's no text.</summary>
    private static void SetText(TextBlock block, FrameworkElement section, string? text)
    {
        block.Text = text ?? string.Empty;
        section.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
