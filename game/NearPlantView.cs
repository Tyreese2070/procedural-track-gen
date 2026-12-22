using Godot;
using TrackGen.Core.Scenery;

namespace TrackGen.Game;

/// <summary>Draws the few plants around the camera as real 3D models. Everything further away is a card in <see cref="PlantView"/>.</summary>
public partial class NearPlantView : Node3D
{
    private const string Reach = "near_plants";
    private const float Cell = 32;
    private const float Step = 4; // metres the camera moves before the choice is made again
    private const int Numbers = 16;
    private const int Most = 400; // of one kind

    // Makes the leaves as bright as those on the cards. What tools/blender/build_near_plants.py printed, in the order of PlantKind.
    private static readonly Vector3[] _tones =
    [
        new(0.88f, 0.831f, 0.936f), new(0.961f, 0.902f, 1.033f), new(1.424f, 1.364f, 1.508f), new(1.477f, 1.421f, 1.55f),
        new(1.29f, 1.261f, 1.382f), new(1.316f, 1.279f, 1.375f), new(1.195f, 1.146f, 1.38f), new(1.249f, 1.162f, 1.381f), new(1.215f, 1.145f, 1.309f),
    ];

    private static readonly Lazy<Mesh[]> _models = new(() => [.. PlantView.Photos.Zip(_tones, Load)]);
    private static float _reach;

    private readonly MultiMesh[] _shown = new MultiMesh[PlantView.Photos.Count];
    private readonly float[][] _data = new float[PlantView.Photos.Count][];
    private ILookup<(int, int), Plant> _plants = Array.Empty<Plant>().ToLookup(_ => (0, 0));
    private Vector3 _from = Vector3.Inf;

    /// <summary>How far away plants are still 3D, in metres. 0 turns them off.</summary>
    public static void SetReach(float metres)
    {
        _reach = metres;
        RenderingServer.GlobalShaderParameterSet(Reach, metres);
    }

    public void Show(Planting planting)
    {
        _plants = planting.Plants.ToLookup(p => (Mathf.FloorToInt(p.X / Cell), Mathf.FloorToInt(p.Y / Cell)));
        _from = Vector3.Inf;
    }

    public override void _Ready()
    {
        for (int k = 0; k < _shown.Length; k++)
        {
            _data[k] = new float[Most * Numbers];
            _shown[k] = new MultiMesh
            {
                Mesh = _models.Value[k],
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                InstanceCount = Most,
                VisibleInstanceCount = 0,
            };

            // The cards already cast the shadows.
            AddChild(new MultiMeshInstance3D { Multimesh = _shown[k], CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceSquaredTo(_from) < Step * Step)
        {
            return;
        }

        _from = camera.GlobalPosition;
        float reach = _reach > 0 ? _reach + Step : 0;
        int cells = Mathf.CeilToInt(reach / Cell), x = Mathf.FloorToInt(_from.X / Cell), z = Mathf.FloorToInt(_from.Z / Cell);
        int[] count = new int[_shown.Length];
        for (int i = x - cells; i <= x + cells && reach > 0; i++)
        {
            for (int j = z - cells; j <= z + cells; j++)
            {
                foreach (var p in _plants[(i, j)])
                {
                    int kind = (int)p.Kind;
                    float middle = PlantView.Photos[kind].Middle / PlantView.Photos[kind].Height;
                    float limit = p.Height > 4 ? reach : (reach * 0.6f) + Step;
                    if (count[kind] < Most && _from.DistanceSquaredTo(new Vector3(p.X, p.Z + (middle * p.Height), p.Y)) < limit * limit)
                    {
                        Fill(_data[kind].AsSpan(count[kind]++ * Numbers, Numbers), p, middle);
                    }
                }
            }
        }

        for (int k = 0; k < _shown.Length; k++)
        {
            if (count[k] > 0)
            {
                _shown[k].Buffer = _data[k];
                _shown[k].CustomAabb = new Aabb(_from - (Vector3.One * (reach + 30)), Vector3.One * 2 * (reach + 30));
            }

            _shown[k].VisibleInstanceCount = count[k];
        }
    }

    /// <summary>Three rows of a transform, then four numbers for the shader.</summary>
    private static void Fill(Span<float> d, Plant p, float middle)
    {
        float size = p.Height / PlantView.Photos[(int)p.Kind].Height, cos = Mathf.Cos(p.Turn) * size, sin = Mathf.Sin(p.Turn) * size;
        (d[0], d[1], d[2], d[3]) = (cos, 0, sin, p.X);
        (d[4], d[5], d[6], d[7]) = (0, size, 0, p.Z - 0.25f);
        (d[8], d[9], d[10], d[11]) = (-sin, 0, cos, p.Y);
        (d[12], d[13], d[14], d[15]) = (middle, p.Tint, 0, 0);
    }

    private static Mesh Load((string Name, float Card, float Middle, float Height) plant, Vector3 tone)
    {
        string path = $"res://Assets/plants/near/{plant.Name}";
        var scene = GD.Load<PackedScene>($"{path}.glb").Instantiate();
        var mesh = (Mesh)scene.FindChildren("*", nameof(MeshInstance3D), owned: false).OfType<MeshInstance3D>().Single().Mesh.Duplicate();
        scene.Free();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            bool leaves = s == 1; // as build_near_plants.py writes them
            var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/near_plant.gdshader") };
            look.SetShaderParameter("leafy", leaves);
            look.SetShaderParameter(leaves ? "leaves" : "bark", GD.Load<Texture2D>(leaves ? $"{path}_leaves.png" : $"{path}_bark.jpg"));
            look.SetShaderParameter("height", plant.Height);

            // Broadleaf photos are yellower than European woods. The cards do the same.
            var all = plant.Name.Contains("fir") ? Vector3.One : new Vector3(0.42f, 0.56f, 0.52f);
            look.SetShaderParameter("tone", leaves ? all * tone : all * 0.7f);
            mesh.SurfaceSetMaterial(s, look);
        }

        return mesh;
    }
}
