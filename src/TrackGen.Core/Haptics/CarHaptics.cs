using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Haptics;

/// <summary>What the controller should do right now. Rumble runs from 0 to 1.</summary>
/// <param name="Deep">The heavy, slow rumble.</param>
/// <param name="Fine">The light, fast buzz.</param>
public readonly record struct HapticOutput(double Deep, double Fine, TriggerEffect Brake, TriggerEffect Throttle);

/// <summary>
/// Turns what the car is doing into controller feedback. Each effect means one thing: a pulsing brake is too much
/// brake, a pulsing throttle is wheelspin, a light buzz is sliding, and heavy rumble is the ground.
/// </summary>
public sealed class CarHaptics
{
    private const double ShiftKick = 0.07;

    private int _gear;
    private double _kick;
    private double _bump;
    private double _travelled;

    public HapticOutput Update(Car car, double dt)
    {
        var (state, feel) = (car.State, car.Feel);
        double speed = state.Speed, moving = Math.Min(1, speed / 8);

        if (state.Gear > _gear && _gear > 0)
        {
            _kick = ShiftKick;
        }

        _gear = state.Gear;
        _kick -= dt;
        _bump = Math.Max(feel.Bump, _bump - (dt * 6));

        // Rough ground shakes in time with the distance covered, so it feels faster at speed.
        _travelled += speed * dt;
        double rough = 0.65 + (0.35 * Math.Sin(_travelled * 1.9) * Math.Sin(_travelled * 0.73));
        double grass = feel.OffRoad * moving * (0.35 + (0.4 * Math.Min(1, speed / 50))) * rough;
        double deep = Math.Max(Math.Max(grass, _bump * 0.8), _kick > 0 ? 0.3 : 0);

        double slide = moving * Math.Clamp(feel.Slide, 0, 1);
        double fine = Math.Max(slide * 0.55, Math.Max(feel.BrakeSlip * 0.3, feel.WheelSpin * 0.35) * moving);

        // Resistance to push against, turning into pulses once the tyres are past their limit.
        var brake = feel.BrakeSlip > 0.12 && speed > 4
            ? TriggerEffect.Pulse(1, 3 + (int)Math.Round(4 * feel.BrakeSlip), 22)
            : TriggerEffect.Resist(1, 4);
        var throttle = feel.WheelSpin > 0.12
            ? TriggerEffect.Pulse(1, 2 + (int)Math.Round(4 * feel.WheelSpin), 32)
            : TriggerEffect.Resist(1, 1);
        return new HapticOutput(Math.Clamp(deep, 0, 1), Math.Clamp(fine, 0, 1), brake, throttle);
    }
}
