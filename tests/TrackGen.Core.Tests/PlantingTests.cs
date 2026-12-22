using System.Diagnostics;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;
using TrackGen.Core.Track;

namespace TrackGen.Core.Tests;

public class PlantingTests(ITestOutputHelper output)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void NothingGrowsOnTheCircuit()
    {
        int most = 0, least = int.MaxValue;
        for (int seed = 1; seed <= 100; seed++)
        {
            var (track, plants, _) = Plant($"{seed}");
            (most, least) = (Math.Max(most, plants.Count), Math.Min(least, plants.Count));
            var cells = plants.ToLookup(p => ((int)Math.Floor(p.X / 50), (int)Math.Floor(p.Y / 50)));
            for (int i = 0; i < track.Count; i += 2)
            {
                int cx = (int)Math.Floor(track.X[i] / 50), cy = (int)Math.Floor(track.Y[i] / 50);
                foreach (var p in Enumerable.Range(-2, 5).SelectMany(a => Enumerable.Range(-2, 5).SelectMany(b => cells[(cx + a, cy + b)])))
                {
                    double dx = p.X - track.X[i], dy = p.Y - track.Y[i];
                    double across = (dx * track.NormalX[i]) + (dy * track.NormalY[i]), along = (dy * track.NormalX[i]) - (dx * track.NormalY[i]);
                    if (Math.Abs(along) > 2)
                    {
                        continue;
                    }

                    // Walls near a bend can cross their own inside, where only the nearest part of the lap counts.
                    double wall = (across > 0 ? track.Right : track.Left).Wall[i];
                    double needed = Math.Min(wall < TrackSide.NoWall ? wall : 0, 60);
                    Assert.True(Math.Abs(across) > needed, $"Seed {seed}: {p.Kind} stands {Math.Abs(across):F1} m from the middle, barrier at {needed:F1} m");
                }
            }
        }

        output.WriteLine($"{least} to {most} plants");
        Assert.InRange(least, 5000, most);
        Assert.InRange(most, least, 150000);
    }

    [Fact]
    public void TheSameTrackGetsTheSamePlants()
    {
        var first = Plant("4");
        Assert.Equal(first.Plants, Plant("4").Plants);
        output.WriteLine($"{first.Plants.Count} plants in {first.Time} ms: {string.Join(", ", first.Plants.CountBy(p => p.Kind))}, extra {first.Plants.Count(p => p.Extra)}");
    }

    [Fact]
    public void BladesOfGrassGrowOnlyOnGrass()
    {
        var model = TrackMeshBuilder.Build(TrackGenerator.Generate("4", new TrackWeights(), Cancel)!, Cancel);
        int count = 0;
        for (int i = 0; i < GrassStrip.Count(model); i += 9)
        {
            foreach (int side in (int[])[1, -1])
            {
                foreach (var t in GrassStrip.Plant(model, i, side))
                {
                    var near = Enumerable.Range(0, (int)GrassStrip.Length * 2).Select(k => (i * GrassStrip.Length) + (k / 2.0))
                        .MinBy(s => Maths.Hypot(model.Curve.At(s).X - t.X, model.Curve.At(s).Y - t.Y));
                    var p = model.Curve.At(near);
                    double offset = Math.Abs(((t.X - p.X) * p.NormalX) + ((t.Y - p.Y) * p.NormalY)), past = offset - (side > 0 ? p.WidthRight : p.WidthLeft);
                    Assert.True(past > 0.1, $"Grass {past:F2} m past the road edge at {near:F0} m");
                    Assert.InRange(t.Z, p.Z - 6, p.Z + 6);
                    count++;
                }
            }
        }

        output.WriteLine($"{count} tufts");
        Assert.True(count > 5000);
    }

    private static (Circuit Track, IReadOnlyList<Plant> Plants, long Time) Plant(string seed)
    {
        var track = TrackGenerator.Generate(seed, new TrackWeights(), Cancel)!;
        var curve = new TrackCurve(track);
        var ground = new GroundModel(track, curve);
        var beside = new CrossSection(track, curve, ground);
        var clock = Stopwatch.StartNew();
        var plants = Planting.Create(track, curve, ground, beside, Trackside.Create(track, curve, ground, beside, Cancel), Cancel).Plants;
        return (track, plants, clock.ElapsedMilliseconds);
    }
}
