using System.IO;
using System.Windows;

namespace NirSync.App;

public partial class App : System.Windows.Application
{
    private static readonly string CrashLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NirSync",
        "crash.log");

    private bool _showingError;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogError("UnhandledException", args.ExceptionObject as Exception);
        DispatcherUnhandledException += (_, args) =>
        {
            LogError("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            ShowError(args.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogError("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        Services.ThemeService.Start();
        Exit += (_, _) => Services.ThemeService.Stop();
        base.OnStartup(e);
        Services.LaunchAnimation.Show(() => new Views.MainWindow());
    }

    /// <summary>One message at a time: a repeating error would otherwise bury the app in popups.</summary>
    private void ShowError(Exception exception)
    {
        if (_showingError) return;
        _showingError = true;
        try
        {
            System.Windows.MessageBox.Show(
                $"Unexpected error:\n{exception.Message}\n\nDetails saved to:\n{CrashLogPath}",
                "NirSync Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _showingError = false;
        }
    }

    private static void LogError(string kind, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {kind}: {ex}\n\n");
        }
        catch { }
    }
}
