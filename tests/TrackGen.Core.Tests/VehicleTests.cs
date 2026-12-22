using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class VehicleTests(ITestOutputHelper output)
{
    [Fact]
    public void AcceleratesAndBrakesLikeAnF1Car()
    {
        var (_, curve, surface) = Flat(width: 5000);
        var car = new Car(surface);
        car.Place(curve, 10);
        double time = 0, to100 = 0, to200 = 0;
        while (car.State.Forward * 3.6 < 250 && time < 20)
        {
            car.Step(new CarInput(1, 0, 0));
            time += Car.StepTime;
            to100 = to100 == 0 && car.State.Forward * 3.6 >= 100 ? time : to100;
            to200 = to200 == 0 && car.State.Forward * 3.6 >= 200 ? time : to200;
        }

        double metres = 0, stopping = 0;
        while (car.State.Forward > 0.5 && stopping < 10)
        {
            car.Step(new CarInput(0, 1, 0));
            metres += car.State.Forward * Car.StepTime;
            stopping += Car.StepTime;
        }

        output.WriteLine($"0-100 {to100:F2} s, 0-200 {to200:F2} s, 0-250 {time:F2} s, 250-0 in {metres:F0} m and {stopping:F2} s");
        Assert.InRange(to100, 1.9, 3.2);
        Assert.InRange(to200, 4, 6);
        Assert.InRange(metres, 60, 130);
    }

    [Fact]
    public void StandsStillWithoutInput()
    {
        var (_, curve, surface) = Flat();
        var car = new Car(surface);
        car.Place(curve, 100);
        var before = car.State;
        for (int i = 0; i < 1200; i++)
        {
            car.Step(default);
        }

        Assert.InRange(Math.Abs(car.State.X - before.X) + Math.Abs(car.State.Y - before.Y), 0, 0.2);
        Assert.InRange(car.State.Z - before.Z, -0.05, 0.05);
    }

    [Fact]
    public void BrakeReversesFromAStandstillAndThrottleDrivesOffAgain()
    {
        var (_, curve, surface) = Flat();
        var car = new Car(surface);
        car.Place(curve, 100);
        Run(car, new CarInput(0, 1, 0), 2);
        Assert.InRange(car.State.Forward, -9, -3);
        Assert.Equal(-1, car.State.Gear);
        Run(car, new CarInput(1, 0, 0), 3);
        Assert.True(car.State.Forward > 10);
        Assert.True(car.State.Gear >= 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void FullSteeringTurnsTheRightWayWithoutSpinning(int side)
    {
        // Every point is treated as road, like a huge empty car park.
        var (_, curve, surface) = Flat(width: 5000);
        foreach (double speed in new[] { 10.0, 20, 40, 60, 80 })
        {
            var car = new Car(surface);
            car.Place(curve, 100);
            Drive(car, speed, 0, 12);
            double heading = car.State.Heading, worst = 0;
            for (int i = 0; i < 240 * 3; i++)
            {
                car.Step(new CarInput(car.State.Forward < speed ? 0.6 : 0, 0, side));
                worst = Math.Max(worst, Math.Abs(Math.Atan2(car.State.Sideways, car.State.Forward)));
            }

            double turned = (car.State.Heading - heading) * side;
            output.WriteLine($"{speed * 3.6:F0} km/h: turned {turned * 57.3:F0} degrees, worst slide {worst * 57.3:F1} degrees, {Math.Abs(car.State.SideAcceleration) / 9.81:F1} g");
            Assert.True(turned > 0.5, $"Barely turned at {speed} m/s");
            Assert.InRange(worst, 0, 0.35);
        }
    }

    [Theory]
    [InlineData(40, 0, 10)]
    [InlineData(60, 0, 17)]
    [InlineData(80, 0, 24)]
    [InlineData(110, 0, 40)]
    [InlineData(60, 0.5, 20.5)]
    [InlineData(80, 0.5, 28)]
    [InlineData(80, 1, 28)]
    [InlineData(80, -0.4, 17)]
    public void TurnsTightlyAtLowSpeed(double kmh, double pedal, double widestRadius)
    {
        var (_, curve, surface) = Flat(width: 5000);
        var car = new Car(surface);
        car.Place(curve, 100);
        Drive(car, kmh / 3.6, 0, 12);
        double heading = car.State.Heading, metres = 0, slide = 0;
        for (int i = 0; i < 240; i++)
        {
            double hold = pedal == 0 && car.State.Speed < kmh / 3.6 ? 0.15 : Math.Max(0, pedal);
            car.Step(new CarInput(hold, Math.Max(0, -pedal), 1));
            metres += car.State.Speed * Car.StepTime;
            slide = Math.Max(slide, Math.Abs(Math.Atan2(car.State.Sideways, car.State.Forward)));
        }

        double turned = car.State.Heading - heading;
        output.WriteLine($"{kmh} km/h, pedal {pedal}: {turned * 57.3:F0} degrees in 1 s, average radius {metres / turned:F1} m, now {car.State.Speed * 3.6:F0} km/h, slide {slide * 57.3:F0}, {car.State.SideAcceleration / 9.81:F2} g");
        Assert.InRange(metres / turned, 5, widestRadius);
        Assert.InRange(slide, 0, 0.3);
    }

    /// <summary>
    /// Slowest speeds from the fastest lap of 2025 qualifying at Spa (1:40.562), from public telemetry by OpenF1.
    /// The telemetry has only four samples a second and the lines differ, so this only checks for the right area.
    /// </summary>
    [Fact]
    public void CornerSpeedsAreCloseToARealF1Car()
    {
        string file = ReferenceData.PathTo("spa.json");
        Assert.SkipUnless(File.Exists(file), "Spa data is optional");
        var track = SurveyedCircuit.Load(File.ReadAllText(file));
        var real = new Dictionary<int, double> { [1] = 84, [5] = 174, [7] = 214, [8] = 127, [9] = 216, [10] = 294, [12] = 192, [14] = 170, [15] = 228, [18] = 83 };
        double difference = 0;
        foreach (var (number, kmh) in real)
        {
            var corner = track.Corners[number - 1];
            output.WriteLine($"{number} {corner.Name}: real {kmh}, ours {corner.MinSpeed * 3.6:F0} km/h");
            difference += (corner.MinSpeed * 3.6 / kmh) - 1;
        }

        output.WriteLine($"Average difference {difference / real.Count * 100:F0}%, lap {track.LapTime:F1} s");
        Assert.InRange(difference / real.Count, -0.15, 0.05);
        Assert.InRange(track.LapTime, 99, 106);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(260)]
    [InlineData(300)]
    public void IsCalmAtHighSpeed(double kmh)
    {
        var grip = new List<double>();
        foreach (double stick in new[] { 0.25, 0.5, 0.75, 1 })
        {
            var (_, curve, surface) = Flat(width: 5000);
            var car = new Car(surface);
            car.Place(curve, 100);
            Drive(car, kmh / 3.6, 0, 20);
            double start = car.State.YawRate, slide = 0;
            var rates = new List<double>();
            for (int i = 0; i < 288; i++)
            {
                car.Step(new CarInput(car.State.Speed < kmh / 3.6 ? 1 : 0.3, 0, stick));
                rates.Add(car.State.YawRate - start);
                slide = Math.Max(slide, Math.Abs(Math.Atan2(car.State.Sideways, car.State.Forward)));
            }

            double peak = rates.Max(), sum = rates.Skip(216).Average(), side = car.State.SideAcceleration / 9.81;
            double rise = rates.FindIndex(r => r > 0.9 * sum) * Car.StepTime;

            // Let go of the stick: how far does it swing past straight?
            double back = 0;
            for (int i = 0; i < 240; i++)
            {
                car.Step(new CarInput(0.3, 0, 0));
                back = Math.Min(back, car.State.YawRate);
            }

            output.WriteLine($"{kmh} km/h, stick {stick}: {side:F2} g, turning {sum * 57.3:F1} deg/s after {rise:F2} s, overshoot {((peak / sum) - 1) * 100:F0}%, slide {slide * 57.3:F1}, swing back {-back * 57.3:F1} deg/s");
            Assert.InRange(peak / sum, 1, 1.15);
            Assert.InRange(-back * 57.3, -0.1, 1);
            grip.Add(side);
        }

        // The whole stick should be useful, not just the first part of it.
        Assert.InRange(grip[0] / grip.Max(), 0.08, 0.3);
        Assert.InRange(grip[1] / grip.Max(), 0.35, 0.65);
        Assert.InRange(grip[3] / grip.Max(), 0.93, 1);
    }

    [Fact]
    public void GrassIsSlower()
    {
        double Reach(double offset)
        {
            var (_, curve, surface) = Flat();
            var car = new Car(surface);
            car.Place(curve, 60, offset);
            Run(car, new CarInput(1, 0, 0), 4);
            return car.State.Forward;
        }

        Assert.True(Reach(14) < Reach(0) * 0.75);
    }

    [Theory]
    [InlineData("1", 5.4, 15, 50)]
    [InlineData("2", 7, 19, 100)]
    [InlineData("3", 3.5, 14, 100)]
    [InlineData("drive", 5.4, 13, 0)]
    [InlineData("spa", 0, 0, 0)]
    public void TimedLapsCanBeFinished(string seed, double length, int corners, double elevation)
    {
        var (track, curve, surface) = Load(seed, length, corners, elevation);
        var car = new Car(surface);
        var driver = new AutoDriver(track, curve);
        var timer = new LapTimer(track.Length, track.StartLine);
        car.Place(curve, track.StartLine - 8);
        double time = 0, widest = 0, highest = 0;
        var laps = new List<LapResult>();
        while (laps.Count < 2 && time < 400)
        {
            car.Step(driver.Drive(car));
            time += Car.StepTime;
            bool off = car.Wheels.All(w => !w.OnRoad);
            timer.Update(car.Distance, off, Car.StepTime);
            widest = Math.Max(widest, car.Wheels.Max(w => w.PastEdge));
            highest = Math.Max(highest, car.State.Z - car.Wheels.Average(w => w.Height));
            if (off && Environment.GetEnvironmentVariable("TRACE") is not null && (int)(time * 240) % 24 == 0)
            {
                var c = car.State;
                int i = (int)(car.Distance / track.Spacing) % track.Count;
                output.WriteLine($"  off at {car.Distance:F0} m, {c.Speed * 3.6:F0} km/h, planned {track.Speed[i] * 3.6:F0}, slide {Math.Atan2(c.Sideways, c.Forward) * 57:F0}, steer {c.Steer * 57:F1}, offset {car.Wheels[0].Offset:F1} line {track.LineOffset[i]:F1}, curve {1 / track.LineCurvature[i]:F0}, vertical {track.VerticalCurvature[i]:F4}, brake {c.Brake:F1}, throttle {c.Throttle:F1}");
            }

            Assert.True(double.IsFinite(car.State.X + car.State.Z + car.State.YawRate), "The car broke");
            if (timer.Last is not null && !laps.Contains(timer.Last))
            {
                laps.Add(timer.Last);
            }
        }

        Assert.Equal(2, laps.Count);
        output.WriteLine($"{seed}: laps {string.Join(", ", laps.Select(l => $"{l.Time:F2} s {(l.Valid ? "valid" : "invalid")}"))}, simulated {track.LapTime:F2} s, widest {widest:F1} m past the edge, highest {highest:F2} m in the air");
        Assert.All(laps, l => Assert.Equal(l.Time, l.Sectors.Sum(), 6));
        Assert.True(laps[1].Valid);
        Assert.InRange(laps[1].Time / track.LapTime, 0.97, 1.25);
        Assert.True(timer.Best!.Time <= laps[1].Time);
    }

    [Fact]
    public void LapTimerHandlesReversingInvalidLapsAndResets()
    {
        const double Length = 3000, Start = 100, Dt = 0.01;
        var timer = new LapTimer(Length, Start);
        double at = 90;
        void Go(double metres, bool off = false)
        {
            for (double moved = 0; moved < Math.Abs(metres) - 1e-9; moved += 0.5)
            {
                at = (at + (Math.Sign(metres) * 0.5) + Length) % Length;
                timer.Update(at, off, Dt);
            }
        }

        timer.Update(at, false, Dt);
        Go(5);
        Assert.False(timer.Running);
        Go(Length + 10);
        Assert.Equal(60, timer.Last!.Time, 6); // 50 m/s for 3000 m
        Assert.True(timer.Last.Valid);

        // Going back over the line and forwards again must not count as a lap.
        var first = timer.Last;
        Go(-40);
        Go(40);
        Assert.Same(first, timer.Last);

        Go(500, off: true);
        Go(Length - 500);
        Assert.False(timer.Last!.Valid);
        Assert.Same(first, timer.Best);

        timer.CarMoved();
        Assert.False(timer.Running);
        Go(Length);
        Assert.True(timer.Running);
    }

    private static void Run(Car car, CarInput input, double seconds)
    {
        for (int i = 0; i < seconds / Car.StepTime; i++)
        {
            car.Step(input);
        }
    }

    private static void Drive(Car car, double speed, double steer, double longest)
    {
        for (int i = 0; i < longest / Car.StepTime && car.State.Forward < speed; i++)
        {
            car.Step(new CarInput(1, 0, steer));
        }
    }

    /// <summary>A flat 20 km circle, so big that it is almost straight.</summary>
    internal static (Circuit Track, TrackCurve Curve, TrackSurface Surface) Flat(double width = 7)
    {
        const int Count = 5000;
        const double Spacing = 4, Radius = Count * Spacing / (2 * Math.PI);
        var track = new Circuit(Count, Spacing, Count * Spacing, []);
        for (int i = 0; i < Count; i++)
        {
            double a = 2 * Math.PI * i / Count;
            (track.X[i], track.Y[i]) = (Radius * Math.Cos(a), Radius * Math.Sin(a));
            (track.WidthRight[i], track.WidthLeft[i]) = (width, width);
        }

        track.UpdateNormals();
        var curve = new TrackCurve(track);
        return (track, curve, new TrackSurface(track, curve, new Land.CrossSection(track, curve, new Land.GroundModel(track, curve))));
    }

    private static (Circuit Track, TrackCurve Curve, TrackSurface Surface) Load(string seed, double length, int corners, double elevation)
    {
        Circuit track;
        if (seed == "spa")
        {
            string file = ReferenceData.PathTo("spa.json");
            Assert.SkipUnless(File.Exists(file), "Spa data is optional");
            track = SurveyedCircuit.Load(File.ReadAllText(file));
        }
        else
        {
            track = TrackGenerator.Generate(seed, new TrackWeights(length, corners, Elevation: elevation), TestContext.Current.CancellationToken)!;
        }

        var model = TrackMeshBuilder.Build(track, TestContext.Current.CancellationToken);
        return (track, model.Curve, new TrackSurface(model));
    }
}
