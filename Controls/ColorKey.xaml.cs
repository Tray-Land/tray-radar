using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TrayRadar.Services;

namespace TrayRadar.Controls;

/// <summary>Explains the radar's colors for the current <see cref="RadarView"/>.</summary>
public sealed partial class ColorKey : UserControl
{
    public ColorKey()
    {
        InitializeComponent();
    }

    /// <summary>Shows the key for <paramref name="view"/>.</summary>
    public void Show(RadarView view)
    {
        bool showsType = view == RadarView.PrecipitationType;
        StrengthKey.Visibility = showsType ? Visibility.Collapsed : Visibility.Visible;
        PrecipitationTypeKey.Visibility = showsType ? Visibility.Visible : Visibility.Collapsed;
    }
}
