using Godot;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;

namespace TrackGen.Game;

/// <summary>Draws everything built beside the track. All objects of one kind are drawn together, which keeps it fast.</summary>
public partial class PropView : Node3D
{
    private const int Numbers = 16;
    private static readonly Vector2 _sheet = new(1024, 1652);

    private static readonly Lazy<ShaderMaterial> _solid = new(() =>
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/prop.gdshader") };
        look.SetShaderParameter("signs", GD.Load<Texture2D>("res://Assets/signs/signs.png"));
        look.SetShaderParameter("concrete_colour", GD.Load<Texture2D>("res://Assets/textures/concrete_colour.jpg"));
        return look;
    });

    private static readonly Lazy<ShaderMaterial> _crowd = new(() => new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/crowd.gdshader") });
    private static readonly Dictionary<PropKind, (ArrayMesh Solid, ArrayMesh? Crowd)> _shapes = [];

    public void Show(IReadOnlyList<Prop> props)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        foreach (var kind in props.GroupBy(p => p.Kind))
        {
            if (!_shapes.TryGetValue(kind.Key, out var shape))
            {
                shape = (TrackView.ToMesh(PropModels.Solid(kind.Key)), PropModels.Crowd(kind.Key) is { } people ? TrackView.ToMesh(people) : null);
                _shapes[kind.Key] = shape;
            }

            float[] data = [.. kind.SelectMany(Numbered)];
            Add($"{kind.Key}", shape.Solid, _solid.Value, data, GeometryInstance3D.ShadowCastingSetting.On);
            if (shape.Crowd is not null)
            {
                Add("Crowd", shape.Crowd, _crowd.Value, data, GeometryInstance3D.ShadowCastingSetting.Off);
            }
        }
    }

    private void Add(string name, ArrayMesh mesh, Material look, float[] data, GeometryInstance3D.ShadowCastingSetting shadow) =>
        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            MaterialOverride = look,
            CastShadow = shadow,
            Multimesh = new MultiMesh
            {
                Mesh = mesh,
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                InstanceCount = data.Length / Numbers,
                Buffer = data,
            },
        });

    /// <summary>Three rows of a transform, then four numbers for the shader.</summary>
    private static float[] Numbered(Prop p)
    {
        var part = p.Kind switch
        {
            PropKind.AdBoard or PropKind.BridgeSign => Part(0, (p.Variant * 160) + 2, 1024, 156),
            PropKind.BrakeBoard => Part((p.Variant * 341) + 1, 1281, 338, 370),
            PropKind.Building or PropKind.BuildingRound or PropKind.BuildingRoof => new Vector4(p.Variant, (float)p.ScaleX, (float)p.ScaleY, (float)p.ScaleZ),
            _ => new Vector4(p.Variant, 0, 0, 0),
        };
        return
        [
            (float)(p.BackY * p.ScaleX), 0, (float)(p.BackX * p.ScaleY), (float)p.X,
            (float)(p.Slope * p.ScaleX), (float)p.ScaleZ, 0, (float)p.Z,
            (float)(-p.BackX * p.ScaleX), 0, (float)(p.BackY * p.ScaleY), (float)p.Y,
            part.X, part.Y, part.Z, part.W,
        ];
    }

    private static Vector4 Part(float x, float y, float wide, float high) => new(x / _sheet.X, y / _sheet.Y, wide / _sheet.X, high / _sheet.Y);
}
