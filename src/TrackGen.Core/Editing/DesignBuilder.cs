using System.Collections.Immutable;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Line;
using TrackGen.Core.Track;

namespace TrackGen.Core.Editing;

/// <summary>Turns finished tracks into editable designs, and designs into finished tracks.</summary>
public static class DesignBuilder
{
    /// <summary>The editable form of a track, or null for surveyed circuits, which have no layout to edit.</summary>
    public static TrackDesign? FromTrack(Circuit track)
    {
        if (track.Design is not null)
        {
            return track.Design;
        }

        if (track.Elements.Count == 0 || track.Land is null || track.Weights is null)
        {
            return null;
        }

        var curve = new TrackCurve(track);
        var corners = new List<DesignCorner>();
        var middles = new List<MapPoint>();
        double s = 0;
        foreach (var e in track.Elements)
        {
            double middle = s + (e.Length / 2), turn = e.Angle * track.Direction;
            s += e.Length;
            if (e.Kind == ElementKind.Straight || Math.Abs(turn) < 0.5 * Maths.Degree)
            {
                continue;
            }

            var p = curve.At(middle);
            double radius = e.Length / Math.Abs(turn), heading = Math.Atan2(p.TangentY, p.TangentX) - (turn / 2);
            middles.Add(new MapPoint(p.X, p.Y));
            corners.Add(new DesignCorner(CornerChain.Place(middles[^1], heading, turn, radius, CornerChain.PointsFor(turn)), radius)
            {
                Module = e.Module,
                Gentle = e.Kind == ElementKind.Bend,
            });
        }

        var design = new TrackDesign([.. corners], track.Land, track.Weights) { Name = $"{track.Name} (edited)", Seed = track.Seed };
        return Fit(design, middles);
    }

    /// <summary>Builds the finished track: heights, racing line, speeds and everything beside the road.</summary>
    /// <exception cref="InvalidOperationException">The design has a problem that stops it being built.</exception>
    public static Circuit Build(TrackDesign design)
    {
        var shape = DesignShape.Create(design);
        if (shape.Problem is not null)
        {
            throw new InvalidOperationException(shape.Problem);
        }

        var track = Plan(design, shape);
        SetHeights(track, design, shape);
        LapSimulator.Run(track);
        TrackDetailer.AddDetails(track, shapeRoad: true);
        return track;
    }

    /// <summary>Things worth knowing about a finished track that do not stop it being driven.</summary>
    public static IReadOnlyList<string> Warnings(Circuit track)
    {
        var list = new List<string>();
        if (track.Design is { } design)
        {
            int[] squeezed = [.. DesignShape.Create(design).Corners.Zip(design.Corners).Where(c => c.First.Number is not null && c.First.Radius < c.Second.Radius * 0.75).Select(c => c.First.Number!.Value)];
            if (squeezed.Length > 0)
            {
                list.Add($"Tighter than asked, because the next corner is so close: {string.Join(", ", squeezed.Take(5))}{(squeezed.Length > 5 ? "..." : "")}.");
            }
        }

        double steepest = Math.Max(track.SteepestClimb, -track.SteepestDrop);
        if (steepest > 0.17)
        {
            list.Add($"Very steep: {steepest * 100:F0}% in one place.");
        }

        if (track.Pit is null)
        {
            list.Add(track.StartStraight < 440 ? "The start straight is too short for a pit lane." : "There is no room for a pit lane.");
        }

        return list;
    }

    /// <summary>The layout alone, flat and without details. Enough to compare layouts.</summary>
    internal static Circuit Plan(TrackDesign design, DesignShape shape)
    {
        var corners = new List<CornerInfo>();
        for (int i = 0; i < shape.Corners.Count; i++)
        {
            var (span, wish) = (shape.Corners[i], design.Corners[i]);
            if (span.Number is int number)
            {
                corners.Add(new CornerInfo
                {
                    Number = number,
                    Start = span.Start,
                    End = span.End,
                    Angle = span.Turn,
                    Radius = span.Radius,
                    Module = wish.Module,
                    Width = wish.Width,
                    Bank = wish.Bank,
                });
            }
        }

        var track = new Circuit(shape.X.Length, shape.Spacing, shape.Length, corners)
        {
            Name = design.Name,
            Seed = design.Seed,
            Weights = design.Weights,
            GeneratorVersion = TrackGenerator.Version,
            Design = design,
            Direction = Way(shape),
            StartStraight = shape.Corners[0].Start,
            StartLine = shape.Corners[0].Start * 0.55,
        };
        shape.X.CopyTo(track.X, 0);
        shape.Y.CopyTo(track.Y, 0);
        shape.Curvature.CopyTo(track.Curvature, 0);
        track.UpdateNormals();
        return track;
    }

    /// <summary>1 for clockwise, -1 for anticlockwise. A figure of eight is both, so there the first corner decides.</summary>
    private static int Way(DesignShape shape)
    {
        double turn = shape.Corners.Sum(c => c.Turn);
        return Math.Sign(Crossing.IsFigureOfEight(turn) ? shape.Corners[0].Turn : turn) >= 0 ? 1 : -1;
    }

    /// <summary>Moves each corner until its middle lies where it should, making up for the easing of the road.</summary>
    internal static TrackDesign Fit(TrackDesign design, IReadOnlyList<MapPoint> middles)
    {
        // Corners close together push each other around, so step back and go gentler whenever it gets worse.
        var (best, least, gain) = (design, double.PositiveInfinity, 0.7);
        for (int pass = 0; pass < 14; pass++)
        {
            var spans = DesignShape.Create(design).Corners;
            double off = spans.Select((c, i) => c.Apex.Distance(middles[i])).Sum();
            if (off < least)
            {
                (best, least) = (design, off);
            }
            else
            {
                (design, gain) = (best, gain / 2);
                spans = DesignShape.Create(design).Corners;
            }

            design = design with
            {
                Corners = [.. design.Corners.Select((c, i) => c with { Points = [.. c.Points.Select(p => p + ((middles[i] - spans[i].Apex) * gain))] })],
            };
        }

        design = best;
        for (int i = 0; i < design.Corners.Length; i++)
        {
            design = design with { Corners = CornerChain.Tidy(design.Corners, i) };
        }

        return design;
    }

    private static void SetHeights(Circuit track, TrackDesign design, DesignShape shape)
    {
        // The road follows the land as it was before any hills were added by hand, so those never move the road.
        var profile = RoadProfile.Create(track, design.Land.Untouched, design.Weights.Elevation / 100);
        double[] lift = Lift(track, design, shape);
        int n = track.Count;
        for (int i = 0; i < n; i++)
        {
            track.Z[i] = profile.Z[i] + lift[i];
            track.Grade[i] = profile.Grade[i] + ((lift[(i + 1) % n] - lift[i]) / track.Spacing);
        }

        if (RoadProfile.MakeBridge(track, track.Z)) // raised and lowered corners may have closed the gap
        {
            for (int i = 0; i < n; i++)
            {
                track.Grade[i] = (track.Z[(i + 1) % n] - track.Z[i]) / track.Spacing;
            }
        }

        track.Earthworks = profile.Earthworks;
        track.Land = design.Land;
        track.NaturalGround = design.Land.Height;
        track.UpdateVerticalCurvature();
        track.UpdateHeightStats();
    }

    /// <summary>Raised and lowered corners, joined smoothly along the lap.</summary>
    private static double[] Lift(Circuit track, TrackDesign design, DesignShape shape)
    {
        int n = track.Count, corners = design.Corners.Length;
        var lift = new double[n];
        if (design.Corners.All(c => c.Lift == 0))
        {
            return lift;
        }

        for (int c = 0; c < corners; c++)
        {
            int next = (c + 1) % corners;
            double from = shape.Corners[c].Middle, to = shape.Corners[next].Middle + (next == 0 ? track.Length : 0);
            for (int i = (int)Math.Ceiling(from / track.Spacing); i * track.Spacing < to; i++)
            {
                double f = ((i * track.Spacing) - from) / (to - from);
                lift[Maths.Wrap(i, n)] = Maths.Mix(design.Corners[c].Lift, design.Corners[next].Lift, Maths.SmoothStep(f));
            }
        }

        return Maths.WrapBlur(Maths.WrapBlur(lift, 8), 8);
    }
}
