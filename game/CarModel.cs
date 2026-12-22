using Godot;
using TrackGen.Core.Meshing;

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
    private readonly Node3D _steeringWheel;
    private float _steer;
    private float _roll;

    public CarModel()
    {
        var model = GD.Load<PackedScene>("res://Assets/car/car.glb").Instantiate<Node3D>();
        AddChild(model);
        _steeringWheel = model.GetNode<Node3D>("SteeringWheel");
        foreach (string corner in (string[])["FL", "FR", "RL", "RR"])
        {
            _corners.Add((model.GetNode<Node3D>($"Wheel_{corner}"), model.GetNode<Node3D>($"Upright_{corner}"), corner[0] == 'F'));
        }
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
            upright.Basis = aim;
            wheel.Basis = aim * new Basis(Vector3.Right, -_roll);
        }

        _steeringWheel.Basis = new Basis(_column, -Math.Clamp(_steer * 6, -WheelLock, WheelLock));
    }
}
