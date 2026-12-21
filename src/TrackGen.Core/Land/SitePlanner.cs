using TrackGen.Core.Generation;
using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>Finds a place for a layout on the landscape, then bends the layout to suit the ground.</summary>
internal static class SitePlanner
{
    private const double FullHeight = 85;

    /// <summary>Tries several places and returns the land around the one that suits this layout best.</summary>
    public static Func<double, double, double> ChooseSite(
        Circuit track, double hilliness, SeededRandom r, CancellationToken cancel)
    {
        double amplitude = FullHeight * hilliness;
        var landscape = new Landscape(r);
        var sites = new (double X, double Y)[40];
        for (int i = 0; i < sites.Length; i++)
        {
            sites[i] = (r.Range(-20000, 20000), r.Range(-20000, 20000));
        }

        Func<double, double, double> LandAt(int i)
        {
            var (ox, oy) = sites[i];
            return (x, y) => amplitude * landscape.Height(x + ox, y + oy);
        }

        var scores = new double[sites.Length];
        if (amplitude > 0)
        {
            Parallel.For(0, sites.Length, new ParallelOptions { CancellationToken = cancel }, i =>
                scores[i] = ScoreSite(track, RoadProfile.Create(track, LandAt(i), hilliness), amplitude));
        }

        int best = 0;
        for (int i = 1; i < scores.Length; i++)
        {
            if (scores[i] > scores[best])
            {
                best = i;
            }
        }

        return LandAt(best);
    }

    /// <summary>
    /// Nudges bends, straights and corner angles, re-closes the loop, and keeps changes that
    /// need less digging and filling.
    /// </summary>
    public static Circuit FollowLand(
        Circuit track, Func<double, double, double> land, double hilliness, SeededRandom r, CancellationToken cancel)
    {
        if (hilliness <= 0)
        {
            return track;
        }

        double target = track.Length;
        var current = track;
        double cost = RoadProfile.Create(track, land, hilliness).Earthworks;
        for (int i = 0; i < 260; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var elements = current.Elements.Select(e => e.Clone()).ToList();
            Nudge(elements, r, i < 130 ? 1 : 0.45);
            if (!LoopCloser.Close(elements) || Math.Abs((elements.Sum(e => e.Length) / target) - 1) > 0.04)
            {
                continue;
            }

            var next = LayoutBuilder.Build(elements);
            if (next is null)
            {
                continue;
            }

            double nextCost = RoadProfile.Create(next, land, hilliness).Earthworks;
            if (nextCost < cost)
            {
                (cost, current) = (nextCost, next);
            }
        }

        return current;
    }

    public static void Apply(Circuit track, Func<double, double, double> land, double hilliness)
    {
        var profile = RoadProfile.Create(track, land, hilliness);
        double low = profile.Z.Min();
        int n = track.Count;
        for (int i = 0; i < n; i++)
        {
            track.Z[i] = profile.Z[i] - low;
            track.Grade[i] = profile.Grade[i];
            track.VerticalCurvature[i] = (profile.Grade[i] - profile.Grade[(i - 1 + n) % n]) / track.Spacing;
        }

        track.Earthworks = profile.Earthworks;
        track.NaturalGround = (x, y) => land(x, y) - low;
        track.UpdateHeightStats();
    }

    private static void Nudge(List<LayoutElement> elements, SeededRandom r, double size)
    {
        for (int change = r.Int(1, 4); change > 0; change--)
        {
            var e = elements[r.Int(1, elements.Count - 1)];
            switch (e.Kind)
            {
                case ElementKind.Bend:
                    e.Angle += r.Range(-7, 7) * Maths.Degree * size;
                    break;
                case ElementKind.Straight:
                    e.Length = Math.Max(e.MinLength, Math.Min(e.MaxLength, e.Length * (1 + (r.Range(-0.3, 0.3) * size))));
                    break;
                default:
                    e.Angle *= 1 + (r.Range(-0.14, 0.14) * size);
                    break;
            }
        }
    }

    private static double ScoreSite(Circuit track, RoadProfile profile, double amplitude)
    {
        double At(double s) => profile.Z[Maths.Wrap(Maths.Round(s / track.Spacing), track.Count)];

        double range = profile.Z.Max() - profile.Z.Min();
        double score = (Math.Min(1.3, range / (1.15 * amplitude)) * 2) - (profile.Earthworks / amplitude * 5);

        // Uphill braking zones are easier to overtake into.
        foreach (var c in track.Corners.Where(c => c.OvertakingSpot))
        {
            score += Math.Clamp((At(c.Start) - At(c.Start - 150)) / 15, -0.3, 0.3);
        }

        // A compression wants to dive in and climb out.
        var dip = track.Corners.Where(c => c.Module == CornerModule.Compression).ToList();
        if (dip.Count > 0)
        {
            score += 2.5 * Math.Min(1, (At(dip[2].End + 80) - At(dip[0].Start)) / (0.3 * amplitude));
            score += Math.Min(1, (At(dip[0].Start - 150) - At(dip[0].Start)) / (0.1 * amplitude));
        }

        return score;
    }
}
