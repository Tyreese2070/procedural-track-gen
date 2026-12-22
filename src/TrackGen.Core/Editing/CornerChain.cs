using System.Collections.Immutable;

namespace TrackGen.Core.Editing;

/// <summary>One rounded point: the road arrives with a heading, turns by an angle on an arc, and leaves.</summary>
/// <param name="Corner">Which corner of the design it belongs to.</param>
/// <param name="Point">Where the straights either side would meet.</param>
/// <param name="Heading">Direction of arrival.</param>
/// <param name="Turn">Positive turns right.</param>
/// <param name="Radius">The radius that fits, which may be less than the one asked for.</param>
/// <param name="Tangent">Distance from the point to where the arc begins and ends.</param>
internal readonly record struct ChainArc(int Corner, MapPoint Point, double Heading, double Turn, double Radius, double Tangent)
{
    /// <summary>The middle of the arc.</summary>
    public MapPoint Apex => Point + (Inward * (Radius * ((1 / Math.Cos(Turn / 2)) - 1)));

    private MapPoint Inward
    {
        get
        {
            double middle = Heading + (Turn / 2);
            return new MapPoint(-Math.Sin(middle), Math.Cos(middle)) * Math.Sign(Turn);
        }
    }
}

/// <summary>The straight lines and arcs a design is made of.</summary>
internal static class CornerChain
{
    /// <summary>Above this a corner is given a second point.</summary>
    private const double MostTurn = 115 * Maths.Degree;

    private const double SharpestTurn = 170 * Maths.Degree;

    public static ChainArc[] Solve(IReadOnlyList<DesignCorner> corners)
    {
        var points = new List<(int Corner, MapPoint At)>(corners.Count + 8);
        for (int c = 0; c < corners.Count; c++)
        {
            foreach (var p in corners[c].Points)
            {
                points.Add((c, p));
            }
        }

        int n = points.Count;
        double[] heading = new double[n], length = new double[n], turn = new double[n], tangent = new double[n];
        for (int i = 0; i < n; i++)
        {
            var way = points[(i + 1) % n].At - points[i].At;
            (heading[i], length[i]) = (Math.Atan2(way.Y, way.X), Maths.Hypot(way.X, way.Y));
        }

        for (int i = 0; i < n; i++)
        {
            turn[i] = Math.IEEERemainder(heading[i] - heading[(i + n - 1) % n], 2 * Math.PI);
            tangent[i] = corners[points[i].Corner].Radius * Math.Tan(Math.Min(Math.Abs(turn[i]), SharpestTurn) / 2);
        }

        // Where two arcs would overlap on the line between them, the larger one gives way first, so tight corners stay
        // drivable, until each has half of the line.
        var fit = new double[n];
        Array.Fill(fit, 1);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if (tangent[i] + tangent[j] > length[i])
            {
                double half = length[i] / 2;
                double first = Math.Max(half, length[i] - tangent[j]), second = Math.Max(half, length[i] - tangent[i]);
                (fit[i], fit[j]) = (Math.Min(fit[i], first / tangent[i]), Math.Min(fit[j], second / tangent[j]));
            }
        }

        var arcs = new ChainArc[n];
        for (int i = 0; i < n; i++)
        {
            var (corner, at) = points[i];
            arcs[i] = new ChainArc(corner, at, heading[(i + n - 1) % n], turn[i], corners[corner].Radius * fit[i], tangent[i] * fit[i]);
        }

        return arcs;
    }

    /// <summary>The middle of a corner, where its handle is.</summary>
    public static MapPoint Apex(ReadOnlySpan<ChainArc> arcs, int corner)
    {
        var mine = Of(arcs, corner);
        int half = mine.Length / 2;
        return mine.Length % 2 == 1 ? mine[half].Apex : (mine[half - 1].Point + mine[half].Point) * 0.5;
    }

    /// <summary>Total turn of a corner.</summary>
    public static double Turn(ReadOnlySpan<ChainArc> arcs, int corner)
    {
        double total = 0;
        foreach (var arc in Of(arcs, corner))
        {
            total += arc.Turn;
        }

        return total;
    }

    /// <summary>
    /// Gives a corner the number of points its angle needs, spaced so that its arcs join into one. The middle of the
    /// corner stays where it is.
    /// </summary>
    public static ImmutableArray<DesignCorner> Tidy(ImmutableArray<DesignCorner> corners, int index)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            var arcs = Solve(corners);
            double turn = Turn(arcs, index);
            var corner = corners[index];
            int have = corner.Points.Length;
            int wanted = Math.Abs(turn) > MostTurn * have ? have + 1 : have > 1 && Math.Abs(turn) < MostTurn * (have - 1) * 0.9 ? have - 1 : have;
            if (have == 1 && wanted == 1)
            {
                break;
            }

            var points = Place(Apex(arcs, index), Of(arcs, index)[0].Heading, turn, corner.Radius, wanted);
            double moved = wanted == have ? points.Zip(corner.Points, (a, b) => a.Distance(b)).Max() : 1000;
            corners = corners.SetItem(index, corner with { Points = points });
            if (moved < 0.01)
            {
                break;
            }
        }

        return corners;
    }

    /// <summary>The points of an arc with a given middle, where the road arrives with a heading and turns.</summary>
    public static ImmutableArray<MapPoint> Place(MapPoint apex, double heading, double turn, double radius, int count)
    {
        double middle = heading + (turn / 2), side = Math.Sign(turn), each = turn / count;
        var centre = apex + (new MapPoint(-Math.Sin(middle), Math.Cos(middle)) * (side * radius));
        double reach = radius / Math.Cos(each / 2);
        var points = new MapPoint[count];
        for (int i = 0; i < count; i++)
        {
            double h = heading + (each * (i + 0.5));
            points[i] = centre - (new MapPoint(-Math.Sin(h), Math.Cos(h)) * (side * reach));
        }

        return [.. points];
    }

    public static int PointsFor(double turn) => Math.Max(1, (int)Math.Ceiling(Math.Abs(turn) / MostTurn));

    private static ReadOnlySpan<ChainArc> Of(ReadOnlySpan<ChainArc> arcs, int corner)
    {
        int from = 0;
        while (arcs[from].Corner != corner)
        {
            from++;
        }

        int to = from;
        while (to < arcs.Length && arcs[to].Corner == corner)
        {
            to++;
        }

        return arcs[from..to];
    }
}
