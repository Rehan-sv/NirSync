using System.Windows;
using System.Windows.Media;

namespace NirSync.App.Controls;

/// <summary>
/// Thin live level bar. The engine reports 20 times a second; this eases between
/// reports on every frame (fast attack, slow release) so it never steps.
/// </summary>
public sealed class LevelMeter : FrameworkElement
{
    private const double AttackRate = 38;
    private const double ReleaseRate = 9;
    private const double SettledDelta = 0.05;

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0.0, (d, _) => ((LevelMeter)d).OnLevelChanged()));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(LevelMeter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(LevelMeter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly FrameClock _clock;
    private double _shown;

    public LevelMeter()
    {
        _clock = new FrameClock(Advance);
        Unloaded += (_, _) => _clock.Stop();
        IsVisibleChanged += (_, _) => OnLevelChanged();
    }

    /// <summary>Level from 0 to 100.</summary>
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    private void OnLevelChanged()
    {
        if (IsVisible) _clock.Start();
        else _clock.Stop();
    }

    private void Advance(double seconds)
    {
        var rate = Level > _shown ? AttackRate : ReleaseRate;
        _shown += (Level - _shown) * (1 - Math.Exp(-rate * seconds));
        if (Math.Abs(Level - _shown) < SettledDelta)
        {
            _shown = Level;
            _clock.Stop();
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var radius = ActualHeight / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(RenderSize), radius, radius);
        var width = ActualWidth * Math.Clamp(_shown / 100.0, 0, 1);
        if (width < 0.5) return;
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize), radius, radius));
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, width, ActualHeight), radius, radius);
        dc.Pop();
    }
}
