namespace TrackGen.Core.Track;

/// <summary>The one place where a figure-of-eight lap meets itself. One road passes over the other on a bridge.</summary>
/// <param name="First">Metres along the lap.</param>
/// <param name="Second">Metres along the lap, further round.</param>
/// <param name="Angle">Between the two roads, in radians, at most a right angle.</param>
public sealed record Crossing(double First, double Second, double Angle)
{
    /// <summary>From one road surface to the other: room for a car and a thick deck.</summary>
    public const double Rise = 7.6;

    /// <summary>Higher than this, the banks up to the bridge would be too steep.</summary>
    public const double HighestRise = 9;

    /// <summary>How far each road climbs or dips towards the crossing.</summary>
    public const double Approach = 190;

    /// <summary>Half the length of the bridge. Roads that meet at a slant need a longer one.</summary>
    public double HalfSpan => 31 / Math.Sin(Angle);

    /// <summary>Parts of the lap this close to the crossing are allowed to be near each other.</summary>
    internal const double Near = 140;

    private const double StraightPart = 45;

    /// <summary>Tightest curve on a bridge that somebody draws by hand. The generator is stricter.</summary>
    internal const double TightestByHand = 1.0 / 45;
    internal const double TightestGenerated = 1.0 / 220;

    /// <summary>A lap that never crosses itself turns through one full circle. A figure of eight does not turn at all.</summary>
    public static bool IsFigureOfEight(double totalTurn) => Math.Abs(totalTurn) < Math.PI / 2;

    /// <summary>Finds where the lap crosses itself. Null when it does not, or does so more than once.</summary>
    public static Crossing? Find(double[] x, double[] y, double spacing)
    {
        const int Step = 6;
        int n = x.Length;
        Crossing? found = null;
        for (int i = 0; i < n; i += Step)
        {
            int j = Math.Min(i + Step, n);
            double ax = x[i], ay = y[i], ux = x[j % n] - ax, uy = y[j % n] - ay;
            for (int k = j; k < n; k += Step)
            {
                double dx = x[k] - ax, dy = y[k] - ay;
                if ((dx * dx) + (dy * dy) > 3600)
                {
                    continue; // much further away than one step
                }

                int m = Math.Min(k + Step, n);
                double vx = x[m % n] - x[k], vy = y[m % n] - y[k], cross = (ux * vy) - (uy * vx);
                double t = ((dx * vy) - (dy * vx)) / cross, u = ((dx * uy) - (dy * ux)) / cross;
                if (Math.Abs(cross) < 1e-9 || t < 0 || t >= 1 || u < 0 || u >= 1 || (i == 0 && m == n))
                {
                    continue;
                }

                if (found is not null)
                {
                    return null;
                }

                double angle = Math.Asin(Math.Min(1, Math.Abs(cross) / (Maths.Hypot(ux, uy) * Maths.Hypot(vx, vy))));
                found = new Crossing((i + (t * (j - i))) * spacing, (k + (u * (m - k))) * spacing, angle);
            }
        }

        return found;
    }

    /// <summary>Why a bridge cannot be built here, or null when it can.</summary>
    public string? Problem(double[] curvature, double spacing, double startStraight, double tightest)
    {
        double length = curvature.Length * spacing;
        if (Angle < 50 * Maths.Degree)
        {
            return "Where the track crosses itself, the roads must meet closer to a right angle.";
        }

        if (First < startStraight + Approach + 30 || Second > length - Approach - 30)
        {
            return "The track may not cross itself so close to the start straight.";
        }

        if (Second - First < (2 * Approach) + 20 || length - Second + First < (2 * Approach) + 20)
        {
            return "The loop back to the crossing is too short.";
        }

        foreach (double at in (ReadOnlySpan<double>)[First, Second])
        {
            for (double s = at - StraightPart; s <= at + StraightPart; s += spacing)
            {
                if (Math.Abs(curvature[Maths.Wrap(Maths.Round(s / spacing), curvature.Length)]) > tightest)
                {
                    return "The track must be almost straight where it crosses itself.";
                }
            }
        }

        return null;
    }

    /// <summary>True for two places that are close together only because both are next to the crossing.</summary>
    internal bool Excuses(double a, double b) =>
        (Math.Abs(a - First) < Near && Math.Abs(b - Second) < Near) || (Math.Abs(b - First) < Near && Math.Abs(a - Second) < Near);
}
