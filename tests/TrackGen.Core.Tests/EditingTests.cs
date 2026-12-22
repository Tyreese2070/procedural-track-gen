using System.Diagnostics;
using TrackGen.Core.Editing;
using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class EditingTests(ITestOutputHelper output)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void StartingToEditHardlyMovesTheTrack()
    {
        double worst = 0, average = 0, length = 0;
        for (int i = 0; i < 40; i++)
        {
            var track = Generate(i);
            var shape = DesignShape.Create(DesignBuilder.FromTrack(track)!);
            Assert.True(shape.Problem is null, $"Track {i}: {shape.Problem}");
            worst = Math.Max(worst, Gap(track, shape).Max());
            average = Math.Max(average, Gap(track, shape).Average());
            length = Math.Max(length, Math.Abs(shape.Length - track.Length));
            Assert.Equal(track.Corners.Count, shape.Corners.Count(c => c.Number is not null));
        }

        output.WriteLine($"Furthest {worst:F2} m, worst track average {average:F2} m, length off by {length:F1} m");
        Assert.InRange(worst, 0, 6);
        Assert.InRange(average, 0, 1.5);
    }

    [Fact]
    public void EveryTrackCanBeEdited()
    {
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        double tightest = 1;
        Parallel.For(0, 240, i =>
        {
            var weights = i % 2 == 0 ? new TrackWeights() : new TrackWeights(3.5 + (i % 8 * 0.5), 9 + (i % 12), i * 7 % 101, i * 13 % 101, i * 29 % 101);
            var design = DesignBuilder.FromTrack(TrackGenerator.Generate($"{i}", weights, Cancel)!)!;
            var shape = DesignShape.Create(design);
            if (shape.Problem is not null)
            {
                bad.Add($"{i}: {shape.Problem}");
            }

            double least = shape.Corners.Zip(design.Corners).Where(c => c.First.Number is not null).Min(c => c.First.Radius / c.Second.Radius);
            lock (bad)
            {
                tightest = Math.Min(tightest, least);
            }
        });
        output.WriteLine($"{bad.Count} of 240 cannot be edited, most squeezed corner keeps {tightest * 100:F0}% of its radius. {string.Join(" ", bad)}");
        Assert.Empty(bad);
    }

    [Fact]
    public void MovingACornerPutsItThereAndLeavesTheRestAlone()
    {
        double worst = 0, elsewhere = 0;
        int moved = 0, refused = 0;
        for (int i = 0; i < 20; i++)
        {
            var design = DesignBuilder.FromTrack(Generate(i))!;
            var before = CornerChain.Solve(design.Corners);
            int n = design.Corners.Length;
            for (int c = 0; c < n; c += 2)
            {
                var to = CornerChain.Apex(before, c) + new MapPoint(25 * Math.Cos(c * 2), 25 * Math.Sin(c * 2));
                var next = DesignEdits.MoveCorner(design, c, to);
                if (DesignShape.Create(next).Problem is not null)
                {
                    refused++;
                    continue;
                }

                moved++;
                var after = CornerChain.Solve(next.Corners);
                worst = Math.Max(worst, CornerChain.Apex(after, c).Distance(to));

                // Further round the lap nothing may change at all.
                foreach (int far in Enumerable.Range(0, n).Where(k => Math.Min(Maths.Wrap(k - c, n), Maths.Wrap(c - k, n)) > 3))
                {
                    elsewhere = Math.Max(elsewhere, CornerChain.Apex(after, far).Distance(CornerChain.Apex(before, far)));
                }
            }
        }

        output.WriteLine($"{moved} moves, {refused} refused, handle off by {worst:F2} m, far corners moved {elsewhere:F4} m");
        Assert.True(moved > refused * 5);
        Assert.InRange(worst, 0, 5);
        Assert.InRange(elsewhere, 0, 0.001);
    }

    [Fact]
    public void ManyRandomEditsAlwaysGiveADrivableTrackOrAReason()
    {
        int refused = 0;
        double slowest = 0;
        for (int i = 0; i < 12; i++)
        {
            var random = new Random(i);
            var design = DesignBuilder.FromTrack(Generate(i))!;
            for (int step = 0; step < 25; step++)
            {
                int c = random.Next(design.Corners.Length);
                var apex = DesignShape.Create(design).Corners[c].Apex;
                double Off() => (random.NextDouble() - 0.5) * 240;
                var next = random.Next(9) switch
                {
                    0 or 1 => DesignEdits.MoveCorner(design, c, apex + new MapPoint(Off(), Off())),
                    2 => DesignEdits.MoveStraight(design, c, new MapPoint(Off() / 2, Off() / 2)),
                    3 => DesignEdits.SetRadius(design, c, 12 + (random.NextDouble() * 200)),
                    4 => DesignEdits.SetAngle(design, c, 10 + (random.NextDouble() * 160)),
                    5 => DesignEdits.AddCorner(design, c, apex),
                    6 => DesignEdits.AddChicane(design, c, apex),
                    7 => DesignEdits.Remove(design, c),
                    _ => design.With(c, design.Corners[c] with { Lift = Off() / 12, Width = 12 + (random.NextDouble() * 6), Bank = random.NextDouble() * 12 }),
                };
                if (next is null || DesignShape.Create(next).Problem is not null)
                {
                    refused++;
                    continue;
                }

                design = next;
            }

            var clock = Stopwatch.StartNew();
            var track = DesignBuilder.Build(design);
            var model = TrackMeshBuilder.Build(track, Cancel);
            slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
            Assert.All(track.Z.Concat(track.Speed).Concat(track.Bank), v => Assert.True(double.IsFinite(v)));
            for (int k = 0; k < track.Count; k++)
            {
                int j = (k + 1) % track.Count;
                Assert.InRange(Maths.Hypot(track.X[j] - track.X[k], track.Y[j] - track.Y[k]), track.Spacing * 0.95, track.Spacing * 1.01);
            }

            string drove = Drive(model);
            output.WriteLine($"{i}: {track.Length:F0} m, {track.Corners.Count} corners, {drove}; {string.Join(" ", DesignBuilder.Warnings(track))}");
            Assert.StartsWith("lap", drove);
        }

        output.WriteLine($"{refused} of 300 edits refused, slowest build {slowest:F0} ms");
        Assert.InRange(refused, 0, 200);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(80)]
    [InlineData(150)]
    public void AnglesComeOutAsAsked(double degrees)
    {
        int right = 0, all = 0;
        for (int i = 0; i < 6; i++)
        {
            var design = DesignBuilder.FromTrack(Generate(i))!;
            for (int c = 0; c < design.Corners.Length; c += 3)
            {
                var shape = DesignShape.Create(DesignEdits.SetAngle(design, c, degrees));
                if (shape.Problem is null)
                {
                    all++;
                    right += Math.Abs((Math.Abs(shape.Corners[c].Turn) / Maths.Degree) - degrees) < 2 ? 1 : 0;
                }
            }
        }

        output.WriteLine($"{degrees} degrees: {right} of {all}");
        Assert.True(all > 5 && right >= all * 0.95);
    }

    [Fact]
    public void WidthBankingAndHeightComeOutAsAsked()
    {
        var design = DesignBuilder.FromTrack(Generate(3))!;
        int at = Enumerable.Range(0, design.Corners.Length).First(k => !design.Corners[k].Gentle && design.Corners[k].Points.Length == 1);
        var track = DesignBuilder.Build(design.With(at, design.Corners[at] with { Width = 17, Bank = 9, Lift = 6 }));
        var span = DesignShape.Create(track.Design!).Corners[at];
        int middle = (int)(span.Middle / track.Spacing);
        Assert.InRange(track.WidthLeft[middle] * 2, 16, 17.1);
        Assert.InRange(Math.Abs(Math.Atan(track.Bank[middle])) / Maths.Degree, 5, 9.1);
        Assert.Equal(Math.Sign(span.Turn), Math.Sign(track.Bank[middle]));
        Assert.InRange(track.Z[middle] - DesignBuilder.Build(design).Z[middle], 4, 6.1);
    }

    [Fact]
    public void RegeneratingKeepsLockedCornersExactly()
    {
        int made = 0;
        const int Tracks = 15;
        for (int i = 0; i < Tracks; i++)
        {
            var design = DesignBuilder.FromTrack(Generate(i))!;
            int n = design.Corners.Length;
            design = design with { Corners = [.. design.Corners.Select((c, k) => c with { Locked = k < n / 3 || k > n * 3 / 4 })] };
            var clock = Stopwatch.StartNew();
            var next = SectionGenerator.Regenerate(design, "new", Cancel);
            output.WriteLine($"{i}: {(next is null ? "nothing fits" : $"{n} to {next.Corners.Length} pieces")} in {clock.ElapsedMilliseconds} ms");
            if (next is null)
            {
                continue;
            }

            made++;
            Assert.Equal(design.Corners.Where(c => c.Locked).Select(c => (c.Points[0], c.Radius)), next.Corners.Where(c => c.Locked).Select(c => (c.Points[0], c.Radius)));
            var (a, b) = (DesignShape.Create(design), DesignShape.Create(next));
            Assert.Null(b.Problem);
            for (int k = 0; k < n / 3; k++)
            {
                Assert.Equal(a.Corners[k].Turn, b.Corners[k].Turn, 6);
                Assert.InRange(b.Corners[k].Radius, a.Corners[k].Radius * 0.99, design.Corners[k].Radius * 1.001);
            }

            Assert.StartsWith("lap", Drive(TrackMeshBuilder.Build(DesignBuilder.Build(next), Cancel)));
            Assert.Equal(next.Corners.Select(c => c.Points[0]), SectionGenerator.Regenerate(design, "new", Cancel)!.Corners.Select(c => c.Points[0]));
        }

        Assert.True(made >= Tracks - 2, $"Only {made} worked");
    }

    [Fact]
    public void ShakyDrawingsBecomeCleanTracks()
    {
        int made = 0;
        for (int i = 0; i < 15; i++)
        {
            var track = Generate(i);
            var random = new Random(i);
            double wobbleX = 0, wobbleY = 0;
            var line = new List<MapPoint>();
            for (int k = 40; k < track.Count + 35; k += 5)
            {
                wobbleX = (wobbleX * 0.7) + ((random.NextDouble() - 0.5) * 6);
                wobbleY = (wobbleY * 0.7) + ((random.NextDouble() - 0.5) * 6);
                line.Add(new MapPoint(track.X[k % track.Count] + wobbleX, track.Y[k % track.Count] + wobbleY));
            }

            try
            {
                var design = SketchCleaner.Clean(line, new TrackWeights(), "s", Cancel);
                var shape = DesignShape.Create(design);
                double off = Gap(track, shape).Max();
                output.WriteLine($"{i}: {track.Corners.Count} corners drawn, {shape.Corners.Count(c => c.Number is not null)} found, furthest {off:F0} m, start straight {shape.Corners[0].Start:F0} m");
                Assert.InRange(off, 0, 60);
                Assert.StartsWith("lap", Drive(TrackMeshBuilder.Build(DesignBuilder.Build(design), Cancel)));
                made++;
            }
            catch (ArgumentException problem)
            {
                output.WriteLine($"{i}: {problem.Message}");
            }
        }

        Assert.True(made >= 13, $"Only {made} worked");
    }

    [Fact]
    public void BadDrawingsGiveAReason()
    {
        static MapPoint[] Ring(double size, Func<double, MapPoint> shape) => [.. Enumerable.Range(0, 200).Select(i => shape(i * Math.PI / 100) * size)];
        static void Refused(MapPoint[] line, string about) =>
            Assert.Contains(about, Assert.Throws<ArgumentException>(() => SketchCleaner.Clean(line, new TrackWeights(), "s", Cancel)).Message);
        Refused(Ring(100, a => new MapPoint(Math.Cos(a), Math.Sin(a))), "too short");
        Refused(Ring(600, a => new MapPoint(Math.Sin(a), Math.Sin(3 * a) * 0.6)), "cross");
        Refused([new(0, 0), new(1000, 0), new(2000, 50)], "near where you started");
        var oval = SketchCleaner.Clean(Ring(500, a => new MapPoint(Math.Cos(a) * 1.6, Math.Sin(a))), new TrackWeights(), "s", Cancel);
        Assert.Null(DesignShape.Create(oval).Problem);
    }

    [Fact]
    public void LandCanBeRaisedWithoutMovingTheRoad()
    {
        var design = DesignBuilder.FromTrack(Generate(4))!;
        var plain = DesignBuilder.Build(design);
        var at = new MapPoint(plain.X.Max() + 700, plain.Y[0]);
        var hill = DesignEdits.ShapeLand(DesignEdits.ShapeLand(design, at, 200, 10), at, 200, 10);
        Assert.Single(hill.Land.Bumps);
        var track = DesignBuilder.Build(hill);
        Assert.Equal(plain.Z, track.Z);
        Assert.Equal(20, track.NaturalGround(at.X, at.Y) - plain.NaturalGround(at.X, at.Y), 6);
        Assert.Empty(DesignEdits.ShapeLand(hill, at, 200, -20).Land.Bumps);
    }

    [Fact]
    public void EditedTracksSaveAndOpenAndCanBeEditedAgain()
    {
        var design = DesignBuilder.FromTrack(Generate(6))!;
        design = DesignEdits.SetRadius(DesignEdits.ShapeLand(design, new MapPoint(100, 100), 150, 8), 2, 55);
        design = design.With(3, design.Corners[3] with { Lift = 4, Locked = true });
        var track = DesignBuilder.Build(design);
        string json = TrackFile.ToJson(track);
        var back = TrackFile.FromJson(json);
        Assert.Equal(track.X, back.X);
        Assert.Equal(track.Z, back.Z);
        Assert.Equal(track.LapTime, back.LapTime, 6);
        Assert.Equal(track.NaturalGround(90, 120), back.NaturalGround(90, 120));
        var again = DesignBuilder.FromTrack(back)!;
        Assert.Equal(design.Corners.Select(c => (c.Radius, c.Lift, c.Locked, c.Points.Length, c.Points[0])), again.Corners.Select(c => (c.Radius, c.Lift, c.Locked, c.Points.Length, c.Points[0])));
        Assert.Equal(track.X, DesignBuilder.Build(again).X);

        const string Start = "\"design\":{\"corners\":[";
        Assert.Contains(Start, json);
        Assert.Throws<InvalidDataException>(() => TrackFile.FromJson(json.Replace(Start, Start + "null,")));
    }

    private static string Drive(TrackModel model)
    {
        var car = new Car(new TrackSurface(model));
        var driver = new AutoDriver(model.Track, model.Curve);
        double start = model.Track.StartLine - 8, time = 0, last = start, travelled = 0, length = model.Track.Length;
        car.Place(model.Curve, start);
        while (travelled < length && time < model.Track.LapTime * 2)
        {
            car.Step(driver.Drive(car));
            time += Car.StepTime;
            double step = car.Distance - last;
            travelled += step - (Math.Round(step / length) * length);
            last = car.Distance;
        }

        return travelled >= length ? $"lap {time:F0} s, estimate {model.Track.LapTime:F0} s" : $"stopped after {travelled:F0} m at {car.Distance:F0}";
    }

    /// <summary>Distance from points on a track to the nearest point of a shape.</summary>
    private static List<double> Gap(Circuit track, DesignShape shape)
    {
        var gaps = new List<double>();
        for (int i = 0; i < track.Count; i += 2)
        {
            double best = double.PositiveInfinity;
            for (int k = 0; k < shape.X.Length; k++)
            {
                int j = (k + 1) % shape.X.Length;
                double sx = shape.X[j] - shape.X[k], sy = shape.Y[j] - shape.Y[k];
                double t = Math.Clamp((((track.X[i] - shape.X[k]) * sx) + ((track.Y[i] - shape.Y[k]) * sy)) / ((sx * sx) + (sy * sy)), 0, 1);
                best = Math.Min(best, Maths.Hypot(shape.X[k] + (sx * t) - track.X[i], shape.Y[k] + (sy * t) - track.Y[i]));
            }

            gaps.Add(best);
        }

        return gaps;
    }

    private static Circuit Generate(int i) => TrackGenerator.Generate(
        $"e{i}", new TrackWeights(3.5 + (i % 8 * 0.5), 9 + (i % 12), i * 7 % 101, i * 13 % 101, i * 29 % 101), Cancel)!;
}
