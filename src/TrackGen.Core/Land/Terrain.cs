using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>What surrounds a circuit. It never changes the track itself.</summary>
public enum Terrain
{
    Forest,
    Desert,
    Beach,
    City,
}

/// <summary>The untouched land around a circuit, with whatever its terrain adds: dunes, or a coast on one side.</summary>
public sealed class Surroundings
{
    private const double ShoreStart = 230;
    private const double ShoreWidth = 170;
    private const double Depth = 7;

    private readonly Circuit _track;
    private readonly Landscape _dunes = new(4711);
    private readonly (double X, double Y) _out;
    private readonly double _edge;

    public Surroundings(Circuit track)
    {
        _track = track;
        if (track.Terrain != Terrain.Beach)
        {
            return;
        }

        // The sea lies on the side where the land is lowest already.
        double x0 = track.X.Min(), x1 = track.X.Max(), y0 = track.Y.Min(), y1 = track.Y.Max();
        SeaLevel = track.Z.Min() - 5;
        (_out, _edge) = new[] { ((1.0, 0.0), x1), ((-1.0, 0.0), -x0), ((0.0, 1.0), y1), ((0.0, -1.0), -y0) }.MinBy(side =>
        {
            var ((ox, oy), edge) = side;
            return Enumerable.Range(0, 9).Average(k => track.NaturalGround(
                ox == 0 ? Maths.Mix(x0, x1, k / 8.0) : ox * (edge + 500), oy == 0 ? Maths.Mix(y0, y1, k / 8.0) : oy * (edge + 500)));
        });
    }

    /// <summary>Height of the sea, or null where there is none.</summary>
    public double? SeaLevel { get; }

    public double Height(double x, double y)
    {
        double land = _track.NaturalGround(x, y);
        if (_track.Terrain is Terrain.Desert or Terrain.Beach)
        {
            // Rounded ridges a few metres high.
            double ridge = 1 - Math.Abs(_dunes.Height(x * 5, y * 3.2));
            land += 3.2 * ridge * ridge;
        }

        if (SeaLevel is not { } sea)
        {
            return land;
        }

        double down = Maths.SmoothStep((PastShore(x, y) + (ShoreWidth / 2)) / ShoreWidth);
        return Maths.Mix(Math.Max(land, sea + 2.5), sea - Depth, down);
    }

    /// <summary>Metres beyond the wandering line of the coast. Negative on land.</summary>
    public double PastShore(double x, double y) =>
        SeaLevel is null ? double.NegativeInfinity
            : (x * _out.X) + (y * _out.Y) - _edge - ShoreStart - (70 * _dunes.Height((x * 0.9) + 500, y * 0.9));

    /// <summary>The four corners of the water, starting a little inland, or none without a sea.</summary>
    internal (double X, double Y)[] Water()
    {
        const double Inland = 130, Far = 7000;
        if (SeaLevel is null)
        {
            return [];
        }

        double middle = _out.X == 0 ? _track.X.Average() : _track.Y.Average(), near = _edge + ShoreStart - Inland;
        (double, double) At(double beyond, double along) =>
            _out.X == 0 ? (middle + along, _out.Y * beyond) : (_out.X * beyond, middle + along);
        return [At(near, -Far), At(near, Far), At(near + Far, -Far), At(near + Far, Far)];
    }
}
