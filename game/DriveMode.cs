using Godot;
using TrackGen.Core.Haptics;
using TrackGen.Core.Judging;
using TrackGen.Core.Meshing;
using TrackGen.Core.Sound;
using TrackGen.Core.Vehicle;

namespace TrackGen.Game;

/// <summary>Driving: reads the controls, runs the car at a fixed rate, times laps and moves the driving camera.</summary>
public partial class DriveMode : Node3D
{
    private const double GridGap = 8;

    private readonly Camera3D _camera = new() { Near = 0.08f, Far = 9000 };
    private readonly CarModel _body;
    private readonly DualSense _triggers = new();
    private readonly HapticSynth _synth = new();
    private readonly HapticSpeaker _motors;
    private readonly CarAudio _audio = new();
    private CarHaptics _haptics = new();
    private TrackModel? _model;
    private Car? _car;
    private AutoDriver? _auto;
    private CarState _before;
    private double _spare;
    private float _cameraYaw;
    private float _keySteer;
    private float _keyThrottle;
    private float _keyBrake;
    private bool _usedPad;
    private View _view;

    public DriveMode(CarModel body)
    {
        _body = body;
        _motors = new HapticSpeaker(_synth.Render);
        _motors.Start();
        AddChild(_camera);
        AddChild(_audio);
    }

    private enum View
    {
        Chase,
        Roof,
        Cockpit,
    }

    public bool Active { get; private set; }

    /// <summary>True when the controller was lost while driving. Any control carries on.</summary>
    public bool Paused { get; private set; }

    /// <summary>Lets the computer drive. Used by automated checks.</summary>
    public bool Automatic { get; set; }

    /// <summary>True when the controller's fine haptic motors are in use, instead of plain rumble.</summary>
    public bool FineHaptics => _motors.Playing;

    /// <summary>Vibration strength from 0 (off) to 1.</summary>
    public float Rumble { get; set; } = 1;

    public bool TriggerEffects { get; set; } = true;

    public CarAudio Audio => _audio;

    /// <summary>Metres along the lap.</summary>
    public double Distance => _car?.Distance ?? 0;

    public CarState State => _car?.State ?? default;

    public LapTimer? Timer { get; private set; }

    /// <summary>Writes down every lap, when there is one.</summary>
    public LapRecorder? Recorder { get; set; }

    /// <summary>True while the pit lane speed limiter is on.</summary>
    public bool Limiter => _car?.Limiter ?? false;

    public bool OffTrack { get; private set; }

    public Camera3D Camera => _camera;

    /// <param name="model">The track.</param>
    /// <param name="at">Metres along the lap, or null for the grid.</param>
    public void Begin(TrackModel model, double? at = null)
    {
        _model = model;
        _car = new Car(new TrackSurface(model));
        _auto = new AutoDriver(model.Track, model.Curve);
        Timer = new LapTimer(model.Track.Length, model.Track.StartLine);
        Active = true;
        _usedPad = false;
        _haptics = new CarHaptics();
        Put(at ?? (model.Track.StartLine - GridGap));
        _camera.MakeCurrent();
    }

    /// <summary>
    /// Drives a few seconds that nobody sees. Code is slow the first time it runs, so this is done while a track loads.
    /// </summary>
    public static void WarmUp(TrackModel model)
    {
        var car = new Car(new TrackSurface(model));
        var driver = new AutoDriver(model.Track, model.Curve);
        var (haptics, synth, timer) = (new CarHaptics(), new HapticSynth(), new LapTimer(model.Track.Length, model.Track.StartLine));
        car.Place(model.Curve, model.Track.StartLine);
        for (int i = 0; i < 400; i++)
        {
            car.Step(driver.Drive(car));
            timer.Update(car.Distance, false, Car.StepTime);
            synth.Set(haptics.Update(car, Car.StepTime), 0);
        }

        var sound = new CarSound();
        sound.Set(SoundInput.From(car, 1, 1), 0);
        sound.Render(new float[4096], new float[4096]);
        _ = Pose(car.State, car.State, 0.5);
    }

    public void End()
    {
        Active = false;
        Recorder?.GiveUp();
        QuietController();
        _body.Rest();
    }

    /// <summary>Back to the grid.</summary>
    public void Restart() => Put(_model!.Track.StartLine - GridGap);

    /// <summary>Back onto the middle of the road, right where the car is.</summary>
    public void ResetToTrack() => Put(_car!.Distance);

    public void NextView() => _view = (View)(((int)_view + 1) % 3);

    public override void _Process(double delta)
    {
        if (!Active || _car is null || Timer is null)
        {
            return;
        }

        var input = ReadControls((float)Math.Min(delta, 0.1));
        if (_usedPad && !Pad.Connected)
        {
            (Paused, _usedPad) = (true, false);
        }

        Paused &= input == default;
        if (!Paused)
        {
            // The car always moves in equal steps, however fast the screen updates.
            _spare += Math.Min(delta, 0.1);
            while (_spare >= Car.StepTime)
            {
                _spare -= Car.StepTime;
                _before = _car.State;
                _car.Step(Automatic ? _auto!.Drive(_car) : input);
                OffTrack = _car.Wheels.All(w => !w.OnRoad);
                Timer.Update(_car.Distance, OffTrack, Car.StepTime);
                Recorder?.Step(_car, Timer, OffTrack);
            }
        }

        if (Paused || Automatic || !_usedPad)
        {
            QuietController();
        }
        else
        {
            var output = _haptics.Update(_car, Math.Min(delta, 0.1));
            _synth.Set(output, Rumble);

            // Plain rumble would take the motors over, so only use it when the fine haptics are not there.
            float rumble = FineHaptics ? 0 : Rumble;
            Pad.Vibrate((float)output.FineRumble * rumble, (float)output.DeepRumble * rumble);
            _triggers.SetTriggers(TriggerEffects ? output.Brake : default, TriggerEffects ? output.Throttle : default);
        }

        if (!Paused)
        {
            // From behind you hear the exhaust, from the seat more of the turbo and hybrid motor.
            var (exhaust, whine) = _view switch { View.Chase => (1.0, 0.75), View.Roof => (0.85, 1.05), _ => (0.7, 1.25) };
            _audio.Follow(_car, exhaust, whine);
        }

        var pose = Pose(_before, _car.State, _spare / Car.StepTime);
        _body.GlobalTransform = pose;
        _body.Roll(Paused ? 0 : _car.State.Forward * delta);
        _body.Steer((float)_car.State.Steer);
        _body.Show(_view == View.Cockpit, _car.State, Timer);
        MoveCamera(pose, (float)delta);
    }

    public override void _ExitTree()
    {
        Pad.Vibrate(0, 0);
        _motors.Dispose();
        _triggers.Dispose();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut)
        {
            QuietController();
            _usedPad = false; // starts again with the next touch of the controls
        }
    }

    private void QuietController()
    {
        Pad.Vibrate(0, 0);
        _synth.Set(default, 0);
        _triggers.SetTriggers(default, default);
    }

    /// <summary>Blends the last two steps, so movement stays smooth at any frame rate.</summary>
    private static Transform3D Pose(in CarState a, in CarState b, double t)
    {
        static double Blend(double from, double to, double t) => from + ((to - from) * t);
        double heading = Blend(a.Heading, b.Heading, t), pitch = Blend(a.Pitch, b.Pitch, t), roll = Blend(a.Roll, b.Roll, t);
        var ahead = TrackView.ToGodot(Math.Cos(heading) * Math.Cos(pitch), Math.Sin(heading) * Math.Cos(pitch), Math.Sin(pitch));
        var right = TrackView.ToGodot(-Math.Sin(heading), Math.Cos(heading), 0);
        right = right.Rotated(ahead, (float)roll);
        var basis = new Basis(right, right.Cross(ahead), -ahead).Orthonormalized();
        return new Transform3D(basis, TrackView.ToGodot(Blend(a.X, b.X, t), Blend(a.Y, b.Y, t), Blend(a.Z, b.Z, t)));
    }

    private static float Towards(float now, float wanted, float rise, float fall, float dt) =>
        Mathf.MoveToward(now, wanted, (Math.Abs(wanted) > Math.Abs(now) ? rise : fall) * dt);

    private void Put(double distance)
    {
        Recorder?.GiveUp();
        _car!.Place(_model!.Curve, distance);
        Timer!.CarMoved();
        _before = _car.State;
        _spare = 0;
        (_keySteer, _keyThrottle, _keyBrake) = (0, 0, 0);
        _cameraYaw = (float)_car.State.Heading;
    }

    private CarInput ReadControls(float dt)
    {
        static bool Key(Key a, Key b) => Input.IsPhysicalKeyPressed(a) || Input.IsPhysicalKeyPressed(b);

        // Keys are all or nothing, so ease them in and out.
        float side = (Key(Godot.Key.D, Godot.Key.Right) ? 1 : 0) - (Key(Godot.Key.A, Godot.Key.Left) ? 1 : 0);
        _keySteer = Towards(_keySteer, side, 3.5f, 6, dt);
        _keyThrottle = Towards(_keyThrottle, Key(Godot.Key.W, Godot.Key.Up) ? 1 : 0, 5, 12, dt);
        _keyBrake = Towards(_keyBrake, Key(Godot.Key.S, Godot.Key.Down) ? 1 : 0, 6, 12, dt);

        float steer = Pad.Axis(JoyAxis.LeftX, 0.06f, 1);
        float throttle = Pad.Axis(JoyAxis.TriggerRight, 0.03f, 1);
        float brake = Pad.Axis(JoyAxis.TriggerLeft, 0.03f, 1.3f);
        _usedPad |= Math.Abs(steer) + throttle + brake > 0.2f;
        return new CarInput(
            Math.Max(throttle, _keyThrottle),
            Math.Max(brake, _keyBrake),
            Math.Abs(steer) > Math.Abs(_keySteer) ? steer : _keySteer);
    }

    private void MoveCamera(Transform3D pose, float dt)
    {
        var state = _car!.State;
        float speed = (float)state.Speed;
        if (_view != View.Chase)
        {
            bool cockpit = _view == View.Cockpit;
            _camera.GlobalTransform = pose * new Transform3D(
                new Basis(Vector3.Right, cockpit ? -0.1f : -0.1f), cockpit ? new Vector3(0, 0.79f, 0.1f) : new Vector3(0, 1.2f, 0.55f));
            _camera.Fov = cockpit ? 64 : 62;
            return;
        }

        // Look partly where the car is going, not only where it points, so slides are easy to see.
        float drift = speed > 5 && state.Forward > 0 ? (float)Math.Atan2(state.Sideways, state.Forward) : 0;
        _cameraYaw = Mathf.LerpAngle(_cameraYaw, (float)state.Heading + (drift * 0.5f), 1 - Mathf.Exp(-9 * dt));
        var ahead = new Vector3(Mathf.Cos(_cameraYaw), 0, Mathf.Sin(_cameraYaw));
        float slope = -pose.Basis.Z.Y;
        var eye = pose.Origin - (ahead * 6.4f) + (Vector3.Up * (2.2f - (slope * 5)));
        if (_model is not null)
        {
            eye.Y = Math.Max(eye.Y, (float)_model.Ground.Height(eye.X, eye.Z) + 0.6f);
        }

        _camera.LookAtFromPosition(eye, pose.Origin + (ahead * 6) + (Vector3.Up * (0.8f + (slope * 6))));
        _camera.Fov = 60 + (14 * Math.Min(1, speed / 90));
    }
}
