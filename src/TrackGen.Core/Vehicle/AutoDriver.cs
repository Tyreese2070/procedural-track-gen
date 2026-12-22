using TrackGen.Core.Track;

namespace TrackGen.Core.Vehicle;

/// <summary>Follows the racing line. Used to check that tracks and cars work without a person driving.</summary>
public sealed class AutoDriver(Circuit track, TrackCurve curve, double pace = 0.93)
{
    public CarInput Drive(Car car)
    {
        var c = car.State;
        double v = Math.Max(c.Speed, 1), at = car.Distance, reach = 6 + (v * 0.3);
        var p = curve.At(at + reach);
        double offset = curve.Read(track.LineOffset, at + reach);
        double dx = p.X + (p.NormalX * offset) - c.X, dy = p.Y + (p.NormalY * offset) - c.Y;
        double right = (dy * Math.Cos(c.Heading)) - (dx * Math.Sin(c.Heading));
        double angle = Math.Atan(2 * Car.Wheelbase * right / ((dx * dx) + (dy * dy)));

        // Slow for whatever is coming up within the next tenth of a second or so.
        double target = Math.Min(curve.Read(track.Speed, at + 2), curve.Read(track.Speed, at + 2 + (v * 0.12))) * pace;
        double gap = target - v;
        return new CarInput(Math.Clamp(gap * 0.7, 0, 1), Math.Clamp(-gap * 0.35, 0, 1), angle * 1.25 / car.SteerLimit);
    }
}
