using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Track;

namespace TrackGen.Core.Vehicle;

/// <summary>What is under a point.</summary>
/// <param name="Height">Height of the surface in metres.</param>
/// <param name="Distance">Distance along the lap of the nearest point on the centreline.</param>
/// <param name="Offset">Distance from the centreline. Positive is to the driver's right.</param>
/// <param name="PastEdge">Metres beyond the road edge. Negative while on the road.</param>
/// <param name="Kind">What it is made of.</param>
public readonly record struct SurfacePoint(double Height, double Distance, double Offset, double PastEdge, SurfaceKind Kind)
{
    /// <summary>Inside the track limits. Kerbs and runoff are outside them; the pit lane counts as road.</summary>
    public bool OnRoad => Kind is SurfaceKind.Road or SurfaceKind.PitLane;
}

/// <summary>Answers "what is under this wheel?" from the calculated track, not from the 3D triangles.</summary>
public sealed class TrackSurface(Circuit track, TrackCurve curve, CrossSection beside)
{
    public TrackSurface(TrackModel model)
        : this(model.Track, model.Curve, model.Beside)
    {
    }

    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres south.</param>
    /// <param name="near">Nearest sample from the last call, which keeps lookups fast. Start with -1.</param>
    public SurfacePoint At(double x, double y, ref int near)
    {
        near = Nearest(x, y, near);
        double s = near * track.Spacing, low = s - track.Spacing, high = s + track.Spacing;
        var p = curve.At(s);
        for (int i = 0; i < 5; i++)
        {
            // Outside a corner a long way round the arc is only a short way along the road, and inside it is the reverse.
            double ahead = ((x - p.X) * p.TangentX) + ((y - p.Y) * p.TangentY), across = ((x - p.X) * p.NormalX) + ((y - p.Y) * p.NormalY);
            s = Math.Clamp(s + (ahead / Math.Max(0.35, 1 - (curve.Read(track.Curvature, s) * across))), low, high);
            p = curve.At(s);
        }

        double offset = ((x - p.X) * p.NormalX) + ((y - p.Y) * p.NormalY);
        double past = offset > 0 ? offset - p.WidthRight : -offset - p.WidthLeft;
        double distance = s - (Math.Floor(s / track.Length) * track.Length);
        int side = offset > 0 ? 1 : -1;
        double height = past <= 0 ? p.HeightAcross(offset) : beside.HeightBeyond(p, distance, side, past);
        return new SurfacePoint(height, distance, offset, past, beside.KindAt(distance, side, past, Math.Abs(offset)));
    }

    /// <summary>The sample at a distance along the lap.</summary>
    internal int Sample(double distance) => Maths.Wrap(Maths.Round(distance / track.Spacing), track.Count);

    /// <summary>The barrier on one side, as a distance from the centreline, and how fast it moves away along the lap.</summary>
    public (double Offset, double Slope) Wall(double distance, int side)
    {
        double[] wall = side > 0 ? track.Right.Wall : track.Left.Wall;
        double here = curve.Read(wall, distance);
        return (here, here > TrackSide.NoWall ? 0 : (curve.Read(wall, distance + 1) - curve.Read(wall, distance - 1)) / 2);
    }

    public PitLane? Pit => track.Pit;

    /// <summary>Height of a kerb here, for how rough it is to drive on.</summary>
    public double KerbHeight(double distance, bool right) => curve.Read(right ? track.Right.KerbHeight : track.Left.KerbHeight, distance);

    /// <summary>Direction of the road, which barriers run along.</summary>
    public (double X, double Y) Along(double distance)
    {
        var p = curve.At(distance);
        return (p.TangentX, p.TangentY);
    }

    private int Nearest(double x, double y, int from)
    {
        int n = track.Count;
        double Gap(int i)
        {
            double dx = track.X[i] - x, dy = track.Y[i] - y;
            return (dx * dx) + (dy * dy);
        }

        if (from >= 0 && from < n)
        {
            double best = Gap(from);
            for (int step = 1; step >= -1; step -= 2)
            {
                for (int next = Maths.Wrap(from + step, n); Gap(next) < best; next = Maths.Wrap(from + step, n))
                {
                    (from, best) = (next, Gap(next));
                }
            }

            if (best < 55 * 55)
            {
                return from;
            }
        }

        return Enumerable.Range(0, n).MinBy(Gap);
    }
}
