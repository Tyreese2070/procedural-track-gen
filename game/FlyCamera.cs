using Godot;
using TrackGen.Core.Meshing;

namespace TrackGen.Game;

/// <summary>Free camera: fly, orbit, jump between corners, or follow the car along the racing line.</summary>
public partial class FlyCamera : Camera3D
{
    private const float LookSpeed = 0.0032f;
    private const float StickLookSpeed = 2.2f;
    private const float MinHeight = 1.2f;
    private const float PanelSpace = 370;

    private TrackModel? _model;
    private Vector3 _velocity;
    private Vector3 _pivot;
    private float _pivotDistance;
    private float _yaw;
    private float _pitch;
    private bool _looking;
    private bool _orbiting;
    private int _corner = -1;
    private double _rideDistance;

    public bool Riding { get; private set; }

    /// <summary>While editing, the wheel zooms to the mouse instead of changing the fly speed.</summary>
    public bool Editing { get; set; }

    public float FlySpeed { get; private set; } = 80;

    public double RideSpeed => Riding && _model is not null ? _model.Curve.Read(_model.Track.Speed, _rideDistance) : 0;

    /// <summary>Where the car belongs: ahead when riding, at the last corner visited, or behind the start line.</summary>
    public double CarDistance => _model is null || Riding ? _rideDistance
        : _corner >= 0 ? _model.Track.Corners[_corner].Start
        : _model.Track.StartLine - 4;

    /// <summary>Shows a changed version of the same track without moving the camera.</summary>
    public void Refresh(TrackModel model)
    {
        _model = model;
        _corner = Math.Min(_corner, model.Track.Corners.Count - 1);
    }

    /// <summary>The point on the ground under a point on the screen, or null when that is sky.</summary>
    public Vector3? GroundUnder(Vector2 screen)
    {
        Vector3 from = ProjectRayOrigin(screen), way = ProjectRayNormal(screen);
        float near = 0;
        for (float far = 5; _model is not null && far < 9000; far *= 1.05f)
        {
            if (Below(far))
            {
                for (int i = 0; i < 12; i++)
                {
                    float middle = (near + far) / 2;
                    (near, far) = Below(middle) ? (near, middle) : (middle, far);
                }

                return from + (way * far);
            }

            near = far;
        }

        return null;

        bool Below(float d)
        {
            var p = from + (way * d);
            return p.Y <= _model!.Ground.Height(p.X, p.Z);
        }
    }

    /// <summary>The point under the mouse at a fixed height, for dragging things level.</summary>
    public Vector3? LevelUnder(Vector2 screen, float height)
    {
        Vector3 from = ProjectRayOrigin(screen), way = ProjectRayNormal(screen);
        float d = (height - from.Y) / way.Y;
        return way.Y < -0.02f && d > 0 ? from + (way * d) : null;
    }

    public void Shift(Vector3 by)
    {
        Riding = false;
        Position += by;
        StayAboveGround();
    }

    public void SetModel(TrackModel model)
    {
        _model = model;
        _corner = -1;
        _rideDistance = model.Track.StartLine;
        if (!Riding)
        {
            Overview();
        }
    }

    /// <summary>Looks down on the whole circuit.</summary>
    public void Overview()
    {
        if (_model is null)
        {
            return;
        }

        Riding = false;
        var t = _model.Track;
        double cx = (t.X.Min() + t.X.Max()) / 2, cy = (t.Y.Min() + t.Y.Max()) / 2;
        var middle = TrackView.ToGodot(cx, cy, t.HeightChange / 2);
        var back = new Vector3(0, 0.78f, 0.62f).Normalized();
        var size = GetViewport().GetVisibleRect().Size;
        var free = new Rect2(PanelSpace, 40, size.X - PanelSpace - 40, size.Y - 140);

        // Back away until the whole lap fits in the part of the screen the panels leave free.
        for (float distance = 500; distance < 12000; distance *= 1.05f)
        {
            LookFrom(middle + (back * distance), middle);
            var points = Enumerable.Range(0, t.Count / 10).Select(i => UnprojectPosition(TrackView.ToGodot(t.X[i * 10], t.Y[i * 10], t.Z[i * 10]))).ToList();
            float left = points.Min(p => p.X), right = points.Max(p => p.X), top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
            if (right - left < free.Size.X && bottom - top < free.Size.Y)
            {
                // Slide the view so the lap sits in the middle of that space.
                float metresPerPixel = 2 * distance * Mathf.Tan(Mathf.DegToRad(Fov / 2)) / size.Y;
                var offset = new Vector2(((left + right) / 2) - free.GetCenter().X, ((top + bottom) / 2) - free.GetCenter().Y);
                Position += ((Basis.X * offset.X) - (Basis.Y * offset.Y)) * metresPerPixel;
                break;
            }
        }
    }

    /// <summary>Moves to the next (1) or previous (-1) corner.</summary>
    public void StepCorner(int step)
    {
        if (_model is not null)
        {
            int count = _model.Track.Corners.Count;
            GoToCorner(_corner < 0 ? (step > 0 ? 0 : count - 1) : (_corner + step + count) % count);
        }
    }

    /// <summary>Looks at a corner's apex from its braking zone.</summary>
    public void GoToCorner(int index)
    {
        if (_model is null)
        {
            return;
        }

        Riding = false;
        _corner = Math.Clamp(index, 0, _model.Track.Corners.Count - 1);
        var corner = _model.Track.Corners[_corner];
        var from = _model.Curve.At(corner.Start - 70);
        var apex = _model.Curve.At(corner.ApexIndex * _model.Track.Spacing);
        LookFrom(TrackView.ToGodot(from.X, from.Y, Math.Max(from.Z, apex.Z) + 16), TrackView.ToGodot(apex.X, apex.Y, apex.Z));
    }

    public void ToggleRide()
    {
        Riding = !Riding && _model is not null;
        _velocity = Vector3.Zero;
        if (Riding && _corner >= 0)
        {
            _rideDistance = _model!.Track.Corners[_corner].Start - 250;
        }
    }

    public void MoveOver(double x, double y)
    {
        if (_model is not null)
        {
            Riding = false;
            var target = TrackView.ToGodot(x, y, _model.Ground.Height(x, y));
            LookFrom(target + new Vector3(0, 90, 130), target);
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } right:
                _looking = right.Pressed;
                UpdateMouse();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle:
                _orbiting = middle.Pressed;
                Riding &= !_orbiting;
                FindPivot();
                UpdateMouse();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Wheel(1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Wheel(-1);
                break;
            case InputEventMouseMotion motion when _looking || _orbiting:
                Turn(-motion.Relative.X * LookSpeed, -motion.Relative.Y * LookSpeed);
                if (_orbiting)
                {
                    Position = _pivot + (Basis.Z * _pivotDistance);
                    StayAboveGround();
                }

                break;
        }
    }

    public override void _Process(double delta)
    {
        float dt = Math.Min((float)delta, 0.1f);
        bool typing = GetViewport().GuiGetFocusOwner() is LineEdit;
        float Keys(Key plus, Key minus) =>
            typing || Input.IsPhysicalKeyPressed(Key.Ctrl) ? 0 : (Input.IsPhysicalKeyPressed(plus) ? 1 : 0) - (Input.IsPhysicalKeyPressed(minus) ? 1 : 0);

        float sideways = Keys(Key.D, Key.A) + Stick(JoyAxis.LeftX);
        float forward = Keys(Key.W, Key.S) - Stick(JoyAxis.LeftY);
        float up = Keys(Key.E, Key.Q) + Stick(JoyAxis.TriggerRight) - Stick(JoyAxis.TriggerLeft);
        if (Riding && Math.Abs(sideways) + Math.Abs(forward) + Math.Abs(up) < 0.05f)
        {
            Ride(dt);
            return;
        }

        Riding = false;
        Turn(-Stick(JoyAxis.RightX) * StickLookSpeed * dt, -Stick(JoyAxis.RightY) * StickLookSpeed * dt);
        bool fast = (!typing && Input.IsPhysicalKeyPressed(Key.Shift)) || Pad.Pressed(JoyButton.LeftStick);
        var wanted = ((Basis.X * sideways) - (Basis.Z * forward) + (Vector3.Up * up)).LimitLength(1) * FlySpeed * (fast ? 4 : 1);
        _velocity = _velocity.Lerp(wanted, 1 - Mathf.Exp(-9 * dt));
        Position += _velocity * dt;
        StayAboveGround();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut)
        {
            (_looking, _orbiting) = (false, false);
            UpdateMouse();
        }
    }

    private static float Stick(JoyAxis axis) => Pad.Axis(axis, 0.15f, 1.6f);

    private void Wheel(int way)
    {
        if (_orbiting)
        {
            _pivotDistance = Math.Clamp(_pivotDistance * (way > 0 ? 0.87f : 1.15f), 5, 6000);
            Position = _pivot + (Basis.Z * _pivotDistance);
        }
        else if (Editing)
        {
            if (GroundUnder(GetViewport().GetMousePosition()) is { } target)
            {
                Shift((target - Position) * (way > 0 ? 0.16f : -0.19f));
            }
        }
        else
        {
            FlySpeed = Math.Clamp(FlySpeed * (way > 0 ? 1.25f : 0.8f), 5, 800);
        }
    }

    private void UpdateMouse() =>
        Input.MouseMode = _looking || _orbiting ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;

    private void Turn(float yaw, float pitch)
    {
        if (yaw != 0 || pitch != 0)
        {
            _yaw += yaw;
            _pitch = Math.Clamp(_pitch + pitch, -1.55f, 1.55f);
            Rotation = new Vector3(_pitch, _yaw, 0);
        }
    }

    private void LookFrom(Vector3 from, Vector3 target)
    {
        Position = from;
        StayAboveGround();
        var way = (target - Position).Normalized();
        _velocity = Vector3.Zero;
        _pitch = Mathf.Asin(way.Y);
        _yaw = Mathf.Atan2(-way.X, -way.Z);
        Rotation = new Vector3(_pitch, _yaw, 0);
    }

    private void Ride(float dt)
    {
        var (track, curve) = (_model!.Track, _model.Curve);
        _rideDistance = (_rideDistance + (curve.Read(track.Speed, _rideDistance) * dt)) % track.Length;
        LookFrom(_model.OnRacingLine(_rideDistance - 9, 2.6), _model.OnRacingLine(_rideDistance + 12, 0.8));
    }

    private void StayAboveGround()
    {
        if (_model is not null && Position.Y < 400)
        {
            float ground = (float)_model.Ground.Height(Position.X, Position.Z);
            Position = Position with { Y = Math.Max(Position.Y, ground + MinHeight) };
        }
    }

    /// <summary>Orbit around the point on the ground in the middle of the view.</summary>
    private void FindPivot()
    {
        var way = -Basis.Z;
        _pivotDistance = 200;
        for (float d = 5; _model is not null && d < 6000; d *= 1.04f)
        {
            var p = Position + (way * d);
            if (p.Y <= _model.Ground.Height(p.X, p.Z))
            {
                _pivotDistance = d;
                break;
            }
        }

        _pivot = Position + (way * _pivotDistance);
    }
}
