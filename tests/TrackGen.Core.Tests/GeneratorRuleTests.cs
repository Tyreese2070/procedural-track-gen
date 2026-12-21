using TrackGen.Core.Generation;
using TrackGen.Core.Track;

namespace TrackGen.Core.Tests;

/// <summary>Rules every generated circuit must follow, checked over many seeds and slider positions.</summary>
public class GeneratorRuleTests(ITestOutputHelper output)
{
    [Fact]
    public void ManyTracksFollowTheRules()
    {
        // TRACKGEN_SEEDS=1000 runs the long version.
        int count = int.TryParse(Environment.GetEnvironmentVariable("TRACKGEN_SEEDS"), out int n) ? n : 120;
        var picker = new SeededRandom("rule tests");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double slowest = 0;
        for (int i = 0; i < count; i++)
        {
            var weights = i % 3 == 0
                ? new TrackWeights()
                : new TrackWeights(
                    Math.Round(picker.Range(3.5, 7), 1), picker.Int(9, 20), picker.Int(0, 20) * 5, picker.Int(0, 20) * 5, picker.Int(0, 20) * 5);
            double before = clock.Elapsed.TotalMilliseconds;
            var track = TrackGenerator.Generate($"rule {i}", weights, TestContext.Current.CancellationToken);
            slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds - before);
            Assert.True(track is not null, $"No track for seed 'rule {i}' with {weights}");
            CheckRules(track, weights, $"seed 'rule {i}' with {weights}");
        }

        output.WriteLine($"{count} tracks, average {clock.Elapsed.TotalMilliseconds / count:F0} ms, slowest {slowest:F0} ms");
    }

    [Fact]
    public void SameRecipeGivesTheSameTrack()
    {
        var weights = new TrackWeights(6, 17, 40, 70, 80);
        var a = TrackGenerator.Generate("repeat", weights, TestContext.Current.CancellationToken)!;
        var b = TrackGenerator.Generate("repeat", weights, TestContext.Current.CancellationToken)!;

        Assert.Equal(a.X, b.X);
        Assert.Equal(a.Y, b.Y);
        Assert.Equal(a.Z, b.Z);
        Assert.Equal(a.LineOffset, b.LineOffset);
        Assert.Equal(a.LapTime, b.LapTime);
    }

    [Fact]
    public void GeneratingCanBeCancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => TrackGenerator.Generate("x", new TrackWeights(), source.Token));
    }

    private static void CheckRules(Circuit t, TrackWeights w, string what)
    {
        double[][] numbers = [t.X, t.Y, t.Z, t.Curvature, t.Grade, t.LineOffset, t.LineX, t.LineY, t.Speed, t.Acceleration];
        Assert.True(numbers.All(list => list.All(double.IsFinite)), $"Invalid numbers: {what}");
        for (int i = 0; i < t.Count; i++)
        {
            int j = (i + 1) % t.Count;
            double step = Math.Sqrt(Math.Pow(t.X[j] - t.X[i], 2) + Math.Pow(t.Y[j] - t.Y[i], 2));
            Assert.True(Math.Abs(step - t.Spacing) < 0.2, $"Gap of {step:F2} m at {i}: {what}");
            Assert.True(Math.Abs(t.Z[j] - t.Z[i] - (t.Grade[i] * t.Spacing)) < 0.05, $"Height jump at {i}: {what}");
            Assert.True(t.LineOffset[i] < t.WidthRight[i] && t.LineOffset[i] > -t.WidthLeft[i], $"Line leaves the road at {i}: {what}");
            Assert.True(Math.Abs(t.Grade[i]) < 0.155, $"Too steep at {i}: {what}");
            Assert.True(t.Speed[i] is > 4 and < 100, $"Odd speed at {i}: {what}");
            if (i * t.Spacing < t.StartStraight - 40)
            {
                Assert.True(Math.Abs(t.Grade[i]) < 0.02, $"Start straight slopes at {i}: {what}");
            }
        }

        Assert.True(TrackGen.Core.Generation.LayoutBuilder.Clearance(t) >= 74.9, $"Parts of the lap are too close: {what}");
        Assert.True(Math.Abs((t.Length / 1000 / w.Length) - 1) < 0.15, $"Length {t.Length:F0} m: {what}");
    }
}
