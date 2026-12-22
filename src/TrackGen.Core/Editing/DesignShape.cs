using TrackGen.Core.Track;

namespace TrackGen.Core.Editing;

/// <summary>Where one corner of a design lies on the lap.</summary>
/// <param name="Start">Metres along the lap.</param>
/// <param name="End">Metres along the lap.</param>
/// <param name="Turn">Radians, positive to the right.</param>
/// <param name="Radius">The radius that fits.</param>
/// <param name="Apex">The middle of the corner on the map.</param>
/// <param name="Number">Corner number, or null for a gentle bend.</param>
public readonly record struct CornerSpan(double Start, double End, double Turn, double Radius, MapPoint Apex, int? Number)
{
    public double Middle => (Start + End) / 2;
}

/// <summary>
/// The centreline of a design, ready to draw or build. Quick enough to work out on every mouse movement. Corners are
/// eased in and out the same way the generator does it, but by smoothing positions, so far away road never moves.
/// </summary>
public sealed class DesignShape
{
    private const double SmallestCorner = 14 * Maths.Degree;
    private const int Ease = 9;

    /// <summary>Metres between the centrelines of two parts of the lap that would have the roads almost touching.</summary>
    private const double Touching = 22;

    private DesignShape(double[] x, double[] y, double[] curvature, double length, CornerSpan[] corners)
    {
        (X, Y, Curvature, Length, Corners) = (x, y, curvature, length, corners);
        IsFigureOfEight = Crossing.IsFigureOfEight(corners.Sum(c => c.Turn));
        Crossing = IsFigureOfEight ? Crossing.Find(x, y, length / x.Length) : null;
        Problem = FindProblem();
    }

    public double[] X { get; }

    public double[] Y { get; }

    public double[] Curvature { get; }

    public double Length { get; }

    private bool IsFigureOfEight { get; }

    public double Spacing => Length / X.Length;

    public IReadOnlyList<CornerSpan> Corners { get; }

    /// <summary>Where a figure of eight passes over itself.</summary>
    internal Crossing? Crossing { get; }

    /// <summary>Why this cannot be built, or null when it can.</summary>
    public string? Problem { get; }

    public static DesignShape Create(TrackDesign design)
    {
        var arcs = CornerChain.Solve(design.Corners);
        int n = arcs.Length;

        // Exact lines and arcs, starting where the last corner ends. Each arc begins and ends at a known distance.
        double[] from = new double[n], to = new double[n];
        double s = 0;
        for (int i = 0; i < n; i++)
        {
            var (last, arc) = (arcs[(i + n - 1) % n], arcs[i]);
            s += Math.Max(0, last.Point.Distance(arc.Point) - last.Tangent - arc.Tangent);
            from[i] = s;
            s += arc.Radius * Math.Abs(arc.Turn);
            to[i] = s;
        }

        int fine = Math.Max(100, (int)Math.Round(s));
        double step = s / fine;
        double[] x = new double[fine], y = new double[fine];
        for (int k = 0, i = 0; k < fine; k++)
        {
            double at = k * step;
            while (i < n && to[i] < at)
            {
                i++;
            }

            var arc = arcs[i % n];
            double start = i < n ? from[i] : s + arc.Tangent;
            double along = i < n ? at - start : at - s - from[0];
            var way = new MapPoint(Math.Cos(arc.Heading), Math.Sin(arc.Heading));
            var enter = arc.Point - (way * arc.Tangent);
            var p = enter + (way * along);
            if (along > 0 && arc.Turn != 0)
            {
                double r = arc.Radius * Math.Sign(arc.Turn), h = arc.Heading + (along / r);
                p = enter + new MapPoint(r * (Math.Sin(h) - Math.Sin(arc.Heading)), r * (Math.Cos(arc.Heading) - Math.Cos(h)));
            }

            (x[k], y[k]) = (p.X, p.Y);
        }

        (x, y) = (Maths.WrapBlur(Maths.WrapBlur(x, Ease), Ease), Maths.WrapBlur(Maths.WrapBlur(y, Ease), Ease));

        // Smoothing cuts corners very slightly, so measure the lap again and space the final samples evenly.
        double[] distance = new double[fine + 1], heading = new double[fine + 1];
        for (int k = 0; k <= fine; k++)
        {
            int a = k % fine, b = (k + 1) % fine, before = (k + fine - 1) % fine;
            double raw = Math.Atan2(y[b] - y[before], x[b] - x[before]);
            heading[k] = k == 0 ? raw : heading[k - 1] + Math.IEEERemainder(raw - heading[k - 1], 2 * Math.PI);
            if (k < fine)
            {
                distance[k + 1] = distance[k] + Maths.Hypot(x[b] - x[a], y[b] - y[a]);
            }
        }

        double length = distance[fine];
        int count = Math.Max(40, Maths.Round(length / Circuit.SampleSpacing));
        double spacing = length / count;
        double[] outX = new double[count], outY = new double[count], direction = new double[count + 1], curvature = new double[count];
        for (int i = 0, k = 0; i <= count; i++)
        {
            double at = Math.Min(i * spacing, length);
            while (k < fine - 1 && distance[k + 1] < at)
            {
                k++;
            }

            double f = Math.Clamp((at - distance[k]) / Math.Max(1e-9, distance[k + 1] - distance[k]), 0, 1);
            direction[i] = Maths.Mix(heading[k], heading[k + 1], f);
            if (i < count)
            {
                int next = (k + 1) % fine;
                (outX[i], outY[i]) = (Maths.Mix(x[k], x[next], f), Maths.Mix(y[k], y[next], f));
            }
        }

        for (int i = 0; i < count; i++)
        {
            curvature[i] = (direction[i + 1] - direction[i]) / spacing;
        }

        double Measured(double exact) => distance[Math.Clamp((int)Math.Round(exact / step), 0, fine)];
        var spans = new CornerSpan[design.Corners.Length];
        int number = 0;
        for (int c = 0, i = 0; c < spans.Length; c++)
        {
            int first = i;
            double turn = 0, radius = double.PositiveInfinity;
            for (; i < n && arcs[i].Corner == c; i++)
            {
                turn += arcs[i].Turn;
                radius = Math.Min(radius, arcs[i].Radius);
            }

            bool counts = Math.Abs(turn) >= SmallestCorner || (!design.Corners[c].Gentle && Math.Abs(turn) >= 5 * Maths.Degree);
            double start = Measured(from[first]), end = Measured(to[i - 1]);
            int middle = Maths.Round((start + end) / 2 / spacing) % count;
            spans[c] = new CornerSpan(start, end, turn, radius, new MapPoint(outX[middle], outY[middle]), counts ? ++number : null);
        }

        return new DesignShape(outX, outY, curvature, length, spans);
    }

    /// <summary>The smallest gap between parts of the lap at least this far apart along the road.</summary>
    internal double Clearance(double apart)
    {
        const int Step = 3;
        int n = X.Length, skip = (int)(apart / Spacing);
        double best = double.PositiveInfinity;
        for (int i = 0; i < n; i += Step)
        {
            for (int j = i + skip; j < n && n - (j - i) >= skip; j += Step)
            {
                if (Crossing is not null && Crossing.Excuses(i * Spacing, j * Spacing))
                {
                    continue;
                }

                double dx = X[i] - X[j], dy = Y[i] - Y[j];
                best = Math.Min(best, (dx * dx) + (dy * dy));
            }
        }

        return Math.Sqrt(best);
    }

    private string? FindProblem()
    {
        if (Length < 1500)
        {
            return "That would make the lap shorter than 1.5 km.";
        }

        if (Length > 12000)
        {
            return "That would make the lap longer than 12 km.";
        }

        foreach (var c in Corners)
        {
            if (c.Radius < 11 && Math.Abs(c.Turn) > 5 * Maths.Degree)
            {
                return $"{(c.Number is int n ? $"Corner {n}" : "A bend")} would be too tight to drive.";
            }
        }

        if (IsFigureOfEight)
        {
            if (Crossing is null)
            {
                return "The track may only cross itself once.";
            }

            if (Crossing.Problem(Curvature, Spacing, Corners[0].Start, Crossing.TightestByHand) is { } problem)
            {
                return problem;
            }
        }

        return Clearance(66) < Touching ? "That would make the track run into itself." : null;
    }
}
