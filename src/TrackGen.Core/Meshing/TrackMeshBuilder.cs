using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Meshing;

/// <summary>Builds the road, grass verges, land and racing line as separate pieces.</summary>
public static class TrackMeshBuilder
{
    internal const double LandCell = 8;
    private const double RoadStep = 2;
    private const double ChunkLength = 400;
    private const int LandChunkCells = 48;
    private const double LandMargin = 550;
    private const double HorizonCell = 64;
    private const double HorizonMargin = 4500;

    // Land under the road sits this much lower, so it can never poke through.
    private const double Tuck = 0.5;
    internal const double VergeWidth = 12;
    internal const double VergeDrop = 0.7;

    public static TrackModel Build(Circuit track, CancellationToken cancel = default)
    {
        var curve = new TrackCurve(track);
        var ground = new GroundModel(track, curve);
        var meshes = new List<MeshData>();
        int chunks = Math.Max(1, Maths.Round(track.Length / ChunkLength));
        var pieces = new MeshData[chunks][];
        Parallel.For(0, chunks, new ParallelOptions { CancellationToken = cancel }, c =>
        {
            double from = track.Length * c / chunks, to = track.Length * (c + 1) / chunks;
            pieces[c] =
            [
                Road(track, curve, from, to, $"ROAD_{c:D2}"),
                Verge(track, curve, ground, from, to, 1, $"VERGE_R_{c:D2}"),
                Verge(track, curve, ground, from, to, -1, $"VERGE_L_{c:D2}"),
                RacingLine(track, curve, from, to, $"LINE_{c:D2}"),
            ];
        });
        meshes.AddRange(pieces.SelectMany(p => p));
        meshes.Add(StartLine(curve, track.StartLine));
        cancel.ThrowIfCancellationRequested();
        AddLand(meshes, track, ground, cancel);
        return new TrackModel(track, curve, ground, meshes);
    }

    /// <summary>How far the land is lowered at a distance from the road edge.</summary>
    internal static double TuckDepth(double fromEdge) => Tuck * (1 - Maths.SmoothStep((fromEdge - 1) / 11));

    private static MeshData Road(Circuit track, TrackCurve curve, double from, double to, string name)
    {
        const int Columns = 8;
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strip = new StripBuilder(rows + 1, Columns + 1);
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            double speed = curve.Read(track.Speed, s), width = p.WidthLeft + p.WidthRight;
            for (int c = 0; c <= Columns; c++)
            {
                double across = width * c / Columns;
                strip.Add(p, across - p.WidthLeft, p.Z, (-p.TangentX * p.Grade, -p.TangentY * p.Grade), across, width - across, speed, p.Grade);
            }
        }

        return strip.Build(MeshKind.Road, name);
    }

    private static MeshData Verge(
        Circuit track, TrackCurve curve, GroundModel ground, double from, double to, int side, string name)
    {
        double[] steps = [0, 0.25, 0.55, 1];
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strip = new StripBuilder(rows + 1, steps.Length);
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            double half = side > 0 ? p.WidthRight : p.WidthLeft, bend = TightestBend(curve, s, side);
            double reach = bend > 0 ? Math.Clamp((0.85 / bend) - half, 0.2, VergeWidth) : VergeWidth; // never fold inside a hairpin
            for (int c = 0; c < steps.Length; c++)
            {
                // Columns always run from the driver's left to right, which keeps the triangles facing up.
                double part = steps[side > 0 ? c : steps.Length - 1 - c], off = part * reach, across = side * (half + off);
                double x = p.X + (p.NormalX * across), y = p.Y + (p.NormalY * across);
                double land = part > 0 ? ground.Height(x, y) : p.Z;

                // Start level with the road and end just below the land, so the two always meet.
                double z = land - (part * part * (TuckDepth(off) + VergeDrop));
                var slope = part > 0 ? Slope(ground, x, y, 4) : (-p.TangentX * p.Grade, -p.TangentY * p.Grade);
                strip.Add(p, across, z, slope, 0, 0, 0, 0);
            }
        }

        return strip.Build(MeshKind.Verge, name);
    }

    /// <summary>Sharpest turn towards one side near a point, measured on the drawn curve itself.</summary>
    private static double TightestBend(TrackCurve curve, double s, int side)
    {
        double most = 0;
        for (double d = -6; d <= 6; d += 1)
        {
            var a = curve.At(s + d - 0.5);
            var b = curve.At(s + d + 0.5);
            most = Math.Max(most, side * ((a.TangentX * b.TangentY) - (a.TangentY * b.TangentX)));
        }

        return most;
    }

    private static MeshData RacingLine(Circuit track, TrackCurve curve, double from, double to, string name)
    {
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strip = new StripBuilder(rows + 1, 2);
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            double offset = curve.Read(track.LineOffset, s), speed = curve.Read(track.Speed, s), push = curve.Read(track.Acceleration, s);
            for (int c = 0; c < 2; c++)
            {
                strip.Add(p, offset + (c == 0 ? -0.3 : 0.3), p.Z + 0.05, (0, 0), c, 1 - c, push, speed);
            }
        }

        return strip.Build(MeshKind.RacingLine, name);
    }

    private static MeshData StartLine(TrackCurve curve, double at)
    {
        var strip = new StripBuilder(2, 2);
        for (int r = 0; r < 2; r++)
        {
            var p = curve.At(at + (r * 0.8));
            strip.Add(p, -p.WidthLeft + 0.3, p.Z + 0.03, (0, 0), 0, 0, 0, 0);
            strip.Add(p, p.WidthRight - 0.3, p.Z + 0.03, (0, 0), 0, 0, 0, 0);
        }

        return strip.Build(MeshKind.StartLine, "START_LINE");
    }

    private static (double X, double Y) Slope(GroundModel ground, double x, double y, double reach) => (
        -(ground.Height(x + reach, y) - ground.Height(x - reach, y)) / (2 * reach),
        -(ground.Height(x, y + reach) - ground.Height(x, y - reach)) / (2 * reach));

    private static void AddLand(List<MeshData> meshes, Circuit track, GroundModel ground, CancellationToken cancel)
    {
        // Both grids line up with multiples of the coarse cell, so their borders meet.
        double Snap(double v, bool up) => (up ? Math.Ceiling(v / HorizonCell) : Math.Floor(v / HorizonCell)) * HorizonCell;
        double x0 = Snap(track.X.Min() - LandMargin, false), x1 = Snap(track.X.Max() + LandMargin, true);
        double y0 = Snap(track.Y.Min() - LandMargin, false), y1 = Snap(track.Y.Max() + LandMargin, true);

        var fine = new HeightField(x0, y0, x1, y1, LandCell);
        fine.Fill((x, y) =>
        {
            double z = ground.Height(x, y, out double distance);
            return distance > 60 ? z : z - TuckDepth(distance - HalfWidth(track));
        }, cancel);
        for (int j = 0; j < fine.CellsY; j += LandChunkCells)
        {
            for (int i = 0; i < fine.CellsX; i += LandChunkCells)
            {
                meshes.Add(fine.Chunk(MeshKind.Land, $"LAND_{i / LandChunkCells:D2}_{j / LandChunkCells:D2}", i, j, LandChunkCells, _ => false));
            }
        }

        var coarse = new HeightField(x0 - Snap(HorizonMargin, true), y0 - Snap(HorizonMargin, true), x1 + Snap(HorizonMargin, true), y1 + Snap(HorizonMargin, true), HorizonCell);

        // One row of coarse cells dips under the detailed land, which hides any cracks along the join.
        bool Within(double x, double y, double inset) => x > x0 + inset && x < x1 - inset && y > y0 + inset && y < y1 - inset;
        coarse.Fill((x, y) => track.NaturalGround(x, y) - (Within(x, y, 1) ? 4 : 0), cancel);
        meshes.Add(coarse.Chunk(MeshKind.Horizon, "HORIZON", 0, 0, int.MaxValue, c =>
            Within(c.X, c.Y, HorizonCell - 1) && Within(c.X + HorizonCell, c.Y + HorizonCell, HorizonCell - 1)));
    }

    private static double HalfWidth(Circuit track) => Math.Max(track.WidthRight.Max(), track.WidthLeft.Max());

    /// <summary>Collects rows of points across the road into a triangle strip.</summary>
    private sealed class StripBuilder(int rows, int columns)
    {
        private readonly float[] _positions = new float[rows * columns * 3];
        private readonly float[] _normals = new float[rows * columns * 3];
        private readonly float[] _edges = new float[rows * columns * 2];
        private readonly float[] _data = new float[rows * columns * 2];
        private int _count;

        public void Add(TrackPoint p, double across, double z, (double X, double Y) slope, double e0, double e1, double d0, double d1)
        {
            int i = _count++;
            _positions[i * 3] = (float)(p.X + (p.NormalX * across));
            _positions[(i * 3) + 1] = (float)(p.Y + (p.NormalY * across));
            _positions[(i * 3) + 2] = (float)z;
            WriteNormal(_normals, i, slope.X, slope.Y);
            (_edges[i * 2], _edges[(i * 2) + 1]) = ((float)e0, (float)e1);
            (_data[i * 2], _data[(i * 2) + 1]) = ((float)d0, (float)d1);
        }

        public MeshData Build(MeshKind kind, string name)
        {
            var indices = new int[(rows - 1) * (columns - 1) * 6];
            int k = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < columns - 1; c++)
                {
                    int a = (r * columns) + c, b = a + columns;
                    foreach (int v in (ReadOnlySpan<int>)[a, b, a + 1, b, b + 1, a + 1])
                    {
                        indices[k++] = v;
                    }
                }
            }

            return new MeshData(kind, name, _positions, _normals, _edges, _data, indices);
        }
    }

    /// <summary>A square grid of land heights that can be cut into meshes.</summary>
    private sealed class HeightField(double x0, double y0, double x1, double y1, double cell)
    {
        // One extra ring of heights gives matching normals along every border.
        private readonly int _stride = Maths.Round((x1 - x0) / cell) + 3;
        private double[] _z = [];

        public int CellsX { get; } = Maths.Round((x1 - x0) / cell);

        public int CellsY { get; } = Maths.Round((y1 - y0) / cell);

        public void Fill(Func<double, double, double> height, CancellationToken cancel)
        {
            _z = new double[_stride * (CellsY + 3)];
            Parallel.For(0, CellsY + 3, new ParallelOptions { CancellationToken = cancel }, j =>
            {
                for (int i = 0; i < _stride; i++)
                {
                    _z[(j * _stride) + i] = height(x0 + ((i - 1) * cell), y0 + ((j - 1) * cell));
                }
            });
        }

        public MeshData Chunk(MeshKind kind, string name, int fromX, int fromY, int cells, Func<(double X, double Y), bool> skip)
        {
            int nx = Math.Min(cells, CellsX - fromX), ny = Math.Min(cells, CellsY - fromY), columns = nx + 1;
            var positions = new float[columns * (ny + 1) * 3];
            var normals = new float[positions.Length];
            var indices = new List<int>(nx * ny * 6);
            for (int j = 0; j <= ny; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    int v = (j * columns) + i, at = ((fromY + j + 1) * _stride) + fromX + i + 1;
                    double x = x0 + ((fromX + i) * cell), y = y0 + ((fromY + j) * cell);
                    (positions[v * 3], positions[(v * 3) + 1], positions[(v * 3) + 2]) = ((float)x, (float)y, (float)_z[at]);
                    WriteNormal(normals, v, (_z[at - 1] - _z[at + 1]) / (2 * cell), (_z[at - _stride] - _z[at + _stride]) / (2 * cell));
                    if (i < nx && j < ny && !skip((x, y)))
                    {
                        indices.AddRange([v, v + 1, v + columns, v + 1, v + columns + 1, v + columns]);
                    }
                }
            }

            return new MeshData(kind, name, positions, normals, [], [], [.. indices]);
        }
    }

    private static void WriteNormal(float[] normals, int i, double sx, double sy)
    {
        double size = Math.Sqrt((sx * sx) + (sy * sy) + 1);
        (normals[i * 3], normals[(i * 3) + 1], normals[(i * 3) + 2]) = ((float)(sx / size), (float)(sy / size), (float)(1 / size));
    }
}
