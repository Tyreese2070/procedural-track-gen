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

/// <summary>
/// A pit lane beside the start straight: it leaves the road, runs along it, and joins again. Where there is room it
/// leaves before the last corner and joins after the first, round the inside of both.
/// </summary>
/// <param name="Side">1 on the driver's right, -1 on the left.</param>
/// <param name="Start">Distance along the lap where it starts to leave the road. Negative when that is before the start straight.</param>
/// <param name="End">Distance along the lap where it has joined again.</param>
/// <param name="Offset">Distance from the centreline of the road to the middle of the lane, beside the garages.</param>
/// <param name="StraightFrom">Where the speed limit and the pit wall begin. Null in older files.</param>
/// <param name="StraightTo">Where they end.</param>
/// <param name="Lap">Length of the lap.</param>
public sealed record PitLane(
    int Side, double Start, double End, double Offset, double? StraightFrom = null, double? StraightTo = null, double Lap = 0)
{
    public const double HalfWidth = 3.5;
    public const double Ramp = 100;
    public const double SpeedLimit = 80 / 3.6;

    /// <summary>Distance of the pit wall from the middle of the lane, towards the road.</summary>
    public const double WallGap = 6.5;

    /// <summary>Offset where the lane goes round a corner, closer to the road than beside the garages.</summary>
    internal const double CornerOffset = 15;

    private const double Shift = 45; // metres to move between the two offsets
    private const double Merged = (Circuit.DefaultWidth / 2) - HalfWidth;

    /// <summary>Start of the part with a speed limit and a pit wall.</summary>
    public double From => StraightFrom ?? Start + Ramp;

    /// <summary>End of the part with a speed limit and a pit wall.</summary>
    public double To => StraightTo ?? End - Ramp;

    /// <summary>The lane leaves the road before the last corner.</summary>
    public bool StartsBeforeLastCorner => Start < 0;

    /// <summary>The lane joins the road after the first corner.</summary>
    public bool EndsAfterFirstCorner => End - To > Ramp + 1;

    /// <summary>True on the straight part, where the speed limit applies and the pit wall stands.</summary>
    public bool Limited(double distance) => Place(distance) is var d && d > From && d < To;

    /// <summary>True where garages may stand, with tarmac up to their doors.</summary>
    public bool HasGarage(double distance) => Place(distance) is var d && d > From + 10 && d < To - 10;

    /// <summary>Distance from the centreline to the middle of the lane, or null where there is no lane.</summary>
    public double? At(double distance)
    {
        double d = Place(distance);
        return d <= Start || d >= End ? null : Math.Min(Away(d - Start, From - Start), Away(End - d, End - To));
    }

    /// <summary>The same place, counted from the start straight, so the end of a lap is negative.</summary>
    private double Place(double distance) => distance > End && Start < 0 && distance - Lap > Start ? distance - Lap : distance;

    /// <param name="gone">Metres from this end of the lane.</param>
    /// <param name="straight">Metres from this end to the straight part.</param>
    private double Away(double gone, double straight)
    {
        double wanted = straight > Ramp + 1 ? Maths.Mix(CornerOffset, Offset, Maths.SmoothStep((gone - straight + Shift) / Shift)) : Offset;
        return Maths.Mix(Merged, wanted, Maths.SmoothStep(gone / Ramp));
    }
}
