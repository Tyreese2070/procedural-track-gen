using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

/// <summary>Where the woods are, from 0 to 1 at any spot. In a city, the same shapes are the built-up parts.</summary>
internal sealed class Woods
{
    private readonly Landscape _shapes;
    private readonly Terrain _terrain;

    public Woods(Circuit track)
    {
        int salt = 17;
        foreach (char c in track.Seed.Length > 0 ? track.Seed : track.Name)
        {
            salt = unchecked((salt * 31) + c); // the same on every computer, unlike GetHashCode
        }

        (_shapes, _terrain) = (new Landscape(salt), track.Terrain);
    }

    public double At(double x, double y)
    {
        // Woods of a few hundred metres, with ragged edges and clearings.
        double shape = _shapes.Height(x * 1.9, y * 1.9) + (0.35 * _shapes.Height((x * 7) + 900, y * 7));
        return _terrain switch
        {
            Terrain.Desert => 0,
            Terrain.Beach => Maths.SmoothStep((shape - 0.22) / 0.3),
            Terrain.City => Maths.SmoothStep((shape + 0.38) / 0.12),
            _ => Maths.SmoothStep((shape + 0.12) / 0.3),
        };
    }
}
