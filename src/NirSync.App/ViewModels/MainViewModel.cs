using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NirSync.Audio;
using NirSync.Core.Interfaces;
using NirSync.Core.Models;
using NirSync.Core.Services;
using NirSync.Sync;

namespace NirSync.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceService _deviceService;
    private readonly IAudioEngine _engine;
    private readonly IProfileStore _store;
    private readonly DriftTracker _driftTracker = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DateTime _sessionStartUtc = DateTime.UtcNow;
    private readonly CoalescingRunner _refresh;
    private static readonly TimeSpan EngineCloseTimeout = TimeSpan.FromSeconds(3);
    private Task _engineSwitch = Task.CompletedTask;
    private AudioTelemetry? _lastTelemetry;

    // What the user picked. Kept apart from the current selection, which falls back to
    // another device while the wanted one is disconnected.
    private string? _wantedCaptureId;
    private string? _wantedAId;
    private string? _wantedBId;
    private string? _wantedMicId;
    private bool _selectingAutomatically = true;

    public ObservableCollection<AudioDeviceInfo> RenderDevices { get; } = [];
    public ObservableCollection<AudioDeviceInfo> CaptureDevices { get; } = [];
    public ObservableCollection<PairProfile> Profiles { get; } = [];

    [ObservableProperty] private AudioDeviceInfo? _selectedCaptureDevice;
    [ObservableProperty] private AudioDeviceInfo? _selectedDeviceA;
    [ObservableProperty] private AudioDeviceInfo? _selectedDeviceB;
    [ObservableProperty] private AudioDeviceInfo? _selectedMicDevice;
    [ObservableProperty] private string _newProfileName = string.Empty;

    [ObservableProperty] private bool _useLoopbackCapture = true;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private string _warningBanner = string.Empty;
    [ObservableProperty] private bool _hasWarning;

    // Positive => delay A; Negative => delay B
    [ObservableProperty] private double _offsetMs;
    [ObservableProperty] private double _volumeA = 100;
    [ObservableProperty] private double _volumeB = 100;
    [ObservableProperty] private bool _mutedA;
    [ObservableProperty] private bool _mutedB;
    [ObservableProperty] private double _balanceA;
    [ObservableProperty] private double _balanceB;
    [ObservableProperty] private int _bufferLatencyMs = 60;
    [ObservableProperty] private bool _playOpeningAnimation = true;

    // Telemetry
    [ObservableProperty] private double _levelA;
    [ObservableProperty] private double _levelB;
    [ObservableProperty] private string _addedLatencyText = "60 ms";
    [ObservableProperty] private string _bufferHealthText = "Not running";
    [ObservableProperty] private string _diagnosticText = string.Empty;
    [ObservableProperty] private string _lastSyncSummary = "Not calibrated yet";

    public SyncResult? LastSyncResult { get; private set; }

    /// <summary>True while the devices are being opened, before <see cref="IsRunning"/> turns on.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>The start or stop in progress, or a finished task.</summary>
    public Task EngineSwitch => _engineSwitch;

    public bool HasOffset => Math.Abs(OffsetMs) >= 0.05;
    public bool HasNoProfiles => Profiles.Count == 0;
    public string OffsetMagnitude => Math.Abs(OffsetMs).ToString("F1");
    public string OffsetSummary => !HasOffset
        ? "Both earpieces play at the same time"
        : OffsetMs > 0
            ? "Earpiece A plays later"
            : "Earpiece B plays later";
    public string ToggleButtonText => IsRunning ? "Stop Sync" : "Start Sync";
    public string DriftText => _driftTracker.EstimateDriftPpm() is { } ppm
        ? $"{ppm:+0.0;-0.0;0.0} ppm ({ppm * 0.06:+0.00;-0.00;0.00} ms/min)"
        : "Run Auto-Sync twice, 10 seconds apart";

    public MainViewModel()
    {
        _deviceService = new DeviceService();
        _engine = new DualAudioEngine();
        _store = new JsonProfileStore();
        _refresh = new CoalescingRunner(LoadDevicesAsync);

        _deviceService.DevicesChanged += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _ = RefreshDevicesAsync());

        _engine.TelemetryUpdated += OnTelemetryUpdated;
        _engine.StatusChanged += (_, msg) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StatusText = msg);
        _engine.DeviceLost += (_, msg) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _ = HandleDeviceLostAsync(msg));

        _saveTimer.Tick += (_, _) => SaveNow();
        LoadSavedState();
        RefreshDiagnostics();
        _ = RefreshDevicesAsync();
    }

    partial void OnOffsetMsChanged(double value)
    {
        var clamped = Math.Clamp(value, -500, 500);
        if (Math.Abs(clamped - value) > 0.001)
        {
            OffsetMs = clamped;
            return;
        }

        _engine.DelayAMs = clamped > 0 ? clamped : 0;
        _engine.DelayBMs = clamped < 0 ? -clamped : 0;
        OnPropertyChanged(nameof(HasOffset));
        OnPropertyChanged(nameof(OffsetMagnitude));
        OnPropertyChanged(nameof(OffsetSummary));
        UpdateAddedLatency();
        QueueSave();
    }

    partial void OnVolumeAChanged(double value) { _engine.VolumeA = (float)(value / 100.0); QueueSave(); }
    partial void OnVolumeBChanged(double value) { _engine.VolumeB = (float)(value / 100.0); QueueSave(); }
    partial void OnMutedAChanged(bool value) => _engine.MutedA = value;
    partial void OnMutedBChanged(bool value) => _engine.MutedB = value;
    partial void OnBufferLatencyMsChanged(int value)
    {
        // A running engine keeps its old buffer until restarted, and reports its own latency.
        if (!IsRunning) UpdateAddedLatency();
        QueueSave();
    }
    partial void OnPlayOpeningAnimationChanged(bool value) => QueueSave();
    partial void OnBalanceAChanged(double value) => _engine.BalanceA = (float)(value / 100.0);
    partial void OnBalanceBChanged(double value) => _engine.BalanceB = (float)(value / 100.0);
    partial void OnSelectedDeviceAChanged(AudioDeviceInfo? value) => OnDeviceSelected(value, ref _wantedAId);
    partial void OnSelectedDeviceBChanged(AudioDeviceInfo? value) => OnDeviceSelected(value, ref _wantedBId);
    partial void OnSelectedCaptureDeviceChanged(AudioDeviceInfo? value) => OnDeviceSelected(value, ref _wantedCaptureId);
    partial void OnSelectedMicDeviceChanged(AudioDeviceInfo? value) => OnDeviceSelected(value, ref _wantedMicId);

    private void OnDeviceSelected(AudioDeviceInfo? device, ref string? wantedId)
    {
        if (_selectingAutomatically) return;
        if (device is not null)
        {
            wantedId = device.Id;
            QueueSave();
        }
        EvaluateWarnings();
        RefreshDiagnostics();
    }

    partial void OnIsRunningChanged(bool value) => OnPropertyChanged(nameof(ToggleButtonText));

    [RelayCommand]
    private Task RefreshDevicesAsync() => _refresh.RunAsync();

    /// <summary>Asking Windows about its devices can take most of a second, so it happens off the UI thread.</summary>
    private async Task LoadDevicesAsync()
    {
        try
        {
            var (renders, captures) = await Task.Run(() =>
                (_deviceService.GetRenderDevices(), _deviceService.GetCaptureDevices()));
            ShowDevices(renders, captures);
        }
        catch (Exception ex)
        {
            ShowWarning($"Could not read your audio devices: {ex.Message}");
        }
    }

    private void ShowDevices(IReadOnlyList<AudioDeviceInfo> renders, IReadOnlyList<AudioDeviceInfo> captures)
    {
        // While audio is playing, keep showing the devices it is playing on.
        var captureId = IsRunning ? SelectedCaptureDevice?.Id : _wantedCaptureId;
        var deviceAId = IsRunning ? SelectedDeviceA?.Id : _wantedAId;
        var deviceBId = IsRunning ? SelectedDeviceB?.Id : _wantedBId;
        var micId = IsRunning ? SelectedMicDevice?.Id : _wantedMicId;

        _selectingAutomatically = true;
        try
        {
            ReplaceIfChanged(RenderDevices, renders);
            ReplaceIfChanged(CaptureDevices, captures);

            SelectedCaptureDevice = renders.FirstOrDefault(d => d.Id == captureId)
                ?? renders.FirstOrDefault(d => d.IsVirtualCable)
                ?? renders.FirstOrDefault(d => d.IsDefault)
                ?? renders.FirstOrDefault();

            (SelectedDeviceA, SelectedDeviceB) = EarpiecePicker.Pick(renders, deviceAId, deviceBId);

            SelectedMicDevice = captures.FirstOrDefault(d => d.Id == micId)
                ?? captures.FirstOrDefault(d => !d.IsBluetooth && !d.IsLikelyHandsFree && !d.IsVirtualCable)
                ?? captures.FirstOrDefault();
        }
        finally
        {
            _selectingAutomatically = false;
        }

        EvaluateWarnings();
        RefreshDiagnostics();
    }

    /// <summary>Leaves an unchanged list alone, so an open menu is not rebuilt under the pointer.</summary>
    private static void ReplaceIfChanged(ObservableCollection<AudioDeviceInfo> shown, IReadOnlyList<AudioDeviceInfo> found)
    {
        if (shown.SequenceEqual(found)) return;
        shown.Clear();
        foreach (var device in found) shown.Add(device);
    }

    [RelayCommand]
    private Task ToggleEngineAsync()
    {
        // The tray menu can ask again while a Bluetooth device is still opening
        if (_engineSwitch.IsCompleted) _engineSwitch = IsRunning ? StopEngineAsync() : StartEngineAsync();
        return _engineSwitch;
    }

    private async Task StopEngineAsync()
    {
        ShowStopped("Stopping…");
        await Task.Run(_engine.Stop);
        StatusText = "Stopped";
        BufferHealthText = "Not running";
        UpdateAddedLatency();
        RefreshDiagnostics();
    }

    private async Task HandleDeviceLostAsync(string message)
    {
        ShowStopped(message);
        ShowWarning(message);
        try
        {
            await Task.Run(_engine.Stop);
        }
        catch (Exception ex)
        {
            message = $"{message} ({ex.Message})";
        }
        // Again, because a start that was just finishing may have marked it running
        ShowStopped(message);
        ShowWarning(message);
    }

    private void ShowStopped(string status)
    {
        IsRunning = false;
        LevelA = 0;
        LevelB = 0;
        StatusText = status;
    }

    private async Task StartEngineAsync()
    {
        if (SelectedCaptureDevice is not { } source || SelectedDeviceA is not { } deviceA || SelectedDeviceB is not { } deviceB)
        {
            ShowWarning("Choose an audio source, Earpiece A and Earpiece B first.");
            return;
        }

        if (deviceA.Id == deviceB.Id)
        {
            ShowWarning("Earpiece A and Earpiece B must be two different devices.");
            return;
        }

        StatusText = "Connecting to your earpieces…";
        IsStarting = true;
        try
        {
            ApplyControlsToEngine();
            var (useLoopback, bufferMs) = (UseLoopbackCapture, BufferLatencyMs);
            await Task.Run(() => _engine.Start(source.Id, deviceA.Id, deviceB.Id,
                useLoopbackCapture: useLoopback, bufferLatencyMs: bufferMs));

            ApplyControlsToEngine(); // the controls stay live while the devices open
            IsRunning = _engine.IsRunning;
            EvaluateWarnings();
            QueueSave();
        }
        catch (Exception ex)
        {
            IsRunning = false;
            StatusText = $"Failed to start: {ex.Message}";
            ShowWarning($"Could not start dual output: {ex.Message}");
        }
        finally
        {
            IsStarting = false;
        }
    }

    private void ApplyControlsToEngine()
    {
        _engine.DelayAMs = OffsetMs > 0 ? OffsetMs : 0;
        _engine.DelayBMs = OffsetMs < 0 ? -OffsetMs : 0;
        _engine.VolumeA = (float)(VolumeA / 100.0);
        _engine.VolumeB = (float)(VolumeB / 100.0);
        _engine.MutedA = MutedA;
        _engine.MutedB = MutedB;
        _engine.BalanceA = (float)(BalanceA / 100.0);
        _engine.BalanceB = (float)(BalanceB / 100.0);
    }

    [RelayCommand]
    private void NudgeDelay(string deltaText)
    {
        if (double.TryParse(deltaText, out var delta))
            OffsetMs = Math.Clamp(Math.Round(OffsetMs + delta, 1), -500, 500);
    }

    [RelayCommand]
    private void ResetDelay() => OffsetMs = 0;

    [RelayCommand]
    private void DismissWarning() => HasWarning = false;

    [RelayCommand]
    private void SaveCurrentProfile()
    {
        if (SelectedDeviceA is null || SelectedDeviceB is null)
        {
            ShowWarning("Select both earpieces before saving a profile.");
            return;
        }

        var name = string.IsNullOrWhiteSpace(NewProfileName)
            ? $"{ShortName(SelectedDeviceA.Name)} + {ShortName(SelectedDeviceB.Name)}"
            : NewProfileName.Trim();

        var profile = new PairProfile
        {
            Name = name,
            DeviceAId = SelectedDeviceA.Id,
            DeviceAName = SelectedDeviceA.Name,
            DeviceBId = SelectedDeviceB.Id,
            DeviceBName = SelectedDeviceB.Name,
            DelayAMs = OffsetMs > 0 ? OffsetMs : 0,
            DelayBMs = OffsetMs < 0 ? -OffsetMs : 0,
            VolumeA = (float)(VolumeA / 100.0),
            VolumeB = (float)(VolumeB / 100.0),
            MutedA = MutedA,
            MutedB = MutedB,
            LastSyncedUtc = DateTime.UtcNow
        };

        if (!TryChangeProfiles(() => _store.SaveProfile(profile))) return;
        NewProfileName = string.Empty;
        StatusText = $"Saved '{profile.Name}'";
    }

    [RelayCommand]
    private void LoadProfile(PairProfile profile)
    {
        var deviceA = RenderDevices.FirstOrDefault(d => d.Id == profile.DeviceAId);
        var deviceB = RenderDevices.FirstOrDefault(d => d.Id == profile.DeviceBId);
        if (deviceA is not null) SelectedDeviceA = deviceA;
        if (deviceB is not null) SelectedDeviceB = deviceB;

        OffsetMs = profile.RelativeOffsetMs;
        VolumeA = profile.VolumeA * 100.0;
        VolumeB = profile.VolumeB * 100.0;
        MutedA = profile.MutedA;
        MutedB = profile.MutedB;
        StatusText = $"Loaded '{profile.Name}'";

        var missing = new[] { deviceA is null ? profile.DeviceAName : null, deviceB is null ? profile.DeviceBName : null }
            .Where(name => name is not null)
            .ToList();
        if (missing.Count > 0)
            ShowWarning($"Not connected: {string.Join(" and ", missing)}. Connect it, refresh, then load this pair again.");
    }

    [RelayCommand]
    private void DeleteProfile(PairProfile profile)
    {
        if (TryChangeProfiles(() => _store.DeleteProfile(profile.Id)))
            StatusText = $"Deleted '{profile.Name}'";
    }

    private bool TryChangeProfiles(Action change)
    {
        try
        {
            change();
            ReloadProfiles();
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            ShowWarning($"Couldn't update your saved pairs: {ex.Message}");
            return false;
        }
    }

    [RelayCommand]
    private async Task TestChimesAsync()
    {
        if (SelectedDeviceA is null)
        {
            ShowWarning("Select at least Earpiece A to play a test chime.");
            return;
        }

        StatusText = "Playing test chime on Earpiece A (440 Hz)…";
        try
        {
            var (deviceA, deviceB) = (SelectedDeviceA, SelectedDeviceB);
            await Task.Run(() => CalibrationRunner.PlayTestToneAsync(deviceA.Id, 440.0, 500));
            if (deviceB is not null && deviceB.Id != deviceA.Id)
            {
                StatusText = "Playing test chime on Earpiece B (554 Hz)…";
                await Task.Delay(120);
                await Task.Run(() => CalibrationRunner.PlayTestToneAsync(deviceB.Id, 554.37, 500));
                StatusText = "Test chimes complete — did you hear A then B cleanly?";
            }
            else
            {
                StatusText = "Earpiece A test chime played. Connect a second device for B.";
            }
        }
        catch (Exception ex)
        {
            ShowWarning($"Test chime failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenSoundSettings()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowWarning($"Could not open Windows Sound Settings: {ex.Message}");
        }
    }

    [RelayCommand]
    private void CopyDiagnosticReport()
    {
        RefreshDiagnostics();
        try
        {
            System.Windows.Clipboard.SetText(DiagnosticText);
            StatusText = "Diagnostic report copied to clipboard.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowWarning("Another app is using the clipboard. Try copying again.");
        }
    }

    public void ApplySyncResult(SyncResult result)
    {
        LastSyncResult = result;
        if (!result.Success) return;

        var signedOffset = result.DelayAMs - result.DelayBMs;
        OffsetMs = Math.Clamp(signedOffset, -500, 500);
        LastSyncSummary = $"Skew {result.MeasuredSkewMs:F1} ms • SNR A {result.SnrADb:F0} / B {result.SnrBDb:F0} dB";
        StatusText = result.Message;

        var elapsed = (DateTime.UtcNow - _sessionStartUtc).TotalSeconds;
        _driftTracker.AddMeasurement(elapsed, signedOffset);
        OnPropertyChanged(nameof(DriftText));
        RefreshDiagnostics();
    }

    private void OnTelemetryUpdated(object? sender, AudioTelemetry t)
    {
        _lastTelemetry = t;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (!IsRunning) return; // a report queued just before Stop
            LevelA = Math.Clamp(t.PeakA * 100.0, 0, 100);
            LevelB = Math.Clamp(t.PeakB * 100.0, 0, 100);
            AddedLatencyText = $"{t.TotalAddedLatencyMs:F0} ms";
            BufferHealthText = $"A {t.BufferFillPercentA:F0}% full, {t.UnderrunsA} dropouts\nB {t.BufferFillPercentB:F0}% full, {t.UnderrunsB} dropouts";
        });
    }

    private void EvaluateWarnings()
    {
        var warnings = new List<string>();
        if (SelectedDeviceA?.IsLikelyHandsFree == true || SelectedDeviceB?.IsLikelyHandsFree == true)
            warnings.Add("An earpiece is in call mode, which sounds poor. Pick its stereo entry instead.");
        if (SelectedDeviceA is not null && SelectedDeviceB is not null &&
            SelectedDeviceA.SampleRate != SelectedDeviceB.SampleRate)
            warnings.Add($"Sample rates differ ({SelectedDeviceA.SampleRate} vs {SelectedDeviceB.SampleRate} Hz), so NirSync is converting one of them.");
        if (SelectedMicDevice is not null && (SelectedMicDevice.IsBluetooth || SelectedMicDevice.IsLikelyHandsFree))
            warnings.Add("The Auto-Sync microphone looks like Bluetooth. Pick your laptop's built-in one so your earpieces stay in stereo.");
        if (SelectedCaptureDevice is not null && !SelectedCaptureDevice.IsVirtualCable &&
            (SelectedCaptureDevice.Id == SelectedDeviceA?.Id || SelectedCaptureDevice.Id == SelectedDeviceB?.Id))
            warnings.Add("Your audio source is also one of the earpieces, so NirSync can't delay that one. To adjust both, choose a source that isn't an earpiece, such as VB-Cable.");

        WarningBanner = string.Join("\n", warnings);
        HasWarning = warnings.Count > 0;
    }

    public void ShowWarning(string message)
    {
        WarningBanner = message;
        HasWarning = true;
    }

    private void UpdateAddedLatency()
    {
        AddedLatencyText = $"{BufferLatencyMs + Math.Abs(OffsetMs):F0} ms";
    }

    private void LoadSavedState()
    {
        var settings = _store.LoadSettings();
        OffsetMs = settings.LastDelayAMs - settings.LastDelayBMs;
        VolumeA = Math.Clamp(settings.LastVolumeA * 100.0, 0, 150);
        VolumeB = Math.Clamp(settings.LastVolumeB * 100.0, 0, 150);
        BufferLatencyMs = Math.Clamp(settings.BufferLatencyMs, 20, 200);
        PlayOpeningAnimation = settings.PlayOpeningAnimation;
        _wantedCaptureId = settings.LastCaptureDeviceId;
        _wantedAId = settings.LastDeviceAId;
        _wantedBId = settings.LastDeviceBId;
        _wantedMicId = settings.LastMicDeviceId;
        ReloadProfiles();
    }

    private void ReloadProfiles()
    {
        Profiles.Clear();
        foreach (var p in _store.LoadProfiles())
            Profiles.Add(p);
        OnPropertyChanged(nameof(HasNoProfiles));
    }

    /// <summary>Waits for a drag to settle, so moving the dial does not write to disk every frame.</summary>
    private void QueueSave()
    {
        if (_selectingAutomatically) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            _store.SaveSettings(new AppSettings
            {
                LastCaptureDeviceId = _wantedCaptureId,
                LastDeviceAId = _wantedAId,
                LastDeviceBId = _wantedBId,
                LastMicDeviceId = _wantedMicId,
                LastDelayAMs = OffsetMs > 0 ? OffsetMs : 0,
                LastDelayBMs = OffsetMs < 0 ? -OffsetMs : 0,
                LastVolumeA = (float)(VolumeA / 100.0),
                LastVolumeB = (float)(VolumeB / 100.0),
                BufferLatencyMs = BufferLatencyMs,
                PlayOpeningAnimation = PlayOpeningAnimation
            });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            StatusText = $"Couldn't save your settings: {ex.Message}";
        }
    }

    private void RefreshDiagnostics()
    {
        DiagnosticText = DiagnosticReportBuilder.Build(
            SelectedCaptureDevice,
            SelectedDeviceA,
            SelectedDeviceB,
            SelectedMicDevice,
            LastSyncResult,
            _lastTelemetry,
            _driftTracker.EstimateDriftPpm());
    }

    private static string ShortName(string full)
    {
        var idx = full.IndexOf('(');
        var trimmed = idx > 0 ? full[..idx].Trim() : full.Trim();
        return trimmed.Length > 18 ? trimmed[..18] : trimmed;
    }

    public void Dispose()
    {
        if (_saveTimer.IsEnabled) SaveNow();
        Task.Run(_engine.Dispose).Wait(EngineCloseTimeout); // closed on the kind of thread that opened it
        _deviceService.Dispose();
    }
}
