using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NirSync.Core.Models;

namespace NirSync.App.Views;

/// <summary>Device, level, volume and balance for one listener.</summary>
public partial class EarpieceView : UserControl
{
    public static readonly DependencyProperty TitleProperty = Register<string>(nameof(Title), string.Empty);
    public static readonly DependencyProperty AccentProperty = Register<Brush?>(nameof(Accent), null);
    public static readonly DependencyProperty VolumeFillProperty = Register<Brush?>(nameof(VolumeFill), null);
    public static readonly DependencyProperty SelectedDeviceProperty = Register<AudioDeviceInfo?>(nameof(SelectedDevice), null);
    public static readonly DependencyProperty LevelProperty = Register(nameof(Level), 0.0);
    public static readonly DependencyProperty VolumeProperty = Register(nameof(Volume), 100.0);
    public static readonly DependencyProperty IsMutedProperty = Register(nameof(IsMuted), false);
    public static readonly DependencyProperty BalanceProperty = Register(nameof(Balance), 0.0);

    public EarpieceView() => InitializeComponent();

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public Brush? Accent { get => (Brush?)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush? VolumeFill { get => (Brush?)GetValue(VolumeFillProperty); set => SetValue(VolumeFillProperty, value); }
    public AudioDeviceInfo? SelectedDevice { get => (AudioDeviceInfo?)GetValue(SelectedDeviceProperty); set => SetValue(SelectedDeviceProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public double Volume { get => (double)GetValue(VolumeProperty); set => SetValue(VolumeProperty, value); }
    public bool IsMuted { get => (bool)GetValue(IsMutedProperty); set => SetValue(IsMutedProperty, value); }
    public double Balance { get => (double)GetValue(BalanceProperty); set => SetValue(BalanceProperty, value); }

    private static DependencyProperty Register<T>(string name, T defaultValue) => DependencyProperty.Register(
        name, typeof(T), typeof(EarpieceView), new PropertyMetadata(defaultValue));
}
