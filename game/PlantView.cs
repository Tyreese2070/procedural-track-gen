using Godot;
using TrackGen.Core.Scenery;

namespace TrackGen.Game;

/// <summary>Draws all the trees and bushes, in square blocks so that those out of view cost nothing.</summary>
public partial class PlantView : Node3D
{
    private const float Block = 256;
    private const int Numbers = 16;

    // In the order of PlantKind. Sizes are what tools/blender/photograph_plants.py printed: card, middle and height, in metres.
    private static readonly (string Name, float Card, float Middle, float Height)[] _photos =
    [
        ("fir_a", 19.49f, 9.46f, 18.93f),
        ("fir_b", 14.48f, 7.03f, 14.06f),
        ("young_fir_a", 9.09f, 4.41f, 8.83f),
        ("young_fir_b", 8.03f, 3.90f, 7.80f),
        ("broadleaf_a", 29.41f, 9.73f, 19.47f),
        ("broadleaf_b", 6.41f, 2.51f, 5.03f),
        ("broadleaf_c", 4.92f, 2.28f, 4.56f),
        ("bush_a", 2.53f, 1.17f, 2.34f),
        ("bush_b", 1.86f, 0.84f, 1.68f),
    ];

    internal static IReadOnlyList<(string Name, float Card, float Middle, float Height)> Photos => _photos;

    private static readonly Lazy<ShaderMaterial> _look = new(MakeLook);

    /// <summary>Points towards the sun, so plants can be lit from the right side.</summary>
    public static void SetSun(Vector3 towards) => _look.Value.SetShaderParameter("sun", towards);

    /// <summary>Beyond this many metres, only some of the trees are drawn.</summary>
    public static void SetDetail(float metres) => _look.Value.SetShaderParameter("extra_until", metres);

    /// <summary>The slow part, which can run in the background.</summary>
    public static IReadOnlyList<(Vector3 Middle, Aabb Box, float[] Data)> Arrange(Planting planting) =>
    [
        .. planting.Plants
            .GroupBy(p => (Mathf.FloorToInt(p.X / Block), Mathf.FloorToInt(p.Y / Block)))
            .AsParallel().AsOrdered().Select(g =>
            {
                var middle = new Vector3((g.Key.Item1 + 0.5f) * Block, 0, (g.Key.Item2 + 0.5f) * Block);
                var data = new float[g.Count() * Numbers];
                float low = float.MaxValue, high = float.MinValue;
                int at = 0;
                foreach (var p in g)
                {
                    // Three rows of a transform, then four numbers for the shader.
                    data[at] = data[at + 5] = data[at + 10] = p.Height;
                    (data[at + 3], data[at + 7], data[at + 11]) = (p.X - middle.X, p.Z, p.Y - middle.Z);
                    (data[at + 12], data[at + 13], data[at + 14], data[at + 15]) = ((int)p.Kind, p.Turn, p.Tint, p.Extra ? 1 : 0);
                    at += Numbers;
                    (low, high) = (Math.Min(low, p.Z), Math.Max(high, p.Z + p.Height));
                }

                const float Side = Block + 40;
                return (middle, new Aabb(new Vector3(-Side / 2, low - 2, -Side / 2), new Vector3(Side, high - low + 6, Side)), data);
            }),
    ];

    public void Show(IReadOnlyList<(Vector3 Middle, Aabb Box, float[] Data)> blocks)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        var card = new QuadMesh { Material = _look.Value };
        foreach (var (middle, box, data) in blocks)
        {
            AddChild(new MultiMeshInstance3D
            {
                Position = middle,
                Multimesh = new MultiMesh
                {
                    Mesh = card,
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseCustomData = true,
                    InstanceCount = data.Length / Numbers,
                    Buffer = data,
                    CustomAabb = box,
                },
            });
        }
    }

    private static ShaderMaterial MakeLook()
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/plant.gdshader") };
        look.SetShaderParameter("colours", Sheets("colour"));
        look.SetShaderParameter("alphas", Sheets("alpha"));
        look.SetShaderParameter("normals", Sheets("normal"));
        look.SetShaderParameter("sizes", _photos.Select(p => new Vector2(p.Card / p.Height, p.Middle / p.Height)).ToArray());
        return look;
    }

    private static Texture2DArray Sheets(string part)
    {
        var sheets = new Texture2DArray();
        var problem = sheets.CreateFromImages([.. _photos.Select(p => GD.Load<Texture2D>($"res://Assets/plants/{p.Name}_{part}.jpg").GetImage())]);
        return problem == Error.Ok ? sheets : throw new InvalidOperationException($"Could not load the plants' {part}: {problem}");
    }
}
