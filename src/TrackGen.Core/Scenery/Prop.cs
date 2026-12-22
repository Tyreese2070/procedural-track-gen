namespace TrackGen.Core.Scenery;

/// <summary>Everything man-made that stands beside a circuit.</summary>
public enum PropKind
{
    BrakeBoard,
    MarshalPost,
    FlagPanel,
    AdBoard,

    /// <summary>One upright of a gantry or bridge, 1 metre tall before scaling.</summary>
    Upright,

    /// <summary>The span of a gantry or bridge, 1 metre long before scaling.</summary>
    Span,
    StartLights,
    BridgeSign,
    Grandstand,
    GarageBay,
    PitTower,
    Truck,
    Hospitality,

    /// <summary>A box-shaped part of a city building, 1 metre each way before scaling.</summary>
    Building,

    /// <summary>A round part of a city building, 1 metre across and high before scaling.</summary>
    BuildingRound,

    /// <summary>A tiled roof, 1 metre each way before scaling.</summary>
    BuildingRoof,

    /// <summary>A cooling unit on a flat roof.</summary>
    RoofUnit,
}

/// <summary>
/// One object. Its own axes are: x to the side, y from its front to its back, z up. The front of a grandstand faces the
/// road, and the front of a braking board faces the cars coming towards it.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="X">Metres east, at the middle of its front edge.</param>
/// <param name="Y">Metres south.</param>
/// <param name="Z">Height of its foot.</param>
/// <param name="BackX">Unit vector from front to back.</param>
/// <param name="BackY">Unit vector from front to back.</param>
public readonly record struct Prop(PropKind Kind, double X, double Y, double Z, double BackX, double BackY)
{
    public double ScaleX { get; init; } = 1;

    public double ScaleY { get; init; } = 1;

    public double ScaleZ { get; init; } = 1;

    /// <summary>Metres it rises for each metre along its own x, to follow a barrier uphill.</summary>
    public double Slope { get; init; }

    /// <summary>Which advert, number or colour it carries.</summary>
    public int Variant { get; init; }

    /// <summary>True for everything that city buildings are made of.</summary>
    public bool IsCity => Kind is PropKind.Building or PropKind.BuildingRound or PropKind.BuildingRoof or PropKind.RoofUnit;

    /// <summary>Where a point given in the object's own axes ends up.</summary>
    public (double X, double Y) At(double x, double y) =>
        (X + (BackY * x * ScaleX) + (BackX * y * ScaleY), Y - (BackX * x * ScaleX) + (BackY * y * ScaleY));

    /// <summary>Width and depth on the ground, before scaling.</summary>
    public static (double Width, double Depth) Size(PropKind kind) => kind switch
    {
        PropKind.MarshalPost => (2.4, 1.6),
        PropKind.Grandstand => (PropModels.StandWidth, PropModels.StandDepth),
        PropKind.GarageBay => (PropModels.BayWidth, PropModels.BayDepth),
        PropKind.PitTower => (9, 9),
        PropKind.Truck => (2.6, 16),
        PropKind.Hospitality => (14, 9),
        PropKind.Building or PropKind.BuildingRound or PropKind.BuildingRoof => (1, 1),
        PropKind.RoofUnit => (3.2, 2),
        PropKind.AdBoard => (PropModels.BoardWidth, 0.1),
        _ => (0.4, 0.4),
    };
}
