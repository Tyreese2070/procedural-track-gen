using System.Text.Json;
using TrackGen.Core.Line;
using TrackGen.Core.Track;

namespace TrackGen.Core.Storage;

/// <summary>Loads a real circuit from survey data into the same form the generator produces.</summary>
public static class SurveyedCircuit
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static Circuit Load(string json)
    {
        var track = LoadWithPlanningCar(json);
        TrackDetailer.AddDetails(track, shapeRoad: false);
        return track;
    }

    internal static Circuit LoadWithPlanningCar(string json)
    {
        var data = JsonSerializer.Deserialize<SurveyData>(json, Options)
            ?? throw new InvalidDataException("The survey file is empty.");
        double[][] source = data.Pts;
        int m = source.Length;
        var distance = new double[m + 1];
        for (int i = 0; i < m; i++)
        {
            double[] a = source[i], b = source[(i + 1) % m];
            distance[i + 1] = distance[i] + Maths.Hypot(b[0] - a[0], b[1] - a[1]);
        }

        double length = distance[m];
        int n = Maths.Round(length / Circuit.SampleSpacing);
        double ds = length / n;
        double[] x = new double[n], y = new double[n], right = new double[n], left = new double[n], height = new double[n];
        for (int i = 0, j = 0; i < n; i++)
        {
            while (distance[j + 1] < i * ds)
            {
                j++;
            }

            double u = ((i * ds) - distance[j]) / (distance[j + 1] - distance[j]);
            double[] a = source[(j - 1 + m) % m], b = source[j % m], c = source[(j + 1) % m], d = source[(j + 2) % m];
            double Spline(int k) => 0.5 * ((2 * b[k]) + ((c[k] - a[k]) * u)
                + (((2 * a[k]) - (5 * b[k]) + (4 * c[k]) - d[k]) * u * u)
                + (((3 * b[k]) - a[k] - (3 * c[k]) + d[k]) * u * u * u));
            (x[i], y[i]) = (Spline(0), Spline(1));
            (right[i], left[i], height[i]) = (Maths.Mix(b[2], c[2], u), Maths.Mix(b[3], c[3], u), Maths.Mix(b[4], c[4], u));
        }

        var curvature = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = (i - 1 + n) % n, b = (i + 1) % n;
            double turn = Math.Atan2(y[b] - y[i], x[b] - x[i]) - Math.Atan2(y[i] - y[a], x[i] - x[a]);
            curvature[i] = Math.Atan2(Math.Sin(turn), Math.Cos(turn)) / ds;
        }

        curvature = Maths.WrapBlur(Maths.WrapBlur(curvature, 2), 2);
        double[] z = Maths.WrapBlur(Maths.WrapBlur(height, 5), 5);
        double low = z.Min();

        var corners = data.Corners.Select((c, i) => FindCorner(c, i + 1, curvature, length / m / 5, ds)).ToList();
        var track = new Circuit(n, ds, length, corners)
        {
            Name = data.Name,
            Seed = data.Name,
            StartLine = data.StartIndex * (length / m),
            GroundFlatDistance = 10,
            GroundBlendDistance = 70,
        };
        x.CopyTo(track.X, 0);
        y.CopyTo(track.Y, 0);
        right.CopyTo(track.WidthRight, 0);
        left.CopyTo(track.WidthLeft, 0);
        curvature.CopyTo(track.Curvature, 0);
        for (int i = 0; i < n; i++)
        {
            track.Z[i] = z[i] - low;
            track.Grade[i] = (z[(i + 1) % n] - z[i]) / ds;
        }

        for (int i = 0; i < n; i++)
        {
            track.VerticalCurvature[i] = (track.Grade[i] - track.Grade[(i - 1 + n) % n]) / ds;
        }

        track.NaturalGround = (px, py) => data.Grid.Height(px, py) - low;
        track.UpdateNormals();
        track.UpdateHeightStats();
        LapSimulator.Run(track);
        return track;
    }

    /// <summary>Grows a corner outwards from its listed apex while the road keeps turning the same way.</summary>
    private static CornerInfo FindCorner(JsonElement[] listed, int number, double[] k, double scale, double ds)
    {
        int n = k.Length;
        int a = Maths.Round(listed[0].GetDouble() * scale / ds), b = Maths.Round(listed[1].GetDouble() * scale / ds);
        string name = listed[2].GetString() ?? "";
        double sign = Math.Sign(k[a]), peak = Math.Max(Math.Abs(k[a]), Math.Abs(k[b]));
        while (k[Maths.Wrap(a - 1, n)] * sign > 0.35 * peak)
        {
            a--;
        }

        while (k[Maths.Wrap(b + 1, n)] * sign > 0.35 * peak)
        {
            b++;
        }

        double angle = 0;
        for (int i = a; i <= b; i++)
        {
            angle += k[Maths.Wrap(i, n)] * ds;
        }

        return new CornerInfo
        {
            Number = number,
            Name = name.Length > 0 ? name : null,
            Start = a * ds,
            End = b * ds,
            Angle = angle,
            Radius = 1 / peak,
        };
    }

    private sealed record SurveyData(string Name, int StartIndex, JsonElement[][] Corners, double[][] Pts, HeightGrid Grid);

    private sealed record HeightGrid(double X0, double Y0, double Step, int Nx, int Ny, double[] Z)
    {
        public double Height(double x, double y)
        {
            double u = Math.Clamp((x - X0) / Step, 0, Nx - 1.001), v = Math.Clamp((y - Y0) / Step, 0, Ny - 1.001);
            int i = (int)u, j = (int)v, at = (j * Nx) + i;
            return Maths.Mix(Maths.Mix(Z[at], Z[at + 1], u - i), Maths.Mix(Z[at + Nx], Z[at + Nx + 1], u - i), v - j);
        }
    }
}
