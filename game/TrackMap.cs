using Godot;
using TrackGen.Core.Track;

namespace TrackGen.Game;

/// <summary>Small top-down map with north up. Click it to move the camera there.</summary>
public partial class TrackMap : Control
{
    private const float Border = 28;

    private Vector2[] _outline = [];
    private Vector2 _centre;
    private Vector2 _start;
    private float _scale = 1;

    public event Action<double, double>? Clicked;

    public Camera3D? Camera { get; set; }

    public void SetTrack(Circuit track)
    {
        double x0 = track.X.Min(), x1 = track.X.Max(), y0 = track.Y.Min(), y1 = track.Y.Max();
        _centre = new Vector2((float)(x0 + x1) / 2, (float)(y0 + y1) / 2);
        _scale = (float)Math.Min((Size.X - Border) / (x1 - x0), (Size.Y - Border) / (y1 - y0));
        _outline = [.. Enumerable.Range(0, track.Count + 1).Where(i => i % 3 == 0 || i == track.Count).Select(i => At(track, i))];
        _start = At(track, (int)(track.StartLine / track.Spacing));
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        DrawStyleBox(Ui.PanelStyle(), new Rect2(Vector2.Zero, Size));
        if (_outline.Length == 0)
        {
            return;
        }

        DrawPolyline(_outline, Colors.White, 2.5f, true);
        DrawCircle(_start, 4, new Color("e5484d"));
        if (Camera is not null)
        {
            var margin = new Vector2(10, 10);
            var at = ToMap(Camera.Position.X, Camera.Position.Z).Clamp(margin, Size - margin);
            var way = new Vector2(-Camera.Basis.Z.X, -Camera.Basis.Z.Z);
            way = way.LengthSquared() > 1e-6f ? way.Normalized() : Vector2.Up;
            var side = way.Orthogonal() * 5;
            DrawColoredPolygon([at + (way * 10), at - (way * 5) + side, at - (way * 5) - side], new Color("ffb04a"));
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (_outline.Length > 0 && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            var world = ((click.Position - (Size / 2)) / _scale) + _centre;
            Clicked?.Invoke(world.X, world.Y);
            AcceptEvent();
        }
    }

    private Vector2 At(Circuit track, int i) => ToMap(track.X[i % track.Count], track.Y[i % track.Count]);

    private Vector2 ToMap(double x, double y) => ((new Vector2((float)x, (float)y) - _centre) * _scale) + (Size / 2);
}
