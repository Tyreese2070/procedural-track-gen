namespace TrackGen.Core.Scenery;

/// <summary>What a part of a building shows on its walls. The numbers are used by prop.gdshader.</summary>
internal enum PartRole
{
    /// <summary>Rows of windows.</summary>
    Floors,

    /// <summary>Shops at the bottom, and windows above if it is tall enough.</summary>
    Shops,

    /// <summary>Plain stone or concrete: ledges, roof edges and rooftop rooms.</summary>
    Plain,

    /// <summary>The solid front of a balcony.</summary>
    Balcony,
}

/// <summary>Puts one building together from simple parts, all standing inside its base.</summary>
internal static class BuildingParts
{
    /// <summary>Number of looks. In order: 4 of stone, 3 of brick, 2 of white concrete, 3 of glass.</summary>
    public const int Styles = 12;

    public const double Floor = 3.4;
    private const double ShopHeight = 4.4;
    private const int Roles = 4;

    /// <param name="plot">The ground it may use. Its height is ignored.</param>
    /// <param name="height">Height to the main roof.</param>
    /// <param name="style">Which look, below <see cref="Styles"/>.</param>
    /// <param name="near">Close enough to the track to deserve balconies and ledges.</param>
    /// <param name="dice">Decides everything else.</param>
    public static List<Prop> Create(Prop plot, double height, int style, bool near, ref Dice dice)
    {
        var parts = new List<Prop>();
        int look = (int)(dice.Next() * 16);
        double wide = plot.ScaleX, deep = plot.ScaleY;
        bool glass = style >= 9, brick = style is >= 4 and < 7, tower = height > 45;

        // The base is as big as the plot, and what stands on it is a little smaller.
        bool shops = height > 14 && dice.Next() < 0.8;
        double bottom = shops ? 0.5 + ShopHeight + (tower ? Floor * (1 + (int)(dice.Next() * 3)) : 0) : 0;
        double inset = !shops ? 0 : tower ? Maths.Mix(2, 5, dice.Next()) : 0.35;
        if (shops)
        {
            Add(0, 0, wide, deep, 0, bottom, PartRole.Shops);
        }

        double w = wide - (2 * inset), d = deep - (2 * inset), form = dice.Next();
        if (tower && form < 0.22)
        {
            double across = Math.Min(w, d);
            Add(0, 0, across, across, bottom, height, PartRole.Floors, PropKind.BuildingRound);
            Add(0, 0, across * 0.7, across * 0.7, height, height + Floor, PartRole.Plain, PropKind.BuildingRound);
            Mast(height + Floor);
            return parts;
        }

        if (!tower && height < 22 && !glass && form < 0.5)
        {
            // An older house with a tiled roof.
            Add(0, 0, w, d, bottom, height, PartRole.Floors);
            Add(0, 0, w + 0.9, d + 0.9, height - 0.05, height + (Math.Min(w, d) * 0.32), PartRole.Plain, PropKind.BuildingRoof);
            Ledges(w, d);
            return parts;
        }

        if (form < 0.5 && Math.Min(w, d) > 16)
        {
            // Two wings of different heights.
            double part = Maths.Mix(0.4, 0.6, dice.Next()), low = bottom + (Floor * Math.Max(1, Math.Round((height - bottom) / Floor * Maths.Mix(0.45, 0.8, dice.Next()))));
            Block(-w * (1 - part) / 2, 0, w * part, d, height);
            Block(w * part / 2, d * 0.12, w * (1 - part), d * 0.76, low);
            Ledges(w * part, d, -w * (1 - part) / 2);
            return parts;
        }

        // Upper floors that stand back, once or twice for towers.
        int steps = tower ? 1 + (int)(dice.Next() * 2) : dice.Next() < 0.45 ? 1 : 0;
        double from = bottom, left = height - bottom;
        for (int i = 0; i < steps; i++)
        {
            double until = from + (Floor * Math.Max(1, Math.Round(left / Floor * (tower ? Maths.Mix(0.5, 0.7, dice.Next()) : 0.8))));
            if (until > height - Floor)
            {
                break;
            }

            Add(0, 0, w, d, from, until, PartRole.Floors);
            Edge(0, 0, w, d, until);
            if (i == 0)
            {
                Ledges(w, d, top: until);
            }

            (from, left) = (until, height - until);
            double back = tower ? Maths.Mix(1.5, 3.5, dice.Next()) : 2;
            (w, d) = (w - (2 * back), d - (2 * back));
        }

        Block(0, 0, w, d, height, from);
        if (from <= bottom)
        {
            Ledges(w, d);
        }

        if (tower && dice.Next() < 0.5)
        {
            Mast(height + 3);
        }

        return parts;

        void Add(double x, double y, double partWide, double partDeep, double z0, double z1, PartRole role, PropKind kind = PropKind.Building)
        {
            // Everything is centred on the plot, and the front edge is what a prop's position means.
            var (atX, atY) = (plot with { ScaleX = 1, ScaleY = 1 }).At(x, (deep / 2) + y - (partDeep / 2));
            parts.Add(plot with
            {
                Kind = kind,
                X = atX,
                Y = atY,
                Z = plot.Z + z0,
                ScaleX = partWide,
                ScaleY = partDeep,
                ScaleZ = z1 - z0,
                Variant = style + (Styles * ((int)role + (Roles * look))),
            });
        }

        void Block(double x, double y, double partWide, double partDeep, double top, double? start = null)
        {
            Add(x, y, partWide, partDeep, start ?? bottom, top, PartRole.Floors);
            Edge(x, y, partWide, partDeep, top);

            // Lift rooms and cooling units.
            if (Math.Min(partWide, partDeep) > 9)
            {
                Add(x + (partWide * 0.12), y, partWide * 0.35, partDeep * 0.3, top, top + 3, PartRole.Plain);
                parts.Add(OnRoof(x - (partWide * 0.24), y - (partDeep * 0.2), top));
                if (look % 2 == 0)
                {
                    parts.Add(OnRoof(x - (partWide * 0.24), y + (partDeep * 0.22), top));
                }
            }
        }

        Prop OnRoof(double x, double y, double z)
        {
            var (atX, atY) = (plot with { ScaleX = 1, ScaleY = 1 }).At(x, (deep / 2) + y);
            return plot with { Kind = PropKind.RoofUnit, X = atX, Y = atY, Z = plot.Z + z, ScaleX = 1, ScaleY = 1, ScaleZ = 1, Variant = 0 };
        }

        void Edge(double x, double y, double partWide, double partDeep, double top)
        {
            // Four thin walls round the roof, so that it reads as a roof and not as the top of a block.
            const double Thick = 0.35;
            double out0 = glass ? 0 : 0.12, high = top + (glass ? 1.3 : 0.9), low = top - 0.25;
            double full = partWide + (2 * out0), side = (partDeep / 2) + out0 - (Thick / 2);
            Add(x, y - side, full, Thick, low, high, PartRole.Plain);
            Add(x, y + side, full, Thick, low, high, PartRole.Plain);
            double end = (partWide / 2) + out0 - (Thick / 2);
            Add(x - end, y, Thick, partDeep - 0.1, low, high, PartRole.Plain);
            Add(x + end, y, Thick, partDeep - 0.1, low, high, PartRole.Plain);
        }

        void Ledges(double partWide, double partDeep, double x = 0, double? top = null)
        {
            double until = top ?? height;
            if (!near || glass)
            {
                return;
            }

            if (style >= 7 || (!brick && tower))
            {
                // Balconies on the front and back, leaving the corners free.
                double span = partWide * 0.62;
                for (double z = bottom + Floor; z < until - 2; z += Floor)
                {
                    Add(x, -(partDeep / 2) - 0.6, span, 1.2, z - 0.15, z + 0.95, PartRole.Balcony);
                    Add(x, (partDeep / 2) + 0.6, span, 1.2, z - 0.15, z + 0.95, PartRole.Balcony);
                }
            }
            else
            {
                // Stone bands above the first floor and below the roof.
                foreach (double z in (double[])[bottom + Floor, until - Floor])
                {
                    if (z > bottom + 1 && z < until - 1)
                    {
                        Add(x, 0, partWide + 0.5, partDeep + 0.5, z - 0.2, z + 0.15, PartRole.Plain);
                    }
                }
            }
        }

        void Mast(double from) => Add(0, 0, 0.5, 0.5, from, from + (height * 0.16), PartRole.Plain);
    }
}
