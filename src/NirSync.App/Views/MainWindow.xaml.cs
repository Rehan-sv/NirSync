using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using NirSync.App.Services;
using NirSync.App.ViewModels;
using NirSync.Core.Models;

namespace NirSync.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly TrayService _tray;
    private bool _forceExit;

    public MainWindow()
    {
        InitializeComponent();
        GlassWindow.Attach(this);
        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _tray = new TrayService(
            this,
            toggleEngine: () => Dispatcher.Invoke(() => _viewModel.ToggleEngineCommand.Execute(null)),
            exitApp: () =>
            {
                _forceExit = true;
                Dispatcher.Invoke(Close);
            });
    }

    private void OnOpenSyncWizardClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedDeviceA is null || _viewModel.SelectedDeviceB is null)
        {
            _viewModel.ShowWarning("Choose Earpiece A and Earpiece B before running Auto-Sync.");
            return;
        }

        var wizard = new SyncWizardWindow(_viewModel) { Owner = this };
        wizard.ShowDialog();
    }

    private void OnOpenGuideClick(object sender, RoutedEventArgs e)
    {
        var guide = new QuickGuideWindow { Owner = this };
        guide.ShowDialog();
    }

    private void OnPairClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PairProfile pair }) return;
        PairsToggle.IsChecked = false;
        _viewModel.LoadProfileCommand.Execute(pair);
    }

    /// <summary>Moves keyboard focus into a popover as it opens.</summary>
    private void OnPopoverOpened(object? sender, EventArgs e)
    {
        if (sender is Popup { Child: { } content })
            content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape) return;
        var open = new[] { PairsToggle, SettingsToggle }.FirstOrDefault(toggle => toggle.IsChecked == true);
        if (open is null) return;
        open.IsChecked = false;
        open.Focus();
        e.Handled = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceExit && (_viewModel.IsRunning || _viewModel.IsStarting))
        {
            e.Cancel = true;
            Hide();
            _tray.ShowBalloon("NirSync still syncing", "Double-click the tray icon to reopen or Exit.");
            return;
        }

        _tray.Dispose();
        _viewModel.Dispose();
        base.OnClosing(e);
    }
}
