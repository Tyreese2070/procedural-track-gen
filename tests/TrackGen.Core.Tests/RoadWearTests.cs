using TrackGen.Core.Generation;
using TrackGen.Core.Meshing;

namespace TrackGen.Core.Tests;

public class RoadWearTests
{
    [Fact]
    public void RubberFollowsTheRacingLineAndBrakingZones()
    {
        var model = TrackMeshBuilder.Build(TrackGenerator.Generate("4", new TrackWeights(), TestContext.Current.CancellationToken)!, TestContext.Current.CancellationToken);
        double hardest = 0;
        foreach (var road in model.Meshes.Where(m => m.Kind == MeshKind.Road))
        {
            Assert.Equal(road.VertexCount * 4, road.Wear.Length);
            for (int v = 0; v < road.VertexCount; v++)
            {
                double width = road.Edges[v * 2] + road.Edges[(v * 2) + 1];
                Assert.InRange(road.Wear[v * 4], 0, width);
                Assert.InRange(road.Wear[(v * 4) + 1], 0, 1);
                Assert.InRange(road.Wear[(v * 4) + 2], 0, 1);
                hardest = Math.Max(hardest, road.Wear[(v * 4) + 2]);
            }
        }

        Assert.True(hardest > 0.4, "No braking zones found");
    }
}
