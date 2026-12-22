using Godot;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;
using TrackGen.Core.Track;

namespace TrackGen.Game;

public enum RoadColour
{
    Tarmac,
    Speed,
    Elevation,
    Gradient,
}

/// <summary>Shows a finished track model. All the shapes are worked out in the core library.</summary>
public partial class TrackView : Node3D
{
    private readonly ShaderMaterial _road = Load("road", "asphalt");
    private readonly ShaderMaterial _land = Load("land", "grass", "forest_floor", "sand", "asphalt");
    private readonly ShaderMaterial _line = Load("racing_line");
    private readonly ShaderMaterial _kerb = Load("kerb", "concrete");
    private readonly ShaderMaterial _runoff = Load("runoff", "gravel", "asphalt", "grass");
    private readonly ShaderMaterial _barrier = Load("barrier", "concrete");
    private readonly ShaderMaterial _bridge = Load("bridge", "concrete");
    private readonly ShaderMaterial _sea = Load("sea");
    private readonly ShaderMaterial _fence = Load("fence");
    private readonly StandardMaterial3D _paint = new() { AlbedoColor = new Color(0.9f, 0.9f, 0.9f), Roughness = 0.8f };
    private readonly PlantView _plants = new();
    private readonly NearPlantView _nearPlants = new();
    private readonly GrassView _grass = new();
    private readonly PropView _props = new();
    private Node3D? _lines;
    private Node3D? _numbers;
    private bool _showLine = true;
    private bool _showNumbers = true;

    public TrackModel? Model { get; private set; }

    /// <summary>The one place core positions (x east, y south, z up) become Godot positions (y up).</summary>
    public static Vector3 ToGodot(double x, double y, double z) => new((float)x, (float)z, (float)y);

    public void SetColour(RoadColour colour) => _road.SetShaderParameter("mode", (int)colour);

    public void ShowLine(bool on)
    {
        _showLine = on;
        _lines?.Visible = on;
    }

    public void ShowNumbers(bool on)
    {
        _showNumbers = on;
        _numbers?.Visible = on;
    }

    /// <summary>Seen from low down, far corner numbers would pile up on the horizon, so hide those.</summary>
    public override void _Process(double delta)
    {
        if (_numbers is null || !_showNumbers || GetViewport().GetCamera3D() is not { } camera)
        {
            return;
        }

        foreach (var sign in _numbers.GetChildren().OfType<Label3D>())
        {
            var gap = camera.GlobalPosition - sign.GlobalPosition;
            sign.Visible = gap.Length() < 700 || gap.Y > gap.Length() * 0.2f;
        }
    }

    /// <summary>How much greenery to draw.</summary>
    public void SetQuality(Quality quality)
    {
        _grass.Reach = quality switch { Quality.Low => 0, Quality.Medium => 55, _ => 90 };
        NearPlantView.SetReach(quality switch { Quality.Low => 0, Quality.Medium => 55, _ => 80 });
        PlantView.SetDetail(quality switch { Quality.Low => 220, Quality.Medium => 330, _ => 520 });
    }

    /// <param name="model">The track to show.</param>
    /// <param name="plants">Its trees, from <see cref="PlantView.Arrange"/>.</param>
    public void Display(TrackModel model, IReadOnlyList<(Vector3 Middle, Aabb Box, float[] Data)> plants)
    {
        if (_plants.GetParent() is null)
        {
            AddChild(_plants);
            AddChild(_nearPlants);
            AddChild(_grass);
            AddChild(_props);
        }

        _plants.Show(plants);
        _nearPlants.Show(model.Planting);
        _grass.SetModel(model);
        _props.Show(model.Trackside.Props);
        ShowForestFloor(model.Planting.Forest);
        var terrain = model.Track.Terrain;
        _land.SetShaderParameter("terrain", (int)terrain);
        _land.SetShaderParameter("sea", (float)(model.Ground.Around.SeaLevel ?? -1000));
        _runoff.SetShaderParameter("edge_colour", terrain == Terrain.Desert ? new Vector3(0.36f, 0.26f, 0.16f) : new Vector3(0.055f, 0.076f, 0.02f));
        foreach (var child in GetChildren().Where(c => c is not (PlantView or NearPlantView or GrassView or PropView)))
        {
            RemoveChild(child);
            child.QueueFree();
        }

        Model = model;
        _lines = new Node3D { Name = "RacingLine", Visible = _showLine };
        _numbers = new Node3D { Name = "CornerNumbers", Visible = _showNumbers };
        AddChild(_lines);
        AddChild(_numbers);
        foreach (var mesh in model.Meshes)
        {
            var instance = new MeshInstance3D
            {
                Name = mesh.Name,
                Mesh = ToMesh(mesh),
                MaterialOverride = mesh.Kind switch
                {
                    MeshKind.Road => _road,
                    MeshKind.RacingLine => _line,
                    MeshKind.Paint => _paint,
                    MeshKind.Kerb => _kerb,
                    MeshKind.Runoff or MeshKind.Service => _runoff,
                    MeshKind.Barrier => _barrier,
                    MeshKind.Fence => _fence,
                    MeshKind.Bridge => _bridge,
                    MeshKind.Sea => _sea,
                    _ => _land,
                },
                CastShadow = mesh.Kind is MeshKind.Land or MeshKind.Barrier or MeshKind.Bridge
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off,
            };
            (mesh.Kind == MeshKind.RacingLine ? _lines : this).AddChild(instance);
        }

        _road.SetShaderParameter("top_speed", (float)model.Track.TopSpeed);
        _road.SetShaderParameter("height_range", (float)model.Track.HeightChange);
        foreach (var corner in model.Track.Corners)
        {
            _numbers.AddChild(NumberSign(model, corner));
        }
    }

    private void ShowForestFloor(ForestMap forest)
    {
        byte[] cover = [.. forest.Floor().Select(f => (byte)(f * 255))];
        var image = Image.CreateFromData(forest.CellsX, forest.CellsY, false, Image.Format.R8, cover);
        _land.SetShaderParameter("forest", ImageTexture.CreateFromImage(image));
        const float Cell = (float)ForestMap.Cell;
        _land.SetShaderParameter("forest_area", new Vector4(
            (float)forest.Left - (Cell / 2), (float)forest.Top - (Cell / 2), 1 / (forest.CellsX * Cell), 1 / (forest.CellsY * Cell)));
    }

    private static Label3D NumberSign(TrackModel model, CornerInfo corner)
    {
        var p = model.Curve.At(corner.ApexIndex * model.Track.Spacing);
        return new Label3D
        {
            Text = corner.Name is null ? $"{corner.Number}" : $"{corner.Number} {corner.Name}",
            Position = ToGodot(p.X, p.Y, p.Z + 9),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FixedSize = true,
            NoDepthTest = true,
            PixelSize = 0.0007f,
            FontSize = 34,
            OutlineSize = 12,
            Modulate = corner.OvertakingSpot ? new Color("ffb04a") : Colors.White,
        };
    }

    internal static ArrayMesh ToMesh(MeshData data)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = Vectors(data.Positions);
        arrays[(int)Mesh.ArrayType.Normal] = Vectors(data.Normals);
        arrays[(int)Mesh.ArrayType.Index] = data.Indices;
        if (data.Edges.Length > 0)
        {
            arrays[(int)Mesh.ArrayType.TexUV] = Pairs(data.Edges);
            arrays[(int)Mesh.ArrayType.TexUV2] = Pairs(data.Data);
        }

        if (data.Colours.Length > 0)
        {
            arrays[(int)Mesh.ArrayType.Color] = data.Colours.Chunk(4).Select(c => new Color(c[0], c[1], c[2], c[3])).ToArray();
        }

        Mesh.ArrayFormat format = 0;
        if (data.Wear.Length > 0)
        {
            arrays[(int)Mesh.ArrayType.Custom0] = data.Wear;
            format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        }

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: format);
        return mesh;
    }

    private static Vector3[] Vectors(float[] v)
    {
        var result = new Vector3[v.Length / 3];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = ToGodot(v[i * 3], v[(i * 3) + 1], v[(i * 3) + 2]);
        }

        return result;
    }

    private static Vector2[] Pairs(float[] v)
    {
        var result = new Vector2[v.Length / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Vector2(v[i * 2], v[(i * 2) + 1]);
        }

        return result;
    }

    /// <param name="name">The shader.</param>
    /// <param name="surfaces">The photo textures it uses, such as "grass".</param>
    private static ShaderMaterial Load(string name, params string[] surfaces)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>($"res://Shaders/{name}.gdshader") };
        foreach (string surface in surfaces)
        {
            foreach (string part in (string[])["colour", "normal", "rough"])
            {
                material.SetShaderParameter($"{surface}_{part}", GD.Load<Texture2D>($"res://Assets/textures/{surface}_{part}.jpg"));
            }
        }

        return material;
    }
}

internal static class TrackModelExtensions
{
    /// <summary>A point on the racing line, some height above the road.</summary>
    public static Vector3 OnRacingLine(this TrackModel model, double distance, double height)
    {
        var p = model.Curve.At(distance);
        double offset = model.Curve.Read(model.Track.LineOffset, distance);
        return TrackView.ToGodot(p.X + (p.NormalX * offset), p.Y + (p.NormalY * offset), p.HeightAcross(offset) + height);
    }
}
