using TrackGen.Core.Track;

namespace TrackGen.Core.Generation;

/// <summary>Nudges straight lengths and angles, as little as possible, until the lap ends where it began.</summary>
internal static class LoopCloser
{
    public static bool Close(List<LayoutElement> elements)
    {
        int n = elements.Count;

        // One full circle, or none at all for a figure of eight.
        double target = Math.Round(elements.Sum(e => e.Kind == ElementKind.Straight ? 0 : e.Angle) / (2 * Math.PI)) * 2 * Math.PI;
        var endX = new double[n];
        var endY = new double[n];
        var endH = new double[n];
        var j0 = new double[n];
        var j1 = new double[n];
        var weight = new double[n];

        for (int iteration = 0; iteration < 30; iteration++)
        {
            double x = 0, y = 0, h = 0;
            for (int i = 0; i < n; i++)
            {
                var e = elements[i];
                if (e.Kind == ElementKind.Straight || Math.Abs(e.Angle) < 1e-5)
                {
                    x += e.Length * Math.Cos(h);
                    y += e.Length * Math.Sin(h);
                }
                else
                {
                    double radius = e.Kind == ElementKind.Bend ? e.Length / e.Angle : e.Radius * Math.Sign(e.Angle);
                    double next = h + e.Angle;
                    x += radius * (Math.Sin(next) - Math.Sin(h));
                    y += radius * (Math.Cos(h) - Math.Cos(next));
                    h = next;
                }

                (endX[i], endY[i], endH[i]) = (x, y, h);
            }

            double turn = h - target;
            if (Maths.Hypot(x, y) < 0.5 && Math.Abs(turn) < 1e-4)
            {
                return true;
            }

            // Weighted least-change step: solve (J W J') l = error, then change each element by -W J' l.
            double a00 = 1e-6, a01 = 0, a02 = 0, a11 = 1e-6, a12 = 0, a22 = 1e-9;
            for (int i = 0; i < n; i++)
            {
                var e = elements[i];
                double c = Math.Cos(endH[i]), s = Math.Sin(endH[i]);
                double j2 = 1;
                switch (e.Kind)
                {
                    case ElementKind.Straight:
                        (j0[i], j1[i], j2) = (c, s, 0);
                        weight[i] = Square(0.3 * e.Length);
                        break;
                    case ElementKind.Bend:
                        j0[i] = -(y - endY[i]) - (s * e.Length / 2);
                        j1[i] = x - endX[i] + (c * e.Length / 2);
                        weight[i] = Square(3 * Maths.Degree);
                        break;
                    default:
                        double radius = e.Radius * Math.Sign(e.Angle);
                        j0[i] = (radius * c) - (y - endY[i]);
                        j1[i] = (radius * s) + (x - endX[i]);
                        weight[i] = Square(0.2 * Math.Abs(e.OriginalAngle));
                        break;
                }

                double w = weight[i];
                a00 += w * j0[i] * j0[i];
                a01 += w * j0[i] * j1[i];
                a02 += w * j0[i] * j2;
                a11 += w * j1[i] * j1[i];
                a12 += w * j1[i] * j2;
                a22 += w * j2 * j2;
            }

            double det = Det(a00, a01, a02, a01, a11, a12, a02, a12, a22);
            if (!double.IsFinite(det) || Math.Abs(det) < 1e-12)
            {
                return false;
            }

            double l0 = Det(x, a01, a02, y, a11, a12, turn, a12, a22) / det;
            double l1 = Det(a00, x, a02, a01, y, a12, a02, turn, a22) / det;
            double l2 = Det(a00, a01, x, a01, a11, y, a02, a12, turn) / det;

            for (int i = 0; i < n; i++)
            {
                var e = elements[i];
                double j2 = e.Kind == ElementKind.Straight ? 0 : 1;
                double d = -weight[i] * ((j0[i] * l0) + (j1[i] * l1) + (j2 * l2));
                if (e.Kind == ElementKind.Straight)
                {
                    e.Length = Math.Min(e.MaxLength, Math.Max(e.MinLength, e.Length + d));
                }
                else if (e.Kind == ElementKind.Bend)
                {
                    double most = Math.Min(13 * Maths.Degree, e.Length / 480);
                    e.Angle = Math.Min(most, Math.Max(-most, e.Angle + d));
                }
                else
                {
                    double sign = Math.Sign(e.OriginalAngle), size = Math.Abs(e.OriginalAngle);
                    double most = Math.Min(size * 1.35, 178 * Maths.Degree);
                    e.Angle = sign * Math.Min(most, Math.Max(size * 0.65, sign * (e.Angle + d)));
                }
            }
        }

        return false;
    }

    private static double Square(double v) => v * v;

    private static double Det(double a, double b, double c, double d, double e, double f, double g, double h, double i) =>
        (a * ((e * i) - (f * h))) - (b * ((d * i) - (f * g))) + (c * ((d * h) - (e * g)));
}
