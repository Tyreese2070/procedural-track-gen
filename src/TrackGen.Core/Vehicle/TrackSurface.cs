using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Track;

namespace TrackGen.Core.Vehicle;

/// <summary>What is under a point.</summary>
/// <param name="Height">Height of the surface in metres.</param>
/// <param name="Distance">Distance along the lap of the nearest point on the centreline.</param>
/// <param name="Offset">Distance from the centreline. Positive is to the driver's right.</param>
/// <param name="PastEdge">Metres beyond the road edge. Negative while on the road.</param>
public readonly record struct SurfacePoint(double Height, double Distance, double Offset, double PastEdge)
{
    public bool OnRoad => PastEdge <= 0;
}

/// <summary>Answers "what is under this wheel?" from the calculated track, not from the 3D triangles.</summary>
public sealed class TrackSurface(Circuit track, TrackCurve curve, GroundModel ground)
{
    public TrackSurface(TrackModel model)
        : this(model.Track, model.Curve, model.Ground)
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
        for (int i = 0; i < 3; i++)
        {
            s = Math.Clamp(s + ((x - p.X) * p.TangentX) + ((y - p.Y) * p.TangentY), low, high);
            p = curve.At(s);
        }

        double offset = ((x - p.X) * p.NormalX) + ((y - p.Y) * p.NormalY);
        double past = offset > 0 ? offset - p.WidthRight : -offset - p.WidthLeft;
        double distance = s - (Math.Floor(s / track.Length) * track.Length);
        double height = past <= 0 ? p.Z : Maths.Mix(p.Z, Grass(x, y, past), Maths.SmoothStep(past));
        return new SurfacePoint(height, distance, offset, past);
    }

    /// <summary>Matches the drawn grass, which dips slightly where the verge meets the land.</summary>
    private double Grass(double x, double y, double past)
    {
        double tuck = TrackMeshBuilder.TuckDepth(past), part = past / TrackMeshBuilder.VergeWidth;
        return ground.Height(x, y) + Math.Max(-tuck, -part * part * (tuck + TrackMeshBuilder.VergeDrop));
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

            if (best < 30 * 30)
            {
                return from;
            }
        }

        return Enumerable.Range(0, n).MinBy(Gap);
    }
}
