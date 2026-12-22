namespace TrackGen.Core.Meshing;

public enum MeshKind
{
    Road,
    Verge,
    Land,

    /// <summary>Coarse hills beyond the detailed land.</summary>
    Horizon,
    RacingLine,

    /// <summary>White paint: start line and grid slots.</summary>
    Paint,
    Kerb,

    /// <summary>Gravel, tarmac runoff and the pit lane.</summary>
    Runoff,
    Barrier,
    Garage,
}

/// <summary>
/// One named piece of 3D geometry. Positions use the core axes (x east, y south, z up).
/// Triangles run clockwise when seen from above.
/// </summary>
/// <param name="Kind">What the piece is.</param>
/// <param name="Name">A stable name, such as ROAD_03.</param>
/// <param name="Positions">x, y, z per vertex.</param>
/// <param name="Normals">x, y, z per vertex.</param>
/// <param name="Edges">
/// Road: metres from the left and right edges. Kerb, barrier and garage: metres along the lap, and across or up.
/// Runoff: metres in from each of its edges.
/// </param>
/// <param name="Data">
/// Road: speed (m/s) and gradient. Racing line: acceleration and speed. Runoff: 0 gravel, 1 tarmac, 2 pit lane.
/// Barrier: 0 steel, 1 tyres, 2 concrete.
/// </param>
/// <param name="Indices">Three per triangle.</param>
public sealed record MeshData(
    MeshKind Kind, string Name, float[] Positions, float[] Normals, float[] Edges, float[] Data, int[] Indices)
{
    /// <summary>
    /// Road only, four per vertex: the racing line in metres from the left edge, how hard tyres work there (0 to 1),
    /// how hard cars brake there (0 to 1), and metres along the lap.
    /// </summary>
    public float[] Wear { get; init; } = [];

    public int VertexCount => Positions.Length / 3;
}

/// <summary>Everything needed to show a circuit in 3D.</summary>
public sealed record TrackModel(
    Track.Circuit Track, Track.TrackCurve Curve, Land.GroundModel Ground, Land.CrossSection Beside,
    IReadOnlyList<MeshData> Meshes, Scenery.Planting Planting);
