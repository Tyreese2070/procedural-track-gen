using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Sound;

/// <summary>What the car is doing, as far as its sound is concerned. Shares run from 0 to 1.</summary>
/// <param name="Exhaust">How much exhaust is heard: more from behind the car than from the seat.</param>
/// <param name="Whine">How much of the turbo and hybrid motor is heard.</param>
public readonly record struct SoundInput(
    double Revs,
    double Throttle,
    double Brake,
    int Gear,
    double Speed,
    double Sliding,
    double Grass,
    double Exhaust = 1,
    double Whine = 1,
    double Kerb = 0,
    double Scrape = 0)
{
    public static SoundInput From(Car car, double exhaust, double whine)
    {
        var (state, feel) = (car.State, car.Feel);
        double sliding = Math.Max(Math.Max(feel.FrontSlip, feel.RearSlip) - 0.75, (Math.Max(feel.BrakeSlip, feel.WheelSpin) - 0.4) * 0.6);
        return new SoundInput(
            state.Revs, state.Throttle, state.Brake, state.Gear, state.Speed, Math.Clamp(sliding, 0, 1), feel.OffRoad, exhaust, whine,
            Math.Max(feel.KerbLeft, feel.KerbRight), feel.Scrape);
    }
}

/// <summary>
/// Makes the sound of the car as it is driven, one sample at a time. The engine is a 90-degree turbo V6, whose
/// cylinders fire in uneven pairs, which gives it a rough edge. On the throttle the turbo and hybrid motor whine
/// over it. Off the throttle the firing turns ragged, with bangs in the exhaust: the crackle under braking.
/// </summary>
public sealed class CarSound
{
    public const int Rate = 48000;

    // Crank angle of each firing over two turns, as a share of the whole cycle.
    private static readonly double[] Firing = [0, 90 / 720.0, 240 / 720.0, 330 / 720.0, 480 / 720.0, 570 / 720.0];

    // No two cylinders are quite the same.
    private static readonly double[] Cylinder = [1, 0.9, 1.06, 0.93, 0.97, 1.04];

    private const double IdleRevs = 4000;
    private const double WhineOrder = 9.2; // whine cycles for each turn of the engine

    private readonly Lock _gate = new();
    private readonly double[] _tone = new double[8];
    private readonly Resonance _pipeLow = new(290, 1.6);
    private readonly Resonance _pipeMiddle = new(820, 2.2);
    private readonly Resonance _pipeHigh = new(2100, 2.5);
    private readonly Resonance _bangLow = new(170, 1.3);
    private readonly Resonance _bangHigh = new(760, 2.4);
    private readonly Resonance _squeal = new(980, 9);
    private readonly Resonance _wind = new(420, 0.6);

    private SoundInput _wanted;
    private double _volume;
    private double _wantedVolume;
    private double _revs = IdleRevs;
    private double _throttle;
    private double _overrun;
    private double _turbo;
    private double _speed;
    private double _sliding;
    private double _grass;
    private double _kerb;
    private double _scrape;
    private double _exhaust = 1;
    private double _whine = 1;
    private double _cycle;
    private int _next;
    private double _pulse;
    private double _pulseSoft;
    private double _bang;
    private double _bangSharp;
    private double _rumble;
    private double _waver;
    private int _gear;
    private double _cut;
    private double _volley;
    private double _steady;
    private uint _random = 88172645;

    /// <summary>Sets what to play from now on. Safe to call while another thread is rendering.</summary>
    public void Set(in SoundInput input, double volume)
    {
        lock (_gate)
        {
            (_wanted, _wantedVolume) = (input, volume);
        }
    }

    /// <summary>Fills a buffer with one channel of sound, between -1 and 1.</summary>
    public void Render(Span<float> samples)
    {
        SoundInput want;
        double wantedVolume;
        lock (_gate)
        {
            (want, wantedVolume) = (_wanted, _wantedVolume);
        }

        if (_gear > 0 && want.Gear > 0)
        {
            _cut = want.Gear > _gear ? 0.045 : _cut; // ignition cut on the way up
            _volley = want.Gear != _gear ? (want.Gear < _gear ? 0.11 : 0.05) : _volley; // bangs, longer on the way down
        }

        _gear = want.Gear;
        double wantedRevs = Math.Max(IdleRevs, want.Revs);
        const double dt = 1.0 / Rate;
        for (int i = 0; i < samples.Length; i++)
        {
            Follow(ref _volume, wantedVolume, 0.02);
            Follow(ref _revs, wantedRevs, 0.018);
            Follow(ref _throttle, _cut > 0 ? 0 : want.Throttle, 0.012);
            double off = want.Speed > 5 && want.Throttle < 0.1 ? 0.6 + (0.4 * Math.Min(1, want.Brake * 2)) : 0;
            Follow(ref _overrun, off, 0.03);
            Follow(ref _turbo, 0.2 + (0.8 * want.Throttle * Math.Min(1, wantedRevs / 9000)), want.Throttle > _turbo ? 0.35 : 0.6);
            Follow(ref _speed, want.Speed, 0.05);
            Follow(ref _sliding, want.Sliding, 0.04);
            Follow(ref _grass, want.Grass, 0.04);
            Follow(ref _kerb, want.Kerb, 0.01);
            Follow(ref _scrape, want.Scrape, 0.02);
            Follow(ref _exhaust, want.Exhaust, 0.05);
            Follow(ref _whine, want.Whine, 0.05);
            (_cut, _volley) = (_cut - dt, _volley - dt);

            double noise = Noise(), turns = _revs / 60;
            _cycle += turns / 2 * dt;
            if (_next == 6 && _cycle >= 1)
            {
                (_cycle, _next) = (_cycle - 1, 0);
            }

            if (_next < 6 && _cycle >= Firing[_next])
            {
                Fire(Cylinder[_next]);
                _next++;
            }

            double loud = _exhaust * (0.75 + (0.25 * Math.Min(1, _revs / 11000)));
            samples[i] = (float)(Math.Tanh(((Exhaust(noise) * loud) + Whine(turns) + Outside(noise)) * 0.8) * _volume);
        }
    }

    /// <summary>One cylinder firing. On the overrun most are weak, and now and then one bangs in the exhaust.</summary>
    private void Fire(double cylinder)
    {
        double jitter = 1 + ((0.12 + (0.16 * _overrun)) * Noise());
        _pulse += cylinder * jitter * (0.3 + (0.7 * _throttle) + (0.3 * _overrun));

        // Few enough bangs to hear each one, and a tight volley on a gear change. Many more would blur into static.
        double firings = _revs / 60 * 3, each = ((_overrun * 15) + (_volley > 0 ? 45 : 0)) / firings;
        if ((Noise() + 1) / 2 < each)
        {
            double size = (Noise() + 1) / 2;
            size = 0.4 + (1.1 * size * size * size); // mostly small, a few big
            _bang = Math.Max(_bang, size);
            _bangSharp = Math.Max(_bangSharp, size);
        }
    }

    private double Exhaust(double noise)
    {
        // Each firing is a sharp push that dies away. Taking off its average leaves only what can be heard.
        _pulse *= 1 - (1 / (Rate * 0.00042));
        _pulseSoft += (_pulse - _pulseSoft) * (0.12 + (0.3 * _throttle)); // brighter on the throttle
        _steady += (_pulseSoft - _steady) * 0.004;
        double push = _pulseSoft - _steady;
        double note = (push * 0.35) + (_pipeLow.Next(push) * 0.75) + (_pipeMiddle.Next(push) * 0.6) + (_pipeHigh.Next(push) * 0.35 * _throttle);

        // A bang is a push that makes the exhaust ring: a thud, a higher pop, and only a touch of noise for the edge.
        _bang *= 1 - (1 / (Rate * 0.0009));
        _bangSharp *= 1 - (1 / (Rate * 0.0008));
        double thud = _bangLow.Next(_bang) * 0.8, crack = (_bangHigh.Next(_bang) * 1.1) + (noise * _bangSharp * 0.12);
        return (note * 1.25) + thud + crack;
    }

    /// <summary>Hybrid motor and gears, tied to the engine, and the turbo, which spools up and down in its own time.</summary>
    private double Whine(double turns)
    {
        double motor = Tone(0, turns * WhineOrder) + (0.45 * Tone(1, turns * WhineOrder * 2.01)) + (0.3 * Tone(2, turns * 6.5));
        double turbo = Tone(3, 1500 + (4200 * _turbo)) + (0.4 * Tone(4, (1500 + (4200 * _turbo)) * 1.5));
        double working = _throttle + (0.3 * _overrun); // it also whines, more quietly, while recovering energy
        return _whine * ((motor * 0.17 * working * Math.Min(1, _revs / 9000)) + (turbo * 0.045 * _turbo * _turbo));
    }

    /// <summary>Wind, tyres and grass.</summary>
    private double Outside(double noise)
    {
        double fast = Math.Min(1, _speed / 90), moving = Math.Min(1, _speed / 10);
        double wind = _wind.Next(noise) * 0.16 * fast * fast;
        
        // Rubber sings at a wavering pitch, with a little roughness.
        _waver += (noise - _waver) * 0.0009;
        double pitch = 620 + (180 * _sliding) + (_waver * 2200);
        double sing = Tone(6, pitch) + (0.5 * Tone(7, pitch * 1.52));
        double tyres = ((sing * 0.035) + (_squeal.Next(noise) * 0.16)) * _sliding * moving;
        _rumble += (noise - _rumble) * 0.02;
        double kerb = _kerb > 0.001 ? (Math.Max(0, Tone(5, Math.Clamp(_speed / 0.9, 8, 110))) * noise * 0.3 + (_rumble * 1.5)) * Math.Sqrt(_kerb) : 0;
        double scrape = (noise - _rumble) * 0.22 * _scrape;
        return wind + tyres + (_rumble * 2.2 * _grass * moving) + ((kerb + scrape) * moving);
    }

    private static void Follow(ref double now, double wanted, double seconds) => now += (wanted - now) / (Rate * seconds);

    private double Tone(int voice, double frequency)
    {
        _tone[voice] += frequency / Rate;
        _tone[voice] -= Math.Floor(_tone[voice]);
        return Math.Sin(_tone[voice] * 2 * Math.PI);
    }

    private double Noise()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return (_random / (double)uint.MaxValue * 2) - 1;
    }

    /// <summary>A filter that rings at one frequency, like a pipe. Higher sharpness rings longer.</summary>
    private sealed class Resonance
    {
        private readonly double _in;
        private readonly double _back1;
        private readonly double _back2;
        private double _x1;
        private double _x2;
        private double _y1;
        private double _y2;

        public Resonance(double frequency, double sharpness)
        {
            double w = 2 * Math.PI * frequency / Rate, alpha = Math.Sin(w) / (2 * sharpness);
            _in = alpha / (1 + alpha);
            _back1 = -2 * Math.Cos(w) / (1 + alpha);
            _back2 = (1 - alpha) / (1 + alpha);
        }

        public double Next(double x)
        {
            double y = (_in * (x - _x2)) - (_back1 * _y1) - (_back2 * _y2);
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }
    }
}
