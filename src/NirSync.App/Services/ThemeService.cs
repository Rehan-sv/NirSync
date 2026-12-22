using System.Windows;
using Microsoft.Win32;

namespace NirSync.App.Services;

/// <summary>Follows the Windows light/dark setting, live.</summary>
internal static class ThemeService
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsDark { get; private set; }
    public static event EventHandler? Changed;

    public static void Start()
    {
        Load(ReadIsDark());
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    /// <summary>SystemEvents holds a static reference, so it has to be released on exit.</summary>
    public static void Stop() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;

    private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var isDark = ReadIsDark();
            if (isDark == IsDark) return;
            Load(isDark);
            Changed?.Invoke(null, EventArgs.Empty);
        });
    }

    private static bool ReadIsDark() => Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", 1) is 0;

    private static void Load(bool isDark)
    {
        IsDark = isDark;
        var name = isDark ? "Dark" : "Light";
        // Slot 0 in App.xaml is reserved for the palette.
        System.Windows.Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{name}.xaml")
        };
    }
}
