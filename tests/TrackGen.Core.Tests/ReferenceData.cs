using System.Text.Json;
using TrackGen.Core.Generation;

namespace TrackGen.Core.Tests;

/// <summary>Results saved from the browser concept by tools/export-reference.js.</summary>
public sealed record ReferenceData(
    double[][] Heights, ReferenceData.StepCase[] Steps, ReferenceData.TrackCase[] Tracks, ReferenceData.SpaCase Spa)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static ReferenceData Instance { get; } = JsonSerializer.Deserialize<ReferenceData>(
        File.ReadAllText(PathTo("reference.json")), Options)!;

    public static string PathTo(string file) => Path.Combine(AppContext.BaseDirectory, "Reference", file);

    public sealed record StepCase(
        int Set, int Tries, TrackWeights Weights, JsonElement[][] Composed, JsonElement[][] Closed, double Length, double Drift,
        double[][] Points, double[] Profile, double Earthworks, double LapTime, int Zones, double Longest, double Score);

    public sealed record TrackCase(
        string Seed, TrackWeights Weights, int? Relaxed, double Length, int Corners, double LapTime, double Climb,
        double Earthworks, int Dir, int Zones, double[][] Points);

    public sealed record SpaCase(double Length, double LapTime, double Climb, double SteepUp, double[][] Corners);
}
