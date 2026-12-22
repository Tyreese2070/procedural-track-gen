using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Line;

namespace TrackGen.Core.Editing;

/// <summary>Turns a line drawn by hand into proper corners and straights.</summary>
public static class SketchCleaner
{
    private const double Step = 10;
    private const double LeastCurve = 1.0 / 420;
    private const double LeastTurn = 11 * Maths.Degree;

    private const string OneCrossing = "The lap may cross itself once at most, like a figure of eight.";

    /// <summary>Cleans up a drawn lap and finds land for it.</summary>
    /// <param name="line">The drawn line in metres, in driving order. The ends are joined.</param>
    /// <param name="weights">Only the elevation matters.</param>
    /// <param name="seed">Chooses the land.</param>
    /// <param name="cancel">Stops the work early.</param>
    /// <exception cref="ArgumentException">The line cannot become a track. The message says why.</exception>
    public static TrackDesign Clean(IReadOnlyList<MapPoint> line, TrackWeights weights, string seed, CancellationToken cancel = default)
    {
        weights = weights.Clamped();
        double drawn = line.Zip(line.Skip(1), (a, b) => a.Distance(b)).Sum();
        if (line.Count < 3 || drawn < 1500)
        {
            throw new ArgumentException("That lap is too short. Draw at least 1.5 km.");
        }

        if (line[0].Distance(line[^1]) > drawn * 0.25)
        {
            throw new ArgumentException("Finish drawing near where you started.");
        }

        var (x, y) = Even(line);
        if (Crossings(x, y) > 1)
        {
            throw new ArgumentException(OneCrossing);
        }

        var corners = new List<DesignCorner>();
        var middles = new List<MapPoint>();
        var parts = FindCorners(x, y, 175, LeastCurve);
        foreach (var (middle, heading, turn, length) in parts.Count < 3 ? FindCorners(x, y, 80, LeastCurve / 5) : parts) // an oval is all long corners
        {
            double radius = Math.Clamp(length / Math.Abs(turn), 15, 600);
            middles.Add(middle);
            corners.Add(new DesignCorner(CornerChain.Place(middle, heading - (turn / 2), turn, radius, CornerChain.PointsFor(turn)), radius)
            {
                Gentle = Math.Abs(turn) < 14 * Maths.Degree,
            });
        }

        if (corners.Count < 3)
        {
            throw new ArgumentException("Draw a lap with at least three corners.");
        }

        // The land is chosen afterwards, because it depends on the layout.
        var flat = new LandShape(0, 0, 0, 0);
        var rough = new TrackDesign([.. corners], flat, weights) { Name = "My track", Seed = seed };
        (var design, middles) = AddMissedBends(DesignBuilder.Fit(rough, middles), middles, x, y);
        int found = design.Corners.Length;
        design = DropSqueezed(design, middles);
        design = design.Corners.Length < found ? AddMissedBends(design, middles, x, y).Design : design;
        design = GoesRoundOnce(design) ? design : rough; // where corners run straight into each other, fitting can go wrong
        if (!GoesRoundOnce(design))
        {
            throw new ArgumentException(OneCrossing);
        }

        design = StartOnLongestStraight(design);
        var shape = DesignShape.Create(design);
        if (shape.Problem is { } problem)
        {
            throw new ArgumentException(problem);
        }

        double hilliness = weights.Elevation / 100;
        var plan = DesignBuilder.Plan(design, shape);
        LapSimulator.Run(plan, linePasses: 3);
        var land = SitePlanner.ChooseSite(plan, hilliness, new SeededRandom("sketch:" + seed), cancel);
        double low = RoadProfile.Create(plan, land.Height, hilliness).Z.Min();
        return design with { Land = land with { Low = low } };
    }

    /// <summary>A shaky hand can leave two corners almost on top of each other. One of them goes.</summary>
    private static TrackDesign DropSqueezed(TrackDesign design, List<MapPoint> middles)
    {
        for (int i = 0; i < 6 && design.Corners.Length > 4; i++)
        {
            var corners = DesignShape.Create(design).Corners;
            int tightest = Enumerable.Range(0, corners.Count).MinBy(k => corners[k].Radius);
            if (corners[tightest].Radius >= 12)
            {
                break;
            }

            // The slightest of it and its neighbours is most likely the shake of the hand.
            int n = corners.Count;
            int extra = new[] { tightest, (tightest + 1) % n, (tightest + n - 1) % n }.MinBy(k => Math.Abs(corners[k].Turn));
            middles.RemoveAt(extra);
            design = DesignBuilder.Fit(design with { Corners = design.Corners.RemoveAt(extra) }, middles);
        }

        return design;
    }

    private static int Crossings(double[] x, double[] y)
    {
        int n = x.Length, count = 0;
        double Side(int a, int b, int p) => ((x[b] - x[a]) * (y[p] - y[a])) - ((y[b] - y[a]) * (x[p] - x[a]));
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            for (int j = i + 2; j < n - (i == 0 ? 1 : 0); j++)
            {
                int after = (j + 1) % n;
                count += Side(i, next, j) * Side(i, next, after) < 0 && Side(j, after, i) * Side(j, after, next) < 0 ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>
    /// A lap that never crosses itself turns through exactly one circle. A figure of eight does not turn at all.
    /// </summary>
    private static bool GoesRoundOnce(TrackDesign design)
    {
        double turn = Math.Abs(CornerChain.Solve(design.Corners).Sum(a => a.Turn));
        return Math.Abs(turn - (2 * Math.PI)) < 0.05 || turn < 0.05;
    }

    /// <summary>Joins the ends, spaces the points evenly and takes out the shake of the hand.</summary>
    private static (double[] X, double[] Y) Even(IReadOnlyList<MapPoint> line)
    {
        var closed = new List<MapPoint>(line) { line[0] };
        double length = closed.Zip(closed.Skip(1), (a, b) => a.Distance(b)).Sum();
        int n = (int)(length / Step);
        double[] x = new double[n], y = new double[n];
        double passed = 0;
        for (int i = 0, k = 0; i < n; i++)
        {
            double at = length * i / n;
            while (k < closed.Count - 2 && passed + closed[k].Distance(closed[k + 1]) < at)
            {
                passed += closed[k].Distance(closed[k + 1]);
                k++;
            }

            double f = Math.Clamp((at - passed) / Math.Max(1e-6, closed[k].Distance(closed[k + 1])), 0, 1);
            (x[i], y[i]) = (Maths.Mix(closed[k].X, closed[k + 1].X, f), Maths.Mix(closed[k].Y, closed[k + 1].Y, f));
        }

        for (int pass = 0; pass < 3; pass++)
        {
            (x, y) = (Maths.WrapBlur(x, 2), Maths.WrapBlur(y, 2));
        }

        return (x, y);
    }

    private static List<(MapPoint Middle, double Heading, double Turn, double Length)> FindCorners(double[] x, double[] y, double most, double leastCurve)
    {
        int n = x.Length;
        double[] heading = new double[n], turn = new double[n], length = new double[n];
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            (heading[i], length[i]) = (Math.Atan2(y[j] - y[i], x[j] - x[i]), Maths.Hypot(x[j] - x[i], y[j] - y[i]));
        }

        for (int i = 0; i < n; i++)
        {
            turn[i] = Math.IEEERemainder(heading[i] - heading[(i + n - 1) % n], 2 * Math.PI);
        }

        double[] smooth = Maths.WrapBlur(turn, 1);
        int[] sign = [.. smooth.Select((t, i) => Math.Abs(t) / Math.Max(1, length[i]) > leastCurve ? Math.Sign(t) : 0)];
        for (int i = 0; i < n; i++)
        {
            // A short pause inside a corner is still the same corner.
            int before = sign[(i + n - 1) % n];
            if (sign[i] == 0 && before != 0 && (sign[(i + 1) % n] == before || sign[(i + 2) % n] == before))
            {
                sign[i] = before;
            }
        }

        int begin = Enumerable.Range(0, n).FirstOrDefault(i => sign[i] != sign[(i + n - 1) % n]);
        var found = new List<(MapPoint, double, double, double)>();
        for (int i = 0; i < n;)
        {
            int size = 1, at = (begin + i) % n;
            while (i + size < n && sign[(at + size) % n] == sign[at])
            {
                size++;
            }

            double total = Enumerable.Range(at, size).Sum(k => turn[k % n]);
            if (sign[at] != 0 && Math.Abs(total) >= LeastTurn)
            {
                // Very long corners become several, so each can be edited.
                int parts = Math.Abs(total) < most * Maths.Degree ? 1 : (int)Math.Ceiling(Math.Abs(total) / (Math.Min(most, 100) * Maths.Degree));
                double passed = 0, part = total / parts, since = 0;
                (MapPoint Point, double Heading) middle = default;
                for (int k = 0, p = 0; k < size && p < parts; k++)
                {
                    int q = (at + k) % n;
                    double before = Math.Abs(passed), after = Math.Abs(passed += turn[q]), half = Math.Abs(part * (p + 0.5));
                    since += length[q];
                    if (before < half && after >= half)
                    {
                        middle = (new MapPoint(x[q], y[q]), heading[(q + n - 1) % n] + (turn[q] / 2));
                    }

                    if (k == size - 1 || (p < parts - 1 && after >= Math.Abs(part * (p + 1))))
                    {
                        found.Add((middle.Point, middle.Heading, part, since));
                        (p, since) = (p + 1, 0);
                    }
                }
            }

            i += size;
        }

        return found;
    }

    /// <summary>Curves too gentle to be found show up as a straight that strays from the drawing, so bend it there.</summary>
    private static (TrackDesign Design, List<MapPoint> Middles) AddMissedBends(TrackDesign design, List<MapPoint> middles, double[] x, double[] y)
    {
        const double Allowed = 20;
        double before = double.PositiveInfinity;
        var kept = (design, middles);
        for (int added = 0; added < 8; added++)
        {
            var shape = DesignShape.Create(design);
            var (worst, where, along, furthest) = (Allowed, -1, 0.0, 0.0);
            for (int i = 0; i < x.Length; i++)
            {
                double best = double.PositiveInfinity, at = 0;
                for (int k = 0; k < shape.X.Length; k++)
                {
                    double d = Maths.Hypot(shape.X[k] - x[i], shape.Y[k] - y[i]);
                    (best, at) = d < best ? (d, k * shape.Spacing) : (best, at);
                }

                furthest = Math.Max(furthest, best);
                if (best > worst && !shape.Corners.Any(c => at > c.Start - 20 && at < c.End + 20))
                {
                    (worst, where, along) = (best, i, at);
                }
            }

            // An extra bend can also upset its neighbours. Only keep the ones that help.
            if (furthest >= before || (shape.Problem is not null && added > 0))
            {
                break;
            }

            (before, kept) = (furthest, (design, middles));
            if (where < 0)
            {
                break;
            }

            int index = shape.Corners.Count(c => c.Middle < along);
            var place = new MapPoint(x[where], y[where]);
            middles = [.. middles[..index], place, .. middles[index..]];
            design = DesignBuilder.Fit(design with { Corners = design.Corners.Insert(index, new DesignCorner([place], 300) { Gentle = true }) }, middles);
        }

        return kept;
    }

    private static TrackDesign StartOnLongestStraight(TrackDesign design)
    {
        var shape = DesignShape.Create(design);
        double Gap(int i)
        {
            int next = design.Next(i);
            return shape.Corners[next].Start - shape.Corners[i].End + (next == 0 ? shape.Length : 0);
        }

        // Where a lap crosses itself, some straights are too close to the bridge. Without any that fits, the longest will do.
        TrackDesign[] all = [.. Enumerable.Range(0, design.Corners.Length).OrderByDescending(Gap).Select(i => DesignEdits.StartAfter(design, i))];
        return (shape.Crossing is null ? null : all.FirstOrDefault(d => DesignShape.Create(d).Problem is null)) ?? all[0];
    }
}
