using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NirSync.App.Views;
using NirSync.Core.Services;

namespace NirSync.App.Services;

/// <summary>
/// Opens the main window out of the app icon. The window loads hidden, and appears once the
/// icon has grown to its size. People can turn this off in Settings.
/// </summary>
internal static class LaunchAnimation
{
    private const int Cloak = 13;
    private static readonly Size MainWindowSize = new(900, 668);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(3);
    private static readonly Duration SettleTime = TimeSpan.FromSeconds(0.5);

    public static void Show(Func<Window> createWindow)
    {
        var launch = new JsonProfileStore().LoadSettings().PlayOpeningAnimation ? TryOpen() : null;
        try
        {
            var window = createWindow();
            if (launch is not null) Connect(launch, window);
            window.Show();
        }
        catch
        {
            launch?.Dismiss();
            throw;
        }
    }

    /// <summary>The app has to open even if its animation can't.</summary>
    private static LaunchWindow? TryOpen()
    {
        try
        {
            return LaunchWindow.Open(MainWindowSize, (Brush)System.Windows.Application.Current.FindResource("SolidWindowBrush"));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"Opening animation skipped: {ex.Message}");
            return null;
        }
    }

    private static void Connect(LaunchWindow launch, Window window)
    {
        var shown = false;
        // The window must appear even if the animation never gets that far
        var fallback = new DispatcherTimer { Interval = LongestWait };
        fallback.Tick += (_, _) => Reveal();

        window.SourceInitialized += (_, _) =>
        {
            SetCloak(window, true);
            fallback.Start();
        };
        window.Closed += (_, _) =>
        {
            fallback.Stop();
            launch.Dismiss();
        };
        window.ContentRendered += (_, _) =>
        {
            if (shown) return;
            var frame = new Rect(window.PointToScreen(new Point()),
                window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight)));
            ((UIElement)window.Content).Opacity = 0;
            launch.GrowInto(frame, onCovered: () => window.Dispatcher.BeginInvoke(Reveal));
        };

        void Reveal()
        {
            fallback.Stop();
            if (shown) return;
            shown = true;
            SetCloak(window, false);
            Settle((UIElement)window.Content);
        }
    }

    /// <summary>Fades the page in while it grows the last few percent into place.</summary>
    private static void Settle(UIElement content)
    {
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var scale = new ScaleTransform(1, 1);
        content.RenderTransformOrigin = new Point(0.5, 0.5);
        content.RenderTransform = scale;

        var grow = new DoubleAnimation(0.96, 1, SettleTime) { EasingFunction = ease };
        grow.Completed += (_, _) => content.RenderTransform = Transform.Identity;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow.Clone());
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

        content.Opacity = 1;
        content.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, SettleTime) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>A cloaked window loads and draws as usual, but Windows doesn't show it.</summary>
    private static void SetCloak(Window window, bool hidden)
    {
        var value = hidden ? 1 : 0;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, Cloak, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
