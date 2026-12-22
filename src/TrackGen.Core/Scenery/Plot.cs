using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

/// <summary>Knows which ground is taken, by the circuit or by objects already placed, and how high the ground is drawn.</summary>
internal sealed class Plot(Circuit track, TrackCurve curve, GroundModel ground, CrossSection beside)
{
    private const double Cell = TrackMeshBuilder.LandCell;

    private readonly Dictionary<(int, int), double> _land = [];
    private readonly List<Box> _taken = [];

    /// <summary>True when this spot is outside the barriers of every part of the lap.</summary>
    /// <param name="x">Metres east.</param>
    /// <param name="y">Metres south.</param>
    /// <param name="margin">Metres to keep behind the barriers.</param>
    public bool IsFree(double x, double y, double margin)
    {
        const double Near = 110;
        for (int i = 0; i < track.Count; i++)
        {
            double dx = x - track.X[i], dy = y - track.Y[i];
            if (Math.Abs(dx) > Near || Math.Abs(dy) > Near)
            {
                continue;
            }

            double along = (dy * track.NormalX[i]) - (dx * track.NormalY[i]);
            if (Math.Abs(along) > track.Spacing)
            {
                continue;
            }

            double across = (dx * track.NormalX[i]) + (dy * track.NormalY[i]);
            double half = across > 0 ? track.WidthRight[i] : track.WidthLeft[i], wall = (across > 0 ? track.Right : track.Left).Wall[i];
            if (Math.Abs(across) < (wall < TrackSide.NoWall ? wall : half + CrossSection.VergeWidth) + margin)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when nothing that was placed stands within a few metres of this spot.</summary>
    public bool IsEmpty(double x, double y, double margin) => !_taken.Exists(b => b.Contains(x, y, margin));

    /// <summary>True when an object fits: off the circuit, clear of the others, and on fairly level ground.</summary>
    public bool Fits(in Prop prop, double margin, double unevenness)
    {
        var (width, depth) = Prop.Size(prop.Kind);
        int across = (int)Math.Ceiling(width * prop.ScaleX / 3), back = (int)Math.Ceiling(depth * prop.ScaleY / 3);
        for (int i = 0; i <= across; i++)
        {
            for (int j = 0; j <= back; j++)
            {
                var (x, y) = prop.At(((i / (double)across) - 0.5) * width, j / (double)back * depth);
                if (Math.Abs(Height(x, y) - prop.Z) > unevenness || !IsFree(x, y, margin))
                {
                    return false;
                }
            }
        }

        var box = Box.Around(prop);
        return !_taken.Exists(b => b.Touches(box));
    }

    public void Take(in Prop prop) => _taken.Add(Box.Around(prop));

    /// <summary>Height of the drawn open land, which is made of flat triangles between the corners of a grid.</summary>
    public double Height(double x, double y)
    {
        double u = x / Cell, v = y / Cell;
        int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
        (u, v) = (u - i, v - j);
        double b = Corner(i + 1, j), c = Corner(i, j + 1);
        if (u + v < 1)
        {
            double a = Corner(i, j);
            return a + (u * (b - a)) + (v * (c - a));
        }

        double d = Corner(i + 1, j + 1);
        return d + ((1 - u) * (c - d)) + ((1 - v) * (b - d));
    }

    /// <summary>Height of whatever is drawn on top at some distance from the centreline: shaped ground or open land.</summary>
    public double Top(double distance, int side, double offset)
    {
        var p = curve.At(distance);
        double across = side * offset, open = Height(p.X + (p.NormalX * across), p.Y + (p.NormalY * across));
        double past = offset - (side > 0 ? p.WidthRight : p.WidthLeft), reach = beside.Reach(distance, side);
        return past < reach ? Math.Max(open, beside.DrawnHeight(p, distance, side, past, reach)) : open;
    }

    private double Corner(int i, int j)
    {
        if (!_land.TryGetValue((i, j), out double z))
        {
            z = ground.Height(i * Cell, j * Cell, out double distance, out int nearest, out int side);
            z -= nearest < 0 ? 0 : beside.TuckAt(nearest, side * distance);
            _land[(i, j)] = z;
        }

        return z;
    }

    /// <summary>A rectangle on the ground, turned any way.</summary>
    private readonly record struct Box(double X, double Y, double BackX, double BackY, double HalfWidth, double HalfDepth)
    {
        public static Box Around(in Prop prop)
        {
            var (width, depth) = Prop.Size(prop.Kind);
            var (x, y) = prop.At(0, depth / 2);
            return new Box(x, y, prop.BackX, prop.BackY, width * prop.ScaleX / 2, depth * prop.ScaleY / 2);
        }

        public bool Contains(double x, double y, double margin)
        {
            double dx = x - X, dy = y - Y;
            return Math.Abs((dx * BackY) - (dy * BackX)) < HalfWidth + margin && Math.Abs((dx * BackX) + (dy * BackY)) < HalfDepth + margin;
        }

        public bool Touches(in Box other) => !Apart(this, other) && !Apart(other, this);

        /// <summary>True when one of the first box's own axes separates the two.</summary>
        private static bool Apart(in Box a, in Box b)
        {
            const double Gap = -0.01; // neighbours in a row may share a side
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double same = Math.Abs((a.BackX * b.BackX) + (a.BackY * b.BackY)), turned = Math.Abs((a.BackX * b.BackY) - (a.BackY * b.BackX));
            double across = (b.HalfWidth * same) + (b.HalfDepth * turned), back = (b.HalfDepth * same) + (b.HalfWidth * turned);
            return Math.Abs((dx * a.BackY) - (dy * a.BackX)) > a.HalfWidth + across + Gap
                || Math.Abs((dx * a.BackX) + (dy * a.BackY)) > a.HalfDepth + back + Gap;
        }
    }
}
