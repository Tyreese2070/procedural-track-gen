using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>Road heights that follow the land, within gradient limits and with eased crests and dips.</summary>
internal sealed record RoadProfile(double[] Z, double[] Grade, double Earthworks)
{
    private const double SteepestScrew = 0.18;

    public static RoadProfile Create(Circuit track, Func<double, double, double> land, double hilliness)
    {
        int n = track.Count;
        double ds = track.Spacing;
        var ground = new double[n];
        for (int i = 0; i < n; i++)
        {
            ground[i] = land(track.X[i], track.Y[i]);
        }

        double[] smooth = Maths.WrapBlur(Maths.WrapBlur(ground, 12), 12);
        double steep = Maths.Mix(0.012, 0.15, hilliness), limitSum = 0;
        var limit = new double[n];
        var grade = new double[n];
        for (int i = 0; i < n; i++)
        {
            bool startStraight = i * ds < track.StartStraight + 60 || i * ds > track.Length - 60;
            limit[i] = startStraight ? Math.Min(steep, 0.016) : steep;
            limitSum += limit[i];
            grade[i] = (smooth[(i + 1) % n] - smooth[i]) / ds;
        }

        double limitMean = limitSum / n;
        for (int iteration = 0; iteration < 40; iteration++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                grade[i] = Math.Max(-limit[i], Math.Min(limit[i], grade[i]));
                sum += grade[i];
            }

            double mean = sum / n; // the lap must end at the height it started
            if (Math.Abs(mean) < 1e-7)
            {
                break;
            }

            for (int i = 0; i < n; i++)
            {
                grade[i] -= mean * limit[i] / limitMean;
            }
        }

        grade = Maths.WrapBlur(Maths.WrapBlur(grade, 9), 9);
        var z = new double[n];
        double shift = ground[0];
        for (int i = 1; i < n; i++)
        {
            z[i] = z[i - 1] + (grade[i - 1] * ds);
            shift += ground[i] - z[i];
        }

        shift /= n;
        if (Reshape(track, z, hilliness))
        {
            for (int i = 0; i < n; i++)
            {
                grade[i] = (z[(i + 1) % n] - z[i]) / ds;
            }
        }

        double earth = 0;
        for (int i = 0; i < n; i++)
        {
            z[i] += shift;
            earth += Math.Abs(z[i] - ground[i]);
        }

        return new RoadProfile(z, grade, earth / n);
    }

    /// <summary>Special heights that the land alone would not give: a bridge over the lap itself, and a corkscrew.</summary>
    private static bool Reshape(Circuit track, double[] z, double hilliness)
    {
        int n = track.Count;
        bool changed = false;
        var screw = track.Corners.Where(k => k.Module == CornerModule.Corkscrew).ToList();
        if (screw.Count == 2)
        {
            // Climb to a crest, fall through both corners, then win the height back slowly.
            double crest = (screw[0].Start + screw[0].End) / 2, foot = screw[1].End + 10, most = Maths.Mix(3.5, 7.5, hilliness);

            // The land may fall here already, and together they must not get too steep.
            double At(double s) => z[Maths.Wrap(Maths.Round(s / track.Spacing), n)];
            double steepest = Enumerable.Range(0, 20).Max(k => At(Maths.Mix(crest, foot, k / 20.0)) - At(Maths.Mix(crest, foot, (k + 1) / 20.0))) * 20 / (foot - crest);
            double half = Math.Min(most, Math.Max(0, SteepestScrew - steepest) * (foot - crest) / 3);
            double before = Math.Clamp(crest - track.StartStraight - 40, 100, 360), after = Math.Clamp(track.Length - foot - 80, 100, 460);
            for (int i = 0; i < n; i++)
            {
                double s = i * track.Spacing;
                z[i] += half * (Maths.SmoothStep((s - crest + before) / before) - (2 * Maths.SmoothStep((s - crest) / (foot - crest)))
                    + Maths.SmoothStep((s - foot) / after));
            }

            changed = true;
        }

        return MakeBridge(track, z) || changed;
    }

    /// <summary>Lifts one road over the other where the lap crosses itself. Returns false when it never does.</summary>
    internal static bool MakeBridge(Circuit track, double[] z)
    {
        int n = track.Count;
        if (track.Crossing is not { } c)
        {
            return false;
        }

        // Whichever road is higher already goes over. Each does half the work. On a hillside they may have to come closer instead.
        double At(double s) => z[Maths.Wrap(Maths.Round(s / track.Spacing), n)];
        double apart = At(c.First) - At(c.Second), missing = Math.Clamp(Math.Abs(apart), Crossing.Rise, Crossing.HighestRise) - Math.Abs(apart), sign = apart >= 0 ? 1 : -1;
        Swell(c.First, sign * missing / 2);
        Swell(c.Second, -sign * missing / 2);
        return true;

        void Swell(double middle, double height)
        {
            for (int i = (int)Math.Ceiling((middle - Crossing.Approach) / track.Spacing); i * track.Spacing < middle + Crossing.Approach; i++)
            {
                double away = ((i * track.Spacing) - middle) / Crossing.Approach;
                z[Maths.Wrap(i, n)] += height * (1 + Math.Cos(Math.PI * away)) / 2;
            }
        }
    }
}
