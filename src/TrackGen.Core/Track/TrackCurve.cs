namespace TrackGen.Core.Track;

/// <summary>A point on the centreline. The normal points to the driver's right.</summary>
public readonly record struct TrackPoint(
    double X, double Y, double Z, double TangentX, double TangentY, double Grade, double WidthRight, double WidthLeft,
    double Bank = 0)
{
    /// <summary>Road height some way across from the centreline. Positive is to the right.</summary>
    public double HeightAcross(double offset) => Z - (Bank * offset);

    public double NormalX => -TangentY;

    public double NormalY => TangentX;
}

/// <summary>
/// A continuous curve through the circuit's samples (a closed cubic B-spline), so position, direction and
/// curvature all change without steps. This is what gets drawn and driven on.
/// </summary>
public sealed class TrackCurve(Circuit track)
{
    public double Length => track.Length;

    public TrackPoint At(double distance)
    {
        var (i, w, d) = Weights(distance);
        double dx = Blend(track.X, i, d) / track.Spacing, dy = Blend(track.Y, i, d) / track.Spacing;
        double speed = Maths.Hypot(dx, dy);
        return new TrackPoint(
            Blend(track.X, i, w),
            Blend(track.Y, i, w),
            Blend(track.Z, i, w),
            dx / speed,
            dy / speed,
            Blend(track.Z, i, d) / track.Spacing / speed,
            Blend(track.WidthRight, i, w),
            Blend(track.WidthLeft, i, w),
            Blend(track.Bank, i, w));
    }

    /// <summary>Smoothly reads any per-sample list, such as speed, at a distance along the lap.</summary>
    public double Read(double[] values, double distance)
    {
        var (i, w, _) = Weights(distance);
        return Blend(values, i, w);
    }

    /// <summary>Sharpest turn towards one side near a point, measured on the drawn curve itself.</summary>
    public double TightestBend(double distance, int side)
    {
        double most = 0;
        for (double d = -6; d <= 6; d += 1)
        {
            var a = At(distance + d - 0.5);
            var b = At(distance + d + 0.5);
            most = Math.Max(most, side * ((a.TangentX * b.TangentY) - (a.TangentY * b.TangentX)));
        }

        return most;
    }

    private static double Blend(double[] v, int i, (double A, double B, double C, double D) w)
    {
        int n = v.Length;
        return (v[i == 0 ? n - 1 : i - 1] * w.A) + (v[i] * w.B) + (v[(i + 1) % n] * w.C) + (v[(i + 2) % n] * w.D);
    }

    private (int Index, (double A, double B, double C, double D) Value, (double A, double B, double C, double D) Slope) Weights(double distance)
    {
        double t = distance / track.Spacing;
        t -= Math.Floor(t / track.Count) * track.Count;
        int i = Math.Min((int)t, track.Count - 1);
        double u = t - i, v = 1 - u, u2 = u * u, u3 = u2 * u;
        return (i,
            (v * v * v / 6, ((3 * u3) - (6 * u2) + 4) / 6, ((-3 * u3) + (3 * u2) + (3 * u) + 1) / 6, u3 / 6),
            (-v * v / 2, ((3 * u2) - (4 * u)) / 2, ((-3 * u2) + (2 * u) + 1) / 2, u2 / 2));
    }
}
