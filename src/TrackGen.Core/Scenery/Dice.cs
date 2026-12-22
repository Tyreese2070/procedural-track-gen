namespace TrackGen.Core.Scenery;

/// <summary>Random numbers fixed to a place in a grid, so the order of the work never matters.</summary>
internal struct Dice(int i, int j, int salt)
{
    private uint _state = unchecked((uint)((i * 374761393) ^ (j * 668265263) ^ (salt * 1274126177)));

    public double Next()
    {
        unchecked
        {
            _state += 0x9E3779B9;
            uint h = _state;
            h = (h ^ (h >> 16)) * 0x21F0AAAD;
            h = (h ^ (h >> 15)) * 0x735A2D97;
            return (h ^ (h >> 15)) / 4294967296.0;
        }
    }
}
