using System.Text;

namespace TrackGen.Core.Generation;

/// <summary>
/// Repeatable random numbers from a text seed. Gives exactly the same sequence as
/// <c>makeRng</c> in the browser concept.
/// </summary>
public sealed class SeededRandom
{
    private uint _state;

    public SeededRandom(string seed)
    {
        uint h = 1779033703;
        foreach (Rune rune in seed.EnumerateRunes())
        {
            h = unchecked((h ^ (uint)rune.Value) * 3432918353);
            h = (h << 13) | (h >> 19);
        }

        _state = h;
    }

    /// <summary>A number from 0 up to, but not including, 1.</summary>
    public double Next()
    {
        unchecked
        {
            _state += 0x6d2b79f5;
            uint t = (_state ^ (_state >> 15)) * (1 | _state);
            t = (t + ((t ^ (t >> 7)) * (61 | t))) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    public double Range(double min, double max) => min + ((max - min) * Next());

    /// <summary>A whole number from min to max, both included.</summary>
    public int Int(int min, int max) => min + (int)Math.Floor(Next() * (max - min + 1));

    public T Pick<T>(IReadOnlyList<T> items) => items[(int)Math.Floor(Next() * items.Count)];

    public void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = (int)Math.Floor(Next() * (i + 1));
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
