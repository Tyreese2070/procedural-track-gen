using Godot;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Scenery;

namespace TrackGen.Game;

/// <summary>Draws blades of grass beside the road near the camera. Stretches are made in the background as you arrive.</summary>
public partial class GrassView : Node3D
{
    private const int Numbers = 16;
    private readonly Dictionary<(int Number, int Side), MultiMeshInstance3D?> _shown = [];
    private readonly ShaderMaterial _look = new() { Shader = GD.Load<Shader>("res://Shaders/grass.gdshader") };
    private readonly ArrayMesh _tuft;
    private TrackModel? _model;
    private int _version;

    public GrassView()
    {
        _look.SetShaderParameter("blades", GD.Load<Texture2D>("res://Assets/plants/grass_colour.jpg"));
        _look.SetShaderParameter("cutout", GD.Load<Texture2D>("res://Assets/plants/grass_alpha.jpg"));
        _tuft = MakeTuft();
    }

    /// <summary>How far away grass is drawn, in metres. 0 turns it off.</summary>
    public float Reach
    {
        get;
        set
        {
            field = value;
            _look.SetShaderParameter("reach", value);
        }
    }

    public void SetModel(TrackModel model)
    {
        Visible = model.Track.Terrain != Terrain.Desert;
        _look.SetShaderParameter("dunes", model.Track.Terrain == Terrain.Beach);
        _model = model;
        _version++;
        foreach (var piece in _shown.Values)
        {
            piece?.QueueFree();
        }

        _shown.Clear();
    }

    public override void _Process(double delta)
    {
        if (_model is not { } model || GetViewport().GetCamera3D() is not { } camera)
        {
            return;
        }

        int count = GrassStrip.Count(model);
        for (int i = 0; i < count; i++)
        {
            var p = model.Curve.At((i + 0.5) * GrassStrip.Length);
            float gap = camera.GlobalPosition.DistanceTo(TrackView.ToGodot(p.X, p.Y, p.Z)) - 20;
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
            {
                bool known = _shown.TryGetValue((i, side), out var piece);
                if (!known && gap < Reach + 25)
                {
                    _shown[(i, side)] = null;
                    Grow(model, i, side);
                }
                else if (piece is not null && gap > Reach + 120)
                {
                    piece.QueueFree();
                    _shown.Remove((i, side));
                }
            }
        }
    }

    private async void Grow(TrackModel model, int number, int side)
    {
        int version = _version;
        var middle = model.Curve.At((number + 0.5) * GrassStrip.Length);
        var data = await Task.Run(() =>
        {
            var tufts = GrassStrip.Plant(model, number, side);
            var numbers = new float[tufts.Count * Numbers];
            for (int i = 0; i < tufts.Count; i++)
            {
                var t = tufts[i];
                float c = Mathf.Cos(t.Turn) * t.Size, s = Mathf.Sin(t.Turn) * t.Size;
                int at = i * Numbers;
                (numbers[at], numbers[at + 2], numbers[at + 3]) = (c, s, (float)(t.X - middle.X));
                (numbers[at + 5], numbers[at + 7]) = (t.Size, (float)(t.Z - middle.Z));
                (numbers[at + 8], numbers[at + 10], numbers[at + 11]) = (-s, c, (float)(t.Y - middle.Y));
                numbers[at + 12] = t.Turn / Mathf.Tau;
            }

            return numbers;
        });
        if (version != _version || !IsInsideTree() || data.Length == 0)
        {
            return;
        }

        var piece = new MultiMeshInstance3D
        {
            Layers = 2, // left out of the mirrors
            Position = TrackView.ToGodot(middle.X, middle.Y, middle.Z),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh
            {
                Mesh = _tuft,
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                InstanceCount = data.Length / Numbers,
                Buffer = data,
            },
        };
        AddChild(piece);
        _shown[(number, side)] = piece;
    }

    /// <summary>Two crossed cards, half a metre wide, with their feet at the origin.</summary>
    private ArrayMesh MakeTuft()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int k = 0; k < 2; k++)
        {
            var along = k == 0 ? new Vector3(0.28f, 0, 0) : new Vector3(0, 0, 0.28f);
            foreach (var (u, v) in ((float, float)[])[(0, 1), (0, 0), (1, 0), (0, 1), (1, 0), (1, 1)])
            {
                tool.SetUV(new Vector2(u, v));
                tool.SetNormal(Vector3.Up);
                tool.AddVertex((along * ((u * 2) - 1)) + new Vector3(0, ((1 - v) * 0.14f) - 0.01f, 0));
            }
        }

        tool.SetMaterial(_look);
        return tool.Commit();
    }
}
