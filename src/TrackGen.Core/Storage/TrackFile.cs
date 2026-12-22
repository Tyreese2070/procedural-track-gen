using System.Text.Json;
using System.Text.Json.Serialization;
using TrackGen.Core.Editing;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Line;
using TrackGen.Core.Track;

namespace TrackGen.Core.Storage;

/// <summary>
/// Saves and loads generated tracks. The file holds the finished road and its layout, not just the seed, so later
/// changes to the generator never alter a saved track.
/// </summary>
public static class TrackFile
{
    public const string Extension = ".track";

    /// <summary>Goes up when the file layout changes. Older files must stay readable.</summary>
    public const int FormatVersion = 3;

    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>Surveyed circuits have no generated land, so they cannot be saved.</summary>
    public static bool CanSave(Circuit track) => track.Land is not null && track.Weights is not null;

    /// <summary>Writes to a temporary file first, so a crash can never ruin an existing save.</summary>
    public static void Save(Circuit track, string path)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, ToJson(track));
        File.Move(temporary, path, overwrite: true);
    }

    /// <exception cref="InvalidDataException">The file is damaged, or from a newer version.</exception>
    public static Circuit Load(string path) => FromJson(File.ReadAllText(path));

    public static string ToJson(Circuit t)
    {
        if (t.Land is null || t.Weights is null)
        {
            throw new InvalidOperationException("Only generated tracks can be saved.");
        }

        return JsonSerializer.Serialize(
            new Saved(
                FormatVersion,
                t.GeneratorVersion,
                t.Name,
                t.Seed,
                t.Weights,
                t.RelaxedCorners,
                t.Land,
                t.Direction,
                t.Length,
                t.StartStraight,
                t.StartLine,
                t.Earthworks,
                [.. t.Elements.Select(e => new SavedElement(e.Kind, e.Module, e.Length, e.Angle, e.OriginalAngle, e.Radius, e.MinLength, e.MaxLength))],
                [.. t.Corners.Select(c => new SavedCorner(c.Name, c.Start, c.End, c.Angle, c.Radius, c.Module))],
                new SavedRoad(t.X, t.Y, t.Z, t.Curvature, t.Grade, t.WidthRight, t.WidthLeft),
                new SavedDetail(t.Bank, t.Right.All, t.Left.All, t.Pit),
                t.Design,
                t.Terrain),
            Options);
    }

    /// <exception cref="InvalidDataException">The text is damaged, or from a newer version.</exception>
    public static Circuit FromJson(string json)
    {
        Saved? s;
        try
        {
            s = JsonSerializer.Deserialize<Saved>(json, Options);
        }
        catch (JsonException problem)
        {
            throw new InvalidDataException("This is not a readable track file.", problem);
        }

        if (s is { Format: > FormatVersion })
        {
            throw new InvalidDataException("This track was saved by a newer version of the program.");
        }

        if (s?.Road?.X is not { Length: > 100 } x || s.Land is null || s.Weights is null || s.Corners is null || s.Elements is null
            || !(s.Length > 0) || !s.Road.All.All(list => list?.Length == x.Length && list.All(double.IsFinite)))
        {
            throw new InvalidDataException("This track file is incomplete.");
        }

        if (s.Design is { } design && (design.Corners.IsDefault || design.Corners.Length < 3 || design.Land is null || design.Weights is null
            || design.Corners.Any(c => c is null || c.Points.IsDefaultOrEmpty || !(c.Radius > 0))))
        {
            throw new InvalidDataException("This track file is incomplete.");
        }

        var corners = s.Corners.Select((c, i) => new CornerInfo
        {
            Number = i + 1,
            Name = c.Name,
            Start = c.Start,
            End = c.End,
            Angle = c.Angle,
            Radius = c.Radius,
            Module = c.Module,
        });
        var track = new Circuit(x.Length, s.Length / x.Length, s.Length, [.. corners])
        {
            Name = s.Name,
            Seed = s.Seed,
            Weights = s.Weights,
            RelaxedCorners = s.RelaxedCorners,
            GeneratorVersion = s.Generator,
            Land = s.Land,
            NaturalGround = s.Land.Height,
            Direction = s.Direction,
            StartStraight = s.StartStraight,
            StartLine = s.StartLine,
            Earthworks = s.Earthworks,
            Elements = [.. s.Elements.Select(ToElement)],
            Design = s.Design,
            Terrain = s.Terrain,
        };
        double[][] into = [track.X, track.Y, track.Z, track.Curvature, track.Grade, track.WidthRight, track.WidthLeft];
        foreach (var (from, to) in s.Road.All.Zip(into))
        {
            from.CopyTo(to, 0);
        }

        track.UpdateVerticalCurvature();
        track.UpdateNormals();
        track.UpdateHeightStats();
        LapSimulator.Run(track);
        if (s.Detail is not { } detail)
        {
            TrackDetailer.AddDetails(track, shapeRoad: true); // saved before tracks had any
            return track;
        }

        double[][] saved = [detail.Bank, .. detail.Right, .. detail.Left], target = [track.Bank, .. track.Right.All, .. track.Left.All];
        if (saved.Length != target.Length || !saved.All(list => list?.Length == x.Length && list.All(double.IsFinite)))
        {
            throw new InvalidDataException("This track file is incomplete.");
        }

        foreach (var (from, to) in saved.Zip(target))
        {
            from.CopyTo(to, 0);
        }

        track.Pit = detail.Pit;
        LapSimulator.RunRealCar(track);
        return track;
    }

    private static LayoutElement ToElement(SavedElement e)
    {
        var element = e.Kind switch
        {
            ElementKind.Straight => LayoutElement.Straight(e.Length, e.MinLength, e.MaxLength),
            ElementKind.Bend => LayoutElement.Bend(0, e.Length),
            _ => LayoutElement.Corner(0, e.Radius),
        };
        (element.Angle, element.OriginalAngle, element.Module) = (e.Angle, e.OriginalAngle, e.Module);
        return element;
    }

    private sealed record Saved(
        int Format, int Generator, string Name, string Seed, TrackWeights Weights, int? RelaxedCorners, LandShape Land,
        int Direction, double Length, double StartStraight, double StartLine, double Earthworks,
        SavedElement[] Elements, SavedCorner[] Corners, SavedRoad Road, SavedDetail? Detail = null,
        TrackDesign? Design = null, Terrain Terrain = Terrain.Forest);

    private sealed record SavedElement(
        ElementKind Kind, CornerModule Module, double Length, double Angle, double OriginalAngle, double Radius, double MinLength, double MaxLength);

    private sealed record SavedCorner(string? Name, double Start, double End, double Angle, double Radius, CornerModule Module);

    /// <param name="Right">Kerb, kerb height, runoff, tarmac and wall lists, in the order of <see cref="TrackSide.All"/>.</param>
    private sealed record SavedDetail(double[] Bank, double[][] Right, double[][] Left, PitLane? Pit);

    private sealed record SavedRoad(
        double[] X, double[] Y, double[] Z, double[] Curvature, double[] Grade, double[] WidthRight, double[] WidthLeft)
    {
        [JsonIgnore]
        public double[][] All => [X, Y, Z, Curvature, Grade, WidthRight, WidthLeft];
    }
}
