using TrackGen.Core.Track;

namespace TrackGen.Core.Generation;

/// <summary>Turns a closed layout into a sampled circuit and rejects ones that could not be built.</summary>
internal static class LayoutBuilder
{
    private const double MinClearance = 75;

    public static Circuit? Build(List<LayoutElement> elements)
    {
        var track = Sample(elements);
        if (track.Drift > 60 || (track.IsFigureOfEight && !CrossesWell(track)) || Clearance(track) < MinClearance)
        {
            return null;
        }

        track.UpdateNormals();
        return HasPitSpace(track) ? track : null;
    }

    private static bool CrossesWell(Circuit track) =>
        track.Crossing is { } c && c.Problem(track.Curvature, track.Spacing, track.StartStraight, Crossing.TightestGenerated) is null;

    public static Circuit Sample(List<LayoutElement> elements)
    {
        double s = 0, h = 0;
        var distances = new double[elements.Count + 1];
        var headings = new double[elements.Count + 1];
        var corners = new List<CornerInfo>();
        for (int i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            double span = e.Length;
            if (e.Kind == ElementKind.Corner)
            {
                corners.Add(new CornerInfo { Start = s, End = s + span, Angle = e.Angle, Radius = e.Radius, Module = e.Module });
            }

            if (e.Kind != ElementKind.Straight)
            {
                h += e.Angle;
            }

            s += span;
            (distances[i + 1], headings[i + 1]) = (s, h);
        }

        double length = s;
        int n = Maths.Round(length / Circuit.SampleSpacing);
        double ds = length / n;
        var curvature = new double[n];
        double previous = 0;
        for (int i = 0, k = 0; i <= n; i++)
        {
            double t = Math.Min(i * ds, length);
            while (k < elements.Count - 1 && distances[k + 1] < t)
            {
                k++;
            }

            double a = distances[k], b = distances[k + 1];
            double heading = headings[k] + ((headings[k + 1] - headings[k]) * (b > a ? (t - a) / (b - a) : 0));
            if (i > 0)
            {
                curvature[i - 1] = (heading - previous) / ds;
            }

            previous = heading;
        }

        // Smoothing the curvature eases corner entries and exits, much like real transition curves.
        curvature = Smooth5(Smooth5(curvature));

        var track = new Circuit(n, ds, length, corners) { Elements = elements, StartStraight = elements[0].Length };
        double x = 0, y = 0;
        h = 0;
        for (int i = 0; i < n; i++)
        {
            (track.X[i], track.Y[i], track.Curvature[i]) = (x, y, curvature[i]);
            double mid = h + (curvature[i] * ds / 2);
            x += Math.Cos(mid) * ds;
            y += Math.Sin(mid) * ds;
            h += curvature[i] * ds;
        }

        // Spread the few metres of drift caused by smoothing over the whole lap.
        for (int i = 0; i < n; i++)
        {
            track.X[i] -= x * i / n;
            track.Y[i] -= y * i / n;
        }

        track.Drift = Maths.Hypot(x, y);
        return track;
    }

    /// <summary>Smallest gap between parts of the lap that are not close neighbours. Stops early once too small.</summary>
    public static double Clearance(Circuit track)
    {
        const int Step = 5;
        int n = track.Count;
        var crossing = track.Crossing;
        double skip = 240 / track.Spacing, min = double.PositiveInfinity;
        for (int i = 0; i < n; i += Step)
        {
            double best = double.PositiveInfinity;
            for (int j = 0; j < n; j += Step)
            {
                int d = Math.Abs(i - j);
                if (Math.Min(d, n - d) < skip || (crossing is not null && crossing.Excuses(i * track.Spacing, j * track.Spacing)))
                {
                    continue;
                }

                double dx = track.X[i] - track.X[j], dy = track.Y[i] - track.Y[j];
                best = Math.Min(best, (dx * dx) + (dy * dy));
            }

            min = Math.Min(min, Math.Sqrt(best));
            if (min < MinClearance)
            {
                return min;
            }
        }

        return min;
    }

    /// <summary>Leaves room for the pits and paddock inside the start straight.</summary>
    private static bool HasPitSpace(Circuit track)
    {
        for (double s = 40; s < track.StartStraight - 60; s += 40)
        {
            int q = Maths.Round(s / track.Spacing);
            double px = track.X[q] + (track.NormalX[q] * 90), py = track.Y[q] + (track.NormalY[q] * 90);
            for (int i = 0; i < track.Count; i += 5)
            {
                double dx = track.X[i] - px, dy = track.Y[i] - py;
                if ((dx * dx) + (dy * dy) < 45 * 45)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static double[] Smooth5(double[] k)
    {
        int n = k.Length;
        var result = new double[n];
        for (int i = 0; i < n; i++)
        {
            double t = 0;
            for (int d = -2; d <= 2; d++)
            {
                t += k[(i + d + n) % n];
            }

            result[i] = t / 5;
        }

        return result;
    }
}
