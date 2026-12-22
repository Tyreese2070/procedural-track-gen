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

/// <summary>The character of the engine.</summary>
public enum EngineVoice
{
    Balanced,

    /// <summary>More growl, less edge.</summary>
    Deep,

    /// <summary>Harder and brighter, with more crackle.</summary>
    Raw,
}

/// <summary>
/// Makes the sound of the car as it is driven, one sample at a time. Each cylinder of the turbo V6 sends a pulse of
/// pressure down its bank's exhaust, the two banks meet slightly out of step, and the pipes ring with it: that gives the
/// growl. On the throttle the hybrid motor and turbo whine over it. Off the throttle fuel burns late, in short runs of
/// pops down one bank: the crackle under braking.
/// </summary>
public sealed class CarSound
{
    public const int Rate = 48000;

    // The engine is worked out twice as finely as it is played, so sharp edges stay clean.
    private const int Fine = 2;
    private const double FineRate = Rate * Fine;

    private const double IdleRevs = 4000;
    private const double WhineOrder = 9.2; // whine cycles for each turn of the engine

    // Crank angle of each firing over two turns, as a share of the whole cycle. Even places are one bank, odd the other.
    private static readonly double[] Firing = [0, 90 / 720.0, 240 / 720.0, 330 / 720.0, 480 / 720.0, 570 / 720.0];

    // No two cylinders are quite the same.
    private static readonly double[] Cylinder = [1, 0.94, 1.04, 0.97, 0.98, 1.02];

    private readonly Lock _gate = new();
    private readonly double[] _tone = new double[8];
    private readonly double[] _strength = new double[6];
    private readonly double[] _late = new double[6];
    private readonly double[] _drift = new double[6];

    private readonly Softener _secondBank = new(FineRate, 1);
    private readonly Pipe _tailPipe = new(FineRate, 0.0041, 0.62, 2600);
    private readonly Pipe _sidePipe = new(FineRate, 0.00145, 0.5, 5200);
    private readonly Softener _top = new(FineRate, 3);
    private readonly Softener _floor = new(FineRate, 1);
    private readonly Resonance _chest = new(FineRate, 240, 0.9);
    private readonly Resonance _edge = new(FineRate, 2500, 1.1);
    private readonly Resonance _whistle = new(Rate, 3000, 14);
    private readonly Resonance _squeal = new(Rate, 980, 9);
    private readonly Resonance _kerbLow = new(Rate, 105, 1.4);
    private readonly Resonance _kerbHigh = new(Rate, 330, 2);
    private readonly Resonance _wind = new(Rate, 420, 0.6);
    private readonly Surroundings _around = new(Rate);

    private EngineVoice _voice;
    private double _low = 1.1;
    private double _bright = 1;
    private double _drive = 1.5;
    private double _crackle = 6.5;
    private double _level = 1;
    private double _rumbleSoft;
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
    private double _breath;
    private double _hiss;
    private double _rumble;
    private double _waver;
    private double _wobble;
    private int _gear;
    private double _cut;
    private double _blip;
    private double _sinceShift = 1;
    private int _popsLeft;
    private int _popBank;
    private uint _random = 88172645;

    /// <summary>Safe to change while playing.</summary>
    public EngineVoice Voice
    {
        get => _voice;
        set
        {
            lock (_gate)
            {
                _voice = value;
                (_low, _bright, _drive, _crackle, _level) = value switch
                {
                    EngineVoice.Deep => (2.1, 0.68, 1.4, 5.5, 0.92),
                    EngineVoice.Raw => (0.8, 1.4, 2.6, 9, 0.9),
                    _ => (1.1, 1.0, 1.5, 6.5, 1.0),
                };
            }
        }
    }

    /// <summary>Sets what to play from now on. Safe to call while another thread is rendering.</summary>
    public void Set(in SoundInput input, double volume)
    {
        lock (_gate)
        {
            (_wanted, _wantedVolume) = (input, volume);
        }
    }

    /// <summary>Fills two equally long buffers with sound for each ear, between -1 and 1.</summary>
    public void Render(Span<float> left, Span<float> right)
    {
        SoundInput want;
        double wantedVolume;
        lock (_gate)
        {
            (want, wantedVolume) = (_wanted, _wantedVolume);
        }

        if (_gear > 0 && want.Gear > 0 && want.Gear != _gear)
        {
            _sinceShift = 0;
            if (want.Gear > _gear)
            {
                _cut = 0.04; // the ignition stops for a moment on the way up
            }
            else
            {
                // On the way down the engine is blipped to match the lower gear, and the exhaust barks.
                _blip = 0.1;
                (_popsLeft, _popBank) = (4, _next % 2);
            }
        }

        _gear = want.Gear;
        double wantedRevs = Math.Max(IdleRevs, want.Revs);
        const double dt = 1.0 / Rate;
        for (int i = 0; i < left.Length; i++)
        {
            Follow(ref _volume, wantedVolume, 0.02);
            Follow(ref _revs, wantedRevs, wantedRevs > _revs ? 0.028 : 0.022);
            Follow(ref _throttle, _cut > 0 ? 0 : Math.Max(want.Throttle, _blip > 0 ? 0.65 : 0), _cut > 0 ? 0.004 : 0.018);
            double off = want.Speed > 5 && want.Throttle < 0.1 ? 0.6 + (0.4 * Math.Min(1, want.Brake * 2)) : 0;
            Follow(ref _overrun, off, 0.04);
            Follow(ref _turbo, 0.2 + (0.8 * want.Throttle * Math.Min(1, wantedRevs / 9000)), want.Throttle > _turbo ? 0.35 : 0.6);
            Follow(ref _speed, want.Speed, 0.05);
            Follow(ref _sliding, want.Sliding, 0.04);
            Follow(ref _grass, want.Grass, 0.04);
            Follow(ref _kerb, want.Kerb, 0.01);
            Follow(ref _scrape, want.Scrape, 0.02);
            Follow(ref _exhaust, want.Exhaust, 0.05);
            Follow(ref _whine, want.Whine, 0.05);
            (_cut, _blip, _sinceShift) = (_cut - dt, _blip - dt, _sinceShift + dt);

            // The drivetrain springs back and forth after a shift, and never runs perfectly steadily.
            double noise = Noise();
            _wobble += (noise - _wobble) * 0.0006;
            double spring = Math.Exp(-_sinceShift / 0.07) * Math.Sin(_sinceShift * 2 * Math.PI * 17);
            double turns = _revs / 60 * (1 + (0.014 * spring) + (0.12 * _wobble));

            double exhaust = Exhaust(turns) * _exhaust * (0.8 + (0.2 * Math.Min(1, _revs / 11000)));
            double car = exhaust + Whine(turns, noise);
            var (echoLeft, echoRight) = _around.Next(car);
            double outside = Outside(noise);
            left[i] = (float)(Math.Tanh((car + echoLeft + outside) * 0.9) * _volume);
            right[i] = (float)(Math.Tanh((car + echoRight + outside) * 0.9) * _volume);
        }
    }

    /// <summary>One cylinder firing.</summary>
    private void Fire(int k)
    {
        // Each cylinder drifts slowly in strength. Quick random changes would sound like hiss.
        _drift[k] += (Noise() * 0.05) - (_drift[k] * 0.12);
        double power = 0.38 + (0.62 * _throttle);
        _strength[k] = Cylinder[k] * (1 + _drift[k]) * power;
        _late[k] = 0;

        // Late burning comes in runs down one bank, close enough to rattle and far enough apart to hear each run.
        if (_overrun > 0.1 && _popsLeft == 0)
        {
            double firings = _revs / 60 * 3;
            if ((Noise() + 1) / 2 < _overrun * _crackle / firings)
            {
                (_popsLeft, _popBank) = (2 + (int)((Noise() + 1) * 1.99), k % 2);
            }
        }

        if (_popsLeft > 0 && k % 2 == _popBank)
        {
            _popsLeft--;
            double size = (Noise() + 1) / 2;
            _late[k] = 0.65 + (0.9 * size * size);
            _breath = Math.Max(_breath, _late[k]);
        }
    }

    private double Exhaust(double turns)
    {
        // Brighter with throttle and revs, duller when coasting.
        double open = Math.Min(1, _throttle + (_breath * 0.35));
        _top.Tune(_bright * (1900 + (open * (3000 + (2600 * Math.Min(1, _revs / 11000))))));
        _secondBank.Tune(2200 + (2500 * open));
        _floor.Tune(45);
        double cycleTime = 2 / turns, result = 0;
        double attack = 0.00005 + (0.00013 * (1 - open)), fall = 0.00052 + (0.00025 * (1 - open));
        for (int f = 0; f < Fine; f++)
        {
            _cycle += turns / 2 / FineRate;
            if (_next == 6 && _cycle >= 1)
            {
                (_cycle, _next) = (_cycle - 1, 0);
            }

            if (_next < 6 && _cycle >= Firing[_next])
            {
                Fire(_next);
                _next++;
            }

            double first = 0, second = 0;
            for (int k = 0; k < 6; k++)
            {
                double since = _cycle - Firing[k];
                since = (since < 0 ? since + 1 : since) * cycleTime;
                double push = 0;
                if (since < 0.006)
                {
                    double rise = 1 - Math.Exp(-since / attack);
                    push = _strength[k] * rise * Math.Exp(-since / fall);
                    push += _late[k] * rise * Math.Exp(-since / 0.0011) * 0.9;
                }

                (first, second) = k % 2 == 0 ? (first + push, second) : (first, second + push);
            }

            // Gas rushing out is rough, but only while a pulse is passing.
            double gas = first + second;
            _breath *= 1 - (1 / (FineRate * 0.009));
            _hiss += (Noise() - _hiss) * 0.35;
            double rough = _hiss * gas * (0.1 + (0.16 * _throttle) + (0.3 * _breath));
            double merged = first + (_secondBank.Next(second) * 0.8) + rough;
            merged -= _floor.Next(merged);

            double pipes = (_tailPipe.Next(merged) * 0.62) + (_sidePipe.Next(merged) * 0.4);
            double voiced = pipes + (_chest.Next(pipes) * _low) + (_edge.Next(pipes) * 0.45 * open);
            result += _top.Next(Math.Tanh(voiced * _drive)) / Fine; // hard-driven, like the real thing
        }

        return result * 0.62 * _level;
    }

    /// <summary>Hybrid motor and gears, tied to the engine, and the turbo, which spools up and down in its own time.</summary>
    private double Whine(double turns, double noise)
    {
        // A real gear is never perfectly round, so its whine beats with every turn instead of being one clean tone.
        double beat = 1 + (0.3 * Tone(5, turns)) + (2.2 * _wobble);
        double motor = (Tone(0, turns * WhineOrder) + (0.3 * Tone(1, turns * WhineOrder * 2)) + (0.3 * Tone(2, turns * 6.5))) * beat;
        double working = _throttle + (0.3 * _overrun); // it also whines, more quietly, while recovering energy

        // The turbo is mostly rushing air with a hint of a note in it.
        double pitch = 1500 + (2600 * _turbo);
        _whistle.Tune(pitch, 14);
        double turbo = (_whistle.Next(noise) * 0.5) + (0.05 * Tone(3, pitch * (1 + (0.3 * _wobble))));
        return _whine * ((motor * 0.085 * working * Math.Min(1, _revs / 9000)) + (turbo * 0.16 * _turbo * _turbo));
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
        double rough = _squeal.Next(noise);
        double tyres = ((sing * 0.035) + (rough * 0.08)) * _sliding * moving;
        _rumble += (noise - _rumble) * 0.02;
        _rumbleSoft += (_rumble - _rumbleSoft) * 0.03;
        // The car thumps over each raised strip of the kerb. Plain noise here would sound like static.
        double strip = Math.Max(0, Tone(4, Math.Clamp(_speed / 1.1, 8, 70)));
        strip *= strip * strip;
        double kerb = ((_kerbLow.Next(strip) * 0.75) + (_kerbHigh.Next(strip) * 0.35) + (_rumbleSoft * 1.3)) * Math.Sqrt(_kerb);
        double scrape = ((rough * 0.5) + (_rumbleSoft * 3)) * _scrape;
        return wind + tyres + (_rumbleSoft * 3.2 * _grass * moving) + ((kerb + scrape) * moving);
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
}
