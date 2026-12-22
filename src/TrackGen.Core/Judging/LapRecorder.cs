using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Judging;

/// <summary>Watches the car and writes down every lap: times, driving, and where things went wrong.</summary>
public sealed class LapRecorder(Circuit track)
{
    /// <summary>Metres between two entries of the trace.</summary>
    public const double TraceStep = 10;

    private const double ShortestAttempt = 200; // giving up sooner says nothing about the track
    private const double SpinAngle = 1.2;
    private const double RestSpeed = 30;

    private readonly List<Incident> _incidents = [];
    private readonly List<(double Time, CarState State, double Offset)> _trace = [];
    private readonly Dictionary<IncidentKind, (Incident First, double Began, double Seen)> _open = [];
    private LapResult? _seen;
    private bool _running;
    private bool _fromRest;
    private double _at;
    private double _speed;
    private double _clock;

    /// <summary>A lap was finished, or given up after a fair distance.</summary>
    public event Action<RecordedLap>? LapDone;

    /// <summary>Metres from the start line.</summary>
    public double Distance => _at;

    /// <summary>Call after every physics step, once the timer is up to date.</summary>
    public void Step(Car car, LapTimer timer, bool offTrack)
    {
        var state = car.State;
        _clock += Car.StepTime;
        _at = Wrap(car.Distance - track.StartLine, track.Length);
        _speed = state.Speed * 3.6;
        if (timer.Last is { } last && !ReferenceEquals(last, _seen))
        {
            _seen = last;
            Finish(new RecordedLap(true, last.Valid, _fromRest, last.Time, last.Sectors, [], Trace()));
        }

        if (!timer.Running)
        {
            return;
        }

        if (!_running)
        {
            (_running, _fromRest) = (true, state.Speed < RestSpeed);
        }

        double offset = car.Wheels.Average(w => w.Offset);
        Watch(IncidentKind.TrackLimits, offTrack, 0, Math.Sign(offset));
        Watch(IncidentKind.Barrier, car.Feel.Scrape > 0, 1, Math.Sign(offset));
        Watch(IncidentKind.Spin, state.Speed > 5 && Math.Abs(Math.Atan2(state.Sideways, state.Forward)) > SpinAngle && state.Gear >= 0, 1, Math.Sign(offset));

        int entry = (int)(_at / TraceStep);
        bool stillBehindLine = _trace.Count < 3 && entry > 20;
        while (_trace.Count <= entry && !stillBehindLine)
        {
            _trace.Add((timer.Current, state, offset));
        }
    }

    /// <summary>The car was put somewhere else or driving stopped, so this lap is over.</summary>
    public void GiveUp()
    {
        if (_running && _trace.Count * TraceStep >= ShortestAttempt)
        {
            Close();
            _incidents.Add(new Incident(IncidentKind.GaveUp, Math.Round(_at), CornerNear(_at), Math.Round(_speed), 0, 0));
            Finish(new RecordedLap(false, false, _fromRest, _trace[^1].Time, [], [], Trace()));
        }

        _running = false;
        _trace.Clear();
        _incidents.Clear();
        _open.Clear();
    }

    /// <summary>Marks the place where the car is.</summary>
    public Mark MarkHere(bool liked) => new(liked, Math.Round(_at), CornerNear(_at), Math.Round(_speed));

    /// <summary>The number of the corner at, or closest to, a distance from the start line.</summary>
    public int CornerNear(double at)
    {
        double Away(CornerInfo c)
        {
            double into = Wrap(at + track.StartLine - c.Start, track.Length), length = Wrap(c.End - c.Start, track.Length);
            return into <= length ? 0 : Math.Min(into - length, track.Length - into);
        }

        return track.Corners.Count == 0 ? 0 : track.Corners.MinBy(Away)!.Number;
    }

    internal static double Wrap(double at, double length) => at - (Math.Floor(at / length) * length);

    /// <summary>Follows something that lasts a while. Short breaks count as the same incident.</summary>
    private void Watch(IncidentKind kind, bool now, double pause, int side)
    {
        bool open = _open.TryGetValue(kind, out var was);
        if (now)
        {
            _open[kind] = open
                ? was with { Seen = _clock }
                : (new Incident(kind, Math.Round(_at), CornerNear(_at), Math.Round(_speed), 0, side), _clock, _clock);
        }
        else if (open && _clock - was.Seen > pause)
        {
            End(kind);
        }
    }

    private void End(IncidentKind kind)
    {
        if (_open.Remove(kind, out var it))
        {
            _incidents.Add(it.First with { Seconds = Math.Round(it.Seen - it.Began, 2) });
        }
    }

    private void Close()
    {
        foreach (var kind in _open.Keys.ToArray())
        {
            End(kind);
        }
    }

    private LapTrace Trace() => new(
        [.. _trace.Select(t => Math.Round(t.Time, 3))],
        [.. _trace.Select(t => Math.Round(t.State.Speed * 3.6, 1))],
        [.. _trace.Select(t => Math.Round(t.State.Throttle, 2))],
        [.. _trace.Select(t => Math.Round(t.State.Brake, 2))],
        [.. _trace.Select(t => Math.Round(t.State.Steer, 3))],
        [.. _trace.Select(t => Math.Round(t.Offset, 2))],
        [.. _trace.Select(t => t.State.Gear)]);

    private void Finish(RecordedLap lap)
    {
        Close();
        lap = lap with { Incidents = [.. _incidents.OrderBy(i => i.Kind == IncidentKind.GaveUp).ThenBy(i => i.Distance)] };
        _incidents.Clear();
        _trace.Clear();
        _running = false;
        LapDone?.Invoke(lap);
    }
}
