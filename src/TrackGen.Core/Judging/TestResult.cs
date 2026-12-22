using System.Text.Json;
using System.Text.Json.Serialization;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Judging;

public enum IncidentKind
{
    /// <summary>All four wheels left the road, so the lap does not count.</summary>
    TrackLimits,
    Barrier,
    Spin,

    /// <summary>The driver had the car put back, restarted or stopped.</summary>
    GaveUp,
}

/// <summary>Something that went wrong on a lap.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Distance">Metres from the start line.</param>
/// <param name="Corner">The nearest corner.</param>
/// <param name="Speed">km/h when it began.</param>
/// <param name="Seconds">How long it lasted.</param>
/// <param name="Side">1 for the driver's right, -1 for the left.</param>
public sealed record Incident(IncidentKind Kind, double Distance, int Corner, double Speed, double Seconds, int Side);

/// <summary>What the driver did, every <see cref="LapRecorder.TraceStep"/> metres from the start line.</summary>
/// <param name="Time">Seconds since the lap began.</param>
/// <param name="Speed">km/h.</param>
/// <param name="Throttle">0 to 1.</param>
/// <param name="Brake">0 to 1.</param>
/// <param name="Steer">Front wheel angle in radians.</param>
/// <param name="Offset">Metres from the centreline. Positive is to the right.</param>
/// <param name="Gear">Gear in use.</param>
public sealed record LapTrace(double[] Time, double[] Speed, double[] Throttle, double[] Brake, double[] Steer, double[] Offset, int[] Gear);

/// <summary>One lap, finished or not.</summary>
/// <param name="Finished">False when it was given up.</param>
/// <param name="Valid">Finished without breaking track limits.</param>
/// <param name="FromRest">Began from a standing start on the grid, so it is slower than a flying lap.</param>
/// <param name="Time">Seconds.</param>
/// <param name="Sectors">Seconds for each sector.</param>
/// <param name="Incidents">What went wrong, in order.</param>
/// <param name="Trace">What the driver did.</param>
public sealed record RecordedLap(bool Finished, bool Valid, bool FromRest, double Time, double[] Sectors, Incident[] Incidents, LapTrace Trace);

/// <summary>A spot the driver marked while driving.</summary>
public sealed record Mark(bool Liked, double Distance, int Corner, double Speed);

/// <summary>What the driver thought.</summary>
/// <param name="Score">1 to 5.</param>
/// <param name="DriveAgain">Would they choose to drive it again?</param>
/// <param name="Tags">Reasons that were ticked.</param>
/// <param name="BestCorner">Corner number, or null.</param>
/// <param name="WorstCorner">Corner number, or null.</param>
/// <param name="Note">Anything else.</param>
public sealed record Rating(int Score, bool DriveAgain, string[] Tags, int? BestCorner, int? WorstCorner, string Note);

/// <summary>What the generator expected of a corner, to compare with what happened.</summary>
public sealed record ExpectedCorner(int Number, CornerModule Module, double Start, double End, double Angle, double Radius, double ApproachSpeed, double MinSpeed);

/// <summary>What the generator expected of the whole track.</summary>
public sealed record Expected(string Name, int GeneratorVersion, double Length, double StartLine, double LapTime, double LongestStraight, double HeightChange, ExpectedCorner[] Corners)
{
    /// <summary>Corner distances are from the start line, speeds in km/h and angles in degrees.</summary>
    public static Expected From(Circuit t)
    {
        double Along(double at) => Math.Round(LapRecorder.Wrap(at - t.StartLine, t.Length), 1);
        return new(
            t.Name, t.GeneratorVersion, t.Length, t.StartLine, t.LapTime, t.LongestStraight, t.HeightChange,
            [.. t.Corners.Select(c => new ExpectedCorner(c.Number, c.Module, Along(c.Start), Along(c.End),
                Math.Round(c.Angle * 180 / Math.PI, 1), Math.Round(c.Radius, 1), Math.Round(c.ApproachSpeed * 3.6, 1), Math.Round(c.MinSpeed * 3.6, 1)))]);
    }
}

/// <summary>Everything known about one test track. Never changes: each addition gives a new copy, so saving can happen in the background.</summary>
public sealed record TestResult(int Round, int Number, string Seed, TrackWeights Weights)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public Terrain Terrain { get; init; }

    public Expected? Expected { get; init; }

    public RecordedLap[] Laps { get; init; } = [];

    public Mark[] Marks { get; init; } = [];

    public Rating? Rating { get; init; }

    [JsonIgnore]
    public int CleanLaps => Laps.Count(l => l.Valid);

    [JsonIgnore]
    public double? BestTime => CleanLaps > 0 ? Laps.Where(l => l.Valid).Min(l => l.Time) : null;

    [JsonIgnore]
    public int TrackLimits => Laps.Sum(l => l.Incidents.Count(i => i.Kind == IncidentKind.TrackLimits));

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="InvalidDataException">The text is damaged.</exception>
    public static TestResult FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<TestResult>(json, Options) is { Weights: not null, Laps: not null, Marks: not null } result
                ? result
                : throw new InvalidDataException("The result is incomplete.");
        }
        catch (JsonException problem)
        {
            throw new InvalidDataException("The result is damaged.", problem);
        }
    }
}
