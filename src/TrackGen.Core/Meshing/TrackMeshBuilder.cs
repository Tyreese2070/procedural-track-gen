using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Meshing;

/// <summary>Builds every part of the circuit as separate, named pieces.</summary>
public static partial class TrackMeshBuilder
{
    internal const double LandCell = 8;
    private const double RoadStep = 2;
    private const double ChunkLength = 400;
    private const int LandChunkCells = 48;
    private const double LandMargin = 550;
    private const double HorizonCell = 64;
    private const double HorizonMargin = 4500;

    public static TrackModel Build(Circuit track, CancellationToken cancel = default)
    {
        var curve = new TrackCurve(track);
        var ground = new GroundModel(track, curve);
        var beside = new CrossSection(track, curve, ground);
        var scenery = Task.Run(
            () =>
            {
                var built = Scenery.Trackside.Create(track, curve, ground, beside, cancel);
                return (Built: built, Plants: Scenery.Planting.Create(track, curve, ground, beside, built, cancel));
            },
            cancel);
        var meshes = new List<MeshData>();
        int chunks = Math.Max(1, Maths.Round(track.Length / ChunkLength));
        var pieces = new MeshData[chunks][];
        Parallel.For(0, chunks, new ParallelOptions { CancellationToken = cancel }, c =>
        {
            double from = track.Length * c / chunks, to = track.Length * (c + 1) / chunks;
            pieces[c] =
            [
                Road(track, curve, from, to, $"ROAD_{c:D2}"),
                .. Beside(track, curve, beside, from, to, 1, $"R_{c:D2}"),
                .. Beside(track, curve, beside, from, to, -1, $"L_{c:D2}"),
                RacingLine(track, curve, from, to, $"LINE_{c:D2}"),
            ];
        });
        meshes.AddRange(pieces.SelectMany(p => p));
        meshes.Add(Paint(track, curve, beside));
        AddPitWall(meshes, track, curve, beside);
        if (BridgeMesh.Create(track, curve, ground) is { } bridge)
        {
            meshes.Add(bridge);
        }

        cancel.ThrowIfCancellationRequested();
        AddLand(meshes, track, ground, beside, cancel);
        var (trackside, planting) = scenery.GetAwaiter().GetResult();
        if (trackside.Garages is { } garages)
        {
            string walls = garages.Side > 0 ? "WALL_R" : "WALL_L";
            meshes = [.. meshes.Select(m => m.Name.StartsWith(walls, StringComparison.Ordinal) ? Without(m, garages.From, garages.To) : m).Where(m => m.Indices.Length > 0)];
        }

        meshes.AddRange(trackside.Meshes);
        if (ground.Around.SeaLevel is { } sea)
        {
            var corners = ground.Around.Water();
            float[] at = [.. corners.SelectMany(c => (float[])[(float)c.X, (float)c.Y, (float)sea])], up = [.. corners.SelectMany(_ => (float[])[0, 0, 1])];
            meshes.Add(new MeshData(MeshKind.Sea, "SEA", at, up, [], [], [0, 1, 2, 1, 3, 2]));
        }

        return new TrackModel(track, curve, ground, beside, meshes, planting, trackside);
    }

    /// <summary>Cuts a stretch of the lap out of a wall.</summary>
    private static MeshData Without(MeshData wall, double from, double to)
    {
        bool Inside(int vertex) => wall.Edges[vertex * 2] >= from && wall.Edges[vertex * 2] <= to;
        return wall with { Indices = [.. wall.Indices.Chunk(3).Where(t => !t.All(Inside)).SelectMany(t => t)] };
    }

    private static MeshData Road(Circuit track, TrackCurve curve, double from, double to, string name)
    {
        const int Columns = 8;
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strip = new StripBuilder(rows + 1, Columns + 1);
        var wear = new List<float>((rows + 1) * (Columns + 1) * 4);
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            var (work, braking) = TyreWork(track, curve, s);
            double speed = curve.Read(track.Speed, s), width = p.WidthLeft + p.WidthRight;
            for (int c = 0; c <= Columns; c++)
            {
                double across = width * c / Columns;
                strip.Add(p, across - p.WidthLeft, p.HeightAcross(across - p.WidthLeft), RoadSlope(p), across, width - across, speed, p.Grade);
                wear.AddRange([(float)(p.WidthLeft + curve.Read(track.LineOffset, s)), work, braking, (float)s]);
            }
        }

        return strip.Build(MeshKind.Road, name) with { Wear = [.. wear] };
    }

    /// <summary>How hard tyres work and cars brake around here, from 0 to 1. Averaged, because rubber builds up gradually.</summary>
    private static (float Work, float Braking) TyreWork(Circuit track, TrackCurve curve, double s)
    {
        const double Hard = 38;
        const int Reach = 4;
        double work = 0, braking = 0;
        for (int i = -Reach; i <= Reach; i++)
        {
            double at = s + (i * 8), speed = curve.Read(track.Speed, at), push = curve.Read(track.Acceleration, at);
            work += Math.Min(1, Maths.Hypot(speed * speed * curve.Read(track.LineCurvature, at), push) / Hard);
            braking += Math.Clamp(-push / Hard, 0, 1);
        }

        return ((float)(work / ((2 * Reach) + 1)), (float)(braking / ((2 * Reach) + 1)));
    }

    private static (double X, double Y) RoadSlope(in TrackPoint p) =>
        ((-p.TangentX * p.Grade) + (p.NormalX * p.Bank), (-p.TangentY * p.Grade) + (p.NormalY * p.Bank));

    private static MeshData RacingLine(Circuit track, TrackCurve curve, double from, double to, string name)
    {
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strip = new StripBuilder(rows + 1, 2);
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            double middle = curve.Read(track.LineOffset, s), speed = curve.Read(track.Speed, s), push = curve.Read(track.Acceleration, s);
            for (int c = 0; c < 2; c++)
            {
                double offset = middle + (c == 0 ? -0.3 : 0.3);
                strip.Add(p, offset, p.HeightAcross(offset) + 0.05, (0, 0), c, 1 - c, push, speed);
            }
        }

        return strip.Build(MeshKind.RacingLine, name);
    }

    private static void AddLand(List<MeshData> meshes, Circuit track, GroundModel ground, CrossSection beside, CancellationToken cancel)
    {
        // Both grids line up with multiples of the coarse cell, so their borders meet.
        double Snap(double v, bool up) => (up ? Math.Ceiling(v / HorizonCell) : Math.Floor(v / HorizonCell)) * HorizonCell;
        double x0 = Snap(track.X.Min() - LandMargin, false), x1 = Snap(track.X.Max() + LandMargin, true);
        double y0 = Snap(track.Y.Min() - LandMargin, false), y1 = Snap(track.Y.Max() + LandMargin, true);

        var fine = new HeightField(x0, y0, x1, y1, LandCell);
        fine.Fill((x, y) =>
        {
            double z = ground.Height(x, y, out double distance, out int nearest, out int side);
            return nearest < 0 ? z : z - beside.TuckAt(nearest, side * distance);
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
        coarse.Fill((x, y) => ground.Around.Height(x, y) - (Within(x, y, 1) ? 4 : 0), cancel);
        meshes.Add(coarse.Chunk(MeshKind.Horizon, "HORIZON", 0, 0, int.MaxValue, c =>
            Within(c.X, c.Y, HorizonCell - 1) && Within(c.X + HorizonCell, c.Y + HorizonCell, HorizonCell - 1)));
    }

    /// <summary>Collects rows of points across the road into a triangle strip.</summary>
    private sealed class StripBuilder(int rows, int columns)
    {
        private readonly float[] _positions = new float[rows * columns * 3];
        private readonly float[] _normals = new float[rows * columns * 3];
        private readonly float[] _edges = new float[rows * columns * 2];
        private readonly float[] _data = new float[rows * columns * 2];
        private readonly bool[] _solid = new bool[rows];
        private int _count;

        /// <summary>Marks the row being added as having some width. Stretches with none are left out.</summary>
        public void RowIsSolid() => _solid[_count / columns] = true;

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

        /// <param name="kind">What the piece is.</param>
        /// <param name="name">Its stable name.</param>
        /// <param name="onlySolid">Leave out stretches where neither row was marked as solid.</param>
        public MeshData Build(MeshKind kind, string name, bool onlySolid = false)
        {
            var indices = new List<int>((rows - 1) * (columns - 1) * 6);
            for (int r = 0; r < rows - 1; r++)
            {
                if (onlySolid && !_solid[r] && !_solid[r + 1])
                {
                    continue;
                }

                for (int c = 0; c < columns - 1; c++)
                {
                    int a = (r * columns) + c, b = a + columns;
                    indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
                }
            }

            return new MeshData(kind, name, _positions, _normals, _edges, _data, [.. indices]);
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
