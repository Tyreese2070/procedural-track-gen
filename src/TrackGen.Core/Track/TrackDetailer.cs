using TrackGen.Core.Line;

namespace TrackGen.Core.Track;

/// <summary>
/// Turns a plain ribbon of road into a circuit, by rules a designer would use: width and banking first, then, once the
/// racing line and speeds are known, kerbs, runoff, pit lane and barriers. No random numbers, so it is repeatable.
/// </summary>
internal static class TrackDetailer
{
    private const double MostSlope = 0.5; // how fast barriers and runoff may move away from the road, per metre
    private const double VergeToWall = 8;
    private const double LaneOffset = 18.5;
    private const double SteepBank = 16;
    private const double BridgeWall = 1.25;

    /// <summary>Adds everything to a track that already has its layout, heights and planning speeds.</summary>
    /// <param name="shapeRoad">False for surveyed circuits, whose real widths are kept.</param>
    public static void AddDetails(Circuit track, bool shapeRoad)
    {
        if (shapeRoad)
        {
            SetWidths(track);
            SetBanking(track);
            RacingLine.Solve(track, passes: 12);
        }

        LapSimulator.RunRealCar(track);
        var (roomRight, foldRight) = Room(track, 1);
        var (roomLeft, foldLeft) = Room(track, -1);
        track.Pit = shapeRoad ? PlacePit(track, roomRight, roomLeft) : null;
        AddKerbs(track);
        AddRunoff(track);
        AddWalls(track, track.Right, 1, roomRight, foldRight);
        AddWalls(track, track.Left, -1, roomLeft, foldLeft);
    }

    /// <summary>Wide at the start and in heavy braking zones, where cars go side by side, and narrow where it is fast.</summary>
    private static void SetWidths(Circuit track)
    {
        int n = track.Count;
        var width = new double[n];
        for (int i = 0; i < n; i++)
        {
            double v = track.Speed[i];
            width[i] = Maths.Mix(14, 12.4, Maths.SmoothStep((v - 50) / 25));
            if (i * track.Spacing < track.StartStraight)
            {
                width[i] = 15;
            }
        }

        foreach (var c in track.Corners.Where(c => c.ApproachSpeed - c.MinSpeed > 25))
        {
            foreach (int i in Samples(track, c.Start - 130, c.End + 10))
            {
                width[i] = 15;
            }
        }

        foreach (var c in track.Corners.Where(c => c.Width is not null))
        {
            foreach (int i in Samples(track, c.Start - 40, c.End + 40))
            {
                width[i] = c.Width!.Value;
            }
        }

        width = Maths.WrapBlur(Maths.WrapBlur(width, 9), 9);
        for (int i = 0; i < n; i++)
        {
            track.WidthRight[i] = track.WidthLeft[i] = width[i] / 2;
        }
    }

    /// <summary>
    /// Corners lean inwards by up to 5 degrees, more when they are tight, and level out on the straights. Banked corners
    /// lean far more, and take longer to get there.
    /// </summary>
    private static void SetBanking(Circuit track)
    {
        var bank = track.Curvature.Select(k =>
        {
            double tight = Math.Abs(k) / (Math.Abs(k) + (1.0 / 110));
            return Math.Sign(k) * Math.Tan(6 * tight * Math.PI / 180);
        }).ToArray();
        foreach (var c in track.Corners.Where(c => c.Bank is not null))
        {
            foreach (int i in Samples(track, c.Start - 8, c.End + 8))
            {
                bank[i] = Math.Sign(c.Angle) * Math.Tan(c.Bank!.Value * Maths.Degree);
            }
        }

        bank = Maths.WrapBlur(Maths.WrapBlur(bank, 5), 5);
        for (int k = 0; k < track.Corners.Count; k++)
        {
            var c = track.Corners[k];
            if (c.Module != CornerModule.Banked || c.Bank is not null)
            {
                continue;
            }

            double steep = Math.Sign(c.Angle) * Math.Tan(SteepBank * Maths.Degree);
            double before = Math.Clamp(c.Start - (k > 0 ? track.Corners[k - 1].End : 0), 50, 110);
            double after = Math.Clamp((k + 1 < track.Corners.Count ? track.Corners[k + 1].Start : track.Length) - c.End, 50, 110);
            foreach (int i in Samples(track, c.Start - before, c.End + after))
            {
                double s = i * track.Spacing;
                double part = Math.Min(Maths.SmoothStep((s - c.Start + before) / (before + 20)), Maths.SmoothStep((c.End + after - s) / (after + 20)));
                bank[i] = Maths.Mix(bank[i], steep, part);
            }
        }

        bank.CopyTo(track.Bank, 0);
    }

    /// <summary>Kerbs go where the racing line touches the edge of the road: entry, apex and exit.</summary>
    private static void AddKerbs(Circuit track)
    {
        int n = track.Count;
        foreach (var (side, sign, width) in Sides(track))
        {
            var height = new double[n];
            foreach (var c in track.Corners)
            {
                bool inside = Math.Sign(c.Angle) == sign;
                bool high = c.Module is CornerModule.Chicane || (c.Module is CornerModule.None && c.Radius < 30 && Math.Abs(c.Angle) < 1.9);
                double tall = inside ? (high ? 0.09 : 0.05) : 0.03;
                foreach (int i in Samples(track, c.Start - 50, c.End + 60))
                {
                    if (width[i] - (track.LineOffset[i] * sign) < 2.1)
                    {
                        height[i] = Math.Max(height[i], tall);
                    }
                }
            }

            // Close small gaps, drop scraps, then ease the ends in and out.
            var on = Grow(Grow([.. height.Select(h => h > 0)], 4, true), 6, false);
            on = Grow(on, 4, true);
            for (int i = 0; i < n; i++)
            {
                height[i] = on[i] ? Math.Max(0.03, height[i]) : 0;
                side.Kerb[i] = on[i] ? (height[i] > 0.04 ? 1.5 : 2) : 0;
            }

            Maths.WrapBlur(height, 1).CopyTo(side.KerbHeight, 0);
            Maths.WrapBlur(side.Kerb, 1).CopyTo(side.Kerb, 0);
        }
    }

    /// <summary>Space on the outside of corners, sized by how fast cars arrive and how hard they must brake.</summary>
    private static void AddRunoff(Circuit track)
    {
        foreach (var (side, sign, _) in Sides(track))
        {
            foreach (var c in track.Corners.Where(c => Math.Sign(c.Angle) != sign))
            {
                double arrive = c.ApproachSpeed, slowest = c.MinSpeed;
                double size = Math.Clamp(5 + (0.0032 * ((arrive * arrive) - (slowest * slowest))) + (0.0022 * slowest * slowest), 7, 34);

                // Tarmac where cars arrive very fast and brake hard, gravel everywhere else.
                double tarmac = arrive > 75 && arrive - slowest > 30 ? 1 : 0;
                foreach (int i in Samples(track, c.Start - 15, c.End + 45))
                {
                    if (size > side.Runoff[i])
                    {
                        (side.Runoff[i], side.Tarmac[i]) = (size, tarmac);
                    }
                }
            }

            // Tapered ends, keeping the kind of the zone they belong to.
            double step = MostSlope * track.Spacing;
            Sweep(track.Count, (i, from) =>
            {
                if (side.Runoff[from] - step > side.Runoff[i])
                {
                    (side.Runoff[i], side.Tarmac[i]) = (side.Runoff[from] - step, side.Tarmac[from]);
                }
            });
        }
    }

    private static void AddWalls(Circuit track, TrackSide side, int sign, double[] room, double[] fold)
    {
        int n = track.Count;
        double[] width = sign > 0 ? track.WidthRight : track.WidthLeft, wall = side.Wall;
        double Lane(int i) => track.Pit is { } pit && pit.Side == sign ? pit.At(i * track.Spacing) ?? 0 : 0;
        for (int i = 0; i < n; i++)
        {
            side.Kerb[i] = Math.Min(side.Kerb[i], Math.Max(0, room[i] - width[i] - 0.5));
            double lane = Lane(i), gap = TrackSide.GravelGap * (1 - side.Tarmac[i]);
            side.Runoff[i] = lane > 0 ? 0 : side.Runoff[i];
            if (lane > 0 && lane - PitLane.HalfWidth < width[i] + side.Kerb[i] + 0.8)
            {
                (side.Kerb[i], side.KerbHeight[i]) = (0, 0); // nothing to bump over where the lane leaves the road
            }

            double runoff = side.Runoff[i] > 0 ? gap + side.Runoff[i] + 1.5 : 0;
            wall[i] = width[i] + Math.Max(VergeToWall, side.Kerb[i] + runoff);
            if (track.OnBridge(i * track.Spacing, 24))
            {
                (side.Kerb[i], side.KerbHeight[i], side.Runoff[i], wall[i]) = (0, 0, 0, width[i] + BridgeWall);
            }

            wall[i] = Math.Min(Math.Max(wall[i], lane > 0 ? lane + PitLane.HalfWidth + 4 : 0), room[i]);
        }

        double step = MostSlope * track.Spacing;
        Sweep(n, (i, from) => wall[i] = Math.Min(wall[i], wall[from] + step));
        Maths.WrapBlur(wall, 2).CopyTo(wall, 0);
        for (int i = 0; i < n; i++)
        {
            double free = Math.Min(wall[i] - 1, fold[i] - 3) - width[i] - side.Kerb[i] - (TrackSide.GravelGap * (1 - side.Tarmac[i]));
            side.Runoff[i] = Math.Max(0, Math.Min(side.Runoff[i], free));
            wall[i] = track.OnBridge(i * track.Spacing, 20) ? width[i] + BridgeWall : Math.Max(wall[i], width[i] + 1.2);
        }

        // No slivers of runoff, and no sudden ends.
        Sweep(n, (i, from) => side.Runoff[i] = Math.Min(side.Runoff[i], side.Runoff[from] + step));
        Maths.WrapBlur(side.Runoff, 1).CopyTo(side.Runoff, 0);
    }

    /// <summary>
    /// How far a barrier may stand from the centreline before it meets another part of the lap, and how far out the
    /// ground can be drawn before it folds up on the inside of a corner.
    /// </summary>
    private static (double[] Room, double[] Fold) Room(Circuit track, int sign)
    {
        int n = track.Count;
        double ds = track.Spacing;
        double[] room = new double[n], bends = new double[n];
        var curve = new TrackCurve(track);
        Parallel.For(0, n, i =>
        {
            double best = 60;
            for (int j = 0; j < n; j++)
            {
                double dx = track.X[j] - track.X[i], dy = track.Y[j] - track.Y[i], q = (dx * dx) + (dy * dy);
                if (q > 120 * 120)
                {
                    continue;
                }

                int apart = Math.Abs(i - j);
                double along = Math.Min(apart, n - apart) * ds, d = Math.Sqrt(q);
                double across = ((dx * track.NormalX[i]) + (dy * track.NormalY[i])) * sign;
                if (along > 30 && d < along * 0.8 && across > 0.3 * d)
                {
                    best = Math.Min(best, (d / 2) - 1);
                }
            }

            (room[i], bends[i]) = (best, curve.TightestBend(i * ds, sign));
        });
        double[] fold = [.. room.Select((_, i) => Enumerable.Range(i - 4, 9).Max(j => bends[Maths.Wrap(j, n)])).Select(b => b > 0 ? 0.85 / b : 1000)];
        return ([.. room.Zip(fold, (r, f) => Math.Min(r, f * 0.94))], fold);
    }

    /// <summary>
    /// Beside the start straight, on the inside of the lap if it fits there. Each end goes round the inside of the
    /// corner next to it when that corner is wide enough.
    /// </summary>
    private static PitLane? PlacePit(Circuit track, double[] right, double[] left)
    {
        double from = 30, to = track.StartStraight - 90;
        if (to - from < (2 * PitLane.Ramp) + 120)
        {
            return null;
        }

        PitLane? best = null;
        int most = -1;
        foreach (int side in (ReadOnlySpan<int>)[track.Direction, -track.Direction])
        {
            double[] room = side > 0 ? right : left;
            bool Fits(PitLane p) => Samples(track, p.Start, p.End).All(i => room[i] > (p.At(i * track.Spacing) ?? 0) + PitLane.HalfWidth + 2);
            var pit = new PitLane(side, from, to, LaneOffset, from + PitLane.Ramp, to - PitLane.Ramp, track.Length);
            if (!Fits(pit))
            {
                continue;
            }

            int ends = 0;
            if (PastLastCorner(track, pit) is { } early && Fits(early))
            {
                (pit, ends) = (early, 1);
            }

            if (PastFirstCorner(track, pit) is { } late && Fits(late))
            {
                (pit, ends) = (late, ends + 1);
            }

            if (ends > most)
            {
                (best, most) = (pit, ends);
            }
        }

        return best;
    }

    private static PitLane? PastLastCorner(Circuit track, PitLane pit)
    {
        if (track.Corners.Count < 3)
        {
            return null;
        }

        var (last, before) = (track.Corners[^1], track.Corners[^2]);
        double start = last.Start - 10 - PitLane.Ramp;
        return RoundTheInside(last, pit.Side) && start > before.End - 10 ? pit with { Start = start - track.Length, StraightFrom = 50 } : null;
    }

    private static PitLane? PastFirstCorner(Circuit track, PitLane pit)
    {
        if (track.Corners.Count < 3)
        {
            return null;
        }

        var (first, next) = (track.Corners[0], track.Corners[1]);
        double end = first.End + 20 + PitLane.Ramp;
        return RoundTheInside(first, pit.Side) && end < next.Start + 10 ? pit with { End = end, StraightTo = first.Start - 50 } : null;
    }

    /// <summary>The lane is on the inside of this corner, and still wide enough there to drive round.</summary>
    private static bool RoundTheInside(CornerInfo c, int side) => Math.Sign(c.Angle) == side && c.Radius - PitLane.CornerOffset > 17;

    private static (TrackSide Side, int Sign, double[] Width)[] Sides(Circuit track) =>
        [(track.Right, 1, track.WidthRight), (track.Left, -1, track.WidthLeft)];

    private static IEnumerable<int> Samples(Circuit track, double from, double to)
    {
        for (int i = (int)Math.Ceiling(from / track.Spacing); i <= to / track.Spacing; i++)
        {
            yield return Maths.Wrap(i, track.Count);
        }
    }

    /// <summary>Passes a rule from each sample to its neighbour, all the way round in both directions.</summary>
    private static void Sweep(int n, Action<int, int> rule)
    {
        for (int i = 0; i < 2 * n; i++)
        {
            rule((i + 1) % n, i % n);
        }

        for (int i = 2 * n; i > 0; i--)
        {
            rule((i - 1) % n, i % n);
        }
    }

    /// <summary>Grows the marked stretches (or the unmarked ones) by some samples at both ends.</summary>
    private static bool[] Grow(bool[] marks, int by, bool marked) =>
        [.. marks.Select((_, i) => Enumerable.Range(i - (by / 2), by + 1).Any(j => marks[Maths.Wrap(j, marks.Length)] == marked) == marked)];
}
