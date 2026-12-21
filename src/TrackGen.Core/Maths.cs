namespace TrackGen.Core;

internal static class Maths
{
    public const double Degree = Math.PI / 180;
    public const double Gravity = 9.81;

    public static double Mix(double a, double b, double f) => a + ((b - a) * f);

    public static double Hypot(double x, double y) => Math.Sqrt((x * x) + (y * y));

    /// <summary>Rounds halves up, like JavaScript, so results match the browser concept.</summary>
    public static int Round(double v) => (int)Math.Floor(v + 0.5);

    public static int Wrap(int i, int n) => ((i % n) + n) % n;

    public static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    /// <summary>Moving average around a closed lap. Keeps the overall mean.</summary>
    public static double[] WrapBlur(double[] a, int half)
    {
        int n = a.Length;
        var result = new double[n];
        double sum = 0;
        for (int d = -half; d <= half; d++)
        {
            sum += a[(d + n) % n];
        }

        for (int i = 0; i < n; i++)
        {
            result[i] = sum / ((2 * half) + 1);
            sum += a[(i + half + 1) % n] - a[(i - half + n) % n];
        }

        return result;
    }
}
