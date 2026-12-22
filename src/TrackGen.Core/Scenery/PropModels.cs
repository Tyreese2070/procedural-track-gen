using TrackGen.Core.Meshing;

namespace TrackGen.Core.Scenery;

/// <summary>What a face of a model is made of. The numbers are used by prop.gdshader.</summary>
public enum Finish
{
    Paint,
    Metal,
    Glass,

    /// <summary>Shows the advert or number chosen by the object's variant.</summary>
    Sign,

    /// <summary>Glows.</summary>
    Lamp,
    Concrete,

    /// <summary>Ribbed metal sheets, as on the walls of halls.</summary>
    Cladding,

    /// <summary>Paint in one of a few team colours, chosen by the object's variant.</summary>
    Team,

    /// <summary>Rows of windows, in a style chosen by the object's variant.</summary>
    Facade,

    /// <summary>Roof tiles, in rows across the slope.</summary>
    Tiles,
}

/// <summary>The shape of each kind of object, built from simple parts.</summary>
public static class PropModels
{
    public const double StandWidth = 8;
    public const double StandDepth = 13;
    public const double BayWidth = 6;
    public const double BayDepth = 11;
    public const double BoardWidth = 6;

    private const int Rows = 13;
    private const double RowDepth = 0.8;
    private const double RowRise = 0.46;
    private const double FirstRow = 1.7;

    private static readonly (double R, double G, double B) _white = (0.62, 0.62, 0.6);
    private static readonly (double R, double G, double B) _grey = (0.25, 0.26, 0.27);
    private static readonly (double R, double G, double B) _dark = (0.035, 0.037, 0.04);
    private static readonly (double R, double G, double B) _orange = (0.75, 0.17, 0.02);
    private static readonly (double R, double G, double B) _brick = (0.27, 0.09, 0.05);
    private static readonly (double R, double G, double B) _concrete = (0.36, 0.35, 0.33);

    /// <summary>The solid part of a model. Colours are linear, not sRGB.</summary>
    public static MeshData Solid(PropKind kind)
    {
        var s = new Shape();
        switch (kind)
        {
            case PropKind.BrakeBoard:
                s.Box(-0.42, 0.42, 0.03, 0.09, 0, 1.2, _grey, Finish.Metal);
                s.Box(-0.55, 0.55, 0, 0.05, 1.15, 2.35, _white, Finish.Paint);
                s.Front(-0.55, 0.55, -0.006, 1.15, 2.35, Finish.Sign);
                break;
            case PropKind.MarshalPost:
                s.Box(-1.2, 1.2, 0, 1.6, -1.5, 0.9, _orange, Finish.Paint);
                foreach (double x in (double[])[-1.15, 1.15])
                {
                    s.Box(x - 0.05, x + 0.05, 0.02, 0.12, 0.9, 2.3, _grey, Finish.Metal);
                    s.Box(x - 0.05, x + 0.05, 1.48, 1.58, 0.9, 2.3, _grey, Finish.Metal);
                }

                s.Box(-1.2, 1.2, 1.5, 1.56, 0.9, 2.3, _white, Finish.Paint);
                s.Box(-1.4, 1.4, -0.25, 1.75, 2.3, 2.4, _white, Finish.Paint);
                break;
            case PropKind.FlagPanel:
                s.Box(-0.06, 0.06, 0.1, 0.22, -1, 2.6, _grey, Finish.Metal);
                s.Box(-0.65, 0.65, 0, 0.16, 2.4, 3.5, _dark, Finish.Paint);
                s.Front(-0.55, 0.55, -0.006, 2.5, 3.4, Finish.Lamp, (0.02, 0.55, 0.08));
                break;
            case PropKind.AdBoard:
                s.Box(-BoardWidth / 2, BoardWidth / 2, 0, 0.06, 0, 0.95, _white, Finish.Paint);
                s.Front(-BoardWidth / 2, BoardWidth / 2, -0.006, 0, 0.95, Finish.Sign);
                break;
            case PropKind.Upright:
                s.Box(-0.3, 0.3, -0.3, 0.3, 0, 1, _grey, Finish.Metal);
                break;
            case PropKind.Span:
                // Two beams with a dark lattice between them.
                s.Box(-0.5, 0.5, -0.4, 0.4, 0, 0.16, _grey, Finish.Metal);
                s.Box(-0.5, 0.5, -0.4, 0.4, 1.24, 1.4, _grey, Finish.Metal);
                s.Box(-0.5, 0.5, -0.12, 0.12, 0.16, 1.24, _dark, Finish.Metal);
                break;
            case PropKind.StartLights:
                for (int i = -2; i <= 2; i++)
                {
                    double x = i * 1.05;
                    s.Box(x - 0.36, x + 0.36, -0.15, 0.2, -1.5, 0, _dark, Finish.Paint);
                    foreach (double z in (double[])[-1.12, -0.42])
                    {
                        s.Disc(x, -0.16, z, 0.24, (0.10, 0.006, 0.005), Finish.Glass);
                    }
                }

                break;
            case PropKind.BridgeSign:
                s.Box(-7, 7, -0.62, 0.62, -0.25, 1.65, _white, Finish.Paint);
                s.Front(-7, 7, -0.63, -0.25, 1.65, Finish.Sign);
                break;
            case PropKind.Grandstand:
                Stand(s);
                break;
            case PropKind.GarageBay:
                Bay(s);
                break;
            case PropKind.PitTower:
                s.Box(-3.5, 3.5, 1, 8, -2, 13, _white, Finish.Cladding);
                s.Box(-4.5, 4.5, 0, 9, 13, 13.4, _grey, Finish.Concrete);
                s.Box(-4.2, 4.2, 0.3, 8.7, 13.4, 16.2, (0.02, 0.03, 0.04), Finish.Glass);
                s.Box(-4.6, 4.6, -0.1, 9.1, 16.2, 16.7, _white, Finish.Paint);
                s.Box(-0.08, 0.08, 4.4, 4.56, 16.7, 22, _grey, Finish.Metal);
                break;
            case PropKind.Truck:
                s.Box(-1.25, 1.25, 3, 16, 1.15, 4, _white, Finish.Team);
                s.Box(-1.2, 1.2, 0, 2.6, 0.7, 3.3, _white, Finish.Team);
                s.Front(-1.05, 1.05, -0.01, 1.9, 2.9, Finish.Glass, (0.02, 0.025, 0.03));
                s.Box(-1.1, 1.1, 0.3, 15.6, 0.45, 1.15, _dark, Finish.Paint);
                foreach (double y in (double[])[1.2, 4.6, 12.6, 13.9])
                {
                    s.Box(-1.24, 1.24, y - 0.5, y + 0.5, -0.4, 1, _dark, Finish.Paint);
                }

                break;
            case PropKind.Building:
                s.Box(-0.5, 0.5, 0, 1, 0, 1, _concrete, Finish.Facade);
                break;
            case PropKind.BuildingRound:
                s.Drum(28, Finish.Facade);
                break;
            case PropKind.BuildingRoof:
                s.Hip(0.5, _brick, Finish.Tiles);
                break;
            case PropKind.RoofUnit:
                s.Box(-1.6, 1.6, 0, 2, 0.3, 1.7, _grey, Finish.Cladding);
                s.Box(-1.5, 1.5, 0.1, 1.9, 0, 0.3, _dark, Finish.Paint);
                foreach (double x in (double[])[-0.8, 0.8])
                {
                    s.Box(x - 0.6, x + 0.6, 0.4, 1.6, 1.7, 1.95, _dark, Finish.Metal);
                }

                break;
            case PropKind.Hospitality:
                s.Box(-7, 7, 0, 9, -2, 3.1, _white, Finish.Team);
                s.Front(-6.4, 6.4, -0.02, 0.3, 2.7, Finish.Glass, (0.02, 0.03, 0.035));
                s.Box(-6, 6, 1.5, 8.5, 3.1, 6, (0.02, 0.03, 0.035), Finish.Glass);
                s.Box(-7.2, 7.2, 0.6, 9.2, 6, 6.3, _white, Finish.Paint);
                break;
        }

        return s.Build(kind.ToString());
    }

    /// <summary>Rows of people, or null for kinds without any.</summary>
    public static MeshData? Crowd(PropKind kind)
    {
        if (kind != PropKind.Grandstand)
        {
            return null;
        }

        // One upright card per row. The shader draws people on it: U counts metres along the row, V metres above the step.
        var s = new Shape();
        for (int r = 0; r < Rows; r++)
        {
            double y = 0.45 + (r * RowDepth), z = FirstRow + (r * RowRise);
            s.Card(-StandWidth / 2, StandWidth / 2, y, z, z + 1.35, r);
        }

        return s.Build("CROWD");
    }

    private static void Stand(Shape s)
    {
        const double Half = StandWidth / 2, Top = FirstRow + (Rows * RowRise);
        s.Box(-Half, Half, 0, 0.12, -7, FirstRow + 0.9, _concrete, Finish.Concrete);
        for (int r = 0; r < Rows; r++)
        {
            double y = 0.12 + (r * RowDepth), z = FirstRow + (r * RowRise);
            s.Flat(-Half, Half, y, y + RowDepth, z, _concrete, Finish.Concrete);
            s.Front(-Half, Half, y + RowDepth, z, z + RowRise, Finish.Concrete, (0.2, 0.2, 0.2));

            // Blue seats, seen where nobody sits.
            s.Box(-Half + 0.6, Half - 0.6, y + 0.42, y + 0.5, z + 0.05, z + 0.62, (0.03, 0.09, 0.25), Finish.Paint);
        }

        const double Back = 0.12 + (Rows * RowDepth);
        s.Box(-Half, Half, Back, Back + 0.15, -7, Top + 2.6, _white, Finish.Cladding);
        for (int side = -1; side <= 1; side += 2)
        {
            s.Side(side * Half, 0.1, Back, -7, FirstRow, Top, side, _grey, Finish.Cladding);
            s.Box((side * 3.4) - 0.12, (side * 3.4) + 0.12, Back + 0.15, Back + 0.4, -7, Top + 3.4, _grey, Finish.Metal);
        }

        // A roof that leans up towards the road.
        s.Slab(-Half, Half, 1.2, Back + 0.6, Top + 4.3, Top + 2.9, 0.18, _white, Finish.Metal);
    }

    private static void Bay(Shape s)
    {
        const double Half = BayWidth / 2;
        s.Box(-Half, -Half + 0.5, 0, BayDepth, -2, 3.6, _white, Finish.Paint);
        s.Box(Half - 0.5, Half, 0, BayDepth, -2, 3.6, _white, Finish.Paint);
        s.Box(-Half, Half, BayDepth - 0.2, BayDepth, -2, 3.6, _white, Finish.Cladding);

        // Inside: a clean floor, team-coloured walls, strip lights and tool cabinets.
        s.Flat(-Half, Half, 0, BayDepth, 0.03, (0.3, 0.31, 0.32), Finish.Paint);
        s.Front(-Half + 0.5, Half - 0.5, BayDepth - 0.22, 0, 3.2, Finish.Team);
        s.Box(-Half + 0.55, -Half + 1.2, 3, 8, 0, 1.1, (0.3, 0.02, 0.02), Finish.Paint);
        s.Box(Half - 1.2, Half - 0.55, 3, 8, 0, 1.1, (0.08, 0.08, 0.09), Finish.Paint);
        foreach (double y in (double[])[2, 5, 8])
        {
            s.Box(-1.8, 1.8, y, y + 0.25, 3.1, 3.2, (0.9, 0.95, 1), Finish.Lamp);
        }

        // The band over the doors, then a glass upper floor behind a balcony, then the roof.
        s.Box(-Half, Half, 0, BayDepth, 3.2, 4.3, _white, Finish.Paint);
        s.Front(-Half, Half, -0.01, 3.3, 4.2, Finish.Team);
        s.Box(-Half, Half, 2.2, BayDepth, 4.3, 7.4, (0.02, 0.03, 0.04), Finish.Glass);
        s.Box(-Half - 0.06, -Half + 0.06, 2.1, BayDepth, 4.3, 7.4, _white, Finish.Paint);
        s.Box(-Half, Half, 0.05, 0.1, 5.3, 5.38, _grey, Finish.Metal);
        s.Box(-Half, Half, 0.05, 0.1, 4.8, 4.84, _grey, Finish.Metal);
        s.Box(-Half, -Half + 0.06, 0.04, 0.12, 4.3, 5.35, _grey, Finish.Metal);
        s.Box(-Half, Half, 0.3, BayDepth + 0.3, 7.4, 7.8, _white, Finish.Paint);
    }

    /// <summary>Collects faces. Each is wound so that it is seen from the side its normal points to.</summary>
    private sealed class Shape
    {
        private readonly List<float> _positions = [];
        private readonly List<float> _normals = [];
        private readonly List<float> _edges = [];
        private readonly List<float> _data = [];
        private readonly List<float> _colours = [];
        private readonly List<int> _indices = [];

        public void Box(double x0, double x1, double y0, double y1, double z0, double z1, (double, double, double) colour, Finish finish)
        {
            Front(x0, x1, y0, z0, z1, finish, colour);
            Quad([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], (0, 1, 0), [(x0, z0), (x1, z0), (x1, z1), (x0, z1)], colour, finish);
            Quad([(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], (-1, 0, 0), [(y0, z0), (y1, z0), (y1, z1), (y0, z1)], colour, finish);
            Quad([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], (1, 0, 0), [(y0, z0), (y1, z0), (y1, z1), (y0, z1)], colour, finish);
            Flat(x0, x1, y0, y1, z1, colour, finish);
            Quad([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1), [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], colour, finish);
        }

        /// <summary>An upright face looking towards the front. Signs run from left to right for whoever looks at them.</summary>
        public void Front(double x0, double x1, double y, double z0, double z1, Finish finish, (double, double, double)? colour = null)
        {
            (double, double)[] at = finish == Finish.Sign ? [(1, 1), (0, 1), (0, 0), (1, 0)] : [(x0, z0), (x1, z0), (x1, z1), (x0, z1)];
            Quad([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], (0, -1, 0), at, colour ?? _white, finish);
        }

        public void Flat(double x0, double x1, double y0, double y1, double z, (double, double, double) colour, Finish finish) =>
            Quad([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], (0, 0, 1), [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], colour, finish);

        /// <summary>The side of a stand: higher at the back than at the front.</summary>
        public void Side(double x, double y0, double y1, double z0, double front, double back, int facing, (double, double, double) colour, Finish finish) =>
            Quad([(x, y0, z0), (x, y1, z0), (x, y1, back), (x, y0, front)], (facing, 0, 0), [(y0, z0), (y1, z0), (y1, back), (y0, front)], colour, finish);

        public void Slab(double x0, double x1, double y0, double y1, double front, double back, double thick, (double, double, double) colour, Finish finish)
        {
            double lean = (front - back) / (y1 - y0), size = Math.Sqrt((lean * lean) + 1);
            foreach (int up in (int[])[1, -1])
            {
                double drop = up > 0 ? 0 : thick;
                Quad(
                    [(x0, y0, front - drop), (x1, y0, front - drop), (x1, y1, back - drop), (x0, y1, back - drop)],
                    (0, up * lean / size, up / size), [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], colour, finish);
            }

            Front(x0, x1, y0, front - thick, front, finish, colour);
        }

        public void Disc(double x, double y, double z, double radius, (double, double, double) colour, Finish finish)
        {
            const int Parts = 12;
            for (int i = 0; i < Parts; i += 2)
            {
                (double, double, double) Rim(int k) => (x + (radius * Math.Cos(k * Math.Tau / Parts)), y, z + (radius * Math.Sin(k * Math.Tau / Parts)));
                Quad([(x, y, z), Rim(i), Rim(i + 1), Rim(i + 2)], (0, -1, 0), [(0, 0), (0, 0), (0, 0), (0, 0)], colour, finish);
            }
        }

        /// <summary>An upright drum, 1 metre across and high. U runs from 0 to 1 round its wall.</summary>
        public void Drum(int parts, Finish finish)
        {
            for (int i = 0; i < parts; i++)
            {
                (double X, double Y) Rim(double k) => (0.5 * Math.Sin(k * Math.Tau / parts), 0.5 - (0.5 * Math.Cos(k * Math.Tau / parts)));
                var (a, b, n) = (Rim(i), Rim(i + 1), Rim(i + 0.5));
                double u0 = i / (double)parts, u1 = (i + 1) / (double)parts;
                Quad([(a.X, a.Y, 0), (b.X, b.Y, 0), (b.X, b.Y, 1), (a.X, a.Y, 1)], (n.X * 2, (n.Y - 0.5) * 2, 0), [(u0, 0), (u1, 0), (u1, 1), (u0, 1)], _concrete, finish, 1);
                Quad([(0, 0.5, 1), (a.X, a.Y, 1), (b.X, b.Y, 1), (0, 0.5, 1)], (0, 0, 1), [(0, 0.5), (a.X, a.Y), (b.X, b.Y), (0, 0.5)], _concrete, finish, 1);
            }
        }

        /// <summary>A roof with four slopes that meet in a ridge from left to right, 1 metre each way.</summary>
        public void Hip(double ridge, (double, double, double) colour, Finish finish)
        {
            double r = ridge / 2, slope = Math.Sqrt(1.25), end = Math.Sqrt(1 + ((0.5 - r) * (0.5 - r)));
            Quad([(-0.5, 0, 0), (0.5, 0, 0), (r, 0.5, 1), (-r, 0.5, 1)], (0, -1 / slope, 0.5 / slope), [(-0.5, 0), (0.5, 0), (r, 1), (-r, 1)], colour, finish);
            Quad([(-0.5, 1, 0), (0.5, 1, 0), (r, 0.5, 1), (-r, 0.5, 1)], (0, 1 / slope, 0.5 / slope), [(-0.5, 0), (0.5, 0), (r, 1), (-r, 1)], colour, finish);
            Quad([(-0.5, 0, 0), (-0.5, 1, 0), (-r, 0.5, 1), (-r, 0.5, 1)], (-1 / end, 0, (0.5 - r) / end), [(-0.5, 0), (0.5, 0), (0, 1), (0, 1)], colour, finish);
            Quad([(0.5, 0, 0), (0.5, 1, 0), (r, 0.5, 1), (r, 0.5, 1)], (1 / end, 0, (0.5 - r) / end), [(-0.5, 0), (0.5, 0), (0, 1), (0, 1)], colour, finish);
        }

        public void Card(double x0, double x1, double y, double z0, double z1, int row) =>
            Quad([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], (0, -0.8, 0.6), [(x0, 0), (x1, 0), (x1, z1 - z0), (x0, z1 - z0)], _white, Finish.Paint, row);

        public MeshData Build(string name) =>
            new(MeshKind.Prop, name, [.. _positions], [.. _normals], [.. _edges], [.. _data], [.. _indices]) { Colours = [.. _colours] };

        private void Quad(
            (double X, double Y, double Z)[] p, (double X, double Y, double Z) normal, (double U, double V)[] at,
            (double R, double G, double B) colour, Finish finish, int row = 0)
        {
            int first = _positions.Count / 3;
            for (int i = 0; i < 4; i++)
            {
                _positions.AddRange([(float)p[i].X, (float)p[i].Y, (float)p[i].Z]);
                _normals.AddRange([(float)normal.X, (float)normal.Y, (float)normal.Z]);
                _edges.AddRange([(float)at[i].U, (float)at[i].V]);
                _data.AddRange([(float)finish, row]);
                _colours.AddRange([(float)colour.R, (float)colour.G, (float)colour.B, 1]);
            }

            var (a, b) = ((X: p[1].X - p[0].X, Y: p[1].Y - p[0].Y, Z: p[1].Z - p[0].Z), (X: p[2].X - p[0].X, Y: p[2].Y - p[0].Y, Z: p[2].Z - p[0].Z));
            double facing = (((a.Y * b.Z) - (a.Z * b.Y)) * normal.X) + (((a.Z * b.X) - (a.X * b.Z)) * normal.Y) + (((a.X * b.Y) - (a.Y * b.X)) * normal.Z);
            _indices.AddRange(facing > 0 ? [first, first + 1, first + 2, first, first + 2, first + 3] : [first, first + 2, first + 1, first, first + 3, first + 2]);
        }
    }
}
