using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NirSync.App.Controls;

/// <summary>
/// Slider you can press anywhere and keep dragging. The stock Slider either pages
/// or jumps on a track press, and then ignores the rest of the drag.
/// </summary>
public class DragSlider : Slider
{
    public static readonly DependencyProperty KnobWidthProperty = DependencyProperty.Register(
        nameof(KnobWidth), typeof(double), typeof(DragSlider), new PropertyMetadata(0.0));

    public static readonly DependencyProperty ResetValueProperty = DependencyProperty.Register(
        nameof(ResetValue), typeof(double), typeof(DragSlider), new PropertyMetadata(double.NaN));

    public double KnobWidth { get => (double)GetValue(KnobWidthProperty); set => SetValue(KnobWidthProperty, value); }

    /// <summary>Value restored by a double-click; NaN turns that off.</summary>
    public double ResetValue { get => (double)GetValue(ResetValueProperty); set => SetValue(ResetValueProperty, value); }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        if (e.ClickCount == 2 && !double.IsNaN(ResetValue))
        {
            SetCurrentValue(ValueProperty, ResetValue);
            return;
        }
        CaptureMouse();
        MoveTo(e.GetPosition(this).X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) MoveTo(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void MoveTo(double x)
    {
        var travel = ActualWidth - KnobWidth;
        if (travel <= 0) return;
        var fraction = Math.Clamp((x - KnobWidth / 2) / travel, 0, 1);
        var value = Minimum + fraction * (Maximum - Minimum);
        var step = IsSnapToTickEnabled && TickFrequency > 0 ? TickFrequency : 1;
        SetCurrentValue(ValueProperty, Math.Clamp(Math.Round(value / step) * step, Minimum, Maximum));
    }
}

/// <summary>Thick capsule slider that fills from the left, used for volume.</summary>
public sealed class CapsuleSlider : DragSlider
{
    /// <summary>100% sits at this value; past it the engine boosts the signal.</summary>
    private const double UnityValue = 100;

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(CapsuleSlider),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(
        nameof(Mark), typeof(Brush), typeof(CapsuleSlider),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        var radius = ActualHeight / 2;
        var range = Maximum - Minimum;
        if (range <= 0) return;

        dc.PushClip(new RectangleGeometry(bounds, radius, radius));
        dc.DrawRectangle(Background, null, bounds);
        dc.DrawRectangle(Fill, null, new Rect(0, 0, ActualWidth * (Value - Minimum) / range, ActualHeight));
        if (Maximum > UnityValue)
        {
            var x = Math.Round(ActualWidth * (UnityValue - Minimum) / range);
            dc.DrawRectangle(Mark, null, new Rect(x, ActualHeight * 0.3, 1, ActualHeight * 0.4));
        }
        dc.Pop();
    }
}
