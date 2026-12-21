using TrackGen.Core.Track;

namespace TrackGen.Core.Line;

/// <summary>Finds the path between the track edges with the least curvature.</summary>
internal static class RacingLine
{
    private const double CarMargin = 1.1;
    private static readonly int[] Widths = [60, 36, 20, 12, 7, 4];
    private static readonly double[][] Shapes = [.. Widths.Select(BumpShape)];

    public static void Solve(Circuit track, int passes)
    {
        int n = track.Count;
        double[] offset = track.LineOffset, x = track.LineX, y = track.LineY;
        for (int i = 0; i < n; i++)
        {
            (offset[i], x[i], y[i]) = (0, track.X[i], track.Y[i]);
        }

        Refine(track, passes);

        var curvature = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = i == 0 ? n - 1 : i - 1, b = i == n - 1 ? 0 : i + 1;
            double ux = x[i] - x[a], uy = y[i] - y[a], vx = x[b] - x[i], vy = y[b] - y[i];
            double lu = Maths.Hypot(ux, uy), lv = Maths.Hypot(vx, vy);
            track.LineStep[i] = lv;
            curvature[i] = 2 * ((ux * vy) - (uy * vx)) / (lu * lv * Maths.Hypot(ux + vx, uy + vy));
        }

        Maths.WrapBlur(Maths.WrapBlur(curvature, 1), 1).CopyTo(track.LineCurvature, 0);
    }

    private static double[] BumpShape(int w) =>
        [.. Enumerable.Range(0, (2 * w) + 1).Select(d => 0.5 + (0.5 * Math.Cos(Math.PI * (d - w) / (w + 1))))];

    /// <summary>
    /// Pushes smooth bumps of many widths into the line and keeps those that lower its
    /// total curvature (the sum of curvature squared over distance).
    /// </summary>
    private static void Refine(Circuit track, int passes)
    {
        int n = track.Count;
        double[] offset = track.LineOffset, x = track.LineX, y = track.LineY;
        var saved = new double[(2 * Widths[0]) + 1];

        double Energy(int from, int to)
        {
            double e = 0;
            for (int j = from; j <= to; j++)
            {
                int i = (j + n) % n, a = i == 0 ? n - 1 : i - 1, b = i + 1 < n ? i + 1 : 0;
                double ux = x[i] - x[a], uy = y[i] - y[a], vx = x[b] - x[i], vy = y[b] - y[i];
                double cross = (ux * vy) - (uy * vx), sx = ux + vx, sy = uy + vy;
                double lu = (ux * ux) + (uy * uy), lv = (vx * vx) + (vy * vy), q = (sx * sx) + (sy * sy);
                e += 4 * cross * cross / (lu * lv * q) * Math.Sqrt(q);
            }

            return e;
        }

        void Put(int i, double v)
        {
            offset[i] = v;
            x[i] = track.X[i] + (track.NormalX[i] * v);
            y[i] = track.Y[i] + (track.NormalY[i] * v);
        }

        for (int pass = 0; pass < passes; pass++)
        {
            for (int k = 0; k < Widths.Length; k++)
            {
                int w = Widths[k];
                double[] shape = Shapes[k];
                double amplitude = 2.5 * Math.Pow(0.72, pass) * Math.Min(1, w / 20.0);
                for (int c = 0; c < n; c += Math.Max(1, w >> 1))
                {
                    int from = c - w - 1, to = c + w + 1;
                    double before = Energy(from, to);
                    for (int side = 1; side >= -1; side -= 2)
                    {
                        for (int d = 0; d <= 2 * w; d++)
                        {
                            int i = (c - w + d + n) % n;
                            saved[d] = offset[i];
                            double lo = -(track.WidthLeft[i] - CarMargin), hi = track.WidthRight[i] - CarMargin;
                            Put(i, Math.Max(lo, Math.Min(hi, offset[i] + (side * amplitude * shape[d]))));
                        }

                        if (Energy(from, to) < before)
                        {
                            break;
                        }

                        for (int d = 0; d <= 2 * w; d++)
                        {
                            Put((c - w + d + n) % n, saved[d]);
                        }
                    }
                }
            }
        }
    }
}
