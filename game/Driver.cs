using Godot;

namespace TrackGen.Game;

/// <summary>The driver in the car: helmet, shoulders, and arms that follow the steering wheel.</summary>
public partial class Driver : Node3D
{
    private readonly MeshInstance3D _helmet;
    private readonly List<(MeshInstance3D Forearm, MeshInstance3D Hand, float Side)> _arms = [];

    public Driver()
    {
        var suit = new StandardMaterial3D { AlbedoColor = new Color(0.03f, 0.05f, 0.16f), Roughness = 0.9f };
        var gloves = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.2f, 0.03f), Roughness = 0.8f };
        _helmet = Part(new SphereMesh { Radius = 0.128f, Height = 0.262f }, new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/helmet.gdshader") });
        _helmet.Position = new Vector3(0, 0.755f, 0.13f);
        _helmet.Scale = new Vector3(0.94f, 1, 1.1f);
        var chest = Part(new SphereMesh { Radius = 0.2f, Height = 0.4f }, suit);
        chest.Position = new Vector3(0, 0.47f, 0.2f);
        chest.Scale = new Vector3(1.05f, 1, 0.75f);
        foreach (float side in (float[])[-1, 1])
        {
            var upper = Part(new CapsuleMesh { Radius = 0.055f, Height = 1 }, suit);
            Stretch(upper, new Vector3(side * 0.18f, 0.55f, 0.2f), Elbow(side), 0.055f);
            var forearm = Part(new CapsuleMesh { Radius = 0.043f, Height = 1 }, suit);
            var hand = Part(new SphereMesh { Radius = 0.042f, Height = 0.1f }, gloves);
            _arms.Add((forearm, hand, side));
        }
    }

    /// <summary>From the driver's own eyes, the helmet would be in the way.</summary>
    public bool HelmetShown
    {
        set => _helmet.Visible = value;
    }

    /// <summary>Keeps both hands on the wheel.</summary>
    public void Hold(Transform3D wheel)
    {
        foreach (var (forearm, hand, side) in _arms)
        {
            var grip = wheel * new Vector3(side * 0.142f, 0, 0.012f);
            hand.Transform = new Transform3D(wheel.Basis, grip);
            Stretch(forearm, Elbow(side), grip + (wheel.Basis.Z * 0.03f), 0.036f);
        }
    }

    private static Vector3 Elbow(float side) => new(side * 0.23f, 0.43f, 0.06f);

    private static void Stretch(MeshInstance3D part, Vector3 from, Vector3 to, float radius)
    {
        var shape = (CapsuleMesh)part.Mesh;
        (shape.Radius, shape.Height) = (radius, from.DistanceTo(to) + (radius * 2));
        var up = (to - from).Normalized();
        var side = up.Cross(Vector3.Forward).Normalized();
        part.Transform = new Transform3D(new Basis(side, up, side.Cross(up)), (from + to) / 2);
    }

    private MeshInstance3D Part(Mesh mesh, Material look)
    {
        var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = look };
        AddChild(part);
        return part;
    }
}
