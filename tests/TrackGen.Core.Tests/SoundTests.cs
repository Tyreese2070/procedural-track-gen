using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;
using TrackGen.Core.Sound;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class SoundTests(ITestOutputHelper output)
{
    private static readonly SoundInput Flat = new(10500, 1, 0, 7, 75, 0, 0);
    private static readonly SoundInput Braking = new(10500, 0, 1, 7, 75, 0, 0);

    [Theory]
    [InlineData(6000)]
    [InlineData(9000)]
    [InlineData(11500)]
    public void PitchFollowsTheRevs(double revs)
    {
        var sound = Play(Flat with { Revs = revs, Whine = 0, Speed = 0 }, 1);
        double firing = revs / 20;
        double on = Level(sound, firing), beside = Math.Max(Level(sound, firing * 1.13), Level(sound, firing * 0.87));
        output.WriteLine($"{revs} revs: {firing:F0} Hz is {on:F4}, beside it {beside:F4}");
        Assert.True(on > beside * 5);
    }

    [Fact]
    public void WhinesOnTheThrottleAndCracklesOffIt()
    {
        double whine = 10500 / 60.0 * 9.2;
        var on = Play(Flat, 2);
        var off = Play(Braking, 2);
        output.WriteLine($"Whine: {Level(on, whine):F4} on, {Level(off, whine):F4} off. Unevenness: {Unevenness(on):F2} on, {Unevenness(off):F2} off. Loudness {Loudness(on):F3} on, {Loudness(off):F3} off");
        Assert.True(Level(on, whine) > Level(off, whine) * 2);
        Assert.True(Unevenness(off) > Unevenness(on) * 2);
        Assert.InRange(Loudness(off) / Loudness(on), 0.35, 1.1);
    }

    /// <summary>Static has no rhythm. An engine repeats itself every two turns, even while it crackles.</summary>
    [Theory]
    [InlineData(11000, 0)]
    [InlineData(8000, 0)]
    [InlineData(10000, 0.35)]
    public void BrakingSoundsLikeAnEngineAndNotLikeStatic(double revs, double sliding)
    {
        double on = Rhythm(Play(Flat with { Revs = revs, Whine = 0 }, 2), revs);
        double off = Rhythm(Play(Braking with { Revs = revs, Whine = 0, Sliding = sliding }, 2), revs);
        output.WriteLine($"{revs} revs, sliding {sliding}: rhythm {on:F2} on the throttle, {off:F2} braking");
        Assert.True(off > 0.45);
    }

    [Theory]
    [InlineData(EngineVoice.Balanced)]
    [InlineData(EngineVoice.Deep)]
    [InlineData(EngineVoice.Raw)]
    public void NeverClipsAndFallsSilent(EngineVoice voice)
    {
        var sound = new CarSound { Voice = voice };
        var samples = new float[CarSound.Rate];
        sound.Set(new SoundInput(12000, 1, 1, 3, 90, 1, 1), 1);
        sound.Render(samples, new float[samples.Length]);
        Assert.All(samples, v => Assert.InRange(v, -1f, 1f));
        sound.Set(default, 0);
        sound.Render(samples, new float[samples.Length]);
        Assert.InRange(Loudness(samples[^4800..]), 0, 0.0001);
    }

    /// <summary>Saves a few corners of a lap as a sound file when asked, so it can be listened to and looked at.</summary>
    [Fact]
    public void ALapCanBeRendered()
    {
        var model = TrackMeshBuilder.Build(
            TrackGenerator.Generate("4", new TrackWeights(), TestContext.Current.CancellationToken)!, TestContext.Current.CancellationToken);
        var car = new Car(new TrackSurface(model));
        var driver = new AutoDriver(model.Track, model.Curve);
        car.Place(model.Curve, model.Track.StartLine);
        var sound = new CarSound { Voice = Enum.Parse<EngineVoice>(Environment.GetEnvironmentVariable("SOUND_VOICE") ?? "Balanced") };
        const int Step = CarSound.Rate / 240;
        var clock = new System.Diagnostics.Stopwatch();
        var all = new float[240 * 40 * Step];
        var other = new float[all.Length];
        for (int i = 0; i < 240 * 40; i++)
        {
            car.Step(driver.Drive(car));
            sound.Set(SoundInput.From(car, 1, 1), 1);
            clock.Start();
            sound.Render(all.AsSpan(i * Step, Step), other.AsSpan(i * Step, Step));
            clock.Stop();
        }

        output.WriteLine($"Making 40 s of sound took {clock.Elapsed.TotalSeconds:F2} s");
        Assert.InRange(Loudness(all), 0.03, 0.5);
        if (Environment.GetEnvironmentVariable("SOUND_FILE") is { Length: > 0 } path)
        {
            using var file = new BinaryWriter(File.Create(path));
            file.Write("RIFF"u8);
            file.Write(36 + (all.Length * 4));
            file.Write("WAVEfmt "u8);
            file.Write(16);
            file.Write((short)1);
            file.Write((short)2);
            file.Write(CarSound.Rate);
            file.Write(CarSound.Rate * 4);
            file.Write((short)4);
            file.Write((short)16);
            file.Write("data"u8);
            file.Write(all.Length * 4);
            for (int i = 0; i < all.Length; i++)
            {
                file.Write((short)(all[i] * 32000));
                file.Write((short)(other[i] * 32000));
            }
        }
    }

    private static float[] Play(SoundInput input, double seconds)
    {
        var sound = new CarSound();
        sound.Set(input, 1);
        sound.Render(new float[CarSound.Rate], new float[CarSound.Rate]); // let it settle
        var samples = new float[(int)(seconds * CarSound.Rate)];
        sound.Render(samples, new float[samples.Length]);
        return samples;
    }

    /// <summary>How alike the sound is to itself one engine cycle later: near 1 for a steady note, near 0 for noise.</summary>
    private static double Rhythm(float[] samples, double revs)
    {
        double best = 0, cycle = CarSound.Rate * 120 / revs;
        for (int lag = (int)cycle - 2; lag <= (int)cycle + 3; lag++)
        {
            double both = 0, first = 0, second = 0;
            for (int i = 0; i + lag < samples.Length; i++)
            {
                both += samples[i] * samples[i + lag];
                first += samples[i] * samples[i];
                second += samples[i + lag] * samples[i + lag];
            }

            best = Math.Max(best, both / Math.Sqrt(first * second));
        }

        return best;
    }

    private static double Loudness(float[] samples) => Math.Sqrt(samples.Average(v => (double)v * v));

    /// <summary>How much the loudness jumps about from one 5 ms slice to the next.</summary>
    private static double Unevenness(float[] samples)
    {
        double[] slices = [.. samples.Chunk(CarSound.Rate / 200).Select(Loudness)];
        double mean = slices.Average();
        return Math.Sqrt(slices.Average(v => (v - mean) * (v - mean))) / mean;
    }

    private static double Level(float[] samples, double frequency)
    {
        double a = 0, b = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double angle = 2 * Math.PI * frequency * i / CarSound.Rate;
            a += samples[i] * Math.Cos(angle);
            b += samples[i] * Math.Sin(angle);
        }

        return Math.Sqrt((a * a) + (b * b)) * 2 / samples.Length;
    }
}
