using System.Diagnostics;
using TrackGen.Core.Editing;
using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;
using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class FeatureTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(TrackFeature.Crossover)]
    [InlineData(TrackFeature.BankedCorner)]
    [InlineData(TrackFeature.Corkscrew)]
    [InlineData(TrackFeature.LongCorner)]
    [InlineData(TrackFeature.OpeningCorner)]
    public void EveryFeatureCanBeBuiltIn(TrackFeature feature)
    {
        int made = 0, relaxed = 0;
        double slowest = 0, steepest = 0, bank = 0, least = 99, sharpest = 0;
        const int Tracks = 40;
        for (int i = 0; i < Tracks; i++)
        {
            var weights = (i % 2 == 0 ? new TrackWeights() : new TrackWeights(3.5 + (i % 8 * 0.5), 9 + (i % 12), i * 7 % 101, i * 13 % 101, i * 29 % 101)) with { Feature = feature };
            var clock = Stopwatch.StartNew();
            var t = TrackGenerator.Generate($"f{i}", weights, TestContext.Current.CancellationToken);
            slowest = Math.Max(slowest, clock.Elapsed.TotalSeconds);
            if (t is null)
            {
                output.WriteLine($"None for {weights}");
                continue;
            }

            made++;
            relaxed += t.RelaxedCorners is null ? 0 : 1;
            steepest = Math.Max(steepest, t.Grade.Max(Math.Abs));
            sharpest = Math.Max(sharpest, t.VerticalCurvature.Max(Math.Abs));
            bank = Math.Max(bank, t.Bank.Max(Math.Abs));
            Assert.Equal(feature == TrackFeature.Crossover, t.Bridge is not null);
            if (t.Bridge is { } b)
            {
                double Height(double s) => t.Z[Maths.Wrap(Maths.Round(s / t.Spacing), t.Count)];
                least = Math.Min(least, Height(b.Upper) - Height(b.Lower));
            }
        }

        output.WriteLine($"{feature}: {made} of {Tracks}, {relaxed} with other corner counts, slowest {slowest:F1} s, slopes to {steepest * 100:F0}%, sharpest crest radius {1 / sharpest:F0} m, bank {Math.Atan(bank) / Maths.Degree:F1}, bridge at least {least:F1} m up");
        Assert.InRange(made, Tracks - 1, Tracks);
        Assert.InRange(steepest, 0, 0.23);
    }

    [Fact]
    public void OneRoadPassesWellAboveTheOther()
    {
        double least = 99, most = 0, cliff = 0, under = 99;
        int edited = 0, refused = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            var model = Build(seed, TrackFeature.Crossover);
            var (track, curve) = (model.Track, model.Curve);
            var (over, below) = track.Bridge!.Value;
            var low = curve.At(below);
            double gap = curve.At(over).Z - low.Z;
            (least, most) = (Math.Min(least, gap), Math.Max(most, gap));
            Assert.Contains(model.Meshes, m => m.Kind == MeshKind.Bridge);

            // The lower road must be clear of earth, right across and all the way under the bridge.
            for (double d = -45; d <= 45; d += 3)
            {
                var p = curve.At(below + d);
                for (double across = -p.WidthLeft; across <= p.WidthRight; across += 2)
                {
                    double land = model.Ground.Height(p.X + (p.NormalX * across), p.Y + (p.NormalY * across));
                    Assert.True(land < p.HeightAcross(across) + 0.15, $"Seed {seed}: earth {land - p.Z:F1} m above the lower road");
                }
            }

            // The land under the bridge stays below the deck, and has no cliffs.
            for (double x = -70; x <= 70; x += 2)
            {
                for (double y = -70; y <= 70; y += 2)
                {
                    cliff = Math.Max(cliff, Math.Abs(model.Ground.Height(low.X + x, low.Y + y) - model.Ground.Height(low.X + x + 2, low.Y + y)) / 2);
                }
            }

            for (double d = -20; d <= 20; d += 2)
            {
                var p = curve.At(over + d);
                under = Math.Min(under, p.Z - model.Ground.Height(p.X, p.Y));
            }

            // Lap after lap by the computer driver, over and under.
            var car = new Car(new TrackSurface(model));
            var driver = new AutoDriver(track, curve);
            car.Place(curve, track.StartLine);
            double time = 0, last = car.Distance, gone = 0;
            while (gone < track.Length && time < track.LapTime * 1.6)
            {
                car.Step(driver.Drive(car));
                time += Car.StepTime;
                double step = car.Distance - last;
                step -= Math.Round(step / track.Length) * track.Length;
                Assert.True(Math.Abs(step) < 3, $"Seed {seed}: jumped {step:F0} m at {car.Distance:F0}");
                (gone, last) = (gone + step, car.Distance);
            }

            Assert.True(gone >= track.Length, $"Seed {seed}: stopped after {gone:F0} m");

            // It opens in the editor, and rebuilding it gives a bridge again.
            var design = DesignBuilder.FromTrack(track)!;
            Assert.Null(DesignShape.Create(design).Problem);
            for (int c = 0; c < design.Corners.Length; c += 3)
            {
                var apex = DesignShape.Create(design).Corners[c].Apex;
                var next = DesignEdits.MoveCorner(design, c, apex + new MapPoint(20, -15));
                if (DesignShape.Create(next).Problem is not null)
                {
                    refused++;
                    continue;
                }

                edited++;
                design = next;
            }

            Assert.NotNull(DesignBuilder.Build(design).Bridge);
        }

        output.WriteLine($"Bridges {least:F1} to {most:F1} m up, steepest land {cliff * 100:F0}%, at least {under:F1} m under the deck, {edited} edits, {refused} refused");
        Assert.True(least > Crossing.Rise - 0.4);
        Assert.InRange(cliff, 0, 1.7);
    }

    [Fact]
    public void AFigureOfEightCanBeDrawn()
    {
        int made = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            var track = Build(seed, TrackFeature.Crossover).Track;
            var line = Enumerable.Range(0, track.Count / 5).Select(k => new MapPoint(track.X[k * 5], track.Y[k * 5])).ToList();
            try
            {
                Assert.NotNull(DesignBuilder.Build(SketchCleaner.Clean(line, new TrackWeights(), "s", TestContext.Current.CancellationToken)).Bridge);
                made++;
            }
            catch (ArgumentException problem)
            {
                output.WriteLine($"{seed}: {problem.Message}");
            }
        }

        Assert.True(made >= 10, $"{made} of 12");
    }

    private static TrackModel Build(int seed, TrackFeature feature) => TrackMeshBuilder.Build(
        TrackGenerator.Generate($"{seed}", new TrackWeights(Feature: feature), TestContext.Current.CancellationToken)!, TestContext.Current.CancellationToken);
}
