using Godot;
using TrackGen.Core.Meshing;
using TrackGen.Core.Vehicle;

namespace TrackGen.Game;

/// <summary>
/// The F1 car you see: 1.9 m wide, with a 3.6 m wheelbase. Only the looks: the physics is in the core library.
/// Its nose points along -Z. Made from the Blender model by tools/blender/export_car.py.
/// </summary>
public partial class CarModel : Node3D
{
    private const double HalfWheelbase = 1.8;
    private const float WheelRadius = 0.3535f;
    private const float WheelLock = 1.7f;

    /// <summary>Points from the middle of the steering wheel to the driver.</summary>
    private static readonly Vector3 _column = new Vector3(0, 0.375f, 0.927f).Normalized();

    private readonly List<(Node3D Wheel, Node3D Upright, bool Front)> _corners = [];
    // Blender's parts face the other way, so each keeps this half turn under any other.
    private static readonly Basis _rest = new(Vector3.Up, Mathf.Pi);

    private readonly Node3D _steeringWheel;
    private readonly Driver _driver = new();
    private readonly WheelScreen _screen = new();
    private readonly SubViewport _screenView = new() { Size = WheelScreen.Pixels, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
    private readonly Camera3D _behind = new() { Near = 0.1f, Far = 450, Fov = 20, Current = true, CullMask = 1 };
    private readonly SubViewport _mirrorView = new() { Size = new Vector2I(640, 104), UseHdr2D = true, MeshLodThreshold = 4, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    private readonly Node3D _mirrors = new() { Visible = false };
    private float _steer;
    private float _roll;
    private int _warming;

    public CarModel()
    {
        var model = GD.Load<PackedScene>("res://Assets/car/car.glb").Instantiate<Node3D>();
        AddChild(model);
        _steeringWheel = model.GetNode<Node3D>("SteeringWheel");
        foreach (string corner in (string[])["FL", "FR", "RL", "RR"])
        {
            _corners.Add((model.GetNode<Node3D>($"Wheel_{corner}"), model.GetNode<Node3D>($"Upright_{corner}"), corner[0] == 'F'));
        }

        AddChild(_driver);
        AddScreen();
        AddMirrors();
        Turn();
    }

    /// <summary>False on low graphics, where the mirrors only reflect the sky.</summary>
    public bool RealMirrors { get; set; }

    /// <summary>How the mirrors' view is lit. Without the finishing touches, which the main view adds afterwards.</summary>
    public Godot.Environment MirrorLight
    {
        set => _behind.Environment = value;
    }

    /// <summary>Call every frame while driving.</summary>
    /// <param name="cockpit">The camera is the driver's own eyes.</param>
    /// <param name="state">What the car is doing.</param>
    /// <param name="timer">Lap times, for the steering wheel's screen.</param>
    public void Show(bool cockpit, in CarState state, LapTimer? timer)
    {
        _warming = 0;
        _driver.HelmetShown = !cockpit;
        bool mirrors = cockpit && RealMirrors;
        _mirrors.Visible = mirrors;
        _mirrorView.RenderTargetUpdateMode = mirrors ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (mirrors)
        {
            LookBack();
        }

        if (cockpit)
        {
            _screen.Set(state, timer);
            _screenView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
    }

    /// <summary>
    /// Draws the mirrors and the wheel screen for a moment while a track loads. The graphics card prepares them then,
    /// instead of stuttering when the cockpit view opens.
    /// </summary>
    public void WarmUp() => _warming = 12;

    public override void _Process(double delta)
    {
        if (_warming == 0)
        {
            return;
        }

        _warming--;
        bool draw = _warming > 0;
        _mirrors.Visible = draw && RealMirrors;
        _mirrorView.RenderTargetUpdateMode = _mirrors.Visible ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        _screenView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        LookBack();
    }

    /// <summary>The car is no longer driven.</summary>
    public void Rest()
    {
        Steer(0);
        Show(false, default, null);
    }

    /// <summary>Stands the car on the racing line, with both axles on the road.</summary>
    public void Place(TrackModel model, double distance)
    {
        var front = model.OnRacingLine(distance + HalfWheelbase, 0);
        var rear = model.OnRacingLine(distance - HalfWheelbase, 0);
        var p = model.Curve.At(distance);
        var right = TrackView.ToGodot(p.NormalX, p.NormalY, p.HeightAcross(1) - p.HeightAcross(0)); // leans with the banking
        LookAtFromPosition((front + rear) / 2, front, right.Cross(front - rear).Normalized());
        _roll = (float)(distance / WheelRadius % Math.Tau);
        Turn();
    }

    /// <summary>Turns the front wheels and the steering wheel. Radians at the front wheels, positive to the right.</summary>
    public void Steer(float angle)
    {
        _steer = angle;
        Turn();
    }

    /// <summary>Turns the wheels by the distance the car has moved, in metres.</summary>
    public void Roll(double metres) => _roll = (float)((_roll + (metres / WheelRadius)) % Math.Tau);

    private void Turn()
    {
        foreach (var (wheel, upright, front) in _corners)
        {
            var aim = new Basis(Vector3.Up, front ? -_steer : 0);
            upright.Basis = aim * _rest;
            wheel.Basis = aim * new Basis(Vector3.Right, -_roll) * _rest;
        }

        var turned = new Basis(_column, -Math.Clamp(_steer * 6, -WheelLock, WheelLock));
        _steeringWheel.Basis = turned * _rest;
        _driver.Hold(new Transform3D(turned, _steeringWheel.Position));
    }

    /// <summary>The mirrors' view starts just behind the rear wing.</summary>
    private void LookBack() =>
        _behind.GlobalTransform = GlobalTransform * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), new Vector3(0, 1, 3));

    private void AddScreen()
    {
        _screen.Size = WheelScreen.Pixels;
        _screenView.AddChild(_screen);
        AddChild(_screenView);
        var up = _column.Cross(Vector3.Right).Normalized();
        _steeringWheel.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.092f, 0.051f) },
            Transform = new Transform3D(_rest, Vector3.Zero) * new Transform3D(new Basis(Vector3.Right, up, _column), new Vector3(0, 0.0305f, 0.0039f) + (_column * 0.004f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = _screenView.GetTexture(),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            },
        });
    }

    private void AddMirrors()
    {
        _mirrorView.AddChild(_behind);
        AddChild(_mirrorView);
        AddChild(_mirrors);
        foreach (int side in (int[])[-1, 1])
        {
            var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/mirror.gdshader") };
            look.SetShaderParameter("view", _mirrorView.GetTexture());
            look.SetShaderParameter("half_of", side < 0 ? 0 : 0.5f);
            var facing = new Vector3(side * -0.105f, 0, 0.9945f);
            _mirrors.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(0.146f, 0.047f) },
                Transform = new Transform3D(new Basis(Vector3.Up, side * -0.105f), new Vector3(side * 0.515f, 0.735f, -0.3748f) + (facing * 0.003f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = look,
            });
        }
    }
}
