using System.Collections.Immutable;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Editing;

/// <summary>A place on the map. Metres east and south.</summary>
public readonly record struct MapPoint(double X, double Y)
{
    public static MapPoint operator +(MapPoint a, MapPoint b) => new(a.X + b.X, a.Y + b.Y);

    public static MapPoint operator -(MapPoint a, MapPoint b) => new(a.X - b.X, a.Y - b.Y);

    public static MapPoint operator *(MapPoint a, double f) => new(a.X * f, a.Y * f);

    public double Distance(MapPoint to) => Maths.Hypot(X - to.X, Y - to.Y);
}

/// <summary>
/// One corner of an editable track. The straights before and after it aim at its points, and an arc of the given
/// radius rounds each point off. Ordinary corners have one point. Hairpins need two, because the straights either
/// side of a hairpin would only meet very far away.
/// </summary>
public sealed record DesignCorner(ImmutableArray<MapPoint> Points, double Radius)
{
    public CornerModule Module { get; init; }

    /// <summary>A gentle flat-out bend, which is not counted as a corner while it stays gentle.</summary>
    public bool Gentle { get; init; }

    /// <summary>Road width in metres, or null to leave it to the usual rules.</summary>
    public double? Width { get; init; }

    /// <summary>Degrees of lean into the corner, or null to leave it to the usual rules.</summary>
    public double? Bank { get; init; }

    /// <summary>Metres the road is raised here, or lowered when negative.</summary>
    public double Lift { get; init; }

    /// <summary>Kept exactly as it is when the rest of the lap is regenerated.</summary>
    public bool Locked { get; init; }
}

/// <summary>
/// A track as something you can edit: a ring of corners. The lap always closes, and moving one corner only changes
/// the road near it. Never changes in place, so undo is just keeping the older ones.
/// </summary>
/// <param name="Corners">In driving order. The start straight runs from the last corner to the first.</param>
/// <param name="Land">The hills it stands on.</param>
/// <param name="Weights">The slider settings it was made with.</param>
public sealed record TrackDesign(ImmutableArray<DesignCorner> Corners, LandShape Land, TrackWeights Weights)
{
    public string Name { get; init; } = "";

    public string Seed { get; init; } = "";

    public TrackDesign With(int index, DesignCorner corner) => this with { Corners = Corners.SetItem(index, corner) };

    /// <summary>The corner after this one, going round.</summary>
    public int Next(int index) => (index + 1) % Corners.Length;
}
