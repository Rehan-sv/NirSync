using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NirSync.Core.Interfaces;
using NirSync.Core.Models;

namespace NirSync.Audio;

/// <summary>
/// Captures one Windows audio source (loopback or virtual cable capture) and streams
/// synchronized copies to two output devices with independent delay, volume, mute, balance,
/// soft limiting, resampling, and live telemetry.
/// </summary>
public sealed class DualAudioEngine : IAudioEngine
{
    private readonly object _lifecycleLock = new();
    private WasapiCapture? _capture;
    private OutputBranch? _branchA;
    private OutputBranch? _branchB;
    private Timer? _telemetryTimer;
    private MMDeviceEnumerator? _enumerator;
    private int _captureSampleRate = 48000;
    private int _bufferLatencyMs = 60;
    private float[] _captureScratch = [];
    private float[] _stereoScratch = [];
    private bool _bypassBranchA;
    private bool _bypassBranchB;
    private bool _disposed;

    private double _delayAMs;
    private double _delayBMs;
    private float _volumeA = 1.0f;
    private float _volumeB = 1.0f;
    private bool _mutedA;
    private bool _mutedB;
    private float _balanceA;
    private float _balanceB;

    public bool IsRunning { get; private set; }

    public double DelayAMs
    {
        get => _delayAMs;
        set
        {
            _delayAMs = Math.Clamp(value, 0, 1500);
            if (_branchA is { } branch) branch.DelayLine.DelayMs = _delayAMs;
        }
    }

    public double DelayBMs
    {
        get => _delayBMs;
        set
        {
            _delayBMs = Math.Clamp(value, 0, 1500);
            if (_branchB is { } branch) branch.DelayLine.DelayMs = _delayBMs;
        }
    }

    public float VolumeA
    {
        get => _volumeA;
        set { _volumeA = Math.Clamp(value, 0f, 1.5f); if (_branchA is { } branch) branch.Volume = _volumeA; }
    }

    public float VolumeB
    {
        get => _volumeB;
        set { _volumeB = Math.Clamp(value, 0f, 1.5f); if (_branchB is { } branch) branch.Volume = _volumeB; }
    }

    public bool MutedA
    {
        get => _mutedA;
        set { _mutedA = value; if (_branchA is { } branch) branch.Muted = _mutedA || _bypassBranchA; }
    }

    public bool MutedB
    {
        get => _mutedB;
        set { _mutedB = value; if (_branchB is { } branch) branch.Muted = _mutedB || _bypassBranchB; }
    }

    public float BalanceA
    {
        get => _balanceA;
        set { _balanceA = Math.Clamp(value, -1f, 1f); if (_branchA is { } branch) branch.Balance = _balanceA; }
    }

    public float BalanceB
    {
        get => _balanceB;
        set { _balanceB = Math.Clamp(value, -1f, 1f); if (_branchB is { } branch) branch.Balance = _balanceB; }
    }

    public event EventHandler<AudioTelemetry>? TelemetryUpdated;
    public event EventHandler<string>? StatusChanged;
    public event EventHandler<string>? DeviceLost;

    public void Start(string captureDeviceId, string deviceAId, string deviceBId, bool useLoopbackCapture = true, int bufferLatencyMs = 60)
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            StopInternal();

            if (string.Equals(deviceAId, deviceBId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Earpiece A and Earpiece B must be two different output devices.");

            _bufferLatencyMs = Math.Clamp(bufferLatencyMs, 20, 200);
            _enumerator = new MMDeviceEnumerator();

            try
            {
                var captureDevice = _enumerator.GetDevice(captureDeviceId);
                var devA = _enumerator.GetDevice(deviceAId);
                var devB = _enumerator.GetDevice(deviceBId);

                _capture = useLoopbackCapture
                    ? new EventLoopbackCapture(captureDevice)
                    : new WasapiCapture(captureDevice, useEventSync: true);

                // Prevent screeching loopback feedback if capture source equals one of the target outputs
                _bypassBranchA = useLoopbackCapture && string.Equals(captureDeviceId, deviceAId, StringComparison.OrdinalIgnoreCase);
                _bypassBranchB = useLoopbackCapture && string.Equals(captureDeviceId, deviceBId, StringComparison.OrdinalIgnoreCase);

                var srcFormat = _capture.WaveFormat;
                _captureSampleRate = srcFormat.SampleRate;

                _branchA = new OutputBranch("Earpiece A", devA, _captureSampleRate, _bufferLatencyMs)
                {
                    Volume = _volumeA,
                    Muted = _mutedA || _bypassBranchA,
                    Balance = _balanceA
                };
                _branchA.DelayLine.DelayMs = _delayAMs;

                _branchB = new OutputBranch("Earpiece B", devB, _captureSampleRate, _bufferLatencyMs)
                {
                    Volume = _volumeB,
                    Muted = _mutedB || _bypassBranchB,
                    Balance = _balanceB
                };
                _branchB.DelayLine.DelayMs = _delayBMs;

                _branchA.PlaybackStopped += (_, args) => HandleBranchStopped("Earpiece A", args);
                _branchB.PlaybackStopped += (_, args) => HandleBranchStopped("Earpiece B", args);

                _capture.DataAvailable += OnCaptureDataAvailable;
                _capture.RecordingStopped += (_, args) =>
                {
                    if (args.Exception is not null && IsRunning)
                        DeviceLost?.Invoke(this, $"Capture device stopped: {args.Exception.Message}");
                };

                if (!_bypassBranchA) _branchA.Start();
                if (!_bypassBranchB) _branchB.Start();
                _capture.StartRecording();

                _telemetryTimer = new Timer(EmitTelemetry, null, 50, 50);
                IsRunning = true;
                var modeNote = _bypassBranchA
                    ? " (mirroring directly to B — no feedback!)"
                    : _bypassBranchB
                        ? " (mirroring directly to A — no feedback!)"
                        : string.Empty;
                StatusChanged?.Invoke(this, $"Streaming live ({_captureSampleRate} Hz, {_bufferLatencyMs} ms){modeNote}");
            }
            catch
            {
                StopInternal();
                throw;
            }
        }
    }

    public void Stop()
    {
        lock (_lifecycleLock)
        {
            if (!IsRunning) return;
            StopInternal();
            StatusChanged?.Invoke(this, "Stopped.");
        }
    }

    private void OnCaptureDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || _capture is null) return;

        var format = _capture.WaveFormat;
        var floatCount = ConvertToFloat(e.Buffer, e.BytesRecorded, format, ref _captureScratch);
        if (floatCount <= 0) return;

        var channels = Math.Max(1, format.Channels);
        var frames = floatCount / channels;
        var stereoCount = frames * 2;
        if (_stereoScratch.Length < stereoCount)
            _stereoScratch = new float[stereoCount];

        // Downmix/upmix source cleanly to interleaved stereo
        if (channels == 1)
        {
            for (var i = 0; i < frames; i++)
            {
                var s = _captureScratch[i];
                _stereoScratch[i * 2] = s;
                _stereoScratch[i * 2 + 1] = s;
            }
        }
        else if (channels == 2)
        {
            Array.Copy(_captureScratch, _stereoScratch, stereoCount);
        }
        else
        {
            for (var i = 0; i < frames; i++)
            {
                _stereoScratch[i * 2] = _captureScratch[i * channels];
                _stereoScratch[i * 2 + 1] = _captureScratch[i * channels + 1];
            }
        }

        var span = _stereoScratch.AsSpan(0, stereoCount);
        if (!_bypassBranchA) _branchA?.Write(span);
        if (!_bypassBranchB) _branchB?.Write(span);
    }

    private static int ConvertToFloat(byte[] buffer, int bytesRecorded, WaveFormat format, ref float[] target)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            var count = bytesRecorded / 4;
            if (target.Length < count) target = new float[count];
            Buffer.BlockCopy(buffer, 0, target, 0, count * 4);
            return count;
        }

        if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
        {
            var count = bytesRecorded / 2;
            if (target.Length < count) target = new float[count];
            var shorts = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, count * 2));
            for (var i = 0; i < count; i++)
                target[i] = shorts[i] / 32768f;
            return count;
        }

        if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 32)
        {
            var count = bytesRecorded / 4;
            if (target.Length < count) target = new float[count];
            var ints = MemoryMarshal.Cast<byte, int>(buffer.AsSpan(0, count * 4));
            for (var i = 0; i < count; i++)
                target[i] = ints[i] / 2147483648f;
            return count;
        }

        if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 24)
        {
            var count = bytesRecorded / 3;
            if (target.Length < count) target = new float[count];
            for (var i = 0; i < count; i++)
            {
                var idx = i * 3;
                var val = (buffer[idx + 2] << 24 | buffer[idx + 1] << 16 | buffer[idx] << 8) >> 8;
                target[i] = val / 8388608f;
            }
            return count;
        }

        return 0;
    }

    private void HandleBranchStopped(string label, StoppedEventArgs args)
    {
        if (args.Exception is not null && IsRunning)
            DeviceLost?.Invoke(this, $"{label} disconnected: {args.Exception.Message}");
    }

    private void EmitTelemetry(object? state)
    {
        if (!IsRunning || _branchA is not { } branchA || _branchB is not { } branchB) return;

        var addedLatency = _bufferLatencyMs + Math.Max(_delayAMs, _delayBMs);
        TelemetryUpdated?.Invoke(this, new AudioTelemetry(
            PeakA: branchA.ConsumePeak(),
            PeakB: branchB.ConsumePeak(),
            RmsA: branchA.ConsumeRms(),
            RmsB: branchB.ConsumeRms(),
            TotalAddedLatencyMs: addedLatency,
            BufferFillPercentA: branchA.RingBuffer.FillPercent,
            BufferFillPercentB: branchB.RingBuffer.FillPercent,
            UnderrunsA: branchA.Dropouts,
            UnderrunsB: branchB.Dropouts));
    }

    private void StopInternal()
    {
        IsRunning = false;

        _telemetryTimer?.Dispose();
        _telemetryTimer = null;

        if (_capture is not null)
        {
            _capture.DataAvailable -= OnCaptureDataAvailable;
            try { _capture.StopRecording(); } catch { }
            _capture.Dispose();
            _capture = null;
        }

        _branchA?.Dispose();
        _branchA = null;

        _branchB?.Dispose();
        _branchB = null;

        _enumerator?.Dispose();
        _enumerator = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_lifecycleLock)
        {
            StopInternal();
        }
    }

    private sealed class OutputBranch : IDisposable
    {
        private const double MinReserveMs = 30;
        private const double ReserveShareOfLatency = 2.0 / 3;

        private readonly SteadyReader _reader;
        private readonly WasapiOut _output;
        private readonly BranchSampleProvider _sampleProvider;

        public LockFreeRingBuffer RingBuffer { get; }
        public DelayLineBuffer DelayLine { get; }

        public float Volume { get => _sampleProvider.Volume; set => _sampleProvider.Volume = value; }
        public bool Muted { get => _sampleProvider.Muted; set => _sampleProvider.Muted = value; }
        public float Balance { get => _sampleProvider.Balance; set => _sampleProvider.Balance = value; }

        public event EventHandler<StoppedEventArgs>? PlaybackStopped;

        public OutputBranch(string label, MMDevice device, int sourceSampleRate, int latencyMs)
        {
            // Keep ~600 ms of safety headroom in the ring buffer
            var ringSamples = Math.Max(48000, sourceSampleRate * 2 * 600 / 1000);
            RingBuffer = new LockFreeRingBuffer(ringSamples);
            DelayLine = new DelayLineBuffer(sourceSampleRate, 2, maxDelayMs: 1500.0);

            // Both earpieces hold the same reserve, so they stay in step with each other
            _reader = new SteadyReader(RingBuffer, sourceSampleRate, Math.Max(MinReserveMs, latencyMs * ReserveShareOfLatency));

            _sampleProvider = new BranchSampleProvider(sourceSampleRate, _reader, DelayLine);
            ISampleProvider pipeline = _sampleProvider;

            var targetRate = sourceSampleRate;
            try { targetRate = device.AudioClient.MixFormat.SampleRate; } catch { }

            if (targetRate != sourceSampleRate && targetRate > 0)
            {
                pipeline = new WdlResamplingSampleProvider(pipeline, targetRate);
            }

            _output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: latencyMs);
            _output.PlaybackStopped += (s, e) => PlaybackStopped?.Invoke(s, e);
            _output.Init(pipeline);
        }

        public long Dropouts => _reader.Dropouts;
        public void Write(ReadOnlySpan<float> samples) => _reader.Write(samples);
        public void Start() => _output.Play();
        public float ConsumePeak() => _sampleProvider.ConsumePeak();
        public float ConsumeRms() => _sampleProvider.ConsumeRms();

        public void Dispose()
        {
            try { _output.Stop(); } catch { }
            _sampleProvider.Dispose();
            _output.Dispose();
        }
    }

    private sealed class BranchSampleProvider : ISampleProvider, IDisposable
    {
        private readonly SteadyReader _reader;
        private readonly DelayLineBuffer _delay;
        private float _peak;
        private float _rms;
        private int _mmcssRegistered;
        private IDisposable? _mmcssScope;

        public WaveFormat WaveFormat { get; }
        public float Volume { get; set; } = 1.0f;
        public bool Muted { get; set; }
        public float Balance { get; set; }

        public BranchSampleProvider(int sampleRate, SteadyReader reader, DelayLineBuffer delay)
        {
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
            _reader = reader;
            _delay = delay;
        }

        public float ConsumePeak() => Interlocked.Exchange(ref _peak, 0f);
        public float ConsumeRms() => Volatile.Read(ref _rms);

        public int Read(float[] buffer, int offset, int count)
        {
            if (Interlocked.Exchange(ref _mmcssRegistered, 1) == 0)
            {
                // Elevate WASAPI pull thread once for glitch-resistant scheduling
                _mmcssScope = MmcssHelper.EnterProAudio();
            }

            var span = buffer.AsSpan(offset, count);
            _reader.Read(span);
            _delay.ProcessInPlace(span, count);

            var gain = Muted ? 0f : Volume;
            var leftGain = gain * (Balance > 0f ? 1f - Balance : 1f);
            var rightGain = gain * (Balance < 0f ? 1f + Balance : 1f);

            float peak = 0f;
            double sumSq = 0.0;

            for (var i = 0; i < count; i += 2)
            {
                var l = SoftLimiter.Process(span[i] * leftGain);
                span[i] = l;
                var al = MathF.Abs(l);
                if (al > peak) peak = al;
                sumSq += l * l;

                if (i + 1 < count)
                {
                    var r = SoftLimiter.Process(span[i + 1] * rightGain);
                    span[i + 1] = r;
                    var ar = MathF.Abs(r);
                    if (ar > peak) peak = ar;
                    sumSq += r * r;
                }
            }

            var currentPeak = Volatile.Read(ref _peak);
            if (peak > currentPeak) Volatile.Write(ref _peak, peak);
            Volatile.Write(ref _rms, count > 0 ? MathF.Sqrt((float)(sumSq / count)) : 0f);

            return count;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _mmcssScope, null)?.Dispose();
        }
    }
}
