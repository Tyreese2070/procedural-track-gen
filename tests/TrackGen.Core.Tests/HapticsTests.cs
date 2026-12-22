using System.Text;
using TrackGen.Core.Generation;
using TrackGen.Core.Haptics;
using TrackGen.Core.Meshing;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class HapticsTests(ITestOutputHelper output)
{
    [Fact]
    public void UsbMessageSetsOnlyTheTriggers()
    {
        byte[] report = DualSenseReport.Triggers(TriggerEffect.Resist(8, 8), TriggerEffect.Pulse(9, 3, 40), bluetooth: false);

        Assert.Equal(48, report.Length);
        Assert.Equal([0x02, 0x0C, 0x00], report[..3]);
        Assert.Equal([0x26, 0x00, 0x02, 0, 0, 0, 0x10, 0, 0, 40, 0], report[11..22]); // right: zone 9, strength 3
        Assert.Equal([0x21, 0x00, 0x03, 0, 0, 0, 0x3F, 0, 0, 0, 0], report[22..33]); // left: zones 8 and 9, strength 8
        Assert.All(report[33..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void BluetoothMessageCarriesAChecksum()
    {
        // The standard check value for CRC-32 is CBF43926 for "123456789".
        Assert.Equal(0xCBF43926, DualSenseReport.Checksum(Encoding.ASCII.GetBytes("23456789"), (byte)'1'));

        byte[] report = DualSenseReport.Triggers(TriggerEffect.Off, TriggerEffect.Resist(1, 2), bluetooth: true);
        Assert.Equal(78, report.Length);
        Assert.Equal([0x31, 0x02, 0x0C], report[..3]);
        Assert.Equal(0x21, report[12]);
        Assert.Equal(0x05, report[23]);
        Assert.Equal(DualSenseReport.Checksum(report.AsSpan(0, 74)), BitConverter.ToUInt32(report, 74));
    }

    [Fact]
    public void BrakesAreFeltAtOnceAtAnySpeed()
    {
        foreach (double kmh in new[] { 100.0, 200, 310 })
        {
            var (car, haptics) = AtSpeed(kmh);
            var synth = new HapticSynth();
            int steps = 0;
            while (Strength(synth) < 0.05 && steps < 240)
            {
                car.Step(new CarInput(0, 0.7, 0));
                synth.Set(haptics.Update(car, Car.StepTime), 1);
                steps++;
            }

            output.WriteLine($"Brakes at {kmh} km/h are felt after {steps * 1000 / 240} ms");
            Assert.InRange(steps * Car.StepTime, 0, 0.07);
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void GripBuildsUpWithCorneringAndSitsOnTheOutside(double kmh)
    {
        double last = 0.02;
        foreach (double stick in new[] { 0.35, 0.6, 0.8 })
        {
            var (car, haptics) = AtSpeed(kmh);
            HapticOutput now = default;
            for (int i = 0; i < 240; i++)
            {
                car.Step(new CarInput(Math.Clamp(((kmh / 3.6) - car.State.Speed) * 0.5, 0, 1), 0, stick));
                now = haptics.Update(car, Car.StepTime);
            }

            var synth = new HapticSynth();
            synth.Set(now, 1);
            var (left, right) = Sides(synth);
            output.WriteLine($"{kmh} km/h, stick {stick}: grip {now.Grip:F2}, left {left:F2}, right {right:F2}, spin warning {now.RearSlide:F2}");
            Assert.True(now.Grip > last + 0.1, "The feeling should grow all the way to the limit");
            Assert.True(left > right * 1.3, "Turning right loads the left side");
            Assert.InRange(now.RearSlide, 0, now.Grip > 0.95 ? 0.25 : 0.05); // only a hint, and only at the very limit
            last = now.Grip;
        }
    }

    [Theory]
    [InlineData(80, 1)]
    [InlineData(120, 0.8)]
    public void ASpinIsFeltBeforeItHappens(double kmh, double throttle)
    {
        var (car, haptics) = AtSpeed(kmh);
        double warned = double.NaN, sliding = double.NaN;
        for (int i = 0; i < 600 && double.IsNaN(sliding); i++)
        {
            double t = i * Car.StepTime;
            car.Step(new CarInput(t < 0.6 ? 0.25 : throttle, 0, 0.95));
            var now = haptics.Update(car, Car.StepTime);
            warned = double.IsNaN(warned) && now.RearSlide > 0.15 ? t : warned;
            sliding = Math.Abs(Math.Atan2(car.State.Sideways, car.State.Forward)) > 5 * Math.PI / 180 ? t : sliding;
        }

        output.WriteLine($"{kmh} km/h: warning at {warned:F2} s, 5 degree slide at {sliding:F2} s");
        Assert.True(sliding - warned > 0.2, "The warning should come well before the slide");
    }

    [Fact]
    public void MotorsAreSilentWhenNothingHappensAndNeverOverdriven()
    {
        var synth = new HapticSynth();
        Assert.Equal(0, Strength(synth));
        synth.Set(new HapticOutput(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 90, default, default), 1);
        var pairs = new float[HapticSynth.Rate * 2];
        synth.Render(pairs);
        Assert.All(pairs, v => Assert.InRange(v, -1f, 1f));
        synth.Set(default, 0);
        synth.Render(pairs);
        Assert.InRange(Strength(synth), 0, 0.001);
    }

    [Fact]
    public void FeedbackMatchesWhatTheCarIsDoing()
    {
        var (car, haptics) = AtSpeed(0);
        HapticOutput Play(double seconds, CarInput input)
        {
            HapticOutput now = default;
            for (int i = 0; i < seconds * 240; i++)
            {
                car.Step(input);
                now = haptics.Update(car, Car.StepTime);
            }

            return now;
        }

        var still = Play(0.5, default);
        Assert.Equal((0.0, 0.0), (still.DeepRumble, still.FineRumble));
        Assert.Equal((TriggerMode.Resist, TriggerMode.Resist), (still.Brake.Mode, still.Throttle.Mode));
        Assert.Equal(TriggerMode.Pulse, Play(0.4, new CarInput(1, 0, 0)).Throttle.Mode);

        (car, haptics) = AtSpeed(0);
        Assert.Equal(TriggerMode.Resist, Play(1.5, new CarInput(0.15, 0, 0)).Throttle.Mode);

        (car, haptics) = AtSpeed(150);
        Assert.Equal(TriggerMode.Resist, Play(0.3, new CarInput(0, 0.25, 0)).Brake.Mode);
        Assert.Equal(TriggerMode.Pulse, Play(0.3, new CarInput(0, 1, 0)).Brake.Mode);
    }

    [Fact]
    public void GrassGetsRougherWithSpeed()
    {
        var (_, curve, surface) = VehicleTests.Flat();
        var car = new Car(surface);
        var haptics = new CarHaptics();
        car.Place(curve, 0, 16);
        double At(double seconds)
        {
            for (int i = 0; i < seconds * 240; i++)
            {
                car.Step(new CarInput(0.6, 0, 0));
            }

            return haptics.Update(car, Car.StepTime).Ground;
        }

        double slow = At(1), fast = At(5);
        Assert.True(slow > 0 && fast > slow, $"{slow:F2} then {fast:F2}");
    }

    [Fact]
    public void ACleanLapHasNoFalseAlarms()
    {
        var model = TrackMeshBuilder.Build(
            TrackGenerator.Generate("2", new TrackWeights(7, 19, Elevation: 100), TestContext.Current.CancellationToken)!,
            TestContext.Current.CancellationToken);
        var car = new Car(new TrackSurface(model));
        var driver = new AutoDriver(model.Track, model.Curve);
        var haptics = new CarHaptics();
        car.Place(model.Curve, model.Track.StartLine);
        int steps = 240 * 90, grip = 0, spin = 0, brake = 0, throttle = 0;
        for (int i = 0; i < steps; i++)
        {
            car.Step(driver.Drive(car));
            var now = haptics.Update(car, Car.StepTime);
            grip += now.Grip > 0.1 ? 1 : 0;
            spin += now.RearSlide > 0.15 ? 1 : 0;
            brake += now.Brake.Mode == TriggerMode.Pulse ? 1 : 0;
            throttle += now.Throttle.Mode == TriggerMode.Pulse ? 1 : 0;
        }

        output.WriteLine($"Share of a clean lap: grip {grip * 100.0 / steps:F0}%, spin warning {spin * 100.0 / steps:F1}%, brake pulse {brake * 100.0 / steps:F0}%, throttle pulse {throttle * 100.0 / steps:F0}%");
        Assert.InRange((double)grip / steps, 0.15, 0.8);
        Assert.InRange((double)spin / steps, 0, 0.03);
        Assert.InRange((double)brake / steps, 0, 0.15);
        Assert.InRange((double)throttle / steps, 0, 0.2);
    }

    private static (double Left, double Right) Sides(HapticSynth synth)
    {
        var pairs = new float[HapticSynth.Rate / 5 * 2];
        synth.Render(pairs);
        double Mean(int side) => Math.Sqrt(pairs.Where((_, i) => i % 2 == side).Average(v => (double)v * v));
        return (Mean(0), Mean(1));
    }

    private static double Strength(HapticSynth synth) => Sides(synth) is var (left, right) ? Math.Max(left, right) : 0;

    /// <summary>A car on a huge flat road, brought up to speed in a straight line.</summary>
    private static (Car Car, CarHaptics Haptics) AtSpeed(double kmh)
    {
        var (_, curve, surface) = VehicleTests.Flat(400);
        var (car, haptics) = (new Car(surface), new CarHaptics());
        car.Place(curve, 0);
        while (car.State.Speed * 3.6 < kmh)
        {
            car.Step(new CarInput(1, 0, 0));
            haptics.Update(car, Car.StepTime);
        }

        // Let the kick of the last gear change fade.
        for (int i = 0; i < 60 && kmh > 0; i++)
        {
            car.Step(new CarInput(0.3, 0, 0));
            haptics.Update(car, Car.StepTime);
        }

        return (car, haptics);
    }
}
