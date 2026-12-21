namespace TrackGen.Core.Meshing;

public enum MeshKind
{
    Road,
    Verge,
    Land,

    /// <summary>Coarse hills beyond the detailed land.</summary>
    Horizon,
    RacingLine,
    StartLine,
}

/// <summary>
/// One named piece of 3D geometry. Positions use the core axes (x east, y south, z up).
/// Triangles run clockwise when seen from above.
/// </summary>
/// <param name="Kind">What the piece is.</param>
/// <param name="Name">A stable name, such as ROAD_03.</param>
/// <param name="Positions">x, y, z per vertex.</param>
/// <param name="Normals">x, y, z per vertex.</param>
/// <param name="Edges">Road only: metres from the left edge and from the right edge, per vertex.</param>
/// <param name="Data">Speed (m/s) and gradient for the road; acceleration and speed for the racing line.</param>
/// <param name="Indices">Three per triangle.</param>
public sealed record MeshData(
    MeshKind Kind, string Name, float[] Positions, float[] Normals, float[] Edges, float[] Data, int[] Indices)
{
    public int VertexCount => Positions.Length / 3;
}

/// <summary>Everything needed to show a circuit in 3D.</summary>
public sealed record TrackModel(
    Track.Circuit Track, Track.TrackCurve Curve, Land.GroundModel Ground, IReadOnlyList<MeshData> Meshes);
