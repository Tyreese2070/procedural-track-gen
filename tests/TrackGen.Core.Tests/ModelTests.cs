using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Core.Tests;

public class ModelTests(ITestOutputHelper output)
{
    public static TheoryData<string, double, int, double> Cases => new()
    {
        { "1", 5.4, 15, 50 },
        { "2", 7, 19, 100 },
        { "3", 3.5, 14, 100 },
        { "4", 5.4, 15, 0 },
        { "spa", 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void CurveIsSmoothAllTheWayRound(string seed, double length, int corners, double elevation)
    {
        var track = Load(seed, length, corners, elevation);
        var curve = new TrackCurve(track);
        var previous = curve.At(-0.1);
        double sharpest = 0, where = 0;
        for (double s = 0; s < track.Length; s += 0.1)
        {
            var p = curve.At(s);
            Assert.InRange(Math.Sqrt(Math.Pow(p.X - previous.X, 2) + Math.Pow(p.Y - previous.Y, 2)), 0.08, 0.12);
            Assert.InRange(Math.Abs(p.Z - previous.Z), 0, 0.02);
            double turn = Math.Abs((p.TangentX * previous.TangentY) - (p.TangentY * previous.TangentX));
            (sharpest, where) = turn > sharpest ? (turn, s) : (sharpest, where);
            Assert.InRange(Math.Abs(p.Grade - previous.Grade), 0, 0.002);
            previous = p;
        }

        output.WriteLine($"{seed}: tightest radius {0.1 / sharpest:F1} m at {where:F0} m");
        Assert.InRange(sharpest, 0, seed == "spa" ? 0.015 : 0.012); // the survey has La Source at about 8 m radius
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void MeshesAreValidAndLandStaysBelowTheRoad(string seed, double length, int corners, double elevation)
    {
        var track = Load(seed, length, corners, elevation);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var model = TrackMeshBuilder.Build(track, TestContext.Current.CancellationToken);
        output.WriteLine($"{seed}: {clock.ElapsedMilliseconds} ms, {model.Meshes.Count} meshes, {model.Meshes.Sum(m => m.Indices.Length / 3):N0} triangles");

        Assert.Equal(model.Meshes.Count, model.Meshes.Select(m => m.Name).Distinct().Count());
        foreach (var mesh in model.Meshes)
        {
            Assert.True(mesh.Positions.All(float.IsFinite) && mesh.Normals.All(float.IsFinite), mesh.Name);
            Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.VertexCount - 1));
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                Assert.True(UpwardArea(mesh, t) > -1e-3, $"{mesh.Name} has a triangle facing down");
            }
        }

        var land = new LandLookup(model.Meshes.Where(m => m.Kind == MeshKind.Land));
        double smallest = double.PositiveInfinity;
        for (double s = 0; s < track.Length; s += 1.7)
        {
            var p = model.Curve.At(s);
            for (double across = -p.WidthLeft; across <= p.WidthRight; across += 0.9)
            {
                smallest = Math.Min(smallest, p.HeightAcross(across) - land.Height(p.X + (p.NormalX * across), p.Y + (p.NormalY * across)));
            }
        }

        output.WriteLine($"{seed}: smallest gap from land up to road {smallest:F2} m");
        Assert.True(smallest > 0.05, $"Land comes within {smallest:F2} m of the road surface");

        // The outer edge of every verge must end below the land, or there would be a visible gap.
        double highest = double.NegativeInfinity;
        foreach (var verge in model.Meshes.Where(m => m.Name.StartsWith("VERGE")))
        {
            var used = verge.Indices.ToHashSet();
            for (int v = verge.Name.Contains("_R_") ? 3 : 0; v < verge.VertexCount; v += 4)
            {
                if (!used.Contains(v))
                {
                    continue;
                }

                double x = verge.Positions[v * 3], y = verge.Positions[(v * 3) + 1];
                double above = verge.Positions[(v * 3) + 2] - land.Height(x, y);
                if (above > -0.1)
                {
                    model.Ground.Height(x, y, out double distance);
                    int near = Enumerable.Range(0, track.Count).MinBy(i => Math.Pow(track.X[i] - x, 2) + Math.Pow(track.Y[i] - y, 2));
                    output.WriteLine($"  {verge.Name} at {near * track.Spacing:F0} m: {above:F2} m above land, {distance:F1} m from centre, natural {track.NaturalGround(x, y) - track.Z[near]:F1} m from road height");
                }

                highest = Math.Max(highest, above);
            }
        }

        output.WriteLine($"{seed}: verge edge at most {highest:F2} m above the land");
        Assert.True(highest < 0, $"A verge edge floats {highest:F2} m above the land");
    }

    private static Circuit Load(string seed, double length, int corners, double elevation)
    {
        if (seed == "spa")
        {
            string file = ReferenceData.PathTo("spa.json");
            Assert.SkipUnless(File.Exists(file), "Spa data is optional");
            return SurveyedCircuit.Load(File.ReadAllText(file));
        }

        return TrackGenerator.Generate(seed, new TrackWeights(length, corners, Elevation: elevation), TestContext.Current.CancellationToken)!;
    }

    private static double UpwardArea(MeshData m, int t)
    {
        int a = m.Indices[t] * 3, b = m.Indices[t + 1] * 3, c = m.Indices[t + 2] * 3;
        return ((m.Positions[b] - m.Positions[a]) * (double)(m.Positions[c + 1] - m.Positions[a + 1]))
            - ((m.Positions[b + 1] - m.Positions[a + 1]) * (double)(m.Positions[c] - m.Positions[a]));
    }

    /// <summary>Reads heights off the actual land triangles.</summary>
    private sealed class LandLookup
    {
        private readonly Dictionary<(int X, int Y), double> _heights = [];

        public LandLookup(IEnumerable<MeshData> meshes)
        {
            foreach (var m in meshes)
            {
                for (int v = 0; v < m.VertexCount; v++)
                {
                    _heights[Key(m.Positions[v * 3], m.Positions[(v * 3) + 1])] = m.Positions[(v * 3) + 2];
                }
            }
        }

        public double Height(double x, double y)
        {
            int i = (int)Math.Floor(x / TrackMeshBuilder.LandCell), j = (int)Math.Floor(y / TrackMeshBuilder.LandCell);
            double u = (x / TrackMeshBuilder.LandCell) - i, v = (y / TrackMeshBuilder.LandCell) - j;
            double right = _heights[(i + 1, j)], below = _heights[(i, j + 1)];
            return u + v <= 1
                ? _heights[(i, j)] + ((right - _heights[(i, j)]) * u) + ((below - _heights[(i, j)]) * v)
                : _heights[(i + 1, j + 1)] + ((below - _heights[(i + 1, j + 1)]) * (1 - u)) + ((right - _heights[(i + 1, j + 1)]) * (1 - v));
        }

        private static (int X, int Y) Key(double x, double y) =>
            ((int)Math.Round(x / TrackMeshBuilder.LandCell), (int)Math.Round(y / TrackMeshBuilder.LandCell));
    }
}
