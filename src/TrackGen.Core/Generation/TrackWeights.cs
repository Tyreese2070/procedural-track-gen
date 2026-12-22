namespace TrackGen.Core.Generation;

/// <summary>The sliders. Together with the seed, these are the only things that shape a circuit.</summary>
/// <param name="Length">Lap length in kilometres.</param>
/// <param name="Corners">Number of corners to aim for.</param>
/// <param name="Speed">0 is technical, 100 is fast.</param>
/// <param name="Straights">0 is short, 100 is long.</param>
/// <param name="Elevation">0 is flat, 100 is hilly.</param>
/// <param name="Feature">Something special to build in.</param>
public sealed record TrackWeights(
    double Length = 5.4,
    int Corners = 15,
    double Speed = 50,
    double Straights = 50,
    double Elevation = 50,
    TrackFeature Feature = TrackFeature.None)
{
    public const double MinLength = 3.5;
    public const double MaxLength = 7;
    public const int MinCorners = 9;
    public const int MaxCorners = 20;

    /// <summary>Longest straight to aim for, in metres: about 11% of the lap up to 24%.</summary>
    public double LongestStraightTarget =>
        Math.Max(560, Math.Min(1700, Length * 1000 * Maths.Mix(0.11, 0.24, Straights / 100)));

    public TrackWeights Clamped() => new(
        Math.Clamp(Length, MinLength, MaxLength),
        Math.Clamp(Corners, MinCorners, MaxCorners),
        Math.Clamp(Speed, 0, 100),
        Math.Clamp(Straights, 0, 100),
        Math.Clamp(Elevation, 0, 100),
        Enum.IsDefined(Feature) ? Feature : TrackFeature.None);

    /// <summary>Lets the seed choose when the feature is a surprise.</summary>
    internal TrackWeights Decided(string seed) => Feature != TrackFeature.Surprise
        ? this
        : this with { Feature = (TrackFeature)new SeededRandom("feature:" + seed).Int(1, (int)TrackFeature.Surprise - 1) };
}
