using NirSync.Audio;
using Xunit;

namespace NirSync.Tests;

public class DelayLineTests
{
    private const int Rate = 48000;
    private const int PeriodFrames = Rate / 100;
    private const double ToneStep = 2 * Math.PI * 440 / Rate;

    [Theory]
    [InlineData(5)]    // turning the dial a little
    [InlineData(-5)]
    [InlineData(200)]  // applying an Auto-Sync result
    public void Changing_the_delay_does_not_bend_the_pitch_or_click(double newDelayMs)
    {
        var delay = new DelayLineBuffer(Rate, 2);
        delay.DelayMs = 300;
        delay.Clear();
        double biggestJump = 0;
        float previous = 0;

        for (var period = 0; period < 200; period++)
        {
            if (period == 100) delay.DelayMs = 300 + newDelayMs;
            var audio = Tone(period);
            delay.ProcessInPlace(audio, audio.Length);
            for (var f = 0; f < audio.Length; f += 2)
            {
                biggestJump = Math.Max(biggestJump, Math.Abs(audio[f] - previous));
                previous = audio[f];
            }
        }

        Assert.True(biggestJump < ToneStep * 1.1, $"jump of {biggestJump:F4}, a clean tone moves {ToneStep:F4} per sample");
    }

    [Fact]
    public void Reaches_the_new_delay_exactly_after_a_change()
    {
        var delay = new DelayLineBuffer(Rate, 2);
        delay.Clear();
        delay.DelayMs = 25;
        for (var i = 0; i < 20; i++) delay.ProcessInPlace(new float[PeriodFrames * 2], PeriodFrames * 2);

        var audio = new float[Rate / 10 * 2];
        audio[0] = audio[1] = 1;
        delay.ProcessInPlace(audio, audio.Length);

        Assert.Equal(25 * Rate / 1000 * 2, Array.IndexOf(audio, 1f));
    }

    private static float[] Tone(int period)
    {
        var audio = new float[PeriodFrames * 2];
        for (var f = 0; f < PeriodFrames; f++)
            audio[f * 2] = audio[f * 2 + 1] = (float)Math.Sin(ToneStep * (period * PeriodFrames + f));
        return audio;
    }
}
