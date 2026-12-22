using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>Land height anywhere: natural hills, cut and filled to meet the road.</summary>
public sealed class GroundModel
{
    private readonly Circuit _track;
    private readonly Surroundings _around;
    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[] _z;
    private readonly bool[] _carried; // by the bridge, so the land below does not follow it
    private readonly (double X, double Y)? _bridge;

    public GroundModel(Circuit track, TrackCurve curve)
    {
        (_track, _around) = (track, new Surroundings(track));
        int n = track.Count;
        (_x, _y, _z) = (new double[n], new double[n], new double[n]);
        for (int i = 0; i < n; i++)
        {
            var p = curve.At(i * track.Spacing);
            (_x[i], _y[i], _z[i]) = (p.X, p.Y, p.Z);
        }

        _carried = [.. Enumerable.Range(0, n).Select(i => track.OnBridge(i * track.Spacing))];
        if (track.Bridge is { } bridge)
        {
            var p = curve.At(bridge.Lower);
            _bridge = (p.X, p.Y);
        }
    }

    /// <summary>The land further out, where the road no longer matters.</summary>
    public Surroundings Around => _around;

    /// <summary>Finished land height, before it is tucked under the road.</summary>
    public double Height(double x, double y) => Height(x, y, out _);

    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres south.</param>
    /// <param name="distance">Distance to the nearest point of the centreline.</param>
    public double Height(double x, double y, out double distance) => Height(x, y, out distance, out _, out _);

    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres south.</param>
    /// <param name="distance">Distance to the nearest point of the centreline.</param>
    /// <param name="nearest">Nearest sample, or -1 when the road is too far away to matter.</param>
    /// <param name="side">1 when the nearest road passes with this point on its right, -1 on its left.</param>
    internal double Height(double x, double y, out double distance, out int nearest, out int side)
    {
        // Most of the map is too far from the road to be shaped by it, so rule that out with a quick look first.
        double away = RoughDistance(x, y);
        if (away > _track.GroundFlatDistance + _track.GroundBlendDistance)
        {
            (distance, nearest, side) = (away, -1, 1);
            return _around.Height(x, y);
        }

        int n = _x.Length;
        nearest = 0;
        double weights = 0, heights = 0, best = double.PositiveInfinity;
        for (int i = 0; i < n; i++)
        {
            if (_carried[i])
            {
                continue;
            }

            double dx = _x[i] - x, dy = _y[i] - y, q = (dx * dx) + (dy * dy);
            double w = 1 / ((q + 1) * (q + 1));
            weights += w;
            heights += w * _z[i];
            if (q < best)
            {
                (best, nearest) = (q, i);
            }
        }

        // Close to the road use its exact height. Further out, blend smoothly between nearby parts of the lap.
        (distance, double roadHeight) = Project(x, y, nearest);
        side = ((x - _x[nearest]) * _track.NormalX[nearest]) + ((y - _y[nearest]) * _track.NormalY[nearest]) > 0 ? 1 : -1;
        double half = side > 0 ? _track.WidthRight[nearest] : _track.WidthLeft[nearest];
        roadHeight -= _track.Bank[nearest] * side * Math.Min(distance, half);
        // Next to a bridge the two roads are close and far apart in height, so the slope between them starts sooner.
        double blend = _bridge is { } b ? Maths.Mix(6, 12, Maths.SmoothStep((Maths.Hypot(x - b.X, y - b.Y) - 60) / 40)) : 12;
        double shaped = Maths.Mix(roadHeight, heights / weights, Maths.SmoothStep((distance - 7) / blend));
        double natural = Maths.SmoothStep((distance - _track.GroundFlatDistance) / _track.GroundBlendDistance);
        return natural <= 0 ? shaped : Maths.Mix(shaped, _around.Height(x, y), natural);
    }

    /// <summary>Never more than the real distance to the centreline.</summary>
    private double RoughDistance(double x, double y)
    {
        const int Skip = 8;
        double best = double.PositiveInfinity;
        for (int i = 0; i < _x.Length; i += Skip)
        {
            double dx = _x[i] - x, dy = _y[i] - y;
            best = Math.Min(best, (dx * dx) + (dy * dy));
        }

        return Math.Max(0, Math.Sqrt(best) - (Skip * _track.Spacing));
    }

    /// <summary>Nearest point on the two road pieces either side of the nearest sample.</summary>
    private (double Distance, double Height) Project(double x, double y, int i)
    {
        int n = _x.Length;
        double best = Maths.Hypot(_x[i] - x, _y[i] - y), height = _z[i];
        foreach (int a in (ReadOnlySpan<int>)[(i - 1 + n) % n, i])
        {
            int b = (a + 1) % n;
            if (_carried[a] || _carried[b])
            {
                continue;
            }

            double sx = _x[b] - _x[a], sy = _y[b] - _y[a];
            double t = Math.Clamp((((x - _x[a]) * sx) + ((y - _y[a]) * sy)) / ((sx * sx) + (sy * sy)), 0, 1);
            double d = Maths.Hypot(_x[a] + (sx * t) - x, _y[a] + (sy * t) - y);
            if (d < best)
            {
                (best, height) = (d, Maths.Mix(_z[a], _z[b], t));
            }
        }

        return (best, height);
    }
}
