namespace TrackGen.Core.Vehicle;

/// <summary>
/// What the car can do, shared by the drivable car and the lap estimate. Forces are per kilogram of car (m/s²).
/// Grip was fitted to public telemetry of a real F1 qualifying lap: about 2.5 g in the slowest corners, 4 g at
/// 175 km/h, 5 g at 215 km/h and 6.5 g at 295 km/h.
/// </summary>
internal static class CarData
{
    public const double Downforce = 0.0048;
    public const double Drag = 0.0012;
    public const double Power = 940;
    public const double BrakePower = 55;

    // Tyres grip less, for each unit of load, as they are pressed harder.
    private const double LightGrip = 2.1;
    private const double LoadLoss = 0.168;
    private const double LeastGrip = 1.2;

    /// <summary>Grip for each unit of load, where load is what presses the car down.</summary>
    public static double Friction(double load) =>
        Math.Max(LeastGrip, LightGrip - (LoadLoss * Math.Max(0, (load / Maths.Gravity) - 1)));

    /// <summary>Hardest possible cornering at a speed. Crests (negative curvature) make the car lighter.</summary>
    public static double Cornering(double speed, double verticalCurvature = 0)
    {
        double load = Math.Max(0.35 * Maths.Gravity, Maths.Gravity + ((Downforce + verticalCurvature) * speed * speed));
        return load * Friction(load);
    }
}
