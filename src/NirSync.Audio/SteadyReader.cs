namespace NirSync.Audio;

/// <summary>
/// Reads stereo audio from a ring buffer while keeping a small reserve in it. Captured audio
/// arrives unevenly, and every device runs on its own clock, so reading at a fixed rate
/// would drain the buffer (gaps) or fill it (growing delay). This waits for the reserve before
/// playing, then plays up to 0.3% faster or slower to hold it, which is too little to hear.
/// </summary>
public sealed class SteadyReader
{
    private const int Channels = 2;
    private const double MaxSpeedChange = 0.003;
    private const double SpeedChangePerMs = 0.0002;
    private const double SmoothingSeconds = 1.0;
    private const double MaxExcessMs = 150;
    private const double FadeMs = 4;
    private const double StaleSeconds = 0.2;

    private readonly LockFreeRingBuffer _ring;
    private readonly TimeProvider _time;
    private readonly int _sampleRate;
    private readonly int _reserveFrames;
    private readonly int _fadeFrames;
    private readonly float[] _recent = new float[4 * Channels]; // four frames around the read position
    private float[] _input = [];
    private double _position;   // between the 2nd and 3rd recent frame, 0 to 1
    private double _smoothedFill;
    private int _fadeInLeft;
    private int _fadeOutLeft;
    private float _outLeft, _outRight;   // newest frame played
    private float _lastLeft, _lastRight; // frame being faded out
    private long _lastWrite;
    private int _packetFrames;
    private bool _playing;
    private long _dropouts;

    public SteadyReader(LockFreeRingBuffer ring, int sampleRate, double reserveMs, TimeProvider? time = null)
    {
        _ring = ring;
        _time = time ?? TimeProvider.System;
        _lastWrite = _time.GetTimestamp();
        _sampleRate = sampleRate;
        _reserveFrames = (int)(sampleRate * reserveMs / 1000);
        _fadeFrames = Math.Max(1, (int)(sampleRate * FadeMs / 1000));
    }

    /// <summary>Times the audio ran out while playing. Pausing the source counts as one.</summary>
    public long Dropouts => Interlocked.Read(ref _dropouts);

    /// <summary>Adds captured audio. Call from the capture thread only.</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        Volatile.Write(ref _packetFrames, samples.Length / Channels);
        _ring.Write(samples);
        Volatile.Write(ref _lastWrite, _time.GetTimestamp());
    }

    /// <summary>
    /// Always fills <paramref name="output"/>, with silence while waiting for the reserve.
    /// Call from the playback thread only.
    /// </summary>
    public void Read(Span<float> output)
    {
        output.Clear();
        var played = Play(output);
        RememberLast(output[..(played * Channels)]);
        if (_playing && played < output.Length / Channels) StopPlaying();

        // While playing, a fade-out only remains after a skip, so it blends with the new sound
        FadeOutLast(_playing ? output : output[(played * Channels)..]);
    }

    /// <summary>Returns how many frames were played.</summary>
    private int Play(Span<float> output)
    {
        var frames = output.Length / Channels;
        var sinceWrite = _time.GetElapsedTime(Volatile.Read(ref _lastWrite)).TotalSeconds;
        var fill = _ring.Count / Channels;

        if (!_playing && fill < Math.Max(_reserveFrames, 1))
        {
            if (sinceWrite > StaleSeconds) Skip(fill); // a leftover scrap must not play before the next sound
            return 0;
        }

        var excess = fill - _reserveFrames;
        if (!_playing || excess > _sampleRate * MaxExcessMs / 1000)
        {
            if (_playing) StartFadeOut();
            Skip(excess);
            fill -= excess;
            Restart(fill);
        }

        // Audio arrives in packets, so count the part of the next one that has been recorded but not
        // delivered. Without it the delay would wander by a packet as the two clocks slide.
        var pending = Math.Min(sinceWrite * _sampleRate, Volatile.Read(ref _packetFrames));
        _smoothedFill += (fill + pending - _smoothedFill) * Math.Min(1, frames / (_sampleRate * SmoothingSeconds));
        var errorMs = (_smoothedFill - _reserveFrames) * 1000 / _sampleRate;
        var speed = 1 + Math.Clamp(errorMs * SpeedChangePerMs, -MaxSpeedChange, MaxSpeedChange);

        var playable = Math.Min(frames, (int)Math.Max(0, (fill - _position) / speed));
        Resample(output[..(playable * Channels)], speed);
        FadeIn(output[..(playable * Channels)]);
        return playable;
    }

    private void StopPlaying()
    {
        _playing = false;
        Interlocked.Increment(ref _dropouts);
        StartFadeOut();
    }

    private void Restart(int fill)
    {
        _playing = true;
        _smoothedFill = fill;
        _position = 0;
        _fadeInLeft = _fadeFrames;
        Array.Clear(_recent);
    }

    private void Skip(int frames)
    {
        while (frames > 0)
        {
            var step = Math.Min(frames, _sampleRate / 100);
            _ring.Read(InputBuffer(step));
            frames -= step;
        }
    }

    private Span<float> InputBuffer(int frames)
    {
        if (_input.Length < frames * Channels) _input = new float[frames * Channels];
        return _input.AsSpan(0, frames * Channels);
    }

    private void Resample(Span<float> output, double speed)
    {
        var frames = output.Length / Channels;
        var end = _position;
        for (var i = 0; i < frames; i++) end += speed; // summed exactly as below, so the counts match
        var input = InputBuffer((int)end);
        if (input.Length > 0) _ring.Read(input);

        var next = 0;
        for (var i = 0; i < frames; i++)
        {
            var t = (float)(_position - next);
            for (var c = 0; c < Channels; c++)
                output[i * Channels + c] = Interpolate(_recent[c], _recent[2 + c], _recent[4 + c], _recent[6 + c], t);

            _position += speed;
            while (_position - next >= 1)
            {
                Array.Copy(_recent, Channels, _recent, 0, 3 * Channels);
                input.Slice(next * Channels, Channels).CopyTo(_recent.AsSpan(3 * Channels));
                next++;
            }
        }
        _position -= next;
    }

    /// <summary>Catmull-Rom curve through b (t = 0) and c (t = 1).</summary>
    private static float Interpolate(float a, float b, float c, float d, float t) =>
        b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

    private void FadeIn(Span<float> audio)
    {
        for (var i = 0; i < audio.Length && _fadeInLeft > 0; i += Channels, _fadeInLeft--)
        {
            var gain = 1 - (float)_fadeInLeft / _fadeFrames;
            audio[i] *= gain;
            audio[i + 1] *= gain;
        }
    }

    /// <summary>Fades the last sound played down to silence, over whatever comes next, so cuts don't click.</summary>
    private void FadeOutLast(Span<float> audio)
    {
        for (var i = 0; i < audio.Length && _fadeOutLeft > 0; i += Channels, _fadeOutLeft--)
        {
            var gain = (float)_fadeOutLeft / _fadeFrames;
            audio[i] += _lastLeft * gain;
            audio[i + 1] += _lastRight * gain;
        }
    }

    private void StartFadeOut()
    {
        (_lastLeft, _lastRight) = (_outLeft, _outRight);
        _fadeOutLeft = _fadeFrames;
    }

    private void RememberLast(Span<float> audio)
    {
        if (audio.Length >= Channels) (_outLeft, _outRight) = (audio[^2], audio[^1]);
    }
}
