using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NirSync.App.Controls;

/// <summary>
/// A ruler that slides under a fixed needle, for setting the delay between the two
/// earpieces. Drag or flick it, scroll the wheel, or use the arrow keys.
/// Positive values delay earpiece A, negative values delay earpiece B.
/// </summary>
public sealed class OffsetDial : RangeBase
{
    private const double PixelsPerMs = 7;
    private const double FollowRate = 16;
    private const double FrictionRate = 3.6;
    private const double MinFlickSpeed = 12;      // ms of offset per second
    private const double MaxFlickSpeed = 900;
    private const double FlickWindowSeconds = 0.08; // flick speed is measured over the last moments of a drag
    private const double MinFlickSampleSeconds = 0.012;
    private const double SettledDelta = 0.02;
    private const int FadeSteps = 12;
    private const double LabelSize = 11;

    public static readonly DependencyProperty TickBrushProperty = Register(nameof(TickBrush));
    public static readonly DependencyProperty NeedleBrushProperty = Register(nameof(NeedleBrush));
    public static readonly DependencyProperty PositiveBrushProperty = Register(nameof(PositiveBrush));
    public static readonly DependencyProperty NegativeBrushProperty = Register(nameof(NegativeBrush));

    private readonly FrameClock _clock;
    private readonly Dictionary<int, FormattedText> _labels = [];
    private Brush[] _fadedTicks = [];
    private double _shown;
    private double _exact;      // unrounded value, so slow drags are not lost to rounding
    private double _velocity;
    private double _dragX;
    private readonly Queue<(long Time, double Value)> _dragSamples = new();
    private bool _movingItself;

    static OffsetDial()
    {
        FocusableProperty.OverrideMetadata(typeof(OffsetDial), new FrameworkPropertyMetadata(true));
    }

    public OffsetDial()
    {
        _clock = new FrameClock(Advance);
        Loaded += (_, _) => { _shown = Value; InvalidateVisual(); };
        Unloaded += (_, _) => _clock.Stop();
    }

    public Brush? TickBrush { get => (Brush?)GetValue(TickBrushProperty); set => SetValue(TickBrushProperty, value); }
    public Brush? NeedleBrush { get => (Brush?)GetValue(NeedleBrushProperty); set => SetValue(NeedleBrushProperty, value); }
    public Brush? PositiveBrush { get => (Brush?)GetValue(PositiveBrushProperty); set => SetValue(PositiveBrushProperty, value); }
    public Brush? NegativeBrush { get => (Brush?)GetValue(NegativeBrushProperty); set => SetValue(NegativeBrushProperty, value); }

    private static DependencyProperty Register(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(OffsetDial),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((OffsetDial)d).ClearCaches()));

    private void ClearCaches()
    {
        _labels.Clear();
        _fadedTicks = [];
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ClearCaches();
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RangeBaseAutomationPeer(this);

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (!_movingItself) // a button, a loaded pair, or Auto-Sync took over
        {
            _velocity = 0;
            _exact = newValue;
        }
        if (IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation)
        {
            _clock.Start();
            return;
        }
        _shown = newValue;
        InvalidateVisual();
    }

    private void MoveTo(double value)
    {
        _exact = Math.Clamp(value, Minimum, Maximum);
        _movingItself = true;
        try { SetCurrentValue(ValueProperty, Math.Round(_exact, 1)); }
        finally { _movingItself = false; }
    }

    private void Advance(double seconds)
    {
        if (IsMouseCaptured || _velocity != 0)
        {
            if (_velocity != 0 && !IsMouseCaptured) Coast(seconds);
            _shown = _exact;
        }
        else
        {
            _shown += (Value - _shown) * (1 - Math.Exp(-FollowRate * seconds));
            if (Math.Abs(Value - _shown) < SettledDelta)
            {
                _shown = Value;
                _clock.Stop();
            }
        }
        InvalidateVisual();
    }

    private void Coast(double seconds)
    {
        MoveTo(_exact + _velocity * seconds);
        _velocity *= Math.Exp(-FrictionRate * seconds);
        var hitEnd = _exact <= Minimum || _exact >= Maximum;
        if (hitEnd || Math.Abs(_velocity) < MinFlickSpeed / 4) _velocity = 0;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _velocity = 0;
        _exact = _shown;
        _dragX = e.GetPosition(this).X;
        _dragSamples.Clear();
        _dragSamples.Enqueue((Stopwatch.GetTimestamp(), _exact));
        CaptureMouse();
        _clock.Start();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured) return;

        var x = e.GetPosition(this).X;
        var moved = (_dragX - x) / PixelsPerMs;
        if (moved == 0) return;

        MoveTo(_exact + moved);
        _dragX = x;
        _dragSamples.Enqueue((Stopwatch.GetTimestamp(), _exact));
        DropOldSamples();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;

        // Momentum is a direct result of the drag, so it stays on even with Windows animations off.
        var speed = ReleaseSpeed();
        var flick = Math.Abs(speed) >= MinFlickSpeed ? Math.Clamp(speed, -MaxFlickSpeed, MaxFlickSpeed) : 0;
        ReleaseMouseCapture(); // clears the velocity
        _velocity = flick;
        _clock.Start();
        e.Handled = true;
    }

    private void DropOldSamples()
    {
        while (_dragSamples.Count > 0 && Stopwatch.GetElapsedTime(_dragSamples.Peek().Time).TotalSeconds > FlickWindowSeconds)
            _dragSamples.Dequeue();
    }

    /// <summary>Average speed over the last moments of the drag; zero after holding still.</summary>
    private double ReleaseSpeed()
    {
        DropOldSamples();
        if (_dragSamples.Count < 2) return 0;
        var (time, value) = _dragSamples.Peek();
        var seconds = Stopwatch.GetElapsedTime(time).TotalSeconds;
        return seconds < MinFlickSampleSeconds ? 0 : (_exact - value) / seconds;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _velocity = 0;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Step(e.Delta / (double)Mouse.MouseWheelDeltaForOneLine);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : SmallChange;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left or Key.Down: Step(-fine); break;
            case Key.Right or Key.Up: Step(fine); break;
            case Key.PageDown: Step(-LargeChange); break;
            case Key.PageUp: Step(LargeChange); break;
            case Key.Home: Step(-Value); break;
            default: e.Handled = false; break;
        }
    }

    private void Step(double delta) =>
        SetCurrentValue(ValueProperty, Math.Clamp(Math.Round(Value + delta, 1), Minimum, Maximum));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit area
        if (ActualWidth <= 0 || TickBrush is null) return;

        EnsureFadedTicks();
        var center = ActualWidth / 2;
        var baseline = ActualHeight - LabelSize - 10;
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        DrawTicks(dc, center, baseline);
        DrawSpan(dc, center, baseline);
        dc.DrawRoundedRectangle(NeedleBrush, null, new Rect(center - 1.25, 0, 2.5, baseline + 2), 1.25, 1.25);
        dc.Pop();
    }

    private void DrawTicks(DrawingContext dc, double center, double baseline)
    {
        var reach = center / PixelsPerMs;
        var first = (int)Math.Max(Math.Ceiling(_shown - reach), Minimum);
        var last = (int)Math.Min(Math.Floor(_shown + reach), Maximum);
        for (var ms = first; ms <= last; ms++)
        {
            var x = center + (ms - _shown) * PixelsPerMs;
            var brush = FadeAt(Math.Abs(x - center) / center);
            var height = ms % 10 == 0 ? 24 : ms % 5 == 0 ? 16 : 10;
            dc.DrawRectangle(brush, null, new Rect(x - 0.5, baseline - height, 1, height));
            if (ms % 10 != 0) continue;

            var label = LabelFor(ms);
            dc.PushOpacity(brush.Opacity);
            dc.DrawText(label, new Point(x - label.Width / 2, baseline + 6));
            dc.Pop();
        }
    }

    /// <summary>Colours the stretch between zero and the needle: that is the delay.</summary>
    private void DrawSpan(DrawingContext dc, double center, double baseline)
    {
        var zero = center - _shown * PixelsPerMs;
        var left = Math.Max(Math.Min(zero, center), 0);
        var right = Math.Min(Math.Max(zero, center), ActualWidth);
        if (right - left < 0.5) return;
        var brush = _shown > 0 ? PositiveBrush : NegativeBrush;
        dc.DrawRoundedRectangle(brush, null, new Rect(left, baseline, right - left, 3), 1.5, 1.5);
    }

    private Brush FadeAt(double distance)
    {
        var index = (int)Math.Clamp((1 - distance) * 1.6 * FadeSteps, 0, FadeSteps);
        return _fadedTicks[index];
    }

    private void EnsureFadedTicks()
    {
        if (_fadedTicks.Length > 0) return;
        _fadedTicks = Enumerable.Range(0, FadeSteps + 1).Select(i =>
        {
            var brush = TickBrush!.Clone();
            brush.Opacity = (double)i / FadeSteps;
            brush.Freeze();
            return brush;
        }).ToArray();
    }

    private FormattedText LabelFor(int ms)
    {
        if (_labels.TryGetValue(ms, out var cached)) return cached;
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var text = new FormattedText(Math.Abs(ms).ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, LabelSize, TickBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        _labels[ms] = text;
        return text;
    }
}
