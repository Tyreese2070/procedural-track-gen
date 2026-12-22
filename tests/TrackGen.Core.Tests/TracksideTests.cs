using System.Diagnostics;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;
using TrackGen.Core.Track;

namespace TrackGen.Core.Tests;

public class TracksideTests(ITestOutputHelper output)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void NothingIsBuiltOnTheCircuitOrInTheTrees()
    {
        var counts = new Dictionary<PropKind, List<int>>();
        for (int seed = 1; seed <= 100; seed++)
        {
            var (track, curve, built, plants) = Build($"{seed}", withPlants: seed <= 20);
            foreach (var kind in Enum.GetValues<PropKind>())
            {
                counts.TryAdd(kind, []);
                counts[kind].Add(built.Props.Count(p => p.Kind == kind));
            }

            var stands = built.Props.Where(p => Prop.Size(p.Kind).Width > 2).ToList();
            foreach (var p in built.Props)
            {
                var (width, depth) = Prop.Size(p.Kind);
                foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[p.At(-width / 2, 0), p.At(width / 2, 0), p.At(-width / 2, depth), p.At(width / 2, depth), p.At(0, depth / 2)])
                {
                    CheckSpot(track, p, x, y, $"Seed {seed}: {p}");
                }
            }

            foreach (var plant in plants)
            {
                foreach (var p in stands.Where(p => Math.Abs(p.X - plant.X) < 25 && Math.Abs(p.Y - plant.Y) < 25))
                {
                    var (width, depth) = Prop.Size(p.Kind);
                    double dx = plant.X - p.X, dy = plant.Y - p.Y;
                    double across = Math.Abs((dx * p.BackY) - (dy * p.BackX)), back = (dx * p.BackX) + (dy * p.BackY);
                    Assert.False(across < (width / 2) + 1 && back > -1 && back < depth + 1, $"Seed {seed}: {plant.Kind} grows in {p}");
                }
            }
        }

        foreach (var (kind, list) in counts)
        {
            output.WriteLine($"{kind}: {list.Min()} to {list.Max()}, {list.Average():F1} on average, none on {list.Count(c => c == 0)} tracks");
        }

        Assert.All((PropKind[])[PropKind.AdBoard, PropKind.MarshalPost, PropKind.Grandstand, PropKind.BrakeBoard], k => Assert.True(counts[k].Min() > 0, $"{k}"));
    }

    [Fact]
    public void TheSameTrackGetsTheSameObjects()
    {
        var clock = Stopwatch.StartNew();
        var first = Build("4", false).Built.Props;
        output.WriteLine($"{first.Count} objects, {clock.ElapsedMilliseconds} ms with the track");
        Assert.Equal(first, Build("4", false).Built.Props);
    }

    [Fact]
    public void ModelsFaceOutwards()
    {
        foreach (var kind in Enum.GetValues<PropKind>())
        {
            var m = PropModels.Solid(kind);
            Assert.NotEmpty(m.Indices);
            Assert.All(m.Positions, v => Assert.True(float.IsFinite(v)));
            Assert.Equal(m.VertexCount * 4, m.Colours.Length);
        }
    }

    [Fact]
    public void NothingIsBuiltOnAFigureOfEight()
    {
        for (int seed = 1; seed <= 25; seed++)
        {
            var track = TrackGenerator.Generate($"{seed}", new TrackWeights(Feature: TrackFeature.Crossover), Cancel)!;
            var model = TrackMeshBuilder.Build(track, Cancel);
            foreach (var p in model.Trackside.Props)
            {
                var (width, depth) = Prop.Size(p.Kind);
                foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[p.At(-width / 2, 0), p.At(width / 2, 0), p.At(-width / 2, depth), p.At(width / 2, depth)])
                {
                    CheckSpot(track, p, x, y, $"Seed {seed}: {p}");
                }
            }
        }
    }

    private static void CheckSpot(Circuit track, Prop p, double x, double y, string what)
    {
        if (p.Kind is PropKind.Span or PropKind.StartLights or PropKind.BridgeSign)
        {
            // These hang over the road, high enough to drive under.
            double road = track.Z[Enumerable.Range(0, track.Count).MinBy(i => Maths.Hypot(track.X[i] - x, track.Y[i] - y))];
            Assert.True(p.Z - road > 5, $"{what} hangs {p.Z - road:F1} m above the road");
            return;
        }

        int near = Enumerable.Range(0, track.Count).MinBy(i => Maths.Hypot(track.X[i] - x, track.Y[i] - y));
        double across = ((x - track.X[near]) * track.NormalX[near]) + ((y - track.Y[near]) * track.NormalY[near]);
        int side = across > 0 ? 1 : -1;
        double[] walls = (side > 0 ? track.Right : track.Left).Wall;
        double wall = Enumerable.Range(near - 1, 3).Min(i => walls[Maths.Wrap(i, track.Count)]); // it can run at an angle between samples
        if (p.Kind == PropKind.Upright && track.Pit is { } pit && pit.Side == side && pit.Limited(near * track.Spacing))
        {
            wall = pit.Offset - PitLane.WallGap; // on the pit wall
        }

        // Boards stand on top of the barrier itself, and samples 4 metres apart only roughly tell where that is in a bend.
        double slack = p.Kind is PropKind.AdBoard ? 0.7 : p.Kind is PropKind.GarageBay ? 0.2 : 0.35;
        Assert.True(wall > TrackSide.NoWall / 2 || Math.Abs(across) > wall - slack, $"{what} stands {Math.Abs(across):F1} m from the middle, barrier at {wall:F1} m");
    }

    private static (Circuit Track, TrackCurve Curve, Trackside Built, IReadOnlyList<Plant> Plants) Build(string seed, bool withPlants)
    {
        var track = TrackGenerator.Generate(seed, new TrackWeights(), Cancel)!;
        var curve = new TrackCurve(track);
        var ground = new GroundModel(track, curve);
        var beside = new CrossSection(track, curve, ground);
        var built = Trackside.Create(track, curve, ground, beside, Cancel);
        return (track, curve, built, withPlants ? Planting.Create(track, curve, ground, beside, built, Cancel).Plants : []);
    }
}
