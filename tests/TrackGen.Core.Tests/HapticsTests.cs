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
    public void FeedbackMatchesWhatTheCarIsDoing()
    {
        var model = TrackMeshBuilder.Build(
            TrackGenerator.Generate("haptics", new TrackWeights(Elevation: 0), TestContext.Current.CancellationToken)!,
            TestContext.Current.CancellationToken);
        double line = model.Track.StartLine;

        var (still, _) = Play(model, line, 0, 0.5, _ => default);
        Assert.Equal((0.0, 0.0), (still.Deep, still.Fine));
        Assert.Equal(TriggerMode.Resist, still.Brake.Mode);

        var (launch, _) = Play(model, line, 0, 0.4, _ => new CarInput(1, 0, 0));
        Assert.Equal(TriggerMode.Pulse, launch.Throttle.Mode);

        // Wheelspin starts at about 30% throttle from a standstill.
        var (gentle, _) = Play(model, line, 0, 1.5, _ => new CarInput(0.15, 0, 0));
        Assert.Equal(TriggerMode.Resist, gentle.Throttle.Mode);
        Assert.InRange(gentle.Deep + gentle.Fine, 0, 0.1);

        var (stamp, _) = Play(model, line, 0, 2.6, t => t < 2.2 ? new CarInput(1, 0, 0) : new CarInput(0, 1, 0));
        Assert.Equal(TriggerMode.Pulse, stamp.Brake.Mode);

        var (squeeze, _) = Play(model, line, 0, 2.6, t => t < 2.2 ? new CarInput(1, 0, 0) : new CarInput(0, 0.25, 0));
        Assert.Equal(TriggerMode.Resist, squeeze.Brake.Mode);

        // Grass gets rougher with speed.
        var (_, crawling) = Play(model, line, 16, 1, _ => new CarInput(0.6, 0, 0));
        var (_, moving) = Play(model, line, 16, 5, _ => new CarInput(0.6, 0, 0));
        output.WriteLine($"Grass rumble: {crawling:F2} crawling, {moving:F2} moving");
        Assert.InRange(crawling, 0.01, 0.15);
        Assert.InRange(moving, 0.25, 0.6);
    }

    [Fact]
    public void ACleanLapIsMostlyQuiet()
    {
        var model = TrackMeshBuilder.Build(
            TrackGenerator.Generate("2", new TrackWeights(7, 19, Elevation: 100), TestContext.Current.CancellationToken)!,
            TestContext.Current.CancellationToken);
        var car = new Car(new TrackSurface(model));
        var driver = new AutoDriver(model.Track, model.Curve);
        var haptics = new CarHaptics();
        car.Place(model.Curve, model.Track.StartLine);
        int steps = 240 * 90, deep = 0, fine = 0, brake = 0, throttle = 0;
        for (int i = 0; i < steps; i++)
        {
            car.Step(driver.Drive(car));
            var now = haptics.Update(car, Car.StepTime);
            deep += now.Deep > 0.1 ? 1 : 0;
            fine += now.Fine > 0.1 ? 1 : 0;
            brake += now.Brake.Mode == TriggerMode.Pulse ? 1 : 0;
            throttle += now.Throttle.Mode == TriggerMode.Pulse ? 1 : 0;
        }

        output.WriteLine($"Share of a clean lap: deep {deep * 100.0 / steps:F0}%, fine {fine * 100.0 / steps:F0}%, brake pulse {brake * 100.0 / steps:F0}%, throttle pulse {throttle * 100.0 / steps:F0}%");
        Assert.InRange((double)deep / steps, 0, 0.15);
        Assert.InRange((double)fine / steps, 0, 0.35);
        Assert.InRange((double)brake / steps, 0, 0.15);
        Assert.InRange((double)throttle / steps, 0, 0.2);
    }

    /// <summary>Drives for a while. Returns the last feedback and the average deep rumble over the final second.</summary>
    private static (HapticOutput Last, double Deep) Play(
        TrackModel model, double distance, double offset, double seconds, Func<double, CarInput> input)
    {
        var car = new Car(new TrackSurface(model));
        var haptics = new CarHaptics();
        car.Place(model.Curve, distance, offset);
        HapticOutput last = default;
        double sum = 0;
        int steps = (int)(seconds / Car.StepTime);
        for (int i = 0; i < steps; i++)
        {
            car.Step(input(i * Car.StepTime));
            last = haptics.Update(car, Car.StepTime);
            sum += i >= steps - 240 ? last.Deep : 0;
        }

        return (last, sum / Math.Min(steps, 240));
    }
}
