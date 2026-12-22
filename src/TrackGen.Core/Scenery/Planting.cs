using System.Collections.Concurrent;
using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

public enum PlantKind
{
    TallFir,
    Fir,
    YoungFir,
    SmallFir,
    GreatBroadleaf,
    RoundBroadleaf,
    LightBroadleaf,
    Bush,
    WideBush,
}

/// <param name="Kind">Which plant.</param>
/// <param name="X">Metres east.</param>
/// <param name="Y">Metres south.</param>
/// <param name="Z">Height of the ground there.</param>
/// <param name="Height">How tall it stands, in metres.</param>
/// <param name="Turn">Which way it faces, in radians.</param>
/// <param name="Tint">0 to 1: from darker and bluer to lighter and yellower.</param>
/// <param name="Extra">True for plants that can be left out from far away without thinning the woods visibly.</param>
public readonly record struct Plant(PlantKind Kind, float X, float Y, float Z, float Height, float Turn, float Tint, bool Extra);

/// <summary>Plants woods, lone trees and bushes around a circuit. The same track always gets the same plants.</summary>
public sealed class Planting
{
    private const double Spacing = 7.5;
    private const double NearMargin = 480;
    private const double FarSpacing = 26;
    private const double FarMargin = 2200;
    private const double MapMargin = 5200;

    private Planting(ForestMap forest, IReadOnlyList<Plant> plants) => (Forest, Plants) = (forest, plants);

    public ForestMap Forest { get; }

    public IReadOnlyList<Plant> Plants { get; }

    public static Planting Create(Circuit track, TrackCurve curve, GroundModel ground, CrossSection beside, Trackside built, CancellationToken cancel = default)
    {
        var forest = new ForestMap(track, curve, beside, built, MapMargin, cancel);
        var terrain = track.Terrain;

        // How thick the woods are, and how likely lone trees and bushes are in the open.
        var (thick, lone, scrub) = terrain switch
        {
            Terrain.Desert => (0.0, 0.0, 0.03),
            Terrain.Beach => (0.6, 0.002, 0.11),
            Terrain.City => (0.0, 0.05, 0.02),
            _ => (0.92, 0.006, 0.012),
        };
        double x0 = track.X.Min() - NearMargin, x1 = track.X.Max() + NearMargin, y0 = track.Y.Min() - NearMargin, y1 = track.Y.Max() + NearMargin;
        var near = Rows(y0, y1, Spacing, cancel, (row, y, plants) =>
        {
            for (int i = 0; x0 + (i * Spacing) < x1; i++)
            {
                var dice = new Dice(i, row, 1);
                double x = x0 + ((i + dice.Next()) * Spacing), at = y + (dice.Next() * Spacing);
                double cover = forest.At(x, at), roll = dice.Next();
                bool tree = roll < (cover * thick) + (terrain == Terrain.City && cover > 0.3 ? 0 : lone);

                // Bushes gather along the edges of the woods.
                bool bush = !tree && dice.Next() < scrub + (thick * 1.5 * cover * (1 - cover));
                if ((tree || bush) && forest.IsFree(x, at, bush) && ground.Around.PastShore(x, at) < (bush ? -70 : -110))
                {
                    plants.Add(Choose(ref dice, bush, x, at, ground.Height(x, at), forest, terrain, extra: tree && cover > 0.6 && dice.Next() > 0.4));
                }
            }
        });
        double fx0 = x0 - FarMargin, fx1 = x1 + FarMargin;
        var far = Rows(y0 - FarMargin, y1 + FarMargin, FarSpacing, cancel, (row, y, plants) =>
        {
            for (int i = 0; fx0 + (i * FarSpacing) < fx1; i++)
            {
                var dice = new Dice(i, row, 2);
                double x = fx0 + ((i + dice.Next()) * FarSpacing), at = y + (dice.Next() * FarSpacing);
                if ((x > x0 && x < x1 && at > y0 && at < y1) || dice.Next() > forest.At(x, at) * thick / 0.92 || ground.Around.PastShore(x, at) > -110)
                {
                    continue;
                }

                // Seen only from far away, so fewer and larger trees stand in for many. Broad ones hide the gaps best.
                var plant = Choose(ref dice, false, x, at, ground.Around.Height(x, at), forest, terrain, extra: false);
                plants.Add(plant with { Height = plant.Height * 1.25f });
            }
        });
        return new Planting(forest, [.. near, .. far]);
    }

    private static Plant Choose(ref Dice dice, bool bush, double x, double y, double z, ForestMap forest, Terrain terrain, bool extra)
    {
        // Conifers and broadleaf trees keep to their own parts of a wood, with some mixing.
        double conifer = Maths.SmoothStep(((forest.At(x + 3000, y - 2100) - 0.5) * 1.2) + 0.45);
        conifer = terrain switch { Terrain.Beach => 0.95, Terrain.City => 0.1, _ => conifer };
        double pick = dice.Next(), size = dice.Next();
        var (kind, low, high) = bush ? (pick < 0.5 ? PlantKind.Bush : PlantKind.WideBush, 1.3, 3.2)
            : dice.Next() < conifer
                ? pick switch
                {
                    < 0.45 => (PlantKind.TallFir, 17.0, 25.0),
                    < 0.7 => (PlantKind.Fir, 14.0, 20.0),
                    < 0.88 => (PlantKind.YoungFir, 9.0, 16.0),
                    _ => (PlantKind.SmallFir, 6.0, 13.0),
                }
                : pick switch
                {
                    < 0.14 => (PlantKind.GreatBroadleaf, 14.0, 19.0),
                    < 0.55 => (PlantKind.RoundBroadleaf, 9.0, 15.0),
                    _ => (PlantKind.LightBroadleaf, 9.0, 14.0),
                };
        // Wind and drought keep plants low.
        size *= terrain is Terrain.Beach or Terrain.Desert ? 0.5 : 1;
        low *= terrain is Terrain.Beach or Terrain.Desert ? 0.6 : 1;
        return new Plant(kind, (float)x, (float)y, (float)z, (float)Maths.Mix(low, high, size), (float)(dice.Next() * Math.Tau), (float)dice.Next(), extra);
    }

    private static IEnumerable<Plant> Rows(double from, double to, double step, CancellationToken cancel, Action<int, double, List<Plant>> fill)
    {
        int count = (int)Math.Ceiling((to - from) / step);
        var rows = new List<Plant>[count];
        Parallel.ForEach(Partitioner.Create(0, count, 8), new ParallelOptions { CancellationToken = cancel }, range =>
        {
            for (int j = range.Item1; j < range.Item2; j++)
            {
                fill(j, from + (j * step), rows[j] = []);
            }
        });
        return rows.SelectMany(r => r);
    }
}
