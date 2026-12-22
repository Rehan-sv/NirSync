using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace NirSync.App.Services;

/// <summary>
/// Gives a window the Windows 11 acrylic backdrop (the desktop, blurred). Older
/// systems keep an opaque background instead.
/// </summary>
internal static class GlassWindow
{
    private const int FirstBuildWithBackdrops = 22621;
    private const int UseImmersiveDarkMode = 20;
    private const int SystemBackdropType = 38;
    private const int AcrylicBackdrop = 3;

    private static bool HasBackdrops => Environment.OSVersion.Version.Build >= FirstBuildWithBackdrops;

    public static void Attach(Window window)
    {
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SolidWindowBrush");
        if (!HasBackdrops)
        {
            // The custom frame shows the system caption buttons through the glass; without glass they would be hidden.
            WindowChrome.SetWindowChrome(window, null);
        }
        window.SourceInitialized += (_, _) => Apply(window);
        ThemeService.Changed += OnThemeChanged;
        window.Closed += (_, _) => ThemeService.Changed -= OnThemeChanged;

        void OnThemeChanged(object? sender, EventArgs e) => ApplyCaptionTheme(new WindowInteropHelper(window).Handle);
    }

    private static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        ApplyCaptionTheme(handle);

        if (!HasBackdrops) return;
        if (Set(handle, SystemBackdropType, AcrylicBackdrop) != 0) return;
        if (HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target) return;

        target.BackgroundColor = Colors.Transparent;
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "WindowTintBrush");
    }

    private static void ApplyCaptionTheme(IntPtr handle)
    {
        if (handle != IntPtr.Zero) Set(handle, UseImmersiveDarkMode, ThemeService.IsDark ? 1 : 0);
    }

    private static int Set(IntPtr handle, int attribute, int value) =>
        DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
