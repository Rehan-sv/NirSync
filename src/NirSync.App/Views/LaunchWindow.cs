using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NirSync.App.Controls;
using NirSync.Core.Services;

namespace NirSync.App.Views;

/// <summary>
/// The opening animation: the app icon springs in, then grows into the shape of the main window.
/// It has its own thread, so it stays smooth while the main window is still loading.
/// </summary>
internal sealed class LaunchWindow : Window
{
    private const double Room = 48; // space around the main window, so the shapes can differ slightly
    private const double IconSize = 128;
    private const double IconMargin = IconSize / 16; // the picture has a clear edge around the icon
    private const double IconCorner = 26;
    private const double WindowCorner = 8;
    private const double MinIconSeconds = 0.55;
    private const double GrowSeconds = 0.34;
    private const double FadeSeconds = 0.2;
    private const int ExtendedStyle = -20;
    private const int ClickThrough = 0x20;
    private const int NeverActivate = 0x08000000;

    private readonly Brush _card;
    private readonly BitmapImage _icon;
    private readonly FrameClock _clock;
    private double _time;
    private Rect? _targetPixels;
    private Rect _target;
    private double? _growStart;
    private double? _fadeStart;
    private Action? _onCovered;

    private LaunchWindow(Size mainWindowSize, Brush card)
    {
        _card = card;
        _icon = new BitmapImage(new Uri("pack://application:,,,/Assets/nirsync.png"));
        _clock = new FrameClock(OnFrame);
        Width = mainWindowSize.Width + 2 * Room;
        Height = mainWindowSize.Height + 2 * Room;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        IsHitTestVisible = false;
        Loaded += (_, _) => _clock.Start();
        Closed += (_, _) =>
        {
            _clock.Stop();
            Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        };
    }

    /// <summary>Shows the icon and returns once the window exists. Call from the main thread.</summary>
    public static LaunchWindow Open(Size mainWindowSize, Brush card)
    {
        var frozenCard = (Brush)card.GetCurrentValueAsFrozen();
        var opened = new TaskCompletionSource<LaunchWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var window = new LaunchWindow(mainWindowSize, frozenCard);
                window.Dispatcher.UnhandledException += (_, e) =>
                {
                    // Only the animation is lost: the main window shows itself after a short wait
                    System.Diagnostics.Trace.TraceWarning($"Opening animation stopped: {e.Exception}");
                    e.Handled = true;
                    window.Close();
                };
                window.Show();
                opened.SetResult(window);
            }
            catch (Exception ex)
            {
                opened.SetException(ex);
                return;
            }
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Launch animation" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return opened.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Grows into <paramref name="screenPixels"/>, then calls <paramref name="onCovered"/> on this
    /// window's thread and fades away. Safe to call from any thread.
    /// </summary>
    public void GrowInto(Rect screenPixels, Action onCovered) => Dispatcher.BeginInvoke(() =>
    {
        _onCovered = onCovered;
        _targetPixels = screenPixels;
    });

    /// <summary>Closes at once. Safe to call from any thread, and more than once.</summary>
    public void Dismiss() => Dispatcher.BeginInvoke(Close);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(handle, ExtendedStyle, GetWindowLong(handle, ExtendedStyle) | ClickThrough | NeverActivate);
    }

    private void OnFrame(double seconds)
    {
        _time += seconds;
        if (_growStart is null && _fadeStart is null && _targetPixels is { } pixels && _time >= MinIconSeconds)
        {
            _target = new Rect(PointFromScreen(pixels.TopLeft), PointFromScreen(pixels.BottomRight));
            // The main window may have opened on another screen, or minimised
            if (new Rect(RenderSize).Contains(_target)) _growStart = _time;
            else FadeAway();
        }
        if (_fadeStart is null && _growStart is { } grow && _time - grow >= GrowSeconds) FadeAway();
        if (_fadeStart is { } fade && _time - fade >= FadeSeconds)
        {
            Close();
            return;
        }
        InvalidateVisual();
    }

    private void FadeAway()
    {
        _fadeStart = _time;
        _onCovered?.Invoke();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var appear = Spring.Progress(_time, response: 0.45, damping: 0.7);
        var grown = _growStart is { } grow ? Spring.Progress(_time - grow, response: 0.3) : 0;
        var visible = _fadeStart is { } fade ? 1 - Math.Clamp((_time - fade) / FadeSeconds, 0, 1) : 1;

        var iconSide = IconSize * (0.6 + 0.4 * appear);
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var iconRect = Around(centre, iconSide, iconSide);

        drawing.PushOpacity(visible * Math.Clamp(_time / 0.15, 0, 1));
        if (grown > 0)
        {
            var card = Between(Rect.Inflate(iconRect, -IconMargin, -IconMargin), _target, grown);
            var corner = IconCorner + (WindowCorner - IconCorner) * grown;
            drawing.DrawRoundedRectangle(_card, null, card, corner, corner);
            var side = iconSide * (1 + 0.35 * grown);
            iconRect = Around(new Point(card.X + card.Width / 2, card.Y + card.Height / 2), side, side);
        }
        drawing.PushOpacity(Math.Clamp(1 - grown * 1.25, 0, 1));
        drawing.DrawImage(_icon, iconRect);
        drawing.Pop();
        drawing.Pop();
    }

    private static Rect Around(Point centre, double width, double height) =>
        new(centre.X - width / 2, centre.Y - height / 2, width, height);

    private static Rect Between(Rect from, Rect to, double amount) => new(
        from.X + (to.X - from.X) * amount,
        from.Y + (to.Y - from.Y) * amount,
        from.Width + (to.Width - from.Width) * amount,
        from.Height + (to.Height - from.Height) * amount);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
}
