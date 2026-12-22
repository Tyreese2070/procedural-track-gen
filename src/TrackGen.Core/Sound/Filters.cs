namespace TrackGen.Core.Sound;

/// <summary>A filter that rings at one frequency, like a pipe. Higher sharpness rings longer.</summary>
internal sealed class Resonance
{
    private readonly double _rate;
    private double _in;
    private double _back1;
    private double _back2;
    private double _x1;
    private double _x2;
    private double _y1;
    private double _y2;

    public Resonance(double rate, double frequency, double sharpness)
    {
        _rate = rate;
        Tune(frequency, sharpness);
    }

    public void Tune(double frequency, double sharpness)
    {
        double w = 2 * Math.PI * frequency / _rate, alpha = Math.Sin(w) / (2 * sharpness);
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

/// <summary>Lets low notes through and softens high ones, gently (one stage) or firmly (more stages).</summary>
internal sealed class Softener(double rate, int stages)
{
    private readonly double[] _stage = new double[stages];
    private double _share = 1;

    public void Tune(double frequency) => _share = 1 - Math.Exp(-2 * Math.PI * frequency / rate);

    public double Next(double x)
    {
        for (int i = 0; i < _stage.Length; i++)
        {
            x = _stage[i] += (x - _stage[i]) * _share;
        }

        return x;
    }
}

/// <summary>
/// An exhaust pipe that is open at one end. Pressure waves run to the end, flip over and come back, which gives a pipe
/// its voice. High notes are lost along the way.
/// </summary>
internal sealed class Pipe(double rate, double seconds, double reflection, double softness)
{
    private readonly double[] _line = new double[(int)(rate * seconds)];
    private readonly double _share = 1 - Math.Exp(-2 * Math.PI * softness / rate);
    private int _at;
    private double _soft;

    public double Next(double x)
    {
        _soft += (_line[_at] - _soft) * _share;
        double y = x - (_soft * reflection);
        _line[_at] = y;
        _at = (_at + 1) % _line.Length;
        return y;
    }
}

/// <summary>A little of the world around the car: the ground, the barriers and the trees each send some sound back, differently to each ear.</summary>
internal sealed class Surroundings
{
    private static readonly double[] LineTimes = [0.0297, 0.0371, 0.0433, 0.0531];

    private readonly double[] _past;
    private readonly double[][] _lines;
    private readonly int[] _at = new int[4];
    private readonly double[] _soft = new double[4];
    private readonly Softener _near;
    private readonly int[] _taps;
    private int _now;

    public Surroundings(int rate)
    {
        _past = new double[rate / 20];
        _lines = [.. LineTimes.Select(t => new double[(int)(t * rate)])];
        _taps = [.. new[] { 0.0071, 0.0193, 0.0097, 0.0241 }.Select(t => (int)(t * rate))];
        _near = new Softener(rate, 1);
        _near.Tune(2800);
    }

    public (double Left, double Right) Next(double x)
    {
        _past[_now] = _near.Next(x);
        double Ago(int samples) => _past[(_now - samples + _past.Length) % _past.Length];
        double left = (Ago(_taps[0]) * 0.2) + (Ago(_taps[1]) * 0.12), right = (Ago(_taps[2]) * 0.2) + (Ago(_taps[3]) * 0.12);

        // Four echoes that feed each other, so they blend into a short tail.
        Span<double> o = stackalloc double[4];
        double sum = 0;
        for (int i = 0; i < 4; i++)
        {
            _soft[i] += (_lines[i][_at[i]] - _soft[i]) * 0.3;
            o[i] = _soft[i];
            sum += o[i];
        }

        for (int i = 0; i < 4; i++)
        {
            _lines[i][_at[i]] = (_past[_now] * 0.5) + ((o[i] - (sum * 0.5)) * 0.68);
            _at[i] = (_at[i] + 1) % _lines[i].Length;
        }

        _now = (_now + 1) % _past.Length;
        return (left + ((o[0] + o[2]) * 0.13), right + ((o[1] + o[3]) * 0.13));
    }
}
