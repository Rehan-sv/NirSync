using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace NirSync.Audio;

/// <summary>
/// Records a microphone or cable, or what a speaker is playing, by checking for new audio every
/// few milliseconds. It doesn't wait for the driver to signal, because some drivers never do.
/// NAudio's own classes check only every 50 ms, which delivers audio in large lumps.
/// </summary>
public sealed class SourceCapture : IDisposable
{
    private const int CheckEveryMs = 5;
    private const long BufferDuration = 100 * 10_000; // 100 ms, in 100 ns units

    private readonly AudioClient _client;
    private readonly Thread _thread;
    private byte[] _data = [];
    private volatile bool _stopping;
    private bool _started;

    public SourceCapture(MMDevice device, bool loopback)
    {
        _client = device.AudioClient;
        try
        {
            var mix = _client.MixFormat;
            WaveFormat = (mix as WaveFormatExtensible)?.ToStandardWaveFormat() ?? mix;
            _client.Initialize(AudioClientShareMode.Shared,
                loopback ? AudioClientStreamFlags.Loopback : AudioClientStreamFlags.None,
                BufferDuration, 0, mix, Guid.Empty);
        }
        catch
        {
            _client.Dispose();
            throw;
        }
        _thread = new Thread(Record) { IsBackground = true, Name = "Audio capture", Priority = ThreadPriority.Highest };
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>Raised on the capture thread. The buffer is reused once the handler returns.</summary>
    public event EventHandler<WaveInEventArgs>? DataAvailable;

    /// <summary>Raised on the capture thread, with the error if the device failed.</summary>
    public event EventHandler<StoppedEventArgs>? RecordingStopped;

    public void StartRecording()
    {
        _started = true;
        _thread.Start();
    }

    private void Record()
    {
        Exception? failure = null;
        try
        {
            var capture = _client.AudioCaptureClient;
            _client.Start();
            while (!_stopping)
            {
                var bytes = ReadWaiting(capture);
                if (bytes > 0) DataAvailable?.Invoke(this, new WaveInEventArgs(_data, bytes));
                Thread.Sleep(CheckEveryMs);
            }
            _client.Stop();
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        RecordingStopped?.Invoke(this, new StoppedEventArgs(failure));
    }

    /// <summary>Collects everything that has arrived, and returns its size in bytes.</summary>
    private int ReadWaiting(AudioCaptureClient capture)
    {
        var total = 0;
        while (capture.GetNextPacketSize() > 0)
        {
            var source = capture.GetBuffer(out var frames, out var flags);
            var bytes = frames * WaveFormat.BlockAlign;
            if (_data.Length < total + bytes) Array.Resize(ref _data, total + bytes);
            if (flags.HasFlag(AudioClientBufferFlags.Silent)) Array.Clear(_data, total, bytes);
            else Marshal.Copy(source, _data, total, bytes);
            capture.ReleaseBuffer(frames);
            total += bytes;
        }
        return total;
    }

    public void Dispose()
    {
        _stopping = true;
        if (_started && Thread.CurrentThread != _thread) _thread.Join();
        _client.Dispose();
    }
}
