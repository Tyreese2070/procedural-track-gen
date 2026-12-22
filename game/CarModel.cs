using Godot;
using TrackGen.Core.Meshing;

namespace TrackGen.Game;

/// <summary>
/// A plain, true-size F1-style car for judging scale: 5.5 m long, 2 m wide, 0.95 m high, 3.6 m wheelbase.
/// Only the looks: the physics is in the core library. Its nose points along -Z.
/// </summary>
public partial class CarModel : Node3D
{
    private const double HalfWheelbase = 1.8;

    private readonly StandardMaterial3D _paint = new() { AlbedoColor = new Color("c4161c"), Roughness = 0.35f };
    private readonly StandardMaterial3D _carbon = new() { AlbedoColor = new Color("17181a"), Roughness = 0.6f };
    private readonly StandardMaterial3D _tyre = new() { AlbedoColor = new Color("0c0c0d"), Roughness = 0.95f };
    private readonly StandardMaterial3D _yellow = new() { AlbedoColor = new Color("f2c21a"), Roughness = 0.3f };
    private readonly List<MeshInstance3D> _frontWheels = [];
    private readonly MeshInstance3D _helmet;

    public CarModel()
    {
        // Sizes are width, height, length. Heights are measured from the road.
        Box(_carbon, new Vector3(1.5f, 0.05f, 3.4f), new Vector3(0, 0.07f, 0.15f)); // floor
        Box(_paint, new Vector3(0.62f, 0.5f, 2.2f), new Vector3(0, 0.36f, -0.35f)); // cockpit tub
        Box(_paint, new Vector3(0.34f, 0.24f, 1.5f), new Vector3(0, 0.3f, -2.0f)); // nose
        Box(_paint, new Vector3(1.4f, 0.4f, 1.7f), new Vector3(0, 0.32f, 0.35f)); // sidepods
        Box(_paint, new Vector3(0.4f, 0.5f, 1.5f), new Vector3(0, 0.62f, 1.0f)); // engine cover
        Box(_paint, new Vector3(0.24f, 0.2f, 0.5f), new Vector3(0, 0.85f, 0.45f)); // air intake
        Box(_carbon, new Vector3(2, 0.05f, 0.5f), new Vector3(0, 0.13f, -2.5f)); // front wing
        Box(_carbon, new Vector3(1, 0.05f, 0.35f), new Vector3(0, 0.88f, 2.55f)); // rear wing
        foreach (int side in (int[])[-1, 1])
        {
            Box(_paint, new Vector3(0.04f, 0.25f, 0.55f), new Vector3(side * 0.98f, 0.2f, -2.48f));
            Box(_paint, new Vector3(0.04f, 0.55f, 0.5f), new Vector3(side * 0.5f, 0.66f, 2.5f));
            Wheel(side, -HalfWheelbase, 0.305f);
            Wheel(side, HalfWheelbase, 0.405f);
        }

        Box(_carbon, new Vector3(1.4f, 0.05f, 0.08f), new Vector3(0, 0.36f, (float)-HalfWheelbase)); // axles
        Box(_carbon, new Vector3(1.3f, 0.05f, 0.08f), new Vector3(0, 0.36f, (float)HalfWheelbase));
        _helmet = Add(new SphereMesh { Radius = 0.14f, Height = 0.28f }, _yellow, new Vector3(0, 0.72f, -0.1f));
    }

    /// <summary>Stands the car on the racing line, with both axles on the road.</summary>
    public void Place(TrackModel model, double distance)
    {
        var front = model.OnRacingLine(distance + HalfWheelbase, 0);
        var rear = model.OnRacingLine(distance - HalfWheelbase, 0);
        var p = model.Curve.At(distance);
        var right = TrackView.ToGodot(p.NormalX, p.NormalY, p.HeightAcross(1) - p.HeightAcross(0)); // leans with the banking
        LookAtFromPosition((front + rear) / 2, front, right.Cross(front - rear).Normalized());
    }

    /// <summary>Turns the front wheels. Radians, positive to the right.</summary>
    public void Steer(float angle)
    {
        foreach (var wheel in _frontWheels)
        {
            wheel.Rotation = new Vector3(0, -angle, Mathf.Pi / 2);
        }
    }

    /// <summary>The helmet is hidden in cockpit view, because the camera sits inside it.</summary>
    public void ShowDriver(bool on) => _helmet.Visible = on;

    private void Wheel(int side, double along, float width)
    {
        var wheel = Add(
            new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = width, RadialSegments = 28 },
            _tyre,
            new Vector3(side * (1 - (width / 2)), 0.36f, (float)along));
        wheel.Rotation = new Vector3(0, 0, Mathf.Pi / 2);
        if (along < 0)
        {
            _frontWheels.Add(wheel);
        }
    }

    private void Box(Material material, Vector3 size, Vector3 at) => Add(new BoxMesh { Size = size }, material, at);

    private MeshInstance3D Add(Mesh mesh, Material material, Vector3 at)
    {
        var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at };
        AddChild(part);
        return part;
    }
}
