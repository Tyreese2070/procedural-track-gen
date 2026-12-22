using TrackGen.Core.Land;

namespace TrackGen.Core.Vehicle;

/// <summary>How each surface treats a tyre.</summary>
internal static class SurfaceData
{
    /// <summary>Share of the road's grip.</summary>
    /// <param name="kind">What the tyre is on.</param>
    /// <param name="kerbHeight">Kerbs unsettle the car more the taller they are.</param>
    public static double Grip(SurfaceKind kind, double kerbHeight) => kind switch
    {
        SurfaceKind.Kerb => Maths.Mix(0.97, 0.78, Maths.SmoothStep((kerbHeight - 0.03) / 0.06)),
        SurfaceKind.Tarmac => 0.92,
        SurfaceKind.Grass => 0.5,
        SurfaceKind.Gravel => 0.45,
        _ => 1,
    };

    /// <summary>Slowing force per kilogram on a car with all its wheels here. Gravel piles up more the faster you go in.</summary>
    public static double Drag(SurfaceKind kind, double speed) => kind switch
    {
        SurfaceKind.Grass => 3.5,
        SurfaceKind.Gravel => Math.Min(12, 0.8 + (0.25 * speed)),
        SurfaceKind.Tarmac => 0.3,
        _ => 0,
    };
}
