using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;
using TrackGen.Core.Storage;

namespace TrackGen.Core.Tests;

public class TerrainTests(ITestOutputHelper output)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Terrain.Desert)]
    [InlineData(Terrain.Beach)]
    [InlineData(Terrain.City)]
    public void TerrainNeverChangesTheTrack(Terrain terrain)
    {
        for (int seed = 1; seed <= 8; seed++)
        {
            var plain = Build($"{seed}", Terrain.Forest);
            var other = Build($"{seed}", terrain);
            Assert.Equal(plain.Track.X, other.Track.X);
            Assert.Equal(plain.Track.Z, other.Track.Z);

            // The car must find the same ground everywhere it can reach.
            for (double s = 0; s < plain.Track.Length; s += 37)
            {
                var p = plain.Curve.At(s);
                foreach (int side in (int[])[1, -1])
                {
                    double half = side > 0 ? p.WidthRight : p.WidthLeft, wall = plain.Curve.Read((side > 0 ? plain.Track.Right : plain.Track.Left).Wall, s);
                    for (double past = -2; half + past < Math.Min(wall, 45); past += 3)
                    {
                        Assert.Equal(plain.Beside.HeightBeyond(p, s, side, past), other.Beside.HeightBeyond(p, s, side, past), 2);
                    }
                }
            }
        }
    }

    [Fact]
    public void TheSeaStaysOffTheTrack()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var model = Build($"{seed}", Terrain.Beach);
            double sea = model.Ground.Around.SeaLevel!.Value;
            Assert.True(sea < model.Track.Z.Min() - 3);
            for (int i = 0; i < model.Track.Count; i++)
            {
                Assert.True(model.Ground.Around.PastShore(model.Track.X[i], model.Track.Y[i]) < -100);
            }

            Assert.Contains(model.Meshes, m => m.Kind == MeshKind.Sea);
            Assert.All(model.Planting.Plants, p => Assert.True(p.Z > sea, $"Seed {seed}: {p} grows in the sea at {sea:F1}"));
        }
    }

    [Fact]
    public void CityBuildingsKeepAwayFromTheTrack()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var model = Build($"{seed}", Terrain.City);
            var buildings = model.Trackside.Props.Where(p => p.Kind == PropKind.Building).ToList();
            Assert.True(buildings.Count > 100, $"Seed {seed}: {buildings.Count}");
            double closest = double.PositiveInfinity;
            foreach (var b in buildings)
            {
                foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[b.At(-0.5, 0), b.At(0.5, 0), b.At(-0.5, 1), b.At(0.5, 1), b.At(0, 0.5)])
                {
                    int near = Enumerable.Range(0, model.Track.Count).MinBy(i => Maths.Hypot(model.Track.X[i] - x, model.Track.Y[i] - y));
                    double away = Maths.Hypot(model.Track.X[near] - x, model.Track.Y[near] - y);
                    double wall = Math.Min(model.Track.Right.Wall[near], model.Track.Left.Wall[near]);
                    closest = Math.Min(closest, away - Math.Min(wall, 60));
                }
            }

            output.WriteLine($"Seed {seed}: {buildings.Count} buildings, closest {closest:F0} m behind a barrier");
            Assert.True(closest > 5);
        }
    }

    [Fact]
    public void TerrainIsSavedWithTheTrack()
    {
        var track = TrackGenerator.Generate("4", new TrackWeights(), Cancel)!;
        track.Terrain = Terrain.Beach;
        string json = TrackFile.ToJson(track);
        Assert.Equal(Terrain.Beach, TrackFile.FromJson(json).Terrain);
        Assert.Equal(Terrain.Forest, TrackFile.FromJson(json.Replace(",\"terrain\":\"Beach\"", "", StringComparison.Ordinal)).Terrain); // files from before
    }

    private static TrackModel Build(string seed, Terrain terrain)
    {
        var track = TrackGenerator.Generate(seed, new TrackWeights(), Cancel)!;
        track.Terrain = terrain;
        return TrackMeshBuilder.Build(track, Cancel);
    }
}
