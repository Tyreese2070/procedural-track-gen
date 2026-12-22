using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Haptics;

/// <summary>What the controller should do right now. Strengths run from 0 to 1.</summary>
/// <param name="Grip">Load in the tyres, growing towards the limit.</param>
/// <param name="Side">Which hand feels it more: -1 left, 1 right. It is the outside of the corner.</param>
/// <param name="FrontSlide">The front washing wide.</param>
/// <param name="RearSlide">The back starting to step out: the warning before a spin.</param>
/// <param name="Braking">How hard the car is slowing.</param>
/// <param name="LockUp">Too much brake for the grip.</param>
/// <param name="WheelSpin">Too much throttle for the grip.</param>
/// <param name="Ground">Grass and other rough ground.</param>
/// <param name="Thump">Short knocks: bumps and gear changes.</param>
/// <param name="KerbLeft">Kerb under the left wheels.</param>
/// <param name="KerbRight">Kerb under the right wheels.</param>
/// <param name="Speed">Car speed in m/s, which sets how fast rough ground passes.</param>
public readonly record struct HapticOutput(
    double Grip,
    double Side,
    double FrontSlide,
    double RearSlide,
    double Braking,
    double LockUp,
    double WheelSpin,
    double Ground,
    double Thump,
    double KerbLeft,
    double KerbRight,
    double Speed,
    TriggerEffect Brake,
    TriggerEffect Throttle)
{
    /// <summary>The heavy motor of plain rumble, for when the fine haptics cannot be used.</summary>
    public double DeepRumble => Math.Min(1, Math.Max(Math.Max(Math.Max(Ground, Math.Max(KerbLeft, KerbRight)) * 0.6, Thump * 0.6), RearSlide * 0.6));

    /// <summary>The light motor of plain rumble.</summary>
    public double FineRumble => Math.Min(1, Math.Max(Math.Max(Grip * 0.22, FrontSlide * 0.4), Math.Max(LockUp, WheelSpin) * 0.4));
}

/// <summary>Turns what the car is doing into controller feedback.</summary>
public sealed class CarHaptics
{
    private const double ShiftKick = 0.06;

    private int _gear;
    private double _kick;
    private double _bump;

    public HapticOutput Update(Car car, double dt)
    {
        var (state, feel) = (car.State, car.Feel);
        double moving = Math.Min(1, state.Speed / 8);

        if (state.Gear > _gear && _gear > 0)
        {
            _kick = ShiftKick;
        }

        _gear = state.Gear;
        _kick -= dt;
        _bump = Math.Max(feel.Bump, _bump - (dt * 8));

        // Pulses only for a real lock-up or wheelspin. Otherwise the pedals are steady.
        var brake = feel.BrakeSlip > 0.08 && state.Speed > 4
            ? TriggerEffect.Pulse(1, 2 + (int)Math.Round(5 * feel.BrakeSlip), 45)
            : TriggerEffect.Resist(1, 4);
        var throttle = feel.WheelSpin > 0.12
            ? TriggerEffect.Pulse(1, 2 + (int)Math.Round(4 * feel.WheelSpin), 55)
            : TriggerEffect.Resist(1, 1);
        double Kerb(double rough) => rough > 0.05 ? moving * (0.35 + (0.65 * rough)) : 0;
        return new HapticOutput(
            Grip: moving * Ramp(feel.CorneringUse, 0.15, 1),
            Side: -Math.Clamp(state.SideAcceleration / 15, -1, 1),
            FrontSlide: moving * Ramp(feel.FrontSlip, 1, 1.6),
            RearSlide: moving * Ramp(feel.RearSlip, 0.62, 1.2),
            Braking: moving * Math.Clamp(-state.ForwardAcceleration / 50, 0, 1) * (state.Brake > 0.02 ? 1 : 0),
            LockUp: moving * Math.Clamp(feel.BrakeSlip * 2, 0, 1),
            WheelSpin: Math.Clamp(feel.WheelSpin * 1.5, 0, 1),
            Ground: feel.Scrape > 0.3 ? 1 : feel.OffRoad * moving * (0.4 + (0.6 * Math.Min(1, state.Speed / 50))),
            Thump: Math.Max(_bump, _kick > 0 ? 0.4 : 0),
            KerbLeft: Kerb(feel.KerbLeft),
            KerbRight: Kerb(feel.KerbRight),
            Speed: state.Speed,
            brake,
            throttle);
    }

    private static double Ramp(double value, double from, double to) => Math.Clamp((value - from) / (to - from), 0, 1);
}
