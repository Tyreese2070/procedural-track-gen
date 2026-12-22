namespace TrackGen.Core.Haptics;

/// <summary>
/// Makes the signal for the two haptic motors from what the car is doing. Each cause has its own texture, so they can
/// be told apart: a smooth hum is grip, a rough scrub is the front sliding, a slow heavy throb is the back stepping
/// out. The motors are strongest between about 30 and 130 Hz.
/// </summary>
public sealed class HapticSynth
{
    public const int Rate = 48000;

    private const double Turn = 2 * Math.PI / Rate;

    // Strengths follow the car within a few thousandths of a second, without clicks.
    private const double Smoothing = 1.0 / (Rate * 0.004);

    private readonly Lock _gate = new();
    private readonly double[] _now = new double[12];
    private readonly double[] _wanted = new double[12];
    private readonly double[] _phase = new double[9];
    private uint _random = 2463534242;
    private double _roughNoise;
    private double _groundNoise;
    private double _speed;

    /// <summary>Sets what to play from now on. Safe to call while another thread is rendering.</summary>
    public void Set(in HapticOutput feel, double strength)
    {
        lock (_gate)
        {
            ReadOnlySpan<double> next =
            [
                feel.Grip, feel.Side, feel.FrontSlide, feel.RearSlide, feel.Braking,
                feel.LockUp, feel.WheelSpin, feel.Ground, feel.Thump, strength,
                feel.KerbLeft, feel.KerbRight,
            ];
            next.CopyTo(_wanted);
            _speed = feel.Speed;
        }
    }

    /// <summary>Fills left/right pairs, between -1 and 1.</summary>
    public void Render(Span<float> pairs)
    {
        Span<double> wanted = stackalloc double[12];
        double speed;
        lock (_gate)
        {
            _wanted.CopyTo(wanted);
            speed = _speed;
        }

        for (int i = 0; i + 1 < pairs.Length; i += 2)
        {
            for (int k = 0; k < wanted.Length; k++)
            {
                _now[k] += (wanted[k] - _now[k]) * Smoothing;
            }

            var (grip, side, front, rear, braking) = (_now[0], _now[1], _now[2], _now[3], _now[4]);
            var (locked, spin, ground, thump, strength) = (_now[5], _now[6], _now[7], _now[8], _now[9]);
            double noise = Noise();
            _roughNoise += (noise - _roughNoise) * 0.012; // up to about 90 Hz
            _groundNoise += (noise - _groundNoise) * (0.002 + (0.00006 * Math.Min(speed, 90)));

            // Grip: a hum that swells and tightens towards the limit, then gives way as the front lets go.
            double hum = Wave(0, 72 + (38 * grip)) * 0.5 * Math.Pow(grip, 1.3) * (1 - (0.6 * front));
            double scrub = _roughNoise * 5 * front;

            // The back: heavy, slow beats that quicken as it goes.
            double beat = 0.5 + (0.5 * Wave(1, 9 + (7 * rear)));
            double step = Wave(2, 44) * beat * 0.95 * rear;

            double slowing = Wave(3, 58) * 0.3 * braking * (1 - (0.5 * locked));
            double judder = Math.Tanh(3 * Wave(4, 31)) * 0.45 * locked;
            double spinning = Wave(5, 88) * (0.6 + (0.4 * Wave(6, 23))) * 0.4 * spin;
            double rough = _groundNoise * 8 * ground;
            // One knock for each ridge passed, up to what the motors can follow.
            double ridge = Math.Tanh(2.5 * Wave(8, Math.Clamp(speed / 0.9, 8, 62))) * 0.8;
            double knock = Wave(7, 50) * 0.8 * thump;

            // The outside of the corner carries the load, so that hand feels it most.
            // A spin warning must never be buried, so it quietens the rest.
            double clear = 1 - (0.7 * rear);
            double both = slowing + judder + (spinning * clear) + rough + knock + step;
            double cornering = (hum + scrub) * clear;
            pairs[i] = (float)(Math.Tanh(both + (ridge * _now[10]) + (cornering * (0.65 - (0.35 * side)))) * strength);
            pairs[i + 1] = (float)(Math.Tanh(both + (ridge * _now[11]) + (cornering * (0.65 + (0.35 * side)))) * strength);
        }
    }

    private double Wave(int voice, double frequency)
    {
        _phase[voice] = (_phase[voice] + (frequency * Turn)) % (2 * Math.PI);
        return Math.Sin(_phase[voice]);
    }

    private double Noise()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return (_random / (double)uint.MaxValue * 2) - 1;
    }
}
