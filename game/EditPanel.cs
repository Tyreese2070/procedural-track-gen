using Godot;
using TrackGen.Core.Editing;

namespace TrackGen.Game;

/// <summary>The side panel while editing: tools, and the numbers of whatever is selected.</summary>
public partial class EditPanel : PanelContainer
{
    private const double AutoWidth = 11;
    private const double AutoBank = -1;

    private readonly TrackEditor _editor;
    private readonly VBoxContainer _rows = new();
    private readonly VBoxContainer _corner = new();
    private readonly Label _facts = Ui.Text("", 14, "c3c8cf");
    private readonly Label _title = Ui.Text("", 17);
    private readonly Label _hint = Ui.Text("Click a corner or straight to change it.", 14, "9fb4d0");
    private readonly Label _note = Ui.Text("", 13, "ffb04a");
    private readonly Godot.Timer _settled = new() { OneShot = true, WaitTime = 0.3 };
    private readonly Dictionary<EditTool, Button> _tools = [];
    private readonly List<Action> _refresh = [];
    private readonly Button _undo;
    private readonly Button _redo;
    private readonly Button _lock;
    private readonly Button _remove;
    private readonly Button _start;
    private TrackDesign? _before;
    private object? _moving;

    public EditPanel(TrackEditor editor)
    {
        _editor = editor;
        Visible = false;
        AddThemeStyleboxOverride("panel", Ui.PanelStyle());
        CustomMinimumSize = new Vector2(310, 0);
        _rows.AddThemeConstantOverride("separation", 6);
        _corner.AddThemeConstantOverride("separation", 4);
        AddChild(_rows);
        AddChild(_settled);
        _settled.Timeout += Settle;

        _rows.AddChild(Ui.Text("Edit track", 20));
        _rows.AddChild(_facts);
        _undo = Ui.Button("Undo", editor.Undo);
        _redo = Ui.Button("Redo", editor.Redo);
        _rows.AddChild(Ui.Pair(_undo, _redo));
        _rows.AddChild(Ui.Pair(Tool(EditTool.AddCorner, "Add corner"), Tool(EditTool.AddChicane, "Add chicane")));
        _rows.AddChild(Ui.Pair(Tool(EditTool.RaiseLand, "Raise land"), Tool(EditTool.LowerLand, "Lower land")));
        _rows.AddChild(Ui.Slider("Land tool size", editor.LandRadius, 60, 600, 20, v => editor.LandRadius = v));
        _rows.AddChild(new HSeparator());

        _hint.AutowrapMode = _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _rows.AddChild(_title);
        _rows.AddChild(_hint);
        _rows.AddChild(_corner);
        var kinds = new HBoxContainer();
        foreach (var (name, radius, angle) in new (string, double, double?)[] { ("Hairpin", 18, 165), ("Slow", 28, null), ("Medium", 65, null), ("Fast", 160, null), ("Kink", 350, 22) })
        {
            var button = Ui.Button(name, () => SetKind(radius, angle));
            button.AddThemeFontSizeOverride("font_size", 12);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            kinds.AddChild(button);
        }

        _corner.AddChild(kinds);

        // The radius slider is stretched, so tight corners get as much of it as fast ones.
        AddSlider("Radius", Math.Log(DesignEdits.MinRadius), Math.Log(DesignEdits.MaxRadius), 0.01, v => $"{Math.Exp(v):F0} m", c => Math.Log(c.Radius), (d, i, v) => DesignEdits.SetRadius(d, i, Math.Exp(v)));
        AddSlider("Angle", 5, 175, 1, v => $"{v:F0}°", null, DesignEdits.SetAngle);
        AddSlider("Width", AutoWidth, 20, 0.5, v => v <= AutoWidth ? "Auto" : $"{v:F1} m", c => c.Width ?? AutoWidth, (d, i, v) => d.With(i, d.Corners[i] with { Width = v <= AutoWidth ? null : v }));
        AddSlider("Banking", AutoBank, 15, 0.5, v => v < 0 ? "Auto" : $"{v:F1}°", c => c.Bank ?? AutoBank, (d, i, v) => d.With(i, d.Corners[i] with { Bank = v < 0 ? null : v }));
        AddSlider("Raise road", -25, 25, 0.5, v => $"{v:+0.0;-0.0;0} m", c => c.Lift, (d, i, v) => d.With(i, d.Corners[i] with { Lift = v }));

        _lock = Ui.Button("Lock", editor.ToggleLock);
        _remove = Ui.Button("Remove", editor.RemoveSelected);
        _rows.AddChild(Ui.Pair(_lock, _remove));
        _start = Ui.Button("Put start and pits on this straight", editor.StartHere);
        _rows.AddChild(_start);
        _rows.AddChild(new HSeparator());

        _rows.AddChild(Ui.Pair(Ui.Button("Lock all", () => editor.LockAll(true)), Ui.Button("Unlock all", () => editor.LockAll(false))));
        _rows.AddChild(Ui.Button("Regenerate unlocked corners", () => RegeneratePressed?.Invoke()));
        _rows.AddChild(Ui.Button("Draw a new track", () => DrawPressed?.Invoke()));
        _rows.AddChild(new HSeparator());
        var drive = Ui.Button("Drive from here", () => DrivePressed?.Invoke());
        drive.AddThemeStyleboxOverride("normal", Ui.ButtonStyle("2c7a4b"));
        drive.AddThemeStyleboxOverride("hover", Ui.ButtonStyle("359159"));
        drive.AddThemeStyleboxOverride("pressed", Ui.ButtonStyle("23633c"));
        _rows.AddChild(drive);
        _rows.AddChild(Ui.Pair(Ui.Button("Save track", () => SavePressed?.Invoke()), Ui.Button("Done", () => DonePressed?.Invoke())));
        _rows.AddChild(_note);
        editor.Changed += Refresh;
    }

    public event Action? DonePressed;

    public event Action? DrivePressed;

    public event Action? SavePressed;

    public event Action? RegeneratePressed;

    public event Action? DrawPressed;

    private Button Tool(EditTool tool, string name)
    {
        var button = Ui.Button(name, () => _editor.UseTool(tool));
        button.ToggleMode = true;
        _tools[tool] = button;
        return button;
    }

    private void AddSlider(
        string name, double min, double max, double step, Func<double, string> describe, Func<DesignCorner, double>? read, Func<TrackDesign, int, double, TrackDesign> change)
    {
        var shown = Ui.Text("", 14, "9fb4d0");
        shown.CustomMinimumSize = new Vector2(56, 0);
        shown.HorizontalAlignment = HorizontalAlignment.Right;
        HSlider? slider = null;
        var row = Ui.Slider(name, min, min, max, step, v =>
        {
            shown.Text = describe(v);
            if (_editor.Selected is not int i || _editor.Design.Corners[i].Locked)
            {
                _editor.Say("That is locked. Press L to unlock it.");
                return;
            }

            // Every position of one slider starts from the same design, so going back and forth changes nothing else.
            if (!ReferenceEquals(_moving, slider))
            {
                (_moving, _before) = (slider, _editor.Current);
            }

            _editor.Preview(change(_before!, i, v));
            _editor.Say(_editor.Shape.Problem ?? "");
            _settled.Start();
        });
        slider = row.GetChild<HSlider>(1);
        row.AddChild(shown);
        _corner.AddChild(row);
        _refresh.Add(() =>
        {
            if (ReferenceEquals(_moving, slider) || _editor.Selected is not int i)
            {
                return;
            }

            double value = read?.Invoke(_editor.Current.Corners[i]) ?? Math.Abs(_editor.Shape.Corners[i].Turn) * 180 / Math.PI;
            slider.SetValueNoSignal(value);
            shown.Text = describe(value);
        });
    }

    private void Settle()
    {
        if (_moving is not null)
        {
            (_moving, _before) = (null, null);
            _editor.CommitPreview();
        }
    }

    private void SetKind(double radius, double? angle)
    {
        if (_editor.Selected is not int i)
        {
            return;
        }

        if (_editor.Design.Corners[i].Locked)
        {
            _editor.Say("That is locked. Press L to unlock it.");
            return;
        }

        var next = DesignEdits.SetRadius(_editor.Design, i, radius);
        _editor.Commit(angle is double a ? DesignEdits.SetAngle(next, i, a) : next);
    }

    private void Refresh()
    {
        if (!_editor.Active)
        {
            return;
        }

        var (shape, design) = (_editor.Shape, _editor.Current);
        int count = shape.Corners.Count(c => c.Number is not null);
        var track = _editor.Busy ? null : _editor.Model?.Track;
        string lap = track is null ? "building..." : $"{TimeSpan.FromSeconds(track.LapTime):m\\:ss\\.f}";
        _facts.Text = $"{shape.Length / 1000:F2} km, {count} corners, lap {lap}";
        (_undo.Disabled, _redo.Disabled) = (!_editor.CanUndo, !_editor.CanRedo);
        foreach (var (tool, button) in _tools)
        {
            button.SetPressedNoSignal(_editor.Tool == tool);
        }

        int? selected = _editor.Selected;
        bool corner = selected is not null && !_editor.StraightSelected;
        _corner.Visible = _remove.Visible = corner;
        _title.Visible = _lock.Visible = selected is not null;
        _start.Visible = selected is not null && _editor.StraightSelected;
        _hint.Visible = selected is null;
        if (selected is int i)
        {
            var span = shape.Corners[i];
            int next = design.Next(i);
            double length = shape.Corners[next].Start - span.End + (next == 0 ? shape.Length : 0);
            string speed = track?.Corners.FirstOrDefault(c => c.Number == span.Number) is { } info && corner ? $", {info.MinSpeed * 3.6:F0} km/h" : "";
            _title.Text = _editor.StraightSelected ? $"Straight, {Math.Max(0, length):F0} m"
                : (span.Number is int number ? $"Corner {number}" : "Gentle bend") + (span.Turn > 0 ? ", right" : ", left") + speed;
            _lock.Text = design.Corners[i].Locked ? "Unlock" : "Lock";
        }

        foreach (var action in _refresh)
        {
            action();
        }

        string warnings = track is null ? "" : string.Join("\n", DesignBuilder.Warnings(track));
        _note.Text = _editor.Message.Length > 0 ? _editor.Message : warnings;
        _note.Visible = _note.Text.Length > 0;
        ResetSize();
    }
}
