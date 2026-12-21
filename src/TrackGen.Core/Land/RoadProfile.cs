using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>Road heights that follow the land, within gradient limits and with eased crests and dips.</summary>
internal sealed record RoadProfile(double[] Z, double[] Grade, double Earthworks)
{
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
        double earth = 0;
        for (int i = 0; i < n; i++)
        {
            z[i] += shift;
            earth += Math.Abs(z[i] - ground[i]);
        }

        return new RoadProfile(z, grade, earth / n);
    }
}
