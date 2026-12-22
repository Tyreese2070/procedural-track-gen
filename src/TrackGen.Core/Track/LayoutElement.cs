namespace TrackGen.Core.Track;

public enum ElementKind
{
    Straight,

    /// <summary>A gentle flat-out curve, not counted as a corner.</summary>
    Bend,

    Corner,
}

public enum CornerModule
{
    None,
    Hairpin,
    Heavy,
    Medium,
    Sweep,
    DoubleApex,
    Chicane,
    Esses,
    Compression,
    Combo,
    Stadium,
    Banked,
    Corkscrew,
    LongCorner,
    Opening,
}

/// <summary>One building block of a lap. A layout is an ordered, closed list of these.</summary>
public sealed class LayoutElement
{
    private double _span;

    private LayoutElement(ElementKind kind) => Kind = kind;

    public ElementKind Kind { get; }

    /// <summary>Turning angle in radians. Positive turns right.</summary>
    public double Angle { get; set; }

    /// <summary>The angle first drawn for a corner. Loop closing stays near it.</summary>
    public double OriginalAngle { get; set; }

    /// <summary>Corner radius in metres. Only used by corners.</summary>
    public double Radius { get; set; }

    public double MinLength { get; init; }

    public double MaxLength { get; init; }

    public CornerModule Module { get; set; }

    /// <summary>Length along the road in metres. For corners it follows from the angle and radius.</summary>
    public double Length
    {
        get => Kind == ElementKind.Corner ? Math.Abs(Angle) * Radius : _span;
        set => _span = Kind == ElementKind.Corner
            ? throw new InvalidOperationException("A corner's length comes from its angle and radius.")
            : value;
    }

    public static LayoutElement Corner(double degrees, double radius) =>
        new(ElementKind.Corner) { Angle = degrees * Maths.Degree, Radius = radius };

    public static LayoutElement Straight(double length, double min, double max) =>
        new(ElementKind.Straight) { _span = length, MinLength = min, MaxLength = max };

    public static LayoutElement Bend(double degrees, double length) =>
        new(ElementKind.Bend) { Angle = degrees * Maths.Degree, _span = length };

    public LayoutElement Clone() => (LayoutElement)MemberwiseClone();
}
