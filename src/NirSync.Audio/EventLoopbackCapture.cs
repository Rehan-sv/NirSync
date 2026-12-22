using NAudio.CoreAudioApi;

namespace NirSync.Audio;

/// <summary>
/// Records what a speaker is playing and hands it over as soon as Windows has it, about every
/// 10 ms. NAudio's own loopback class checks on a timer, which delivers about 60 ms at a time.
/// </summary>
public sealed class EventLoopbackCapture(MMDevice device)
    : WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100)
{
    protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
        AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
}
