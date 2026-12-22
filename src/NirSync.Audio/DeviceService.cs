using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NirSync.Core.Interfaces;
using NirSync.Core.Models;

namespace NirSync.Audio;

/// <summary>
/// Enumerates active Windows audio devices and listens for hot-plug notifications.
/// </summary>
public sealed class DeviceService : IDeviceService, IMMNotificationClient
{
    private readonly MMDeviceEnumerator _enumerator;
    private bool _disposed;

    public event EventHandler? DevicesChanged;

    public DeviceService()
    {
        _enumerator = new MMDeviceEnumerator();
        _enumerator.RegisterEndpointNotificationCallback(this);
    }

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices()
        => Enumerate(DataFlow.Render, AudioDeviceFlow.Render);

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices()
        => Enumerate(DataFlow.Capture, AudioDeviceFlow.Capture);

    public AudioDeviceInfo? GetDefaultRenderDevice()
    {
        try
        {
            using var dev = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return MapDevice(dev, AudioDeviceFlow.Render, dev.ID);
        }
        catch
        {
            return null;
        }
    }

    public AudioDeviceInfo? GetDefaultCaptureDevice()
    {
        try
        {
            using var dev = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            return MapDevice(dev, AudioDeviceFlow.Capture, dev.ID);
        }
        catch
        {
            return null;
        }
    }

    public MMDevice GetDeviceById(string deviceId)
        => _enumerator.GetDevice(deviceId);

    private IReadOnlyList<AudioDeviceInfo> Enumerate(DataFlow flow, AudioDeviceFlow mappedFlow)
    {
        // Own enumerator, so this can run on any thread
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            using var def = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            defaultId = def.ID;
        }
        catch
        {
            // No default endpoint available
        }

        var result = new List<AudioDeviceInfo>();
        var devices = enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active);
        foreach (var dev in devices)
        {
            using (dev)
            {
                result.Add(MapDevice(dev, mappedFlow, defaultId));
            }
        }

        return result
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.IsLikelyHandsFree)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static AudioDeviceInfo MapDevice(MMDevice device, AudioDeviceFlow flow, string? defaultId)
    {
        var sampleRate = 48000;
        var channels = 2;
        try
        {
            using var client = device.AudioClient;
            var fmt = client.MixFormat;
            sampleRate = fmt.SampleRate;
            channels = fmt.Channels;
        }
        catch
        {
            // Some endpoints deny MixFormat query while transitioning
        }

        var name = device.FriendlyName ?? device.ID;
        string? enumName = null;
        try
        {
            enumName = device.DeviceFriendlyName;
        }
        catch
        {
            // Optional property
        }

        var isBt = AudioDeviceClassifier.IsLikelyBluetooth(name, enumName);
        var isHfp = AudioDeviceClassifier.IsLikelyHandsFree(name) ||
                    (isBt && (sampleRate <= 16000 || channels == 1));

        return new AudioDeviceInfo
        {
            Id = device.ID,
            Name = name,
            Flow = flow,
            SampleRate = sampleRate,
            Channels = channels,
            IsDefault = string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase),
            IsBluetooth = isBt,
            IsLikelyHandsFree = isHfp,
            IsVirtualCable = AudioDeviceClassifier.IsVirtualCable(name)
        };
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState)
        => DevicesChanged?.Invoke(this, EventArgs.Empty);

    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId)
        => DevicesChanged?.Invoke(this, EventArgs.Empty);

    void IMMNotificationClient.OnDeviceRemoved(string deviceId)
        => DevicesChanged?.Invoke(this, EventArgs.Empty);

    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        => DevicesChanged?.Invoke(this, EventArgs.Empty);

    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
    {
        // Ignore noisy property updates
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch
        {
            // Ignore shutdown races
        }
        _enumerator.Dispose();
    }
}
