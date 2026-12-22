using TrackGen.Core.Meshing;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

/// <summary>The pits and paddock, and what runs along the barriers: fences and service roads.</summary>
public sealed partial class Trackside
{
    private const double FenceGap = 0.25;
    private const double FenceTop = 3.5;
    private const double RoadGap = 3.4;
    private const double RoadWidth = 3.6;

    /// <summary>Tarmac lies this far above the land it covers, so the two never flicker.</summary>
    private const double Lift = 0.07;

    /// <summary>Garages along the pit lane, with a tower, and trucks and team buildings on the paddock behind them.</summary>
    private void AddPits()
    {
        if (_track.Pit is not { } pit)
        {
            return;
        }

        int side = pit.Side;
        double begin = pit.From + 10, end = pit.To - 10;
        double Front(double s) => Wall(s, side);
        bool Open(double s, double offset)
        {
            var p = _curve.At(s);
            return _plot.IsFree(p.X + (p.NormalX * side * offset), p.Y + (p.NormalY * side * offset), 0);
        }

        // As deep as fits without coming near another part of the lap.
        double depth = new[] { PropModels.BayDepth, 7, 4 }.FirstOrDefault(d =>
            Enumerable.Range(0, 41).Select(k => Maths.Mix(begin, end, k / 40.0)).All(s => Open(s, Front(s) + d)));
        if (depth == 0)
        {
            return;
        }

        int bays = (int)((end - begin) / PropModels.BayWidth);
        for (int i = 0; i < bays; i++)
        {
            double s = begin + ((i + 0.5) * PropModels.BayWidth);

            // The floor must cover the ground under it, which can rise a little towards the back.
            double foot = Foot(s, side, Front(s)), under = ((double[])[0.3, 0.6, 1]).Max(d => _plot.Top(s, side, Front(s) + (d * depth)));
            Place(Facing(PropKind.GarageBay, s, side, Front(s), Math.Clamp(under, foot, foot + 0.3), i / 3 % Teams) with { ScaleY = depth / PropModels.BayDepth });
        }

        Garages = (begin, begin + (bays * PropModels.BayWidth), side);
        _meshes.Add(Along((int)(begin / _track.Spacing), (int)(end / _track.Spacing), 4, "APRON", MeshKind.Service, (patch, p, s, c) =>
        {
            double lane = pit.Offset + PitLane.HalfWidth - 0.1, offset = Maths.Mix(lane, Front(s) + 0.1, c / 3.0);
            return patch.Add(
                p.X + (p.NormalX * side * offset), p.Y + (p.NormalY * side * offset), Foot(s, side, offset) + (c == 0 ? 0.01 : 0.03), offset - lane, 9);
        }));
        double after = begin + (bays * PropModels.BayWidth) + 5, set = Front(after) + 1.5;
        var tower = Facing(PropKind.PitTower, after, side, set, Foot(after, side, set)) with { Slope = 0 };
        if (_plot.Fits(tower, 0, 2))
        {
            Place(tower);
        }

        for (double s = begin + 4; s < end - 4; s += 4.3)
        {
            TryPark(PropKind.Truck, s, Front(s) + depth + 7, (int)((s - begin) / 13));
        }

        for (double s = begin + 10; s < end - 10; s += 19)
        {
            TryPark(PropKind.Hospitality, s, Front(s) + depth + 31, (int)((s - begin) / 19) + 3);
        }

        AddPaddock(begin, end, side, s => Front(s) + depth - 0.5);

        void TryPark(PropKind kind, double s, double offset, int team)
        {
            var spot = Facing(kind, s, side, offset, 0, team % Teams);
            var (x, y) = spot.At(0, Prop.Size(kind).Depth / 2);
            spot = spot with { Z = _plot.Height(x, y) + Lift, Slope = 0 };
            if (_plot.Fits(spot, 3, 0.9))
            {
                Place(spot);
            }
        }
    }

    /// <summary>One piece of tarmac behind the garages, wherever the lap leaves room for it.</summary>
    private void AddPaddock(double begin, double end, int side, Func<double, double> from)
    {
        const double Step = 4, Depth = 48;
        int rows = (int)((end - begin) / Step) + 1, columns = (int)(Depth / Step) + 1;
        var patch = new Patch();
        int[,] at = new int[rows, columns];
        for (int r = 0; r < rows; r++)
        {
            double s = begin + (r * Step);
            var p = _curve.At(s);
            for (int c = 0; c < columns; c++)
            {
                double offset = from(s) + (c * Step), x = p.X + (p.NormalX * side * offset), y = p.Y + (p.NormalY * side * offset);
                bool open = _plot.IsFree(x, y, c == 0 ? -1 : 3);
                double edge = Math.Min(Math.Min(r, rows - 1 - r), columns - 1 - c) * Step;
                at[r, c] = open ? patch.Add(x, y, _plot.Top(s, side, offset) + Lift, edge, edge) : -1;
                if (open)
                {
                    _clear.Add((x, y, 5));
                }

                if (r > 0 && c > 0)
                {
                    patch.Join(at[r - 1, c - 1], at[r, c - 1], at[r - 1, c], at[r, c]);
                }
            }
        }

        _meshes.Add(patch.Build("PADDOCK", MeshKind.Service));
    }

    private void Fence(double from, double to, int side)
    {
        for (int i = (int)(from / _track.Spacing); i <= to / _track.Spacing; i++)
        {
            _fenced[side > 0 ? 0 : 1][Maths.Wrap(i, _track.Count)] = true;
        }
    }

    /// <summary>High fences outside fast corners, in front of the stands and opposite the pits.</summary>
    private void AddFences()
    {
        foreach (var c in _track.Corners.Where(c => c.ApproachSpeed > 48))
        {
            Fence(c.Start - 30, c.End + 60, -Math.Sign(c.Angle));
        }

        if (_track.Bridge is { } bridge)
        {
            double half = _track.Crossing!.HalfSpan + 12;
            Fence(bridge.Upper - half, bridge.Upper + half, 1);
            Fence(bridge.Upper - half, bridge.Upper + half, -1);
            var p = _curve.At(bridge.Lower);
            _clear.Add((p.X, p.Y, half));
        }

        if (_track.Pit is { } pit)
        {
            Fence(pit.Start + 40, pit.End, -pit.Side);
        }

        foreach (int side in (int[])[1, -1])
        {
            bool[] on = _fenced[side > 0 ? 0 : 1];
            bool Stands(int i) => on[Maths.Wrap(i, _track.Count)] && HasWall(i * _track.Spacing, side) && !BesidePits(i * _track.Spacing, side);
            foreach (var (from, to) in Runs(Stands, _track.Count, 5))
            {
                _meshes.Add(Along(from, to, 3, $"FENCE_{(side > 0 ? 'R' : 'L')}_{from:D4}", MeshKind.Fence, (patch, p, s, c) =>
                {
                    // Upright, then leaning in over the track at the top.
                    double up = c switch { 0 => 0.6, 1 => FenceTop - 0.5, _ => FenceTop }, wall = Wall(s, side) + FenceGap;
                    double across = side * (wall - (c == 2 ? 0.45 : 0));
                    return patch.Add(
                        p.X + (p.NormalX * across), p.Y + (p.NormalY * across), Foot(s, side, wall) + up, s, up, (-side * p.NormalX, -side * p.NormalY, 0));
                }));
            }
        }
    }

    /// <summary>A narrow road behind the barrier on the outside of the lap, broken where something else needs the space.</summary>
    private void AddServiceRoad()
    {
        int n = _track.Count, side = -_track.Direction;
        double[] wall = (side > 0 ? _track.Right : _track.Left).Wall;
        double[] inner = [.. wall.Select((_, i) => Enumerable.Range(i - 8, 17).Max(j => wall[Maths.Wrap(j, n)]) + RoadGap)];
        inner = Maths.WrapBlur(Maths.WrapBlur(inner, 6), 6);
        bool[] fits = [.. Enumerable.Range(0, n).Select(i =>
        {
            double s = i * _track.Spacing;
            return HasWall(s, side) && !BesidePits(s, side) && _curve.TightestBend(s, side) * (inner[i] + RoadWidth) < 0.8
                && ((double[])[0, RoadWidth]).All(d =>
                {
                    double across = side * (inner[i] + d), x = _track.X[i] + (_track.NormalX[i] * across), y = _track.Y[i] + (_track.NormalY[i] * across);
                    return _plot.IsFree(x, y, 0.8) && _plot.IsEmpty(x, y, 0.5);
                });
        })];
        foreach (var (from, to) in Runs(i => fits[Maths.Wrap(i, n)], n, 25))
        {
            _meshes.Add(Along(from, to, 4, $"SERVICE_{from:D4}", MeshKind.Service, (patch, p, s, c) =>
            {
                double d = RoadWidth * c / 3, offset = _curve.Read(inner, s) + d, x = p.X + (p.NormalX * side * offset), y = p.Y + (p.NormalY * side * offset);
                _clear.Add((x, y, 4));
                return patch.Add(x, y, _plot.Top(s, side, offset) + Lift, d, RoadWidth - d);
            }));
        }
    }

    /// <summary>A strip along part of the lap, one row of points every 2 metres.</summary>
    private MeshData Along(int from, int to, int columns, string name, MeshKind kind, Func<Patch, TrackPoint, double, int, int> add)
    {
        var patch = new Patch();
        int[]? last = null;
        for (double s = from * _track.Spacing; s <= to * _track.Spacing; s += 2)
        {
            var p = _curve.At(s);
            int[] row = [.. Enumerable.Range(0, columns).Select(c => add(patch, p, s, c))];
            for (int c = 0; last is not null && c + 1 < columns; c++)
            {
                patch.Join(last[c], row[c], last[c + 1], row[c + 1]);
            }

            last = row;
        }

        return patch.Build(name, kind);
    }

    /// <summary>Unbroken stretches of at least some samples. Past the end of the lap, numbers go on counting.</summary>
    private static IEnumerable<(int From, int To)> Runs(Func<int, bool> on, int n, int least)
    {
        int first = Enumerable.Range(0, n).FirstOrDefault(i => !on(i), -1);
        if (first < 0)
        {
            yield return (0, n);
            yield break;
        }

        int start = -1;
        for (int i = first; i <= first + n; i++)
        {
            if (on(i))
            {
                start = start < 0 ? i : start;
                continue;
            }

            if (start >= 0 && i - 1 - start >= least)
            {
                yield return (start, i - 1);
            }

            start = -1;
        }
    }

    /// <summary>Collects points and joins them into squares. The game draws both sides of these.</summary>
    private sealed class Patch
    {
        private readonly List<float> _positions = [];
        private readonly List<float> _normals = [];
        private readonly List<float> _edges = [];
        private readonly List<int> _indices = [];

        public int Add(double x, double y, double z, double u, double v, (double X, double Y, double Z)? normal = null)
        {
            var (nx, ny, nz) = normal ?? (0, 0, 1);
            _positions.AddRange([(float)x, (float)y, (float)z]);
            _normals.AddRange([(float)nx, (float)ny, (float)nz]);
            _edges.AddRange([(float)u, (float)v]);
            return (_positions.Count / 3) - 1;
        }

        /// <summary>Two points of one row and the two next to them. Leaves a hole when one is missing.</summary>
        public void Join(int a, int b, int c, int d)
        {
            if (a >= 0 && b >= 0 && c >= 0 && d >= 0)
            {
                // Wound so that ground is seen from above, whichever side of the road it lies on.
                double Along(int i, int axis) => _positions[(i * 3) + axis] - _positions[(a * 3) + axis];
                bool turned = (Along(b, 0) * Along(c, 1)) - (Along(b, 1) * Along(c, 0)) < 0;
                _indices.AddRange(turned ? [a, c, b, b, c, d] : [a, b, c, b, d, c]);
            }
        }

        public MeshData Build(string name, MeshKind kind) =>
            new(kind, name, [.. _positions], [.. _normals], [.. _edges], [.. Enumerable.Repeat(3f, _edges.Count)], [.. _indices]);
    }
}
