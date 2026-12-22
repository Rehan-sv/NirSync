using NirSync.Audio;
using Xunit;

namespace NirSync.Tests;

public class SteadyReaderTests
{
    private const int Rate = 48000;
    private const int PeriodFrames = Rate / 100;

    [Fact]
    public void Stays_silent_until_the_reserve_is_filled()
    {
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);

        reader.Write(Constant(30));
        Assert.All(ReadPeriod(reader), s => Assert.Equal(0, s));

        reader.Write(Constant(10));
        Assert.Contains(ReadPeriod(reader), s => s > 0.4f);
        Assert.Equal(0, reader.Dropouts);
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(0)]
    [InlineData(300)]
    public void Different_clock_speeds_cause_no_dropouts_and_no_growing_delay(int driftPpm)
    {
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);
        double owed = 0;

        for (var i = 0; i < 5 * 60 * 100; i++) // five minutes of 10 ms periods
        {
            owed += PeriodFrames * (1 + driftPpm / 1e6);
            reader.Write(new float[(int)owed * 2]);
            owed -= (int)owed;
            ReadPeriod(reader);
        }

        Assert.Equal(0, reader.Dropouts);
        Assert.InRange(ring.Count / 2 * 1000.0 / Rate, 25, 45);
    }

    [Fact]
    public void Running_out_counts_once_and_then_refills_the_reserve()
    {
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);
        reader.Write(Constant(40));
        for (var i = 0; i < 10; i++) ReadPeriod(reader);
        Assert.Equal(1, reader.Dropouts);

        reader.Write(Constant(20));
        Assert.All(ReadPeriod(reader), s => Assert.Equal(0, s));
        reader.Write(Constant(20));
        Assert.Contains(ReadPeriod(reader), s => s > 0.4f);
        Assert.Equal(1, reader.Dropouts);
    }

    [Fact]
    public void A_long_backlog_is_cut_back_to_the_reserve()
    {
        var ring = new LockFreeRingBuffer(Rate * 2);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);
        reader.Write(Constant(40));
        ReadPeriod(reader);

        reader.Write(Constant(400));
        ReadPeriod(reader);

        Assert.InRange(ring.Count / 2 * 1000.0 / Rate, 25, 45);
    }

    [Fact]
    public void A_tone_stays_smooth_while_the_speed_is_corrected()
    {
        const double step = 2 * Math.PI * 440 / Rate;
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);
        var n = 0;
        float previous = 0;
        double owed = 0, biggestJump = 0;

        for (var i = 0; i < 3000; i++)
        {
            owed += PeriodFrames * 1.0005;
            var block = new float[(int)owed * 2];
            owed -= (int)owed;
            for (var f = 0; f < block.Length; f += 2)
                block[f] = block[f + 1] = (float)Math.Sin(step * n++);
            reader.Write(block);

            var output = ReadPeriod(reader);
            for (var f = 0; f < output.Length; f += 2)
            {
                biggestJump = Math.Max(biggestJump, Math.Abs(output[f] - previous));
                previous = output[f];
            }
        }

        Assert.Equal(0, reader.Dropouts);
        Assert.True(biggestJump < step * 1.02, $"jump of {biggestJump:F4}, a clean tone moves {step:F4} per sample");
    }

    [Fact]
    public void Delay_stays_steady_while_packets_slide_against_playback()
    {
        var clock = new ManualClock();
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40, clock);
        const double packet = 0.01, period = 0.01 * (1 + 200e-6); // slides one packet every 50 s
        double nextWrite = 0, nextRead = 0.005, min = double.MaxValue, max = 0;

        while (nextRead < 150)
        {
            if (nextWrite <= nextRead)
            {
                clock.Seconds = nextWrite;
                reader.Write(new float[PeriodFrames * 2]);
                nextWrite += packet;
                continue;
            }
            clock.Seconds = nextRead;
            ReadPeriod(reader);
            if (nextRead > 30)
            {
                var delay = ring.Count / 2 * 1000.0 / Rate + (nextRead - (nextWrite - packet)) * 1000;
                (min, max) = (Math.Min(min, delay), Math.Max(max, delay));
            }
            nextRead += period;
        }

        Assert.Equal(0, reader.Dropouts);
        Assert.True(max - min < 1, $"delay wandered by {max - min:F1} ms");
    }

    [Theory]
    [InlineData(0)]    // runs out
    [InlineData(400)]  // backlog is skipped
    public void Cutting_the_sound_does_not_click(int extraMs)
    {
        var ring = new LockFreeRingBuffer(Rate * 2);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40);
        reader.Write(Constant(40));
        var output = ReadPeriod(reader).ToList();
        if (extraMs > 0) reader.Write(Constant(extraMs));
        for (var i = 0; i < 8; i++) output.AddRange(ReadPeriod(reader));

        var biggestJump = Enumerable.Range(1, output.Count / 2 - 1).Max(i => Math.Abs(output[i * 2] - output[i * 2 - 2]));
        Assert.True(biggestJump < 0.01, $"jump of {biggestJump:F3}");
    }

    [Fact]
    public void A_leftover_scrap_is_not_played_before_the_next_sound()
    {
        var clock = new ManualClock();
        var ring = new LockFreeRingBuffer(Rate);
        var reader = new SteadyReader(ring, Rate, reserveMs: 40, clock);
        reader.Write(Constant(20));
        clock.Seconds = 5;
        ReadPeriod(reader);

        Assert.Equal(0, ring.Count);
    }

    private sealed class ManualClock : TimeProvider
    {
        public double Seconds { get; set; }
        public override long TimestampFrequency => 1_000_000_000;
        public override long GetTimestamp() => (long)(Seconds * TimestampFrequency);
    }

    private static float[] Constant(int ms) => Enumerable.Repeat(0.5f, Rate * ms / 1000 * 2).ToArray();

    private static float[] ReadPeriod(SteadyReader reader)
    {
        var output = new float[PeriodFrames * 2];
        reader.Read(output);
        return output;
    }
}
