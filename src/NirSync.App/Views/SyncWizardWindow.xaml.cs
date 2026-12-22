using System.Windows;
using System.Windows.Media;
using NirSync.App.ViewModels;
using NirSync.Audio;
using NirSync.Core.Models;

namespace NirSync.App.Views;

public partial class SyncWizardWindow : Window
{
    private readonly MainViewModel _mainVm;
    private CancellationTokenSource? _cts;
    private bool _running;

    public SyncWizardWindow(MainViewModel mainVm)
    {
        InitializeComponent();
        Services.GlassWindow.Attach(this);
        _mainVm = mainVm;

        MicCombo.ItemsSource = _mainVm.CaptureDevices;
        MicCombo.SelectedItem = _mainVm.SelectedMicDevice;
        MicCombo.SelectionChanged += (_, _) => UpdateMicWarning();
        UpdateMicWarning();
    }

    private void UpdateMicWarning()
    {
        if (MicCombo.SelectedItem is AudioDeviceInfo mic && (mic.IsBluetooth || mic.IsLikelyHandsFree))
        {
            MicWarning.Text = "This is a Bluetooth microphone. Using it drops your earpieces to call quality, so pick your laptop's built-in one.";
            MicWarning.Visibility = Visibility.Visible;
        }
        else
        {
            MicWarning.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnStartClick(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            _cts?.Cancel();
            return;
        }

        if (_mainVm.SelectedDeviceA is not { } deviceA || _mainVm.SelectedDeviceB is not { } deviceB || MicCombo.SelectedItem is not AudioDeviceInfo mic)
        {
            ShowResult("Choose Earpiece A, Earpiece B and a microphone first.", "WarningBrush");
            return;
        }

        _mainVm.SelectedMicDevice = mic;
        _running = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        StartBtn.Content = "Stop";
        ResultBanner.Visibility = Visibility.Collapsed;
        CancelBtn.IsEnabled = false;
        MicCombo.IsEnabled = false;

        // Pause dual engine briefly if active so chirps play cleanly without system audio
        var wasRunning = false;
        try
        {
            await _mainVm.EngineSwitch; // it may still be connecting
            wasRunning = _mainVm.IsRunning;
            if (wasRunning)
                await _mainVm.ToggleEngineCommand.ExecuteAsync(null);

            var runner = new CalibrationRunner();
            var progress = new Progress<CalibrationProgress>(p =>
            {
                StageLabel.Text = p.Stage switch
                {
                    CalibrationStage.MeasuringNoise => "Step 1 of 3: listening to the room",
                    CalibrationStage.MeasuringDeviceA => "Step 2 of 3: Earpiece A",
                    CalibrationStage.MeasuringDeviceB => "Step 3 of 3: Earpiece B",
                    CalibrationStage.Computing => "Working out the delay",
                    CalibrationStage.Completed => "In sync",
                    CalibrationStage.Failed => "That didn't work",
                    _ => "Calibrating…"
                };
                StatusDetail.Text = p.Message;
                SyncProgress.Value = p.ProgressFraction * 100.0;
                MetricsText.Text = $"Room noise {p.AmbientNoiseDb:F1} dBFS" +
                    (p.LastSnrDb > 0 ? $", signal {p.LastSnrDb:F1} dB" : string.Empty);
            });

            var result = await Task.Run(() => runner.RunCalibrationAsync(
                deviceA.Id,
                deviceB.Id,
                mic.Id,
                trialsPerDevice: 4,
                progress: progress,
                cancellationToken: token));

            if (result.Success)
            {
                _mainVm.ApplySyncResult(result);
                ShowResult(
                    $"{result.Message}\n" +
                    $"Arrival A: {result.ArrivalAMs:F1} ms (SNR {result.SnrADb:F1} dB, {result.ValidTrialsA} trials)  |  " +
                    $"Arrival B: {result.ArrivalBMs:F1} ms (SNR {result.SnrBDb:F1} dB, {result.ValidTrialsB} trials)", "SuccessBrush");
            }
            else
            {
                ShowResult(result.Message, "WarningBrush");
            }
        }
        catch (OperationCanceledException)
        {
            StageLabel.Text = "Cancelled";
        }
        catch (Exception ex)
        {
            StageLabel.Text = "Error";
            ShowResult(ex.Message, "DangerBrush");
        }
        finally
        {
            if (wasRunning && !_mainVm.IsRunning)
                await _mainVm.ToggleEngineCommand.ExecuteAsync(null);

            _running = false;
            _cts?.Dispose();
            _cts = null;
            StartBtn.Content = "Run Again";
            CancelBtn.IsEnabled = true;
            MicCombo.IsEnabled = true;
        }
    }

    private void ShowResult(string message, string brushKey)
    {
        ResultBanner.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brushKey);
        ResultBanner.Text = message;
        ResultBanner.Visibility = Visibility.Visible;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }
}
