using TrackGen.Core.Generation;

namespace TrackGen.Core.Judging;

/// <summary>One track to try.</summary>
public sealed record TestTrack(int Number, string Seed, TrackWeights Weights);

/// <summary>
/// The fixed set of tracks to drive and rate. It mixes ordinary settings, the ends of the sliders and each special
/// feature, so patterns in the ratings can be traced back to a setting.
/// </summary>
public static class TrackTest
{
    /// <summary>Goes up when the set changes, so results from different sets never mix.</summary>
    public const int Round = 1;

    /// <summary>Clean laps that are enough to judge a track by.</summary>
    public const int LapsWanted = 3;

    public static IReadOnlyList<TestTrack> Tracks { get; } =
    [
        .. new TrackWeights[]
        {
            new(5.4, 15, 50, 50, 50),
            new(4.0, 12, 25, 30, 30),
            new(6.5, 16, 75, 70, 60),
            new(5.2, 14, 50, 40, 60, TrackFeature.Crossover),
            new(5.0, 17, 40, 35, 0),
            new(5.6, 15, 60, 50, 50, TrackFeature.BankedCorner),
            new(5.4, 15, 50, 50, 50),
            new(4.6, 13, 45, 55, 90, TrackFeature.Corkscrew),
            new(7.0, 20, 50, 50, 70),
            new(5.8, 13, 60, 95, 20),
            new(5.2, 15, 55, 45, 50, TrackFeature.LongCorner),
            new(5.0, 14, 50, 60, 40, TrackFeature.OpeningCorner),
        }.Select((w, i) => new TestTrack(i + 1, $"test-{Round}-{i + 1}", w)),
    ];

    public static IReadOnlyList<string> GoodTags { get; } =
        ["Great flow", "Good variety", "Fun braking", "Good hills", "A corner to remember", "Rewards risk"];

    public static IReadOnlyList<string> BadTags { get; } =
        ["Boring straights", "Corners feel the same", "Awkward corner", "Corners too close", "Blind crest", "Too slow and twisty",
            "Too easy", "Track too narrow", "Unfair kerbs or runoff"];
}
