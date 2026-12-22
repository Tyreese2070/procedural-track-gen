namespace TrackGen.Core.Vehicle;

/// <summary>A finished lap.</summary>
/// <param name="Time">Seconds.</param>
/// <param name="Sectors">Seconds for each of the three sectors.</param>
/// <param name="Valid">False if the car left the track or took a short cut.</param>
public sealed record LapResult(double Time, double[] Sectors, bool Valid);

/// <summary>Times laps and three equal sectors. A lap only counts if at least one wheel stays on the road.</summary>
public sealed class LapTimer(double lapLength, double startLine)
{
    public const int Sectors = 3;

    private readonly double[] _splits = new double[Sectors];
    private double _clock;
    private double _lapStart;
    private double _sectorStart;
    private double _progress;
    private double? _last;

    /// <summary>False until the start line is crossed for the first time.</summary>
    public bool Running { get; private set; }

    public bool Valid { get; private set; } = true;

    public double Current => Running ? _clock - _lapStart : 0;

    /// <summary>The sector being driven: 0, 1 or 2.</summary>
    public int Sector { get; private set; }

    /// <summary>Sector times so far on this lap.</summary>
    public IReadOnlyList<double> Splits => _splits;

    public LapResult? Last { get; private set; }

    public LapResult? Best { get; private set; }

    /// <summary>Call once per physics step with the car's distance along the lap.</summary>
    public void Update(double distance, bool offTrack, double dt)
    {
        double at = distance - startLine;
        at -= Math.Floor(at / lapLength) * lapLength;
        double move = _last is double last ? at - last : 0;
        move -= Math.Round(move / lapLength) * lapLength;
        _last = at;
        _clock += dt;
        if (!Running)
        {
            // Start when the car crosses the line going forwards.
            if (move > 0 && at < move)
            {
                Running = true;
                _progress = at;
                Begin(_clock - (dt * at / move));
            }

            return;
        }

        _progress += move;
        Valid &= !offTrack && Math.Abs(move) < 5; // a big jump means a short cut
        while (move > 0 && _progress >= lapLength * (Sector + 1) / Sectors)
        {
            double crossed = _clock - (dt * Math.Min(1, (_progress - (lapLength * (Sector + 1) / Sectors)) / move));
            _splits[Sector++] = crossed - _sectorStart;
            _sectorStart = crossed;
            if (Sector == Sectors)
            {
                Last = new LapResult(crossed - _lapStart, [.. _splits], Valid);
                Best = Valid && (Best is null || Last.Time < Best.Time) ? Last : Best;
                _progress -= lapLength;
                Begin(crossed);
            }
        }
    }

    /// <summary>The car was put back on the track. Timing starts again at the start line.</summary>
    public void CarMoved()
    {
        (_last, Running, Valid, Sector) = (null, false, true, 0);
        Array.Clear(_splits);
    }

    private void Begin(double time)
    {
        (_lapStart, _sectorStart, Sector, Valid) = (time, time, 0, true);
        Array.Clear(_splits);
    }
}
