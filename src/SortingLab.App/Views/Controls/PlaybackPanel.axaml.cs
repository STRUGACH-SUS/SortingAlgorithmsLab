using Avalonia;
using Avalonia.Controls;

namespace SortingLab.App.Views.Controls;

public partial class PlaybackPanel : UserControl
{
    public static readonly StyledProperty<bool> ShowSpeedControlProperty =
        AvaloniaProperty.Register<PlaybackPanel, bool>(nameof(ShowSpeedControl), true);

    public PlaybackPanel()
    {
        InitializeComponent();
        SpeedPanel.IsVisible = ShowSpeedControl;
    }

    public bool ShowSpeedControl
    {
        get => GetValue(ShowSpeedControlProperty);
        set => SetValue(ShowSpeedControlProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowSpeedControlProperty)
        {
            SpeedPanel.IsVisible = change.GetNewValue<bool>();
        }
    }
}
