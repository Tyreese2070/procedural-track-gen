using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Meshing;

/// <summary>Kerbs, runoff, verges, barriers, pit lane and paint.</summary>
public static partial class TrackMeshBuilder
{
    private const double WallHeight = 1;
    private const double WallThickness = 0.35;
    private const double GridStep = 8;
    private const int GridSlots = 20;

    /// <summary>
    /// One side of the road. From the edge outwards: kerb, grass, runoff or pit lane, and grass out to the open land.
    /// Neighbouring pieces share their borders exactly, so there are no cracks.
    /// </summary>
    private static List<MeshData> Beside(
        Circuit track, TrackCurve curve, CrossSection beside, double from, double to, int side, string name)
    {
        (string Name, MeshKind Kind, double[] Steps)[] parts =
        [
            ("KERB", MeshKind.Kerb, [0, 0.35, 0.7, 1]),
            ("GRASS", MeshKind.Verge, [0, 0.5, 1]),
            ("RUNOFF", MeshKind.Runoff, [0, 0.1, 0.3, 0.5, 0.75, 1]),
            ("VERGE", MeshKind.Verge, [0, 0.25, 0.55, 1]),
        ];
        int rows = Math.Max(1, (int)Math.Ceiling((to - from) / RoadStep));
        var strips = parts.Select(p => new StripBuilder(rows + 1, p.Steps.Length)).ToArray();
        var walls = new WallBuilder(rows + 1, side);
        Span<double> borders = stackalloc double[parts.Length + 1], levels = stackalloc double[8];
        for (int r = 0; r <= rows; r++)
        {
            double s = from + ((to - from) * r / rows);
            var p = curve.At(s);
            double half = side > 0 ? p.WidthRight : p.WidthLeft, reach = beside.Reach(s, side);
            var (kerb, start, end, tarmac) = beside.Zones(s, side);
            double kind = tarmac ? 1 : 0;
            if (track.Pit is { } pit && pit.Side == side && pit.At(s) is { } lane)
            {
                (start, end, kind) = (Math.Max(0, lane - PitLane.HalfWidth - half), Math.Max(0, lane + PitLane.HalfWidth - half), 2);
                kerb = Math.Min(kerb, start);
            }

            (start, end) = end > start ? (start, end) : (kerb, kerb); // without runoff, the outer verge starts right at the kerb
            (borders[0], borders[1], borders[2], borders[3], borders[4]) =
                (0, Math.Min(kerb, reach), Math.Min(Math.Max(start, kerb), reach), Math.Min(Math.Max(end, kerb), reach), reach);
            for (int part = 0; part < parts.Length; part++)
            {
                double a = borders[part], b = borders[part + 1];
                double[] steps = parts[part].Steps;
                if (b - a > 0.02)
                {
                    strips[part].RowIsSolid();
                }

                var heights = levels[..steps.Length];
                for (int c = 0; c < steps.Length; c++)
                {
                    heights[c] = beside.DrawnHeight(p, s, side, Maths.Mix(a, b, steps[c]), reach);
                }

                for (int c = 0; c < steps.Length; c++)
                {
                    // Columns always run from the driver's left to right, which keeps the triangles facing up.
                    int k = side > 0 ? c : steps.Length - 1 - c, inner = Math.Max(0, k - 1), outer = Math.Min(steps.Length - 1, k + 1);
                    double past = Maths.Mix(a, b, steps[k]), z = heights[k], across = (steps[outer] - steps[inner]) * (b - a);
                    double lean = past < 0.01 || across < 0.05 ? p.Bank : Math.Clamp((heights[inner] - heights[outer]) / across * side, -0.6, 0.6);
                    var slope = ((-p.TangentX * p.Grade) + (p.NormalX * lean), (-p.TangentY * p.Grade) + (p.NormalY * lean));
                    var (e0, e1) = parts[part].Kind == MeshKind.Kerb ? (s, past) : (past - a, b - past);
                    strips[part].Add(p, side * (half + past), z, slope, e0, e1, kind, past);
                }
            }

            double wall = curve.Read((side > 0 ? track.Right : track.Left).Wall, s);
            double foot = wall < TrackSide.NoWall ? beside.HeightBeyond(p, s, side, wall - half) : 0;
            double bend = curve.TightestBend(s, side), space = bend > 0 ? (0.95 / bend) - wall : WallThickness;
            walls.Add(p, wall, foot, s, end - start > 3 && kind < 2 ? 1 : 0, Math.Clamp(space, 0, WallThickness));
        }

        var result = new List<MeshData>();
        for (int part = 0; part < parts.Length; part++)
        {
            result.Add(strips[part].Build(parts[part].Kind, $"{parts[part].Name}_{name}", onlySolid: true));
        }

        result.Add(walls.Build($"WALL_{name}"));
        return [.. result.Where(m => m.Indices.Length > 0)];
    }

    /// <summary>Start line, grid slots and pit speed limit lines, as one piece.</summary>
    private static MeshData Paint(Circuit track, TrackCurve curve, CrossSection beside)
    {
        var pieces = new List<MeshData>();
        void Bar(double from, double to, double left, double right, Func<TrackPoint, double, double, double> height)
        {
            var strip = new StripBuilder(2, 2);
            foreach (double s in (ReadOnlySpan<double>)[from, to])
            {
                var p = curve.At(s);
                strip.Add(p, left, height(p, s, left) + 0.03, (0, 0), 0, 0, 0, 0);
                strip.Add(p, right, height(p, s, right) + 0.03, (0, 0), 0, 0, 0, 0);
            }

            pieces.Add(strip.Build(MeshKind.Paint, "PAINT"));
        }

        static double OnRoad(TrackPoint p, double s, double across) => p.HeightAcross(across);
        var line = curve.At(track.StartLine);
        Bar(track.StartLine, track.StartLine + 0.8, -line.WidthLeft + 0.3, line.WidthRight - 0.3, OnRoad);
        for (int i = 0; i < GridSlots; i++)
        {
            double front = track.StartLine - GridStep - (i * GridStep) + 3, middle = (i % 2 == 0 ? 1 : -1) * 3.2;
            Bar(front - 0.15, front, middle - 1.3, middle + 1.3, OnRoad);
            Bar(front - 1.6, front, middle - 1.3, middle - 1.15, OnRoad);
            Bar(front - 1.6, front, middle + 1.15, middle + 1.3, OnRoad);
        }

        if (track.Pit is { } pit)
        {
            foreach (double at in (ReadOnlySpan<double>)[pit.Start + PitLane.Ramp, pit.End - PitLane.Ramp])
            {
                double lane = pit.At(at)!.Value, a = pit.Side * lane;
                Bar(at, at + 0.4, a - PitLane.HalfWidth, a + PitLane.HalfWidth, (p, s, across) =>
                    beside.HeightBeyond(p, s, pit.Side, Math.Abs(across) - (pit.Side > 0 ? p.WidthRight : p.WidthLeft)));
            }
        }

        return Join(MeshKind.Paint, "PAINT", pieces);
    }

    /// <summary>The wall between pit lane and track, and one long, simple garage building.</summary>
    private static void AddPitBuildings(List<MeshData> meshes, Circuit track, TrackCurve curve, CrossSection beside)
    {
        if (track.Pit is not { } pit)
        {
            return;
        }

        double from = pit.Start + PitLane.Ramp, to = pit.End - PitLane.Ramp;
        int rows = (int)Math.Ceiling((to - from) / 4) + 1;
        double Half(in TrackPoint p) => pit.Side > 0 ? p.WidthRight : p.WidthLeft;
        var wall = new WallBuilder(rows, pit.Side);
        for (int r = 0; r < rows; r++)
        {
            double s = Maths.Mix(from, to, r / (rows - 1.0)), at = pit.Offset - PitLane.WallGap;
            var p = curve.At(s);
            wall.Add(p, at, beside.HeightBeyond(p, s, pit.Side, at - Half(p)), s, 2);
        }

        meshes.Add(wall.Build("WALL_PIT"));

        // As deep as fits without coming near another part of the lap.
        double[] barrier = pit.Side > 0 ? track.Right.Wall : track.Left.Wall;
        double begin = from + 10, finish = to - 10;
        double Front(double s) => curve.Read(barrier, s) + WallThickness;
        double depth = new[] { 11.0, 7, 4 }.FirstOrDefault(d => Enumerable.Range(0, 41).All(k =>
        {
            double s = Maths.Mix(begin, finish, k / 40.0), across = pit.Side * (Front(s) + d);
            var p = curve.At(s);
            double x = p.X + (p.NormalX * across), y = p.Y + (p.NormalY * across), clear = Front(s) + d - 1;
            return Enumerable.Range(0, track.Count).All(i => Maths.Hypot(track.X[i] - x, track.Y[i] - y) > Math.Min(clear, 22));
        }));
        if (depth == 0)
        {
            return;
        }

        rows = (int)Math.Ceiling((finish - begin) / 6) + 1;
        var building = new WallBuilder(rows, pit.Side, height: 5.5, thickness: depth, closed: true);
        for (int r = 0; r < rows; r++)
        {
            double s = Maths.Mix(begin, finish, r / (rows - 1.0));
            var p = curve.At(s);
            building.Add(p, Front(s), beside.HeightBeyond(p, s, pit.Side, Front(s) - Half(p)), s, 0);
        }

        meshes.Add(building.Build("GARAGES", MeshKind.Garage));
    }

    private static MeshData Join(MeshKind kind, string name, IReadOnlyList<MeshData> pieces)
    {
        var indices = new List<int>();
        int start = 0;
        foreach (var piece in pieces)
        {
            indices.AddRange(piece.Indices.Select(i => i + start));
            start += piece.VertexCount;
        }

        return new MeshData(
            kind, name, [.. pieces.SelectMany(p => p.Positions)], [.. pieces.SelectMany(p => p.Normals)],
            [.. pieces.SelectMany(p => p.Edges)], [.. pieces.SelectMany(p => p.Data)], [.. indices]);
    }

    /// <summary>A wall along the lap with a front, a flat top and a back.</summary>
    /// <param name="rows">Points along the wall.</param>
    /// <param name="side">1 when it stands on the driver's right, -1 on the left.</param>
    /// <param name="height">Metres above its foot.</param>
    /// <param name="thickness">Metres from front to back.</param>
    /// <param name="closed">Also cover the two ends, for a building.</param>
    private sealed class WallBuilder(int rows, int side, double height = WallHeight, double thickness = WallThickness, bool closed = false)
    {
        private readonly List<float> _positions = [];
        private readonly List<float> _normals = [];
        private readonly List<float> _edges = [];
        private readonly List<float> _data = [];
        private readonly bool[] _stands = new bool[rows];
        private int _row;

        public void Add(in TrackPoint p, double offset, double foot, double along, double kind, double? thinner = null)
        {
            double back = thinner ?? thickness;
            _stands[_row++] = offset < TrackSide.NoWall;
            offset = Math.Min(offset, TrackSide.NoWall);

            // Front, top and back each get their own corners, because they face different ways.
            (double Across, double Up, double Out, double Rise)[] corners =
            [
                (0, -0.6, -1, 0), (0, height, -1, 0),
                (0, height, 0, 1), (back, height, 0, 1),
                (back, height, 1, 0), (back, -0.6, 1, 0),
            ];
            foreach (var (across, up, facing, rise) in side > 0 ? corners : corners.Reverse())
            {
                double at = side * (offset + across), face = side * facing;
                _positions.AddRange([(float)(p.X + (p.NormalX * at)), (float)(p.Y + (p.NormalY * at)), (float)(foot + up)]);
                _normals.AddRange([(float)(p.NormalX * face), (float)(p.NormalY * face), (float)rise]);
                _edges.AddRange([(float)along, (float)(rise > 0 ? height + across : up)]);
                _data.AddRange([(float)kind, (float)rise]);
            }
        }

        public MeshData Build(string name, MeshKind kind = MeshKind.Barrier)
        {
            const int Columns = 6;
            var indices = new List<int>();
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < Columns - 1 && _stands[r] && _stands[r + 1]; c += 2)
                {
                    int a = (r * Columns) + c, b = a + Columns;
                    indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
                }
            }

            if (closed)
            {
                foreach (int first in (ReadOnlySpan<int>)[0, (rows - 1) * Columns])
                {
                    indices.AddRange([first, first + 1, first + 5, first + 1, first + 4, first + 5]);
                }
            }

            return new MeshData(kind, name, [.. _positions], [.. _normals], [.. _edges], [.. _data], [.. indices]);
        }
    }
}
