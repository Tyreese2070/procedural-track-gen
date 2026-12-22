namespace TrackGen.Core.Land;

/// <summary>A hill added by hand, or a hollow when the height is negative. All in metres.</summary>
public sealed record LandBump(double X, double Y, double Radius, double Height);

/// <summary>
/// The natural hills around a circuit, as plain numbers so they can be saved. A track's own coordinates are turned
/// and mirrored back to where the layout was first sited, and the hills are read there.
/// </summary>
public sealed record LandShape(int Salt, double Amplitude, double OffsetX, double OffsetY)
{
    private readonly Landscape _landscape = new(Salt);

    public double Rotation { get; init; }

    /// <summary>1, or -1 when mirrored.</summary>
    public int Flip { get; init; } = 1;

    public double CentreX { get; init; }

    public double CentreY { get; init; }

    /// <summary>Taken off every height, so the lowest point of the road is at zero.</summary>
    public double Low { get; init; }

    /// <summary>Hills added by hand.</summary>
    public LandBump[] Bumps { get; init; } = [];

    public double Height(double x, double y)
    {
        double height = Untouched(x, y);
        foreach (var b in Bumps)
        {
            double far = (((x - b.X) * (x - b.X)) + ((y - b.Y) * (y - b.Y))) / (b.Radius * b.Radius);
            height += far < 1 ? b.Height * (1 - far) * (1 - far) : 0;
        }

        return height;
    }

    /// <summary>The land without the hills added by hand.</summary>
    public double Untouched(double x, double y)
    {
        double c = Math.Cos(Rotation), s = Math.Sin(Rotation);
        double u = (x * c) + (y * s) + CentreX, v = (((y * c) - (x * s)) * Flip) + CentreY;
        return (Amplitude * _landscape.Height(u + OffsetX, v + OffsetY)) - Low;
    }
}
