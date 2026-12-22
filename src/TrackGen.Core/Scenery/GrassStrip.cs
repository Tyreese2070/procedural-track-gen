using TrackGen.Core.Land;
using TrackGen.Core.Meshing;

namespace TrackGen.Core.Scenery;

/// <param name="X">Metres east.</param>
/// <param name="Y">Metres south.</param>
/// <param name="Z">Height of the ground there.</param>
/// <param name="Size">1 for ordinary mown grass, more where it grows taller.</param>
/// <param name="Turn">Which way it faces, in radians.</param>
public readonly record struct Tuft(float X, float Y, float Z, float Size, float Turn);

/// <summary>Tufts of grass beside the road. Worked out a short stretch at a time, only where someone is looking.</summary>
public static class GrassStrip
{
    public const double Length = 25;
    private const double PerSquareMetre = 7;
    private const double Widest = 11;

    public static int Count(TrackModel model) => (int)Math.Ceiling(model.Track.Length / Length);

    /// <param name="model">The track.</param>
    /// <param name="number">Which stretch of the lap, counted from 0.</param>
    /// <param name="side">1 for the driver's right, -1 for the left.</param>
    public static List<Tuft> Plant(TrackModel model, int number, int side)
    {
        var random = new Random((number * 2) + (side > 0 ? 1 : 0));
        double from = number * Length, to = Math.Min(from + Length, model.Track.Length);
        var tufts = new List<Tuft>();
        for (int i = 0; i < (to - from) * Widest * PerSquareMetre; i++)
        {
            // Thickest near the road, where you see it best.
            double s = Maths.Mix(from, to, random.NextDouble()), past = 0.22 + (Math.Pow(random.NextDouble(), 1.4) * Widest);
            float size = (float)Maths.Mix(0.7, 1.3, random.NextDouble()), turn = (float)(random.NextDouble() * Math.Tau);
            var p = model.Curve.At(s);
            double half = side > 0 ? p.WidthRight : p.WidthLeft, across = side * (half + past);
            var zones = model.Beside.Zones(s, side);
            if (past >= model.Beside.Reach(s, side)
                || model.Beside.KindAt(s, side, past, half + past) != SurfaceKind.Grass
                || past < zones.Kerb + 0.2
                || (zones.To > zones.From && past > zones.From - 0.12 && past < zones.To + 0.12))
            {
                continue;
            }

            // Mowers cannot reach right up to gravel, kerbs and the barrier.
            double wall = model.Curve.Read((side > 0 ? model.Track.Right : model.Track.Left).Wall, s) - half;
            bool missed = Math.Abs(past - wall) < 0.7 || (zones.To > zones.From && (Math.Abs(past - zones.From) < 0.4 || Math.Abs(past - zones.To) < 0.4));
            tufts.Add(new Tuft(
                (float)(p.X + (p.NormalX * across)),
                (float)(p.Y + (p.NormalY * across)),
                (float)model.Beside.HeightBeyond(p, s, side, past),
                missed ? size * 1.7f : size,
                turn));
        }

        return tufts;
    }
}
