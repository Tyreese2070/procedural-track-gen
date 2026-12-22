using System.Collections.Immutable;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Line;
using TrackGen.Core.Track;

namespace TrackGen.Core.Editing;

/// <summary>
/// Makes new road for the parts of a lap that are not locked. Pieces of freshly composed laps are turned and scaled
/// to fit the gap, with their corners kept at a natural size. The start straight always stays.
/// </summary>
public static class SectionGenerator
{
    private const int Wanted = 14;
    private const int Tries = 60000;
    private const double RoomBetween = 45;

    /// <summary>A new design, or null when nothing fits or too little is unlocked.</summary>
    public static TrackDesign? Regenerate(TrackDesign design, string seed, CancellationToken cancel = default)
    {
        var random = new SeededRandom($"section:{seed}");
        bool changed = false;

        // Work backwards, so that replacing one gap does not renumber the ones still to do.
        for (int last = design.Corners.Length - 1; last >= 0; last--)
        {
            if (design.Corners[last].Locked)
            {
                continue;
            }

            int first = last;
            while (first > 0 && !design.Corners[first - 1].Locked)
            {
                first--;
            }

            if (last > first)
            {
                if (Fill(design, first, last, random, cancel) is not { } filled)
                {
                    return null;
                }

                (design, changed) = (filled, true);
            }

            last = first;
        }

        return changed ? design : null;
    }

    /// <summary>True when at least two corners in a row are free to change.</summary>
    public static bool CanRegenerate(TrackDesign design) =>
        Enumerable.Range(1, design.Corners.Length - 1).Any(i => !design.Corners[i].Locked && !design.Corners[i - 1].Locked);

    private static TrackDesign? Fill(TrackDesign design, int first, int last, SeededRandom r, CancellationToken cancel)
    {
        var old = design.Corners;
        int count = last - first + 1;
        double oldLength = Path(old.Skip(first).Take(count).SelectMany(c => c.Points));
        var found = new List<TrackDesign>();
        bool figureOfEight = Track.Crossing.IsFigureOfEight(CornerChain.Solve(old).Sum(a => a.Turn));
        List<DesignCorner>? source = null;
        for (int tries = 0; tries < Tries && found.Count < Wanted; tries++)
        {
            if (tries % 64 == 0)
            {
                cancel.ThrowIfCancellationRequested();
                source = Compose(r, design.Weights with { Feature = TrackFeature.None }) ?? source;
            }

            if (source is null)
            {
                continue;
            }

            // The new road has to leave a locked corner, and arrive at the next, along the same lines as before.
            var from = Anchor(old, first, -1, r);
            var to = Anchor(old, last, 1, r);
            int size = Math.Clamp(count + r.Int(-1, 1), 2, source.Count);
            var piece = source.GetRange(r.Int(0, source.Count - size), size);
            if (piece[0].Points.Length > 1 || piece[^1].Points.Length > 1)
            {
                continue;
            }

            var placed = Place(piece, from, to, mirror: r.Next() < 0.5);
            if (placed is null || Path(placed.SelectMany(c => c.Points)) / Math.Max(oldLength, 200) is < 0.6 or > 1.5)
            {
                continue;
            }

            var next = design with { Corners = [.. old[..first], .. placed, .. old[(last + 1)..]] };
            if (Drivable(next, first, placed.Count, figureOfEight))
            {
                found.Add(next);
            }
        }

        return found.Count == 0 ? null : found.MaxBy(d => Score(d, cancel));
    }

    /// <summary>
    /// Where the new road starts or ends: the corner itself when it is on the start straight, or else a point along
    /// the line that joins it to a locked corner.
    /// </summary>
    private static MapPoint Anchor(ImmutableArray<DesignCorner> corners, int index, int way, SeededRandom r)
    {
        var point = way < 0 ? corners[index].Points[0] : corners[index].Points[^1];
        if (index + way < 0 || index + way >= corners.Length)
        {
            return point;
        }

        var locked = way < 0 ? corners[index + way].Points[^1] : corners[index + way].Points[0];
        return locked + ((point - locked) * r.Range(0.6, 1.5));
    }

    private static List<DesignCorner>? Place(List<DesignCorner> piece, MapPoint from, MapPoint to, bool mirror)
    {
        MapPoint a = piece[0].Points[0], way = piece[^1].Points[0] - a, gap = to - from;
        double size = Maths.Hypot(way.X, way.Y), scale = Maths.Hypot(gap.X, gap.Y) / Math.Max(size, 1);
        if (scale is < 0.7 or > 1.4)
        {
            return null;
        }

        double flip = mirror ? -1 : 1, turn = Math.Atan2(gap.Y, gap.X) - Math.Atan2(way.Y * flip, way.X);
        double c = Math.Cos(turn) * scale, s = Math.Sin(turn) * scale;
        MapPoint Move(MapPoint p)
        {
            double x = p.X - a.X, y = (p.Y - a.Y) * flip;
            return new MapPoint(from.X + (x * c) - (y * s), from.Y + (x * s) + (y * c));
        }

        return [.. piece.Select(corner => corner with { Points = [.. corner.Points.Select(Move)] })];
    }

    private static bool Drivable(TrackDesign design, int first, int count, bool figureOfEight)
    {
        double total = 0;
        foreach (var arc in CornerChain.Solve(design.Corners))
        {
            total += arc.Turn;
            var corner = design.Corners[arc.Corner];
            double turn = Math.Abs(arc.Turn) / Maths.Degree;
            if (arc.Corner < first - 1 || arc.Corner > first + count)
            {
                continue;
            }

            bool squeezed = arc.Radius < corner.Radius * (corner.Locked ? 0.999 : 0.8) || arc.Radius < 12;
            bool wrongSize = !corner.Locked && (corner.Gentle ? turn > 22 : corner.Points.Length == 1 && turn < 18);
            if (turn > 112 || squeezed || wrongSize)
            {
                return false;
            }
        }

        // A lap that never crosses itself turns through exactly one circle, and a figure of eight not at all.
        if (Math.Abs(Math.Abs(total) - (figureOfEight ? 0 : 2 * Math.PI)) > 0.01)
        {
            return false;
        }

        var shape = DesignShape.Create(design);
        return shape.Problem is null && shape.Clearance(170) > RoomBetween;
    }

    private static double Score(TrackDesign design, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var track = DesignBuilder.Plan(design, DesignShape.Create(design));
        LapSimulator.Run(track, linePasses: 3);
        double digging = RoadProfile.Create(track, design.Land.Untouched, design.Weights.Elevation / 100).Earthworks;
        return LayoutScorer.Score(track, design.Weights) - (digging / 6);
    }

    private static double Path(IEnumerable<MapPoint> points)
    {
        double total = 0;
        MapPoint? last = null;
        foreach (var p in points)
        {
            total += last?.Distance(p) ?? 0;
            last = p;
        }

        return total;
    }

    /// <summary>The corners of a new lap laid out from zero. It does not have to close.</summary>
    private static List<DesignCorner>? Compose(SeededRandom r, TrackWeights w)
    {
        if (LayoutComposer.Compose(r, w) is not { } elements)
        {
            return null;
        }

        var corners = new List<DesignCorner>();
        double x = 0, y = 0, h = 0;
        foreach (var e in elements)
        {
            if (e.Kind == ElementKind.Straight || Math.Abs(e.Angle) < 0.01)
            {
                (x, y) = (x + (e.Length * Math.Cos(h)), y + (e.Length * Math.Sin(h)));
                continue;
            }

            double radius = e.Length / e.Angle;
            MapPoint At(double turn) => new(x + (radius * (Math.Sin(h + turn) - Math.Sin(h))), y + (radius * (Math.Cos(h) - Math.Cos(h + turn))));
            var points = CornerChain.Place(At(e.Angle / 2), h, e.Angle, Math.Abs(radius), CornerChain.PointsFor(e.Angle));
            corners.Add(new DesignCorner(points, Math.Abs(radius)) { Module = e.Module, Gentle = e.Kind == ElementKind.Bend });
            ((x, y), h) = (At(e.Angle), h + e.Angle);
        }

        return corners;
    }
}
