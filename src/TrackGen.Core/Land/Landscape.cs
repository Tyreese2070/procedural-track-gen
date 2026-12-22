using TrackGen.Core.Generation;

namespace TrackGen.Core.Land;

/// <summary>Endless rolling hills from a seed. Heights are roughly -1 to 1 before scaling.</summary>
internal sealed class Landscape(int salt)
{
    /// <summary>Draws the number that decides the whole landscape.</summary>
    public static int NewSalt(SeededRandom random) => (int)Math.Floor(random.Next() * 1e9);

    public double Height(double x, double y) =>
        Layer(x / 850, y / 850) + (0.4 * Layer((x / 390) + 40, y / 390)) + (0.1 * Layer(x / 170, (y / 170) + 90));

    private static double Ease(double t) => t * t * t * ((t * ((t * 6) - 15)) + 10);

    private double Layer(double x, double y)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
        double a = Ease(x - i), b = Ease(y - j);
        return Maths.Mix(
            Maths.Mix(Lattice(i, j), Lattice(i + 1, j), a),
            Maths.Mix(Lattice(i, j + 1), Lattice(i + 1, j + 1), a),
            b);
    }

    private double Lattice(int i, int j)
    {
        unchecked
        {
            uint h = (uint)((i * 374761393) ^ (j * 668265263) ^ salt);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h / 4294967296.0 * 2) - 1;
        }
    }
}
