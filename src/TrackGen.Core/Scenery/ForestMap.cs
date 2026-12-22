using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

/// <summary>Where the woods are, over the whole map, and which ground is kept clear for the circuit.</summary>
public sealed class ForestMap
{
    public const double Cell = 16;
    private const double ClearCell = 4;

    // How far beyond the barrier each kind of plant may start.
    private const double TreeGap = 6;
    private const double BushGap = 1;

    /// <summary>Behind the garages, where the paddock goes.</summary>
    private const double PaddockDepth = 75;

    private readonly float[] _cover;
    private readonly byte[] _clear;
    private readonly int _clearX;
    private readonly int _clearY;
    private readonly double _clearLeft;
    private readonly double _clearTop;

    internal ForestMap(Circuit track, TrackCurve curve, CrossSection beside, Trackside built, double margin, CancellationToken cancel)
    {
        (_clearLeft, _clearTop) = (track.X.Min() - 200, track.Y.Min() - 200);
        _clearX = (int)((track.X.Max() + 200 - _clearLeft) / ClearCell) + 1;
        _clearY = (int)((track.Y.Max() + 200 - _clearTop) / ClearCell) + 1;
        _clear = new byte[_clearX * _clearY];
        KeepClear(track, curve, beside);
        KeepClear(built);

        (Left, Top) = (track.X.Min() - margin, track.Y.Min() - margin);
        CellsX = (int)((track.X.Max() + margin - Left) / Cell) + 1;
        CellsY = (int)((track.Y.Max() + margin - Top) / Cell) + 1;
        _cover = new float[CellsX * CellsY];
        int salt = 17;
        foreach (char c in track.Seed.Length > 0 ? track.Seed : track.Name)
        {
            salt = unchecked((salt * 31) + c); // the same on every computer, unlike GetHashCode
        }

        var woods = new Landscape(salt);
        Parallel.For(0, CellsY, new ParallelOptions { CancellationToken = cancel }, j =>
        {
            for (int i = 0; i < CellsX; i++)
            {
                double x = Left + (i * Cell), y = Top + (j * Cell);

                // Woods of a few hundred metres, with ragged edges and clearings.
                double shape = woods.Height(x * 1.9, y * 1.9) + (0.35 * woods.Height((x * 7) + 900, y * 7));
                _cover[(j * CellsX) + i] = (float)Maths.SmoothStep((shape + 0.12) / 0.3);
            }
        });
    }

    public double Left { get; }

    public double Top { get; }

    public int CellsX { get; }

    public int CellsY { get; }

    /// <summary>How wooded this spot is, from 0 to 1.</summary>
    public double At(double x, double y)
    {
        double u = Math.Clamp((x - Left) / Cell, 0, CellsX - 1.001), v = Math.Clamp((y - Top) / Cell, 0, CellsY - 1.001);
        int i = (int)u, j = (int)v, at = (j * CellsX) + i;
        return Maths.Mix(Maths.Mix(_cover[at], _cover[at + 1], u - i), Maths.Mix(_cover[at + CellsX], _cover[at + CellsX + 1], u - i), v - j);
    }

    /// <summary>
    /// How much of each cell is woodland floor, from 0 to 1, row by row. Ground kept clear for the circuit is not.
    /// </summary>
    public float[] Floor()
    {
        float[] floor = [.. _cover];
        Parallel.For(0, CellsY, j =>
        {
            for (int i = 0; i < CellsX; i++)
            {
                double x = Left + (i * Cell), y = Top + (j * Cell);
                if (floor[(j * CellsX) + i] == 0 || x < _clearLeft - Cell || y < _clearTop - Cell)
                {
                    continue;
                }

                int free = 0;
                for (int k = 0; k < 16; k++)
                {
                    free += IsFree(x + (((k % 4) - 1.5) * Cell / 2), y + (((k / 4) - 1.5) * Cell / 2), bush: false) ? 1 : 0;
                }

                floor[(j * CellsX) + i] *= (float)Maths.SmoothStep((free - 8) / 8.0);
            }
        });
        return floor;
    }

    /// <summary>True when the circuit does not need this spot.</summary>
    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres south.</param>
    /// <param name="bush">Bushes may stand a little closer than trees.</param>
    public bool IsFree(double x, double y, bool bush)
    {
        int i = (int)Math.Floor((x - _clearLeft) / ClearCell), j = (int)Math.Floor((y - _clearTop) / ClearCell);
        return i < 0 || j < 0 || i >= _clearX || j >= _clearY || _clear[(j * _clearX) + i] < (bush ? 2 : 1);
    }

    private void KeepClear(Trackside built)
    {
        foreach (var (x, y, radius) in built.Clear)
        {
            int reach = (int)Math.Ceiling(radius / ClearCell);
            int i = (int)((x - _clearLeft) / ClearCell), j = (int)((y - _clearTop) / ClearCell);
            for (int b = Math.Max(0, j - reach); b <= Math.Min(_clearY - 1, j + reach); b++)
            {
                for (int a = Math.Max(0, i - reach); a <= Math.Min(_clearX - 1, i + reach); a++)
                {
                    if (Maths.Hypot(a - i, b - j) * ClearCell <= radius + ClearCell)
                    {
                        _clear[(b * _clearX) + a] = 2;
                    }
                }
            }
        }
    }

    private void KeepClear(Circuit track, TrackCurve curve, CrossSection beside)
    {
        for (double s = 0; s < track.Length; s += 1.5)
        {
            var p = curve.At(s);
            foreach (int side in (ReadOnlySpan<int>)[1, -1])
            {
                double half = side > 0 ? p.WidthRight : p.WidthLeft;
                double wall = curve.Read((side > 0 ? track.Right : track.Left).Wall, s);
                double used = wall < TrackSide.NoWall ? wall : half + beside.Reach(s, side);
                bool paddock = track.Pit is { } pit && pit.Side == side && pit.Limited(s);
                double trees = used + (paddock ? PaddockDepth : TreeGap), bushes = used + (paddock ? PaddockDepth : BushGap);
                for (double d = 0; d <= trees; d += 2)
                {
                    double across = side * d;
                    int i = (int)((p.X + (p.NormalX * across) - _clearLeft) / ClearCell), j = (int)((p.Y + (p.NormalY * across) - _clearTop) / ClearCell);
                    byte mark = d <= bushes ? (byte)2 : (byte)1;

                    // Around the outside of a bend these spots fan out, so mark the neighbours too.
                    for (int c = 0; c < 9; c++)
                    {
                        int a = i + (c % 3) - 1, b = j + (c / 3) - 1;
                        if (a >= 0 && b >= 0 && a < _clearX && b < _clearY)
                        {
                            ref byte cell = ref _clear[(b * _clearX) + a];
                            cell = Math.Max(cell, mark);
                        }
                    }
                }
            }
        }
    }
}
