using Godot;
using TrackGen.Core.Editing;

namespace TrackGen.Game;

/// <summary>Automated check of the editor, using real mouse and key events.</summary>
public partial class Main
{
    private async Task CheckEditing()
    {
        void Report(string what, bool ok) =>
            GD.Print($"{(ok ? "OK  " : "FAIL")} {what}{(ok ? "" : $" [selected {_editor.Selected}, straight {_editor.StraightSelected}, tool {_editor.Tool}, says '{_editor.Message}']")}");
        void Button(MouseButton button, bool down, Vector2 at, bool shift = false) =>
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = at, GlobalPosition = at, ShiftPressed = shift });
        void Move(Vector2 at) => Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        async Task Tap(Key key, bool ctrl = false)
        {
            foreach (bool down in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down, CtrlPressed = ctrl });
                await Frames(3);
            }
        }

        async Task Click(Vector2 at, bool shift = false)
        {
            Button(MouseButton.Left, true, at, shift);
            await Frames(2);
            Button(MouseButton.Left, false, at, shift);
            await Frames(3);
        }

        async Task DragTo(Vector2 from, Vector2 to)
        {
            Button(MouseButton.Left, true, from);
            await Frames(2);
            for (int i = 1; i <= 6; i++)
            {
                Move(from.Lerp(to, i / 6f));
                await Frames(2);
            }

            Button(MouseButton.Left, false, to);
            await Frames(3);
        }

        async Task Built()
        {
            for (int i = 0; i < 6000 && _editor.Busy; i++)
            {
                await Frames(1);
            }

            await Frames(3);
        }

        Vector2 Screen(MapPoint p) => _camera.UnprojectPosition(TrackView.ToGodot(p.X, p.Y, _view.Model!.Ground.Height(p.X, p.Y) + 0.5));
        static MapPoint Middle(DesignShape s, int i)
        {
            int k = (int)((s.Corners[i].End + s.Corners[i + 1].Start) / 2 / s.Spacing);
            return new MapPoint(s.X[k], s.Y[k]);
        }

        await Tap(Key.Tab);
        Report("Tab starts editing", _editor.Active && _editPanel.Visible && !_panel.Visible);
        var original = _editor.Design;
        int corner = Enumerable.Range(2, original.Corners.Length - 4).First(i => original.Corners[i].Points.Length == 1 && !original.Corners[i].Gentle);

        GD.Print($"Corner {corner}, apexes {string.Join(" ", _editor.Shape.Corners.Select(c => Screen(c.Apex).ToString("F0")))}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var at = Screen(_editor.Shape.Corners[corner].Apex);
        var view = _camera.Position;
        await DragTo(at, at + new Vector2(14, 10));
        long dragged = clock.ElapsedMilliseconds;
        await Built();
        Report($"Dragging a corner moves it ({_editor.Shape.Corners[corner].Apex.Distance(DesignShape.Create(original).Corners[corner].Apex):F0} m, rebuilt in {clock.ElapsedMilliseconds - dragged} ms)", _editor.Selected == corner && _editor.Shape.Corners[corner].Apex.Distance(DesignShape.Create(original).Corners[corner].Apex) > 10);
        Report("The camera stays put", _camera.Position.DistanceTo(view) < 0.1);
        Report("The new track is on screen", ReferenceEquals(_view.Model!.Track.Design, _editor.Design));
        await Tap(Key.Z, ctrl: true);
        await Built();
        Report("Ctrl+Z undoes it", ReferenceEquals(_editor.Design, original));
        await Tap(Key.Y, ctrl: true);
        await Built();
        Report("Ctrl+Y does it again", !ReferenceEquals(_editor.Design, original));
        await Tap(Key.Z, ctrl: true);

        await Tap(Key.Pageup);
        Report("PgUp raises the corner", _editor.Design.Corners[corner].Lift == 1);
        await Tap(Key.L);
        Report("L locks the corner", _editor.Design.Corners[corner].Locked);
        await Built();
        var before = _editor.Design;
        at = Screen(_editor.Shape.Corners[corner].Apex);
        await DragTo(at, at + new Vector2(20, 10));
        Report("A locked corner cannot be dragged", ReferenceEquals(before, _editor.Design));
        await Click(at, shift: true);
        Report("Shift+click unlocks it", !_editor.Design.Corners[corner].Locked);

        int count = _editor.Design.Corners.Length;
        await Tap(Key.Delete);
        Report("Delete removes a corner", _editor.Design.Corners.Length == count - 1);
        await Built();

        int straight = Enumerable.Range(0, count - 2).MaxBy(i => _editor.Shape.Corners[i + 1].Start - _editor.Shape.Corners[i].End);
        _editor.UseTool(EditTool.AddCorner);
        await Click(Screen(Middle(_editor.Shape, straight)));
        Report("Add corner", _editor.Design.Corners.Length == count && _editor.Selected == straight + 1);
        await Tap(Key.Z, ctrl: true);
        await Built();
        _editor.UseTool(EditTool.AddChicane);
        await Click(Screen(Middle(_editor.Shape, straight)));
        Report("Add chicane", _editor.Design.Corners.Length == count + 2);
        await Tap(Key.Z, ctrl: true);
        await Built();

        at = Screen(Middle(_editor.Shape, straight));
        before = _editor.Design;
        await DragTo(at, at + new Vector2(8, 8));
        Report($"Dragging a straight ({_editor.Message})", _editor.StraightSelected && (!ReferenceEquals(before, _editor.Design) || _editor.Message.Length > 0));
        await Tap(Key.Escape);
        await Built();

        // The sliders in the panel, moved the way a person would.
        _editor.Select(corner);
        await Frames(3);
        double radius = _editor.Design.Corners[corner].Radius;
        var slider = _editPanel.FindChildren("*", "HSlider", true, false).OfType<HSlider>().First(s => s.IsVisibleInTree() && s.MaxValue < 7);
        await Click(slider.GetGlobalRect().Position + (slider.Size * new Vector2(0.6f, 0.5f)));
        await ToSignal(GetTree().CreateTimer(0.5), Godot.Timer.SignalName.Timeout);
        Report($"The radius slider works ({radius:F0} to {_editor.Design.Corners[corner].Radius:F0} m)", Math.Abs(_editor.Design.Corners[corner].Radius - radius) > 1);
        await Tap(Key.Escape);

        before = _editor.Design;
        _editor.UseTool(EditTool.RaiseLand);
        await Click(GetViewport().GetVisibleRect().Size * new Vector2(0.92f, 0.6f));
        Report("Raise land", _editor.Design.Land.Bumps.Length == before.Land.Bumps.Length + 1);
        await Tap(Key.Escape);
        await Built();

        before = _editor.Design;
        view = _camera.Position;
        var empty = GetViewport().GetVisibleRect().Size * new Vector2(0.92f, 0.7f);
        await DragTo(empty, empty + new Vector2(-60, 20));
        Report("Dragging the ground pans", _camera.Position.DistanceTo(view) > 20 && ReferenceEquals(before, _editor.Design));
        Button(MouseButton.WheelUp, true, empty);
        await Frames(3);
        view = _camera.Position - view;
        Report("The wheel zooms", view.Y < -5);
        await Tap(Key.F);

        before = _editor.Design;
        Regenerate();
        for (int i = 0; i < 2000 && ReferenceEquals(before, _editor.Design) && !_editor.Message.StartsWith("Nothing"); i++)
        {
            await Frames(1);
        }

        await Built();
        Report("Regenerate gives a new layout", !ReferenceEquals(before, _editor.Design));

        // Drive from the selected corner, then come back to edit where the car stopped.
        _editor.Select(corner);
        await Tap(Key.Tab);
        double wanted = _editor.Shape.Corners[corner].Start - 180;
        Report($"Tab drives from here (at {_drive.Distance:F0}, wanted {wanted:F0} of {_editor.Shape.Length:F0})", _drive.Active && !_editPanel.Visible && Math.Abs(_drive.Distance - wanted) < 5);
        await Tap(Key.Tab);
        Report("Tab edits here", !_drive.Active && _editor.Active && _editPanel.Visible && _editor.Selected is not null);

        // Draw a lap.
        _editor.StartDrawing();
        await Frames(3);
        var size = GetViewport().GetVisibleRect().Size;
        Vector2 Point(double a) => (size / 2) + (new Vector2(MathF.Cos((float)a) * 1.5f, MathF.Sin((float)a) * (0.8f + (0.35f * MathF.Cos((float)a * 3)))) * 170);
        Button(MouseButton.Left, true, Point(0));
        for (int i = 1; i <= 60; i++)
        {
            Move(Point(i * Math.Tau / 61));
            await Frames(1);
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("user://drawing.png"));
        Button(MouseButton.Left, false, Point(60 * Math.Tau / 61));
        before = _editor.Design;
        for (int i = 0; i < 1500 && ReferenceEquals(before, _editor.Design); i++)
        {
            await Frames(1);
        }

        await Built();
        Report($"A drawn lap becomes a track ({_editor.Message}, {_editor.Shape.Length:F0} m, {_editor.Shape.Corners.Count} pieces)", !_editor.Drawing && _view.Model!.Track.Name == "My track");
        await Tap(Key.Escape);
        await Tap(Key.Escape);
        Report("Esc finishes editing", !_editor.Active && _panel.Visible);
        await ToSignal(GetTree().CreateTimer(0.5), Godot.Timer.SignalName.Timeout);
        var last = _view.Model;
        OpenTrack(LastEditFile);
        for (int i = 0; i < 3000 && ReferenceEquals(last, _view.Model); i++)
        {
            await Frames(1);
        }

        Report("The last edit was kept by itself", _view.Model!.Track.Name == "My track" && _view.Model.Track.Design is not null);
    }
}
