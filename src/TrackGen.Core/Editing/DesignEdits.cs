using System.Collections.Immutable;
using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Editing;

/// <summary>
/// The changes you can make to a design. Each returns a new design. None of them checks whether the result can be
/// built: <see cref="DesignShape.Problem"/> says so.
/// </summary>
public static class DesignEdits
{
    public const double MinRadius = 12;
    public const double MaxRadius = 900;

    /// <summary>Moves a corner so that its middle lies at a point.</summary>
    public static TrackDesign MoveCorner(TrackDesign design, int index, MapPoint to)
    {
        var corners = design.Corners;
        for (int pass = 0; pass < 6; pass++)
        {
            var off = to - CornerChain.Apex(CornerChain.Solve(corners), index);
            corners = CornerChain.Tidy(Shift(corners, index, pass == 0 ? off : off * 0.7), index);
        }

        return TidyAround(design with { Corners = corners }, index);
    }

    /// <summary>Moves the straight after a corner, together with the corners at both its ends.</summary>
    public static TrackDesign MoveStraight(TrackDesign design, int index, MapPoint by)
    {
        int next = design.Next(index);
        var corners = Shift(Shift(design.Corners, index, by), next, by);
        return TidyAround(TidyAround(design with { Corners = corners }, index), next);
    }

    public static TrackDesign SetRadius(TrackDesign design, int index, double radius)
    {
        var corner = design.Corners[index];
        return TidyAround(design.With(index, corner with { Radius = Math.Clamp(radius, MinRadius, MaxRadius) }), index);
    }

    /// <summary>
    /// Changes how far a corner turns, by moving it out from or in towards the straight line between its neighbours.
    /// The radius comes down when an arc that long would not fit between them.
    /// </summary>
    /// <param name="design">The design to change.</param>
    /// <param name="index">The corner.</param>
    /// <param name="degrees">The size of the angle. The corner keeps turning the same way.</param>
    public static TrackDesign SetAngle(TrackDesign design, int index, double degrees)
    {
        double wanted = Math.Clamp(degrees, 5, 175) * Maths.Degree;
        int n = design.Corners.Length;
        var corner = design.Corners[index];
        double space = Math.Min(corner.Points[0].Distance(design.Corners[(index + n - 1) % n].Points[^1]), corner.Points[^1].Distance(design.Corners[(index + 1) % n].Points[0]));
        double most = Math.Max(MinRadius, 0.5 * space / Math.Tan(Math.Min(wanted, 115 * Maths.Degree) / 2));
        design = design.With(index, corner with { Radius = Math.Min(corner.Radius, most) });
        var arcs = CornerChain.Solve(design.Corners);
        var apex = CornerChain.Apex(arcs, index);
        double turn = CornerChain.Turn(arcs, index);
        var first = arcs.First(a => a.Corner == index);
        double middle = first.Heading + (turn / 2), side = turn < 0 ? -1 : 1;
        var outward = new MapPoint(Math.Sin(middle), -Math.Cos(middle)) * side;

        // The further out, the larger the angle, so close in on the right distance.
        TrackDesign At(double distance) => MoveCorner(design, index, apex + (outward * distance));
        double Size(TrackDesign d) => side * CornerChain.Turn(CornerChain.Solve(d.Corners), index);
        double low = 0, high = 0;
        for (double reach = 20; reach < 3000 && Size(At(low)) > wanted; reach *= 1.6)
        {
            low = -reach;
        }

        for (double reach = 20; reach < 3000 && Size(At(high)) < wanted; reach *= 1.6)
        {
            high = reach;
        }

        for (int i = 0; i < 18; i++)
        {
            double mid = (low + high) / 2;
            (low, high) = Size(At(mid)) < wanted ? (mid, high) : (low, mid);
        }

        return At((low + high) / 2);
    }

    /// <summary>Puts a new corner on the straight after a corner, set off to one side so it can be seen and dragged.</summary>
    public static TrackDesign AddCorner(TrackDesign design, int index, MapPoint near)
    {
        var (from, along, length) = Straight(design, index);
        double at = Math.Clamp(Dot(near - from, along), length * 0.25, length * 0.75);
        var across = new MapPoint(-along.Y, along.X) * Math.Min(45, length * 0.14);
        TrackDesign On(int side) => Insert(design, index, new DesignCorner([from + (along * at) + (across * side)], 70));
        var right = On(1);
        return DesignShape.Create(right).Problem is null ? right : On(-1);
    }

    /// <summary>Puts a tight right-left-right, or its mirror image, on the straight after a corner.</summary>
    /// <returns>The new design, or null when the straight is too short.</returns>
    public static TrackDesign? AddChicane(TrackDesign design, int index, MapPoint near)
    {
        const double Half = 34, Aside = 19;
        var (from, along, length) = Straight(design, index);
        if (length < 170)
        {
            return null;
        }

        double at = Math.Clamp(Dot(near - from, along), 80, length - 80);
        var across = new MapPoint(-along.Y, along.X);
        TrackDesign On(int side)
        {
            // Last one first, because each goes in right after the same corner.
            var result = design;
            foreach (var (ahead, aside) in new[] { (Half, 0.0), (0.0, Aside * side), (-Half, 0.0) })
            {
                var corner = new DesignCorner([from + (along * (at + ahead)) + (across * aside)], 24) { Module = CornerModule.Chicane };
                result = Insert(result, index, corner);
            }

            return result;
        }

        var right = On(1);
        return DesignShape.Create(right).Problem is null ? right : On(-1);
    }

    /// <summary>Takes a corner out, joining its neighbours with a straight.</summary>
    /// <returns>The new design, or null when too few corners would be left.</returns>
    public static TrackDesign? Remove(TrackDesign design, int index)
    {
        if (design.Corners.Length < 4)
        {
            return null;
        }

        var result = design with { Corners = design.Corners.RemoveAt(index) };
        int n = result.Corners.Length;
        return Tidied(Tidied(result, index % n), (index + n - 1) % n);
    }

    /// <summary>Makes the straight after a corner the one with the start line and pits.</summary>
    public static TrackDesign StartAfter(TrackDesign design, int index)
    {
        int first = design.Next(index);
        return design with { Corners = [.. design.Corners[first..], .. design.Corners[..first]] };
    }

    /// <summary>Raises or lowers the land around a place. Clicks close together add up to one hill.</summary>
    public static TrackDesign ShapeLand(TrackDesign design, MapPoint at, double radius, double height)
    {
        var bumps = design.Land.Bumps;
        int same = Array.FindIndex(bumps, b => b.Radius == radius && new MapPoint(b.X, b.Y).Distance(at) < radius * 0.15);
        LandBump[] changed = same < 0
            ? [.. bumps, new LandBump(at.X, at.Y, radius, height)]
            : [.. bumps.Select((b, i) => i == same ? b with { Height = b.Height + height } : b).Where(b => Math.Abs(b.Height) > 0.01)];
        return design with { Land = design.Land with { Bumps = changed } };
    }

    /// <summary>The straight after a corner: where it starts, its direction and its length between corner points.</summary>
    private static (MapPoint From, MapPoint Along, double Length) Straight(TrackDesign design, int index)
    {
        MapPoint from = design.Corners[index].Points[^1], to = design.Corners[design.Next(index)].Points[0];
        double length = Math.Max(1, from.Distance(to));
        return (from, (to - from) * (1 / length), length);
    }

    private static double Dot(MapPoint a, MapPoint b) => (a.X * b.X) + (a.Y * b.Y);

    private static TrackDesign Insert(TrackDesign design, int index, DesignCorner corner) =>
        design with { Corners = design.Corners.Insert(index + 1, corner) };

    private static ImmutableArray<DesignCorner> Shift(ImmutableArray<DesignCorner> corners, int index, MapPoint by) =>
        corners.SetItem(index, corners[index] with { Points = [.. corners[index].Points.Select(p => p + by)] });

    private static TrackDesign Tidied(TrackDesign design, int index) => design with { Corners = CornerChain.Tidy(design.Corners, index) };

    private static TrackDesign TidyAround(TrackDesign design, int index)
    {
        int n = design.Corners.Length;
        design = Tidied(Tidied(design, (index + n - 1) % n), (index + 1) % n);
        return Tidied(design, index);
    }
}
