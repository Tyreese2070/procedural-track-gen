namespace TrackGen.Core.Track;

/// <summary>What lies beyond one edge of the road, per sample along the lap. All in metres.</summary>
public sealed class TrackSide
{
    /// <summary>Wall distances above this mean there is no wall.</summary>
    public const double NoWall = 500;

    /// <summary>Grass between the kerb and a gravel trap.</summary>
    public const double GravelGap = 2;

    internal TrackSide(int count)
    {
        (Kerb, KerbHeight, Runoff, Tarmac, Wall) =
            (new double[count], new double[count], new double[count], new double[count], new double[count]);
        Array.Fill(Wall, NoWall * 1000);
    }

    /// <summary>Kerb width.</summary>
    public double[] Kerb { get; }

    public double[] KerbHeight { get; }

    /// <summary>Width of the gravel or tarmac beyond the kerb.</summary>
    public double[] Runoff { get; }

    /// <summary>1 where the runoff is tarmac, 0 where it is gravel.</summary>
    public double[] Tarmac { get; }

    /// <summary>Distance of the barrier from the centreline.</summary>
    public double[] Wall { get; }

    internal double[][] All => [Kerb, KerbHeight, Runoff, Tarmac, Wall];
}

/// <summary>A pit lane beside the start straight: it leaves the road, runs along it, and joins again.</summary>
/// <param name="Side">1 on the driver's right, -1 on the left.</param>
/// <param name="Start">Distance along the lap where it starts to leave the road.</param>
/// <param name="End">Distance along the lap where it has joined again.</param>
/// <param name="Offset">Distance from the centreline of the road to the middle of the lane.</param>
public sealed record PitLane(int Side, double Start, double End, double Offset)
{
    public const double HalfWidth = 3.5;
    public const double Ramp = 100;
    public const double SpeedLimit = 80 / 3.6;

    /// <summary>Distance of the pit wall from the middle of the lane, towards the road.</summary>
    public const double WallGap = 6.5;

    /// <summary>True on the straight part, where the speed limit applies and the pit wall stands.</summary>
    public bool Limited(double distance) => distance > Start + Ramp && distance < End - Ramp;

    /// <summary>True where garages may stand, with tarmac up to their doors.</summary>
    public bool HasGarage(double distance) => distance > Start + Ramp + 10 && distance < End - Ramp - 10;

    /// <summary>Distance from the centreline to the middle of the lane, or null where there is no lane.</summary>
    public double? At(double distance)
    {
        if (distance <= Start || distance >= End)
        {
            return null;
        }

        double away = Maths.SmoothStep((distance - Start) / Ramp) * Maths.SmoothStep((End - distance) / Ramp);
        return Maths.Mix((Circuit.DefaultWidth / 2) - HalfWidth, Offset, away);
    }
}
