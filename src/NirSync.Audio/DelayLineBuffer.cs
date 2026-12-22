namespace NirSync.Audio;

/// <summary>
/// Allocation-free delay line. When the delay changes it crossfades from the old position to the
/// new one, so the sound neither clicks nor bends in pitch while the dial moves.
/// </summary>
public sealed class DelayLineBuffer
{
    private const int SpareFrames = 4;
    private const double CrossfadeMs = 20;

    private readonly float[] _buffer;
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly int _maxFrames;
    private readonly int _fadeFrames;
    private int _writeFrame;

    private int _delayFrames;
    private int _nextDelayFrames;
    private int _fadePosition;
    private double _targetDelayFrames;

    public DelayLineBuffer(int sampleRate, int channels, double maxDelayMs = 1500.0)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (maxDelayMs <= 0) throw new ArgumentOutOfRangeException(nameof(maxDelayMs));

        _sampleRate = sampleRate;
        _channels = channels;
        _maxFrames = (int)Math.Ceiling(sampleRate * maxDelayMs / 1000.0) + SpareFrames;
        _fadeFrames = Math.Max(1, (int)(sampleRate * CrossfadeMs / 1000));
        _buffer = new float[_maxFrames * _channels];
    }

    public double MaxDelayMs => (_maxFrames - SpareFrames) * 1000.0 / _sampleRate;

    public double DelayMs
    {
        get => Volatile.Read(ref _targetDelayFrames) * 1000.0 / _sampleRate;
        set
        {
            var clampedMs = Math.Clamp(value, 0.0, MaxDelayMs);
            Volatile.Write(ref _targetDelayFrames, clampedMs * _sampleRate / 1000.0);
        }
    }

    private int TargetFrames => (int)Math.Round(Volatile.Read(ref _targetDelayFrames));

    public void Clear()
    {
        Array.Clear(_buffer, 0, _buffer.Length);
        _writeFrame = 0;
        _fadePosition = 0;
        _delayFrames = _nextDelayFrames = TargetFrames;
    }

    /// <summary>
    /// Processes interleaved samples in place.
    /// </summary>
    public void ProcessInPlace(Span<float> interleaved, int sampleCount)
    {
        var frameCount = sampleCount / _channels;
        var target = TargetFrames;

        for (var f = 0; f < frameCount; f++)
        {
            if (_nextDelayFrames == _delayFrames) _nextDelayFrames = target;

            var frame = interleaved.Slice(f * _channels, _channels);
            frame.CopyTo(_buffer.AsSpan(_writeFrame * _channels));
            ReadDelayed(frame);

            _writeFrame++;
            if (_writeFrame >= _maxFrames) _writeFrame = 0;
        }
    }

    private void ReadDelayed(Span<float> frame)
    {
        var from = StartOfFrame(_delayFrames);
        if (_nextDelayFrames == _delayFrames)
        {
            _buffer.AsSpan(from, _channels).CopyTo(frame);
            return;
        }

        var to = StartOfFrame(_nextDelayFrames);
        _fadePosition++;
        var mix = (float)_fadePosition / _fadeFrames;
        for (var c = 0; c < _channels; c++)
            frame[c] = _buffer[from + c] + (_buffer[to + c] - _buffer[from + c]) * mix;

        if (_fadePosition < _fadeFrames) return;
        _delayFrames = _nextDelayFrames;
        _fadePosition = 0;
    }

    private int StartOfFrame(int delayFrames)
    {
        var frame = _writeFrame - delayFrames;
        return (frame < 0 ? frame + _maxFrames : frame) * _channels;
    }
}
