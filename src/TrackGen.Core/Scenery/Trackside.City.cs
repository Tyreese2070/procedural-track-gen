using TrackGen.Core.Land;

namespace TrackGen.Core.Scenery;

/// <summary>Streets of buildings around the circuit, for the city terrain.</summary>
public sealed partial class Trackside
{
    /// <summary>Streets run between square blocks of this size. The land shader draws the same grid.</summary>
    public const double CityBlock = 84;

    private const double StreetHalf = 8;

    private void AddCity()
    {
        const double Margin = 1500, Near = 170;
        if (_track.Terrain != Terrain.City)
        {
            return;
        }

        var built = new Woods(_track);
        int i0 = (int)Math.Floor((_track.X.Min() - Margin) / CityBlock), i1 = (int)Math.Ceiling((_track.X.Max() + Margin) / CityBlock);
        int j0 = (int)Math.Floor((_track.Y.Min() - Margin) / CityBlock), j1 = (int)Math.Ceiling((_track.Y.Max() + Margin) / CityBlock);
        for (int j = j0; j < j1; j++)
        {
            for (int i = i0; i < i1; i++)
            {
                var dice = new Dice(i, j, 5);

                // Tall in the middle of each built-up part, and each block either one big building or four smaller ones.
                double centre = built.At((i + 0.5) * CityBlock, (j + 0.5) * CityBlock);
                double tall = Maths.SmoothStep((built.At(((i + 0.5) * CityBlock * 0.45) + 7000, (j + 0.5) * CityBlock * 0.45) - 0.35) / 0.6);
                bool whole = dice.Next() < 0.22;
                double lot = (CityBlock - (2 * StreetHalf)) / (whole ? 1 : 2);
                for (int k = 0; k < (whole ? 1 : 4); k++)
                {
                    double x = (i * CityBlock) + StreetHalf + (lot * ((k % 2) + 0.5)), y = (j * CityBlock) + StreetHalf + (lot * ((k / 2) + 0.5));
                    double wide = lot * Maths.Mix(0.68, 0.9, dice.Next()), deep = lot * Maths.Mix(0.68, 0.9, dice.Next());
                    double height = BuildingParts.Floor * Math.Round(Maths.Mix(3, 9, dice.Next()) + (tall * 26 * dice.Next() * dice.Next()));
                    int style = (int)(dice.Next() * BuildingParts.Styles);
                    if (centre < 0.6 || dice.Next() < 0.08)
                    {
                        continue;
                    }

                    var block = new Prop(PropKind.Building, x, y - (deep / 2), 0, 0, 1) { ScaleX = wide, ScaleY = deep, Variant = style };
                    double away = Enumerable.Range(0, _track.Count / 6).Min(n => Maths.Hypot(_track.X[n * 6] - x, _track.Y[n * 6] - y));
                    double low = ((double[])[-0.5, 0.5]).Min(a => Math.Min(GroundAt(block.At(a, 0)), GroundAt(block.At(a, 1))));
                    block = block with { Z = low - 0.5, ScaleZ = height };
                    if (away > Near || (away > 45 && _plot.Fits(block with { Z = low + 6 }, 16, 7)))
                    {
                        _plot.Take(block);
                        _props.AddRange(BuildingParts.Create(block, height, style, away < 330, ref dice));
                    }
                }
            }
        }

        double GroundAt((double X, double Y) at) => _plot.Height(at.X, at.Y);
    }
}
