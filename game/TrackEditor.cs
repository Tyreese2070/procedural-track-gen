using Godot;
using TrackGen.Core.Editing;
using TrackGen.Core.Meshing;

namespace TrackGen.Game;

public enum EditTool
{
    Select,
    AddCorner,
    AddChicane,
    RaiseLand,
    LowerLand,
}

/// <summary>
/// The handles and lines drawn over the track while editing, and everything the mouse does to them. While you drag,
/// only a line is shown. The real track is rebuilt in the background once you let go.
/// </summary>
public partial class TrackEditor : Control
{
    private const float Reach = 15;
    private const double LandStep = 4;
    private const double DrawingWidth = 3600;

    private static readonly Color Accent = new("ffb04a");
    private static readonly Color Bad = new("ff5a5f");
    private static readonly Color Fresh = new("5ad1ff");
    private static readonly Color LockedColour = new("9aa3ad");

    private readonly FlyCamera _camera;
    private readonly Stack<TrackDesign> _undo = [];
    private readonly Stack<TrackDesign> _redo = [];
    private readonly List<Vector2> _stroke = [];

    private TrackDesign? _design;
    private TrackDesign? _draft;
    private DesignShape? _shape;
    private TrackModel? _model;
    private Vector3[] _line = [];
    private Vector3[] _handles = [];
    private Vector3[] _middles = [];
    private bool _pressed;
    private bool _dragging;
    private bool _panning;
    private bool _stroking;
    private bool _cleaning;
    private Vector2 _pressedAt;
    private Vector3 _grabbed;

    public TrackEditor(FlyCamera camera)
    {
        _camera = camera;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Visible = false;
    }

    /// <summary>The design changed and the track needs rebuilding.</summary>
    public event Action<TrackDesign>? Edited;

    /// <summary>A lap was drawn by hand.</summary>
    public event Action<IReadOnlyList<MapPoint>>? Drawn;

    /// <summary>Something the panel shows has changed.</summary>
    public event Action? Changed;

    public bool Active { get; private set; }

    /// <summary>The finished design, without any half-done drag.</summary>
    public TrackDesign Design => _design!;

    /// <summary>The design as it looks now, in the middle of a drag or slider movement.</summary>
    public TrackDesign Current => _draft ?? _design!;

    public DesignShape Shape => _shape!;

    public TrackModel? Model => _model;

    /// <summary>True until the track on screen is the edited one.</summary>
    public bool Busy => _model?.Track.Design is { } shown ? !ReferenceEquals(shown, _design) : _undo.Count + _redo.Count > 0;

    /// <summary>The selected corner, or the corner before the selected straight.</summary>
    public int? Selected { get; private set; }

    public bool StraightSelected { get; private set; }

    public EditTool Tool { get; private set; }

    public double LandRadius { get; set; } = 200;

    public bool Drawing { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public string Message { get; private set; } = "";

    public void Begin(TrackDesign design, TrackModel model)
    {
        Active = true;
        _undo.Clear();
        _redo.Clear();
        (_design, _draft, _model, Selected, Tool, Drawing, Message) = (design, null, model, null, EditTool.Select, false, "");
        Rework();
    }

    public void End()
    {
        (Active, Drawing, _pressed, _dragging) = (false, false, false, false);
    }

    /// <summary>The rebuilt track is on screen.</summary>
    public void SetModel(TrackModel model)
    {
        _model = model;
        Rework();
    }

    public void Say(string text)
    {
        Message = text;
        Changed?.Invoke();
    }

    /// <summary>Shows a change as a line without building it yet.</summary>
    public void Preview(TrackDesign draft)
    {
        _draft = draft;
        Rework();
    }

    /// <summary>Makes a change final, or explains why it cannot be.</summary>
    public void Commit(TrackDesign? next, string otherwise = "")
    {
        _draft = null;
        string? problem = next is null ? otherwise : DesignShape.Create(next).Problem;
        Message = problem ?? "";
        if (problem is null && !ReferenceEquals(next, _design))
        {
            _undo.Push(_design!);
            _redo.Clear();
            Use(next!);
            return;
        }

        Rework();
    }

    public void CommitPreview() => Commit(_draft ?? _design);

    public void Undo() => Step(_undo, _redo);

    public void Redo() => Step(_redo, _undo);

    public void UseTool(EditTool tool)
    {
        Tool = Tool == tool ? EditTool.Select : tool;
        Say(Tool switch
        {
            EditTool.AddCorner => "Click a straight to put a corner there.",
            EditTool.AddChicane => "Click a straight to put a chicane there.",
            EditTool.RaiseLand or EditTool.LowerLand => "Click the ground. Land next to the road always meets the road.",
            _ => "",
        });
    }

    /// <summary>Leaves the current tool, drawing or selection. False when there was nothing to leave.</summary>
    public bool StopTool()
    {
        bool any = Drawing || Tool != EditTool.Select || Selected is not null;
        (Drawing, Tool, Selected, Message) = (false, EditTool.Select, null, "");
        Changed?.Invoke();
        return any;
    }

    public void Select(int? index, bool straight = false)
    {
        (Selected, StraightSelected) = (index, straight);
        Changed?.Invoke();
    }

    public void SelectNear(double distance)
    {
        if (Active)
        {
            Select(Enumerable.Range(0, Shape.Corners.Count).MinBy(i =>
            {
                double d = Math.Abs(Shape.Corners[i].Middle - distance);
                return Math.Min(d, Shape.Length - d);
            }));
        }
    }

    public void RemoveSelected()
    {
        if (Free(Selected) is not int i || StraightSelected)
        {
            return;
        }

        int before = Design.Corners.Length;
        Commit(DesignEdits.Remove(Design, i), "A track needs at least three corners.");
        if (Design.Corners.Length < before)
        {
            Select(null);
        }
    }

    public void ToggleLock()
    {
        if (Selected is int i)
        {
            Lock(k => k == i || (StraightSelected && k == Design.Next(i)), !Design.Corners[i].Locked);
        }
    }

    public void LockAll(bool locked) => Lock(_ => true, locked);

    /// <summary>Raises or lowers the road at the selected corner, or at both ends of the selected straight.</summary>
    public void Raise(double by)
    {
        if (Free(Selected) is int i)
        {
            var next = Lift(Design, i, Design.Corners[i].Lift + by);
            int end = Design.Next(i);
            Commit(StraightSelected ? Lift(next, end, Design.Corners[end].Lift + by) : next);
        }

        static TrackDesign Lift(TrackDesign d, int index, double lift) =>
            d.With(index, d.Corners[index] with { Lift = Math.Clamp(lift, -25, 25) });
    }

    public void StartHere()
    {
        if (Selected is int i && StraightSelected)
        {
            var next = DesignEdits.StartAfter(Design, i);
            Selected = null;
            Commit(next);
        }
    }

    /// <summary>Where to put the car: before the selected corner, or at the road nearest to the middle of the view.</summary>
    public double DriveFrom()
    {
        var track = _model!.Track;
        if (Selected is int i)
        {
            return StraightSelected ? Shape.Corners[i].End + 10 : Shape.Corners[i].Start - 180;
        }

        var middle = _camera.GroundUnder(new Vector2((Size.X + 330) / 2, Size.Y / 2)) ?? _camera.Position;
        return Enumerable.Range(0, track.Count).MinBy(k => Math.Pow(track.X[k] - middle.X, 2) + Math.Pow(track.Y[k] - middle.Z, 2)) * track.Spacing;
    }

    public void StartDrawing()
    {
        StopTool();
        _stroke.Clear();
        (Drawing, _stroking, _cleaning) = (true, false, false);
        Say("Hold the left mouse button and draw a lap, in the direction you want to drive.");
    }

    public void FinishDrawing(TrackDesign design)
    {
        (Drawing, _cleaning) = (false, false);
        Commit(design);
    }

    public void RejectDrawing(string why)
    {
        _cleaning = false;
        Say(why + " Draw again to have another go.");
    }

    public override void _Process(double delta)
    {
        if (Active && Visible)
        {
            // Letting go over a panel is never reported here, so check for it.
            if ((_pressed || _stroking) && !Input.IsMouseButtonPressed(MouseButton.Left))
            {
                var mouse = GetViewport().GetMousePosition();
                if (_pressed)
                {
                    Release(mouse);
                }
                else
                {
                    FinishStroke();
                }
            }

            QueueRedraw();
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!Active || !IsVisibleInTree())
        {
            return;
        }

        if (Drawing)
        {
            Sketch(input);
            return;
        }

        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } down:
                Press(down.Position, down.ShiftPressed);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } up when _pressed:
                Release(up.Position);
                break;
            case InputEventMouseMotion motion when _pressed:
                Drag(motion.Position);
                break;
        }
    }

    public override void _Draw()
    {
        if (_shape is null || _model is null)
        {
            return;
        }

        if (Drawing)
        {
            DrawSketch();
            return;
        }

        bool changed = _draft is not null || Busy;
        if (changed)
        {
            DrawLine(0, _line.Length, _shape.Problem is null ? Fresh : Bad, 4);
        }

        if (Selected is int chosen)
        {
            var span = _shape.Corners[chosen];
            var (from, to) = StraightSelected ? (span.End, _shape.Corners[Current.Next(chosen)].Start) : (span.Start, span.End);
            int first = (int)(from / LinePiece), last = (int)Math.Ceiling(to / LinePiece);
            DrawLine(first, last < first ? last + _line.Length : last, Accent, 5);
        }

        var mouse = GetViewport().GetMousePosition();
        var (near, nearStraight) = _pressed ? (null, false) : Pick(mouse);
        for (int i = 0; i < _handles.Length; i++)
        {
            if (ShowsStraight(i) && OnScreen(_middles[i]) is { } middle)
            {
                bool on = (Selected == i && StraightSelected) || (near == i && nearStraight);
                float size = on ? 9 : 6;
                DrawColoredPolygon([middle + new Vector2(0, -size), middle + new Vector2(size, 0), middle + new Vector2(0, size), middle + new Vector2(-size, 0)], on ? Accent : new Color(1, 1, 1, 0.75f));
            }

            if (OnScreen(_handles[i]) is { } at)
            {
                bool on = (Selected == i && !StraightSelected) || (near == i && !nearStraight);
                bool locked = Current.Corners[i].Locked;
                float size = (_shape.Corners[i].Number is null ? 5 : 8) + (on ? 3 : 0);
                DrawCircle(at, size + 2, new Color(0, 0, 0, 0.65f));
                DrawCircle(at, size, on ? Accent : locked ? LockedColour : Colors.White);
                if (locked)
                {
                    DrawRect(new Rect2(at - new Vector2(3.5f, 3.5f), new Vector2(7, 7)), new Color("20242a"));
                }
            }
        }

        if (Tool is EditTool.RaiseLand or EditTool.LowerLand && _camera.GroundUnder(mouse) is { } ground)
        {
            var ring = Enumerable.Range(0, 49).Select(k => ground + (new Vector3(MathF.Cos(k * MathF.Tau / 48), 0, MathF.Sin(k * MathF.Tau / 48)) * (float)LandRadius)).Select(OnScreen).ToArray();
            if (ring.All(p => p is not null))
            {
                DrawPolyline([.. ring.Select(p => p!.Value)], Tool == EditTool.RaiseLand ? Accent : Fresh, 3, true);
            }
        }
    }

    private double LinePiece => _shape!.Length / Math.Max(1, _line.Length);

    private void Press(Vector2 at, bool shift)
    {
        GetViewport().GuiReleaseFocus();
        if (Tool != EditTool.Select)
        {
            Apply(at);
            return;
        }

        var (index, straight) = Pick(at);
        if (shift && index is int i)
        {
            Lock(k => k == i || (straight && k == Design.Next(i)), !Design.Corners[i].Locked);
            return;
        }

        (_pressed, _dragging, _pressedAt) = (true, false, at);
        if (index is not null)
        {
            Select(index, straight);
            _grabbed = straight ? _middles[index.Value] : _handles[index.Value];
        }
        else
        {
            _grabbed = _camera.GroundUnder(at) ?? _camera.Position;
            _panning = true;
        }
    }

    private void Drag(Vector2 to)
    {
        if (!_dragging && _pressedAt.DistanceTo(to) < 4)
        {
            return;
        }

        if (_panning)
        {
            _dragging = true;
            if (_camera.LevelUnder(to, _grabbed.Y) is { } now)
            {
                _camera.Shift((_grabbed - now).LimitLength(400));
            }

            return;
        }

        if (!_dragging && Free(Selected) is null)
        {
            _pressed = false;
            return;
        }

        if (Selected is not int i || _camera.LevelUnder(to, _grabbed.Y) is not { } place || _camera.LevelUnder(_pressedAt, _grabbed.Y) is not { } from)
        {
            return;
        }

        _dragging = true;
        var by = new MapPoint(place.X - from.X, place.Z - from.Z);
        Preview(StraightSelected
            ? DesignEdits.MoveStraight(Design, i, by)
            : DesignEdits.MoveCorner(Design, i, new MapPoint(_grabbed.X, _grabbed.Z) + by));
        Say(Shape.Problem ?? "");
    }

    private void Release(Vector2 at)
    {
        Drag(at);
        if (_panning && !_dragging)
        {
            Select(null);
        }
        else if (!_panning && _dragging)
        {
            CommitPreview();
        }

        (_pressed, _dragging, _panning) = (false, false, false);
    }

    private void Apply(Vector2 at)
    {
        if (_camera.GroundUnder(at) is not { } ground)
        {
            return;
        }

        var place = new MapPoint(ground.X, ground.Z);
        if (Tool is EditTool.RaiseLand or EditTool.LowerLand)
        {
            string hint = Message;
            Commit(DesignEdits.ShapeLand(Design, place, LandRadius, Tool == EditTool.RaiseLand ? LandStep : -LandStep));
            Say(hint);
            return;
        }

        // Which straight was meant: the one with the nearest road.
        int nearest = Enumerable.Range(0, Shape.X.Length).MinBy(k => place.Distance(new MapPoint(Shape.X[k], Shape.Y[k])));
        double along = nearest * Shape.Spacing;
        if (place.Distance(new MapPoint(Shape.X[nearest], Shape.Y[nearest])) > 120)
        {
            Say("Click on or near the track.");
            return;
        }

        int before = Shape.Corners.Count(c => c.Middle < along) - 1;
        before = before < 0 ? Design.Corners.Length - 1 : before;
        var tool = Tool;
        Tool = EditTool.Select;
        if (tool == EditTool.AddCorner)
        {
            (Selected, StraightSelected) = (before + 1, false);
            Commit(DesignEdits.AddCorner(Design, before, place));
        }
        else
        {
            Selected = null;
            Commit(DesignEdits.AddChicane(Design, before, place), "That straight is too short for a chicane.");
        }

        if (Message.Length > 0)
        {
            Select(null);
        }
    }

    /// <summary>The corner, unless it is locked.</summary>
    private int? Free(int? index)
    {
        if (index is not int i)
        {
            return null;
        }

        if (Design.Corners[i].Locked || (StraightSelected && Design.Corners[Design.Next(i)].Locked))
        {
            Say("That is locked. Press L to unlock it.");
            return null;
        }

        return i;
    }

    private void Lock(Func<int, bool> which, bool locked)
    {
        // Locking changes nothing you can see, so the track does not need rebuilding.
        var next = Design with { Corners = [.. Design.Corners.Select((c, i) => which(i) ? c with { Locked = locked } : c)] };
        Commit(next);
    }

    private void Step(Stack<TrackDesign> from, Stack<TrackDesign> to)
    {
        if (from.Count > 0 && !_pressed)
        {
            to.Push(Design);
            _draft = null;
            Message = "";
            Use(from.Pop());
        }
    }

    private void Use(TrackDesign design)
    {
        _design = design;
        if (Selected >= design.Corners.Length)
        {
            Selected = null;
        }

        Rework();
        Edited?.Invoke(design);
    }

    /// <summary>Works out where the lines and handles are after any change.</summary>
    private void Rework()
    {
        _shape = DesignShape.Create(Current);
        int n = _shape.X.Length;
        const int Skip = 3;
        _line = [.. Enumerable.Range(0, n / Skip).Select(i => OnGround(_shape.X[i * Skip], _shape.Y[i * Skip]))];
        _handles = [.. _shape.Corners.Select(c => OnGround(c.Apex.X, c.Apex.Y))];
        _middles = [.. _shape.Corners.Select((c, i) =>
        {
            double to = _shape.Corners[Current.Next(i)].Start, middle = c.End + ((to - c.End + (to < c.End ? _shape.Length : 0)) / 2);
            int k = (int)(middle / _shape.Spacing) % n;
            return OnGround(_shape.X[k], _shape.Y[k]);
        })];
        Changed?.Invoke();
    }

    private Vector3 OnGround(double x, double y) => TrackView.ToGodot(x, y, _model!.Ground.Height(x, y) + 0.5);

    private Vector2? OnScreen(Vector3 at) => _camera.IsPositionBehind(at) ? null : _camera.UnprojectPosition(at);

    /// <summary>Very short straights have no handle, and none when they look tiny from here.</summary>
    private bool ShowsStraight(int i) =>
        _middles[i].DistanceTo(_handles[i]) > 40
        && OnScreen(_middles[i]) is { } middle && OnScreen(_handles[i]) is { } a && OnScreen(_handles[Current.Next(i)]) is { } b
        && middle.DistanceTo(a) > 26 && middle.DistanceTo(b) > 26;

    private (int? Index, bool Straight) Pick(Vector2 at)
    {
        (int? Index, bool Straight) best = (null, false);
        float closest = Reach;
        for (int i = 0; i < _handles.Length; i++)
        {
            if (OnScreen(_handles[i]) is { } corner && corner.DistanceTo(at) < closest)
            {
                (closest, best) = (corner.DistanceTo(at), (i, false));
            }

            if (ShowsStraight(i) && OnScreen(_middles[i]) is { } middle && middle.DistanceTo(at) < closest)
            {
                (closest, best) = (middle.DistanceTo(at), (i, true));
            }
        }

        return best;
    }

    private void DrawLine(int from, int to, Color colour, float width)
    {
        var points = new List<Vector2>();
        for (int i = from; i <= to; i++)
        {
            if (OnScreen(_line[i % _line.Length]) is { } p)
            {
                points.Add(p);
            }
            else
            {
                Flush();
            }
        }

        Flush();

        void Flush()
        {
            if (points.Count > 1)
            {
                DrawPolyline([.. points], colour, width, true);
            }

            points.Clear();
        }
    }

    private float MetresPerPixel => (float)DrawingWidth / Math.Max(1, Size.X - 340);

    private void Sketch(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } down when !_cleaning:
                _stroke.Clear();
                _stroke.Add(down.Position);
                _stroking = true;
                break;
            case InputEventMouseMotion motion when _stroking && _stroke[^1].DistanceTo(motion.Position) > 3:
                _stroke.Add(motion.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _stroking:
                FinishStroke();
                break;
        }

        if (input is InputEventMouse)
        {
            GetViewport().SetInputAsHandled(); // the camera stays put behind the drawing
        }
    }

    private void FinishStroke()
    {
        (_stroking, _cleaning) = (false, true);
        Say("Working out the corners...");
        var middle = Size / 2;
        Drawn?.Invoke([.. _stroke.Select(p => new MapPoint((p.X - middle.X) * MetresPerPixel, (p.Y - middle.Y) * MetresPerPixel))]);
    }

    private void DrawSketch()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("1d2329"));
        float cell = 100 / MetresPerPixel;
        var middle = Size / 2;
        for (int i = -60; i <= 60; i++)
        {
            var colour = new Color(1, 1, 1, i % 5 == 0 ? 0.14f : 0.05f);
            DrawLine(new Vector2(middle.X + (i * cell), 0), new Vector2(middle.X + (i * cell), Size.Y), colour);
            DrawLine(new Vector2(0, middle.Y + (i * cell)), new Vector2(Size.X, middle.Y + (i * cell)), colour);
        }

        var font = GetThemeDefaultFont();
        DrawString(font, new Vector2(350, 34), "Bright lines are 500 m apart", HorizontalAlignment.Left, -1, 14, new Color(1, 1, 1, 0.6f));
        if (_stroke.Count == 0)
        {
            return;
        }

        if (_stroke.Count > 1)
        {
            DrawPolyline([.. _stroke], Colors.White, 5, true);
        }

        DrawCircle(_stroke[0], 9, Accent);
        double metres = _stroke.Zip(_stroke.Skip(1), (a, b) => (double)a.DistanceTo(b)).Sum() * MetresPerPixel;
        DrawString(font, _stroke[^1] + new Vector2(16, -12), $"{metres / 1000:F1} km", HorizontalAlignment.Left, -1, 18, Colors.White);
    }
}
