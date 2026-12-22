using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Line;

/// <summary>
/// Estimates a lap along the racing line. The generator compares layouts with a simple planning car, which must stay
/// as it is or every seed would give a different track. Finished tracks are then timed with the car you drive.
/// </summary>
internal static class LapSimulator
{
    private const double Grip = 1.8;
    private const double Downforce = 0.0034;
    private const double Drag = 0.0012;
    private const double Power = 940;
    private const double MaxSpeed = 92;

    // Nobody uses every last bit of grip all the way round.
    private const double RealPace = 0.96;

    public static void Run(Circuit track, int linePasses = 12)
    {
        RacingLine.Solve(track, linePasses);
        Drive(track, planning: true);
    }

    /// <summary>Times the finished track with the real car. Needs the racing line to be there already.</summary>
    public static void RunRealCar(Circuit track) => Drive(track, planning: false);

    private static void Drive(Circuit track, bool planning)
    {
        int n = track.Count;
        double[] step = track.LineStep, grade = track.Grade, vertical = track.VerticalCurvature, speed = track.Speed;

        // Compressions add grip, crests take it away.
        double GripAt(double v, int i) => !planning
            ? (CarData.Cornering(v, vertical[i]) * RealPace) + (Maths.Gravity * track.Bank[i] * Math.Sign(track.LineCurvature[i]))
            : Grip * Math.Max(0.35 * Maths.Gravity, Maths.Gravity + ((Downforce + vertical[i]) * v * v));

        // The share of grip left for braking or accelerating while cornering.
        double Spare(double v, int i)
        {
            double used = v * v * Math.Abs(track.LineCurvature[i]) / GripAt(v, i);
            return Math.Sqrt(Math.Max(0, 1 - (used * used)));
        }

        for (int i = 0; i < n; i++)
        {
            if (!planning)
            {
                speed[i] = FastestThrough(Math.Abs(track.LineCurvature[i]), v => GripAt(v, i));
                continue;
            }

            double d = Math.Abs(track.LineCurvature[i]) - (Grip * (Downforce + vertical[i]));
            speed[i] = d <= 0 ? MaxSpeed : Math.Min(MaxSpeed, Math.Sqrt(Grip * Maths.Gravity / d));
        }

        for (int i = 0; i < 2 * n; i++)
        {
            int a = i % n, b = (i + 1) % n;
            double v = speed[a];
            double push = (Math.Min(12, Power / Math.Max(v, 10)) * Spare(v, a)) - (Drag * v * v) - (Maths.Gravity * grade[a]);
            speed[b] = Math.Min(speed[b], Math.Sqrt(Math.Max(25, (v * v) + (2 * push * step[a]))));
        }

        for (int i = 2 * n; i > 0; i--)
        {
            int a = i % n, b = (i - 1 + n) % n;
            double v = speed[a];
            double slow = (GripAt(v, a) * 0.85 * Spare(v, a)) + (Drag * v * v) + (Maths.Gravity * grade[b]);
            speed[b] = Math.Min(speed[b], Math.Sqrt((v * v) + (2 * Math.Max(1, slow) * step[b])));
        }

        double time = 0;
        for (int i = 0; i < n; i++)
        {
            double v = speed[i], next = speed[(i + 1) % n];
            time += 2 * step[i] / (v + next);
            track.Acceleration[i] = ((next * next) - (v * v)) / (2 * step[i]);
        }

        track.LapTime = time;
        track.TopSpeed = speed.Max();
        MeasureCorners(track);
        MeasureStraights(track);
    }

    private static double FastestThrough(double curvature, Func<double, double> grip)
    {
        double low = 5, high = MaxSpeed;
        if (grip(high) >= high * high * curvature)
        {
            return high;
        }

        for (int i = 0; i < 24; i++)
        {
            double v = (low + high) / 2;
            (low, high) = grip(v) >= v * v * curvature ? (v, high) : (low, v);
        }

        return low;
    }

    private static void MeasureCorners(Circuit track)
    {
        int n = track.Count, previousApex = int.MinValue;
        foreach (var c in track.Corners)
        {
            int from = (int)Math.Floor(c.Start / track.Spacing), to = (int)Math.Ceiling(c.End / track.Spacing);
            (c.MinSpeed, c.ApproachSpeed) = (double.PositiveInfinity, 0);
            for (int i = from; i <= to; i++)
            {
                double v = track.Speed[Maths.Wrap(i, n)];
                if (v < c.MinSpeed)
                {
                    (c.MinSpeed, c.ApexIndex) = (v, Maths.Wrap(i, n));
                }
            }

            // Look back for the approach speed, but not past the previous corner.
            for (int i = Math.Max(previousApex, from - Maths.Round(180 / track.Spacing)); i <= from; i++)
            {
                c.ApproachSpeed = Math.Max(c.ApproachSpeed, track.Speed[Maths.Wrap(i, n)]);
            }

            previousApex = c.ApexIndex;
            c.OvertakingSpot = (c.ApproachSpeed - c.MinSpeed) * 3.6 > 110 && c.ApproachSpeed * 3.6 > 260;
        }

        track.OvertakingSpots = track.Corners.Count(c => c.OvertakingSpot);
    }

    /// <summary>The longest straight counts gentle flat-out bends as part of it.</summary>
    private static void MeasureStraights(Circuit track)
    {
        double run = 0, longest = 0;
        for (int i = 0; i < 2 * track.Count; i++)
        {
            run = Math.Abs(track.Curvature[i % track.Count]) < 1.0 / 400 ? run + track.Spacing : 0;
            longest = Math.Max(longest, Math.Min(run, track.Length));
        }

        track.LongestStraight = longest;
    }
}
