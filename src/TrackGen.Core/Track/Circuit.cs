using TrackGen.Core.Editing;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;

namespace TrackGen.Core.Track;

/// <summary>A corner on the finished lap. Distances are metres from the start of the lap, speeds are m/s.</summary>
public sealed class CornerInfo
{
    public int Number { get; set; }

    public string? Name { get; init; }

    public double Start { get; init; }

    public double End { get; init; }

    /// <summary>Turning angle in radians. Positive turns right.</summary>
    public double Angle { get; set; }

    public double Radius { get; init; }

    public CornerModule Module { get; init; }

    /// <summary>Road width asked for by hand, in metres.</summary>
    public double? Width { get; init; }

    /// <summary>Lean asked for by hand, in degrees towards the inside.</summary>
    public double? Bank { get; init; }

    public double ApproachSpeed { get; set; }

    public double MinSpeed { get; set; }

    public int ApexIndex { get; set; }

    public bool OvertakingSpot { get; set; }
}

/// <summary>
/// A circuit sampled about every 4 metres along its centreline.
/// Metres, radians and m/s. X points east, Y points south and Z points up, so a positive turn is a right-hander.
/// </summary>
public sealed class Circuit
{
    public const double SampleSpacing = 4;
    public const double DefaultWidth = 14;

    private Crossing? _crossing;
    private bool _lookedForCrossing;

    internal Circuit(int count, double spacing, double length, List<CornerInfo> corners)
    {
        Count = count;
        Spacing = spacing;
        Length = length;
        Corners = corners;
        (X, Y, Curvature) = (new double[count], new double[count], new double[count]);
        (NormalX, NormalY) = (new double[count], new double[count]);
        (Z, Grade, VerticalCurvature) = (new double[count], new double[count], new double[count]);
        (LineOffset, LineX, LineY) = (new double[count], new double[count], new double[count]);
        (LineCurvature, LineStep) = (new double[count], new double[count]);
        (Speed, Acceleration) = (new double[count], new double[count]);
        Bank = new double[count];
        (Right, Left) = (new TrackSide(count), new TrackSide(count));
        (WidthRight, WidthLeft) = (new double[count], new double[count]);
        Array.Fill(WidthRight, DefaultWidth / 2);
        Array.Fill(WidthLeft, DefaultWidth / 2);
    }

    public int Count { get; }

    public double Spacing { get; }

    public double Length { get; }

    public IReadOnlyList<CornerInfo> Corners { get; }

    /// <summary>The editable layout this came from. Empty for surveyed circuits.</summary>
    public IReadOnlyList<LayoutElement> Elements { get; internal set; } = [];

    /// <summary>What an edited track was built from. Null for tracks that were never edited.</summary>
    public TrackDesign? Design { get; internal set; }

    public string Name { get; internal set; } = "";

    public string Seed { get; internal set; } = "";

    public TrackWeights? Weights { get; internal set; }

    /// <summary>Set when the requested number of corners did not fit, to the number aimed for instead.</summary>
    public int? RelaxedCorners { get; internal set; }

    public double[] X { get; }

    public double[] Y { get; }

    public double[] Z { get; }

    public double[] Curvature { get; }

    /// <summary>Unit vector pointing to the driver's right.</summary>
    public double[] NormalX { get; }

    public double[] NormalY { get; }

    public double[] WidthRight { get; }

    public double[] WidthLeft { get; }

    /// <summary>Sideways slope of the road. Positive leans down to the driver's right.</summary>
    public double[] Bank { get; }

    /// <summary>What lies beyond the right edge of the road.</summary>
    public TrackSide Right { get; }

    public TrackSide Left { get; }

    /// <summary>The pit lane, or null if there is none.</summary>
    public PitLane? Pit { get; internal set; }

    /// <summary>Uphill slope: 0.1 climbs 1 metre in 10.</summary>
    public double[] Grade { get; }

    public double[] VerticalCurvature { get; }

    /// <summary>Racing line distance from the centreline. Positive is to the right.</summary>
    public double[] LineOffset { get; }

    public double[] LineX { get; }

    public double[] LineY { get; }

    public double[] LineCurvature { get; }

    public double[] LineStep { get; }

    public double[] Speed { get; }

    public double[] Acceleration { get; }

    /// <summary>1 for clockwise, -1 for anticlockwise.</summary>
    public int Direction { get; internal set; } = 1;

    public double StartStraight { get; internal set; }

    /// <summary>Distance along the lap of the start line.</summary>
    public double StartLine { get; internal set; }

    public double LapTime { get; internal set; }

    public double TopSpeed { get; internal set; }

    public double AverageSpeed => Length / LapTime;

    public double LongestStraight { get; internal set; }

    public int OvertakingSpots { get; internal set; }

    public double HeightChange { get; internal set; }

    public double SteepestClimb { get; internal set; }

    public double SteepestDrop { get; internal set; }

    /// <summary>Average depth of digging and filling along the road, in metres.</summary>
    public double Earthworks { get; internal set; }

    /// <summary>The generator version that made this. 0 for surveyed circuits.</summary>
    public int GeneratorVersion { get; internal set; }

    /// <summary>The generated hills, or null for surveyed circuits.</summary>
    public LandShape? Land { get; internal set; }

    /// <summary>What surrounds the circuit. Only changes what is seen, never the road.</summary>
    public Terrain Terrain { get; set; }

    /// <summary>Untouched land height at any point, on the same scale as <see cref="Z"/>.</summary>
    public Func<double, double, double> NaturalGround { get; internal set; } = (_, _) => 0;

    /// <summary>Within this distance of the centreline the land is shaped to meet the road.</summary>
    public double GroundFlatDistance { get; internal set; } = 50;

    /// <summary>Over this further distance the land returns to its natural height.</summary>
    public double GroundBlendDistance { get; internal set; } = 230;

    /// <summary>True where the road is carried by the bridge.</summary>
    /// <param name="distance">Metres along the lap.</param>
    /// <param name="beyond">Metres to add at both ends of the bridge.</param>
    internal bool OnBridge(double distance, double beyond = 0) =>
        Bridge is { } b && Math.Abs(distance - (Math.Floor(distance / Length) * Length) - b.Upper) < Crossing!.HalfSpan + beyond;

    internal double Drift { get; set; }

    internal bool IsFigureOfEight => Crossing.IsFigureOfEight(Curvature.Sum() * Spacing);

    /// <summary>Where the lap passes over itself, or null for a lap that never does.</summary>
    public Crossing? Crossing
    {
        get
        {
            if (!_lookedForCrossing)
            {
                (_crossing, _lookedForCrossing) = (IsFigureOfEight ? Crossing.Find(X, Y, Spacing) : null, true);
            }

            return _crossing;
        }
    }

    /// <summary>Where the upper and lower road pass the bridge, or null when there is none. Needs finished heights.</summary>
    public (double Upper, double Lower)? Bridge
    {
        get
        {
            if (Crossing is not { } c)
            {
                return null;
            }

            double At(double s) => Z[Maths.Wrap(Maths.Round(s / Spacing), Count)];
            return At(c.First) > At(c.Second) ? (c.First, c.Second) : (c.Second, c.First);
        }
    }


    internal void UpdateNormals()
    {
        for (int i = 0; i < Count; i++)
        {
            int a = i == 0 ? Count - 1 : i - 1, b = i == Count - 1 ? 0 : i + 1;
            double dx = X[b] - X[a], dy = Y[b] - Y[a], d = Maths.Hypot(dx, dy);
            NormalX[i] = -dy / d;
            NormalY[i] = dx / d;
        }
    }

    internal void UpdateVerticalCurvature()
    {
        for (int i = 0; i < Count; i++)
        {
            VerticalCurvature[i] = (Grade[i] - Grade[i == 0 ? Count - 1 : i - 1]) / Spacing;
        }
    }

    internal void UpdateHeightStats()
    {
        HeightChange = Z.Max() - Z.Min();
        SteepestClimb = Grade.Max();
        SteepestDrop = Grade.Min();
    }
}
