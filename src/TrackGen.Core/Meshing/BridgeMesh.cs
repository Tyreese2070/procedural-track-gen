using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Meshing;

/// <summary>The concrete under a road that passes over another part of the lap: a deck and two rows of pillars.</summary>
internal static class BridgeMesh
{
    private const double Thick = 1.2;
    private const double Ledge = 1.95; // beyond the road edge, enough to stand a barrier on
    private const double Pillar = 0.55; // half the width

    public static MeshData? Create(Circuit track, TrackCurve curve, GroundModel ground)
    {
        if (track.Bridge is not { } bridge || track.Crossing is not { } crossing)
        {
            return null;
        }

        var positions = new List<float>();
        var normals = new List<float>();
        var indices = new List<int>();

        // The deck: left side, underside and right side, with thin ledges on top that carry the barriers.
        double half = crossing.HalfSpan + 5;
        int rows = (int)Math.Ceiling(half);
        (double Out, double Down)[] outline = [(0.3, 0.04), (Ledge, 0.04), (Ledge, Thick), (-Ledge, Thick), (-Ledge, 0.04), (-0.3, 0.04)];
        Corner[][] rings = [.. Enumerable.Range(0, rows + 1).Select(r =>
        {
            var p = curve.At(bridge.Upper + (((2.0 * r / rows) - 1) * half));
            return outline.Select(o =>
            {
                double across = o.Out > 0 ? p.WidthRight + o.Out : -p.WidthLeft + o.Out;
                return new Corner(p.X + (p.NormalX * across), p.Y + (p.NormalY * across), p.HeightAcross(across) - o.Down);
            }).ToArray();
        })];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c + 1 < outline.Length; c++)
            {
                Quad(rings[r][c], rings[r + 1][c], rings[r][c + 1], rings[r + 1][c + 1]);
            }
        }

        // Pillars stand behind the barriers of the lower road, in line with it.
        var (over, under) = (curve.At(bridge.Upper), curve.At(bridge.Lower));
        double reach = (Math.Min(over.WidthLeft, over.WidthRight) - 1) / Math.Sin(crossing.Angle);
        foreach (int side in (int[])[1, -1])
        {
            double offset = side * (curve.Read((side > 0 ? track.Right : track.Left).Wall, bridge.Lower) + 1.6);
            for (int i = -1; i <= 1; i++)
            {
                double along = i * reach, x = under.X + (under.NormalX * offset) + (under.TangentX * along), y = under.Y + (under.NormalY * offset) + (under.TangentY * along);
                double foot = ground.Height(x, y) - 1.5, ahead = ((x - over.X) * over.TangentX) + ((y - over.Y) * over.TangentY);
                var above = curve.At(bridge.Upper + ahead);
                double top = above.HeightAcross(((x - above.X) * above.NormalX) + ((y - above.Y) * above.NormalY)) - Thick + 0.1;
                Box(x, y, foot, top, under);
            }
        }

        return new MeshData(MeshKind.Bridge, "BRIDGE", [.. positions], [.. normals], [], [], [.. indices]);

        void Box(double x, double y, double foot, double top, TrackPoint p)
        {
            (double A, double B)[] square = [(1, 1), (1, -1), (-1, -1), (-1, 1)];
            Corner At(int k, double z) => new(
                x + (Pillar * ((p.TangentX * square[k].A) + (p.NormalX * square[k].B))), y + (Pillar * ((p.TangentY * square[k].A) + (p.NormalY * square[k].B))), z);
            for (int k = 0; k < 4; k++)
            {
                int next = (k + 1) % 4;
                Quad(At(k, foot), At(next, foot), At(k, top), At(next, top));
            }
        }

        // Each square gets its own points, for hard edges. Both sides are drawn, so only the normal needs to face out.
        void Quad(Corner a, Corner b, Corner c, Corner d)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            double nx = (uy * vz) - (uz * vy), ny = (uz * vx) - (ux * vz), nz = (ux * vy) - (uy * vx), size = Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
            int first = positions.Count / 3;
            foreach (var p in (ReadOnlySpan<Corner>)[a, b, c, d])
            {
                positions.AddRange([(float)p.X, (float)p.Y, (float)p.Z]);
                normals.AddRange([(float)(nx / size), (float)(ny / size), (float)(nz / size)]);
            }

            indices.AddRange([first, first + 1, first + 2, first + 1, first + 3, first + 2]);
        }
    }

    private readonly record struct Corner(double X, double Y, double Z);
}
