using System.Text.Json;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Line;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Core.Tests;

/// <summary>Checks the C# generator against the browser concept, one step at a time and then as a whole.</summary>
public class PortTests(ITestOutputHelper output)
{
    private static readonly ReferenceData Reference = ReferenceData.Instance;

    [Fact]
    public void LandscapeHeightsMatch()
    {
        var land = new Landscape(Landscape.NewSalt(new SeededRandom("heights")));

        foreach (double[] h in Reference.Heights)
        {
            Assert.Equal(h[2], land.Height(h[0], h[1]), 1e-9);
        }
    }

    [Fact]
    public void EveryGeneratorStepMatches()
    {
        foreach (var set in Reference.Steps.GroupBy(s => s.Set))
        {
            var random = new SeededRandom($"steps:{set.Key}");
            int tries = 0;
            foreach (var expected in set)
            {
                List<LayoutElement>? elements = null;
                while (tries < expected.Tries)
                {
                    tries++;
                    elements = LayoutComposer.Compose(random, expected.Weights);
                    if (tries < expected.Tries && elements is not null && LoopCloser.Close(elements))
                    {
                        Assert.Null(LayoutBuilder.Build(elements)); // the concept rejected these too
                    }
                }

                Assert.NotNull(elements);
                AssertElements(expected.Composed, elements, 1e-9);
                Assert.True(LoopCloser.Close(elements));
                AssertElements(expected.Closed, elements, 1e-6);

                var track = LayoutBuilder.Build(elements);
                Assert.NotNull(track);
                Assert.Equal(expected.Length, track.Length, 1e-6);
                Assert.Equal(expected.Drift, track.Drift, 1e-6);

                var land = new Landscape(Landscape.NewSalt(new SeededRandom($"land:{set.Key}")));
                var profile = RoadProfile.Create(track, (x, y) => 60 * land.Height(x, y), expected.Weights.Elevation / 100);
                Assert.Equal(expected.Earthworks, profile.Earthworks, 1e-6);
                LapSimulator.Run(track, linePasses: 3);
                for (int k = 0; k < expected.Points.Length; k++)
                {
                    int i = k * 40;
                    double[] p = expected.Points[k];
                    Assert.Equal(p[0], track.X[i], 1e-6);
                    Assert.Equal(p[1], track.Y[i], 1e-6);
                    Assert.Equal(p[2], track.Curvature[i], 1e-9);
                    Assert.Equal(p[3], track.LineOffset[i], 1e-4);
                    Assert.Equal(p[4], track.LineCurvature[i], 1e-6);
                    Assert.Equal(p[5], track.Speed[i], 1e-3);
                    Assert.Equal(expected.Profile[k], profile.Z[i], 1e-6);
                }

                Assert.Equal(expected.LapTime, track.LapTime, 1e-4);
                Assert.Equal(expected.Zones, track.OvertakingSpots);
                Assert.Equal(expected.Longest, track.LongestStraight, 1e-6);
                Assert.Equal(expected.Score, LayoutScorer.Score(track, expected.Weights), 1e-4);
            }
        }
    }

    [Fact]
    public void WholeTracksMatch()
    {
        // Tiny rounding differences could make the search pick another candidate, so a few mismatches are allowed.
        int matched = 0;
        foreach (var expected in Reference.Tracks)
        {
            var track = TrackGenerator.GenerateWithPlanningCar(expected.Seed, expected.Weights, TestContext.Current.CancellationToken);
            Assert.NotNull(track);
            bool same = Math.Abs(track.Length - expected.Length) < 0.01
                && track.Corners.Count == expected.Corners
                && track.RelaxedCorners == expected.Relaxed
                && track.Direction == expected.Dir
                && track.OvertakingSpots == expected.Zones
                && Math.Abs(track.LapTime - expected.LapTime) < 0.01
                && Math.Abs(track.HeightChange - expected.Climb) < 0.01
                && expected.Points.Select((p, k) => (p, i: k * 200)).All(q =>
                    Math.Abs(q.p[0] - track.X[q.i]) < 0.01 && Math.Abs(q.p[1] - track.Y[q.i]) < 0.01 && Math.Abs(q.p[2] - track.Z[q.i]) < 0.01);
            matched += same ? 1 : 0;
            if (!same)
            {
                output.WriteLine($"Differs: {expected.Seed} {expected.Weights}: {expected.Length:F1} m, got {track.Length:F1} m");
            }
        }

        output.WriteLine($"{matched} of {Reference.Tracks.Length} whole tracks match");
        Assert.InRange(matched, (int)(Reference.Tracks.Length * 0.9), Reference.Tracks.Length);
    }

    [Fact]
    public void SpaMatches()
    {
        string file = ReferenceData.PathTo("spa.json");
        Assert.SkipUnless(File.Exists(file), "Spa data is optional");
        var track = SurveyedCircuit.LoadWithPlanningCar(File.ReadAllText(file));

        Assert.Equal(Reference.Spa.Length, track.Length, 1e-6);
        Assert.Equal(Reference.Spa.Climb, track.HeightChange, 1e-6);
        Assert.Equal(Reference.Spa.SteepUp, track.SteepestClimb, 1e-9);
        Assert.Equal(Reference.Spa.LapTime, track.LapTime, 0.01);
        Assert.Equal(19, track.Corners.Count);
        foreach (var (expected, corner) in Reference.Spa.Corners.Zip(track.Corners))
        {
            Assert.Equal(expected[0], corner.Start, 1e-6);
            Assert.Equal(expected[1], corner.End, 1e-6);
            Assert.Equal(expected[2], corner.Angle, 1e-6);
            Assert.Equal(expected[3], corner.MinSpeed, 0.05);
        }
    }

    private static void AssertElements(JsonElement[][] expected, List<LayoutElement> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            var e = actual[i];
            Assert.Equal(expected[i][0].GetString(), e.Kind switch { ElementKind.Straight => "S", ElementKind.Bend => "B", _ => "C" });
            Assert.Equal(expected[i][1].GetDouble(), e.Kind == ElementKind.Corner ? e.Radius : e.Length, tolerance);
            Assert.Equal(expected[i][2].GetDouble(), e.Angle, tolerance);
        }
    }
}
